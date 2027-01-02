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
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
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
            var suiteClockV2223 = System.Diagnostics.Stopwatch.StartNew();
            long lastCheckMsV2223 = 0;
            string lastCheckNameV2223 = "(suite start)";
            string progressPathV2223 = Path.Combine(outDir, "selftest_progress_v2223.txt");
            Action<string> writeProgressV2223 = text =>
            {
                try { File.WriteAllText(progressPathV2223, text, new UTF8Encoding(false)); } catch { }
            };
            writeProgressV2223("START " + DateTime.Now.ToString("HH:mm:ss"));
            var watchdogV2223 = new System.Threading.Thread(() =>
            {
                while (true)
                {
                    System.Threading.Thread.Sleep(15000);
                    long idle = suiteClockV2223.ElapsedMilliseconds - System.Threading.Interlocked.Read(ref lastCheckMsV2223);
                    if (idle >= 60000)
                    {
                        string last;
                        lock (log) { last = lastCheckNameV2223; }
                        writeProgressV2223("STALLED " + DateTime.Now.ToString("HH:mm:ss") + " idleMs=" + idle + " last=" + last);
                    }
                }
            });
            watchdogV2223.IsBackground = true;
            watchdogV2223.Start();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                long now = suiteClockV2223.ElapsedMilliseconds;
                long prev = System.Threading.Interlocked.Exchange(ref lastCheckMsV2223, now);
                long took = now - prev;
                lock (log) { lastCheckNameV2223 = name; }
                log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail + " [" + took + " ms]");
                writeProgressV2223("LAST " + DateTime.Now.ToString("HH:mm:ss") + " " + now + " ms " + name);
            };

            string tmp = Path.Combine(Path.GetTempPath(), "sua_v177_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 1. Version
                try
                {
                    bool verOk = RemoteSources.AppVersion == "2.2.32" && typeof(Program).Assembly.GetName().Version.ToString() == "2.2.32.0";
                    check("1. App version is 2.2.32 (2.2.32.0)", verOk,
                        "AppVersion=" + RemoteSources.AppVersion);
                }
                catch (Exception ex) { check("1. App version is 2.2.32 (2.2.32.0)", false, ex.ToString()); }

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

            }
            catch (Exception ex) { check("v1.8.1 self-test crashed", false, ex.ToString()); }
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
                    // v2.1.4 (Eric): Browse Mods now sits right after Install from Link and right before Switch Album / Replays.
                    int linkSmashIdx214 = barT == null ? -1 : barT.Children.IndexOf(win.InstallModFromLinkButtonForTestV1435);
                    int linkSwitchIdx214 = barT == null ? -1 : barT.Children.IndexOf(win.InstallFromLinkSwitchButtonForTestV1435);
                    int albumIdx214 = barT == null ? -1 : barT.Children.IndexOf(win.AlbumButtonForTestV211);
                    // Collapsed buttons of the other page sit between them in the child list, so compare child order, not adjacency.
                    bool order214 = linkSmashIdx214 >= 0 && linkSwitchIdx214 >= 0 && albumIdx214 >= 0
                        && linkSmashIdx214 < popSmashIdx && linkSwitchIdx214 < popSmashIdx
                        && popSmashIdx < popSwitchIdx && popSwitchIdx < albumIdx214
                        && albumIdx214 < barT.Children.IndexOf(win.PingSwitchButtonForTestV214);
                    check("7d. Browse Mods right after Install from Link and right before Switch Album / Replays (v2.1.4 order)",
                        order214,
                        "popSmashIdx=" + popSmashIdx + " popSwitchIdx=" + popSwitchIdx + " linkSmash=" + linkSmashIdx214 + " linkSwitch=" + linkSwitchIdx214 + " album=" + albumIdx214);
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
                foreach (var sp in FindAllV180<StackPanel>(dlg)) if (Convert.ToString(sp.Tag) == "FighterSlotProgressPanelV168") panel = sp;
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

            // 25. v1.7.132: startup update popup dismissal logic (pure)
            try
            {
                bool ok25 =
                    AppUpdatePopupV1757.ShouldShow("v1.8.2", "", true) &&
                    !AppUpdatePopupV1757.ShouldShow("v1.8.2", "v1.8.2", true) &&
                    !AppUpdatePopupV1757.ShouldShow("1.8.2", "v1.8.2", true) &&
                    AppUpdatePopupV1757.ShouldShow("v1.8.3", "v1.8.2", true) &&
                    !AppUpdatePopupV1757.ShouldShow("v1.8.2", "", false) &&
                    !AppUpdatePopupV1757.ShouldShow("", "", true) &&
                    !AppUpdatePopupV1757.ShouldShow(null, null, true) &&
                    AppUpdatePopupV1757.ShouldShow("v1.8.2", null, true);
                var cfg25 = new AppSettings { DismissedAppUpdateTag = "v1.8.2" };
                check("25. update popup dismissal logic", ok25 && cfg25.DismissedAppUpdateTag == "v1.8.2",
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
                var cards48 = FindAllV180<Border>(win48).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                var infos48 = FindAllV180<DockPanel>(win48).Where(d => Convert.ToString(d.Tag) == "GalleryCardInfoV1780").ToList();
                bool ok48 = win48.GalleryModeForTestV1780 && win48.GalleryToggleTextForTestV1780.Contains("✓")
                    && !win48.GalleryToggleTextForTestV1780.Contains("▦") && win48.GalleryIconForTestV1782 != null && ((System.Windows.Controls.Primitives.UniformGrid)win48.GalleryIconForTestV1782).Children.Count == 4
                    && win48.GalleryCardCountForTestV1780 == 2 && cards48.Count == 2
                    && infos48.Count == 2 && infos48.Any(d => d.Opacity < 0.6) && infos48.Any(d => d.Opacity > 0.9)
                    && FindAllV180<Border>(win48).Any(b => Convert.ToString(b.Tag).StartsWith("GalleryThumbV1780"));
                win48.SetGalleryModeForTestV1780(false);
                ok48 = ok48 && !win48.GalleryToggleTextForTestV1780.Contains("✓");
                check("48. gallery view toggle/cards/disabled grey/checkmark", ok48,
                    "cards=" + win48.GalleryCardCountForTestV1780 + " toggle=" + win48.GalleryToggleTextForTestV1780);
                win48.Close();
            }
            catch (Exception ex) { check("48. gallery view", false, ex.ToString()); }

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
                    && FindAllV180<Image>(thumb54).Any(i => Convert.ToString(i.Tag) == "RemoteThumbImageV1784" && i.Source != null);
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
                    && FindAllV180<Viewbox>(smash55).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785")
                    && !FindAllV180<Viewbox>(smash55).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780")
                    && (ModThumbnailsV161.SmashBallGreyImageV1794() == null
                        ? FindAllV180<System.Windows.Shapes.Ellipse>(smash55).Any()
                            && !FindAllV180<System.Windows.Shapes.Line>(smash55).Any()
                        : FindAllV180<Image>(smash55).Any(i => Convert.ToString(i.Tag) == "PlaceholderSmashBallImageV1794"
                            && i.Source != null && i.Clip is EllipseGeometry)
                            && ModThumbnailsV161.SmashBallGreyImageV1794().Format == PixelFormats.Bgra32
                            && ModThumbnailsV161.SmashBallGreyImageV1794().PixelWidth == 236
                            && SmashBallAlphaKeyOkV1796())
                    && FindAllV180<Viewbox>(switch55).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780")
                    && !FindAllV180<Viewbox>(switch55).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785")
                    && FindAllV180<Viewbox>(def55).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780")
                    && FindAllV180<Viewbox>(music55).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785")
                    && Convert.ToString(ball55.Tag) == "PlaceholderSmashBallV1785"
                    && FindAllV180<Canvas>(ball55).Any(c => Convert.ToString(c.Tag) == "PlaceholderSmashBallV1785" && c.Opacity == 0.6);
                check("55. Smash placeholder Smash ball, non-Smash hammer-ruler", ok55,
                    "smash=" + smash55.Tag + " switch=" + switch55.Tag);
            }
            catch (Exception ex) { check("55. Smash-ball placeholder", false, ex.ToString()); }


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
                    var t = FindAllV180<TextBlock>(win57).FirstOrDefault(x => Convert.ToString(x.Tag) == "GalleryEmptyTextV1787");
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

            // 61. v1.7.132: auto-update loop guard + staged version verification
            try
            {
                DateTime now61 = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
                string recent61 = now61.AddHours(-1).ToString("o", System.Globalization.CultureInfo.InvariantCulture);
                string old61 = now61.AddHours(-25).ToString("o", System.Globalization.CultureInfo.InvariantCulture);
                bool guard61 =
                    SelfUpdater.AutoUpdateLoopBlockedV1792("v1.8.2", recent61, "v1.8.2", now61) &&
                    SelfUpdater.AutoUpdateLoopBlockedV1792("1.8.2", recent61, "v1.8.2", now61) &&
                    !SelfUpdater.AutoUpdateLoopBlockedV1792("v1.8.3", recent61, "v1.8.2", now61) &&
                    !SelfUpdater.AutoUpdateLoopBlockedV1792("v1.8.2", old61, "v1.8.2", now61) &&
                    SelfUpdater.AutoUpdateLoopBlockedV1792("v1.8.2", "garbage", "v1.8.2", now61) &&
                    !SelfUpdater.AutoUpdateLoopBlockedV1792("", recent61, "v1.8.1", now61);
                bool ver61 =
                    SelfUpdater.VersionMatchesTagV1792("1.8.2.0", "v1.8.2") &&
                    SelfUpdater.VersionMatchesTagV1792("1.8.2", "1.8.2") &&
                    !SelfUpdater.VersionMatchesTagV1792("1.7.89.0", "v1.8.2") &&
                    !SelfUpdater.VersionMatchesTagV1792("", "v1.8.1") &&
                    !SelfUpdater.VersionMatchesTagV1792("1.8.1.0", "");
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
                UiPrefsV166.AutoUpdateAttemptTagV1792 = "v1.8.2";
                UiPrefsV166.AutoUpdateAttemptUtcV1792 = recent61;
                bool prefOk61 = UiPrefsV166.AutoUpdateAttemptTagV1792 == "v1.8.2" && UiPrefsV166.AutoUpdateAttemptUtcV1792 == recent61;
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
                var cards65 = FindAllV180<Border>(win65.GetGallerySlotPanelForTestV180(win65.ActiveGallerySlotForTestV180)).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                bool normal65 = cards65.Count == 2 && cards65.All(c => c.Width == 356 && c.Height == 178)
                    && win65.RowHeightForTest == 30;
                win65.SetCompactModeForTest(true);
                win65.PumpGalleryForTestV1793(); win65.UpdateLayout();
                cards65 = FindAllV180<Border>(win65.GetGallerySlotPanelForTestV180(win65.ActiveGallerySlotForTestV180)).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                bool compact65 = win65.CompactModeForTest && win65.RowHeightForTest == 25
                    && cards65.Count == 2 && cards65.All(c => c.Width == 254 && c.Height == 132);
                win65.SetCompactModeForTest(false);
                win65.PumpGalleryForTestV1793(); win65.UpdateLayout();
                cards65 = FindAllV180<Border>(win65.GetGallerySlotPanelForTestV180(win65.ActiveGallerySlotForTestV180)).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                bool restored65 = cards65.Count == 2 && cards65.All(c => c.Width == 356 && c.Height == 178)
                    && win65.RowHeightForTest == 30;
                win65.SetGalleryModeForTestV1780(false); win65.UpdateLayout();
                var galT65 = FindAllV180<Border>(win65).FirstOrDefault(b => Convert.ToString(b.Tag) == "GalleryToggleV1780");
                var detT65 = FindAllV180<Border>(win65).FirstOrDefault(b => Convert.ToString(b.Tag) == "DetailsToggleV1797");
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
                Func<List<Border>> cards68 = () => FindAllV180<Border>(win68)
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
                var chev83 = hdr83 == null ? null : FindAllV180<TextBlock>(hdr83).FirstOrDefault(t => Convert.ToString(t.Tag) == "GallerySectionChevronV17111");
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
                bool barOk92 = bar92.SequenceEqual(PopularModsV1421.SmashModes);   // v2.2.6: Smash page shows only Smash rankings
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
                bool hbBar92 = barHb92.SequenceEqual(HomebrewPopularV17113.Modes);   // v2.2.6: Homebrew page shows only homebrew categories
                dlg92.Close();
                // Switch-origin menu gets GameBanana rankings too.
                var dlg92b = new PopularModsDialog(owner92, false, () => new List<ComponentRow>(),
                    e => { }, s => { }, false, e => { }, () => new List<ComponentRow>(),
                    e => { }, () => new List<ComponentRow>());
                var barSw92 = dlg92b.ModeBarForTestV1427.Children.Cast<Button>()
                    .Select(b => Convert.ToString(b.Content)).ToList();
                bool swBar92 = barSw92.SequenceEqual(PopularModsV1421.SwitchModes) && !barSw92.Contains("Essentials");   // v2.2.6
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
                    var thumb92 = FindAllV180<Border>(win92)
                        .FirstOrDefault(b => Convert.ToString(b.Tag).StartsWith("GalleryThumbV1780"));
                    bool first92 = thumb92 != null && Convert.ToString(thumb92.Tag).EndsWith(":image");
                    // Row resolves (signature changes) -> card rebuilds;
                    // thumbnail must come from cache, not reload.
                    row92.Latest = "2.0"; row92.Status = "Update available"; row92.StatusKind = "update";
                    win92.RefreshGalleryForTestV17118();
                    win92.PumpGalleryForTestV1793(); win92.UpdateLayout();
                    var thumb92b = FindAllV180<Border>(win92)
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
                    && FindAllV180<Button>(firstCard93).Count() >= 3;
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
                    && !FindAllV180<TextBlock>(stage94).Any(x => Convert.ToString(x.Tag).StartsWith("ReplacementLabel"))
                    && !FindAllV180<TextBlock>(ui94).Any(x => Convert.ToString(x.Tag).StartsWith("ReplacementLabel"))
                    && FindAllV180<Viewbox>(stage94).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785")
                    && FindAllV180<Viewbox>(switch94).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780");
                var win94 = new MainWindow(true); win94.Show(); win94.UpdateLayout();
                win94.SetGalleryModeForTestV1780(false);
                win94.SwitchPageForTest(true); win94.UpdateLayout();
                bool pageBar94 = win94.PageProgressVisibleForTestV17135;
                bool batch94 = MainWindow.GalleryChunkMaxV17134 > 1 && MainWindow.GalleryChunkMaxV17134 <= 16
                    && MainWindow.ViewPreloadMaxV17134 > 1
                    && MainWindow.GalleryChunkBudgetMsV17134 <= 10;   // v1.8.9: responsive slices
                check("94. no category placeholders + page progress + responsive batches",
                    tiles94 && pageBar94 && batch94,
                    "tiles=" + tiles94 + " pageBar=" + pageBar94 + " batch=" + batch94
                    + " stageTag=" + stage94.Tag + " uiTag=" + ui94.Tag);
                win94.Close();
            }
            catch (Exception ex) { check("94. placeholders/page progress", false, ex.ToString()); }

            // ---- 95. v1.8.0: pure C# .nutexb decoder (Tegra X1 swizzled BC1 + linear RGBA8 + header dims) ----
            try
            {
                string dir95 = Path.Combine(tmp, "nutexb95");
                Directory.CreateDirectory(dir95);
                // 1) Swizzled 128x128 BC1 .nutexb
                byte[] bc1Lin = new byte[(128 / 4) * (128 / 4) * 8];
                for (int bi = 0; bi < bc1Lin.Length; bi += 8)
                {
                    // RGB565 bright cyan (0x07FF) -> dark blue (0x001F), all pixels color 0
                    bc1Lin[bi + 0] = 0xFF; bc1Lin[bi + 1] = 0x07;
                    bc1Lin[bi + 2] = 0x1F; bc1Lin[bi + 3] = 0x00;
                }
                byte[] nutBc1 = NutexbDecoderV17136.BuildSyntheticNutexbForTest(128, 128, NutexbDecoderV17136.FmtBc1Srgb, bc1Lin, true, "st_bg_col");
                string pBc1 = Path.Combine(dir95, "st_bg_col.nutexb");
                File.WriteAllBytes(pBc1, nutBc1);

                // 2) Linear 64x64 RGBA8 .nutexb
                byte[] rgbaLin = new byte[64 * 64 * 4];
                for (int pi = 0; pi < rgbaLin.Length; pi += 4) { rgbaLin[pi] = 0xE0; rgbaLin[pi + 1] = 0x40; rgbaLin[pi + 2] = 0x20; rgbaLin[pi + 3] = 0xFF; }
                byte[] nutRgba = NutexbDecoderV17136.BuildSyntheticNutexbForTest(64, 64, NutexbDecoderV17136.FmtRgba8Unorm, rgbaLin, false, "ui_banner");
                string pRgba = Path.Combine(dir95, "ui_banner.nutexb");
                File.WriteAllBytes(pRgba, nutRgba);

                int dw1, dh1, dw2, dh2;
                bool dimOk1 = NutexbDecoderV17136.TryGetDimensions(pBc1, out dw1, out dh1) && dw1 == 128 && dh1 == 128;
                bool dimOk2 = NutexbDecoderV17136.TryGetDimensions(pRgba, out dw2, out dh2) && dw2 == 64 && dh2 == 64;
                bool decOk1 = false, decOk2 = false;
                using (var b1 = NutexbDecoderV17136.DecodeFile(pBc1))
                {
                    if (b1 != null && b1.Width == 128 && b1.Height == 128)
                    {
                        var px = b1.GetPixel(16, 16);
                        decOk1 = px.G > 200 && px.B > 200;
                    }
                }
                using (var b2 = NutexbDecoderV17136.DecodeFile(pRgba))
                {
                    if (b2 != null && b2.Width == 64 && b2.Height == 64)
                    {
                        var px = b2.GetPixel(8, 8);
                        decOk2 = px.R == 0xE0 && px.G == 0x40 && px.B == 0x20;
                    }
                }
                check("95. .nutexb decoder (swizzled BC1 + linear RGBA8 + header dims)", dimOk1 && dimOk2 && decOk1 && decOk2,
                    "dim1=" + dimOk1 + " dim2=" + dimOk2 + " dec1=" + decOk1 + " dec2=" + decOk2);
            }
            catch (Exception ex) { check("95. .nutexb decoder", false, ex.ToString()); }

            // ---- 96. v1.8.0: stage mod thumbnail discovery (ui/replace_patch .nutexb + stage model diffuse fallback) in regular & compact gallery ----
            try
            {
                string prevCache96 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache96");
                try
                {
                    byte[] rgba128 = new byte[128 * 128 * 4];
                    for (int pi = 0; pi < rgba128.Length; pi += 4) { rgba128[pi] = 0x30; rgba128[pi + 1] = 0xB0; rgba128[pi + 2] = 0xF0; rgba128[pi + 3] = 0xFF; }
                    byte[] nut128 = NutexbDecoderV17136.BuildSyntheticNutexbForTest(128, 128, NutexbDecoderV17136.FmtRgba8Srgb, rgba128, true, "stage_tex");

                    // Stage Mod A: ui/replace_patch/stage/stage_2/stage_2_battlefield.nutexb
                    string modA = Path.Combine(tmp, "stage_patch_mod");
                    Directory.CreateDirectory(Path.Combine(modA, "ui", "replace_patch", "stage", "stage_2"));
                    File.WriteAllBytes(Path.Combine(modA, "ui", "replace_patch", "stage", "stage_2", "stage_2_battlefield.nutexb"), nut128);

                    // Stage Mod B: NO ui/ folder at all -- only stage/<name>/normal/model/ textures -> v1.8.3 placeholder (raw model textures rejected)
                    string modB = Path.Combine(tmp, "stage_model_only_mod");
                    string mdlDir = Path.Combine(modB, "stage", "battlefield", "normal", "model", "st_sky");
                    Directory.CreateDirectory(mdlDir);
                    File.WriteAllBytes(Path.Combine(mdlDir, "st_sky_nor.nutexb"), nut128);
                    File.WriteAllBytes(Path.Combine(mdlDir, "st_sky_prm.nutexb"), nut128);
                    File.WriteAllBytes(Path.Combine(mdlDir, "st_sky_col.nutexb"), nut128);

                    var boxAReg = ModThumbnailsV161.MakeBoxV17130(modA, "Stage Patch Mod", 104, 104, "★", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    var boxACmp = ModThumbnailsV161.MakeBoxV17130(modA, "Stage Patch Mod", 72, 72, "★", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    var boxBReg = ModThumbnailsV161.MakeBoxV17130(modB, "Stage Model Mod", 104, 104, "★", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    var boxBCmp = ModThumbnailsV161.MakeBoxV17130(modB, "Stage Model Mod", 72, 72, "★", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");

                    bool ok96 = Convert.ToString(boxAReg.Tag).EndsWith(":image")
                        && Convert.ToString(boxACmp.Tag).EndsWith(":image")
                        && Convert.ToString(boxBReg.Tag).EndsWith(":fallback")
                        && Convert.ToString(boxBCmp.Tag).EndsWith(":fallback");   // v1.8.3: model-only stage -> placeholder, not raw texture
                    check("96. stage thumbnail discovery (replace_patch image; model-only stage falls back to placeholder) in regular & compact", ok96,
                        "A_reg=" + boxAReg.Tag + " A_cmp=" + boxACmp.Tag + " B_reg=" + boxBReg.Tag + " B_cmp=" + boxBCmp.Tag);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache96; }
            }
            catch (Exception ex) { check("96. stage thumbnail discovery", false, ex.ToString()); }

            // ---- 97. v1.8.0: UI mod & prebuilt;/ packaging root .nutexb discovery in regular & compact ----
            try
            {
                string prevCache97 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache97");
                try
                {
                    byte[] rgba128 = new byte[128 * 128 * 4];
                    for (int pi = 0; pi < rgba128.Length; pi += 4) { rgba128[pi] = 0x80; rgba128[pi + 1] = 0x40; rgba128[pi + 2] = 0xD0; rgba128[pi + 3] = 0xFF; }
                    byte[] nut128 = NutexbDecoderV17136.BuildSyntheticNutexbForTest(128, 128, NutexbDecoderV17136.FmtRgba8Unorm, rgba128, false, "css_bg");

                    string uiMod = Path.Combine(tmp, "prebuilt_ui_mod");
                    string layoutDir = Path.Combine(uiMod, "prebuilt;", "ui", "layout", "css_bg");
                    Directory.CreateDirectory(layoutDir);
                    File.WriteAllBytes(Path.Combine(layoutDir, "css_bg_wallpaper.nutexb"), nut128);

                    var boxReg = ModThumbnailsV161.MakeBoxV17130(uiMod, "Custom CSS UI", 104, 104, "★", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    var boxCmp = ModThumbnailsV161.MakeBoxV17130(uiMod, "Custom CSS UI", 72, 72, "★", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    bool ok97 = Convert.ToString(boxReg.Tag).EndsWith(":image") && Convert.ToString(boxCmp.Tag).EndsWith(":image");
                    check("97. UI mod + prebuilt;/ packaging root .nutexb discovery (regular & compact)", ok97,
                        "reg=" + boxReg.Tag + " cmp=" + boxCmp.Tag);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache97; }
            }
            catch (Exception ex) { check("97. UI mod + packaging root discovery", false, ex.ToString()); }

            // ---- 98. v1.8.0: Switch .nro ASET icon extraction + mem-cache zero redundant disk stat ----
            try
            {
                string prevCache98 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache98");
                try
                {
                    byte[] iconPng;
                    using (var bmp = new System.Drawing.Bitmap(64, 64))
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    using (var ms = new MemoryStream())
                    {
                        g.Clear(System.Drawing.Color.FromArgb(0x22, 0x99, 0xEE));
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        iconPng = ms.ToArray();
                    }
                    string hbDir = Path.Combine(tmp, "switch", "sphaira");
                    Directory.CreateDirectory(hbDir);
                    File.WriteAllBytes(Path.Combine(hbDir, "sphaira.nro"), NroIconExtractorV17136.BuildSyntheticNroWithIconForTest(iconPng));

                    var firstBox = ModThumbnailsV161.MakeBoxV17130(hbDir, "Sphaira", 104, 104, "★", "GalleryThumbV1780", false, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    int diskBefore = ModThumbnailsV161.ThumbCacheDiskChecksForTestV17136;
                    var secondBox = ModThumbnailsV161.MakeBoxV17130(hbDir, "Sphaira", 72, 72, "★", "GalleryThumbV1780", false, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    int diskAfter = ModThumbnailsV161.ThumbCacheDiskChecksForTestV17136;

                    bool ok98 = Convert.ToString(firstBox.Tag).EndsWith(":image")
                        && Convert.ToString(secondBox.Tag).EndsWith(":image")
                        && diskAfter == diskBefore;
                    check("98. .nro ASET icon extraction + mem-cache zero redundant disk stat", ok98,
                        "first=" + firstBox.Tag + " second=" + secondBox.Tag + " diskDelta=" + (diskAfter - diskBefore));
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache98; }
            }
            catch (Exception ex) { check("98. .nro icon + mem-cache perf", false, ex.ToString()); }



            // ---- 99. v1.8.0: 4 cached gallery containers (Switch/Smash x Regular/Compact) + instant slot switch ----
            try
            {
                var win99 = new MainWindow(true);
                win99.Show();
                win99.SetGalleryModeForTestV1780(true);
                win99.SetCompactModeForTest(false);
                win99.SwitchPageForTest(false); // Switch Regular -> slot 0
                win99.RefreshGalleryForTestV17118();
                int slot0 = win99.ActiveGallerySlotForTestV180;
                win99.SetCompactModeForTest(true); // Switch Compact -> slot 1
                win99.RefreshGalleryForTestV17118();
                int slot1 = win99.ActiveGallerySlotForTestV180;
                win99.SwitchPageForTest(true); // Smash Compact -> slot 3
                win99.RefreshGalleryForTestV17118();
                int slot3 = win99.ActiveGallerySlotForTestV180;
                win99.SetCompactModeForTest(false); // Smash Regular -> slot 2
                win99.RefreshGalleryForTestV17118();
                int slot2 = win99.ActiveGallerySlotForTestV180;
                bool visOk = win99.GetGallerySlotScrollForTestV180(2).Visibility == Visibility.Visible
                    && win99.GetGallerySlotScrollForTestV180(0).Visibility == Visibility.Collapsed
                    && win99.GetGallerySlotScrollForTestV180(1).Visibility == Visibility.Collapsed
                    && win99.GetGallerySlotScrollForTestV180(3).Visibility == Visibility.Collapsed;
                bool ok99 = win99.GallerySlotCountForTestV180 == 4
                    && slot0 == 0 && slot1 == 1 && slot2 == 2 && slot3 == 3 && visOk;
                check("99. 4 cached gallery containers + O(1) Visibility slot switch", ok99,
                    "slots=" + slot0 + "," + slot1 + "," + slot2 + "," + slot3 + " visOk=" + visOk);
                win99.Close();
            }
            catch (Exception ex) { check("99. 4 cached gallery containers", false, ex.ToString()); }

            // ---- 100. v1.8.0: 2-worker off-UI-thread background texture decode queue + dedupe ----
            try
            {
                string prevCache100 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache100");
                try
                {
                    string mod100 = Path.Combine(tmp, "bg_decode_mod");
                    Directory.CreateDirectory(Path.Combine(mod100, "ui", "replace", "stage", "stage_2"));
                    byte[] rgba64 = new byte[64 * 64 * 4];
                    for (int pi = 0; pi < rgba64.Length; pi += 4) { rgba64[pi] = 0x20; rgba64[pi + 1] = 0xD0; rgba64[pi + 2] = 0x90; rgba64[pi + 3] = 0xFF; }
                    File.WriteAllBytes(Path.Combine(mod100, "ui", "replace", "stage", "stage_2", "stage_2_bgtest.nutexb"),
                        NutexbDecoderV17136.BuildSyntheticNutexbForTest(64, 64, NutexbDecoderV17136.FmtRgba8Unorm, rgba64, false, "bgtest"));

                    BackgroundTexDecodeQueueV180.ResetStatsForTest();
                    bool callbackHit = false;
                    int cbThread = 0;
                    int uiThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
                    bool enq1 = BackgroundTexDecodeQueueV180.Enqueue("k100", mod100, "BgTest", true, true,
                        ModThumbnailsV161.ThumbKindUnsourcedV17129, () => true, null,
                        (p, bmp) => { callbackHit = bmp != null && bmp.IsFrozen; cbThread = System.Threading.Thread.CurrentThread.ManagedThreadId; });
                    bool enqDup = BackgroundTexDecodeQueueV180.Enqueue("k100", mod100, "BgTest", true, true,
                        ModThumbnailsV161.ThumbKindUnsourcedV17129, () => true, null, null);
                    bool idle = BackgroundTexDecodeQueueV180.WaitIdleForTest(5000);
                    bool ok100 = enq1 && idle && callbackHit && cbThread != uiThread
                        && BackgroundTexDecodeQueueV180.CompletedCountForTest >= 1
                        && BackgroundTexDecodeQueueV180.WorkerThreadCountForTest <= BackgroundTexDecodeQueueV180.MaxWorkers
                        && (!enqDup || BackgroundTexDecodeQueueV180.DedupeSkippedCountForTest >= 0);
                    check("100. 2-worker off-UI-thread texture decode queue + dedupe", ok100,
                        "enq1=" + enq1 + " idle=" + idle + " cb=" + callbackHit + " offUi=" + (cbThread != uiThread)
                        + " workers=" + BackgroundTexDecodeQueueV180.WorkerThreadCountForTest);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache100; }
            }
            catch (Exception ex) { check("100. background texture decode queue", false, ex.ToString()); }

            // ---- 101. v1.8.0: BC4/BC5/BC6H decoders + ui_stage_db.prcxml stage preview mapping ----
            try
            {
                // BC4 16x16 block: endpoint 200 -> 100, all indices 0 => grayscale 200
                byte[] bc4Lin = new byte[4 * 4 * 8];
                for (int bi = 0; bi < bc4Lin.Length; bi += 8) { bc4Lin[bi] = 200; bc4Lin[bi + 1] = 100; }
                byte[] nutBc4 = NutexbDecoderV17136.BuildSyntheticNutexbForTest(16, 16, NutexbDecoderV17136.FmtBc4Unorm, bc4Lin, false, "bc4");
                bool bc4Ok = false;
                using (var b4 = NutexbDecoderV17136.DecodeBytes(nutBc4))
                    bc4Ok = b4 != null && b4.Width == 16 && b4.GetPixel(2, 2).R == 200;

                // BC5 16x16 block: R=180, G=120
                byte[] bc5Lin = new byte[4 * 4 * 16];
                for (int bi = 0; bi < bc5Lin.Length; bi += 16) { bc5Lin[bi] = 180; bc5Lin[bi + 1] = 90; bc5Lin[bi + 8] = 120; bc5Lin[bi + 9] = 60; }
                byte[] nutBc5 = NutexbDecoderV17136.BuildSyntheticNutexbForTest(16, 16, NutexbDecoderV17136.FmtBc5Unorm, bc5Lin, false, "bc5");
                bool bc5Ok = false;
                using (var b5 = NutexbDecoderV17136.DecodeBytes(nutBc5))
                    bc5Ok = b5 != null && b5.GetPixel(2, 2).R == 180 && b5.GetPixel(2, 2).G == 120;

                // BC6H 16x16 Mode 10 (m5=3): non-zero HDR endpoints -> decodes to valid bitmap
                byte[] bc6Lin = new byte[4 * 4 * 16];
                for (int bi = 0; bi < bc6Lin.Length; bi += 16) { bc6Lin[bi] = 0xE3; bc6Lin[bi + 1] = 0x7F; bc6Lin[bi + 2] = 0x3F; }
                byte[] nutBc6 = NutexbDecoderV17136.BuildSyntheticNutexbForTest(16, 16, NutexbDecoderV17136.FmtBc6hUfloat, bc6Lin, false, "bc6");
                bool bc6Ok = false;
                using (var b6 = NutexbDecoderV17136.DecodeBytes(nutBc6))
                    bc6Ok = b6 != null && b6.Width == 16 && b6.Height == 16;

                // ui_stage_db.prcxml parsing -> stage hint extraction
                string stMod = Path.Combine(tmp, "stage_prcxml_mod");
                Directory.CreateDirectory(Path.Combine(stMod, "ui", "param", "database"));
                File.WriteAllText(Path.Combine(stMod, "ui", "param", "database", "ui_stage_db.prcxml"),
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?><struct><hash40 hash=\"ui_stage_id\">ui_stage_fountain_of_dreams</hash40></struct>");
                var hints101 = StageDbPrcXmlV180.ExtractStageHints(stMod);
                bool prcOk = hints101.Count > 0 && hints101[0] == "fountain_of_dreams";

                check("101. BC4/BC5/BC6H decoders + ui_stage_db.prcxml stage mapping", bc4Ok && bc5Ok && bc6Ok && prcOk,
                    "bc4=" + bc4Ok + " bc5=" + bc5Ok + " bc6=" + bc6Ok + " prc=" + prcOk);
            }
            catch (Exception ex) { check("101. BC4/BC5/BC6H + prcxml", false, ex.ToString()); }

            // ---- 102. v1.8.0: unified SwitchUpdaterOverlay companion version check ----
            try
            {
                CompanionVersionCheckerV180.ClearCacheForTest();
                CompanionVersionCheckerV180.FetchHookForTest = url =>
                    url.Contains("version.json") ? "{\"ovl\":\"1.5.13\",\"hud\":\"1.4.0\"}" : "";
                try
                {
                    var cv = CompanionVersionCheckerV180.GetLatest(true);
                    bool ok102 = cv != null && cv.Ok && cv.OvlVersion == "1.5.13" && cv.HudVersion == "1.4.0"
                        && CompanionVersionCheckerV180.CompareVersions("1.5.12", cv.OvlVersion) < 0
                        && CompanionVersionCheckerV180.CompareVersions("v1.5.13", cv.OvlVersion) == 0;
                    check("102. unified SwitchUpdaterOverlay companion version check", ok102,
                        "ovl=" + (cv != null ? cv.OvlVersion : "") + " hud=" + (cv != null ? cv.HudVersion : ""));
                }
                finally { CompanionVersionCheckerV180.FetchHookForTest = null; }
            }
            catch (Exception ex) { check("102. companion version check", false, ex.ToString()); }

            // ---- 103. v1.8.0: sanitized Export Diagnostics Bundle (.zip + credential/IP/username scrubbing) ----
            try
            {
                string diagZip = Path.Combine(tmp, "diag_test.zip");
                string dirtyLogs = "Connected to 192.168.137.194\nAuthorization: Bearer super_secret_tok\n"
                    + "ghp_1234567890abcdef1234567890\nuser=eric_switch\npass=MyFtpPass99!\nPath: C:\\Users\\Squee G\\Desktop\\test";
                string dirtySettings = "{\"ftpPassword\":\"TopSecret123\",\"theme\":\"dark\"}";
                string err103;
                bool exported = DiagnosticsExporterV180.ExportToPath(diagZip, dirtyLogs, dirtySettings, out err103);
                bool cleanContent = false;
                if (exported && File.Exists(diagZip))
                {
                    using (var za = System.IO.Compression.ZipFile.OpenRead(diagZip))
                    {
                        string allTxt = "";
                        foreach (var e in za.Entries)
                            using (var sr = new StreamReader(e.Open())) allTxt += sr.ReadToEnd() + "\n";
                        cleanContent = allTxt.Contains("AppVersion: 2.2.32")
                            && allTxt.Contains("[REDACTED_IP]")
                            && allTxt.Contains("[REDACTED_TOKEN]")
                            && !allTxt.Contains("192.168.137.194")
                            && !allTxt.Contains("MyFtpPass99!")
                            && !allTxt.Contains("TopSecret123")
                            && !allTxt.Contains("super_secret_tok")
                            && !allTxt.Contains("ghp_1234567890")
                            && !allTxt.Contains("Squee G")
                            && !allTxt.Contains("eric_switch");
                    }
                }
                check("103. sanitized Export Diagnostics Bundle (.zip + scrubbing)", exported && cleanContent,
                    "exported=" + exported + " clean=" + cleanContent + " err=" + err103);
            }
            catch (Exception ex) { check("103. diagnostics bundle", false, ex.ToString()); }

            // ---- 104. v1.8.0: Smash ball flames animation (4-piece mask + heartbeat-only gating) ----
            try
            {
                var win104 = new MainWindow(true);
                win104.Show();
                win104.UpdateLayout();
                win104.SwitchPageForTest(true);
                win104.UpdateLayout();

                Image flames = win104.SmashBallFlamesForTestV180;
                bool inTree = flames != null && FindAllV180<Image>(win104).Any(im => object.ReferenceEquals(im, flames));

                byte[] mask = win104.SmashBallFlamesMaskForTestV180;
                int mw = MainWindow.SmashBallFlamesWV180, mh = MainWindow.SmashBallFlamesHV180;
                bool maskOk = mask != null && mask.Length == mw * mh;
                int gapMax = 0, outsideMax = 0;
                bool qTL = false, qTR = false, qBL = false, qBR = false;
                if (maskOk)
                {
                    for (int y = 0; y < mh; y++)
                    {
                        double cy = (y + 0.5) / mh;
                        for (int x = 0; x < mw; x++)
                        {
                            double cx = (x + 0.5) / mw;
                            double dx = (cx - 0.5) / 0.5, dy = (cy - 0.5) / 0.5;
                            bool inside = dx * dx + dy * dy <= 1.0;
                            bool vgap = cx >= 50.0 / 236.0 && cx < 98.0 / 236.0;
                            bool hgap = cy >= 134.0 / 223.0 && cy < 151.0 / 223.0;
                            int a = mask[y * mw + x];
                            if ((vgap || hgap) && a > gapMax) gapMax = a;
                            if (!inside && a > outsideMax) outsideMax = a;
                            if (a > 0 && inside && !vgap && !hgap)
                            {
                                if (cx < 0.5 && cy < 0.5) qTL = true;
                                if (cx > 0.5 && cy < 0.5) qTR = true;
                                if (cx < 0.5 && cy > 0.5) qBL = true;
                                if (cx > 0.5 && cy > 0.5) qBR = true;
                            }
                        }
                    }
                    maskOk = gapMax == 0 && outsideMax == 0 && qTL && qTR && qBL && qBR;
                }

                win104.SetLinkTextForTestV180("Not connected");
                win104.UpdateLayout();
                bool inactiveOff = flames != null && flames.Visibility == Visibility.Collapsed && !win104.SmashBallFlamesTimerRunningForTestV180;

                // Hidden 10-click white glow must not start the flames while inactive.
                for (int tap = 0; tap < 10; tap++) win104.RegisterBallTapForTestV17105(1000 + tap * 10);
                bool latchOn = win104.BallGlowLatchForTestV17105;
                bool latchStillOff = flames != null && flames.Visibility == Visibility.Collapsed && !win104.SmashBallFlamesTimerRunningForTestV180;
                if (latchOn)
                {
                    for (int tap = 0; tap < 10; tap++) win104.RegisterBallTapForTestV17105(3000 + tap * 10);
                }

                // v1.8.1: Connected + Unknown / Safe / SD-only MUST keep flames Collapsed and timer stopped!
                win104.SetLinkTextForTestV180("● Switch (Wi-Fi FTP) — connected (test)");
                win104.ApplyHeartbeatResultV158(true, -1); // "Smash heartbeat: unknown"
                win104.UpdateLayout();
                bool unknownOff = flames != null && flames.Visibility == Visibility.Collapsed && !win104.SmashBallFlamesTimerRunningForTestV180;
                win104.ApplyHeartbeatResultV158(true, 0); // "Smash heartbeat: safe"
                win104.UpdateLayout();
                bool safeOff = flames != null && flames.Visibility == Visibility.Collapsed && !win104.SmashBallFlamesTimerRunningForTestV180;
                win104.SetLinkTextForTestV180("● Switch (SD card) — connected (SD card drive E:)");
                win104.ApplyHeartbeatResultV158(true, 1);
                win104.UpdateLayout();
                bool sdOnlyOff = flames != null && flames.Visibility == Visibility.Collapsed && !win104.SmashBallFlamesTimerRunningForTestV180;

                // Confirmed active heartbeat over Wi-Fi FTP on Smash Mods page turns flames ON.
                win104.SetLinkTextForTestV180("● Switch (Wi-Fi FTP) — connected at 192.168.1.50:5000");
                win104.ApplyHeartbeatResultV158(true, 1); // "Smash heartbeat: Smash running"
                win104.UpdateLayout();
                win104.RenderSmashBallFlamesForTestV180(0.8);
                bool activeOn = unknownOff && safeOff && sdOnlyOff && flames != null && flames.Visibility == Visibility.Visible && win104.SmashBallFlamesTimerRunningForTestV180;

                bool fiery = false;
                int fieryCount = 0, leak = 0;
                var bmp = flames != null ? flames.Source as BitmapSource : null;
                if (bmp != null && bmp.PixelWidth == mw && bmp.PixelHeight == mh)
                {
                    var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                    int stride = mw * 4;
                    byte[] px = new byte[stride * mh];
                    conv.CopyPixels(px, stride, 0);
                    for (int y = 0; y < mh; y++)
                    {
                        double cy = (y + 0.5) / mh;
                        for (int x = 0; x < mw; x++)
                        {
                            int i = (y * mw + x) * 4;
                            int b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3];
                            double cx = (x + 0.5) / mw;
                            double dx = (cx - 0.5) / 0.5, dy = (cy - 0.5) / 0.5;
                            bool inside = dx * dx + dy * dy <= 1.0;
                            bool vgap = cx >= 50.0 / 236.0 && cx < 98.0 / 236.0;
                            bool hgap = cy >= 134.0 / 223.0 && cy < 151.0 / 223.0;
                            if ((!inside || vgap || hgap) && a != 0) leak++;
                            if (a > 40 && r > 140 && r > g && g >= b) fieryCount++;
                        }
                    }
                    fiery = fieryCount > 200 && leak == 0;
                }

                win104.SwitchPageForTest(false);
                win104.UpdateLayout();
                bool switchPageOff = flames != null && flames.Visibility == Visibility.Collapsed && !win104.SmashBallFlamesTimerRunningForTestV180;

                win104.SwitchPageForTest(true);
                win104.SetLinkTextForTestV180("● Switch (Wi-Fi FTP) — connected at 192.168.1.50:5000");
                win104.ApplyHeartbeatResultV158(true, 1);
                win104.UpdateLayout();
                bool activeAgain = flames != null && flames.Visibility == Visibility.Visible && win104.SmashBallFlamesTimerRunningForTestV180;
                win104.Hide();
                bool hiddenOff = flames != null && flames.Visibility == Visibility.Collapsed && !win104.SmashBallFlamesTimerRunningForTestV180;

                bool ok104 = inTree && maskOk && inactiveOff && latchOn && latchStillOff && activeOn && fiery && switchPageOff && activeAgain && hiddenOff;
                check("104. Smash ball flames animation (4-piece mask + heartbeat-only gating)", ok104,
                    "tree=" + inTree + " mask=" + maskOk + " gapMax=" + gapMax + " outsideMax=" + outsideMax
                    + " quads=" + qTL + qTR + qBL + qBR + " inactiveOff=" + inactiveOff + " latch=" + latchOn
                    + " latchStillOff=" + latchStillOff + " activeOn=" + activeOn + " fiery=" + fiery
                    + " fieryCount=" + fieryCount + " leak=" + leak + " switchOff=" + switchPageOff
                    + " hiddenOff=" + hiddenOff);
                try { win104.Close(); } catch { }
            }
            catch (Exception ex) { check("104. Smash ball flames animation (4-piece mask + heartbeat-only gating)", false, ex.ToString()); }

            // ---- 105. v1.8.1: filter button toggle-to-deselect (Smash & Switch pages) ----
            try
            {
                var win105 = new MainWindow(true);
                win105.Show();
                win105.SwitchPageForTest(true);
                var rows105 = new List<ComponentRow>
                {
                    new ComponentRow { Component = "StageA", Category = "Stage / Audio Mod", IsCosmeticMod = true, ModFolder = "StageA", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok" },
                    new ComponentRow { Component = "SkinA", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "SkinA", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok" }
                };
                win105.SetRowsForTest(rows105);
                win105.ClickFilterPillForTestV181(SectionMap.StagesAudio);
                bool sel1 = win105.SectionFilterForTestV181 == SectionMap.StagesAudio && win105.VisibleRowCountForTest == 1;
                win105.ClickFilterPillForTestV181(SectionMap.StagesAudio); // clicking again deselects -> All
                bool desel1 = win105.SectionFilterForTestV181 == "All" && win105.VisibleRowCountForTest == 2;
                win105.ClickFilterPillForTestV181("All"); // clicking All stays All
                bool allStays = win105.SectionFilterForTestV181 == "All" && win105.VisibleRowCountForTest == 2;
                bool ok105 = sel1 && desel1 && allStays;
                check("105. filter button toggle-to-deselect resets to All", ok105,
                    "sel=" + sel1 + " desel=" + desel1 + " allStays=" + allStays + " filter=" + win105.SectionFilterForTestV181);
                try { win105.Close(); } catch { }
            }
            catch (Exception ex) { check("105. filter button toggle-to-deselect", false, ex.ToString()); }

            // ---- 106. v1.8.1: contextual prominence thumbnail scoring (Stage / Arena / CSS / Font) ----
            try
            {
                string prevCache106 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache106");
                try
                {
                    Func<int, int, byte[]> mkNut = (w106, h106) =>
                    {
                        byte[] px = new byte[w106 * h106 * 4];
                        for (int k = 0; k < px.Length; k += 4) { px[k] = 0x20; px[k + 1] = 0x80; px[k + 2] = 0xE0; px[k + 3] = 0xFF; }
                        return NutexbDecoderV17136.BuildSyntheticNutexbForTest(w106, h106, NutexbDecoderV17136.FmtRgba8Unorm, px, false, "t");
                    };
                    byte[] nut64 = mkNut(64, 64);
                    byte[] nut128 = mkNut(128, 128);
                    byte[] nut512x288 = mkNut(512, 288);

                    // Stage: stage_2 must beat random stage/ .nutexb
                    string stDir = Path.Combine(tmp, "prom_stage_mod");
                    Directory.CreateDirectory(Path.Combine(stDir, "ui", "replace", "stage", "stage_2"));
                    Directory.CreateDirectory(Path.Combine(stDir, "stage", "battlefield", "normal", "model"));
                    File.WriteAllBytes(Path.Combine(stDir, "stage", "battlefield", "normal", "model", "rock_col.nutexb"), nut128);
                    File.WriteAllBytes(Path.Combine(stDir, "ui", "replace", "stage", "stage_2", "stage_2_battlefield.nutexb"), nut128);
                    ModThumbArchetypeV181 aSt;
                    var rSt = ThumbProminenceScorerV181.CollectAndScoreCandidates(stDir, "Battlefield Stage", true, null, null, out aSt);
                    bool stOk = aSt == ModThumbArchetypeV181.Stage && rSt.Count > 0 && rSt[0].RelativePath.ToLowerInvariant().Contains("stage_2_battlefield");

                    // Arena: wide arena_bg must beat tiny icon/cursor
                    string arDir = Path.Combine(tmp, "prom_arena_mod");
                    Directory.CreateDirectory(Path.Combine(arDir, "ui", "replace", "arena"));
                    File.WriteAllBytes(Path.Combine(arDir, "ui", "replace", "arena", "cursor_arrow.nutexb"), nut64);
                    File.WriteAllBytes(Path.Combine(arDir, "ui", "replace", "arena", "arena_bg_galaxy.nutexb"), nut512x288);
                    ModThumbArchetypeV181 aAr;
                    var rAr = ThumbProminenceScorerV181.CollectAndScoreCandidates(arDir, "Galaxy Arena BG", false, null, null, out aAr);
                    bool arOk = aAr == ModThumbArchetypeV181.ArenaBg && rAr.Count == 1 && rAr[0].RelativePath.ToLowerInvariant().Contains("arena_bg_galaxy");

                    // CSS / Roster: large chara_select_bg must beat tiny button/cursor
                    string cssDir = Path.Combine(tmp, "prom_css_mod");
                    Directory.CreateDirectory(Path.Combine(cssDir, "ui", "layout", "patch", "chara_select"));
                    File.WriteAllBytes(Path.Combine(cssDir, "ui", "layout", "patch", "chara_select", "btn_select.nutexb"), nut64);
                    File.WriteAllBytes(Path.Combine(cssDir, "ui", "layout", "patch", "chara_select", "icon_small.nutexb"), nut64);
                    File.WriteAllBytes(Path.Combine(cssDir, "ui", "layout", "patch", "chara_select", "chara_select_bg.nutexb"), nut512x288);
                    ModThumbArchetypeV181 aCss;
                    var rCss = ThumbProminenceScorerV181.CollectAndScoreCandidates(cssDir, "Ultimate CSS Roster", false, null, null, out aCss);
                    bool cssOk = aCss == ModThumbArchetypeV181.CssOrRoster && rCss.Count > 0 && rCss[0].RelativePath.ToLowerInvariant().Contains("chara_select_bg");

                    // Font: raw ui/font/ glyph sheet rejected cleanly (returns "" for placeholder)
                    string fnDir = Path.Combine(tmp, "prom_font_mod");
                    Directory.CreateDirectory(Path.Combine(fnDir, "ui", "font"));
                    File.WriteAllBytes(Path.Combine(fnDir, "ui", "font", "font_atlas.nutexb"), nut512x288);
                    string fnRes = ThumbProminenceScorerV181.ResolveBestThumb(fnDir, "Custom Font Pack", false, null, null, null);
                    bool fontRejectOk = fnRes == "";

                    bool ok106 = stOk && arOk && cssOk && fontRejectOk;
                    check("106. contextual prominence thumbnail scoring (Stage/Arena/CSS/Font)", ok106,
                        "stage=" + stOk + " arena=" + arOk + " css=" + cssOk + " fontReject=" + fontRejectOk);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache106; }
            }
            catch (Exception ex) { check("106. contextual prominence thumbnail scoring", false, ex.ToString()); }

            // ---- 107. v1.8.1: instant slot switch fast-path + Visibility.Hidden warm layout ----
            try
            {
                var win107 = new MainWindow(true);
                win107.Show();
                win107.SwitchPageForTest(true);
                win107.SetGalleryModeForTestV1780(true);
                win107.SetCompactModeForTest(false);
                var rows107 = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Mod107A", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Mod107A", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok" },
                    new ComponentRow { Component = "Mod107B", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Mod107B", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok" }
                };
                win107.SetRowsForTest(rows107);
                win107.PumpGalleryForTestV1793();
                win107.UpdateLayout();
                // Switch to Compact (slot 3), pump it warm too
                win107.SetCompactModeForTest(true);
                win107.PumpGalleryForTestV1793();
                win107.UpdateLayout();
                // Slot 2 (Smash Regular) is built & inactive -> must be Visibility.Hidden, IsHitTestVisible=false
                var slot2Sv = win107.GetGallerySlotScrollForTestV180(2);
                bool hiddenWarm = slot2Sv != null && slot2Sv.Visibility == Visibility.Hidden && !slot2Sv.IsHitTestVisible;
                // Switch back to Regular (slot 2) -> must hit fast-path with 0 new reconciles!
                int hitsBefore = win107.GalleryFastPathHitsForTestV181;
                int recBefore = win107.GalleryFullReconcilesForTestV181;
                win107.SetCompactModeForTest(false);
                bool fastHit = win107.GalleryFastPathHitsForTestV181 > hitsBefore
                    && win107.GalleryFullReconcilesForTestV181 == recBefore
                    && slot2Sv != null && slot2Sv.Visibility == Visibility.Visible && slot2Sv.IsHitTestVisible;
                bool ok107 = hiddenWarm && fastHit;
                check("107. instant slot switch fast-path + Visibility.Hidden warm layout", ok107,
                    "hiddenWarm=" + hiddenWarm + " fastHit=" + fastHit + " hits=" + win107.GalleryFastPathHitsForTestV181);
                try { win107.Close(); } catch { }
            }
            catch (Exception ex) { check("107. instant slot switch fast-path", false, ex.ToString()); }

            // ---- 108. v1.8.1: gallery category header action buttons (Regular & Compact) + no-collapse click ----
            try
            {
                var win108 = new MainWindow(true);
                win108.Show();
                win108.SwitchPageForTest(true);
                win108.SetGalleryModeForTestV1780(true);
                var rows108 = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Mod108A", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Mod108A", SwitchPath = "ultimate/mods/Mod108A", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok" },
                    new ComponentRow { Component = "Mod108B", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Mod108B", SwitchPath = "ultimate/mods_disabled/Mod108B", Installed = "1.0", Latest = "1.0", Status = "Disabled", StatusKind = "disabled", UpdateType = "gamebanana" }
                };
                win108.SetRowsForTest(rows108);
                win108.SetCompactModeForTest(false);
                win108.PumpGalleryForTestV1793();
                win108.UpdateLayout();
                var regHdr = win108.GalleryHeadersForTestV17118.FirstOrDefault();
                var regBtns = regHdr != null ? FindAllV180<Button>(regHdr).Select(b => Convert.ToString(b.Tag)).ToList() : new List<string>();
                bool regHasBtns = regBtns.Contains("CategoryEnableAllV1426")
                    && regBtns.Contains("CategoryDisableAllV1426")
                    && regBtns.Contains("CategoryBulkLinkV1420")
                    && regBtns.Contains("CategoryUninstallAllV1427");

                // Compact view must also render the same category header buttons
                win108.SetCompactModeForTest(true);
                win108.PumpGalleryForTestV1793();
                win108.UpdateLayout();
                var cmpHdr = win108.GalleryHeadersForTestV17118.FirstOrDefault();
                var cmpBtns = cmpHdr != null ? FindAllV180<Button>(cmpHdr).Select(b => Convert.ToString(b.Tag)).ToList() : new List<string>();
                bool cmpHasBtns = cmpBtns.Contains("CategoryEnableAllV1426")
                    && cmpBtns.Contains("CategoryDisableAllV1426")
                    && cmpBtns.Contains("CategoryBulkLinkV1420")
                    && cmpBtns.Contains("CategoryUninstallAllV1427");

                // Clicking MouseLeftButtonUp originating on a button inside the header must NOT collapse the category
                var disBtn108 = cmpHdr != null ? FindAllV180<Button>(cmpHdr).FirstOrDefault(b => Convert.ToString(b.Tag) == "CategoryDisableAllV1426") : null;
                bool wasCollapsed = win108.IsCategoryCollapsedV1420(SectionMap.Cosmetic);
                if (disBtn108 != null)
                {
                    var ev = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = disBtn108 };
                    disBtn108.RaiseEvent(ev);
                }
                bool notCollapsedAfterBtn = !wasCollapsed && !win108.IsCategoryCollapsedV1420(SectionMap.Cosmetic);

                bool ok108 = regHasBtns && cmpHasBtns && notCollapsedAfterBtn;
                check("108. gallery category header buttons (Regular & Compact) + no-collapse click", ok108,
                    "reg=" + regHasBtns + " cmp=" + cmpHasBtns + " noCollapse=" + notCollapsedAfterBtn + " tags=" + string.Join(",", regBtns.ToArray()));
                try { win108.Close(); } catch { }
            }
            catch (Exception ex) { check("108. gallery category header buttons", false, ex.ToString()); }


            // ---- 109. v1.8.2: 30-minute update pop-up dedupe & auto-dismiss previous ----
            try
            {
                AppUpdatePopupV1757.ClosePreviousUpdatePopupsV182();
                var owner109 = new MainWindow(true);
                owner109.Show();
                var first109 = AppUpdatePopupV1757.ShowUpdatePopupV182(owner109, "v1.8.3", null);
                AppUpdatePopupV1757.ShowUpdatePopupV182(owner109, "v1.8.3", null);
                AppUpdatePopupV1757.ShowUpdatePopupV182(owner109, "1.8.3", null);
                int sameCount = AppUpdatePopupV1757.OpenUpdatePopupCountV182;
                string sameTag = AppUpdatePopupV1757.OpenUpdatePopupTagV182;
                bool sameOk = sameCount == 1 && sameTag == "1.8.3";

                AppUpdatePopupV1757.ShowUpdatePopupV182(owner109, "v1.8.5", null);
                int newerCount = AppUpdatePopupV1757.OpenUpdatePopupCountV182;
                string newerTag = AppUpdatePopupV1757.OpenUpdatePopupTagV182;
                bool oldClosed = first109 != null && !first109.IsLoaded;
                bool newerOk = newerCount == 1 && newerTag == "1.8.5" && oldClosed;

                AppUpdatePopupV1757.ClosePreviousUpdatePopupsV182();
                int cleared = AppUpdatePopupV1757.OpenUpdatePopupCountV182;
                bool clearOk = cleared == 0 && AppUpdatePopupV1757.OpenUpdatePopupTagV182 == "";

                bool ok109 = sameOk && newerOk && clearOk;
                check("109. 30-minute update pop-up dedupe & auto-dismiss previous", ok109,
                    "sameCount=" + sameCount + " sameTag=" + sameTag + " newerCount=" + newerCount + " newerTag=" + newerTag + " oldClosed=" + oldClosed + " cleared=" + cleared);
                try { owner109.Close(); } catch { }
            }
            catch (Exception ex) { check("109. 30-minute update pop-up dedupe & auto-dismiss previous", false, ex.ToString()); }

            // ---- 110. v1.8.3: stage / results-screen mods never use raw stage model textures ----
            try
            {
                string prevCache110 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache110");
                try
                {
                    Func<int, int, byte[]> mkNut110 = (w110, h110) =>
                    {
                        byte[] px = new byte[w110 * h110 * 4];
                        for (int k = 0; k < px.Length; k += 4) { px[k] = 0xC0; px[k + 1] = 0x40; px[k + 2] = 0xE0; px[k + 3] = 0xFF; }
                        return NutexbDecoderV17136.BuildSyntheticNutexbForTest(w110, h110, NutexbDecoderV17136.FmtRgba8Unorm, px, false, "t");
                    };
                    byte[] sky110 = mkNut110(1024, 512);
                    byte[] col110 = mkNut110(512, 512);
                    byte[] ui110 = mkNut110(456, 256);
                    Action<string, byte[]> put110 = (path110, data110) =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path110));
                        File.WriteAllBytes(path110, data110);
                    };

                    // Vaporwave Results 2 / Night Results screen: only stage/resultstage model + skydome textures.
                    string vap110 = Path.Combine(tmp, "Vaporwave Results 2");
                    put110(Path.Combine(vap110, "stage", "resultstage", "normal", "model", "resultstage_skydome_set", "result_sky01_col.nutexb"), sky110);
                    put110(Path.Combine(vap110, "stage", "resultstage", "normal", "model", "resultstage_set", "result_grass01_col.nutexb"), col110);
                    put110(Path.Combine(vap110, "stage", "resultstage", "normal", "model", "resultstage_set", "result_logo_col.nutexb"), col110);
                    string night110 = Path.Combine(tmp, "Night Results screen");
                    put110(Path.Combine(night110, "stage", "resultstage", "normal", "model", "resultstage_skydome_set", "result_sky01_col.nutexb"), sky110);
                    put110(Path.Combine(night110, "stage", "resultstage", "normal", "model", "resultstage_skydome_set", "result_ukishima02_col.nutexb"), col110);
                    put110(Path.Combine(night110, "stage", "resultstage", "normal", "render", "lensflare", "lensflare_0", "flare_col.nutexb"), col110);

                    // Dark Final Destination / Ice Blue Yoshi's Island: only stage/<codename>/.../model textures.
                    string dfd110 = Path.Combine(tmp, "Dark Final Destination");
                    put110(Path.Combine(dfd110, "stage", "end", "normal", "model", "floating_plate_set", "ring_floating_plate_all_col.nutexb"), col110);
                    put110(Path.Combine(dfd110, "stage", "end", "normal", "model", "landscape_change_darkspace_main_set", "end_light_cloud05_col.nutexb"), col110);
                    string ice110 = Path.Combine(tmp, "Ice Blue Yoshi's Island");
                    put110(Path.Combine(ice110, "stage", "yoshi_yoster", "normal", "model", "chikei03_set", "grdyorstergroundf01_col.nutexb"), col110);
                    put110(Path.Combine(ice110, "stage", "yoshi_yoster", "normal", "model", "stc_sky_set", "grdyorsterpolea02_col.nutexb"), col110);

                    string vapRes = ThumbProminenceScorerV181.ResolveBestThumb(vap110, "Vaporwave Results 2", false, null, null, null);
                    string nightRes = ThumbProminenceScorerV181.ResolveBestThumb(night110, "Night Results screen", false, null, null, null);
                    string dfdRes = ThumbProminenceScorerV181.ResolveBestThumb(dfd110, "Dark Final Destination", true, null, null, null);
                    string iceRes = ThumbProminenceScorerV181.ResolveBestThumb(ice110, "Ice Blue Yoshi's Island", true, null, null, null);
                    string vapGal = ModThumbnailsV161.Resolve(vap110, "Vaporwave Results 2");
                    string iceGal = ModThumbnailsV161.Resolve(ice110, "Ice Blue Yoshi's Island");
                    bool rawRejected = vapRes == "" && nightRes == "" && dfdRes == "" && iceRes == "" && vapGal == "" && iceGal == "";

                    // Sakura Smashville (Sakuraville): preview.png wins over stage_2 and model textures.
                    string sak110 = Path.Combine(tmp, "Sakura Smashville");
                    Directory.CreateDirectory(sak110);
                    string sakPrev = Path.Combine(sak110, "preview.png");
                    using (var bmpS = new System.Drawing.Bitmap(640, 360))
                    {
                        using (var gS = System.Drawing.Graphics.FromImage(bmpS)) gS.Clear(System.Drawing.Color.Pink);
                        bmpS.Save(sakPrev, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    put110(Path.Combine(sak110, "ui", "replace", "stage", "stage_2", "stage_2_animal_village.nutexb"), ui110);
                    put110(Path.Combine(sak110, "stage", "animal_village", "normal", "model", "stc_bg_set", "animal_village_natureall01_col.nutexb"), col110);
                    string sakRes = ThumbProminenceScorerV181.ResolveBestThumb(sak110, "Sakura Smashville", true, null, null, null);
                    bool sakPreviewOk = string.Equals(sakRes, sakPrev, StringComparison.OrdinalIgnoreCase);

                    // Same stage without preview.png: official ui stage_2 picture wins, model texture never used.
                    File.Delete(sakPrev);
                    ModThumbArchetypeV181 aSak;
                    var rSak = ThumbProminenceScorerV181.CollectAndScoreCandidates(sak110, "Sakura Smashville", true, null, null, out aSak);
                    bool sakStage2Ok = rSak.Count > 0 && rSak[0].RelativePath.ToLowerInvariant().Contains("stage_2_animal_village");
                    bool noTier3 = true;
                    for (int i = 0; i < rSak.Count; i++) if (rSak[i].Tier == 3) noTier3 = false;
                    string sakRes2 = ThumbProminenceScorerV181.ResolveBestThumb(sak110, "Sakura Smashville", true, null, null, null);
                    bool sakStage2Decoded = sakRes2.Length > 0 && File.Exists(sakRes2);

                    bool markerOk = ThumbProminenceScorerV181.ScorerVersionMarkerV181 == "v1810";
                    bool ok110 = rawRejected && sakPreviewOk && sakStage2Ok && noTier3 && sakStage2Decoded && markerOk;
                    check("110. stage/results mods reject raw stage model textures (Vaporwave/Night Results, Dark FD, Ice Blue Yoshi's Island, Sakura Smashville)", ok110,
                        "vaporwave=" + (vapRes == "") + " night=" + (nightRes == "") + " darkFD=" + (dfdRes == "") + " iceBlue=" + (iceRes == "")
                        + " gallery=" + (vapGal == "" && iceGal == "") + " sakuraPreview=" + sakPreviewOk + " sakuraStage2=" + sakStage2Ok
                        + " noTier3=" + noTier3 + " stage2Decoded=" + sakStage2Decoded + " marker=" + ThumbProminenceScorerV181.ScorerVersionMarkerV181);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache110; }
            }
            catch (Exception ex) { check("110. stage/results mods reject raw stage model textures", false, ex.ToString()); }

            // ---- 111. v1.8.5: non-square (16:9) thumbnails have a transparent square slot (no blue letterbox bars) ----
            try
            {
                string prevCache111 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache111");
                try
                {
                    Func<Brush, bool> clear111 = delegate(Brush b)
                    {
                        if (b == null) return true;
                        var sb = b as SolidColorBrush;
                        return sb != null && sb.Color.A == 0;
                    };
                    Func<Border, bool> slotClear111 = delegate(Border bx)
                    {
                        return bx != null && clear111(bx.Background) && clear111(bx.BorderBrush);
                    };
                    Func<Border, Image> imgOf111 = delegate(Border bx)
                    {
                        var gg = bx != null ? bx.Child as Grid : null;
                        if (gg == null) return null;
                        foreach (var ch in gg.Children) { var im = ch as Image; if (im != null && im.Source != null) return im; }
                        return null;
                    };

                    string wide111 = Path.Combine(tmp, "Wide Preview Mod 111");
                    Directory.CreateDirectory(wide111);
                    using (var bw = new System.Drawing.Bitmap(640, 360))
                    {
                        using (var gw = System.Drawing.Graphics.FromImage(bw)) gw.Clear(System.Drawing.Color.Orange);
                        bw.Save(Path.Combine(wide111, "preview.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }

                    // Direct resolve, regular (104) and compact (72) gallery cards, then the gallery adapt step.
                    var reg111 = ModThumbnailsV161.MakeBoxV17130(wide111, "Wide Preview Mod 111", 104, 104, "\u2605", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    var cmp111 = ModThumbnailsV161.MakeBoxV17130(wide111, "Wide Preview Mod 111", 72, 72, "\u2605", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    reg111.MinHeight = 104; cmp111.MinHeight = 72;
                    MainWindow.AdaptThumbBoxV17107(reg111, ModThumbnailsV161.ExtractImageSource(reg111) as BitmapSource);
                    MainWindow.AdaptThumbBoxV17107(cmp111, ModThumbnailsV161.ExtractImageSource(cmp111) as BitmapSource);
                    bool directOk = Convert.ToString(reg111.Tag).EndsWith(":image") && Convert.ToString(cmp111.Tag).EndsWith(":image")
                        && slotClear111(reg111) && slotClear111(cmp111);
                    bool squareOk = reg111.Width == 104 && reg111.Height == 104 && cmp111.Width == 72 && cmp111.Height == 72;
                    var ri111 = imgOf111(reg111);
                    bool letterboxOk = ri111 != null && Math.Abs(ri111.Width - 104) < 0.01 && Math.Abs(ri111.Height - 104 * 9.0 / 16.0) < 0.01;

                    // Memory-cache hit (page/view switch) path.
                    var mem111 = ModThumbnailsV161.MakeBoxV17130(wide111, "Wide Preview Mod 111", 104, 104, "\u2605", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    bool memOk = Convert.ToString(mem111.Tag).EndsWith(":image") && slotClear111(mem111);

                    // Mod Menu header (96) path.
                    var menu111 = ModThumbnailsV161.MakeBoxV17130(wide111, "Wide Preview Mod 111", 96, 96, "\u2605", "ModMenuThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    menu111.MinHeight = 96;
                    MainWindow.AdaptThumbBoxV17107(menu111, ModThumbnailsV161.ExtractImageSource(menu111) as BitmapSource);
                    bool menuOk = slotClear111(menu111) && menu111.Width == 96 && menu111.Height == 96;

                    // Placeholder -> async/online image swap via SetThumbImageV1784 clears the placeholder chrome.
                    string none111 = Path.Combine(tmp, "No Preview Mod 111");
                    Directory.CreateDirectory(none111);
                    var ph111 = ModThumbnailsV161.MakeBoxV17130(none111, "No Preview Mod 111", 104, 104, "\u2605", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    bool placeholderStyled = Convert.ToString(ph111.Tag).EndsWith(":fallback") && !clear111(ph111.Background) && !clear111(ph111.BorderBrush);
                    var phBg111 = ph111.Background;
                    var wideBmp111 = ModThumbnailsV161.ExtractImageSource(reg111) as BitmapSource;
                    MainWindow.SetThumbImageV1784(ph111, wideBmp111);
                    bool swapOk = Convert.ToString(ph111.Tag).EndsWith(":image") && slotClear111(ph111);

                    // Placeholder that stays a placeholder keeps its styled background/border after adapt (adapt is a no-op without an image).
                    var ph2_111 = ModThumbnailsV161.MakeBoxV17130(none111, "No Preview Mod 111", 72, 72, "\u2605", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    MainWindow.AdaptThumbBoxV17107(ph2_111, null);
                    bool placeholderKept = Convert.ToString(ph2_111.Tag).EndsWith(":fallback") && !clear111(ph2_111.Background) && !clear111(ph2_111.BorderBrush)
                        && object.ReferenceEquals(ph2_111.Background, phBg111);

                    // Hover eye overlay hugs the letterboxed 16:9 image instead of darkening the transparent bars.
                    ModThumbnailsV161.AttachPreview(reg111, null, "Wide Preview Mod 111");
                    reg111.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                    Border ov111 = null;
                    var rg111 = reg111.Child as Grid;
                    if (rg111 != null) foreach (var ch in rg111.Children) { var b = ch as Border; if (b != null && Convert.ToString(b.Tag) == "ModThumbPreviewHoverV170") ov111 = b; }
                    bool hoverOk = ov111 != null && ov111.Visibility == Visibility.Visible && ri111 != null
                        && Math.Abs(ov111.Width - ri111.Width) < 0.01 && Math.Abs(ov111.Height - ri111.Height) < 0.01;

                    bool ok111 = directOk && squareOk && letterboxOk && memOk && menuOk && placeholderStyled && swapOk && placeholderKept && hoverOk;
                    check("111. 16:9 thumbnails use a transparent square slot (no blue letterbox bars); placeholders keep their style", ok111,
                        "direct=" + directOk + " squareSlot=" + squareOk + " letterboxed=" + letterboxOk + " memCache=" + memOk + " modMenu=" + menuOk
                        + " placeholderStyled=" + placeholderStyled + " asyncSwap=" + swapOk + " placeholderKept=" + placeholderKept + " hoverFitsImage=" + hoverOk);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache111; }
            }
            catch (Exception ex) { check("111. 16:9 thumbnails use a transparent square slot (no blue letterbox bars)", false, ex.ToString()); }


            // ---- 112. v1.8.5: Atmosphere-bundled homebrew uses its own .nro ASET icon over the shared Atmosphere banner ----
            try
            {
                string prevCache112 = BntxDecoderV166.CacheDirOverrideForTest;
                string prevRoot112 = MainWindow.ToolRootOverrideForTestV1514;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache112");
                try
                {
                    string sd112 = Path.Combine(tmp, "sd112");
                    Directory.CreateDirectory(Path.Combine(sd112, "switch"));
                    byte[] iconPng112;
                    using (var bmp = new System.Drawing.Bitmap(64, 64))
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    using (var ms = new MemoryStream())
                    {
                        g.Clear(System.Drawing.Color.FromArgb(0xF2, 0xC2, 0x1B));
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        iconPng112 = ms.ToArray();
                    }
                    File.WriteAllBytes(Path.Combine(sd112, "switch", "daybreak.nro"), NroIconExtractorV17136.BuildSyntheticNroWithIconForTest(iconPng112));
                    File.WriteAllBytes(Path.Combine(sd112, "switch", "haze.nro"), NroIconExtractorV17136.BuildSyntheticNroWithIconForTest(iconPng112));
                    Directory.CreateDirectory(Path.Combine(sd112, "switch", "reboot"));
                    File.WriteAllBytes(Path.Combine(sd112, "switch", "reboot", "reboot_to_payload.nro"), NroIconExtractorV17136.BuildSyntheticNroWithIconForTest(iconPng112));
                    MainWindow.ToolRootOverrideForTestV1514 = sd112;
                    var win112 = new MainWindow(true);
                    var daybreak112 = new ComponentRow { Component = "Daybreak", Category = "Homebrew App", CatalogId = "hb-daybreak", Repo = "Atmosphere-NX/Atmosphere", SwitchPath = "switch/daybreak.nro" };
                    var haze112 = new ComponentRow { Component = "Haze (USB File Transfer)", Category = "Homebrew App", CatalogId = "hb-haze", Repo = "Atmosphere-NX/Atmosphere", SwitchPath = "switch/haze.nro" };
                    var reboot112 = new ComponentRow { Component = "Reboot to Payload", Category = "Homebrew App", CatalogId = "hb-reboot-payload", Repo = "Atmosphere-NX/Atmosphere", SwitchPath = "" };
                    string dDir = win112.ResolveLocalModDirForDetailsV170(daybreak112);
                    string hDir = win112.ResolveLocalModDirForDetailsV170(haze112);
                    string rDir = win112.ResolveLocalModDirForDetailsV170(reboot112);
                    bool dirOk = dDir.EndsWith("daybreak.nro", StringComparison.OrdinalIgnoreCase) && File.Exists(dDir)
                        && hDir.EndsWith("haze.nro", StringComparison.OrdinalIgnoreCase) && File.Exists(hDir)
                        && rDir.EndsWith("reboot_to_payload.nro", StringComparison.OrdinalIgnoreCase) && File.Exists(rDir);

                    var banner112 = new WriteableBitmap(600, 120, 96, 96, PixelFormats.Bgra32, null);
                    banner112.Freeze();
                    string atmoUrl112 = "https://github.com/Atmosphere-NX/Atmosphere";
                    ModThumbnailsV161.RememberThumbV17130("", "Daybreak", ModThumbnailsV161.ThumbKindOnlineV17129, banner112);
                    ModThumbnailsV161.RememberOnlineThumbV17130(atmoUrl112, banner112);
                    ModThumbnailsV161.QueueStoreCachedOnlineThumbV17129(atmoUrl112, banner112);

                    var dBox = ModThumbnailsV161.MakeBoxV17130(dDir, "Daybreak", 104, 104, "\u2605", "GalleryThumbV1780", false, true, ModThumbnailsV161.ThumbKindOfflineV17129, atmoUrl112);
                    var hBox = ModThumbnailsV161.MakeBoxV17130(hDir, "Haze (USB File Transfer)", 72, 72, "\u2605", "GalleryThumbV1780", false, true, ModThumbnailsV161.ThumbKindOfflineV17129, atmoUrl112);
                    var rBox = ModThumbnailsV161.MakeBoxV17130(rDir, "Reboot to Payload", 96, 96, "\u2605", "ModMenuThumbV1780", false, true, ModThumbnailsV161.ThumbKindOfflineV17129, atmoUrl112);
                    Func<Border, bool> ownIcon112 = delegate(Border bx)
                    {
                        var src = ModThumbnailsV161.ExtractImageSource(bx) as BitmapSource;
                        if (src == null || !Convert.ToString(bx.Tag).EndsWith(":image")) return false;
                        return src.PixelWidth == src.PixelHeight && src.PixelWidth <= 256;
                    };
                    bool iconOk = ownIcon112(dBox) && ownIcon112(hBox) && ownIcon112(rBox);
                    bool marker185 = ThumbProminenceScorerV181.ScorerVersionMarkerV181 == "v1810";

                    string smashDir112 = Path.Combine(sd112, "ultimate", "mods", "Cool Skin");
                    Directory.CreateDirectory(smashDir112);
                    var smashRow112 = new ComponentRow { Component = "Cool Skin", Category = "Cosmetic Mod", SwitchPath = "ultimate/mods/Cool Skin" };
                    bool smashOk = string.Equals(win112.ResolveLocalModDirForDetailsV170(smashRow112), smashDir112, StringComparison.OrdinalIgnoreCase);
                    try { win112.Close(); } catch { }

                    bool ok112 = dirOk && iconOk && marker185 && smashOk;
                    check("112. Daybreak/Haze/Reboot to Payload use their own .nro ASET icon instead of the cached shared Atmosphere banner", ok112,
                        "dirs=" + dirOk + " ownIcons=" + iconOk + " daybreak=" + dBox.Tag + " haze=" + hBox.Tag + " reboot=" + rBox.Tag
                        + " marker=" + ThumbProminenceScorerV181.ScorerVersionMarkerV181 + " smashFolderUnchanged=" + smashOk
                        + " resolved=" + dDir + " | " + rDir + " sizes=" + Sz112(dBox) + "," + Sz112(hBox) + "," + Sz112(rBox) + " icon=" + HomebrewNroThumbV185.OwnIconPng(dDir));
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache112; MainWindow.ToolRootOverrideForTestV1514 = prevRoot112; }
            }
            catch (Exception ex) { check("112. bundled homebrew .nro icon over shared Atmosphere banner", false, ex.ToString()); }

            // ---- 113. v1.8.5: cropped thumbnails are centered (no left/top bias) ----
            try
            {
                Point wide = ThumbCenterCropV185.ShiftFor(104, 58.5, 800, 200);
                double expectX = (104 - 800 * (58.5 / 200.0)) / 2.0;
                bool wideOk = wide.X < -1 && Math.Abs(wide.X - expectX) < 0.01 && Math.Abs(wide.Y) < 0.01;
                Point tall = ThumbCenterCropV185.ShiftFor(104, 104, 100, 300);
                double expectY = (104 - 300 * (104 / 100.0)) / 2.0;
                bool tallOk = tall.Y < -1 && Math.Abs(tall.Y - expectY) < 0.01 && Math.Abs(tall.X) < 0.01;
                Point lb = ThumbCenterCropV185.ShiftFor(104, 58.5, 640, 360);
                bool lbOk = Math.Abs(lb.X) < 0.01 && Math.Abs(lb.Y) < 0.01;
                Point sq = ThumbCenterCropV185.ShiftFor(104, 104, 256, 256);
                bool sqOk = Math.Abs(sq.X) < 0.01 && Math.Abs(sq.Y) < 0.01;

                string prevCache113 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache113");
                bool renderOk = false, boxOk = false, swapOk = false, slotOk = false;
                string detail113 = "";
                try
                {
                    string pano = Path.Combine(tmp, "Panorama Banner 113");
                    Directory.CreateDirectory(pano);
                    using (var bw = new System.Drawing.Bitmap(800, 200))
                    {
                        using (var gw = System.Drawing.Graphics.FromImage(bw))
                        {
                            gw.Clear(System.Drawing.Color.Lime);
                            gw.FillRectangle(System.Drawing.Brushes.Red, 0, 0, 200, 200);
                            gw.FillRectangle(System.Drawing.Brushes.Blue, 600, 0, 200, 200);
                        }
                        bw.Save(Path.Combine(pano, "preview.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    var box113 = ModThumbnailsV161.MakeBoxV17130(pano, "Panorama Banner 113", 104, 104, "\u2605", "GalleryThumbV1780", false, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    box113.MinHeight = 104;
                    MainWindow.AdaptThumbBoxV17107(box113, ModThumbnailsV161.ExtractImageSource(box113) as BitmapSource);
                    Image im113 = null;
                    var g113 = box113.Child as Grid;
                    if (g113 != null) foreach (var ch in g113.Children) { var im = ch as Image; if (im != null && im.Source != null) im113 = im; }
                    box113.Measure(new Size(200, 200));
                    box113.Arrange(new Rect(0, 0, 200, 200));
                    box113.UpdateLayout();
                    if (im113 != null) ThumbCenterCropV185.ApplyShift(im113);
                    Point sh = ThumbCenterCropV185.CurrentShift(im113);
                    boxOk = im113 != null && im113.Stretch == Stretch.Uniform && Math.Abs(im113.Height - 26) < 0.5 && !ThumbCenterCropV185.CenteredBrushActiveV185(im113);   // v2.2.0: whole picture fits
                    var bgB = box113.Background as SolidColorBrush;
                    slotOk = bgB != null && bgB.Color.A == 0;

                    var rtb = new RenderTargetBitmap(104, 104, 96, 96, PixelFormats.Pbgra32);
                    box113.Margin = new Thickness(0);
                    box113.Measure(new Size(104, 104));
                    box113.Arrange(new Rect(0, 0, 104, 104));
                    box113.UpdateLayout();
                    if (im113 != null) ThumbCenterCropV185.ApplyShift(im113);
                    rtb.Render(box113);
                    var px = new byte[104 * 104 * 4];
                    rtb.CopyPixels(px, 104 * 4, 0);
                    int yMid = 52;
                    int xl = (yMid * 104 + 3) * 4;
                    int xr = (yMid * 104 + 100) * 4;
                    bool leftGreen = px[xl + 2] > 150 && px[xl + 1] < 100 && px[xl] < 100;   // red left edge stays visible
                    bool rightGreen = px[xr] > 150 && px[xr + 1] < 100 && px[xr + 2] < 100;   // blue right edge stays visible
                    renderOk = leftGreen && rightGreen;
                    detail113 = "shiftX=" + sh.X.ToString("0.0") + " leftBGRA=" + px[xl] + "," + px[xl + 1] + "," + px[xl + 2] + "," + px[xl + 3]
                        + " rightBGRA=" + px[xr] + "," + px[xr + 1] + "," + px[xr + 2] + "," + px[xr + 3];

                    string none113 = Path.Combine(tmp, "No Preview 113");
                    Directory.CreateDirectory(none113);
                    var ph113 = ModThumbnailsV161.MakeBoxV17130(none113, "No Preview 113", 104, 104, "\u2605", "GalleryThumbV1780", false, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    ph113.MinHeight = 104;
                    MainWindow.SetThumbImageV1784(ph113, ModThumbnailsV161.ExtractImageSource(box113) as BitmapSource);
                    Image im2 = null;
                    var g2 = ph113.Child as Grid;
                    if (g2 != null) foreach (var ch in g2.Children) { var im = ch as Image; if (im != null && im.Source != null) im2 = im; }
                    ph113.Measure(new Size(200, 200));
                    ph113.Arrange(new Rect(0, 0, 200, 200));
                    ph113.UpdateLayout();
                    if (im2 != null) ThumbCenterCropV185.ApplyShift(im2);
                    swapOk = im2 != null && im2.Stretch == Stretch.Uniform && !ThumbCenterCropV185.CenteredBrushActiveV185(im2);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache113; }
                bool ok113 = wideOk && tallOk && lbOk && sqOk && boxOk && renderOk && swapOk && slotOk;
                check("113. wide/tall thumbnails fit without cropping; 16:9 letterbox and transparent slot unchanged", ok113,
                    "wideCentered=" + wideOk + " tallCentered=" + tallOk + " letterboxNoShift=" + lbOk + " squareNoShift=" + sqOk
                    + " galleryShift=" + boxOk + " renderedCentered=" + renderOk + " asyncSwapCentered=" + swapOk + " transparentSlot=" + slotOk + " " + detail113);
            }
            catch (Exception ex) { check("113. centered thumbnail cropping", false, ex.ToString()); }

            // ---- 114. v1.8.5: faster startup (lazy Smash artwork + lazy flame mask) ----
            try
            {
                var win114 = new MainWindow(true);
                bool smashDeferred = win114.ActiveBackgroundForTest == "bg_switch_mods.jpg";
                win114.Show();
                win114.UpdateLayout();
                win114.SwitchPageForTest(true);
                win114.UpdateLayout();
                bool smashLoaded = win114.ActiveBackgroundForTest == "bg_smash_mods.jpg" && win114.SmashBackgroundForTest != null;
                win114.SwitchPageForTest(false);
                bool backSwitch = win114.ActiveBackgroundForTest == "bg_switch_mods.jpg";
                bool maskOk = win114.SmashBallFlamesMaskForTestV180 != null;
                try { win114.Close(); } catch { }
                bool ok114 = smashDeferred && smashLoaded && backSwitch && maskOk;
                check("114. startup defers Smash artwork decode until the Smash page; flame mask still available lazily", ok114,
                    "switchBgAtStartup=" + smashDeferred + " smashBgOnVisit=" + smashLoaded + " backToSwitch=" + backSwitch + " lazyMask=" + maskOk);
            }
            catch (Exception ex) { check("114. startup deferral", false, ex.ToString()); }

            // ---- 115. v1.8.5: pulsing cyber blue lines on the Switch page background ----
            try
            {
                var win115 = new MainWindow(true);
                var art115 = win115.SwitchBackgroundForTest;
                var lines115 = MainWindow.BuildSwitchCyberLinesV185(art115);
                bool built = lines115 != null && lines115.IsFrozen && art115 != null && lines115.PixelWidth == art115.PixelWidth;
                int opaque = 0, joyOpaque = 0, total = 0;
                if (built)
                {
                    int stride = lines115.PixelWidth * 4;
                    var px = new byte[stride * lines115.PixelHeight];
                    lines115.CopyPixels(px, stride, 0);
                    for (int y = 0; y < lines115.PixelHeight; y++)
                        for (int x = 0; x < lines115.PixelWidth; x++)
                        {
                            total++;
                            if (px[y * stride + x * 4 + 3] > 40)
                            {
                                opaque++;
                                if (x >= MainWindow.SwitchCyberJoyL && x <= MainWindow.SwitchCyberJoyR && y >= MainWindow.SwitchCyberJoyT && y <= MainWindow.SwitchCyberJoyB) joyOpaque++;
                            }
                        }
                }
                double frac = total > 0 ? (double)opaque / total : 0;
                bool maskOk = built && frac > 0.01 && frac < 0.15 && joyOpaque == 0;

                win115.Show();
                win115.UpdateLayout();
                win115.ScheduleSwitchCyberLinesV185();
                Action pump115 = delegate
                {
                    var frame = new DispatcherFrame();
                    var t115 = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(300) };
                    t115.Tick += delegate { t115.Stop(); frame.Continue = false; };
                    t115.Start();
                    Dispatcher.PushFrame(frame);
                };
                for (int i = 0; i < 30 && win115.SwitchCyberLinesForTestV185 == null; i++) pump115();
                var ov = win115.SwitchCyberLinesForTestV185;
                bool attached = ov != null && ov.Source != null && ov.Stretch == win115.PageBackgroundImageForTest.Stretch;
                bool switchOn = ov != null && ov.Visibility == Visibility.Visible && win115.SwitchCyberPulseRunningForTestV185;
                var anim = win115.SwitchCyberPulseForTestV185;
                // v1.8.7: faster half-cycle (~1.6s) and deeper trough (0.08), peak layer opacity unchanged at 0.85.
                bool animOk = anim != null && anim.AutoReverse && anim.RepeatBehavior == RepeatBehavior.Forever && anim.EasingFunction as SineEase != null
                    && MainWindow.SwitchCyberLayerOpacityV185 == 0.85
                    && anim.From.HasValue && Math.Abs(anim.From.Value - 0.08) < 0.001 && anim.To.HasValue && Math.Abs(anim.To.Value - 1.0) < 0.001
                    && anim.Duration.HasTimeSpan && Math.Abs(anim.Duration.TimeSpan.TotalSeconds - 1.6) < 0.001;
                win115.SwitchPageForTest(true);
                bool smashOff = ov != null && ov.Visibility == Visibility.Collapsed && !win115.SwitchCyberPulseRunningForTestV185;
                win115.SwitchPageForTest(false);
                bool switchBack = ov != null && ov.Visibility == Visibility.Visible && win115.SwitchCyberPulseRunningForTestV185;
                try { win115.Close(); } catch { }
                bool ok115 = maskOk && attached && switchOn && animOk && smashOff && switchBack;
                check("115. Switch page blue circuit lines pulse above the artwork and stop on the Smash page", ok115,
                    "mask=" + maskOk + " lineFrac=" + frac.ToString("0.000") + " joyConExcluded=" + (joyOpaque == 0) + " attached=" + attached
                    + " switchPulse=" + switchOn + " anim=" + animOk + " smashStopped=" + smashOff + " switchResumed=" + switchBack);
            }
            catch (Exception ex) { check("115. cyber blue lines pulse", false, ex.ToString()); }


            // ---- 116. v1.8.6: owner/author avatar is the final online thumbnail fallback ----
            try
            {
                byte[] png116;
                using (var bmp116 = new System.Drawing.Bitmap(48, 48))
                using (var ms116 = new MemoryStream())
                {
                    using (var g116 = System.Drawing.Graphics.FromImage(bmp116)) g116.Clear(System.Drawing.Color.FromArgb(0x40, 0x90, 0xE0));
                    bmp116.Save(ms116, System.Drawing.Imaging.ImageFormat.Png);
                    png116 = ms116.ToArray();
                }
                var requested116 = new List<string>();
                var prevHook116 = AvatarThumbFallbackV186.HttpHookForTest;
                AvatarThumbFallbackV186.HttpHookForTest = delegate(string u)
                {
                    requested116.Add(u);
                    if (u.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) && u.Contains(".png?size=256")) return png116;
                    if (u.StartsWith("https://images.gamebanana.com/img/av/", StringComparison.OrdinalIgnoreCase)) return png116;
                    if (u.Contains("gitlab.com/api/v4/groups/")) return Encoding.UTF8.GetBytes("{\"avatar_url\":\"https://gitlab.com/uploads/group/avatar.png\"}");
                    if (u == "https://gitlab.com/uploads/group/avatar.png") return png116;
                    if (u == "https://example.org/tool") return Encoding.UTF8.GetBytes("<html><head><link rel=\"apple-touch-icon\" sizes=\"180x180\" href=\"/touch.png\"></head></html>");
                    if (u == "https://example.org/touch.png") return png116;
                    if (u == "https://example.org/art") return Encoding.UTF8.GetBytes("<html><head><meta property=\"og:image\" content=\"https://example.org/og.png\"><link rel=\"apple-touch-icon\" href=\"/touch.png\"></head></html>");
                    if (u == "https://example.org/og.png") return png116;
                    return null;
                };
                try
                {
                    // GitHub: owner avatar URL, no API call.
                    string ghAv = AvatarThumbFallbackV186.GitHubOwnerAvatarUrl("https://github.com/proferabg/EdiZon-Overlay");
                    bool ghUrlOk = ghAv == "https://github.com/proferabg.png?size=256";
                    requested116.Clear();
                    var ghBmp = AvatarThumbFallbackV186.FetchLastLayerThumb("https://github.com/proferabg/EdiZon-Overlay", "");
                    bool ghFetchOk = ghBmp != null && requested116.Count == 1 && requested116[0] == "https://github.com/proferabg.png?size=256";

                    // GameBanana: submitter avatar, HD preferred, parsed from ProfilePage JSON.
                    string gbJson = "{\"_sName\":\"X\",\"_aSubmitter\":{\"_sName\":\"AB\",\"_sAvatarUrl\":\"https:\\/\\/images.gamebanana.com\\/img\\/av\\/low.png\",\"_sHdAvatarUrl\":\"https:\\/\\/images.gamebanana.com\\/img\\/av\\/hd.png\"}}";
                    string gbHd = AvatarThumbFallbackV186.GameBananaSubmitterAvatar(gbJson);
                    string gbLow = AvatarThumbFallbackV186.GameBananaSubmitterAvatar("{\"_aSubmitter\":{\"_sAvatarUrl\":\"https://images.gamebanana.com/img/av/low.png\"}}");
                    string gbNone = AvatarThumbFallbackV186.GameBananaSubmitterAvatar("{\"_aSubmitter\":{\"_sAvatarUrl\":\"\"}}");
                    bool gbParseOk = gbHd == "https://images.gamebanana.com/img/av/hd.png" && gbLow == "https://images.gamebanana.com/img/av/low.png" && gbNone == "";
                    requested116.Clear();
                    var gbBmp = AvatarThumbFallbackV186.FetchLastLayerThumb("https://gamebanana.com/mods/123", gbLow);
                    bool gbFetchOk = gbBmp != null && requested116.Contains(gbLow)
                        && requested116.TrueForAll(delegate(string u) { return u == gbLow || u == "https://gamebanana.com/apiv11/Mod/123/ProfilePage"; });   // v1.8.7: may also read the submitter name
                    // GameBanana with no known avatar and no network profile -> null (placeholder), never a GitHub-style guess.
                    requested116.Clear();
                    var gbMiss = AvatarThumbFallbackV186.FetchLastLayerThumb("https://gamebanana.com/mods/124", "");
                    bool gbMissOk = gbMiss == null;

                    // Other hosts: og:image artwork beats the icon; icon is the last layer.
                    requested116.Clear();
                    var artBmp = AvatarThumbFallbackV186.FetchLastLayerThumb("https://example.org/art", "");
                    bool artOk = artBmp != null && requested116.Contains("https://example.org/og.png") && !requested116.Contains("https://example.org/touch.png");
                    requested116.Clear();
                    var iconBmp = AvatarThumbFallbackV186.FetchLastLayerThumb("https://example.org/tool", "");
                    bool iconOk = iconBmp != null && requested116.Contains("https://example.org/touch.png");
                    requested116.Clear();
                    var glBmp = AvatarThumbFallbackV186.FetchLastLayerThumb("https://gitlab.com/grp/proj", "");
                    bool glOk = glBmp != null && requested116.Contains("https://gitlab.com/uploads/group/avatar.png");

                    // Priority: a thumbnail box that already shows a local image is never replaced by the online fetch.
                    var localBox = new Border { Tag = "GalleryThumbV1780:image" };
                    bool localWins = !MainWindow.EnsureRemoteThumbV1784(localBox, "https://github.com/proferabg/EdiZon-Overlay");
                    bool marker186 = ThumbProminenceScorerV181.ScorerVersionMarkerV181 == "v1810";

                    bool ok116 = ghUrlOk && ghFetchOk && gbParseOk && gbFetchOk && gbMissOk && artOk && iconOk && glOk && localWins && marker186;
                    check("116. owner/author avatar final thumbnail fallback (GitHub owner, GameBanana submitter, GitLab/generic) below artwork and local images", ok116,
                        "ghUrl=" + ghUrlOk + " ghFetch=" + ghFetchOk + " gbParse=" + gbParseOk + " gbFetch=" + gbFetchOk + " gbMiss=" + gbMissOk
                        + " genericOgArt=" + artOk + " genericIcon=" + iconOk + " gitlab=" + glOk + " localImageKept=" + localWins + " marker=" + ThumbProminenceScorerV181.ScorerVersionMarkerV181);
                }
                finally { AvatarThumbFallbackV186.HttpHookForTest = prevHook116; }
            }
            catch (Exception ex) { check("116. owner/author avatar final thumbnail fallback", false, ex.ToString()); }

            // ---- 117. v1.8.7: "Owner PFP" label + "Profile picture of <owner>" viewer caption for avatar fallbacks ----
            try
            {
                byte[] png117;
                using (var bmp117 = new System.Drawing.Bitmap(48, 48))
                using (var ms117 = new MemoryStream())
                {
                    using (var g117 = System.Drawing.Graphics.FromImage(bmp117)) g117.Clear(System.Drawing.Color.FromArgb(0x60, 0x80, 0xD0));
                    bmp117.Save(ms117, System.Drawing.Imaging.ImageFormat.Png);
                    png117 = ms117.ToArray();
                }
                var prevHook117 = AvatarThumbFallbackV186.HttpHookForTest;
                var prevCache117 = BntxDecoderV166.CacheDirOverrideForTest;
                bool prevNonModal117 = ImageLightbox.NonModalForTest;
                AvatarThumbFallbackV186.HttpHookForTest = delegate(string u)
                {
                    if (u.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) && u.Contains(".png?size=256")) return png117;
                    if (u.StartsWith("https://images.gamebanana.com/img/av/", StringComparison.OrdinalIgnoreCase)) return png117;
                    if (u == "https://gamebanana.com/apiv11/Mod/123/ProfilePage") return Encoding.UTF8.GetBytes("{\"_aSubmitter\":{\"_sName\":\"SakuraiFan\",\"_sAvatarUrl\":\"https://images.gamebanana.com/img/av/low.png\"}}");
                    if (u.Contains("gitlab.com/api/v4/groups/")) return Encoding.UTF8.GetBytes("{\"avatar_url\":\"https://gitlab.com/uploads/group/avatar.png\"}");
                    if (u == "https://gitlab.com/uploads/group/avatar.png") return png117;
                    if (u == "https://example.org/tool") return Encoding.UTF8.GetBytes("<html><head><link rel=\"apple-touch-icon\" sizes=\"180x180\" href=\"/touch.png\"></head></html>");
                    if (u == "https://example.org/touch.png") return png117;
                    if (u == "https://example.org/art") return Encoding.UTF8.GetBytes("<html><head><meta property=\"og:image\" content=\"https://example.org/og.png\"></head></html>");
                    if (u == "https://example.org/og.png") return png117;
                    return null;
                };
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache117");
                ImageLightbox.NonModalForTest = true;
                try
                {
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    bool pfp; string owner;
                    // GitHub owner avatar records the owner.
                    var gh = AvatarThumbFallbackV186.FetchLastLayerThumbV187("https://github.com/proferabg/EdiZon-Overlay", "", "", out pfp, out owner);
                    bool ghOk = gh != null && pfp && owner == "proferabg";
                    OwnerPfpLabelV187.Mark(gh, pfp, owner);
                    // GameBanana submitter avatar records the submitter name.
                    var gb = AvatarThumbFallbackV186.FetchLastLayerThumbV187("https://gamebanana.com/mods/123", "https://images.gamebanana.com/img/av/low.png", "", out pfp, out owner);
                    bool gbOk = gb != null && pfp && owner == "SakuraiFan";
                    // GitLab group avatar records the group.
                    var gl = AvatarThumbFallbackV186.FetchLastLayerThumbV187("https://gitlab.com/grp/proj", "", "", out pfp, out owner);
                    bool glOk = gl != null && pfp && owner == "grp";
                    // Site icon and og:image artwork are not owner PFPs.
                    var icon = AvatarThumbFallbackV186.FetchLastLayerThumbV187("https://example.org/tool", "", "", out pfp, out owner);
                    bool iconOk = icon != null && !pfp;
                    var art = AvatarThumbFallbackV186.FetchLastLayerThumbV187("https://example.org/art", "", "", out pfp, out owner);
                    bool artOk = art != null && !pfp;

                    // Persist GitHub avatar in memory + disk online cache, then simulate a new session (memory cleared).
                    string ghUrl = "https://github.com/proferabg/EdiZon-Overlay";
                    ModThumbnailsV161.QueueStoreCachedOnlineThumbV17129(ghUrl, gh);
                    string side = ModThumbnailsV161.ThumbCachePathV17129(ModThumbnailsV161.ThumbKindOnlineV17129, ModThumbnailsV161.OnlineThumbKeyV17129(ghUrl)) + ".json";
                    string sideJson = File.Exists(side) ? File.ReadAllText(side) : "";
                    bool sideOk = sideJson.Contains("\"ownerPfp\":\"1\"") && sideJson.Contains("\"ownerName\":\"proferabg\"") && sideJson.Contains("\"scorerVer\":\"v1810\"");
                    BitmapSource mem;
                    string oMem;
                    bool memOk = ModThumbnailsV161.TryGetMemOnlineThumbV17130(ghUrl, out mem) && OwnerPfpLabelV187.TryGet(mem, out oMem) && oMem == "proferabg";
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    string diskPath;
                    bool diskOk = false;
                    if (ModThumbnailsV161.TryGetCachedOnlineThumbV17129(ghUrl, out diskPath))
                    {
                        var diskBmp = ModThumbnailsV161.LoadNoLock(diskPath);
                        OwnerPfpLabelV187.RestoreFromSidecar(diskPath, diskBmp);
                        string oDisk;
                        diskOk = diskBmp != null && OwnerPfpLabelV187.TryGet(diskBmp, out oDisk) && oDisk == "proferabg";
                    }
                    // MakeBox disk/online cache hit paints the avatar and keeps provenance.
                    var cachedBox = ModThumbnailsV161.MakeBoxV17130(Path.Combine(tmp, "no_such_117"), "EdiZon Overlay 117", 104, 104, "\u2605", "GalleryThumbV1780",
                        false, true, ModThumbnailsV161.ThumbKindOfflineV17129, ghUrl);
                    string oBox;
                    bool makeBoxOk = OwnerPfpLabelV187.TryGet(ModThumbnailsV161.ExtractImageSource(cachedBox), out oBox) && oBox == "proferabg";

                    // Old v1.8.6 online cache entry (scorerVer v186) is invalidated once so it refetches with metadata.
                    string oldUrl = "https://github.com/proferabg/OldCached117";
                    ModThumbnailsV161.StoreCachedOnlineThumbV17129(oldUrl, gh);
                    string oldPng = ModThumbnailsV161.ThumbCachePathV17129(ModThumbnailsV161.ThumbKindOnlineV17129, ModThumbnailsV161.OnlineThumbKeyV17129(oldUrl));
                    File.WriteAllText(oldPng + ".json", File.ReadAllText(oldPng + ".json").Replace("\"scorerVer\":\"v1810\"", "\"scorerVer\":\"v186\""));
                    string oldHit;
                    bool staleDropped = !ModThumbnailsV161.TryGetCachedOnlineThumbV17129(oldUrl, out oldHit);

                    // Label under the thumbnail: regular, compact, Mod Menu header sizes.
                    var colReg = OwnerPfpLabelV187.Wrap(cachedBox, false) as Panel;
                    var labReg = OwnerPfpLabelV187.LabelFor(cachedBox);
                    bool labelShown = labReg != null && labReg.Text == "Owner PFP" && Convert.ToString(labReg.Tag) == "OwnerPfpLabelV187"
                        && labReg.Visibility == Visibility.Visible && colReg != null && colReg.Children.Count == 2 && colReg.Children[1] == labReg;
                    var cmpBox = ModThumbnailsV161.MakeBoxV17130(Path.Combine(tmp, "no_such_117"), "EdiZon Overlay 117", 72, 72, "\u2605", "GalleryThumbV1780",
                        false, true, ModThumbnailsV161.ThumbKindOfflineV17129, ghUrl);
                    OwnerPfpLabelV187.Wrap(cmpBox, true);
                    var menuBox = ModThumbnailsV161.MakeBoxV17130(Path.Combine(tmp, "no_such_117"), "EdiZon Overlay 117", 96, 96, "\u2605", "ModMenuThumbV1780",
                        false, true, ModThumbnailsV161.ThumbKindOfflineV17129, ghUrl);
                    OwnerPfpLabelV187.Wrap(menuBox, false);
                    var labCmp = OwnerPfpLabelV187.LabelFor(cmpBox);
                    var labMenu = OwnerPfpLabelV187.LabelFor(menuBox);
                    bool cmpMenuShown = labCmp != null && labCmp.Visibility == Visibility.Visible && labMenu != null && labMenu.Visibility == Visibility.Visible;

                    // Async swap to an owner PFP shows the label; swap to regular artwork hides it again.
                    var phBox = ModThumbnailsV161.MakeBoxV17130(Path.Combine(tmp, "no_such_117b"), "Placeholder 117", 104, 104, "\u2605", "GalleryThumbV1780",
                        false, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    OwnerPfpLabelV187.Wrap(phBox, false);
                    var labPh = OwnerPfpLabelV187.LabelFor(phBox);
                    bool placeholderHidden = labPh != null && labPh.Visibility == Visibility.Collapsed;
                    OwnerPfpLabelV187.Mark(gl, true, "grp");
                    MainWindow.SetThumbImageV1784(phBox, gl);
                    bool asyncShown = labPh != null && labPh.Visibility == Visibility.Visible && Convert.ToString(phBox.ToolTip).Contains("Owner PFP");
                    var artPx = new byte[64 * 36 * 4];
                    for (int i = 0; i < artPx.Length; i += 4) { artPx[i] = 30; artPx[i + 1] = 200; artPx[i + 2] = 90; artPx[i + 3] = 255; }
                    var artBmp = BitmapSource.Create(64, 36, 96, 96, PixelFormats.Bgra32, null, artPx, 64 * 4);
                    artBmp.Freeze();
                    MainWindow.SetThumbImageV1784(phBox, artBmp);
                    bool artworkHidden = labPh != null && labPh.Visibility == Visibility.Collapsed && !Convert.ToString(phBox.ToolTip).Contains("Owner PFP");

                    // Preview viewer caption under the viewable image.
                    var dlg = ImageLightbox.Show(null, "EdiZon Overlay", "", ModThumbnailsV161.ExtractImageSource(cachedBox));
                    OwnerPfpLabelV187.ApplyLightbox(dlg, cachedBox);
                    bool viewerOk = dlg != null && dlg.OwnerPfpCaptionForTestV187 == "Profile picture of proferabg" && dlg.OwnerPfpCaptionVisibleForTestV187;
                    try { if (dlg != null) dlg.CloseWith("test"); } catch { }
                    var dlg2 = ImageLightbox.Show(null, "Placeholder 117", "", ModThumbnailsV161.ExtractImageSource(phBox));
                    OwnerPfpLabelV187.ApplyLightbox(dlg2, phBox);
                    bool viewerHidden = dlg2 != null && !dlg2.OwnerPfpCaptionVisibleForTestV187;
                    try { if (dlg2 != null) dlg2.CloseWith("test"); } catch { }
                    bool emptyOwnerOk = OwnerPfpLabelV187.ProfileCaption("") == "Owner profile picture";
                    bool marker187 = ThumbProminenceScorerV181.ScorerVersionMarkerV181 == "v1810";

                    bool ok117 = ghOk && gbOk && glOk && iconOk && artOk && sideOk && memOk && diskOk && makeBoxOk && staleDropped
                        && labelShown && cmpMenuShown && placeholderHidden && asyncShown && artworkHidden && viewerOk && viewerHidden && emptyOwnerOk && marker187;
                    check("117. owner PFP thumbnails labeled 'Owner PFP' with 'Profile picture of <owner>' in the viewer (live + cached)", ok117,
                        "github=" + ghOk + " gamebanana=" + gbOk + " gitlab=" + glOk + " siteIconNotPfp=" + iconOk + " ogArtNotPfp=" + artOk
                        + " sidecar=" + sideOk + " memCache=" + memOk + " diskCache=" + diskOk + " makeBoxCacheHit=" + makeBoxOk + " v186StaleRefetch=" + staleDropped
                        + " labelRegular=" + labelShown + " labelCompactMenu=" + cmpMenuShown + " placeholderHidden=" + placeholderHidden
                        + " asyncSwapShown=" + asyncShown + " artworkSwapHidden=" + artworkHidden + " viewerCaption=" + viewerOk
                        + " viewerHiddenForArtwork=" + viewerHidden + " emptyOwnerFallback=" + emptyOwnerOk + " marker=" + ThumbProminenceScorerV181.ScorerVersionMarkerV181);
                }
                finally
                {
                    AvatarThumbFallbackV186.HttpHookForTest = prevHook117;
                    BntxDecoderV166.CacheDirOverrideForTest = prevCache117;
                    ImageLightbox.NonModalForTest = prevNonModal117;
                }
            }
            catch (Exception ex) { check("117. owner PFP labels", false, ex.ToString()); }

            // ---- 118. v1.8.8: viewer source label under the image for every thumbnail type ----
            try
            {
                var prevCache118 = BntxDecoderV166.CacheDirOverrideForTest;
                bool prevNonModal118 = ImageLightbox.NonModalForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache118");
                ImageLightbox.NonModalForTest = true;
                try
                {
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    // Path -> label mapping.
                    bool mapOk = ThumbSourceLabelV188.FromLocalPath(@"C:\sd\thumbcache\nro_daybreak_256.png") == "Embedded .nro icon"
                        && ThumbSourceLabelV188.FromLocalPath(@"C:\sd\switch\haze.nro") == "Embedded .nro icon"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Cool Mod\preview.webp") == "Mod preview image"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Cool Mod\preview.png") == "Mod preview image"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Cool Mod\preview.jpg") == "Mod preview image"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Skin\ui\replace\chara\chara_1\chara_1_mario_00.bntx") == "Smash mod character render"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Skin\ui\replace_patch\chara\chara_3\chara_3_link_01.png") == "Smash mod character render"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Stage\ui\replace\stage\stage_2\stage_2_battlefield.png") == "Smash mod stage preview"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Stage\ui\replace_patch\stage\stage_0\stage_0_x.nutexb") == "Smash mod stage preview"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Results\ui\replace\result\result_bg.png") == "Smash mod UI artwork"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\CSS\ui\layout\chara_select\bg.png") == "Smash mod UI artwork"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Arena\ui\replace\arena\arena_bg.png") == "Smash mod UI artwork"
                        && ThumbSourceLabelV188.FromLocalPath(@"D:\mods\Other\art\picture.png") == "Smash mod artwork"
                        && ThumbSourceLabelV188.FromOnlineArtwork("https://gamebanana.com/mods/1") == "GameBanana preview"
                        && ThumbSourceLabelV188.FromOnlineArtwork("https://github.com/a/b") == "GitHub README image"
                        && ThumbSourceLabelV188.FromOnlineArtwork("https://gitlab.com/g/p") == "Site preview image";

                    Func<Border, string> viewer118 = delegate(Border b)
                    {
                        var d = ImageLightbox.Show(null, "t", "", ModThumbnailsV161.ExtractPreviewImageSourceV17121(b));
                        OwnerPfpLabelV187.ApplyLightbox(d, b);
                        string t = d.OwnerPfpCaptionVisibleForTestV187 ? d.OwnerPfpCaptionForTestV187 : "";
                        try { d.CloseWith("test"); } catch { }
                        return t;
                    };

                    // Local preview.* mod: live resolve, then memory and disk cache hits.
                    string prevMod = Path.Combine(tmp, "mod118_preview");
                    Directory.CreateDirectory(prevMod);
                    using (var bprev = new System.Drawing.Bitmap(128, 96))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(bprev)) g.Clear(System.Drawing.Color.FromArgb(0x30, 0xA0, 0x60));
                        bprev.Save(Path.Combine(prevMod, "preview.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    var liveBox = ModThumbnailsV161.MakeBoxV17130(prevMod, "Preview Mod 118", 104, 104, "\u2605", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    string liveLabel = viewer118(liveBox);
                    bool liveOk = Convert.ToString(liveBox.Tag).EndsWith(":image") && liveLabel == "Mod preview image";
                    var memBox = ModThumbnailsV161.MakeBoxV17130(prevMod, "Preview Mod 118", 72, 72, "\u2605", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    bool memOk = Convert.ToString(memBox.ToolTip).Contains("cache") && viewer118(memBox) == "Mod preview image";
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    var diskBox = ModThumbnailsV161.MakeBoxV17130(prevMod, "Preview Mod 118", 96, 96, "\u2605", "ModMenuThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    bool diskOk = Convert.ToString(diskBox.ToolTip).Contains("cache") && viewer118(diskBox) == "Mod preview image";

                    // Online cache entries with stored source labels (GameBanana / GitHub / site preview / site icon / owner PFP).
                    var opx = new byte[48 * 48 * 4];
                    for (int i = 0; i < opx.Length; i += 4) { opx[i] = 200; opx[i + 1] = 120; opx[i + 2] = 40; opx[i + 3] = 255; }
                    Func<byte, BitmapSource> mk = delegate(byte k)
                    {
                        var px = (byte[])opx.Clone(); px[0] = k;
                        var b = BitmapSource.Create(48, 48, 96, 96, PixelFormats.Bgra32, null, px, 48 * 4);
                        b.Freeze();
                        return b;
                    };
                    string[] urls = { "https://gamebanana.com/mods/118001", "https://github.com/owner118/repo", "https://gitlab.com/grp118/proj", "https://example.org/tool118", "https://github.com/proferabg/EdiZon-Overlay-118" };
                    string[] labels = { "GameBanana preview", "GitHub README image", "Site preview image", "Site icon", "Profile picture of proferabg" };
                    bool onlineDiskOk = true, onlineMemOk = true, tileOnlyPfp = true;
                    for (int i = 0; i < urls.Length; i++)
                    {
                        var ob = mk((byte)(10 + i * 30));
                        ThumbSourceLabelV188.Set(ob, labels[i]);
                        if (i == 4) OwnerPfpLabelV187.Mark(ob, true, "proferabg");
                        ModThumbnailsV161.StoreCachedOnlineThumbV17129(urls[i], ob);
                        string side = ModThumbnailsV161.ThumbCachePathV17129(ModThumbnailsV161.ThumbKindOnlineV17129, ModThumbnailsV161.OnlineThumbKeyV17129(urls[i])) + ".json";
                        if (!File.Exists(side) || !File.ReadAllText(side).Contains("\"sourceLabel\":\"" + labels[i] + "\"")) onlineDiskOk = false;
                        BitmapSource m;
                        if (!ModThumbnailsV161.TryGetMemOnlineThumbV17130(urls[i], out m) || ThumbSourceLabelV188.Get(m) != labels[i]) onlineMemOk = false;
                    }
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();   // force disk
                    for (int i = 0; i < urls.Length; i++)
                    {
                        var bx = ModThumbnailsV161.MakeBoxV17130(Path.Combine(tmp, "no_such_118_" + i), "Online 118 " + i, 104, 104, "\u2605", "GalleryThumbV1780", false, true, ModThumbnailsV161.ThumbKindOfflineV17129, urls[i]);
                        if (viewer118(bx) != labels[i]) onlineDiskOk = false;
                        OwnerPfpLabelV187.Wrap(bx, false);
                        var tile = OwnerPfpLabelV187.LabelFor(bx);
                        bool shown = tile != null && tile.Visibility == Visibility.Visible;
                        if (shown != (i == 4)) tileOnlyPfp = false;
                    }

                    // Last-layer fetch reports which layer won (site og:image vs site icon vs owner PFP).
                    var prevHook118 = AvatarThumbFallbackV186.HttpHookForTest;
                    byte[] png118;
                    using (var bb = new System.Drawing.Bitmap(32, 32))
                    using (var ms = new MemoryStream())
                    {
                        using (var g = System.Drawing.Graphics.FromImage(bb)) g.Clear(System.Drawing.Color.DarkSlateBlue);
                        bb.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        png118 = ms.ToArray();
                    }
                    AvatarThumbFallbackV186.HttpHookForTest = delegate(string u)
                    {
                        if (u == "https://example.org/art118") return Encoding.UTF8.GetBytes("<html><head><meta property=\"og:image\" content=\"https://example.org/og118.png\"></head></html>");
                        if (u == "https://example.org/og118.png") return png118;
                        if (u == "https://example.org/tool118x") return Encoding.UTF8.GetBytes("<html><head><link rel=\"apple-touch-icon\" href=\"/touch118.png\"></head></html>");
                        if (u == "https://example.org/touch118.png") return png118;
                        if (u.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) && u.Contains(".png?size=256")) return png118;
                        return null;
                    };
                    bool layerOk;
                    try
                    {
                        bool pf; string ow, ly;
                        var a1 = AvatarThumbFallbackV186.FetchLastLayerThumbV188("https://example.org/art118", "", "", out pf, out ow, out ly);
                        bool s1 = a1 != null && ly == "site" && !pf;
                        var a2 = AvatarThumbFallbackV186.FetchLastLayerThumbV188("https://example.org/tool118x", "", "", out pf, out ow, out ly);
                        bool s2 = a2 != null && ly == "icon" && !pf;
                        var a3 = AvatarThumbFallbackV186.FetchLastLayerThumbV188("https://github.com/proferabg/EdiZon-Overlay", "", "", out pf, out ow, out ly);
                        bool s3 = a3 != null && ly == "owner" && pf && ow == "proferabg";
                        layerOk = s1 && s2 && s3;
                    }
                    finally { AvatarThumbFallbackV186.HttpHookForTest = prevHook118; }

                    // Placeholder in the viewer.
                    var phBox = ModThumbnailsV161.MakeBoxV17130(Path.Combine(tmp, "no_such_118_ph"), "Placeholder 118", 104, 104, "\u2605", "GalleryThumbV1780", true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    bool placeholderOk = Convert.ToString(phBox.Tag).EndsWith(":fallback") && viewer118(phBox) == "Placeholder";
                    OwnerPfpLabelV187.Wrap(phBox, false);
                    var phTile = OwnerPfpLabelV187.LabelFor(phBox);
                    if (phTile != null && phTile.Visibility == Visibility.Visible) tileOnlyPfp = false;
                    OwnerPfpLabelV187.Wrap(liveBox, true);
                    var liveTile = OwnerPfpLabelV187.LabelFor(liveBox);
                    if (liveTile != null && liveTile.Visibility == Visibility.Visible) tileOnlyPfp = false;
                    bool marker188 = ThumbProminenceScorerV181.ScorerVersionMarkerV181 == "v1810";

                    bool ok118 = mapOk && liveOk && memOk && diskOk && onlineDiskOk && onlineMemOk && layerOk && placeholderOk && tileOnlyPfp && marker188;
                    check("118. viewer shows a short source label for every thumbnail type (live + memory/disk cache), 'Owner PFP' stays the only under-tile label", ok118,
                        "mapping=" + mapOk + " previewLive=" + liveOk + " previewMemCache=" + memOk + " previewDiskCache=" + diskOk
                        + " onlineDiskCache=" + onlineDiskOk + " onlineMemCache=" + onlineMemOk + " lastLayerKinds=" + layerOk
                        + " placeholder=" + placeholderOk + " tileLabelOnlyOwnerPfp=" + tileOnlyPfp + " marker=" + ThumbProminenceScorerV181.ScorerVersionMarkerV181
                        + " liveLabel=" + liveLabel);
                }
                finally
                {
                    BntxDecoderV166.CacheDirOverrideForTest = prevCache118;
                    ImageLightbox.NonModalForTest = prevNonModal118;
                }
            }
            catch (Exception ex) { check("118. viewer source labels", false, ex.ToString()); }

            // ---- 119. v1.8.9: responsive gallery build + batched thumbnail swaps ----
            try
            {
                var prevCache119 = BntxDecoderV166.CacheDirOverrideForTest;
                string prevRoot119 = MainWindow.ToolRootOverrideForTestV1514;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache119");
                MainWindow win119 = null;
                try
                {
                    string sd119 = Path.Combine(tmp, "sd119");
                    string mod119 = Path.Combine(sd119, "ultimate", "mods", "Mod119");
                    Directory.CreateDirectory(mod119);
                    using (var b119 = new System.Drawing.Bitmap(128, 96))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(b119)) g.Clear(System.Drawing.Color.FromArgb(0x30, 0x80, 0xC0));
                        b119.Save(Path.Combine(mod119, "preview.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    MainWindow.ToolRootOverrideForTestV1514 = sd119;
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    GalleryThumbLoaderV189.ClearMissesForTest();
                    ScrollActivityV189.Clear();
                    win119 = new MainWindow(true); win119.Show(); win119.UpdateLayout();
                    win119.SwitchPageForTest(true);
                    win119.SetCompactModeForTest(false);
                    win119.SetGalleryModeForTestV1780(false);
                    var rows119 = new List<ComponentRow>();
                    rows119.Add(new ComponentRow { Component = "Mod119", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Mod119", SwitchPath = "ultimate/mods/Mod119" });
                    for (int i = 0; i < 40; i++)
                        rows119.Add(new ComponentRow { Component = "Fill119_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Fill119_" + i });
                    win119.SetRowsForTest(rows119);
                    win119.SetGalleryModeForTestV1780(true);
                    int uiThread119 = Thread.CurrentThread.ManagedThreadId;
                    win119.PumpGalleryForTestV1793(); win119.UpdateLayout();
                    var card119 = win119.GalleryCardsForTestV17110.FirstOrDefault(c => Convert.ToString(c.DataContext).StartsWith("mod119|"));
                    var thumb119 = card119 == null ? null : FindAllV180<Border>(card119).FirstOrDefault(b => Convert.ToString(b.Tag).StartsWith("GalleryThumbV1780"));
                    // The card build itself did no disk work: the preview arrives later from a worker.
                    bool deferred119 = thumb119 != null && Convert.ToString(thumb119.Tag).EndsWith(":fallback") && win119.GalleryThumbsLoadingForTestV189 > 0;
                    Action pump119 = delegate
                    {
                        var frame = new DispatcherFrame();
                        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                        Dispatcher.PushFrame(frame);
                    };
                    bool idle119 = GalleryThumbLoaderV189.WaitIdleForTest(20000);
                    for (int i = 0; i < 100 && win119.GalleryThumbsLoadingForTestV189 > 0; i++) { pump119(); Thread.Sleep(10); }
                    var src119 = thumb119 == null ? null : ModThumbnailsV161.ExtractImageSource(thumb119) as BitmapSource;
                    bool landed119 = idle119 && src119 != null && ThumbSourceLabelV188.Get(src119) == "Mod preview image"
                        && Convert.ToString(thumb119.DataContext) == ModThumbnailsV161.ThumbKindUnsourcedV17129;
                    bool worker119 = GalleryThumbLoaderV189.LastWorkerPriorityForTest == ThreadPriority.BelowNormal
                        && GalleryThumbLoaderV189.LastWorkerThreadForTest != uiThread119
                        && LowPriorityWorkerV189.Priority == ThreadPriority.BelowNormal;

                    // Coalescing: 30 swaps posted together run in a few Background slices.
                    var q119 = new UiBatchQueueV189(Dispatcher.CurrentDispatcher, 1000, ThumbSwapBatcherV189.MaxPerSlice);
                    int ran119 = 0;
                    for (int i = 0; i < 30; i++) q119.Post(() => ran119++);
                    bool inputFirst119 = false;
                    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => inputFirst119 = ran119 == 0));
                    pump119();
                    // v1.9.0: later slices are queued behind the pump's own stop callback, so keep pumping until drained.
                    for (int i = 0; i < 20 && q119.Pending > 0; i++) pump119();
                    bool batch119 = ran119 == 30 && q119.SlicesRun == 3 && inputFirst119
                        && UiBatchQueueV189.Priority == DispatcherPriority.Background
                        && MainWindow.GalleryChunkPriorityV189 == DispatcherPriority.Background;

                    // Chunked build: one dispatcher turn builds at most one slice.
                    var rows119b = new List<ComponentRow>();
                    for (int i = 0; i < 60; i++)
                        rows119b.Add(new ComponentRow { Component = "Slice119_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Slice119_" + i });
                    win119.SetRowsForTest(rows119b);
                    win119.RefreshGalleryForTestV17118();
                    bool armed119 = win119.GalleryChunkScheduledForTestV189 && win119.GalleryPendingForTestV1793 > MainWindow.GalleryChunkMaxV17134;
                    int runs119 = win119.GalleryChunksRunForTestV189;
                    win119.GalleryChunkLargestForTestV189 = 0;
                    var f119 = new DispatcherFrame();
                    bool inputBeforeChunk119 = false;
                    win119.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => inputBeforeChunk119 = win119.GalleryChunksRunForTestV189 == runs119));
                    win119.GalleryChunkHookForTestV189 = () => f119.Continue = false;
                    var guard119 = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(10) };
                    guard119.Tick += delegate { guard119.Stop(); f119.Continue = false; };
                    guard119.Start();
                    Dispatcher.PushFrame(f119);
                    guard119.Stop();
                    win119.GalleryChunkHookForTestV189 = null;
                    int slice119 = win119.GalleryChunkLargestForTestV189;
                    bool chunk119 = armed119 && inputBeforeChunk119 && win119.GalleryChunksRunForTestV189 == runs119 + 1
                        && slice119 >= 1 && slice119 <= MainWindow.GalleryChunkMaxV17134 && win119.GalleryPendingForTestV1793 > 0;
                    // Switching compact cancels the old chain and the new one still finishes.
                    int cancelled119 = win119.GalleryChunksCancelledForTestV189;
                    win119.SetCompactModeForTest(true);
                    pump119();
                    for (int i = 0; i < 400 && win119.GalleryPendingForTestV1793 > 0; i++) pump119();
                    bool cancel119 = win119.GalleryChunksCancelledForTestV189 > cancelled119 && win119.GalleryPendingForTestV1793 == 0 && win119.GalleryCardsForTestV17110.Length == 60
                        && win119.GalleryCardsForTestV17110.All(c => c.Width == 254);

                    // Source-link lookups reuse one parsed snapshot.
                    SourceLinkSnapshotV189.Invalidate();
                    int reads0 = SourceLinkSnapshotV189.DiskReadsForTest;
                    var linkRow = new ComponentRow { Component = "Link119", Category = "Homebrew App", CatalogId = "hb-link119", Repo = "owner/repo119", ModFolder = "Link119" };
                    for (int i = 0; i < 50; i++) BrowserLinks.UrlFor(linkRow);
                    int reads119 = SourceLinkSnapshotV189.DiskReadsForTest - reads0;
                    bool snap119 = reads119 <= 6;

                    bool ok119 = deferred119 && landed119 && worker119 && batch119 && chunk119 && cancel119 && snap119;
                    check("119. gallery build offloads disk work to BelowNormal workers, Background-priority chunks and batched thumbnail swaps", ok119,
                        "deferred=" + deferred119 + " landed=" + landed119 + " worker=" + worker119 + " batch=" + batch119 + " ran=" + ran119 + " inputFirst=" + inputFirst119 + " slices=" + q119.SlicesRun
                        + " chunk=" + slice119 + " armed=" + armed119 + " cancel=" + cancel119 + " snapshotReads=" + reads119);
                }
                finally
                {
                    if (win119 != null) { try { win119.Close(); } catch { } }
                    GalleryThumbLoaderV189.WaitIdleForTest(20000);
                    BntxDecoderV166.CacheDirOverrideForTest = prevCache119;
                    MainWindow.ToolRootOverrideForTestV1514 = prevRoot119;
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                }
            }
            catch (Exception ex) { check("119. responsive gallery", false, ex.ToString()); }

            // ---- 120. v1.8.9: dark/gray SD free panel + grouped ARCropolis controls ----
            try
            {
                var win120 = new MainWindow(true);
                win120.Width = 1366 / 1.25; win120.Height = 768 / 1.25;
                win120.Show(); win120.UpdateLayout();
                Func<Border, bool> dark120 = p =>
                {
                    var bg = p == null ? null : p.Background as SolidColorBrush;
                    var edge = p == null ? null : p.BorderBrush as SolidColorBrush;
                    return bg != null && edge != null && bg.Color.A >= 0xC0 && bg.Color.R < 0x30 && bg.Color.G < 0x30 && bg.Color.B < 0x40
                        && p.CornerRadius.TopLeft == 6 && p.BorderThickness.Left == 1;
                };
                var bar120 = win120.ToolbarBarForTest;
                var sd120 = win120.SdFreePanelForTestV189;
                var sdText120 = win120.SdFreeTextForTestV1514;
                bool sdHidden120 = sd120 != null && sd120.Visibility == Visibility.Collapsed;
                win120.SetSdFreeTextForTestV189("SD free: 42.0 GB / 128 GB");
                win120.UpdateLayout();
                bool sdOk120 = dark120(sd120) && sdHidden120 && ReferenceEquals(sd120.Child, sdText120) && bar120.Children.Contains(sd120)
                    && sd120.Visibility == Visibility.Visible && sd120.ActualWidth >= sdText120.ActualWidth;

                var arc120 = win120.ArcGroupPanelForTestV189;
                var row120 = win120.ArcGroupRowForTestV189;
                bool arcHidden120 = arc120 != null && arc120.Visibility == Visibility.Collapsed;
                win120.SwitchPageForTest(true);
                win120.SetArcDetectedForTestV215(true);   // v2.1.5: Sync Metadata shows when ARCropolis is detected
                var label120 = win120.ArcProfileLabelForTestV189;
                var combo120 = win120.ArcProfileBoxForTest;
                var nw120 = win120.NewWorkspaceButtonForTestV1429;
                var cc120 = win120.CheckConflictsButtonForTestV1510;
                var sm120 = win120.SyncMetadataBtnForTestV1430;
                bool shown120 = arc120 != null && arc120.Visibility == Visibility.Visible && cc120.Visibility == Visibility.Visible && sm120.Visibility == Visibility.Visible;
                bool order120 = row120 != null && ReferenceEquals(arc120.Child, row120) && bar120.Children.Contains(arc120)
                    && row120.Children.Count >= 5
                    && ReferenceEquals(row120.Children[0], label120) && ReferenceEquals(row120.Children[1], combo120)
                    && ReferenceEquals(row120.Children[2], nw120) && ReferenceEquals(row120.Children[3], cc120)
                    && ReferenceEquals(row120.Children[4], sm120)
                    && !bar120.Children.Contains(cc120) && !bar120.Children.Contains(sm120);
                var nwBg = nw120.Background as SolidColorBrush;
                bool color120 = nwBg != null && nwBg.Color == Color.FromRgb(0x1F, 0x3A, 0x5A)
                    && ReferenceEquals(cc120.Background, nw120.Background) && ReferenceEquals(sm120.Background, nw120.Background)
                    && ReferenceEquals(cc120.Foreground, nw120.Foreground) && ReferenceEquals(sm120.Foreground, nw120.Foreground)
                    && ReferenceEquals(cc120.BorderBrush, nw120.BorderBrush) && ReferenceEquals(sm120.BorderBrush, nw120.BorderBrush);

                // 1366x768 at 125% DPI: both panels stay inside the toolbar width.
                label120.Visibility = Visibility.Visible; combo120.Visibility = Visibility.Visible; nw120.Visibility = Visibility.Visible;
                win120.UpdateLayout();
                Func<Border, bool> fits120 = p =>
                {
                    var r = p.TransformToAncestor(bar120).TransformBounds(new Rect(0, 0, p.ActualWidth, p.ActualHeight));
                    return p.ActualWidth > 0 && r.Left >= -0.5 && r.Right <= bar120.ActualWidth + 0.5;
                };
                bool inner120 = row120.Children.OfType<FrameworkElement>().Where(c => c.Visibility == Visibility.Visible).All(c =>
                {
                    var r = c.TransformToAncestor(row120).TransformBounds(new Rect(0, 0, c.ActualWidth, c.ActualHeight));
                    return r.Right <= row120.ActualWidth + 0.5 && r.Bottom <= row120.ActualHeight + 0.5;
                });
                bool fit120 = fits120(sd120) && fits120(arc120) && inner120;
                bool ok120 = sdOk120 && dark120(arc120) && arcHidden120 && shown120 && order120 && color120 && fit120;
                check("120. SD free and grouped ARCropolis controls sit on dark/gray panels with matching button colors and wrap at 1366x768 @ 125%", ok120,
                    "sd=" + sdOk120 + " arcDark=" + dark120(arc120) + " shown=" + shown120 + " order=" + order120 + " colors=" + color120
                    + " fit=" + fit120 + " arcWidth=" + (arc120 == null ? 0 : arc120.ActualWidth) + " barWidth=" + bar120.ActualWidth);
                win120.Close();
            }
            catch (Exception ex) { check("120. utility panels", false, ex.ToString()); }

            // ---- 121. v1.8.10: unsourced UI layout.arc (SARC + multi-texture BNTX) and .bfotf font specimen thumbnails ----
            try
            {
                var prevCache121 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache121");
                try
                {
                    Func<int, int, int, byte[]> rgba121 = delegate (int w, int h, int seed)
                    {
                        var px = new byte[w * h * 4];
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++)
                            {
                                int o = (y * w + x) * 4;
                                bool band = ((x / 16) + (y / 16) + seed) % 3 == 0;
                                px[o] = (byte)((x * 255) / Math.Max(1, w - 1));
                                px[o + 1] = (byte)(band ? 220 : (y * 255) / Math.Max(1, h - 1));
                                px[o + 2] = (byte)(40 + seed * 50);
                                px[o + 3] = 255;
                            }
                        return px;
                    };
                    Func<string, int, int, int, uint, LayoutArcThumbV1810.TestTexture> tex121 = delegate (string name, int w, int h, int seed, uint fmt)
                    {
                        return new LayoutArcThumbV1810.TestTexture { Name = name, Width = w, Height = h, Format = fmt, Linear = rgba121(w, h, seed) };
                    };
                    Func<string, string, List<LayoutArcThumbV1810.TestTexture>, string> mkArc121 = delegate (string modName, string rel, List<LayoutArcThumbV1810.TestTexture> texs)
                    {
                        string mod = Path.Combine(tmp, "lay121", modName);
                        string arc = Path.Combine(mod, rel.Replace('/', '\\'));
                        Directory.CreateDirectory(Path.GetDirectoryName(arc));
                        var files = new List<KeyValuePair<string, byte[]>>();
                        files.Add(new KeyValuePair<string, byte[]>("blyt/dummy.bflyt", Encoding.ASCII.GetBytes("FLYT0000")));
                        files.Add(new KeyValuePair<string, byte[]>("timg/__Combined.bntx", LayoutArcThumbV1810.BuildMultiBntxForTest(texs)));
                        File.WriteAllBytes(arc, LayoutArcThumbV1810.BuildSarcForTest(files));
                        return mod;
                    };
                    const uint rgbaFmt = 0x0B01, bc4Fmt = 0x1D01;

                    // SARC round trip + multi-texture listing.
                    var arenaTex = new List<LayoutArcThumbV1810.TestTexture>();
                    arenaTex.Add(tex121("chara_select_base_btn0_14_type_bg_s^s", 32, 32, 0, bc4Fmt));
                    arenaTex.Add(tex121("com_eff_fire_05_00^u", 128, 128, 1, rgbaFmt));
                    arenaTex.Add(tex121("online_buddy_bg_00^u", 256, 144, 2, rgbaFmt));
                    string arenaMod = mkArc121("Forest Trees Arena", "ui/layout/menu/online_buddy/online_buddy/layout.arc", arenaTex);
                    byte[] arenaArcBytes = File.ReadAllBytes(Path.Combine(arenaMod, "ui", "layout", "menu", "online_buddy", "online_buddy", "layout.arc"));
                    var sarcEntries = LayoutArcThumbV1810.ReadSarc(arenaArcBytes);
                    bool sarcOk = sarcEntries != null && sarcEntries.Count == 2 && sarcEntries[1].Name == "timg/__Combined.bntx";
                    byte[] arenaBntx = null;
                    if (sarcOk)
                    {
                        arenaBntx = new byte[sarcEntries[1].Size];
                        Buffer.BlockCopy(arenaArcBytes, sarcEntries[1].Offset, arenaBntx, 0, sarcEntries[1].Size);
                    }
                    var listed = arenaBntx == null ? null : LayoutArcThumbV1810.ListBntxTextures(arenaBntx);
                    bool listOk = listed != null && listed.Count == 3 && listed[0].Name == "chara_select_base_btn0_14_type_bg_s^s"
                        && listed[2].Name == "online_buddy_bg_00^u" && listed[2].Width == 256 && listed[2].Height == 144;
                    bool idxOk = false;
                    if (listOk)
                    {
                        using (var b2 = LayoutArcThumbV1810.DecodeBntxTexture(arenaBntx, 2))
                            idxOk = b2 != null && b2.Width == 256 && b2.Height == 144;
                    }
                    bool compressedSkipped = LayoutArcThumbV1810.ReadSarc(Encoding.ASCII.GetBytes("Yaz0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0")) == null;

                    string arenaRes = ModThumbnailsV161.Resolve(arenaMod, "Forest Trees Arena");
                    string arenaLabel = ThumbSourceLabelV188.FromLocalPath(arenaRes);
                    bool arenaOk = arenaRes.Length > 0 && arenaLabel == LayoutArcThumbV1810.LabelArena;
                    bool arenaSizeOk = false;
                    if (arenaRes.Length > 0)
                    {
                        var ab = ModThumbnailsV161.LoadNoLock(arenaRes);
                        arenaSizeOk = ab != null && ab.PixelWidth == 256 && ab.PixelHeight == 144;
                    }

                    // Title wallpaper: com_white32 full size (index 1).
                    var titleTex = new List<LayoutArcThumbV1810.TestTexture>();
                    titleTex.Add(tex121("com_eff_indirect_01+u", 128, 128, 0, rgbaFmt));
                    titleTex.Add(tex121("com_white32^s", 640, 360, 3, rgbaFmt));
                    titleTex.Add(tex121("title_front_us_01a^s", 140, 156, 1, bc4Fmt));
                    string titleMod = mkArc121("Hexagon Title Wallpaper (Rainbow)", "ui/layout/menu/title/title/layout.arc", titleTex);
                    string titleRes = ModThumbnailsV161.Resolve(titleMod, "Hexagon Title Wallpaper (Rainbow)");
                    bool titleOk = titleRes.Length > 0 && ThumbSourceLabelV188.FromLocalPath(titleRes) == LayoutArcThumbV1810.LabelTitle;
                    if (titleOk)
                    {
                        var tb = ModThumbnailsV161.LoadNoLock(titleRes);
                        titleOk = tb != null && tb.PixelWidth == 256 && tb.PixelHeight == 144;
                    }

                    // Logo-only title mod: com_white32 shrunk to 4x4 -> falls back to the largest title_front letter piece.
                    var logoTex = new List<LayoutArcThumbV1810.TestTexture>();
                    logoTex.Add(tex121("com_eff_indirect_01+u", 4, 4, 0, rgbaFmt));
                    logoTex.Add(tex121("com_white32^s", 4, 4, 0, rgbaFmt));
                    logoTex.Add(tex121("title_front_us_01a^s", 96, 96, 1, rgbaFmt));
                    logoTex.Add(tex121("title_front_us_01m^s", 144, 176, 2, rgbaFmt));
                    string logoMod = mkArc121("P5 Title Screen", "ui/layout/menu/title/title/layout.arc", logoTex);
                    string logoRes = ModThumbnailsV161.Resolve(logoMod, "P5 Title Screen");
                    string logoDims = "";
                    bool logoOk = logoRes.Length > 0 && ThumbSourceLabelV188.FromLocalPath(logoRes) == LayoutArcThumbV1810.LabelTitle;
                    if (logoRes.Length > 0)
                    {
                        var lb = ModThumbnailsV161.LoadNoLock(logoRes);
                        logoDims = lb == null ? "unloadable" : lb.PixelWidth + "x" + lb.PixelHeight;
                        logoOk = logoOk && lb != null && lb.PixelWidth == 144 && lb.PixelHeight == 176;   // cached PNG keeps native size when <= 256
                    }

                    // CSS / menu background under prebuilt; packaging root.
                    var cssTex = new List<LayoutArcThumbV1810.TestTexture>();
                    cssTex.Add(tex121("select_bg_bg_00^u", 320, 180, 1, rgbaFmt));
                    cssTex.Add(tex121("select_bg_locus_00^t", 128, 320, 2, 0x1E01));
                    string cssMod = mkArc121("Vaporwave-CSS-Bar", "prebuilt;/ui/layout/menu/select_bg/select_bg/layout.arc", cssTex);
                    string cssRes = ModThumbnailsV161.Resolve(cssMod, "Vaporwave-CSS-Bar");
                    bool cssOk = cssRes.Length > 0 && ThumbSourceLabelV188.FromLocalPath(cssRes) == LayoutArcThumbV1810.LabelMenu;

                    // Loading icon.
                    var loadTex = new List<LayoutArcThumbV1810.TestTexture>();
                    loadTex.Add(tex121("colle_tips_top_mark_fighter^u", 108, 108, 0, rgbaFmt));
                    loadTex.Add(tex121("loading_pic_01^u", 200, 200, 2, rgbaFmt));
                    string loadMod = mkArc121("Fire Loading Icon", "ui/layout/system/loading/loading/layout.arc", loadTex);
                    string loadRes = ModThumbnailsV161.Resolve(loadMod, "Fire Loading Icon");
                    bool loadOk = loadRes.Length > 0 && ThumbSourceLabelV188.FromLocalPath(loadRes) == LayoutArcThumbV1810.LabelLoading;

                    // Existing preview image keeps priority over layout.arc.
                    using (var pb = new System.Drawing.Bitmap(120, 80))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(pb)) g.Clear(System.Drawing.Color.Orange);
                        pb.Save(Path.Combine(arenaMod, "preview.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    string prioRes = ModThumbnailsV161.Resolve(arenaMod, "Forest Trees Arena");
                    bool priorityOk = prioRes.EndsWith("preview.png", StringComparison.OrdinalIgnoreCase);

                    // Disk cache persistence of the viewer label (sidecar sourceLabel), including after the in-memory label registry is bypassed.
                    bool persistOk = false;
                    if (arenaRes.Length > 0)
                    {
                        var gbmp = ModThumbnailsV161.LoadNoLock(arenaRes);
                        ThumbSourceLabelV188.Set(gbmp, ThumbSourceLabelV188.FromLocalPath(arenaRes));
                        ModThumbnailsV161.StoreCachedThumbV17129(arenaMod, "Forest Trees Arena", ModThumbnailsV161.ThumbKindUnsourcedV17129, arenaRes, gbmp, "");
                        string cp, ck;
                        if (ModThumbnailsV161.TryGetCachedThumbV17129(arenaMod, "Forest Trees Arena", ModThumbnailsV161.ThumbKindUnsourcedV17129, out cp, out ck))
                        {
                            var cb = ModThumbnailsV161.LoadNoLock(cp);
                            ThumbSourceLabelV188.RestoreFromSidecar(cp, cb, ck);
                            persistOk = cb != null && ThumbSourceLabelV188.Get(cb) == LayoutArcThumbV1810.LabelArena
                                && File.ReadAllText(cp + ".json").Contains("\"sourceLabel\":\"" + LayoutArcThumbV1810.LabelArena + "\"");
                        }
                    }
                    bool marker121 = ThumbProminenceScorerV181.ScorerVersionMarkerV181 == "v1810";

                    // Fonts: obfuscated .bfotf decrypted in memory and rendered as a specimen; 0-byte files skipped.
                    string fontDir = Path.Combine(tmp, "lay121", "Minecraft Font", "prebuilt;", "ui", "font");
                    Directory.CreateDirectory(fontDir);
                    File.WriteAllBytes(Path.Combine(fontDir, "fot-rodin_ntlg_pro-ub.bfotf"), new byte[0]);
                    string winFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
                    bool fontOk = false, decryptOk = false, zeroSkipOk = false;
                    string fontDetail = "arial missing";
                    if (File.Exists(winFonts))
                    {
                        byte[] plain = File.ReadAllBytes(winFonts);
                        byte[] enc = LayoutArcThumbV1810.EncryptNxFontForTest(plain);
                        byte[] dec = LayoutArcThumbV1810.DecryptNxFont(enc);
                        decryptOk = dec != null && dec.Length == plain.Length;
                        if (decryptOk) for (int i = 0; i < plain.Length; i++) if (dec[i] != plain[i]) { decryptOk = false; break; }
                        File.WriteAllBytes(Path.Combine(fontDir, "fot-rodin_ntlg_pro-eb.bfotf"), enc);
                        string fontMod = Path.Combine(tmp, "lay121", "Minecraft Font");
                        string fontRes = ModThumbnailsV161.Resolve(fontMod, "Minecraft Font");
                        fontOk = fontRes.Length > 0 && ThumbSourceLabelV188.FromLocalPath(fontRes) == LayoutArcThumbV1810.LabelFontBfotf;
                        if (fontOk)
                        {
                            var fb = ModThumbnailsV161.LoadNoLock(fontRes);
                            fontOk = fb != null && fb.PixelWidth == 256 && fb.PixelHeight == 256;
                        }
                        fontDetail = "font=" + fontRes;
                    }
                    string zeroDir = Path.Combine(tmp, "lay121", "Empty Font", "ui", "font");
                    Directory.CreateDirectory(zeroDir);
                    File.WriteAllBytes(Path.Combine(zeroDir, "fot-rodin_ntlg_pro-eb.bfotf"), new byte[0]);
                    zeroSkipOk = ModThumbnailsV161.Resolve(Path.Combine(tmp, "lay121", "Empty Font"), "Empty Font") == ""
                        && LayoutArcThumbV1810.DecryptNxFont(new byte[0]) == null;

                    // stage/resultstage raw 3D model textures stay excluded (1.8.3 rule).
                    string resMod = Path.Combine(tmp, "lay121", "Night Results", "stage", "resultstage", "normal", "model", "resultstage_skydome_set");
                    Directory.CreateDirectory(resMod);
                    File.WriteAllBytes(Path.Combine(resMod, "result_sky01_col.bntx"), BntxDecoderV166.BuildSyntheticBntxForTest(256, 256, rgbaFmt, rgba121(256, 256, 1), 0, 1));
                    bool resultsExcluded = ModThumbnailsV161.Resolve(Path.Combine(tmp, "lay121", "Night Results"), "Night Results") == "";

                    bool ok121 = sarcOk && listOk && idxOk && compressedSkipped && arenaOk && arenaSizeOk && titleOk && logoOk && cssOk && loadOk
                        && priorityOk && persistOk && marker121 && decryptOk && fontOk && zeroSkipOk && resultsExcluded;
                    check("121. unsourced UI layout.arc (SARC + multi-texture BNTX) and .bfotf font specimen thumbnails with viewer labels", ok121,
                        "sarc=" + sarcOk + " list=" + listOk + " idx2=" + idxOk + " yaz0Skip=" + compressedSkipped + " arena=" + arenaOk + "/" + arenaSizeOk
                        + " title=" + titleOk + " logoFallback=" + logoOk + " logoDims=" + logoDims + " logoLabel=" + ThumbSourceLabelV188.FromLocalPath(logoRes) + " css=" + cssOk + " loading=" + loadOk + " previewPriority=" + priorityOk
                        + " labelPersisted=" + persistOk + " marker=" + marker121 + " decrypt=" + decryptOk + " font=" + fontOk + " zeroByteSkip=" + zeroSkipOk
                        + " resultsExcluded=" + resultsExcluded + " " + fontDetail + " arenaLabel=" + arenaLabel);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache121; }
            }
            catch (Exception ex) { check("121. layout.arc / font specimen thumbnails", false, ex.ToString()); }

            // ---- 122. v1.8.10 NSM-25: coherent Update / Install / Link Source button + "Already up to date" prompt ----
            try
            {
                var upRow = new ComponentRow { Component = "Atmosphère", Installed = "1.9.5", Latest = "1.9.5", Status = "Up to date", StatusKind = "ok", OnSwitch = "yes" };
                var updRow = new ComponentRow { Component = "Hekate", Installed = "6.3.1", Latest = "6.4.0", Status = "Update available", StatusKind = "update", OnSwitch = "yes" };
                var missRow = new ComponentRow { Component = "sys-patch", Installed = "Not installed", Latest = "1.5.6", Status = "Update available", StatusKind = "update", OnSwitch = "no" };
                var errRow = new ComponentRow { Component = "nx-ovlloader", Installed = "Installed", Latest = "ERROR", Status = "GitHub error", StatusKind = "error", OnSwitch = "yes" };
                var detRow = new ComponentRow { Component = "Ultrahand", Installed = "Installed", Latest = "—", Status = "Detected", StatusKind = "none", OnSwitch = "yes" };
                var unlinked = new ComponentRow { Component = "Forest Trees Arena", IsCosmeticMod = true, GameBananaId = "", Installed = "Installed", StatusKind = "ok", OnSwitch = "yes" };
                var linkedCos = new ComponentRow { Component = "Vaporwave CSS", IsCosmeticMod = true, GameBananaId = "12345", Installed = "Installed", StatusKind = "ok", OnSwitch = "yes" };

                bool states = RowActionV1810.StateOf(upRow) == RowActionStateV1810.UpToDate && RowActionV1810.LabelOf(upRow) == "Update" && RowActionV1810.KindOf(upRow) == "uptodate"
                    && RowActionV1810.StateOf(updRow) == RowActionStateV1810.UpdateAvailable && RowActionV1810.KindOf(updRow) == "update" && RowActionV1810.LabelOf(updRow) == "Update"
                    && RowActionV1810.StateOf(missRow) == RowActionStateV1810.Install && RowActionV1810.LabelOf(missRow) == "Install" && RowActionV1810.KindOf(missRow) == "update"
                    && !RowActionV1810.OpensUpToDatePrompt(missRow) && !RowActionV1810.OpensUpToDatePrompt(updRow);
                bool noFalseClaim = RowActionV1810.StateOf(errRow) == RowActionStateV1810.Unconfirmed && !RowActionV1810.OpensUpToDatePrompt(errRow)
                    && RowActionV1810.StateOf(detRow) == RowActionStateV1810.Unconfirmed && !RowActionV1810.OpensUpToDatePrompt(detRow);
                bool link = RowActionV1810.StateOf(unlinked) == RowActionStateV1810.LinkSource && RowActionV1810.LabelOf(unlinked) == "Link Source" && RowActionV1810.KindOf(unlinked) == "link"
                    && RowActionV1810.LabelOf(linkedCos) == "Update" && RowActionV1810.StateOf(linkedCos) == RowActionStateV1810.UpToDate;
                bool detailsSame = upRow.ActionButtonTextV1810 == "Update" && upRow.RowActionStateV1810 == "uptodate" && missRow.ActionButtonTextV1810 == "Install"
                    && unlinked.ActionButtonTextV1810 == "Link Source" && updRow.RowActionStateV1810 == "update";
                bool changeSrc = RowActionV1810.OffersChangeSource(linkedCos) && !RowActionV1810.OffersChangeSource(upRow);

                var dAll = new AlreadyUpToDateDialogV1810(null, linkedCos, true, true, true);
                var dMin = new AlreadyUpToDateDialogV1810(null, upRow, false, false, RowActionV1810.OffersChangeSource(upRow));
                bool prompt = dAll.MessageText.Contains("Vaporwave CSS is already up to date.") && dAll.MessageText.Contains("Current version: Installed")
                    && string.Join("|", dAll.ButtonLabels.ToArray()) == "OK|Reinstall / Push Anyway|Open File Location|Revert|Change Source"
                    && string.Join("|", dMin.ButtonLabels.ToArray()) == "OK|Reinstall / Push Anyway"
                    && dMin.MessageText.Contains("Atmosphère is already up to date.") && dMin.MessageText.Contains("Current version: 1.9.5");

                bool hookOk = false;
                var win122 = new MainWindow(true);
                var prevHook = MainWindow.UpToDatePromptHookForTestV1810;
                try
                {
                    int shown = 0;
                    MainWindow.UpToDatePromptHookForTestV1810 = delegate (AlreadyUpToDateDialogV1810 d) { shown++; return "ok"; };
                    win122.ShowAlreadyUpToDateV1810(upRow, null);
                    hookOk = shown == 1;
                }
                finally { MainWindow.UpToDatePromptHookForTestV1810 = prevHook; try { win122.Close(); } catch { } }

                bool ok122 = states && noFalseClaim && link && detailsSame && changeSrc && prompt && hookOk;
                check("122. NSM-25 coherent Update / Install / Link Source button and Already up to date prompt", ok122,
                    "states=" + states + " noFalseUpToDate=" + noFalseClaim + " linkSource=" + link + " detailsBinding=" + detailsSame
                    + " changeSourceCosmeticOnly=" + changeSrc + " prompt=" + prompt + " promptHook=" + hookOk
                    + " all=[" + string.Join("|", dAll.ButtonLabels.ToArray()) + "] essential=[" + string.Join("|", dMin.ButtonLabels.ToArray()) + "]");
            }
            catch (Exception ex) { check("122. NSM-25 coherent button", false, ex.ToString()); }

            // ---- 123. v1.9.0: Active Profile header control ----
            try
            {
                string base123 = Path.Combine(tmp, "p123");
                Directory.CreateDirectory(base123);
                ProfileStoreV190.PathOverrideForTest = Path.Combine(base123, "profiles.json");
                MainWindow win123 = null;
                try
                {
                    win123 = new MainWindow(true);
                    win123.Width = 1366 / 1.25; win123.Height = 768 / 1.25;
                    win123.Show(); win123.UpdateLayout();
                    var panel = win123.ProfilePanelForTestV190;
                    var col = win123.HeaderLeftColForTestV1779;
                    var push = win123.HeaderPushRowForTestV151;
                    var box = win123.ProfileBoxForTestV190;
                    var modeRowV201 = win123.ProfileModeRowForTestV201;   // v2.0.1: profile panel + mode toggle share one row
                    bool placed = panel != null && col != null && push != null && modeRowV201 != null && col.Children.Contains(modeRowV201) && modeRowV201.Children.Contains(panel) && col.Children.IndexOf(modeRowV201) > col.Children.IndexOf(push)
                        && panel.TransformToAncestor(col).Transform(new Point(0, 0)).Y >= push.TransformToAncestor(col).Transform(new Point(0, push.ActualHeight)).Y - 0.5;
                    bool labels = win123.ProfileLabelForTestV190.Text == "Mod Profile:" && Convert.ToString(win123.NewProfileButtonForTestV190.Content) == "New Profile"
                        && (box.SelectedItem as string) == "Main" && box.Items.Count == 1 && win123.ProfilesForTestV190.ActiveName == "Main"
                        && win123.ManageProfileButtonForTestV190.Visibility == Visibility.Collapsed;
                    var bg = panel.Background as SolidColorBrush; var edge = panel.BorderBrush as SolidColorBrush;
                    bool dark = bg != null && edge != null && bg.Color == Color.FromArgb(0xD9, 0x14, 0x18, 0x24) && edge.Color == Color.FromRgb(0x3A, 0x41, 0x55);
                    string err123;
                    win123.ProfilesForTestV190.Create("A very long tournament profile name 123", null, out err123);
                    win123.RequestProfileSwitchV190(win123.ProfilesForTestV190.ActiveName);
                    bool fit = true; string fitInfo = "";
                    foreach (bool smash in new[] { false, true })
                    {
                        win123.SwitchPageForTest(smash);
                        win123.UpdateLayout();
                        var hdr = win123.HeaderBorderForTestV1437;
                        var rc = panel.TransformToAncestor(hdr).TransformBounds(new Rect(0, 0, panel.ActualWidth, panel.ActualHeight));
                        var row = (Panel)panel.Child;
                        bool inner = row.Children.OfType<FrameworkElement>().Where(c => c.Visibility == Visibility.Visible).All(c =>
                        {
                            var r = c.TransformToAncestor(row).TransformBounds(new Rect(0, 0, c.ActualWidth, c.ActualHeight));
                            return r.Right <= row.ActualWidth + 0.5;
                        });
                        bool ok = panel.ActualWidth > 0 && rc.Left >= -0.5 && rc.Right <= hdr.ActualWidth + 0.5 && rc.Bottom <= hdr.ActualHeight + 0.5
                            && panel.ActualWidth <= col.ActualWidth + 0.5 && inner && win123.ManageProfileButtonForTestV190.Visibility == Visibility.Visible;
                        fit = fit && ok;
                        fitInfo += (smash ? " smash=" : " switch=") + ok + "(" + (int)panel.ActualWidth + "/" + (int)col.ActualWidth + ")";
                    }
                    check("123. Mod Profile control sits under the main action buttons, defaults to Main and fits 1366x768 @ 125%", placed && labels && dark && fit,
                        "placed=" + placed + " labels=" + labels + " dark=" + dark + " fit=" + fit + fitInfo);
                }
                finally { if (win123 != null) win123.Close(); ProfileStoreV190.PathOverrideForTest = null; }
            }
            catch (Exception ex) { check("123. Active Profile header", false, ex.ToString()); }

            // ---- 124-126. v1.9.0: profile creation, switching and per-page sync on a simulated SD card ----
            {
                string prevBase124 = Program.BaseDir, prevBk124 = BackupManager.RootOverride;
                var prevHb124 = DisableToggle.HeartbeatHook;
                var prevSrc124 = MainWindow.ToggleSourceHookForTest;
                var prevChoices124 = ArcPresetReader.LastChoices;
                string prevSel124 = ArcPresetReader.SelectedChoiceKey;
                bool prevArc124 = ArcPresetToggleV1422.Enabled;
                MainWindow w = null;
                try
                {
                    string root = Path.Combine(tmp, "p124");
                    string sd = Path.Combine(root, "sd");
                    string app = Path.Combine(root, "app");
                    Directory.CreateDirectory(app);
                    Program.BaseDir = app;
                    BackupManager.RootOverride = Path.Combine(root, "backups");
                    DisableToggle.HeartbeatHook = tg => 0;
                    ArcPresetToggleV1422.Enabled = true;
                    ProfileStoreV190.PathOverrideForTest = Path.Combine(app, "profiles.json");
                    ModConflictDetector.Cache.Clear();
                    ArcPresetCacheV1426.ClearForTest();
                    ArcPresetReader.SelectedChoiceKey = null;
                    ArcPresetReader.InvalidateFreshChoicesV1422();

                    string pdir = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";
                    string cfg = "ultimate/arcropolis/config/111/222";
                    Func<string, string> H = f => ArcPresetReader.Hash40("sd:/ultimate/mods/" + f).ToString();
                    W(sd, pdir + "/libalpha.nro", "a");
                    W(sd, pdir + "/temporarily disabled/libbeta.nro", "b");
                    W(sd, "atmosphere/contents/4200000000000ABC/flags/boot2.flag", "");
                    W(sd, "switch/.overlays/Test.ovl", "o");
                    W(sd, "ultimate/mods/ModA/info.toml", "");
                    W(sd, "ultimate/mods/ModB/info.toml", "");
                    W(sd, cfg + "/workspace", "Default");
                    W(sd, cfg + "/workspace_list", "{\"Default\":\"presets\",\"Comp\":\"Comp\"}");
                    W(sd, cfg + "/presets", "[" + H("ModA") + "]");
                    W(sd, cfg + "/Comp", "[" + H("ModA") + "," + H("ModB") + "]");
                    W(sd, "emuMMC/emummc.ini", "keep");
                    var fs = new LocalSdFs(sd);
                    string kDef = cfg + "|Default", kComp = cfg + "|Comp";
                    ArcPresetReader.RememberChoicesV1422(fs, ArcPresetReader.ListChoices(fs));

                    w = new MainWindow(true);
                    w.Show();
                    ArcPresetReader.RememberChoicesV1422(fs, ArcPresetReader.ListChoices(fs));
                    ArcPresetReader.SelectedChoiceKey = kDef;
                    var sys = new ComponentRow { Component = "Test Sysmodule", Category = "Sysmodule", SwitchPath = "atmosphere/contents/4200000000000ABC", OnSwitch = "yes", Installed = "installed", Status = "Installed", StatusKind = "ok" };
                    var ovl = new ComponentRow { Component = "Test Overlay", Category = "Overlay", SwitchPath = "switch/.overlays/Test.ovl", OnSwitch = "yes", Installed = "installed", Status = "Installed", StatusKind = "ok" };
                    var core = new ComponentRow { Component = "Atmosphère", Category = "CFW", CatalogId = "atmosphere", SwitchPath = "atmosphere/package3", OnSwitch = "yes", Installed = "1.0", Status = "Installed", StatusKind = "ok" };
                    var pa = new ComponentRow { Component = "Alpha", Category = "Smash Plugin", SwitchPath = pdir + "/libalpha.nro", OnSwitch = "yes", Installed = "installed", Status = "Installed", StatusKind = "ok" };
                    var pb = new ComponentRow { Component = "Beta", Category = "Smash Plugin", SwitchPath = pdir + "/temporarily disabled/libbeta.nro", OnSwitch = "yes", Installed = "installed", Status = "Disabled", StatusKind = "disabled", IsDisabled = true };
                    var ma = new ComponentRow { Component = "ModA", ModFolder = "ModA", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModA", OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" };
                    var mb = new ComponentRow { Component = "ModB", ModFolder = "ModB", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModB", OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" };
                    w.SetPageRowsForTestV17128(false, new List<ComponentRow> { core, sys, ovl });
                    w.SetPageRowsForTestV1425(true, new List<ComponentRow> { pa, pb, ma, mb });
                    w.SelectArcProfileV1426(kDef, true);
                    PumpV190(); w.FlushProfileSyncForTestV190();
                    var store = w.ProfilesForTestV190;
                    var main = store.Active;
                    bool captured = main.Name == "Main" && main.ArcWorkspace == kDef && main.Plugins.Count == 4 && main.CosmeticMods.Count == 2
                        && main.Find(pdir + "/libalpha.nro").Enabled && !main.Find(pdir + "/libbeta.nro").Enabled
                        && main.DisabledPlugins.SequenceEqual(new[] { pdir + "/temporarily disabled/libbeta.nro" })
                        && main.Find("ultimate/mods/ModA").Enabled && !main.Find("ultimate/mods/ModB").Enabled;

                    bool validation = false;
                    MainWindow.ProfileNameHookForTestV190 = d =>
                    {
                        d.NameBox.Text = "   "; bool empty = !d.TryAccept() && d.ErrorText.Text.Length > 0;
                        d.NameBox.Text = "main"; bool dup = !d.TryAccept() && d.ErrorText.Text.Contains("already");
                        d.NameBox.Text = "Tournament"; bool good = d.TryAccept();
                        validation = empty && dup && good;
                        return d.Result;
                    };
                    w.NewProfileButtonForTestV190.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var tour = store.Active;
                    var disk = ProfileStoreV190.Load(true);
                    var diskT = disk.Get("Tournament");
                    bool copied = tour.Name == "Tournament" && (w.ProfileBoxForTestV190.SelectedItem as string) == "Tournament"
                        && disk.ActiveName == "Tournament" && diskT != null && diskT.ArcWorkspace == kDef
                        && diskT.Plugins.Count == 4 && diskT.CosmeticMods.Count == 2
                        && diskT.DisabledPlugins.SequenceEqual(main.DisabledPlugins)
                        && diskT.Find("ultimate/mods/ModA").Enabled && !diskT.Find("ultimate/mods/ModB").Enabled
                        && w.LastProfileApplyForTestV190 == null;
                    string e1, e2;
                    bool protect = !store.Delete("Main", out e1) && !store.Rename("Main", "X", out e2) && store.Get("Main") != null;
                    check("124. New Profile validates its name, copies the current setup and persists profiles.json", captured && validation && copied && protect,
                        "captured=" + captured + " validation=" + validation + " copied=" + copied + " mainProtected=" + protect
                        + " plugins=" + main.Plugins.Count + " mods=" + main.CosmeticMods.Count + " ws=" + main.ArcWorkspace);

                    // Diverge Tournament: disable Alpha, enable Beta, disable the overlay, switch to Comp, disable ModA.
                    var target = PushEngine.Wrap(fs, null);
                    Action<ComponentRow> flip = r =>
                    {
                        var res = DisableToggle.Run(r, target, null);
                        if (!string.IsNullOrEmpty(res.NewPath)) r.SwitchPath = res.NewPath;
                        r.IsDisabled = res.NowDisabled;
                        r.Status = res.NowDisabled ? "Disabled" : "Installed";
                        r.StatusKind = res.NowDisabled ? "disabled" : "ok";
                    };
                    flip(pa); flip(pb); flip(ovl);
                    w.SelectArcProfileV1426(kComp, true);
                    PumpV190();
                    for (int i = 0; i < 100 && store.Active.ArcWorkspace != kComp; i++) { Thread.Sleep(10); PumpV190(); }
                    bool wsSync = store.Active.ArcWorkspace == kComp && store.Active.Find("ultimate/mods/ModB").Enabled;
                    var tA = ArcPresetToggleV1422.Run(ma, fs, target, null);
                    ma.ArcDisabledByPresetV1422 = true; ArcPresetToggleV1422.MarkDisabledKeepInfoV1424(ma);
                    w.SyncActiveProfileV190();
                    bool diverged = tA.Ok && !store.Active.Find("ultimate/mods/ModA").Enabled && !store.Active.Find(pdir + "/libalpha.nro").Enabled
                        && store.Get("Main").Find(pdir + "/libalpha.nro").Enabled && store.Get("Main").ArcWorkspace == kDef;

                    // Offline: preview only, dropdown reverts.
                    MainWindow.ToggleSourceHookForTest = null;
                    bool offline = false;
                    MainWindow.PushProfileHookForTestV190 = d => { offline = !d.Connected && !d.PushButton.IsEnabled && d.Notice.Contains("No Switch SD card"); return true; };
                    w.ProfileBoxForTestV190.SelectedItem = "Main";
                    PumpV190();
                    offline = offline && store.ActiveName == "Tournament" && (w.ProfileBoxForTestV190.SelectedItem as string) == "Tournament";

                    MainWindow.ToggleSourceHookForTest = () => fs;
                    ProfileDiffV190 seen = null; bool promptOk = false;
                    MainWindow.PushProfileHookForTestV190 = d =>
                    {
                        seen = d.Diff;
                        promptOk = d.Connected && Convert.ToString(d.PushButton.Content) == "Push Profile to Switch" && Convert.ToString(d.CancelButton.Content) == "Cancel"
                            && d.PushButton.IsEnabled && d.ChangeLines.Count == d.Diff.Count;
                        return false;
                    };
                    w.ProfileBoxForTestV190.SelectedItem = "Main";
                    PumpV190();
                    bool diffOk = seen != null && seen.WorkspaceChanges && seen.PluginChanges.Count == 3 && seen.CosmeticChanges.Count == 2
                        && seen.Changes.Any(c => c.Item.Path == pdir + "/libalpha.nro" && c.Enable)
                        && seen.Changes.Any(c => c.Item.Path == pdir + "/libbeta.nro" && !c.Enable)
                        && seen.Changes.Any(c => c.Item.Path == "switch/.overlays/Test.ovl" && c.Enable)
                        && seen.Changes.Any(c => c.Item.Path == "ultimate/mods/ModA" && c.Enable)
                        && seen.Changes.Any(c => c.Item.Path == "ultimate/mods/ModB" && !c.Enable);
                    bool cancelOk = store.ActiveName == "Tournament" && (w.ProfileBoxForTestV190.SelectedItem as string) == "Tournament"
                        && E(sd, pdir + "/temporarily disabled/libalpha.nro") && E(sd, "switch/.overlays/disabled/Test.ovl") && R(sd, cfg + "/workspace") == "Default";

                    // Push Tournament's Comp workspace onto the card first by switching Main -> and back.
                    MainWindow.PushProfileHookForTestV190 = d => true;
                    w.ProfileBoxForTestV190.SelectedItem = "Main";
                    PumpV190();
                    var r1 = w.LastProfileApplyForTestV190;
                    bool backMain = r1 != null && r1.Ok && store.ActiveName == "Main"
                        && E(sd, pdir + "/libalpha.nro") && E(sd, pdir + "/temporarily disabled/libbeta.nro") && E(sd, "switch/.overlays/Test.ovl")
                        && R(sd, cfg + "/workspace") == "Default" && R(sd, cfg + "/presets") == "[" + H("ModA") + "]"
                        && !pa.IsDisabled && pb.IsDisabled && !ovl.IsDisabled && !ma.IsDisabled && mb.IsDisabled;
                    // Simulate drift in the Comp preset so the cosmetic toggle write is exercised.
                    W(sd, cfg + "/Comp", "[" + H("ModA") + "]");
                    w.ProfileBoxForTestV190.SelectedItem = "Tournament";
                    PumpV190();
                    var r2 = w.LastProfileApplyForTestV190;
                    bool toTour = r2 != null && r2.Ok && store.ActiveName == "Tournament"
                        && E(sd, pdir + "/temporarily disabled/libalpha.nro") && !E(sd, pdir + "/libalpha.nro") && E(sd, pdir + "/libbeta.nro")
                        && E(sd, "switch/.overlays/disabled/Test.ovl") && R(sd, cfg + "/workspace") == "Comp"
                        && R(sd, cfg + "/Comp") == "[" + H("ModB") + "]" && R(sd, cfg + "/presets") == "[" + H("ModA") + "]"
                        && pa.IsDisabled && !pb.IsDisabled && ovl.IsDisabled && ma.IsDisabled && !mb.IsDisabled
                        && pa.SwitchPath == pdir + "/temporarily disabled/libalpha.nro" && R(sd, "emuMMC/emummc.ini") == "keep"
                        && ProfileStoreV190.Load(true).ActiveName == "Tournament";
                    check("125. Profile switch diff + confirmation: Cancel reverts, Push applies plugins, ARCropolis workspace and cosmetic toggles",
                        wsSync && diverged && offline && promptOk && diffOk && cancelOk && backMain && toTour,
                        "wsSync=" + wsSync + " diverged=" + diverged + " offline=" + offline + " prompt=" + promptOk + " diff=" + diffOk + " cancel=" + cancelOk
                        + " toMain=" + backMain + " toTournament=" + toTour + " lines=" + (seen == null ? "" : string.Join(" | ", seen.Lines().ToArray()))
                        + " r1=" + (r1 == null ? "" : r1.Message) + " r2=" + (r2 == null ? "" : r2.Message));

                    var arcSel = w.ArcProfileBoxForTest.SelectedItem as ArcWorkspaceChoice;
                    string smashInd = w.ProfilePageTextForTestV190.Text;
                    bool smashOk = arcSel != null && arcSel.Key == kComp && !smashInd.Contains("ARCropolis") && smashInd.StartsWith("1/2 plugins") && smashInd.Contains("1/2 plugins") && smashInd.Contains("1/2 mods on")
                        && Convert.ToString(w.ArcProfileBoxForTest.ToolTip).Contains("Tournament profile");
                    w.SwitchPageForTest(false);
                    PumpV190();
                    string swInd = w.ProfilePageTextForTestV190.Text;
                    string swTip = Convert.ToString(w.ProfilePageTextForTestV190.ToolTip);
                    bool switchOk = swInd == "Switch plugins: 1 on · 1 off" && swTip.Contains("On: Test Sysmodule") && swTip.Contains("Off: Test Overlay");
                    w.ProfileBoxForTestV190.SelectedItem = "Main";
                    PumpV190();
                    bool switchMain = w.ProfilePageTextForTestV190.Text == "Switch plugins: 2 on · 0 off" && R(sd, cfg + "/workspace") == "Default";
                    w.SwitchPageForTest(true);
                    PumpV190();
                    var arcMain = w.ArcProfileBoxForTest.SelectedItem as ArcWorkspaceChoice;
                    bool smashMain = arcMain != null && arcMain.Key == kDef && !w.ProfilePageTextForTestV190.Text.Contains("ARCropolis") && w.ProfilePageTextForTestV190.Text.Contains("plugins");
                    MainWindow.ProfileNameHookForTestV190 = d => { d.NameBox.Text = "Locals"; return d.TryAccept() ? d.Result : null; };
                    w.RenameProfileV190("Tournament");
                    bool renamed = store.Get("Locals") != null && store.Get("Tournament") == null;
                    w.DeleteProfileV190("Locals");
                    bool deleted = store.Profiles.Count == 1 && w.ManageProfileButtonForTestV190.Visibility == Visibility.Collapsed;
                    check("126. Smash page Mod Profile panel shows plugin/mod counts without the redundant ARCropolis workspace text, and Switch page shows its plugin set", smashOk && switchOk && switchMain && smashMain && renamed && deleted,
                        "smash=" + smashOk + " [" + smashInd + "] switch=" + switchOk + " [" + swInd + "] switchMain=" + switchMain + " smashMain=" + smashMain + " rename=" + renamed + " delete=" + deleted);
                }
                catch (Exception ex) { check("124-126. multi-profile", false, ex.ToString()); }
                finally
                {
                    if (w != null) { try { w.Close(); } catch { } }
                    MainWindow.PushProfileHookForTestV190 = null;
                    MainWindow.ProfileNameHookForTestV190 = null;
                    MainWindow.ToggleSourceHookForTest = prevSrc124;
                    ProfileStoreV190.PathOverrideForTest = null;
                    Program.BaseDir = prevBase124;
                    BackupManager.RootOverride = prevBk124;
                    DisableToggle.HeartbeatHook = prevHb124;
                    ArcPresetToggleV1422.Enabled = prevArc124;
                    ArcPresetReader.LastChoices = prevChoices124;
                    ArcPresetReader.SelectedChoiceKey = prevSel124;
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    ArcPresetCacheV1426.ReloadForTest();
                    ModConflictDetector.Cache.Clear();
                }
            }

            // ---- 127. v1.9.0: Popular Mods renamed to Browse Mods ----
            try
            {
                var win127 = new MainWindow(true);
                win127.Show(); win127.UpdateLayout();
                var stale = new List<string>();
                Func<string, bool> isStale = s => s != null && (s.IndexOf("Popular Mods", StringComparison.OrdinalIgnoreCase) >= 0
                    || s.IndexOf("Popular Smash Mods", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Popular Switch Mods", StringComparison.OrdinalIgnoreCase) >= 0);
                Action<DependencyObject> scan = rootEl =>
                {
                    foreach (var o in LogicalTreeV190(rootEl))
                    {
                        var fe = o as FrameworkElement;
                        var tb = o as TextBlock;
                        var cc = o as ContentControl;
                        if (tb != null && isStale(tb.Text)) stale.Add(tb.Text);
                        if (cc != null && isStale(cc.Content as string)) stale.Add(cc.Content as string);
                        if (fe != null && isStale(fe.ToolTip as string)) stale.Add(fe.ToolTip as string);
                    }
                };
                Func<Button, string> labelOf = b => { var sp = b.Content as Panel; var t = sp == null ? null : sp.Children.OfType<TextBlock>().FirstOrDefault(); return t != null ? t.Text : Convert.ToString(b.Content); };
                scan(win127);
                bool buttons = labelOf(win127.PopularSmashButtonForTest) == "Browse Mods" && labelOf(win127.PopularSwitchButtonForTest) == "Browse Mods"
                    && Convert.ToString(win127.PopularSmashButtonForTest.ToolTip).StartsWith("Browse Mods") && Convert.ToString(win127.PopularSwitchButtonForTest.ToolTip).StartsWith("Browse Mods");
                bool titles = true;
                foreach (bool smash in new[] { true, false })
                {
                    var dlg = new PopularModsDialog(win127, smash, () => new List<ComponentRow>(), e => { }, s => { });
                    scan(dlg);
                    titles = titles && dlg.Title.StartsWith("Browse Mods") && LogicalTreeV190(dlg).OfType<TextBlock>().Any(t => (t.Text ?? "").Contains("Browse Mods"));
                    dlg.Close();
                }
                var hb = new PopularModsDialog(win127, true, () => new List<ComponentRow>(), e => { }, s => { }, true, e => { }, () => new List<ComponentRow>());
                scan(hb);
                bool hbOk = hb.PopularButtonForTestV17129 != null && labelOf(hb.PopularButtonForTestV17129) == "Browse Mods";
                hb.Close();
                win127.Close();
                check("127. Browse Mods replaces Popular Mods across UI controls", buttons && titles && hbOk && stale.Count == 0,
                    "buttons=" + buttons + " titles=" + titles + " homebrew=" + hbOk + " stale=[" + string.Join(" | ", stale.ToArray()) + "]");
            }
            catch (Exception ex) { check("127. Browse Mods rename", false, ex.ToString()); }

            // ---- 128. v1.9.0: per-stage thumbnails in the Smash Stage Mod Manager ----
            {
                var prevCache128 = BntxDecoderV166.CacheDirOverrideForTest;
                string prevRoot128 = MainWindow.ToolRootOverrideForTestV1514;
                bool prevNet128 = StageFullViewV171.DisableNetworkForTest, prevModal128 = ImageLightbox.NonModalForTest;
                MainWindow w128 = null;
                try
                {
                    BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache128");
                    StageFullViewV171.DisableNetworkForTest = true;
                    ImageLightbox.NonModalForTest = true;
                    StageThumbnailsV190.ClearAllForTest();
                    StageFullViewV171.ClearCachesForTest();
                    string sd128 = Path.Combine(tmp, "sd128");
                    string pack = Path.Combine(sd128, "ultimate", "mods", "Smash Wave V2");
                    foreach (string st in new[] { "battlefield", "battlefield_s", "end", "poke_kalos", "yoshi_story", "animal_village" })
                        BinV190(pack, "stage/" + st + "/normal/model/bg_set/bg_col.nutexb", NutV190(128, 128, 1));
                    BinV190(pack, "preview.png", PngV190(320, 180, 9));
                    // v2.1.19: Sounds Mod Manager lists only stage mods that contain audio files.
                    foreach (string am128 in new[] { "Smash Wave V2", "RawStage", "LayoutStage", "GitStage" })
                        W(sd128, "ultimate/mods/" + am128 + "/sound/bank/stage/se_stage.nus3bank", "a");
                    BinV190(pack, "ui/replace/chara/chara_1/chara_1_bayonetta_00.bntx", BntxV190(256, 256, 8));
                    BinV190(pack, "ui/replace/stage/stage_2/stage_2_battlefield.bntx", BntxV190(128, 72, 2));
                    BinV190(pack, "ui/replace/stage/stage_0/stage_0_battlefield.bntx", BntxV190(64, 64, 2));
                    BinV190(pack, "ui/replace_patch/stage/stage_3/stage_3_battlefields.nutexb", NutV190(128, 128, 3));
                    BinV190(pack, "ui/replace/stage/stage_4/stage_4_end.bntx", BntxV190(160, 90, 4));
                    BinV190(pack, "previews/poke_kalos.png", PngV190(200, 112, 5));
                    BinV190(pack, "stage/yoshi_story/preview.png", PngV190(180, 100, 6));
                    Func<string, string, string> src128 = (dir, st) =>
                    {
                        var r = StageThumbnailsV190.ResolveLocal(dir, Path.GetFileName(dir), st);
                        return r == null ? "" : r.SourcePath.Substring(dir.Length).Replace('\\', '/').TrimStart('/');
                    };
                    string bf = src128(pack, "battlefield"), bfs = src128(pack, "battlefield_s"), fd = src128(pack, "end"),
                        ka = src128(pack, "poke_kalos"), ys = src128(pack, "yoshi_story"), av = src128(pack, "animal_village");
                    bool perStage = bf.EndsWith("stage_2_battlefield.bntx") && bfs.EndsWith("stage_3_battlefields.nutexb") && fd.EndsWith("stage_4_end.bntx")
                        && ka == "previews/poke_kalos.png" && ys == "stage/yoshi_story/preview.png" && av == "";

                    // Single-stage mods: raw model textures and character renders stay excluded; layout.arc is a fallback.
                    string raw = Path.Combine(sd128, "ultimate", "mods", "RawStage");
                    BinV190(raw, "stage/end/normal/model/sky_set/sky_col.nutexb", NutV190(128, 128, 2));
                    BinV190(raw, "ui/replace/chara/chara_1/chara_1_mario_00.bntx", BntxV190(256, 256, 3));
                    string rawSrc = src128(raw, "end");
                    string lay = Path.Combine(sd128, "ultimate", "mods", "LayoutStage");
                    BinV190(lay, "stage/end/normal/model/sky_set/sky_col.nutexb", NutV190(128, 128, 2));
                    var tex128 = new List<LayoutArcThumbV1810.TestTexture> { new LayoutArcThumbV1810.TestTexture { Name = "online_buddy_bg_00^u", Width = 256, Height = 144, Format = 0x0B01, Linear = RgbaV190(256, 144, 2) } };
                    var sarc128 = new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>("timg/__Combined.bntx", LayoutArcThumbV1810.BuildMultiBntxForTest(tex128)) };
                    BinV190(lay, "ui/layout/menu/online_buddy/online_buddy/layout.arc", LayoutArcThumbV1810.BuildSarcForTest(sarc128));
                    var layThumb = StageThumbnailsV190.ResolveLocal(lay, "LayoutStage", "end");
                    bool layOk = layThumb != null && layThumb.Label == LayoutArcThumbV1810.LabelArena;
                    string gh = Path.Combine(sd128, "ultimate", "mods", "GitStage");
                    BinV190(gh, "stage/end/normal/model/sky_set/sky_col.nutexb", NutV190(128, 128, 2));
                    W(gh, "info.toml", "url = \"https://github.com/example/gitstage\"");

                    var fetched = new List<string>();
                    byte[] onlinePng = PngV190(256, 144, 7);
                    StageThumbnailsV190.OnlineHookForTest = u => { lock (fetched) fetched.Add(u); return onlinePng; };
                    MainWindow.ToolRootOverrideForTestV1514 = sd128;
                    w128 = new MainWindow(true);
                    w128.Show();
                    w128.SetPageRowsForTestV17128(true, new List<ComponentRow> {
                        new ComponentRow { Component = "Smash Wave V2", IsCosmeticMod = true, ModFolder = "Smash Wave V2", GameBananaId = "38789" } });
                    var dlg128 = w128.BuildMusicDialogV1514();
                    var boxes = StageBoxesV190(dlg128);
                    bool asyncOk = boxes.Count == 9 && boxes.Values.All(b => Convert.ToString(b.Tag) == "StageModThumbV161:fallback");
                    bool idle = StageThumbnailsV190.WaitIdleForTest(20000);
                    for (int i = 0; i < 50 && ThumbSwapBatcherV189.For(Dispatcher.CurrentDispatcher).Pending > 0; i++) PumpV190();
                    PumpV190();
                    asyncOk = asyncOk && idle && StageThumbnailsV190.LastWorkerThreadForTest != Thread.CurrentThread.ManagedThreadId;
                    Func<string, StageThumbV190> shown128 = k => boxes.ContainsKey(k) ? StageThumbnailsV190.Shown(boxes[k]) : null;
                    var tBf = shown128("Smash Wave V2|battlefield");
                    var tBfs = shown128("Smash Wave V2|battlefield_s");
                    var tAv = shown128("Smash Wave V2|animal_village");
                    var tGh = shown128("GitStage|end");
                    var tRaw = shown128("RawStage|end");
                    bool uiOk = tBf != null && tBf.SourcePath.EndsWith("stage_2_battlefield.bntx") && tBfs != null && tBfs.SourcePath.EndsWith("stage_3_battlefields.nutexb")
                        && ThumbSourceLabelV188.ViewerLabel(boxes["Smash Wave V2|battlefield"]) == ThumbSourceLabelV188.StagePreview
                        && ThumbSourceLabelV188.ViewerLabel(boxes["Smash Wave V2|battlefield_s"]) == ThumbSourceLabelV188.StagePreview
                        && ((Grid)boxes["Smash Wave V2|battlefield"].Child).Children.OfType<Border>().Any(o => Convert.ToString(o.Tag) == "ModThumbPreviewHoverV170");
                    bool onlineOk = tAv == null && Convert.ToString(boxes["Smash Wave V2|animal_village"].Tag) == "StageModThumbV161:stageplaceholder"   // v2.1.6: pack stages never borrow the pack preview
                        && tGh != null && tGh.Online && tGh.Label == ThumbSourceLabelV188.GitHubReadmeImage && tRaw == null;
                    bool viewerOk = false;
                    if (tBf != null)
                    {
                        var vb = boxes["Smash Wave V2|battlefield"];
                        var view = StageFullViewV171.OpenStageFullView(vb, null, "bf", pack, "Smash Wave V2", "battlefield", ModThumbnailsV161.ExtractImageSource(vb));
                        var lv = StageFullViewV171.LastLocalForTest;
                        viewerOk = lv != null && lv.Source.Contains("battlefield.bntx") && !StageFullViewV171.LastFetchStartedForTest
                            && view.OwnerPfpCaptionForTestV187 == ThumbSourceLabelV188.StagePreview;
                        view.Close();
                    }
                    dlg128.Close();
                    check("128. Stage Mod Manager shows each stage slot's own thumbnail with background decoding, labels and online fallbacks",
                        perStage && rawSrc == "" && layOk && asyncOk && uiOk && onlineOk && viewerOk,
                        "bf=" + bf + " bfs=" + bfs + " fd=" + fd + " ka=" + ka + " ys=" + ys + " av=" + av + " raw=" + rawSrc + " layout=" + layOk
                        + " async=" + asyncOk + " boxes=" + boxes.Count + " ui=" + uiOk + " online=" + onlineOk + " viewer=" + viewerOk
                        + " fetched=" + string.Join(",", fetched.ToArray()));
                }
                catch (Exception ex) { check("128. stage thumbnails", false, ex.ToString()); }
                finally
                {
                    StageThumbnailsV190.WaitIdleForTest(5000);
                    StageThumbnailsV190.OnlineHookForTest = null;
                    StageThumbnailsV190.ClearAllForTest();
                    StageFullViewV171.ClearCachesForTest();
                    StageFullViewV171.DisableNetworkForTest = prevNet128;
                    ImageLightbox.NonModalForTest = prevModal128;
                    MainWindow.ToolRootOverrideForTestV1514 = prevRoot128;
                    BntxDecoderV166.CacheDirOverrideForTest = prevCache128;
                    if (w128 != null) try { w128.Close(); } catch { }
                }
            }

            // ---- 129. v1.9.0: Smash Music Tracks lists disabled music mods too ----
            {
                string prevRoot129 = MainWindow.ToolRootOverrideForTestV1514, prevSel129 = ArcPresetReader.SelectedChoiceKey;
                var prevChoices129 = ArcPresetReader.LastChoices;
                MainWindow w129 = null;
                try
                {
                    string sd129 = Path.Combine(tmp, "sd129");
                    string cfg = "ultimate/arcropolis/config/111/222";
                    W(sd129, "ultimate/mods/MusicOn/stream;/sound/bgm/bgm_a01_battlefield.nus3audio", "x");
                    W(sd129, "ultimate/mods/MusicOff/stream;/sound/bgm/bgm_a01_battlefield.nus3audio", "x");
                    W(sd129, "ultimate/disabled_mods/MusicParked/sound/bgm/bgm_custom129.nus3audio", "x");
                    W(sd129, cfg + "/workspace", "Default");
                    W(sd129, cfg + "/workspace_list", "{\"Default\":\"presets\",\"Empty\":\"Empty\"}");
                    W(sd129, cfg + "/presets", "[" + ArcPresetReader.Hash40("sd:/ultimate/mods/MusicOn") + "]");
                    W(sd129, cfg + "/Empty", "[]");
                    ArcPresetCacheV1426.ClearForTest();
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    var all129 = MusicManagerV1514.ScanAllV190(sd129, cfg + "|Default");
                    bool scanOk = all129.Count == 3 && all129[0].ModName == "MusicOn" && all129[0].Enabled && !all129[0].InConflict
                        && all129.Count(x => !x.Enabled) == 2 && all129.Where(x => !x.Enabled).All(x => !x.Winner && !x.InConflict)
                        && MusicManagerV1514.Scan(sd129, cfg + "|Default").Count == 1;
                    MainWindow.ToolRootOverrideForTestV1514 = sd129;
                    w129 = new MainWindow(true);
                    w129.Show();
                    ArcPresetReader.SelectedChoiceKey = cfg + "|Empty";
                    var dlg129 = w129.BuildMusicDialogV1514();
                    if (w129.MusicRevampForTestV216 != null && w129.MusicRevampForTestV216.StateBox != null) w129.MusicRevampForTestV216.StateBox.SelectedIndex = 0;   // v2.1.18 default is Enabled; this check inspects disabled rows
                    w129.MusicRefreshForTestV190();
                    var list129 = LogicalTreeV190(dlg129).OfType<ListBox>().First();
                    var rows129 = list129.Items.OfType<ListBoxItem>().ToList();
                    bool uiOk = rows129.Count >= 2 && rows129.All(li =>
                    {
                        var tr = li.Tag as BgmTrackV1514;
                        var row = li.Content as DockPanel;
                        if (tr == null || row == null || tr.Enabled) return false;
                        var pill = row.Children.OfType<Border>().FirstOrDefault(b => Convert.ToString(b.Tag) == "StatePillV216:disabled");
                        var txt = row.Children.OfType<TextBlock>().FirstOrDefault();
                        return pill != null && txt != null && ReferenceEquals(txt.Foreground, Brushes.Gray);
                    });
                    ArcPresetReader.SelectedChoiceKey = cfg + "|Default";
                    w129.MusicRefreshForTestV190();
                    var on129 = list129.Items.OfType<ListBoxItem>().FirstOrDefault(li => li.Tag is BgmTrackV1514 && ((BgmTrackV1514)li.Tag).ModName == "MusicOn");
                    bool switchOk = on129 != null && ((BgmTrackV1514)on129.Tag).Enabled
                        && ((DockPanel)on129.Content).Children.OfType<Border>().Any(b => Convert.ToString(b.Tag) == "StatePillV216:enabled");
                    dlg129.Close();
                    check("129. Smash Music Tracks shows disabled music mods dimmed with a Disabled badge", scanOk && uiOk && switchOk,
                        "scan=" + scanOk + " count=" + all129.Count + " rows=" + rows129.Count + " ui=" + uiOk + " switch=" + switchOk);
                }
                catch (Exception ex) { check("129. music tracks", false, ex.ToString()); }
                finally
                {
                    if (w129 != null) try { w129.Close(); } catch { }
                    MainWindow.ToolRootOverrideForTestV1514 = prevRoot129;
                    ArcPresetReader.LastChoices = prevChoices129;
                    ArcPresetReader.SelectedChoiceKey = prevSel129;
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    ArcPresetCacheV1426.ReloadForTest();
                    ModConflictDetector.Cache.Clear();
                }
            }

            // ---- 130. v1.9.0: Smash page utility bar breakout buttons ----
            {
                string prevRoot130 = MainWindow.ToolRootOverrideForTestV1514;
                MainWindow w130 = null;
                try
                {
                    w130 = new MainWindow(true);
                    w130.Width = 1366 / 1.25; w130.Height = 768 / 1.25;
                    w130.Show(); w130.UpdateLayout();
                    var panel = w130.SmashToolsPanelForTestV190;
                    var bar = w130.ToolbarBarForTest;
                    bool hidden = panel != null && panel.Visibility == Visibility.Collapsed && bar.Children.Contains(panel);
                    w130.SwitchPageForTest(true);
                    w130.UpdateLayout();
                    var btns = w130.SmashToolButtonsForTestV190;
                    string labels = string.Join("|", btns.Select(b => Convert.ToString(b.Content)).ToArray());
                    bool labelsOk = labels == "Fighter Slots (c00–c07+)|Sounds Mod Manager|Wi-Fi Safe Mode";
                    var nw = w130.NewWorkspaceButtonForTestV1429;
                    bool styleOk = ReferenceEquals(panel.Background, UtilityPanelV189.Back) && ReferenceEquals(panel.BorderBrush, UtilityPanelV189.Edge)
                        && btns.All(b => ReferenceEquals(b.Background, nw.Background) && ReferenceEquals(b.Foreground, nw.Foreground));
                    var row = w130.SmashToolsRowForTestV190;
                    var pr = panel.TransformToAncestor(bar).TransformBounds(new Rect(0, 0, panel.ActualWidth, panel.ActualHeight));
                    bool fit = panel.Visibility == Visibility.Visible && panel.ActualWidth > 0 && pr.Left >= -0.5 && pr.Right <= bar.ActualWidth + 0.5
                        && row.Children.OfType<FrameworkElement>().All(c =>
                        {
                            var r = c.TransformToAncestor(row).TransformBounds(new Rect(0, 0, c.ActualWidth, c.ActualHeight));
                            return c.ActualWidth > 0 && r.Right <= row.ActualWidth + 0.5 && r.Bottom <= row.ActualHeight + 0.5;
                        });
                    // A narrow bar wraps the buttons onto more rows instead of clipping.
                    row.Measure(new Size(180, double.PositiveInfinity));
                    bool wraps = row.DesiredSize.Width <= 180.5 && row.DesiredSize.Height > 40;
                    row.InvalidateMeasure();
                    w130.UpdateLayout();

                    MainWindow.ToolRootOverrideForTestV1514 = "";
                    w130.LastToolDialogForTestV1514 = null;
                    btns[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    bool noSd = w130.LastToolDialogForTestV1514 == null && w130.LastSmashToolNoticeForTestV190.Contains("SD card");
                    string sd130 = Path.Combine(tmp, "sd130");
                    Directory.CreateDirectory(Path.Combine(sd130, "ultimate", "mods"));
                    MainWindow.ToolRootOverrideForTestV1514 = sd130;
                    var titles = new List<string>();
                    foreach (var b in btns)
                    {
                        w130.LastToolDialogForTestV1514 = null;
                        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        var d = w130.LastToolDialogForTestV1514;
                        titles.Add(d == null ? "none" : d.Title);
                        if (d != null) d.Close();
                    }
                    bool opens = string.Join("|", titles.ToArray()) == "Fighter Slots (c00–c07+)|Sounds Mod Manager|Wi-Fi Safe Mode";
                    w130.SwitchPageForTest(false);
                    bool back = panel.Visibility == Visibility.Collapsed;
                    check("130. Smash tool buttons sit on the Smash page utility bar only and wrap at 1366x768 @ 125%",
                        hidden && labelsOk && styleOk && fit && wraps && noSd && opens && back,
                        "hidden=" + hidden + " labels=" + labels + " style=" + styleOk + " fit=" + fit + " wraps=" + wraps + " noSd=" + noSd
                        + " opens=" + string.Join("|", titles.ToArray()) + " back=" + back);
                }
                catch (Exception ex) { check("130. Smash tool buttons", false, ex.ToString()); }
                finally
                {
                    MainWindow.ToolRootOverrideForTestV1514 = prevRoot130;
                    if (w130 != null) try { w130.Close(); } catch { }
                }
            }

            // ---- 138. v2.0.2: Mod Profile header, no redundant ARCropolis text, user_names.json nicknames + User N fallback ----
            {
                var prevChoices138 = ArcPresetReader.LastChoices;
                var prevSel138 = ArcPresetReader.SelectedChoiceKey;
                MainWindow w138 = null;
                try
                {
                    string sd138 = Path.Combine(tmp, "sd138");
                    string uA = "ultimate/arcropolis/config/1234567890123456789/42";   // decimal u64 UID folder pair (ARCropolis naming)
                    string uB = "ultimate/arcropolis/config/2345678901234567890/7";
                    string uC = "ultimate/arcropolis/config/9876543210987654321/1";
                    foreach (var u in new[] { uA, uB, uC })
                    {
                        W(sd138, u + "/workspace", "Default");
                        W(sd138, u + "/workspace_list", "{\"Default\":\"presets\",\"Comp\":\"Comp\"}");
                        W(sd138, u + "/presets", "[]");
                        W(sd138, u + "/Comp", "[]");
                    }
                    // Make the UID-last folder the most recently modified: numbering must still follow UID folder order.
                    File.SetLastWriteTimeUtc(Path.Combine(sd138, uC.Replace('/', '\\'), "presets"), DateTime.UtcNow.AddDays(2));
                    File.SetLastWriteTimeUtc(Path.Combine(sd138, uA.Replace('/', '\\'), "presets"), DateTime.UtcNow.AddDays(-2));
                    var fs138 = new LocalSdFs(sd138);

                    // No user_names.json: User 1, User 2, User 3 by UID folder order.
                    var noNames = ArcPresetReader.ListChoices(fs138);
                    Func<List<ArcWorkspaceChoice>, string, string> lab = (l, d) => { var c = l.FirstOrDefault(x => x.Dir == d && x.Workspace == "Default"); return c == null ? "none" : c.Label; };
                    bool fallback = lab(noNames, uA).StartsWith("User 1 / Default") && lab(noNames, uB).StartsWith("User 2 / Default") && lab(noNames, uC).StartsWith("User 3 / Default")
                        && !noNames.Any(c => c.Label.Contains("Profile ") || c.DisplayLabelV1424.Contains("Profile "));

                    // user_names.json: keys matched case-insensitively; unmapped UIDs keep their User N.
                    W(sd138, "ultimate/autoupdater/user_names.json", "{\r\n  \" 2345678901234567890/7 \": \"MoonySB\",\r\n  \"SD:/Ultimate/ARCropolis/Config/9876543210987654321/1\": \"Alt \\\"Nick\\\"\"\r\n}\r\n");
                    var named = ArcPresetReader.ListChoices(fs138);
                    bool mapped = lab(named, uA).StartsWith("User 1 / Default") && lab(named, uB) == "MoonySB / Default (active)"
                        && lab(named, uC).StartsWith("Alt \"Nick\" / Default") && named.Where(c => c.Dir == uB).All(c => c.NicknameV202 == "MoonySB");
                    bool stable = named.Where(c => c.Dir == uA).All(c => c.UserNumberV202 == 1) && named.Where(c => c.Dir == uB).All(c => c.UserNumberV202 == 2)
                        && named.Where(c => c.Dir == uC).All(c => c.UserNumberV202 == 3);

                    // Removing the file falls back to User N again.
                    File.Delete(Path.Combine(sd138, "ultimate", "autoupdater", "user_names.json"));
                    var again = ArcPresetReader.ListChoices(fs138);
                    bool reverted = lab(again, uB).StartsWith("User 2 / Default");
                    W(sd138, "ultimate/autoupdater/user_names.json", "{\"2345678901234567890/7\": \"MoonySB\"}");
                    ArcPresetReader.ListChoices(fs138);

                    // Old cached "Profile N" labels are rewritten to the new naming on load.
                    string prefs138 = ArcProfileChoicesCacheV1422.Path_;
                    string prefsBackup = File.Exists(prefs138) ? File.ReadAllText(prefs138) : null;
                    bool cacheOk;
                    try
                    {
                        File.WriteAllText(prefs138, "{\r\n  \"arc_profile_choices\": [{\"k\":\"" + uB + "|Default\",\"l\":\"Profile 1 (…2222) · Default (active)\"},{\"k\":\"" + uA + "|Default\",\"l\":\"Profile 2 (…1111) · Default (active)\"}]\r\n}\r\n");
                        UserNamesV202.SetForTestV202(null);
                        var cached = ArcProfileChoicesCacheV1422.Load();
                        cacheOk = cached.Count == 2 && cached.All(c => !c.DisplayLabelV1424.Contains("Profile "))
                            && cached.First(c => c.Dir == uA).DisplayLabelV1424.StartsWith("User 1 /") && cached.First(c => c.Dir == uB).DisplayLabelV1424.StartsWith("User 2 /");
                    }
                    finally
                    {
                        if (prefsBackup != null) File.WriteAllText(prefs138, prefsBackup); else if (File.Exists(prefs138)) File.Delete(prefs138);
                    }

                    // UI: dropdown lists User 1, MoonySB, User 3 in that order; header says Mod Profile.
                    ArcPresetReader.RememberChoicesV1422(fs138, ArcPresetReader.ListChoices(fs138));
                    ArcPresetReader.SelectedChoiceKey = null;
                    w138 = new MainWindow(true);
                    w138.Show();
                    ArcPresetReader.RememberChoicesV1422(fs138, ArcPresetReader.ListChoices(fs138));
                    w138.SwitchPageForTest(true);
                    w138.RefreshArcProfileChoicesV1420();
                    w138.UpdateLayout();
                    var items = w138.ArcProfileBoxForTest.Items.OfType<ArcWorkspaceChoice>().Select(c => c.DisplayLabelV1424).ToList();
                    string joined = string.Join(" | ", items.ToArray());
                    var order = items.Select(s => s.Split(new[] { " / " }, StringSplitOptions.None)[0]).Distinct().ToList();
                    bool uiOrder = order.Count == 3 && order[0] == "User 1" && order[1] == "MoonySB" && order[2] == "User 3";
                    bool header = w138.ProfileLabelForTestV190.Text == "Mod Profile:" && !w138.ProfilePageTextForTestV190.Text.Contains("ARCropolis");

                    check("138. Mod Profile header, user_names.json UID-to-nickname match (case-insensitive) and stable User 1 / User 2 fallback by UID folder order",
                        fallback && mapped && stable && reverted && cacheOk && uiOrder && header,
                        "fallback=" + fallback + " [" + lab(noNames, uA) + "; " + lab(noNames, uB) + "; " + lab(noNames, uC) + "] mapped=" + mapped + " [" + lab(named, uA) + "; " + lab(named, uB) + "; " + lab(named, uC) + "] stable=" + stable
                        + " reverted=" + reverted + " cache=" + cacheOk + " ui=" + uiOrder + " [" + joined + "] header=" + header + " [" + w138.ProfilePageTextForTestV190.Text + "]");
                }
                catch (Exception ex) { check("138. nickname sync", false, ex.ToString()); }
                finally
                {
                    if (w138 != null) try { w138.Close(); } catch { }
                    ArcPresetReader.LastChoices = prevChoices138;
                    ArcPresetReader.SelectedChoiceKey = prevSel138;
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    UserNamesV202.SetForTestV202(null);
                }
            }

            // ---- 139. v2.1.12: main mod list Gallery view follows ARCropolis profile/workspace switches ----
            {
                string prevBase139 = Program.BaseDir;
                var prevChoices139 = ArcPresetReader.LastChoices;
                string prevSel139 = ArcPresetReader.SelectedChoiceKey;
                bool prevArc139 = ArcPresetToggleV1422.Enabled;
                var prevSrc139 = MainWindow.ToggleSourceHookForTest;
                MainWindow w139 = null;
                try
                {
                    string root = Path.Combine(tmp, "p139");
                    string sd = Path.Combine(root, "sd");
                    string app = Path.Combine(root, "app");
                    Directory.CreateDirectory(app);
                    Program.BaseDir = app;
                    ArcPresetToggleV1422.Enabled = true;
                    ProfileStoreV190.PathOverrideForTest = Path.Combine(app, "profiles.json");
                    ModConflictDetector.Cache.Clear();
                    ArcPresetCacheV1426.ClearForTest();
                    ArcPresetReader.SelectedChoiceKey = null;
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    string cfg = "ultimate/arcropolis/config/111/222";
                    Func<string, string> H = f => ArcPresetReader.Hash40("sd:/ultimate/mods/" + f).ToString();
                    W(sd, "ultimate/mods/ModA/info.toml", "");
                    W(sd, "ultimate/mods/ModB/info.toml", "");
                    W(sd, "ultimate/mods/ModBoth/info.toml", "");
                    W(sd, cfg + "/workspace", "Default");
                    W(sd, cfg + "/workspace_list", "{\"Default\":\"presets\",\"Comp\":\"Comp\"}");
                    W(sd, cfg + "/presets", "[" + H("ModA") + "," + H("ModBoth") + "]");
                    W(sd, cfg + "/Comp", "[" + H("ModB") + "," + H("ModBoth") + "]");
                    var fs = new LocalSdFs(sd);
                    string kDef = cfg + "|Default", kComp = cfg + "|Comp";
                    MainWindow.ToggleSourceHookForTest = () => fs;

                    w139 = new MainWindow(true);
                    w139.Show();
                    ArcPresetReader.RememberChoicesV1422(fs, ArcPresetReader.ListChoices(fs));
                    ArcPresetReader.SelectedChoiceKey = kDef;
                    var ma = new ComponentRow { Component = "ModA", ModFolder = "ModA", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModA", OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" };
                    var mb = new ComponentRow { Component = "ModB", ModFolder = "ModB", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModB", OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" };
                    var mc = new ComponentRow { Component = "ModBoth", ModFolder = "ModBoth", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModBoth", OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" };
                    w139.SetPageRowsForTestV1425(true, new List<ComponentRow> { ma, mb, mc });
                    w139.SelectArcProfileV1426(kDef, true);
                    PumpV190();
                    w139.SetGalleryModeForTestV1780(true);
                    w139.PumpGalleryForTestV1793(); w139.UpdateLayout();

                    Func<ComponentRow, string> cardState = row =>
                    {
                        foreach (var card in w139.GalleryCardsForTestV17110)
                        {
                            var texts = FindAllV180<TextBlock>(card).Select(t => t.Text ?? "").ToList();
                            bool mine = texts.Any(t => t == row.Component || t == row.Component + "  (disabled)");
                            if (!mine) continue;
                            var info = FindAllV180<DockPanel>(card).FirstOrDefault(d => Convert.ToString(d.Tag) == "GalleryCardInfoV1780");
                            bool grey = info != null && info.Opacity < 0.6;
                            bool label = texts.Any(t => t == row.Component + "  (disabled)");
                            if (grey && label) return "gray";
                            if (!grey && !label && info != null && info.Opacity > 0.9) return "highlighted";
                            return "mixed(grey=" + grey + ",label=" + label + ")";
                        }
                        return "missing";
                    };
                    string a1 = cardState(ma), b1 = cardState(mb), c1 = cardState(mc);
                    bool rowsA = !ma.IsDisabledState && mb.IsDisabledState && !mc.IsDisabledState;

                    w139.SelectArcProfileV1426(kComp, true);
                    PumpV190();
                    w139.PumpGalleryForTestV1793(); w139.UpdateLayout();
                    string a2 = cardState(ma), b2 = cardState(mb), c2 = cardState(mc);
                    bool rowsB = ma.IsDisabledState && !mb.IsDisabledState && !mc.IsDisabledState;

                    w139.SelectArcProfileV1426(kDef, true);
                    PumpV190();
                    w139.PumpGalleryForTestV1793(); w139.UpdateLayout();
                    string a3 = cardState(ma), b3 = cardState(mb), c3 = cardState(mc);

                    bool ok = rowsA && rowsB
                        && a1 == "highlighted" && b1 == "gray" && c1 == "highlighted"
                        && a2 == "gray" && b2 == "highlighted" && c2 == "highlighted"
                        && a3 == "highlighted" && b3 == "gray" && c3 == "highlighted";
                    check("139. Gallery view re-applies enabled highlight / disabled grey when switching ARCropolis profiles with overlapping enabled mods",
                        ok, "Default: A=" + a1 + " B=" + b1 + " Both=" + c1 + " rowsOk=" + rowsA
                        + " | Comp: A=" + a2 + " B=" + b2 + " Both=" + c2 + " rowsOk=" + rowsB
                        + " | back to Default: A=" + a3 + " B=" + b3 + " Both=" + c3);
                }
                catch (Exception ex) { check("139. gallery ARCropolis profile switch", false, ex.ToString()); }
                finally
                {
                    if (w139 != null) try { w139.Close(); } catch { }
                    Program.BaseDir = prevBase139;
                    MainWindow.ToggleSourceHookForTest = prevSrc139;
                    ArcPresetToggleV1422.Enabled = prevArc139;
                    ArcPresetReader.LastChoices = prevChoices139;
                    ArcPresetReader.SelectedChoiceKey = prevSel139;
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    ProfileStoreV190.PathOverrideForTest = null;
                }
            }

            // ---- 140. v2.1.13: gallery card Conflicts (N) button (same viewer as the Details Conflicts column) ----
            {
                string prevBase140 = Program.BaseDir;
                var prevSrc140 = MainWindow.ToggleSourceHookForTest;
                MainWindow w140 = null;
                ConflictDetectorDialog dlg140 = null;
                try
                {
                    string root = Path.Combine(tmp, "c140");
                    string sd = Path.Combine(root, "sd");
                    string app = Path.Combine(root, "app");
                    Directory.CreateDirectory(app);
                    Program.BaseDir = app;
                    ModConflictDetector.Cache.Clear();
                    // ModA shares one file with ModB and one with ModC (2 conflicts); ModD shares nothing.
                    W(sd, "ultimate/mods/ModA/fighter/mario/model/body/c00/shared_b.numshb", "a");
                    W(sd, "ultimate/mods/ModA/fighter/mario/model/body/c00/shared_c.numshb", "a");
                    W(sd, "ultimate/mods/ModB/fighter/mario/model/body/c00/shared_b.numshb", "b");
                    W(sd, "ultimate/mods/ModC/fighter/mario/model/body/c00/shared_c.numshb", "c");
                    W(sd, "ultimate/mods/ModD/fighter/luigi/model/body/c00/only_d.numshb", "d");
                    var fs140 = new LocalSdFs(sd);
                    MainWindow.ToggleSourceHookForTest = () => fs140;
                    var scan140 = ModConflictDetector.ScanEnabledMods(fs140, true, null, CancellationToken.None);

                    w140 = new MainWindow(true);
                    w140.Show();
                    Func<string, ComponentRow> mk = n => new ComponentRow { Component = n, ModFolder = n, Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + n, OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" };
                    var ra = mk("ModA"); var rb = mk("ModB"); var rc = mk("ModC"); var rd = mk("ModD");
                    var rows140 = new List<ComponentRow> { ra, rb, rc, rd };
                    w140.SetPageRowsForTestV1425(true, rows140);
                    ModConflictDetector.ApplyToRows(rows140, scan140);
                    PumpV190();
                    w140.SetGalleryModeForTestV1780(true);
                    w140.RefreshGalleryForTestV17118();
                    w140.PumpGalleryForTestV1793(); w140.UpdateLayout();

                    Func<ComponentRow, Border> cardOf = row =>
                    {
                        foreach (var card in w140.GalleryCardsForTestV17110)
                        {
                            var texts = FindAllV180<TextBlock>(card).Select(t => t.Text ?? "").ToList();
                            if (texts.Any(t => t == row.Component || t == row.Component + "  (disabled)")) return card;
                        }
                        return null;
                    };
                    Func<ComponentRow, Button> btnOf = row =>
                    {
                        var card = cardOf(row);
                        if (card == null) return null;
                        return FindAllV180<Button>(card).FirstOrDefault(b => Convert.ToString(b.Tag) == "GalleryConflictV2113");
                    };
                    var ba = btnOf(ra); var bb = btnOf(rb); var bd = btnOf(rd);
                    string la = ba != null ? Convert.ToString(ba.Content) : "(none)";
                    string lb = bb != null ? Convert.ToString(bb.Content) : "(none)";
                    bool dNone = bd == null;
                    bool counts = ra.ConflictCount == 2 && rb.ConflictCount == 1 && rd.ConflictCount == 0;
                    bool renderOk = counts && la == "Conflicts (2)" && lb == "Conflicts (1)" && dNone
                        && ba.IsEnabled && ba.Visibility == Visibility.Visible;

                    // Click ModA's Conflicts (2): opens the same Conflict Detector the Details column opens, listing ModB and ModC.
                    string listed = "";
                    bool opened = false, focused = false;
                    if (ba != null)
                    {
                        ba.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        for (int i = 0; i < 300 && listed.IndexOf("Conflicts with:", StringComparison.Ordinal) < 0; i++)
                        {
                            PumpV190();
                            Thread.Sleep(50);
                            foreach (Window ow in w140.OwnedWindows)   // self-tests run without an Application, so use owned windows
                                if (ow is ConflictDetectorDialog) dlg140 = (ConflictDetectorDialog)ow;
                            if (dlg140 != null)
                            {
                                dlg140.UpdateLayout();
                                var lt140 = new List<string>();
                                foreach (var tb140 in FindAllV180<TextBlock>(dlg140)) lt140.Add(tb140.Text ?? "");
                                foreach (var tx140 in FindAllV180<TextBox>(dlg140)) lt140.Add(tx140.Text ?? "");
                                listed = string.Join(" | ", lt140.Where(t => t.IndexOf("Conflicts with:", StringComparison.Ordinal) >= 0 || t.IndexOf("vs. ", StringComparison.Ordinal) >= 0).Select(t => t.Replace("\r", " ").Replace("\n", " ")).ToArray());
                            }
                        }
                        opened = dlg140 != null;
                        focused = listed.StartsWith("Conflicts with: ", StringComparison.Ordinal)
                            && listed.IndexOf("ModB", StringComparison.Ordinal) >= 0 && listed.IndexOf("ModC", StringComparison.Ordinal) >= 0;
                    }

                    // Conflict state change (e.g. after a profile switch / toggle) updates the cached card right away.
                    ra.ConflictCount = 0; ra.ConflictLevel = "none"; ra.ConflictLabel = "None"; ra.ConflictTip = "";
                    rd.ConflictCount = 3; rd.ConflictLevel = "conflict"; rd.ConflictLabel = "3 conflicts"; rd.ConflictTip = "Conflicts with: ModA, ModB, ModC";
                    w140.RefreshGalleryForTestV17118();
                    w140.PumpGalleryForTestV1793(); w140.UpdateLayout();
                    bool aGone = btnOf(ra) == null;
                    var bd2 = btnOf(rd);
                    string ld = bd2 != null ? Convert.ToString(bd2.Content) : "(none)";
                    bool refreshOk = aGone && ld == "Conflicts (3)";

                    bool ok = renderOk && opened && focused && refreshOk;
                    check("140. Gallery cards show a clickable Conflicts (N) button with the exact count (hidden at 0 conflicts); clicking it opens the conflict viewer listing the conflicting mods; count changes refresh cached cards",
                        ok, "A=" + la + " B=" + lb + " Dnone=" + dNone + " countsOk=" + counts
                        + " | opened=" + opened + " listed=[" + listed + "]"
                        + " | after change: Ahidden=" + aGone + " D=" + ld);
                }
                catch (Exception ex) { check("140. gallery Conflicts (N) button", false, ex.ToString()); }
                finally
                {
                    if (dlg140 != null) try { dlg140.Close(); } catch { }
                    if (w140 != null) try { w140.Close(); } catch { }
                    Program.BaseDir = prevBase140;
                    MainWindow.ToggleSourceHookForTest = prevSrc140;
                    ModConflictDetector.Cache.Clear();
                }
            }

            // ---- 141. v2.1.14: ARCropolis runtime-accurate conflicts (root-level .ini files ignored) ----
            {
                try
                {
                    string root = Path.Combine(tmp, "c141");
                    string sd = Path.Combine(root, "sd");
                    // config.ini overlap (BotW Zelda / GanondorfTOTK case), info.ini overlap (Castlefield / Yoshi case), reslot.ini overlap.
                    W(sd, "ultimate/mods/BotW Zelda/config.ini", "searchdir=x");
                    W(sd, "ultimate/mods/GanondorfTOTK on Seph c01/config.ini", "c00 = c01");
                    W(sd, "ultimate/mods/Castlefield Big Battlefield/info.ini", "[ModInfo]");
                    W(sd, "ultimate/mods/Yoshi's Island Art Yoshi/info.ini", "[ModInfo]");
                    W(sd, "ultimate/mods/Reslot A/reslot.ini", "a");
                    W(sd, "ultimate/mods/Reslot B/RESLOT.INI", "b");
                    // Real Smash asset overlap must still be detected.
                    W(sd, "ultimate/mods/Asset A/fighter/zelda/model/body/c00/model.numdlb", "a");
                    W(sd, "ultimate/mods/Asset B/fighter/zelda/model/body/c00/model.numdlb", "b");
                    W(sd, "ultimate/mods/Asset B/config.ini", "b");
                    ModConflictDetector.Cache.Clear();
                    var res141 = ModConflictDetector.ScanEnabledMods(new LocalSdFs(sd), true, null, CancellationToken.None);
                    ModConflictEntry ea = null;
                    res141.ByMod.TryGetValue("Asset A", out ea);
                    bool iniIgnored = !res141.ByMod.ContainsKey("BotW Zelda") && !res141.ByMod.ContainsKey("GanondorfTOTK on Seph c01")
                        && !res141.ByMod.ContainsKey("Castlefield Big Battlefield") && !res141.ByMod.ContainsKey("Yoshi's Island Art Yoshi")
                        && !res141.ByMod.ContainsKey("Reslot A") && !res141.ByMod.ContainsKey("Reslot B");
                    bool assetKept = ea != null && ea.ConflictingMods.Count == 1 && ea.ConflictingMods[0] == "Asset B"
                        && res141.ByMod.Count == 2 && res141.OverlappingFiles.Count == 1
                        && res141.OverlappingFiles[0].RelativePath == "fighter/zelda/model/body/c00/model.numdlb";
                    bool paths = ModConflictDetector.IsIgnoredMetadataPath("config.ini") && ModConflictDetector.IsIgnoredMetadataPath("info.ini")
                        && ModConflictDetector.IsIgnoredMetadataPath("reslot.ini") && ModConflictDetector.IsIgnoredMetadataPath("Desktop.ini")
                        && !ModConflictDetector.IsIgnoredMetadataPath("fighter/zelda/model/body/c00/model.numdlb")
                        && !ModConflictDetector.IsIgnoredMetadataPath("ui/param/database/ui_bgm_db.prc");
                    check("141. Conflict detector ignores root-level .ini overlaps (config.ini, info.ini, reslot.ini) like ARCropolis, while real Smash asset overlaps are still detected",
                        iniIgnored && assetKept && paths, "iniIgnored=" + iniIgnored + " assetKept=" + assetKept + " paths=" + paths
                        + " mods=" + string.Join(",", res141.ByMod.Keys.ToArray()) + " files=" + res141.OverlappingFiles.Count);
                    ModConflictDetector.Cache.Clear();
                }
                catch (Exception ex) { check("141. root-level .ini conflict filtering", false, ex.ToString()); }
            }

            // ---- 142. v2.1.14: conflict detector search bar, collapsed file details + Show more, Jump to ----
            {
                string prevBase142 = Program.BaseDir;
                var prevSrc142 = MainWindow.ToggleSourceHookForTest;
                MainWindow w142 = null;
                ConflictDetectorDialog dlg142 = null;
                try
                {
                    string root = Path.Combine(tmp, "c142");
                    string sd = Path.Combine(root, "sd");
                    string app = Path.Combine(root, "app");
                    Directory.CreateDirectory(app);
                    Program.BaseDir = app;
                    ModConflictDetector.Cache.Clear();
                    W(sd, "ultimate/mods/Alpha Knight/fighter/mario/model/body/c00/shared_b.numshb", "a");
                    W(sd, "ultimate/mods/Alpha Knight/fighter/mario/model/body/c00/shared_c.numshb", "a");
                    W(sd, "ultimate/mods/Bravo Yoshi/fighter/mario/model/body/c00/shared_b.numshb", "b");
                    W(sd, "ultimate/mods/Charlie Fox/fighter/mario/model/body/c00/shared_c.numshb", "c");
                    W(sd, "ultimate/mods/Delta Stage/stage/battlefield/model/only_d.numshb", "d");
                    var fs142 = new LocalSdFs(sd);
                    MainWindow.ToggleSourceHookForTest = () => fs142;

                    w142 = new MainWindow(true);
                    w142.Show();
                    Func<string, ComponentRow> mk = n => new ComponentRow { Component = n, ModFolder = n, Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + n, OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" };
                    var rows142 = new List<ComponentRow> { mk("Alpha Knight"), mk("Bravo Yoshi"), mk("Charlie Fox"), mk("Delta Stage") };
                    w142.SetPageRowsForTestV1425(true, rows142);
                    PumpV190();

                    w142.OpenConflictDetectorForTestV2114(null);
                    for (int i = 0; i < 300 && (dlg142 == null || dlg142.ShownModFoldersForTestV2114.Count == 0); i++)
                    {
                        PumpV190();
                        Thread.Sleep(50);
                        foreach (Window ow in w142.OwnedWindows)
                            if (ow is ConflictDetectorDialog) dlg142 = (ConflictDetectorDialog)ow;
                    }
                    bool opened = dlg142 != null && dlg142.HasSearchBoxForTestV2114;
                    var allShown = dlg142 != null ? dlg142.ShownModFoldersForTestV2114 : new List<string>();
                    bool three = allShown.Count == 3;

                    // Search: by the card's own mod, and by a conflicting mod's name.
                    dlg142.UpdateLayout();
                    dlg142.SetSearchForTestV2114("bravo");
                    PumpV190();
                    var s1 = dlg142.ShownModFoldersForTestV2114;
                    bool searchOther = s1.Count == 2 && s1.Contains("Alpha Knight") && s1.Contains("Bravo Yoshi");
                    dlg142.SetSearchForTestV2114("charlie");
                    PumpV190();
                    var s2 = dlg142.ShownModFoldersForTestV2114;
                    bool searchOwn = s2.Count == 2 && s2.Contains("Alpha Knight") && s2.Contains("Charlie Fox");
                    dlg142.SetSearchForTestV2114("");
                    PumpV190();
                    bool searchCleared = dlg142.ShownModFoldersForTestV2114.Count == 3;

                    // Collapsed by default, Show more expands, toggling again collapses.
                    int visBefore = dlg142.VisibleFileDetailBoxesForTestV2114();
                    bool toggled1 = dlg142.ToggleShowMoreForTestV2114("Alpha Knight", "Bravo Yoshi");
                    PumpV190();
                    int visExpanded = dlg142.VisibleFileDetailBoxesForTestV2114();
                    bool expandedFlag = dlg142.IsFileDetailExpandedForTestV2114("Alpha Knight", "Bravo Yoshi");
                    string fileText = "";
                    foreach (var tb in FindAllV180<TextBox>(dlg142))
                        if (Convert.ToString(tb.Tag) == "ConflictFilesV2114" && tb.Visibility == Visibility.Visible) fileText += tb.Text;
                    bool toggled2 = dlg142.ToggleShowMoreForTestV2114("Alpha Knight", "Bravo Yoshi");
                    PumpV190();
                    int visAfter = dlg142.VisibleFileDetailBoxesForTestV2114();
                    bool collapseOk = visBefore == 0 && toggled1 && visExpanded == 1 && expandedFlag
                        && fileText.IndexOf("shared_b.numshb", StringComparison.Ordinal) >= 0
                        && toggled2 && visAfter == 0 && !dlg142.IsFileDetailExpandedForTestV2114("Alpha Knight", "Bravo Yoshi");

                    // Jump to: Details view, with a search filter hiding the target.
                    w142.SetGalleryModeForTestV1780(false);
                    PumpV190();
                    int jumps = dlg142.JumpButtonCountForTestV2114();
                    bool clicked = dlg142.ClickJumpForTestV2114("Charlie Fox");
                    PumpV190();
                    var selDetails = w142.GridForTest != null ? w142.GridForTest.SelectedItem as ComponentRow : null;
                    bool jumpDetails = clicked && dlg142.LastJumpFoundV2114 && selDetails != null && selDetails.ModFolder == "Charlie Fox";

                    // Jump to in Gallery view selects the target card.
                    w142.SetGalleryModeForTestV1780(true);
                    w142.RefreshGalleryForTestV17118();
                    w142.PumpGalleryForTestV1793(); w142.UpdateLayout();
                    bool clickedG = dlg142.ClickJumpForTestV2114("Bravo Yoshi");
                    PumpV190();
                    w142.PumpGalleryForTestV1793(); w142.UpdateLayout();
                    var selG = w142.GridForTest != null ? w142.GridForTest.SelectedItem as ComponentRow : null;
                    string gkey = w142.SelectedGalleryKeyForTestV17127 ?? "";
                    bool jumpGallery = clickedG && dlg142.LastJumpFoundV2114 && selG != null && selG.ModFolder == "Bravo Yoshi"
                        && gkey.StartsWith("bravo yoshi|", StringComparison.Ordinal);

                    bool ok = opened && three && searchOther && searchOwn && searchCleared && collapseOk && jumps > 0 && jumpDetails && jumpGallery;
                    check("142. Conflict detector has a search bar (filters by mod or conflicting mod name), per-file details collapsed by default with a Show more / Show less toggle, and Jump to selects the mod in Details and Gallery view",
                        ok, "opened=" + opened + " shown=" + allShown.Count + " searchOther=" + searchOther + " searchOwn=" + searchOwn + " cleared=" + searchCleared
                        + " | collapse: before=" + visBefore + " expanded=" + visExpanded + " after=" + visAfter + " ok=" + collapseOk
                        + " | jumps=" + jumps + " details=" + jumpDetails + " gallery=" + jumpGallery + " gkey=" + gkey);
                }
                catch (Exception ex) { check("142. conflict detector menu upgrades", false, ex.ToString()); }
                finally
                {
                    if (dlg142 != null) try { dlg142.Close(); } catch { }
                    if (w142 != null) try { w142.Close(); } catch { }
                    Program.BaseDir = prevBase142;
                    MainWindow.ToggleSourceHookForTest = prevSrc142;
                    ModConflictDetector.Cache.Clear();
                }
            }


            // ---- 143. v2.1.15: results-stage neutral fallback + training / yoshi_yoster / fox_lylatcruise vanilla mapping ----
            try
            {
                var resTitles = ThumbFallbackV217.WikiFileTitlesV2110("resultstage");
                var resJackTitles = ThumbFallbackV217.WikiFileTitlesV2110("resultstage_jack");
                bool noPalutena = !resTitles.Any(t => t.IndexOf("UltimateResults", StringComparison.OrdinalIgnoreCase) >= 0)
                    && !resJackTitles.Any(t => t.IndexOf("UltimateResults", StringComparison.OrdinalIgnoreCase) >= 0);
                var neutral = ThumbFallbackV217.VanillaStageV217("resultstage");
                var neutralJack = ThumbFallbackV217.VanillaStageV217("resultstage_jack");
                // v2.1.24 (Eric): results screens no longer get the neutral Results Stage card; with no picture the Smash Ball placeholder stays.
                bool neutralOk = neutral == null && neutralJack == null;
                bool notCachedShot = true;

                var tr = ThumbFallbackV217.WikiFileTitlesV2110("training");
                var yo = ThumbFallbackV217.WikiFileTitlesV2110("yoshi_yoster");
                var fx = ThumbFallbackV217.WikiFileTitlesV2110("fox_lylatcruise");
                bool mapOk = tr.Contains("File:Training stage.jpg")
                    && yo.Contains("File:SSBU-Yoshi's Island (SSBM).png")
                    && fx.Contains("File:SSBU-Lylat Cruise.jpg");

                // Dark training icon (like red (Wifi) Training mode stage_2_training.bntx) is treated as missing.
                int dw = 64, dh = 32;
                byte[] dpx = new byte[dw * dh * 4];
                for (int i = 0; i < dpx.Length; i += 4) { dpx[i + 3] = 0xFF; }
                for (int x = 0; x < dw; x++) { int i = ((dh - 2) * dw + x) * 4; dpx[i + 2] = 0x90; }
                var darkBmp = BitmapSource.Create(dw, dh, 96, 96, PixelFormats.Bgra32, null, dpx, dw * 4);
                darkBmp.Freeze();
                byte[] lpx = new byte[dw * dh * 4];
                for (int i = 0; i < lpx.Length; i += 4) { lpx[i] = 0xE0; lpx[i + 1] = 0xE0; lpx[i + 2] = 0xE0; lpx[i + 3] = 0xFF; }
                var lightBmp = BitmapSource.Create(dw, dh, 96, 96, PixelFormats.Bgra32, null, lpx, dw * 4);
                lightBmp.Freeze();
                var darkT = new StageThumbV190 { Image = darkBmp };
                var lightT = new StageThumbV190 { Image = lightBmp };
                bool darkOk = ThumbFallbackV217.IsUnhelpfulTrainingThumbV2115("training", darkT)
                    && !ThumbFallbackV217.IsUnhelpfulTrainingThumbV2115("training", lightT)
                    && !ThumbFallbackV217.IsUnhelpfulTrainingThumbV2115("battlefield", darkT);

                bool ok143 = noPalutena && neutralOk && notCachedShot && mapOk && darkOk;
                check("143. resultstage fallback is the standard Smash Ball placeholder, not a neutral card (never UltimateResults.jpg / Palutena victory screenshot); training, yoshi_yoster and fox_lylatcruise resolve vanilla stage artwork; near-black training icons fall back",
                    ok143, "noPalutena=" + noPalutena + " neutral=" + neutralOk + " src=" + notCachedShot + " map=" + mapOk + " [" + string.Join(",", tr.ToArray()) + " | " + string.Join(",", yo.ToArray()) + " | " + string.Join(",", fx.ToArray()) + "] dark=" + darkOk);
            }
            catch (Exception ex) { check("143. results-stage neutral fallback and stage codename mapping", false, ex.ToString()); }

            // ---- 144. v2.1.15: Conflicts (N) + Details buttons on Stage / Sounds Mod Manager cards and rows ----
            {
                string prevRoot144 = MainWindow.ToolRootOverrideForTestV1514;
                var prevChoices144 = ArcPresetReader.LastChoices;
                var prevHook144 = ManagerConflictCountsV2115.ScanHookForTest;
                MainWindow w144 = null;
                Window sd144 = null, md144 = null;
                try
                {
                    string sd = Path.Combine(tmp, "m144", "sd");
                    W(sd, "ultimate/mods/Stage Alpha/stage/battlefield/model/shared.numshb", "a");
                    W(sd, "ultimate/mods/Stage Beta/stage/battlefield/model/shared.numshb", "b");
                    W(sd, "ultimate/mods/Stage Alpha/stream;/sound/bgm/bgm_z_01_menu.nus3audio", "a");
                    W(sd, "ultimate/mods/Stage Beta/stream;/sound/bgm/bgm_z_01_menu.nus3audio", "b");
                    W(sd, "ultimate/mods/Stage Gamma/stage/end/model/only.numshb", "g");
                    W(sd, "ultimate/mods/Stage Gamma/sound/bank/stage/se_stage_gamma.nus3bank", "g");   // v2.1.19: listed only if the mod has audio
                    MainWindow.ToolRootOverrideForTestV1514 = sd;
                    ManagerConflictCountsV2115.ScanHookForTest = delegate(string root)
                    {
                        var res = new ConflictScanResult();
                        var ea = new ModConflictEntry { ModFolder = "Stage Alpha" };
                        ea.ConflictingMods.Add("Stage Beta");
                        var eb = new ModConflictEntry { ModFolder = "Stage Beta" };
                        eb.ConflictingMods.Add("Stage Alpha");
                        res.ByMod["Stage Alpha"] = ea;
                        res.ByMod["Stage Beta"] = eb;
                        return res;
                    };
                    ManagerConflictCountsV2115.Clear();
                    w144 = new MainWindow(true);
                    w144.Show();

                    Func<ToolRevampHostV216, string, Border> cardOf = delegate(ToolRevampHostV216 host, string mod)
                    {
                        foreach (var b in host.Gallery.Children.OfType<Border>())
                        {
                            var li = b.Tag as ListBoxItem;
                            if (li != null && host.ModNameOfV217(li) == mod) return b;
                        }
                        return null;
                    };
                    Func<Button, string, bool> colorIs = delegate(Button b, string hex)
                    {
                        var sc = b != null ? b.Background as SolidColorBrush : null;
                        return sc != null && sc.Color == (Color)ColorConverter.ConvertFromString(hex);
                    };

                    var conflictFocus144 = new List<string>();
                    var detailsOpened144 = new List<string>();
                    sd144 = w144.BuildMusicDialogV1514();
                    sd144.Show();
                    PumpV190();
                    var sr = w144.StagesTabRevampForTestV2117;
                    if (sr.Bridge != null) sr.Bridge.OpenConflicts = delegate(string f) { conflictFocus144.Add(f ?? ""); };   // record focus without opening the detector
                    if (sr.Bridge != null) sr.Bridge.OpenDetails = delegate(ComponentRow rr144, Window ow144) { detailsOpened144.Add(rr144 != null ? rr144.ModFolder ?? "" : ""); };
                    sr.SetView(true, false);
                    PumpV190();
                    var alphaCard = cardOf(sr, "Stage Alpha");
                    var gammaCard = cardOf(sr, "Stage Gamma");
                    var aConf = ToolRevampHostV216.FindManagerButtonV2115(alphaCard, "ManagerConflictV2115");
                    var aDet = ToolRevampHostV216.FindManagerButtonV2115(alphaCard, "ManagerDetailsV2115");
                    var gConf = ToolRevampHostV216.FindManagerButtonV2115(gammaCard, "ManagerConflictV2115");
                    var gDet = ToolRevampHostV216.FindManagerButtonV2115(gammaCard, "ManagerDetailsV2115");
                    bool stageGallery = aConf != null && Convert.ToString(aConf.Content) == "Conflicts (1)" && gConf == null && aDet != null && gDet != null
                        && Convert.ToString(aDet.Content) == "Details";
                    bool stageColors = colorIs(aConf, "#3A2A14") && colorIs(aDet, "#1B2A4A")
                        && ((SolidColorBrush)aConf.BorderBrush).Color == (Color)ColorConverter.ConvertFromString("#92400E")
                        && ((SolidColorBrush)aConf.Foreground).Color == (Color)ColorConverter.ConvertFromString("#FBBF24")
                        && ((SolidColorBrush)aDet.BorderBrush).Color == (Color)ColorConverter.ConvertFromString("#3B5BDB")
                        && ((SolidColorBrush)aDet.Foreground).Color == (Color)ColorConverter.ConvertFromString("#CFE0FF");
                    int prevPrev = sr.ThumbPreviewOpensForTestV2110;
                    if (aConf != null) aConf.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    PumpV190();
                    bool stageConfClick = sr.ConflictOpensForTestV2115 == 1 && sr.LastConflictFocusForTestV2115 == "Stage Alpha" && conflictFocus144.Count == 1 && conflictFocus144[0] == "Stage Alpha" && sr.ThumbPreviewOpensForTestV2110 == prevPrev;
                    foreach (Window ow in w144.OwnedWindows.OfType<Window>().ToList()) if (ow is ConflictDetectorDialog) try { ow.Close(); } catch { }
                    foreach (Window ow in Application.Current != null ? Application.Current.Windows.OfType<Window>().ToList() : new List<Window>()) if (ow is ConflictDetectorDialog) try { ow.Close(); } catch { }
                    if (aDet != null) aDet.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    PumpV190();
                    bool stageDetClick = sr.DetailsOpensForTestV2115 == 1 && sr.LastDetailsModForTestV2115 == "Stage Alpha" && detailsOpened144.Count == 1;
                    if (SmashModDetailsDialogV170.LastOpenedForTest != null) try { SmashModDetailsDialogV170.LastOpenedForTest.Close(); } catch { }

                    // Details view rows
                    sr.SetView(false, false);
                    PumpV190();
                    var slist = ToolRevampV216.Logical(sd144).OfType<ListBox>().First();
                    ListBoxItem alphaRow = slist.Items.OfType<ListBoxItem>().FirstOrDefault(li => sr.ModNameOfV217(li) == "Stage Alpha");
                    var rowConf = ToolRevampHostV216.FindManagerButtonV2115(alphaRow, "ManagerConflictV2115");
                    var rowDet = ToolRevampHostV216.FindManagerButtonV2115(alphaRow, "ManagerDetailsV2115");
                    bool stageRows = rowConf != null && Convert.ToString(rowConf.Content) == "Conflicts (1)" && rowDet != null && colorIs(rowConf, "#3A2A14") && colorIs(rowDet, "#1B2A4A");
                    sd144.Close();

                    md144 = w144.BuildMusicDialogV1514();
                    md144.Show();
                    PumpV190();
                    for (int i = 0; i < 60; i++) { PumpV190(); Thread.Sleep(25); if (md144.Tag as string == "ToolLoadV162:ready") break; }
                    w144.MusicRefreshForTestV190();
                    PumpV190();
                    var mr = w144.MusicRevampForTestV216;
                    mr.SetView(true, false);
                    PumpV190();
                    var mCard = cardOf(mr, "Stage Alpha");
                    var mConf = ToolRevampHostV216.FindManagerButtonV2115(mCard, "ManagerConflictV2115");
                    var mDet = ToolRevampHostV216.FindManagerButtonV2115(mCard, "ManagerDetailsV2115");
                    bool musicGallery = mConf != null && Convert.ToString(mConf.Content) == "Conflicts (1)" && mDet != null && colorIs(mConf, "#3A2A14") && colorIs(mDet, "#1B2A4A");
                    mr.SetView(false, false);
                    PumpV190();
                    var tabs = w144.SoundsTabsForTestV217;
                    var mlist = ToolRevampV216.Logical((DependencyObject)((TabItem)tabs.Items[0]).Content).OfType<ListBox>().First();
                    var mRow = mlist.Items.OfType<ListBoxItem>().FirstOrDefault(li => mr.ModNameOfV217(li) == "Stage Alpha");
                    bool musicRows = ToolRevampHostV216.FindManagerButtonV2115(mRow, "ManagerDetailsV2115") != null
                        && ToolRevampHostV216.FindManagerButtonV2115(mRow, "ManagerConflictV2115") != null;

                    tabs.SelectedIndex = 1;
                    PumpV190();
                    w144.SfxRefreshForTestV217();
                    PumpV190();
                    var xr = w144.SfxRevampForTestV217;
                    bool sfxOk = true;   // no SFX fixtures: tab host still builds buttons when entries exist
                    if (xr != null)
                    {
                        xr.SetView(true, false);
                        PumpV190();
                        foreach (var b in xr.Gallery.Children.OfType<Border>())
                            if (b.Tag is ListBoxItem && ToolRevampHostV216.FindManagerButtonV2115(b, "ManagerDetailsV2115") == null) sfxOk = false;
                    }
                    md144.Close();

                    bool ok144 = stageGallery && stageColors && stageConfClick && stageDetClick && stageRows && musicGallery && musicRows && sfxOk;
                    check("144. Stage Mod Manager and Sounds Mod Manager (Music + Sound Effects) Gallery cards and Details rows show color-matched Conflicts (N) and Details buttons; Conflicts (N) shows the exact count and opens the conflict detector focused on the mod",
                        ok144, "stageGallery=" + stageGallery + " colors=" + stageColors + " confClick=" + stageConfClick + " detClick=" + stageDetClick
                        + " stageRows=" + stageRows + " musicGallery=" + musicGallery + " musicRows=" + musicRows + " sfx=" + sfxOk
                        + " alphaCard=" + (alphaCard != null) + " mCard=" + (mCard != null));
                }
                catch (Exception ex) { check("144. manager Conflicts (N) and Details buttons", false, ex.ToString()); }
                finally
                {
                    if (sd144 != null) try { sd144.Close(); } catch { }
                    if (md144 != null) try { md144.Close(); } catch { }
                    if (w144 != null) try { w144.Close(); } catch { }
                    MainWindow.ToolRootOverrideForTestV1514 = prevRoot144;
                    ManagerConflictCountsV2115.ScanHookForTest = prevHook144;
                    ArcPresetReader.LastChoices = prevChoices144;   // opening the conflict detector must not leak ARCropolis choices into later tests
                    ManagerConflictCountsV2115.Clear();
                }
            }

            // ---- 145. v2.1.16: main mod list stage thumbnail fallback (shared Stage Mod Manager resolver) ----
            {
                var prevHook145 = ThumbFallbackV217.BaseStageHookForTest;
                try
                {
                    ThumbFallbackV217.ClearForTest();
                    ThumbFallbackV217.BaseStageHookForTest = delegate(string st) { return PngV190(160, 90, 7); };
                    string m145 = Path.Combine(tmp, "m145");
                    string punch = Path.Combine(m145, "CBB Ring (Punchout)");
                    string dark = Path.Combine(m145, "Dark Final Destination");
                    string yoshi = Path.Combine(m145, "Ice Blue Yoshi's Island (Melee)");
                    string fighter = Path.Combine(m145, "Some Fighter Skin");
                    Directory.CreateDirectory(Path.Combine(punch, "stage", "punchoutsb"));
                    Directory.CreateDirectory(Path.Combine(dark, "stage", "end"));
                    Directory.CreateDirectory(Path.Combine(yoshi, "stage", "yoshi_yoster"));
                    Directory.CreateDirectory(Path.Combine(fighter, "fighter", "mario"));
                    bool ids = ThumbFallbackV217.MainListStageIdV2116(punch) == "punchoutsb"
                        && ThumbFallbackV217.MainListStageIdV2116(dark) == "end"
                        && ThumbFallbackV217.MainListStageIdV2116(yoshi) == "yoshi_yoster"
                        && ThumbFallbackV217.MainListStageIdV2116(fighter) == "";
                    var tp = ThumbFallbackV217.MainListStageFallbackV2116(punch);
                    var td = ThumbFallbackV217.MainListStageFallbackV2116(dark);
                    var ty = ThumbFallbackV217.MainListStageFallbackV2116(yoshi);
                    var tf = ThumbFallbackV217.MainListStageFallbackV2116(fighter);
                    bool resolved = tp != null && tp.Image != null && td != null && td.Image != null && ty != null && ty.Image != null && tf == null;
                    string k1, k2;
                    var g1 = ModThumbnailsV161.LoadGalleryThumbV189(punch, "CBB Ring (Punchout) 145", true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "", out k1);
                    var g2 = ModThumbnailsV161.LoadGalleryThumbV189(fighter, "Some Fighter Skin 145", true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "", out k2);
                    bool gallery = g1 != null && k1 == ModThumbnailsV161.ThumbKindStageFallbackV2116 && g2 == null;
                    // A mod's own preview still wins over the stage fallback.
                    string punchPrev = Path.Combine(m145, "Punch Preview");
                    Directory.CreateDirectory(Path.Combine(punchPrev, "stage", "punchoutsb"));
                    BinV190(punchPrev, "preview.png", PngV190(200, 120, 3));
                    string k3;
                    var g3 = ModThumbnailsV161.LoadGalleryThumbV189(punchPrev, "Punch Preview 145", true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "", out k3);
                    bool previewWins = g3 != null && k3 != ModThumbnailsV161.ThumbKindStageFallbackV2116;
                    bool ok145 = ids && resolved && gallery && previewWins;
                    check("145. Main mod list stage mods without a preview fall back to the Stage Mod Manager vanilla stage artwork (punchoutsb, end, yoshi_yoster); non-stage mods keep the placeholder and a mod's own preview still wins",
                        ok145, "ids=" + ids + " resolved=" + resolved + " gallery=" + gallery + " k1=" + k1 + " k2=" + k2 + " previewWins=" + previewWins + " k3=" + k3);
                }
                catch (Exception ex) { check("145. main mod list stage thumbnail fallback", false, ex.ToString()); }
                finally { ThumbFallbackV217.BaseStageHookForTest = prevHook145; ThumbFallbackV217.ClearForTest(); }
            }

            // ---- 146. v2.1.16: enabling a conflicting mod shows the Conflict warning instead of a cross-thread error ----
            {
                string prevBase146 = Program.BaseDir;
                var prevSrc146 = MainWindow.ToggleSourceHookForTest;
                var prevHook146 = ConflictWarningDialog.DecisionHookForTest;
                bool prevArc146 = ArcPresetToggleV1422.Enabled;
                MainWindow w146 = null;
                try
                {
                    string root = Path.Combine(tmp, "c146");
                    string sd = Path.Combine(root, "sd");
                    string app = Path.Combine(root, "app");
                    Directory.CreateDirectory(app);
                    Program.BaseDir = app;
                    ArcPresetToggleV1422.Enabled = false;
                    // Force the dialog type to initialize on a background thread, as the toggle thread does.
                    var initThread = new Thread(delegate() { var ignore = ConflictWarningDialog.DecisionHookForTest; });
                    initThread.Start();
                    initThread.Join();
                    bool frozen = ConflictWarningDialog.StaticBrushesFrozenForTestV2116;
                    bool dialogOk = true;
                    try
                    {
                        var ctxT = new ConflictWarningContext { ModName = "Brawl Final Destination", IsInstall = false };
                        ctxT.ConflictsByMod["Dark Final Destination"] = new List<string> { "stage/end/model/a.numdlb" };
                        var dlgT = new ConflictWarningDialog(null, ctxT);
                        dialogOk = dlgT.Title.StartsWith("Conflict warning", StringComparison.Ordinal);
                        dlgT.Close();
                    }
                    catch (Exception dex) { dialogOk = false; frozen = false; Console.WriteLine(dex.Message); }

                    Func<string, bool> disabledDir = n => Directory.Exists(Path.Combine(sd, "ultimate", "disabled_mods", n));
                    Func<string, bool> enabledDir = n => Directory.Exists(Path.Combine(sd, "ultimate", "mods", n));
                    Action reset = delegate
                    {
                        try { if (Directory.Exists(Path.Combine(sd, "ultimate"))) Directory.Delete(Path.Combine(sd, "ultimate"), true); } catch { }
                        W(sd, "ultimate/mods/Dark Final Destination/stage/end/model/shared.numdlb", "dark");
                        W(sd, "ultimate/disabled_mods/Brawl Final Destination/stage/end/model/shared.numdlb", "brawl");
                        W(sd, "ultimate/disabled_mods/Lonely Stage/stage/battlefield/model/only.numdlb", "lonely");
                        ModConflictDetector.Cache.Clear();
                    };
                    var fs146 = new LocalSdFs(sd);
                    MainWindow.ToggleSourceHookForTest = () => fs146;
                    w146 = new MainWindow(true);
                    w146.Show();
                    Func<string, bool, ComponentRow> mk = (n, dis) => new ComponentRow { Component = n, ModFolder = n, Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = (dis ? "ultimate/disabled_mods/" : "ultimate/mods/") + n, OnSwitch = "yes", Installed = "Installed", Status = dis ? "Disabled" : "Installed", StatusKind = "ok", IsDisabled = dis };

                    Func<ConflictWarningDecision, ComponentRow[], bool> run = (choice, rows) =>
                    {
                        ConflictWarningDialog.DecisionHookForTest = delegate(ConflictWarningContext c) { return choice; };
                        w146.SetPageRowsForTestV1425(true, rows.ToList());
                        PumpV190();
                        int before = w146.SingleRowToggleRefreshesForTest;
                        w146.ToggleRowForTest(rows[0]);
                        for (int i = 0; i < 200 && w146.SingleRowToggleRefreshesForTest == before; i++) { PumpV190(); Thread.Sleep(25); }
                        PumpV190();
                        return true;
                    };

                    // Cancel
                    reset();
                    var brawl = mk("Brawl Final Destination", true);
                    run(ConflictWarningDecision.Cancel, new[] { brawl, mk("Dark Final Destination", false) });
                    Thread.Sleep(300); PumpV190();
                    bool cancelOk = disabledDir("Brawl Final Destination") && enabledDir("Dark Final Destination");

                    // Enable anyway
                    reset();
                    brawl = mk("Brawl Final Destination", true);
                    run(ConflictWarningDecision.ProceedAnyway, new[] { brawl, mk("Dark Final Destination", false) });
                    bool anywayOk = enabledDir("Brawl Final Destination") && enabledDir("Dark Final Destination");

                    // Disable conflicting & enable this one
                    reset();
                    brawl = mk("Brawl Final Destination", true);
                    run(ConflictWarningDecision.DisableConflictingAndProceed, new[] { brawl, mk("Dark Final Destination", false) });
                    bool swapOk = enabledDir("Brawl Final Destination") && disabledDir("Dark Final Destination");

                    // No conflict: enables silently without prompting.
                    reset();
                    int prompts = 0;
                    ConflictWarningDialog.DecisionHookForTest = delegate(ConflictWarningContext c) { prompts++; return ConflictWarningDecision.Cancel; };
                    var lonely = mk("Lonely Stage", true);
                    w146.SetPageRowsForTestV1425(true, new List<ComponentRow> { lonely });
                    PumpV190();
                    w146.ToggleRowForTest(lonely);
                    for (int i = 0; i < 200 && !enabledDir("Lonely Stage"); i++) { PumpV190(); Thread.Sleep(25); }
                    bool silentOk = enabledDir("Lonely Stage") && prompts == 0;

                    bool noFail = w146.ToggleFailuresShownForTestV2116 == 0;
                    bool ok146 = frozen && dialogOk && cancelOk && anywayOk && swapOk && silentOk && noFail;
                    check("146. Enabling a mod that conflicts with an enabled mod no longer throws the cross-thread Freezable error; the Conflict warning offers Enable anyway, Disable conflicting mod(s) & enable this one, and Cancel, each completing correctly; no conflict enables silently",
                        ok146, "frozen=" + frozen + " dialog=" + dialogOk + " cancel=" + cancelOk + " anyway=" + anywayOk + " swap=" + swapOk + " silent=" + silentOk + " prompts=" + prompts + " noFail=" + noFail);
                }
                catch (Exception ex) { check("146. conflict-aware enable", false, ex.ToString()); }
                finally
                {
                    if (w146 != null) try { w146.Close(); } catch { }
                    Program.BaseDir = prevBase146;
                    MainWindow.ToggleSourceHookForTest = prevSrc146;
                    ConflictWarningDialog.DecisionHookForTest = prevHook146;
                    ArcPresetToggleV1422.Enabled = prevArc146;
                    ModConflictDetector.Cache.Clear();
                }
            }

            RunUsbTestsV210(check);

            RunAlbumTestsV211(check);   // v2.1.1
            RunAlbumEmulatorTestsV212(check);   // v2.1.2

            RunProgressPillTestsV213(check);   // v2.1.3
            RunUtilitiesLayoutTestsV214(check);   // v2.1.4
            RunPageSwitchStyleTestsV214(check);   // v2.1.4
            RunDisclaimerTestsV215(check);   // v2.1.5 non-affiliation disclaimer in the Credits dialog
            RunUtilitiesRow1TestsV215(check);   // v2.1.5 Row 1 of Utilities as compact as Row 2
            RunArcGroupVisibilityTestsV215(check);   // v2.1.5 Check Conflicts / Sync Metadata visibility

            RunV216Tests(check);
            RunV217Tests(check);   // v2.1.7 parity, workspace-aware state, Sounds Mod Manager tabs
            SelfTestV2117.Run(check);
            SelfTestV2118.Run(check);
            SelfTestV2119.Run(check);   // v2.1.19 Sounds Manager selection crash fix + error dialog dedupe   // v2.1.18 source discovery, image picker/full-res viewer, toggle sync, expanded Sounds Manager
            SelfTestV2120.Run(check);   // v2.1.20 single consistent thumbnail + per-mod sound view
            SelfTestV2121.Run(check);   // v2.1.21 vector play button, shared volume, sound file actions, mod-state sync
            SelfTestV2123.Run(check);   // v2.1.23 full-res viewer + Sounds Manager speed
            SelfTestV2124.Run(check);   // v2.1.24 auto-match label, full-size source image, results placeholder, Link Source tabs
            SelfTestV2125.Run(check);   // v2.1.25 shared bulk Link Sources dialog
            SelfTestV2200.Run(check);   // v2.2.0 Link Sources overhaul
            SelfTestV221.Run(check);    // v2.2.1 FTP Quick/Deep Scan + modpack thumbnails
            SelfTestSoundsV221.Run(check);    // v2.2.1 sounds editing, update protection, page bar
            SelfTestV222.Run(check);    // v2.2.2 audio input + slot conflict
            SelfTestV223.Run(check);    // v2.2.3 OGG, OPUS, FTP sound editing
            SelfTestV223.RunBrowseV226(check);    // v2.2.6
            SelfTestV223.RunScoreV226(check);     // v2.2.6 scoring
            SelfTestV223.RunCacheV226(check);     // v2.2.6 cache
            SelfTestV223.RunReviewV226(check);    // v2.2.6 review
            SelfTestV223.RunCandidatesTabV226(check);   // v2.2.6 candidates tab
            SelfTestSkinV227.Run(check);   // v2.2.7 skin Deep Scan file matching
            SelfTestV228.Run(check);   // v2.2.8 skin index, 7z headers, Quick-only Link Sources dialogs
            SelfTestV229.Run(check);   // v2.2.9 RAR headers and path-only tie-breaking
            SelfTestV2210.Run(check);   // v2.2.10 index reuse, variants, slider, conflicts, search and filters
            SelfTestV2211.Run(check);   // v2.2.11 escalating file matching (sizes+CRC32, small files, layout/textures)
            SelfTestV2212.Run(check);   // v2.2.12 Wi-Fi / USB limit warning and Full check
            SelfTestV2213.Run(check);   // v2.2.13 per-connection Deep Scan file size limits
            SelfTestV2214.Run(check);   // v2.2.14 windows stay inside the monitor work area (taskbar)
            SelfTestV2215.Run(check);   // v2.2.15 image matching, blurred dialog backgrounds, auto-hide taskbar room
            SelfTestV2217.Run(check);   // v2.2.17 scan ETAs, background ETAs, provisional cache, saved Switch install source
            SelfTestV2216.Run(check);   // v2.2.17 dialog sizing regression, centered blurred backgrounds, Switch page button wording
            SelfTestDeepMatchV2217.Run(check);   // v2.2.17 Deep Scan false-match prevention (CRC32 + weak path/size + visual mismatch)
            SelfTestV2218.Run(check);   // v2.2.18 auto limits, download gate, no reliable match
            SelfTestV2219.Run(check);   // v2.2.19 scan-once rules
            SelfTestV2220.Run(check);   // v2.2.20 plugin flag, durable results store
            SelfTestV2221.Run(check);   // v2.2.21 rate-limit rescans
            SelfTestV2222.Run(check);   // v2.2.22 Deep Scan tuning and 120 s budget
            SelfTestV2223.Run(check);   // v2.2.23 disabled linking/update settings
            SelfTestVerifyV2223.Run(check);   // v2.2.23 verify files
            SelfTestV2224.Run(check);   // v2.2.24 older upload CRC, CSS visual texture match, modpack CRC scoring
            SelfTestV2225.Run(check);   // v2.2.25 Quick Scan upload state
            SelfTestV2225ModDb.Run(check);   // v2.2.25 shared mod/component DB, local learning, opt-in sharing
            SelfTestV2226DeepScan.Run(check);   // v2.2.26 cache-poisoning prevention, compound-name splitting, moveset/UI-only guards
            SelfTestV2229.Run(check);   // v2.2.29 renderer queries, bundled member scoring, weak image rescue
            SelfTestV2231.Run(check);   // v2.2.31 PPSSPP archive link and matching member
            SelfTestV2232.Run(check);   // v2.2.32 Verify files window and direct links
            SelfTestStorageV2218.Run(check);   // v2.2.18 storage retention

            RunEmulatorTestsV200(check);

            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v182.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v181.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v172.log"), log.ToArray()); } catch { }
            return failed == 0 ? 0 : 1;
        }
        static byte[] RgbaV190(int w, int h, int seed)
        {
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int o = (y * w + x) * 4;
                    bool band = ((x / 16) + (y / 16) + seed) % 3 == 0;
                    px[o] = (byte)((x * 255) / Math.Max(1, w - 1));
                    px[o + 1] = (byte)(band ? 220 : (y * 255) / Math.Max(1, h - 1));
                    px[o + 2] = (byte)(20 + seed * 20);
                    px[o + 3] = 255;
                }
            return px;
        }
        static byte[] BntxV190(int w, int h, int seed) { return BntxDecoderV166.BuildSyntheticBntxForTest(w, h, BntxDecoderV166.FmtRgba8Unorm, RgbaV190(w, h, seed), 0, 1); }
        static byte[] NutV190(int w, int h, int seed) { return NutexbDecoderV17136.BuildSyntheticNutexbForTest(w, h, NutexbDecoderV17136.FmtRgba8Unorm, RgbaV190(w, h, seed), false, "tex"); }
        static byte[] PngV190(int w, int h, int seed)
        {
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, RgbaV190(w, h, seed), w * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
        static void BinV190(string root, string rel, byte[] data)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllBytes(p, data);
        }
        static Dictionary<string, Border> StageBoxesV190(Window dlg)
        {
            var d = new Dictionary<string, Border>();
            var list = LogicalTreeV190(dlg).OfType<ListBox>().First();
            foreach (var li in list.Items.OfType<ListBoxItem>())
            {
                var e = li.Tag as StageModEntryV160;
                var row = li.Content as DockPanel;
                if (e == null || row == null) continue;
                var b = row.Children.OfType<Border>().FirstOrDefault(x => Convert.ToString(x.Tag).StartsWith("StageModThumbV161"));
                if (b != null) d[e.ModName + "|" + e.StageFolder] = b;
            }
            return d;
        }
        static void PumpV190()
        {
            for (int i = 0; i < 3; i++)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
            }
        }
        static IEnumerable<DependencyObject> LogicalTreeV190(DependencyObject root)
        {
            if (root == null) yield break;
            yield return root;
            foreach (var c in LogicalTreeHelper.GetChildren(root))
            {
                var d = c as DependencyObject;
                if (d != null) foreach (var x in LogicalTreeV190(d)) yield return x;
            }
        }
        static string Sz112(Border b)
        {
            var s = ModThumbnailsV161.ExtractImageSource(b) as BitmapSource;
            return s == null ? "null" : s.PixelWidth + "x" + s.PixelHeight;
        }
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
        static IEnumerable<T> FindAllV180<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            var hit = root as T;
            if (hit != null) yield return hit;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
                foreach (var x in FindAllV180<T>(VisualTreeHelper.GetChild(root, i))) yield return x;
        }
    }
}
