// v2.0.0: Emulator Mode self-tests. Uses only temporary simulated folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static void ClickV200(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }

        static Rect BoundsV200(FrameworkElement e, FrameworkElement root)
        {
            return e.TransformToAncestor(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        }

        static string PageSwitchTextV200(MainWindow w)
        {
            var p = w.PageSwitchForTestV200.Content as Panel;
            var t = p == null ? null : p.Children.OfType<TextBlock>().FirstOrDefault();
            return t != null ? t.Text : Convert.ToString(w.PageSwitchForTestV200.Content);
        }

        static void RunEmulatorTestsV200(Action<string, bool, string> check)
        {
            string root = Path.Combine(Path.GetTempPath(), "sua_v200_" + Guid.NewGuid().ToString("N"));
            string prevBase = Program.BaseDir, prevBk = BackupManager.RootOverride, prevProf = ProfileStoreV190.PathOverrideForTest;
            string prevTool = MainWindow.ToolRootOverrideForTestV1514;
            var prevConfirm = MainWindow.ConfirmHookForTestV1514;
            var prevChoices = ArcPresetReader.LastChoices;
            string prevSel = ArcPresetReader.SelectedChoiceKey;
            var prevBrowser = BrowserLinks.OpenHookForTest;
            MainWindow w = null;
            string tid = EmulatorModeV200.TitleId;
            string pdir = SmashStarterKit.PluginDir;
            try
            {
                string app = Path.Combine(root, "app");
                string appData = Path.Combine(root, "appdata");
                string portable = Path.Combine(root, "portable");
                Directory.CreateDirectory(app); Directory.CreateDirectory(appData); Directory.CreateDirectory(portable);
                Program.BaseDir = app;
                BackupManager.RootOverride = Path.Combine(root, "backups");
                ProfileStoreV190.PathOverrideForTest = Path.Combine(app, "profiles.json");
                MainWindow.ToolRootOverrideForTestV1514 = null;
                EmulatorModeV200.StoreOverrideForTest = Path.Combine(app, "emulator_mode.json");
                EmulatorModeV200.AppDataOverrideForTest = appData;
                EmulatorModeV200.PortableRootsOverrideForTest = new List<string> { portable };
                EmulatorModeV200.ProcessesForTest = () => new string[0];

                // ---- 131. detection and dual-folder mapping ----
                try
                {
                    bool none = EmulatorModeV200.Detect().Count == 0;
                    Directory.CreateDirectory(Path.Combine(appData, "Ryujinx", "sdcard"));
                    var one = EmulatorModeV200.Detect();
                    bool ryu = one.Count == 1 && one[0].Name == "Ryujinx" && one[0].IsRyujinx
                        && EmulatorModeV200.Same(one[0].SdRoot, Path.Combine(appData, "Ryujinx", "sdcard"))
                        && EmulatorModeV200.Same(one[0].ModsRoot, Path.Combine(appData, "Ryujinx", "mods", "contents", tid));
                    bool yuzuFam = true;
                    foreach (var n in new[] { "citron", "eden", "yuzu", "sudachi" }) Directory.CreateDirectory(Path.Combine(appData, n, "sdmc"));
                    Directory.CreateDirectory(Path.Combine(appData, "Ryujinx-Nextendo", "sdcard"));
                    Directory.CreateDirectory(Path.Combine(appData, "citron-nextendo", "sdmc"));
                    var all = EmulatorModeV200.Detect();
                    foreach (var n in new[] { "citron", "eden", "yuzu", "sudachi" })
                    {
                        var t = all.FirstOrDefault(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
                        yuzuFam = yuzuFam && t != null && !t.IsRyujinx && !t.Nextendo
                            && EmulatorModeV200.Same(t.SdRoot, Path.Combine(appData, n, "sdmc"))
                            && EmulatorModeV200.Same(t.ModsRoot, Path.Combine(appData, n, "load", tid));
                    }
                    var rn = all.FirstOrDefault(x => x.Name == "Ryujinx-Nextendo");
                    var cn = all.FirstOrDefault(x => x.Name == "Citron-Nextendo");
                    bool nx = all.Count == 7 && rn != null && rn.Nextendo && rn.IsRyujinx && cn != null && cn.Nextendo && !cn.IsRyujinx;

                    // Portable Nextendo build and a Nextendo marker inside the standard Ryujinx folder.
                    string portDir = Path.Combine(portable, "Ryujinx-Nextendo-1.0");
                    W(portDir, "Ryujinx.exe", "exe");
                    Directory.CreateDirectory(Path.Combine(portDir, "portable", "sdcard"));
                    var withPort = EmulatorModeV200.Detect();
                    var pt = withPort.FirstOrDefault(x => EmulatorModeV200.Same(x.SdRoot, Path.Combine(portDir, "portable", "sdcard")));
                    bool portOk = pt != null && pt.Name == "Ryujinx-Nextendo" && pt.Nextendo && EmulatorModeV200.CanLaunch(pt);
                    Directory.Delete(portDir, true);
                    W(appData, "Ryujinx/Config.json", "{\"nextendo\":true}");
                    bool marker = EmulatorModeV200.Detect().Any(x => x.Name == "Ryujinx-Nextendo" && EmulatorModeV200.Same(x.SdRoot, Path.Combine(appData, "Ryujinx", "sdcard")));
                    File.Delete(Path.Combine(appData, "Ryujinx", "Config.json"));

                    string custom = Path.Combine(root, "custom", "sdmc");
                    Directory.CreateDirectory(custom);
                    var ct = EmulatorModeV200.FromFolder(custom);
                    bool custOk = ct.Custom && !ct.IsRyujinx && EmulatorModeV200.Same(ct.ModsRoot, Path.Combine(root, "custom", "load", tid)) && EmulatorModeV200.Validate(ct) == null;

                    var eden = all.First(x => x.Name == "Eden");
                    EmulatorModeV200.Enter(eden);
                    var fs = new LocalSdFs(eden.SdRoot);
                    var tgt = new SdPushTarget(eden.SdRoot);
                    string src = Path.Combine(root, "src.bin");
                    File.WriteAllText(src, "sky");
                    tgt.Put(EmulatorModeV200.SdExefs + "/subsdk9", src);
                    tgt.Put(EmulatorModeV200.SdExefs + "/main.npdm", src);
                    tgt.MakeDir(pdir);
                    tgt.Put(pdir + "/libarcropolis.nro", src);
                    string sky = Path.Combine(eden.ModsRoot, "Skyline", "exefs");
                    string kind;
                    var opened = SwitchScanner.OpenSource(new AppSettings(), "ftp", new List<string>(), out kind) as LocalSdFs;
                    bool mapOk = File.Exists(Path.Combine(sky, "subsdk9")) && File.Exists(Path.Combine(sky, "main.npdm"))
                        && !E(eden.SdRoot, EmulatorModeV200.SdExefs + "/subsdk9") && E(eden.SdRoot, pdir + "/libarcropolis.nro")
                        && fs.Exists(EmulatorModeV200.SdExefs + "/subsdk9") && kind == "sd" && opened != null && EmulatorModeV200.Same(opened.RootPath, eden.SdRoot);
                    EmulatorModeV200.Leave();
                    bool unmapped = !new LocalSdFs(eden.SdRoot).Exists(EmulatorModeV200.SdExefs + "/subsdk9");
                    check("131. Emulator auto-detection and sdmc + native mod folder mapping", none && ryu && yuzuFam && nx && portOk && marker && custOk && mapOk && unmapped,
                        "none=" + none + " ryujinx=" + ryu + " yuzuFamily=" + yuzuFam + " nextendo=" + nx + " portable=" + portOk + " marker=" + marker + " custom=" + custOk + " map=" + mapOk + " unmapped=" + unmapped);
                }
                catch (Exception ex) { check("131. emulator detection", false, ex.ToString()); }
                finally { EmulatorModeV200.Leave(); }

                var targets = EmulatorModeV200.Detect();
                var emu = targets.First(x => x.Name == "Eden");
                W(portable, "eden/eden.exe", "exe");
                emu = EmulatorModeV200.Detect().First(x => x.Name == "Eden");
                W(emu.SdRoot, pdir + "/libssbu_pia_manager.nro", "pia");
                W(emu.SdRoot, pdir + "/libswitch_updater_hud.nro", "hud");
                W(emu.SdRoot, "atmosphere/package3", "ams");
                W(emu.SdRoot, "switch/.overlays/Test.ovl", "ovl");
                W(emu.SdRoot, "ultimate/mods/EmuMod/info.toml", "");
                W(emu.ModsRoot, "60FPS/exefs/main.pchtxt", "patch");

                w = new MainWindow(true);
                w.Width = 1366 / 1.25; w.Height = 768 / 1.25;
                w.Show(); w.UpdateLayout();

                // ---- 132. toggle and layout ----
                try
                {
                    var toggle = w.ModeToggleForTestV200;
                    var hdr = w.HeaderBorderForTestV1437;
                    Func<bool> toggleFits = () =>
                    {
                        w.UpdateLayout();
                        var r = BoundsV200(toggle, hdr);
                        // v2.0.1: the toggle sits directly right of the Active Profile panel, inside the left header column, clear of the status info.
                        var pp = BoundsV200(w.ProfilePanelForTestV190, hdr);
                        var left = BoundsV200(w.HeaderLeftColForTestV1779, hdr);
                        var info = BoundsV200(w.InfoPanelForTestV1752, hdr);
                        var rowV201 = w.ProfileModeRowForTestV201;
                        bool grouped = rowV201 != null && ReferenceEquals(toggle.Parent, rowV201) && ReferenceEquals(w.ProfilePanelForTestV190.Parent, rowV201)
                            && rowV201.Children.IndexOf(toggle) == rowV201.Children.IndexOf(w.ProfilePanelForTestV190) + 1
                            && !(w.InfoPanelForTestV1752.Parent as Panel).Children.Contains(toggle);
                        var bgc = (toggle.Background as SolidColorBrush);
                        bool purple = bgc != null && bgc.Color == Color.FromRgb(0x6D, 0x28, 0xD9) && toggle.Foreground == Brushes.White;
                        return grouped && purple && toggle.Visibility == Visibility.Visible && toggle.ActualWidth > 60
                            && r.Left >= pp.Right - 0.5 && r.Left <= pp.Right + 16 && r.Right <= left.Right + 0.5 && r.Right <= info.Left + 0.5
                            && r.Top >= pp.Top - 4 && r.Bottom <= pp.Bottom + 4 && r.Bottom <= hdr.ActualHeight + 0.5;
                    };
                    bool start = !EmulatorModeV200.On && Convert.ToString(toggle.Content) == "Emulator Mode" && w.EmulatorHeaderStackForTestV200.Visibility == Visibility.Collapsed
                        && w.EmulatorToolsPanelForTestV200.Visibility == Visibility.Collapsed;
                    bool fitHw = toggleFits();
                    int offered = 0;
                    w.EmulatorPickerHookForTestV200 = list => { offered = list.Count; return list.First(x => x.Name == "Eden"); };
                    ClickV200(toggle);
                    w.UpdateLayout();
                    bool entered = EmulatorModeV200.On && EmulatorModeV200.Active.Name == "Eden" && offered == 7 && Convert.ToString(toggle.Content) == "Hardware Mode";
                    bool fitEmu = toggleFits();
                    var stack = w.EmulatorHeaderStackForTestV200;
                    var sr = BoundsV200(stack, hdr);
                    var pushRow = BoundsV200(w.HeaderPushRowForTestV151, hdr);
                    var prof = BoundsV200(w.ProfilePanelForTestV190, hdr);
                    bool headFit = stack.Visibility == Visibility.Visible && stack.ActualWidth > 0 && sr.Right <= hdr.ActualWidth + 0.5 && prof.Top >= pushRow.Bottom - 0.5;
                    var bar = w.ToolbarBarForTest;
                    var tools = w.EmulatorToolsPanelForTestV200;
                    var trow = w.EmulatorToolsRowForTestV200;
                    bool toolsFit = true;
                    foreach (bool smash in new[] { false, true })
                    {
                        w.SwitchPageForTest(smash); w.UpdateLayout();
                        var tr = BoundsV200(tools, bar);
                        toolsFit = toolsFit && tools.Visibility == Visibility.Visible && tools.ActualWidth > 0 && tr.Left >= -0.5 && tr.Right <= bar.ActualWidth + 0.5
                            && trow.Children.OfType<FrameworkElement>().All(c => { var r = BoundsV200(c, trow); return c.ActualWidth > 0 && r.Right <= trow.ActualWidth + 0.5; })
                            && toggleFits();
                    }
                    w.SwitchPageForTest(false);
                    string launched = "";
                    EmulatorModeV200.LaunchForTest = p => launched = p;
                    ClickV200(w.LaunchEmulatorButtonForTestV200);
                    bool launchOk = Convert.ToString(w.LaunchEmulatorButtonForTestV200.Content) == "▶ Launch Emulator" && launched.EndsWith("eden.exe", StringComparison.OrdinalIgnoreCase);
                    ClickV200(toggle);
                    bool back = !EmulatorModeV200.On && Convert.ToString(toggle.Content) == "Emulator Mode" && stack.Visibility == Visibility.Collapsed && tools.Visibility == Visibility.Collapsed;
                    offered = 0;
                    ClickV200(toggle);
                    bool remembered = EmulatorModeV200.On && offered == 0 && EmulatorModeV200.Active.Name == "Eden";
                    w.EmulatorPickerHookForTestV200 = list => list.First(x => x.Name == "Ryujinx");
                    ClickV200(w.ChooseEmulatorButtonForTestV200);
                    bool switched = EmulatorModeV200.On && EmulatorModeV200.Active.Name == "Ryujinx";
                    w.EmulatorPickerHookForTestV200 = list => list.First(x => x.Name == "Eden");
                    ClickV200(w.ChooseEmulatorButtonForTestV200);
                    var picker = new EmulatorPickerDialogV200(w, EmulatorModeV200.Detect(), EmulatorModeV200.Active);
                    bool pickOk = picker.Choices.Items.Count == 7 && ((EmulatorTargetV200)picker.Choices.SelectedItem).Name == "Eden" && picker.TryAccept() && picker.Result.Name == "Eden";
                    picker.UseFolder(Path.Combine(root, "custom", "sdmc"));
                    pickOk = pickOk && picker.TryAccept() && picker.Result.Custom && EmulatorModeV200.Same(picker.Result.ModsRoot, Path.Combine(root, "custom", "load", tid));
                    picker.Close();
                    check("132. Emulator Mode / Hardware Mode toggle, emulator picker, Launch Emulator and 1366x768 @ 125% layout", start && fitHw && entered && fitEmu && headFit && toolsFit && launchOk && back && remembered && switched && pickOk,
                        "start=" + start + " fitHw=" + fitHw + " entered=" + entered + " fitEmu=" + fitEmu + " head=" + headFit + " tools=" + toolsFit + " launch=" + launchOk + " back=" + back + " remembered=" + remembered + " switched=" + switched + " picker=" + pickOk);
                }
                catch (Exception ex) { check("132. mode toggle", false, ex.ToString()); }

                if (!EmulatorModeV200.On) w.EnterEmulatorModeV200(emu);

                // ---- 133. hidden hardware controls and rows ----
                try
                {
                    w.SwitchPageForTest(false);
                    var hw = w.HardwareOnlyControlsForTestV200();
                    bool hidden = hw.Count == 8 && hw.All(c => c.Visibility == Visibility.Collapsed);
                    bool words = w.TitleTextForTestV200 == "Emulator Mods Auto-Updater" && w.PrimaryCtaTextForTest == "Apply Updates to Emulator"
                        && w.LinkTextForTestV1438.Text.Contains("Emulator Mode: Eden") && w.HbTextForTestV1766.Text == "Emulator: closed"
                        && w.FilterPillNamesForTest().Contains(SectionMap.Exefs) && !w.FilterPillNamesForTest().Contains(SectionMap.Cfw);
                    var fs = new LocalSdFs(emu.SdRoot);
                    var scan = SwitchScanner.Scan(fs, ScanScope.SwitchOnly);
                    var rows = ReleaseChecker.BuildRows(scan, new Dictionary<string, string>(), false, new List<string>());
                    bool rowsOk = scan.Ok && rows.Any(r => (r.SwitchPath ?? "").EndsWith("libarcropolis.nro")) && rows.Any(r => (r.SwitchPath ?? "").EndsWith("exefs/subsdk9"))
                        && rows.Any(r => r.Category == EmulatorModeV200.PatchCategory && r.Component == "60FPS" && r.Section == SectionMap.Exefs)
                        && !rows.Any(r => r.IsCosmeticMod || r.Category == "CFW" || r.Category == "Overlay" || r.Category == "Sysmodule" || (r.SwitchPath ?? "").Contains("libswitch_updater_hud"));
                    var smashScan = SwitchScanner.Scan(fs, ScanScope.SmashOnly);
                    bool smashOk = smashScan.Components.Any(c => c.IsCosmeticMod) && !smashScan.Components.Any(c => c.Category == EmulatorModeV200.PatchCategory);
                    bool cfwHidden = new[] { "CFW", "Patches", "Sysmodule", "Overlay", "Homebrew App" }.All(c => EmulatorModeV200.HiddenInEmulator("x", c, "x"))
                        && EmulatorModeV200.HiddenInEmulator("switchupdater-hud", "Smash Plugin", "HUD") && !EmulatorModeV200.HiddenInEmulator("arcropolis", "Smash Plugin", "ARCropolis");
                    w.SwitchPageForTest(true);
                    bool smashPage = w.PrimaryCtaTextForTest == "Apply Smash Updates to Emulator" && PageSwitchTextV200(w) == "Switch to Emulator Mods"
                        && w.SmashToolsPanelForTestV190.Visibility == Visibility.Visible;
                    w.SwitchPageForTest(false);
                    var menu = w.BuildToolsOnlyContextMenuV171().Items.OfType<MenuItem>().Select(m => Convert.ToString(m.Header)).ToList();
                    bool menuOk = menu.Contains("exefs Patches…") && menu.Contains("Shader Cache…") && !menu.Any(m => m.Contains("RCM") || m.Contains("SD Health"));
                    ClickV200(w.ModeToggleForTestV200);
                    bool restored = !EmulatorModeV200.On && hw.All(c => c.Visibility == Visibility.Visible) && w.TitleTextForTestV200 == "Switch Mods Auto-Updater"
                        && w.PrimaryCtaTextForTest == "Push Updates to Switch" && w.FilterPillNamesForTest().Contains(SectionMap.Cfw)
                        && Convert.ToString(w.StarterToolbarButtonForTestV169.Content) == "Starter Essentials…" && Convert.ToString(w.OpenSdCardButtonForTest.Content) == OpenSdCard.ButtonLabel;
                    var hwScan = SwitchScanner.Scan(new LocalSdFs(emu.SdRoot), ScanScope.SwitchOnly);
                    restored = restored && hwScan.Components.Any(c => c.Category == "Overlay");
                    check("133. Emulator Mode hides hardware-only Switch controls and CFW rows and Hardware Mode restores them", hidden && words && rowsOk && smashOk && cfwHidden && smashPage && menuOk && restored,
                        "hidden=" + hidden + "(" + hw.Count + ") words=" + words + " rows=" + rowsOk + "[" + string.Join(",", rows.Select(r => r.Component).ToArray()) + "] smash=" + smashOk + " cfw=" + cfwHidden + " smashPage=" + smashPage + " menu=" + menuOk + " restored=" + restored);
                }
                catch (Exception ex) { check("133. hardware controls", false, ex.ToString()); }

                if (!EmulatorModeV200.On) w.EnterEmulatorModeV200(emu);

                // ---- 134. kits, browse mods and compatibility ----
                try
                {
                    var starter = EmulatorKitsV200.Definitions(false).Select(e => e.Id).ToList();
                    var smasher = EmulatorKitsV200.Definitions(true).Select(e => e.Id).ToList();
                    bool kits = starter.SequenceEqual(new[] { "ozone", "arcropolis", "nro-hook", "param-hook", "imgui-smash" })
                        && smasher.Contains("smashline") && smasher.Contains("training-modpack") && smasher.Contains("nextendo") && smasher.Contains("hdr")
                        && !smasher.Any(i => i == "pia-manager" || i == "online-deluxe" || i == "moonydetect" || i == "switchupdater-hud" || i == "prelude-nextendo");
                    bool kitBtn = Convert.ToString(w.StarterToolbarButtonForTestV169.Content) == "Emulator Starter Kit…";
                    w.LastToolDialogForTestV1514 = null;
                    ClickV200(w.StarterToolbarButtonForTestV169);
                    var kd = w.LastToolDialogForTestV1514 as EmulatorKitDialogV200;
                    kitBtn = kitBtn && kd != null && kd.Title == "Emulator Starter Kit" && kd.Items.Count == 5
                        && kd.Items.First(i => i.Value.Id == "ozone").Value.Installed && kd.Items.First(i => i.Value.Id == "nro-hook").Key.IsChecked == true;
                    if (kd != null) kd.Close();
                    var sd2 = new EmulatorKitDialogV200(w, EmulatorModeV200.Active, true, null, null);
                    kitBtn = kitBtn && sd2.Title == "Emulator Smasher's Kit" && sd2.Items.Any(i => i.Value.Id == "training-modpack" && i.Key.IsChecked == false);
                    sd2.Close();

                    string stage = Path.Combine(root, "stage");
                    W(stage, pdir + "/libnro_hook.nro", "hook");
                    var inst = EmulatorKitsV200.Install(new SdPushTarget(emu.SdRoot), EmulatorKitsV200.Definitions(false).Where(e => e.Id == "nro-hook").ToList(), null,
                        new Dictionary<string, string> { { "nro-hook", stage } });
                    bool installed = inst.Ok && E(emu.SdRoot, pdir + "/libnro_hook.nro");

                    string openedUrl = "";
                    BrowserLinks.OpenHookForTest = u => { openedUrl = u; return true; };
                    var bd = w.OpenPopularMods(false);
                    if (!bd.LastLoadFinishedForTest) bd.Load(EmulatorBrowseV200.Mode, false);
                    PumpV200();
                    var modes = bd.ModeBarForTestV1427.Children.Cast<Button>().Select(b => Convert.ToString(b.Content)).ToList();
                    var names = bd.CurrentResult == null ? new List<string>() : bd.CurrentResult.Items.Select(e => e.Name).ToList();
                    bool browse = bd.Title == "Browse Mods — Emulator" && modes.SequenceEqual(EmulatorBrowseV200.Modes) && !modes.Contains(PopularModsV1421.GhStars)
                        && !modes.Contains(HomebrewPopularV17113.Modes[0]) && bd.HomebrewButtonForTestV17113.Visibility == Visibility.Collapsed
                        && names.Contains("Nextendo Network") && names.Contains("HDR (HewDraw Remix)") && names.Contains("Training Modpack") && names.Contains("Smashline");
                    if (bd.InstallButtonsForTest.Count > 0) ClickV200(bd.InstallButtonsForTest[0]);
                    browse = browse && openedUrl == EmulatorModeV200.NextendoUrl;
                    bd.Close();

                    var scan = SwitchScanner.Scan(new LocalSdFs(emu.SdRoot), ScanScope.SwitchOnly);
                    var rows = ReleaseChecker.BuildRows(scan, new Dictionary<string, string>(), false, new List<string>());
                    var pia = rows.FirstOrDefault(r => (r.SwitchPath ?? "").EndsWith("libssbu_pia_manager.nro"));
                    var arc = rows.FirstOrDefault(r => (r.SwitchPath ?? "").EndsWith("libarcropolis.nro"));
                    bool warn = pia != null && pia.SafetyLabel == "Emulator Warning" && (pia.Compat ?? "").StartsWith("⚠") && arc != null && arc.SafetyLabel == "Emulator OK" && arc.UpdateType == "Emulator"
                        && EmulatorModeV200.CompatWarning("online-deluxe", "", "").Length > 0;
                    w.SetPageRowsForTestV1425(false, rows);
                    w.UpdateEmulatorBannerV200();
                    warn = warn && w.EmulatorBannerForTestV200.Visibility == Visibility.Visible && w.EmulatorBannerTextForTestV200.Contains("PIA Manager");
                    var ryu = EmulatorModeV200.Detect().First(x => x.Name == "Ryujinx");
                    W(ryu.SdRoot, EmulatorModeV200.SdExefs + "/subsdk9", "old");
                    W(ryu.SdRoot, EmulatorModeV200.SdExefs + "/main.npdm", "old");
                    bool misplaced = EmulatorModeV200.MisplacedSkyline(ryu).Contains("atmosphere/contents/") && EmulatorModeV200.MoveMisplacedSkyline(ryu) == ""
                        && File.Exists(Path.Combine(ryu.ModsRoot, "Skyline", "exefs", "main.npdm"));
                    EmulatorModeV200.ResetSkylineCache();

                    EmulatorModeV200.ResetRunningConfirm();
                    EmulatorModeV200.ProcessesForTest = () => new[] { "explorer", "eden" };
                    int asked = 0;
                    EmulatorModeV200.RunningConfirmForTest = m => { asked++; return false; };
                    bool running = EmulatorModeV200.RunningProcess(EmulatorModeV200.Active) == "eden" && !w.TryBeginWriteV1737("test write") && asked == 1;
                    EmulatorModeV200.RunningConfirmForTest = m => { asked++; return true; };
                    bool went = w.TryBeginWriteV1737("test write");
                    if (went) w.EndExternalWriteV1435();
                    running = running && went && asked == 2;
                    EmulatorModeV200.ProcessesForTest = () => new string[0];
                    EmulatorModeV200.RunningConfirmForTest = null;
                    EmulatorModeV200.ResetRunningConfirm();

                    w.EnterHardwareModeV200();
                    var prelude = HomebrewPopularV17113.Catalog().FirstOrDefault(e => e.Name == "Prelude for Nextendo Network");
                    var pk = SmashStarterKit.Definitions().FirstOrDefault(e => e.Id == "prelude-nextendo");
                    bool hwPrelude = prelude != null && prelude.OpenPageOnlyV200 && prelude.PageUrl.Contains("nextendo.network") && pk != null && !pk.Core && pk.PageUrlV200.Contains("nextendo.network")
                        && w.EmulatorBannerForTestV200.Visibility == Visibility.Collapsed;
                    check("134. Mode-aware Starter Kit, Smasher's Kit, Browse Mods, Nextendo and emulator compatibility warnings", kits && kitBtn && installed && browse && warn && misplaced && running && hwPrelude,
                        "kits=" + kits + " kitUi=" + kitBtn + " install=" + installed + " browse=" + browse + "[" + string.Join(",", names.ToArray()) + "] warn=" + warn + " misplaced=" + misplaced + " running=" + running + " prelude=" + hwPrelude);
                }
                catch (Exception ex) { check("134. kits and compatibility", false, ex.ToString()); }
                finally
                {
                    BrowserLinks.OpenHookForTest = prevBrowser;
                    EmulatorModeV200.ProcessesForTest = () => new string[0];
                    EmulatorModeV200.RunningConfirmForTest = null;
                    EmulatorModeV200.ResetRunningConfirm();
                }

                if (!EmulatorModeV200.On) w.EnterEmulatorModeV200(emu);

                // ---- 135. exefs patches, shader cache and sync ----
                try
                {
                    var t = EmulatorModeV200.Active;
                    var toolBtns = w.EmulatorToolButtonsForTestV200;
                    ClickV200(toolBtns[0]);
                    var pd = w.LastToolDialogForTestV1514 as ExefsPatchesDialogV200;
                    bool patchOk = pd != null && pd.Patches.Items.Count == 2;
                    if (pd != null)
                    {
                        pd.Patches.SelectedItem = pd.Patches.Items.Cast<ExefsPatchV200>().First(p => p.Name == "60FPS");
                        pd.ToggleSelected();
                        patchOk = patchOk && !Directory.Exists(Path.Combine(t.ModsRoot, "60FPS")) && File.Exists(Path.Combine(EmulatorToolsV200.DisabledPatchesDir(t), "60FPS", "exefs", "main.pchtxt"));
                        var offRow = ReleaseChecker.BuildRows(SwitchScanner.Scan(new LocalSdFs(t.SdRoot), ScanScope.SwitchOnly), new Dictionary<string, string>(), false, new List<string>()).FirstOrDefault(r => r.Component == "60FPS");
                        patchOk = patchOk && offRow != null && offRow.IsDisabled && offRow.Status == "Disabled";
                        pd.ToggleSelected();
                        patchOk = patchOk && File.Exists(Path.Combine(t.ModsRoot, "60FPS", "exefs", "main.pchtxt"));
                        pd.Close();
                    }

                    string shader = EmulatorToolsV200.ShaderCacheDir(t);
                    W(shader, "vulkan.bin", "shaderdata");
                    var ryu = EmulatorModeV200.Detect().First(x => x.Name == "Ryujinx");
                    bool shaderPaths = EmulatorModeV200.Same(shader, Path.Combine(t.DataRoot, "shader", tid.ToLowerInvariant()))
                        && EmulatorModeV200.Same(EmulatorToolsV200.ShaderCacheDir(ryu), Path.Combine(ryu.DataRoot, "games", tid.ToLowerInvariant(), "cache", "shader"));
                    ClickV200(toolBtns[1]);
                    var sh = w.LastToolDialogForTestV1514 as ShaderCacheDialogV200;
                    bool shaderOk = sh != null;
                    if (sh != null)
                    {
                        MainWindow.ConfirmHookForTestV1514 = () => false;
                        sh.Clear();
                        shaderOk = shaderOk && File.Exists(Path.Combine(shader, "vulkan.bin"));
                        MainWindow.ConfirmHookForTestV1514 = () => true;
                        sh.Clear();
                        shaderOk = shaderOk && !File.Exists(Path.Combine(shader, "vulkan.bin")) && EmulatorToolsV200.ShaderBackups(t).Count == 1;
                        sh.Restore();
                        shaderOk = shaderOk && R(shader, "vulkan.bin") == "shaderdata";
                        sh.Close();
                    }

                    string sd = Path.Combine(root, "switchsd");
                    W(sd, "atmosphere/package3", "ams");
                    W(sd, "emuMMC/emummc.ini", "keep");
                    W(sd, "ultimate/mods/SdMod/info.toml", "sd");
                    W(sd, "ultimate/mods/EmuMod/info.toml", "changed");
                    W(sd, "ultimate/arcropolis/config/111/222/workspace", "Comp");
                    W(t.SdRoot, "ultimate/arcropolis/config/333/444/workspace", "Default");
                    var hwStore = ProfileStoreV190.LoadFromV200(true, Path.Combine(root, "hwprofiles.json"));
                    string perr;
                    var hp = hwStore.Create("Tournament", null, out perr);
                    hp.Plugins.Add(new ProfileItemV190 { Path = "switch/.overlays/Test.ovl", Name = "Test", Kind = "Overlay" });
                    hp.Plugins.Add(new ProfileItemV190 { Path = pdir + "/libarcropolis.nro", Name = "ARCropolis", Kind = "Plugin" });
                    hp.ArcWorkspace = "ultimate/arcropolis/config/111/222|Comp";
                    hwStore.Save();
                    var emuStore = w.ProfilesForTestV190;
                    var sync = new EmulatorSyncDialogV200(w, t, new List<string> { sd }, () => hwStore, () => emuStore, null, null);
                    sync.Workspaces.IsChecked = true; sync.Profiles.IsChecked = true;
                    bool preview = sync.BuildPreview() && sync.SyncButton.IsEnabled && sync.Plan.ToEmulator && sync.Plan.Added.Contains("Mod: SdMod") && sync.Plan.Changed.Contains("Mod: EmuMod")
                        && sync.Preview.Items.Count > 0 && !E(t.SdRoot, "ultimate/mods/SdMod");
                    MainWindow.ConfirmHookForTestV1514 = () => false;
                    sync.Sync();
                    preview = preview && !E(t.SdRoot, "ultimate/mods/SdMod");
                    MainWindow.ConfirmHookForTestV1514 = () => true;
                    sync.Sync();
                    var ep = emuStore.Get("Tournament");
                    bool toEmu = R(t.SdRoot, "ultimate/mods/SdMod/info.toml") == "sd" && R(t.SdRoot, "ultimate/mods/EmuMod/info.toml") == "changed"
                        && R(t.SdRoot, "ultimate/arcropolis/config/333/444/workspace") == "Comp" && !E(t.SdRoot, "ultimate/arcropolis/config/111")
                        && ep != null && ep.Plugins.Count == 1 && ep.Plugins[0].Kind == "Plugin" && ep.ArcWorkspace == "ultimate/arcropolis/config/333/444|Comp"
                        && !E(t.SdRoot, "emuMMC");
                    W(t.SdRoot, "ultimate/mods/NewEmu/info.toml", "new");
                    sync.Direction.SelectedIndex = 1;
                    bool reset = !sync.SyncButton.IsEnabled && sync.Plan == null;
                    sync.Workspaces.IsChecked = false;
                    bool back = sync.BuildPreview() && !sync.Plan.ToEmulator && sync.Plan.Added.Contains("Mod: NewEmu");
                    sync.Sync();
                    var hp2 = hwStore.Get("Tournament");
                    back = back && R(sd, "ultimate/mods/NewEmu/info.toml") == "new" && hp2.Plugins.Any(i => i.Kind == "Overlay") && R(sd, "emuMMC/emummc.ini") == "keep";
                    sync.Close();
                    bool guard = EmulatorToolsV200.ValidateSync(t.SdRoot, t.SdRoot) != null && EmulatorToolsV200.ValidateSync(Path.Combine(root, "custom", "sdmc"), t.SdRoot) != null;
                    check("135. exefs patch toggling, shader cache backup/clear and Switch SD <-> Emulator sync", patchOk && shaderPaths && shaderOk && preview && toEmu && reset && back && guard,
                        "patches=" + patchOk + " shaderPaths=" + shaderPaths + " shader=" + shaderOk + " preview=" + preview + " toEmu=" + toEmu + " reset=" + reset + " toSwitch=" + back + " guard=" + guard);
                }
                catch (Exception ex) { check("135. emulator tools", false, ex.ToString()); }
                // ---- 136. v2.0.1: last selected mode is remembered across restarts ----
                try
                {
                    if (EmulatorModeV200.On) w.EnterHardwareModeV200();
                    bool hwSaved = EmulatorModeV200.LoadLastModeV201() == EmulatorModeV200.ModeHardwareV201;
                    w.EnterEmulatorModeV200(emu);
                    string savedName = EmulatorModeV200.Active.Name;
                    bool emuSaved = EmulatorModeV200.On && EmulatorModeV200.LoadLastModeV201() == EmulatorModeV200.ModeEmulatorV201
                        && EmulatorModeV200.LoadConfig() != null && File.ReadAllText(EmulatorModeV200.ConfigPath).Contains("last_mode");
                    // Simulate closing the app while in Emulator Mode, then reopening it.
                    EmulatorModeV200.Leave();
                    w.Close();
                    w = new MainWindow(true);
                    w.Width = 1366 / 1.25; w.Height = 768 / 1.25;
                    w.Show(); w.UpdateLayout();
                    bool freshHw = !EmulatorModeV200.On;   // self-test windows never auto-restore
                    string r1 = w.RestoreLastModeV201();
                    w.UpdateLayout();
                    bool restoredEmu = r1 == "emulator" && EmulatorModeV200.On && EmulatorModeV200.Active.Name == savedName
                        && Convert.ToString(w.ModeToggleForTestV200.Content) == "Hardware Mode" && w.EmulatorToolsPanelForTestV200.Visibility == Visibility.Visible;
                    ClickV200(w.ModeToggleForTestV200);
                    bool hwAgain = !EmulatorModeV200.On && EmulatorModeV200.LoadLastModeV201() == EmulatorModeV200.ModeHardwareV201;
                    EmulatorModeV200.Leave();
                    w.Close();
                    w = new MainWindow(true);
                    w.Show(); w.UpdateLayout();
                    string r2 = w.RestoreLastModeV201();
                    bool staysHw = r2 == "hardware" && !EmulatorModeV200.On && Convert.ToString(w.ModeToggleForTestV200.Content) == "Emulator Mode";
                    // Last used Emulator Mode, but the saved emulator folder is gone and several emulators are detected: fall back to Hardware Mode.
                    string gone = Path.Combine(root, "gone", "sdmc");
                    Directory.CreateDirectory(gone);
                    var gt = EmulatorModeV200.FromFolder(gone);
                    w.EnterEmulatorModeV200(gt);
                    bool goneEntered = EmulatorModeV200.On;
                    EmulatorModeV200.Leave();
                    Directory.Delete(Path.Combine(root, "gone"), true);
                    int detected = EmulatorModeV200.Detect().Count;
                    string r3 = w.RestoreLastModeV201();
                    w.UpdateLayout();
                    bool fallback = goneEntered && detected != 1 && r3 == "hardware-fallback" && !EmulatorModeV200.On
                        && Convert.ToString(w.ModeToggleForTestV200.Content) == "Emulator Mode" && w.TitleTextForTestV200 == "Switch Mods Auto-Updater";
                    check("136. Last selected mode (Hardware / Emulator) is remembered across restarts, with a clean Hardware Mode fallback when the saved emulator folder is gone",
                        hwSaved && emuSaved && freshHw && restoredEmu && hwAgain && staysHw && fallback,
                        "hwSaved=" + hwSaved + " emuSaved=" + emuSaved + " freshHw=" + freshHw + " restore=" + r1 + "/" + restoredEmu + " hwAgain=" + hwAgain + " staysHw=" + r2 + "/" + staysHw + " detected=" + detected + " fallback=" + r3 + "/" + fallback);
                }
                catch (Exception ex) { check("136. remembered mode", false, ex.ToString()); }
            }
                // ---- 137. v2.0.1: Smash Ball flames follow the emulator running status / ticking smash_heartbeat.txt ----
                try
                {
                    if (!EmulatorModeV200.On) w.EnterEmulatorModeV200(emu);
                    w.SwitchPageForTest(true); w.UpdateLayout();
                    var fl = w.SmashBallFlamesForTestV180;
                    Func<bool> on = () => fl != null && fl.Visibility == Visibility.Visible && w.SmashBallFlamesTimerRunningForTestV180;
                    Func<bool> off = () => fl != null && fl.Visibility == Visibility.Collapsed && !w.SmashBallFlamesTimerRunningForTestV180;
                    EmulatorModeV200.ProcessesForTest = () => new string[0];
                    w.ApplyHeartbeatResultV158(true, 0);
                    bool closedOff = w.HbTextForTestV1766.Text == "Emulator: closed" && off();
                    EmulatorModeV200.ProcessesForTest = () => new[] { "explorer", "eden" };
                    w.ApplyHeartbeatResultV158(true, 0);
                    bool runningOn = w.HbTextForTestV1766.Text == "Emulator: running" && on();
                    EmulatorModeV200.ProcessesForTest = () => new string[0];
                    w.ApplyHeartbeatResultV158(true, 0);
                    bool closedAgainOff = off();
                    string hbFile = Path.Combine(EmulatorModeV200.Active.SdRoot, "ultimate", "autoupdater", "smash_heartbeat.txt");
                    Directory.CreateDirectory(Path.GetDirectoryName(hbFile));
                    File.WriteAllText(hbFile, "1");
                    w.ApplyHeartbeatResultV158(true, 0);
                    bool firstReadOff = off();   // one read is not yet "ticking"
                    File.WriteAllText(hbFile, "2");
                    w.ApplyHeartbeatResultV158(true, 0);
                    bool tickingOn = on();
                    File.Delete(hbFile);
                    w.ApplyHeartbeatResultV158(true, 0);
                    bool goneOff = off();
                    EmulatorModeV200.ProcessesForTest = () => new[] { "eden" };
                    w.ApplyHeartbeatResultV158(true, 0);
                    bool runningAgain = on();
                    w.EnterHardwareModeV200();
                    w.UpdateLayout();
                    bool hwOff = !EmulatorModeV200.On && off();
                    EmulatorModeV200.ProcessesForTest = () => new string[0];
                    w.SwitchPageForTest(false);
                    check("137. Emulator Mode Smash Ball flames follow the running emulator and a ticking smash_heartbeat.txt, and turn off when closed or back in Hardware Mode",
                        fl != null && closedOff && runningOn && closedAgainOff && firstReadOff && tickingOn && goneOff && runningAgain && hwOff,
                        "flames=" + (fl != null) + " closedOff=" + closedOff + " runningOn=" + runningOn + " closedAgainOff=" + closedAgainOff + " firstReadOff=" + firstReadOff + " tickingOn=" + tickingOn + " goneOff=" + goneOff + " runningAgain=" + runningAgain + " hwOff=" + hwOff);
                }
                catch (Exception ex) { check("137. emulator flames", false, ex.ToString()); }
            catch (Exception ex) { check("131-135. Emulator Mode", false, ex.ToString()); }
            finally
            {
                if (w != null) { try { w.EnterHardwareModeV200(); } catch { } try { w.Close(); } catch { } }
                EmulatorModeV200.Leave();
                EmulatorModeV200.StoreOverrideForTest = null;
                EmulatorModeV200.AppDataOverrideForTest = null;
                EmulatorModeV200.PortableRootsOverrideForTest = null;
                EmulatorModeV200.ProcessesForTest = null;
                EmulatorModeV200.RunningConfirmForTest = null;
                EmulatorModeV200.LaunchForTest = null;
                EmulatorModeV200.ResetRunningConfirm();
                MainWindow.ConfirmHookForTestV1514 = prevConfirm;
                MainWindow.ToolRootOverrideForTestV1514 = prevTool;
                BrowserLinks.OpenHookForTest = prevBrowser;
                Program.BaseDir = prevBase;
                BackupManager.RootOverride = prevBk;
                ProfileStoreV190.PathOverrideForTest = prevProf;
                ArcPresetReader.LastChoices = prevChoices;
                ArcPresetReader.SelectedChoiceKey = prevSel;
                ArcPresetReader.InvalidateFreshChoicesV1422();
                ArcPresetCacheV1426.ResetMemoryV200();
                ModConflictDetector.Cache.Clear();
                try { Directory.Delete(root, true); } catch { }
            }
        }

        static void PumpV200() { PumpV190(); }
    }
}
