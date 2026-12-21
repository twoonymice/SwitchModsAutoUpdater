// v1.4.28 self-test suite: Google Drive-style full-window blue-glowing drag-and-drop mod installer,
// auto-detection across ARCropolis folder/zip, Skyline .nro, Tesla .ovl, Homebrew .nro, SD-root .zip,
// dark confirmation preview dialog with conflict warning + Cancel/Confirm + preset update + in-place refresh,
// light-blue Install from File/Folder… button before Install Mod from Link… / Install from Link… on both pages,
// top-right header Support Me (Ko-fi) button, pairwise Enable All conflict warning, 1366px fit, and hidden off-screen windows.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1428
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(15); } }
        static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            if (root == null) yield break;
            var q = new Queue<DependencyObject>();
            q.Enqueue(root);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                int n = VisualTreeHelper.GetChildrenCount(cur);
                for (int i = 0; i < n; i++)
                {
                    var ch = VisualTreeHelper.GetChild(cur, i);
                    yield return ch;
                    q.Enqueue(ch);
                }
            }
        }
        static string BtnText(Button b)
        {
            if (b == null) return "";
            if (b.Content is string) return (string)b.Content;
            var dp = b.Content as DependencyObject;
            if (dp != null) return string.Join(" ", Descendants(dp).OfType<TextBlock>().Select(t => t.Text).ToArray()).Trim();
            return b.Content != null ? b.Content.ToString() : "";
        }
        static void W(string root, string rel, string body)
        {
            string p = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
            File.WriteAllText(p, body, new UTF8Encoding(false));
        }
        static string R(string root, string rel)
        {
            string p = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
        }
        static bool Exists(string root, string rel)
        {
            string p = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            return File.Exists(p) || Directory.Exists(p);
        }
        static string H(string mod) { return ArcPresetReader.Hash40("sd:/ultimate/mods/" + mod).ToString(); }

        static void CreateZip(string zipPath, Dictionary<string, string> entries)
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
            using (var za = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var kv in entries)
                {
                    var e = za.CreateEntry(kv.Key);
                    using (var sw = new StreamWriter(e.Open(), new UTF8Encoding(false)))
                        sw.Write(kv.Value);
                }
            }
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                sb.AppendLine((ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail);
                Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail);
            };

            if (Application.Current == null) { new Application(); }
            string tmpRoot = System.IO.Path.Combine(outDir, "tmp_v1428_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir; Program.BaseDir = tmpRoot;
            string prevBk = BackupManager.RootOverride; BackupManager.RootOverride = System.IO.Path.Combine(tmpRoot, "backups");
            var prevToggle = MainWindow.ToggleSourceHookForTest;
            var prevEarly = MainWindow.ArcEarlySourceHookForTest;
            var prevSel = ArcPresetReader.SelectedChoiceKey;
            var prevConflictHook = ConflictWarningDialog.DecisionHookForTest;
            var prevLocalConfirmHook = LocalModInstallConfirmDialogV1428.DecisionHookForTest;
            var prevBrowserHook = BrowserLinks.OpenHookForTest;
            var prevSwitchHbHook = SwitchLinkEngine.HeartbeatCheckHook;
            var prevModHbHook = ModLinkEngine.HeartbeatCheckHook;

            MainWindow win = null;
            var extraWindows = new List<Window>();
            try
            {
                // 1. Version check
                check("1. App version is 1.4.28 (1.4.28.0)",
                    RemoteSources.AppVersion == "1.4.28" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.28.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                // Mock SD card + ARCropolis workspace
                string sd = System.IO.Path.Combine(tmpRoot, "sd");
                Directory.CreateDirectory(sd);
                string presetDir = "ultimate/arcropolis/config/1111111111111111/2222222222222222";
                W(sd, presetDir + "/workspace", "Main");
                W(sd, presetDir + "/workspace_list", "{\"None\":\"none\",\"Default\":\"presets\",\"Main\":\"Main_preset1\"}");
                W(sd, presetDir + "/none", "[]");
                W(sd, presetDir + "/presets", "[" + H("ExistingCloud") + "]");
                W(sd, "ultimate/mods/ExistingCloud/fighter/cloud/model/body/c00/model.numdlb", "existing-cloud");
                W(sd, presetDir + "/Main_preset1", "[" + H("ExistingCloud") + "]");
                ArcPresetReader.SelectedChoiceKey = presetDir + "|Main";

                Func<ISwitchFs> openSd = () => new LocalSdFs(sd);
                MainWindow.ToggleSourceHookForTest = openSd;
                MainWindow.ArcEarlySourceHookForTest = openSd;
                SwitchLinkEngine.HeartbeatCheckHook = t => 0;
                ModLinkEngine.HeartbeatCheckHook = t => 0;

                win = new MainWindow(true);
                win.LocalInstallSourceHookForTestV1428 = openSd;
                win.Show(); win.Width = 1366; win.Height = 760;
                Pump(win); Pump(win);

                bool winHidden = win.Opacity == 0.0 && win.Left == -32000 && !win.ShowInTaskbar;
                check("2. MainWindow stays hidden off-screen in self-tests (Opacity=0, Left=-32000, ShowInTaskbar=false)",
                    winHidden, "Opacity=" + win.Opacity + " Left=" + win.Left + " ShowInTaskbar=" + win.ShowInTaskbar);

                // 3. Drag-and-drop overlay visibility & styling
                bool allowDrop = win.AllowDrop;
                bool hiddenInit = !win.DragDropOverlayVisibleForTestV1428;
                win.SetDragDropOverlayVisibleV1428(true);
                Pump(win);
                bool shown = win.DragDropOverlayVisibleForTestV1428;
                var ov = win.DragDropOverlayForTestV1428;
                var glow = ov != null ? Descendants(ov).OfType<Border>().FirstOrDefault(b => Equals(b.Tag, "DragDropGlowBorderV1428")) : null;
                var icon = ov != null ? Descendants(ov).OfType<System.Windows.Shapes.Path>().FirstOrDefault(p => Equals(p.Tag, "DragDropIconV1428")) : null;
                bool hasDropText = ov != null && Descendants(ov).OfType<TextBlock>().Any(t => t.Text.Contains("Drop mod or file here to install"));
                bool hasBlueGlow = glow != null && glow.Effect is DropShadowEffect && glow.BorderBrush is SolidColorBrush && ((SolidColorBrush)glow.BorderBrush).Color.B > ((SolidColorBrush)glow.BorderBrush).Color.R;
                win.SetDragDropOverlayVisibleV1428(false);
                Pump(win);
                bool hiddenAfter = !win.DragDropOverlayVisibleForTestV1428;
                check("3. Full-window blue-glowing drag-and-drop overlay toggles cleanly with glow border, icon and drop text",
                    allowDrop && hiddenInit && shown && hasDropText && hasBlueGlow && icon != null && hiddenAfter,
                    "allowDrop=" + allowDrop + " init=" + hiddenInit + " shown=" + shown + " text=" + hasDropText + " glow=" + hasBlueGlow + " icon=" + (icon != null) + " after=" + hiddenAfter);

                // 4. Auto-detection across all 5 mod types (ARCropolis folder, ARCropolis zip, Skyline .nro, Tesla .ovl, Homebrew .nro, SD-root zip)
                string fixtures = System.IO.Path.Combine(tmpRoot, "fixtures");
                Directory.CreateDirectory(fixtures);

                string arcFolder = System.IO.Path.Combine(fixtures, "CloudAltMod");
                W(arcFolder, "fighter/cloud/model/body/c00/model.numdlb", "new-cloud-clash");
                W(arcFolder, "info.toml", "display_name = \"Cloud Alt Costume\"\n");

                string arcZip = System.IO.Path.Combine(fixtures, "BattlefieldSkin.zip");
                CreateZip(arcZip, new Dictionary<string, string> {
                    { "BattlefieldSkin/stage/battlefield/normal/model/main.numdlb", "stage-data" },
                    { "BattlefieldSkin/config.json", "{}" }
                });

                string skyNro = System.IO.Path.Combine(fixtures, "libmoony_test.nro");
                File.WriteAllText(skyNro, "NRO-SKYLINE");

                string ovlFile = System.IO.Path.Combine(fixtures, "TestHud.ovl");
                File.WriteAllText(ovlFile, "OVL-DATA");

                string hbNro = System.IO.Path.Combine(fixtures, "MyHomebrew.nro");
                File.WriteAllText(hbNro, "NRO-HOMEBREW");

                string sdZip = System.IO.Path.Combine(fixtures, "MyPack.zip");
                CreateZip(sdZip, new Dictionary<string, string> {
                    { "atmosphere/contents/0100000000009999/exefs.nsp", "sysmod" },
                    { "switch/PackApp/PackApp.nro", "nro" },
                    { "bootloader/ini/pack.ini", "[pack]" }
                });

                var fs0 = openSd();
                ModConflictDetector.Cache.Clear();
                ModConflictDetector.ScanEnabledMods(fs0, true, null, CancellationToken.None);

                var pArcFolder = LocalModDetectorV1428.Inspect(arcFolder, fs0, CancellationToken.None);
                var pArcZip = LocalModDetectorV1428.Inspect(arcZip, fs0, CancellationToken.None);
                var pSky = LocalModDetectorV1428.Inspect(skyNro, fs0, CancellationToken.None);
                var pOvl = LocalModDetectorV1428.Inspect(ovlFile, fs0, CancellationToken.None);
                var pHb = LocalModDetectorV1428.Inspect(hbNro, fs0, CancellationToken.None);
                var pSd = LocalModDetectorV1428.Inspect(sdZip, fs0, CancellationToken.None);

                bool detOk = pArcFolder.Kind == DetectedLocalModKindV1428.ArcropolisMod && pArcFolder.HasConflicts && pArcFolder.ConflictsByMod.ContainsKey("ExistingCloud")
                    && pArcZip.Kind == DetectedLocalModKindV1428.ArcropolisMod && pArcZip.DestinationPreview.Contains("ultimate/mods/")
                    && pSky.Kind == DetectedLocalModKindV1428.SkylinePlugin && pSky.DestinationPreview.Contains("skyline/plugins/libmoony_test.nro")
                    && pOvl.Kind == DetectedLocalModKindV1428.TeslaOverlay && pOvl.DestinationPreview.Contains("switch/.overlays/TestHud.ovl")
                    && pHb.Kind == DetectedLocalModKindV1428.HomebrewApp && pHb.DestinationPreview.Contains("switch/MyHomebrew/MyHomebrew.nro")
                    && pSd.Kind == DetectedLocalModKindV1428.SdRootPackage && pSd.Plan.Count == 3;
                check("4. Auto-detects ARCropolis folder (with conflict check), ARCropolis .zip, Skyline .nro, Tesla .ovl, Homebrew .nro, and SD-root .zip",
                    detOk,
                    "arcF=" + pArcFolder.Kind + "(conf=" + pArcFolder.HasConflicts + ") arcZ=" + pArcZip.Kind + " sky=" + pSky.Kind + " ovl=" + pOvl.Kind + " hb=" + pHb.Kind + " sd=" + pSd.Kind + "(" + pSd.Plan.Count + ")");
                LocalModDetectorV1428.CleanupStage(pArcZip);
                LocalModDetectorV1428.CleanupStage(pSd);

                // 5. Confirmation preview dialog UI + hidden off-screen check
                var dlg = new LocalModInstallConfirmDialogV1428(win, pArcFolder);
                extraWindows.Add(dlg);
                dlg.Show(); Pump(dlg);
                var dlgTexts = Descendants(dlg).OfType<TextBlock>().Select(t => t.Text).ToList();
                var arcChk = Descendants(dlg).OfType<CheckBox>().FirstOrDefault(c => Equals(c.Tag, "EnableInArcPresetCheckV1428"));
                bool dlgHidden = dlg.Opacity == 0.0 && dlg.Left == -32000 && !dlg.ShowInTaskbar;
                bool dlgHasInfo = dlgTexts.Any(t => t.Contains("Cloud Alt Costume"))
                    && dlgTexts.Any(t => t.Contains("ARCropolis Smash Mod"))
                    && dlgTexts.Any(t => t.Contains("ultimate/mods/"))
                    && dlgTexts.Any(t => t.Contains("ExistingCloud"))
                    && arcChk != null;
                dlg.Close();
                check("5. Confirmation preview dialog shows mod name, type, destination, conflict warning, ARCropolis preset checkbox, and stays hidden off-screen",
                    dlgHidden && dlgHasInfo, "hidden=" + dlgHidden + " info=" + dlgHasInfo);

                // 6. Cancel aborts with zero writes
                win.SwitchPageForTest(true); Pump(win);
                LocalModInstallConfirmDialogV1428.DecisionHookForTest = p => new LocalModConfirmResultV1428 { Confirmed = false };
                win.HandleLocalModPathV1428(arcFolder);
                var deadline = DateTime.Now.AddSeconds(10);
                while (!win.LocalInstallDoneForTestV1428 && DateTime.Now < deadline) PumpMs(win, 25);
                Pump(win);
                bool noWriteOnCancel = !Exists(sd, "ultimate/mods/Cloud Alt Costume") && !Exists(sd, "ultimate/mods/CloudAltMod");
                check("6. Clicking Cancel in Confirmation Preview aborts with zero writes",
                    noWriteOnCancel, "noWrite=" + noWriteOnCancel);

                // 7. Confirm installs ARCropolis .zip + updates active ARCropolis preset + refreshes Smash Mods list in place
                LocalModInstallConfirmDialogV1428.DecisionHookForTest = p => new LocalModConfirmResultV1428 { Confirmed = true, EnableInArcPreset = true };
                win.HandleLocalModPathV1428(arcZip);
                deadline = DateTime.Now.AddSeconds(10);
                while (!win.LocalInstallDoneForTestV1428 && DateTime.Now < deadline) PumpMs(win, 25);
                Pump(win); Pump(win);
                bool arcInstalled = Exists(sd, "ultimate/mods/BattlefieldSkin/stage/battlefield/normal/model/main.numdlb");
                string presetBody = R(sd, presetDir + "/Main_preset1") ?? "";
                bool presetUpdated = presetBody.Contains(H("BattlefieldSkin"));
                bool rowUpserted = win.PageRowsForTestV1425(true).Any(r => string.Equals(r.ModFolder ?? "", "BattlefieldSkin", StringComparison.OrdinalIgnoreCase));
                check("7. Confirming ARCropolis install copies files, enables mod in active ARCropolis preset, and updates the mod list in place",
                    arcInstalled && presetUpdated && rowUpserted,
                    "installed=" + arcInstalled + " preset=" + presetUpdated + " row=" + rowUpserted);

                // 8. Confirm installs Skyline .nro, Tesla .ovl, Homebrew .nro, SD-root .zip
                foreach (var itemPath in new[] { skyNro, ovlFile, hbNro, sdZip })
                {
                    win.HandleLocalModPathV1428(itemPath);
                    deadline = DateTime.Now.AddSeconds(10);
                    while (!win.LocalInstallDoneForTestV1428 && DateTime.Now < deadline) PumpMs(win, 25);
                    Pump(win);
                }
                bool allOthersInstalled = Exists(sd, "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libmoony_test.nro")
                    && Exists(sd, "switch/.overlays/TestHud.ovl")
                    && Exists(sd, "switch/MyHomebrew/MyHomebrew.nro")
                    && Exists(sd, "atmosphere/contents/0100000000009999/exefs.nsp")
                    && Exists(sd, "bootloader/ini/pack.ini");
                check("8. Confirming installs for Skyline .nro, Tesla .ovl, Homebrew .nro, and SD-root .zip writes all files to their exact SD destinations",
                    allOthersInstalled, "allOthers=" + allOthersInstalled);

                // 9. Light-blue Install from File/Folder… button placement right before Install Mod from Link… / Install from Link… + 1366px fit
                bool btnOrderOk = true;
                var btnNotes = new List<string>();
                foreach (bool smashPage in new[] { true, false })
                {
                    win.SwitchPageForTest(smashPage); Pump(win); Pump(win);
                    var fb = smashPage ? win.InstallFromFileSmashButtonForTestV1428 : win.InstallFromFileSwitchButtonForTestV1428;
                    var visBtns = Descendants(win.ToolbarBarForTestV1428).OfType<Button>().Where(b => b.Visibility == Visibility.Visible).ToList();
                    int idx = visBtns.IndexOf(fb);
                    string nextTxt = (idx >= 0 && idx + 1 < visBtns.Count) ? BtnText(visBtns[idx + 1]) : "";
                    bool rightBefore = smashPage ? nextTxt.StartsWith("Install Mod from Link") : nextTxt.StartsWith("Install from Link");
                    var bg = fb != null ? fb.Background as SolidColorBrush : null;
                    bool isLightBlue = bg != null && bg.Color.B > bg.Color.R + 40;
                    bool fits1366 = fb != null && fb.ActualWidth > 60 && fb.TranslatePoint(new Point(fb.ActualWidth, 0), win).X <= win.ActualWidth + 1;
                    if (!(fb != null && fb.Visibility == Visibility.Visible && rightBefore && isLightBlue && fits1366)) btnOrderOk = false;
                    btnNotes.Add((smashPage ? "smash" : "switch") + ":idx=" + idx + ",next=" + nextTxt + ",blue=" + isLightBlue + ",fits=" + fits1366);
                }
                check("9. Light-blue Install from File/Folder… button sits right before Install Mod from Link… (Smash) and Install from Link… (Switch) and fits at 1366px",
                    btnOrderOk, string.Join(" | ", btnNotes.ToArray()));

                // 10. Support Me (Ko-fi) button in top-right corner of top header on both pages -> https://ko-fi.com/cindyplays
                string openedUrl = "";
                BrowserLinks.OpenHookForTest = u => { openedUrl = u; return true; };
                bool supportOk = true;
                var supNotes = new List<string>();
                foreach (bool smashPage in new[] { true, false })
                {
                    win.SwitchPageForTest(smashPage); Pump(win); Pump(win);
                    var sbBtn = win.SupportMeButtonForTestV1428;
                    Point topRight = sbBtn != null ? sbBtn.TranslatePoint(new Point(sbBtn.ActualWidth, 0), win) : new Point();
                    bool inTopRight = sbBtn != null && sbBtn.Visibility == Visibility.Visible && topRight.X > win.ActualWidth * 0.75 && topRight.Y < 90;
                    bool notInToolbar = sbBtn != null && !Descendants(win.ToolbarBarForTestV1428).OfType<Button>().Contains(sbBtn);
                    bool hasIcon = sbBtn != null && Descendants(sbBtn).OfType<System.Windows.Shapes.Path>().Any(p => Equals(p.Tag, "SupportMeHeartV1428"));
                    if (!(inTopRight && notInToolbar && hasIcon)) supportOk = false;
                    supNotes.Add((smashPage ? "smash" : "switch") + ":x=" + Math.Round(topRight.X) + ",y=" + Math.Round(topRight.Y) + ",icon=" + hasIcon);
                }
                if (win.SupportMeButtonForTestV1428 != null)
                    win.SupportMeButtonForTestV1428.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                bool urlOk = openedUrl == "https://ko-fi.com/cindyplays";
                check("10. Support Me (Ko-fi) button sits in top-right header corner on both pages with vector icon and opens https://ko-fi.com/cindyplays",
                    supportOk && urlOk, string.Join(" | ", supNotes.ToArray()) + " url=" + openedUrl);

                // 11. Pairwise Enable All conflict check when ALL mods in a category start disabled
                W(sd, "ultimate/mods/PairA/fighter/mario/model/body/c00/model.numdlb", "mario-a");
                W(sd, "ultimate/mods/PairB/fighter/mario/model/body/c00/model.numdlb", "mario-b");
                W(sd, presetDir + "/Main_preset1", "[]");   // ALL mods disabled!
                ModConflictDetector.Cache.Clear();
                ModConflictDetector.ScanEnabledMods(openSd(), true, null, CancellationToken.None);

                var pairRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "PairA", ModFolder = "PairA", Category = "Cosmetic Mod", IsCosmeticMod = true, IsDisabled = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/PairA", Installed = "Installed", Status = "Disabled", StatusKind = "none" },
                    new ComponentRow { Component = "PairB", ModFolder = "PairB", Category = "Cosmetic Mod", IsCosmeticMod = true, IsDisabled = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/PairB", Installed = "Installed", Status = "Disabled", StatusKind = "none" }
                };
                win.SetPageRowsForTestV1425(true, pairRows);
                Pump(win);

                int pairPrompts = 0;
                ConflictWarningContext pairCtx = null;
                ConflictWarningDialog.DecisionHookForTest = ctx => { pairPrompts++; pairCtx = ctx; return ConflictWarningDecision.Cancel; };
                win.RunCategoryToggleAllV1426("Cosmetic Mods", pairRows, false);
                deadline = DateTime.Now.AddSeconds(12);
                while (!win.CategoryToggleAllDoneForTestV1426 && DateTime.Now < deadline) PumpMs(win, 25);
                Pump(win);
                string presetAfterCancel = R(sd, presetDir + "/Main_preset1") ?? "";
                bool pairDetected = pairPrompts == 1 && pairCtx != null && pairCtx.ConflictsByMod != null && pairCtx.ConflictsByMod.ContainsKey("PairA") && pairCtx.ConflictsByMod.ContainsKey("PairB");
                bool cancelKeptDisabled = !presetAfterCancel.Contains(H("PairA")) && !presetAfterCancel.Contains(H("PairB"));

                // Confirm Enable Anyway -> enables both
                ConflictWarningDialog.DecisionHookForTest = ctx => { pairPrompts++; return ConflictWarningDecision.ProceedAnyway; };
                win.RunCategoryToggleAllV1426("Cosmetic Mods", pairRows, false);
                deadline = DateTime.Now.AddSeconds(12);
                while (!win.CategoryToggleAllDoneForTestV1426 && DateTime.Now < deadline) PumpMs(win, 25);
                Pump(win);
                string presetAfterProceed = R(sd, presetDir + "/Main_preset1") ?? "";
                bool proceedEnabledBoth = presetAfterProceed.Contains(H("PairA")) && presetAfterProceed.Contains(H("PairB"));

                check("11. Enable All detects pairwise conflicts among disabled mods being enabled together (Cancel keeps disabled; Enable Anyway enables both)",
                    pairDetected && cancelKeptDisabled && proceedEnabledBoth,
                    "prompts=" + pairPrompts + " detected=" + pairDetected + " cancelClean=" + cancelKeptDisabled + " proceedBoth=" + proceedEnabledBoth);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                foreach (var d in extraWindows) { try { d.Close(); } catch { } }
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
                MainWindow.ToggleSourceHookForTest = prevToggle; MainWindow.ArcEarlySourceHookForTest = prevEarly;
                ArcPresetReader.SelectedChoiceKey = prevSel;
                ConflictWarningDialog.DecisionHookForTest = prevConflictHook;
                LocalModInstallConfirmDialogV1428.DecisionHookForTest = prevLocalConfirmHook;
                BrowserLinks.OpenHookForTest = prevBrowserHook;
                SwitchLinkEngine.HeartbeatCheckHook = prevSwitchHbHook;
                ModLinkEngine.HeartbeatCheckHook = prevModHbHook;
            }

            string summary = "SelfTestV1428: " + pass + " passed, " + fail + " failed";
            Console.WriteLine(summary);
            try { File.WriteAllLines(System.IO.Path.Combine(outDir, "selftest_v1428.log"), sb.ToString().Split('\n').Concat(new[] { summary }).ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
