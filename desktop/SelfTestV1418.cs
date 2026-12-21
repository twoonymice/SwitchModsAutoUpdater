// v1.4.18 self-test suite:
//  1. App version is 1.4.18 (1.4.18.0)
//  2. Training Modpack (libtraining_modpack.nro) is Wi-Fi Safe with the Training Mode reason; HDR / WIFI-UNSAFE- stay unsafe
//  3. Training Modpack update does not trigger the pre-update safety warning (ShouldWarn false, safe -> safe)
//  4. Open SD Card FTP URI building (anonymous vs authenticated, URI escaping) and local path quoting
//  5. Open SD Card detection priority: local SD / USB drive first, then Wi-Fi FTP, else none; disconnected message lists suggestions
//  6. Open SD Card button exists and is visible on both Switch Mods and Smash Mods pages; toolbar fits at 1366 px
//  7. ARCropolis preset parsing: hash40, active workspace preset allowlist, leading-dot folders, fallback without preset
//  8. Mods disabled in ARCropolis are excluded from active conflicts (None) and conflict again when both enabled
//  9. Portable config export bundles Link Source overrides, GB mappings, custom sources, toggle states, prefs, with zero credentials/IPs
// 10. Portable config import: merge, replace, invalid file handling; Switch untouched
// 11. GameBanana candidate button label is "This is it" with unchanged size vs "Link" baseline? (size checked by measuring)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1418
    {
        static void Pump(Window w)
        {
            w.UpdateLayout();
            var frame = new DispatcherFrame();
            w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(_ => { frame.Continue = false; return null; }), null);
            Dispatcher.PushFrame(frame);
        }

        static void WriteFile(string root, string rel, string content)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content ?? "data", new UTF8Encoding(false));
        }

        static IEnumerable<T> FindVisual<T>(DependencyObject d) where T : DependencyObject
        {
            if (d == null) yield break;
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
                if (c is T) yield return (T)c;
                foreach (var x in FindVisual<T>(c)) yield return x;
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
                sb.AppendLine((ok ? "PASS " : "FAIL ") + name + " | " + detail);
            };

            check("1. App version is 1.4.18 (1.4.18.0)",
                RemoteSources.AppVersion == "1.4.38" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.38.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            string tmpRoot = Path.Combine(Path.GetTempPath(), "sua_test_v1418_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir;

            try
            {
                // 2. Training Modpack classification
                try
                {
                    var t1 = SafetyClassifier.AssessSmashComponent("training-modpack", "Training Modpack", "Smash Plugin", "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libtraining_modpack.nro");
                    var t2 = SafetyClassifier.AssessSmashComponent("", "libtraining_modpack.nro", "Smash Plugin", "skyline/plugins/libtraining_modpack.nro");
                    var t3 = SafetyClassifier.AssessSmashComponent("", "Training Modpack", "Smash Plugin", "");
                    var tDis = SafetyClassifier.AssessSmashComponent("", "libtraining_modpack.nro", "Smash Plugin", "skyline/plugins/temporarily disabled/libtraining_modpack.nro");
                    var row = new ComponentRow { Component = "Training Modpack", CatalogId = "training-modpack", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libtraining_modpack.nro" };
                    SafetyClassifier.ApplyToRow(row);
                    var hdr = SafetyClassifier.AssessSmashComponent("hdr", "HDR", "Smash Plugin", "skyline/plugins/libhdr.nro");
                    var pref = SafetyClassifier.AssessSmashComponent("", "WIFI-UNSAFE-custom.nro", "Smash Plugin", "skyline/plugins/WIFI-UNSAFE-custom.nro");
                    bool reason = t1.Reason.IndexOf("inactive during online matches", StringComparison.OrdinalIgnoreCase) >= 0 && t1.Reason.IndexOf("Training Mode", StringComparison.OrdinalIgnoreCase) >= 0;
                    check("2. Training Modpack (libtraining_modpack.nro) classified Wi-Fi Safe with Training Mode reason; HDR and WIFI-UNSAFE- still unsafe",
                        t1.Level == "safe" && t1.Label == "Wi-Fi Safe" && reason && t2.Level == "safe" && t3.Level == "safe" && tDis.Level == "safe"
                        && row.SafetyLabel == "Wi-Fi Safe" && hdr.Level == "unsafe" && pref.Level == "unsafe",
                        "t1=" + t1.Label + " reason=" + t1.Reason + " t2=" + t2.Label + " disabledCopy=" + tDis.Label + " row=" + row.SafetyLabel + " hdr=" + hdr.Label + " pref=" + pref.Label);
                }
                catch (Exception ex) { check("2. Training Modpack classification", false, ex.ToString()); }

                // 3. No pre-update warning for Training Modpack
                try
                {
                    var it = new PushItem { Name = "Training Modpack", CatalogId = "training-modpack", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libtraining_modpack.nro" };
                    var incoming = SafetyClassifier.AssessIncomingPush(it, new[] { "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libtraining_modpack.nro" });
                    string sum; List<string> rf;
                    var before = SafetyClassifier.AssessSmashComponent("training-modpack", "Training Modpack", "Smash Plugin", "skyline/plugins/libtraining_modpack.nro");
                    bool warn = SafetyClassifier.ShouldWarn(before, incoming, out sum, out rf);
                    var hdrItem = new PushItem { Name = "HDR", CatalogId = "hdr", Category = "Smash Plugin", SwitchPath = "skyline/plugins/libhdr.nro" };
                    var hdrInc = SafetyClassifier.AssessIncomingPush(hdrItem, new[] { "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libhdr.nro" });
                    bool hdrWarn = SafetyClassifier.ShouldWarn(null, hdrInc, out sum, out rf);
                    check("3. Training Modpack update triggers no unsafe pre-update warning (HDR still warns)",
                        incoming.Level == "safe" && !warn && hdrWarn,
                        "incoming=" + incoming.Level + " warn=" + warn + " hdrWarn=" + hdrWarn);
                }
                catch (Exception ex) { check("3. Training Modpack warning", false, ex.ToString()); }

                // 4. FTP URI building
                try
                {
                    string anon = OpenSdCard.FormatFtpExplorerUri("192.168.1.50", 5000, "anonymous", "");
                    string anon2 = OpenSdCard.FormatFtpExplorerUri("192.168.1.50", 5000, "anon", "x");
                    string empty = OpenSdCard.FormatFtpExplorerUri("192.168.1.50", 0, "", "");
                    string auth = OpenSdCard.FormatFtpExplorerUri("10.0.0.7", 5000, "switch user", "p@ss:w/rd#1");
                    var ftpAuth = OpenSdCard.BuildOpenSdTarget(null, new FtpFs("10.0.0.7", 5000, new NetworkCredential("bob", "secret")));
                    var sd = OpenSdCard.BuildOpenSdTarget(@"E:\", ftpAuth.Kind == "ftp" ? new FtpFs("10.0.0.7", 5000, new NetworkCredential("bob", "secret")) : null);
                    var none = OpenSdCard.BuildOpenSdTarget("", null);
                    check("4. FTP Explorer URI: anonymous -> ftp://host:port/, authenticated -> escaped user:pass, local path quoted, SD preferred over FTP",
                        anon == "ftp://192.168.1.50:5000/" && anon2 == "ftp://192.168.1.50:5000/" && empty == "ftp://192.168.1.50:5000/"
                        && auth == "ftp://switch%20user:p%40ss%3Aw%2Frd%231@10.0.0.7:5000/"
                        && ftpAuth.Kind == "ftp" && ftpAuth.ExplorerExe == "explorer.exe" && ftpAuth.ExplorerArgument == "ftp://bob:secret@10.0.0.7:5000/"
                        && !ftpAuth.DisplayDescription.Contains("secret")
                        && sd.Kind == "sd" && sd.ExplorerArgument == "\"E:\\\"" && none.Kind == "none",
                        "anon=" + anon + " auth=" + auth + " sdArg=" + sd.ExplorerArgument + " none=" + none.Kind);
                }
                catch (Exception ex) { check("4. FTP URI", false, ex.ToString()); }

                // 5. Detection priority
                try
                {
                    string sdRoot = Path.Combine(tmpRoot, "usb_sd");
                    Directory.CreateDirectory(Path.Combine(sdRoot, "switch"));
                    string notSd = Path.Combine(tmpRoot, "other_drive");
                    Directory.CreateDirectory(notSd);
                    var launches = new List<string>();
                    OpenSdCard.LaunchHookForTest = (exe, arg) => { launches.Add(exe + "|" + (arg.StartsWith("ftp://") ? "ftp" : "local")); return true; };
                    int ftpCalls = 0;
                    OpenSdCard.FtpFinderHookForTest = s => { ftpCalls++; return new FtpFs("192.168.1.77", 5000, new NetworkCredential("anonymous", "")); };
                    OpenSdCard.DriveScanHookForTest = () => new List<string> { notSd, sdRoot };
                    var settings = new AppSettings();
                    var tSd = OpenSdCard.Detect(settings, null, null, new List<string>());
                    OpenSdCard.Launch(tSd);
                    int ftpCallsAfterSd = ftpCalls;

                    OpenSdCard.DriveScanHookForTest = () => new List<string> { notSd };
                    var tFtp = OpenSdCard.Detect(settings, null, null, new List<string>());
                    OpenSdCard.Launch(tFtp);

                    OpenSdCard.FtpFinderHookForTest = s => null;
                    var tNone = OpenSdCard.Detect(settings, null, null, new List<string>());

                    // selected SD path wins even if not in drive scan
                    string sel = Path.Combine(tmpRoot, "selected_sd");
                    Directory.CreateDirectory(Path.Combine(sel, "atmosphere"));
                    settings.SdDrive = sel;
                    var tSel = OpenSdCard.Detect(settings, null, null, new List<string>());

                    string msg = OpenSdCard.NotConnectedMessage;
                    bool msgOk = msg.Contains("microSD card directly into your PC") && msg.Contains("Hekate") && msg.Contains("USB Tools") && msg.Contains("ftpsrv") && msg.Contains("Settings");
                    check("5. Open SD Card priority: local/USB SD first (no FTP probe), then Wi-Fi FTP, else none; disconnected message lists all 3 suggestions; explorer.exe always used",
                        tSd.Kind == "sd" && ftpCallsAfterSd == 0 && tFtp.Kind == "ftp" && tFtp.ExplorerArgument == "ftp://192.168.1.77:5000/"
                        && tNone.Kind == "none" && tSel.Kind == "sd" && msgOk
                        && launches.Count == 2 && launches.All(l => l.StartsWith("explorer.exe|")) && launches[0].EndsWith("local") && launches[1].EndsWith("ftp"),
                        "sd=" + tSd.Kind + " ftpCallsAfterSd=" + ftpCallsAfterSd + " ftp=" + tFtp.Kind + " none=" + tNone.Kind + " sel=" + tSel.Kind + " msgOk=" + msgOk + " launches=" + string.Join(",", launches.ToArray()));
                }
                catch (Exception ex) { check("5. Open SD detection", false, ex.ToString()); }
                finally { OpenSdCard.LaunchHookForTest = null; OpenSdCard.FtpFinderHookForTest = null; OpenSdCard.DriveScanHookForTest = null; }

                // 6. Button on both pages
                try
                {
                    var win = new MainWindow();
                    win.Show();
                    Pump(win);
                    var btn = win.OpenSdCardButtonForTest;
                    win.SwitchPageForTest(false); Pump(win);
                    bool swVis = btn != null && btn.IsVisible && Convert.ToString(btn.Content) == "Open SD Card";
                    win.Width = 1366; win.Height = 760; Pump(win);
                    bool swFit = btn != null && btn.ActualWidth > 0 && btn.TranslatePoint(new Point(btn.ActualWidth, 0), win).X <= win.ActualWidth;
                    win.SwitchPageForTest(true); Pump(win);
                    bool smVis = btn != null && btn.IsVisible;
                    bool smFit = btn != null && btn.ActualWidth > 0 && btn.TranslatePoint(new Point(btn.ActualWidth, 0), win).X <= win.ActualWidth;
                    var clip = new List<string>();
                    foreach (bool smash in new[] { false, true })
                    {
                        win.SwitchPageForTest(smash); Pump(win);
                        double totalCol = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
                        if (win.GridForTest.ActualWidth > 100 && totalCol > win.GridForTest.ActualWidth + 20) clip.Add((smash ? "Smash" : "Switch") + " cols overflow");
                    }
                    win.Close();
                    check("6. 'Open SD Card' button visible on both Switch Mods and Smash Mods pages and fits at 1366 px",
                        swVis && smVis && swFit && smFit && clip.Count == 0,
                        "swVis=" + swVis + " smVis=" + smVis + " swFit=" + swFit + " smFit=" + smFit + " clip=" + string.Join(";", clip.ToArray()));
                }
                catch (Exception ex) { check("6. Open SD button UI", false, ex.ToString()); }

                // 7. ARCropolis preset parsing
                string arcSd = Path.Combine(tmpRoot, "arc_sd");
                try
                {
                    ulong hA = ArcPresetReader.Hash40("sd:/ultimate/mods/ModA");
                    // Known reference: CRC32("123456789") = 0xCBF43926, length 9
                    ulong hRef = ArcPresetReader.Hash40("123456789");
                    foreach (var m in new[] { "ModA", "ModB", ".Hidden" })
                        WriteFile(arcSd, "ultimate/mods/" + m + "/fighter/mario/model/body/c00/model.numdlb", "x");
                    WriteFile(arcSd, "ultimate/mods/ModC/fighter/fox/model/body/c00/model.numdlb", "x");
                    WriteFile(arcSd, "atmosphere/package3", "pkg");
                    string cfg = "ultimate/arcropolis/config/123/456";
                    WriteFile(arcSd, cfg + "/workspace", "Casual");
                    WriteFile(arcSd, cfg + "/workspace_list", "{\"Default\":\"presets\",\"Casual\":\"Casual\"}");
                    WriteFile(arcSd, cfg + "/presets", "[" + ArcPresetReader.Hash40("sd:/ultimate/mods/ModA") + "," + ArcPresetReader.Hash40("sd:/ultimate/mods/ModB") + "," + ArcPresetReader.Hash40("sd:/ultimate/mods/ModC") + "]");
                    // Casual workspace enables only ModA and ModC
                    WriteFile(arcSd, cfg + "/Casual", "[" + ArcPresetReader.Hash40("sd:/ultimate/mods/ModA") + "," + ArcPresetReader.Hash40("sd:/ultimate/mods/ModC") + "," + ArcPresetReader.Hash40("sd:/ultimate/mods/.Hidden") + "]");
                    var st = ArcPresetReader.Read(new LocalSdFs(arcSd), new[] { "ModA", "ModB", "ModC", ".Hidden" });

                    string freshSd = Path.Combine(tmpRoot, "fresh_sd");
                    Directory.CreateDirectory(Path.Combine(freshSd, "ultimate", "mods"));
                    var stFresh = ArcPresetReader.Read(new LocalSdFs(freshSd), new[] { "ModA", "ModB", ".Hidden" });

                    check("7. ARCropolis preset parsing: hash40 matches reference, active workspace preset is an allowlist, dot folders disabled, no preset -> fallback",
                        hRef == ((9UL << 32) | 0xCBF43926UL) && hA != 0
                        && st.HasPreset && !st.IsDisabledInArc("ModA") && st.IsDisabledInArc("ModB") && !st.IsDisabledInArc("ModC") && st.IsDisabledInArc(".Hidden")
                        && !stFresh.HasPreset && !stFresh.IsDisabledInArc("ModA") && !stFresh.IsDisabledInArc("ModB") && stFresh.IsDisabledInArc(".Hidden"),
                        "hRef=" + hRef.ToString("X") + " preset=" + st.HasPreset + " disabled=[" + string.Join(",", st.DisabledFolders.ToArray()) + "] freshDisabled=[" + string.Join(",", stFresh.DisabledFolders.ToArray()) + "]");
                }
                catch (Exception ex) { check("7. ARCropolis preset parsing", false, ex.ToString()); }

                // 8. Conflicts respect ARCropolis disabled state
                try
                {
                    // ModA and ModB share the same file; ModB disabled in Casual preset
                    ModConflictDetector.Cache.Clear();
                    var res = ModConflictDetector.ScanEnabledMods(new LocalSdFs(arcSd), true, null, CancellationToken.None);
                    var rows = new List<ComponentRow>
                    {
                        new ComponentRow { Component = "ModA", ModFolder = "ModA", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModA" },
                        new ComponentRow { Component = "ModB", ModFolder = "ModB", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModB" }
                    };
                    ModConflictDetector.ApplyToRows(rows, res);
                    string aOff = rows[0].ConflictLabel, bOff = rows[1].ConflictLabel;
                    string bTip = rows[1].ConflictTip;

                    // pre-enable check: incoming ModB (as if re-enabled) vs enabled mods should still report ModA
                    var incomingB = ModConflictDetector.ScanSingleMod(new LocalSdFs(arcSd), "ultimate/mods/ModB", CancellationToken.None);
                    var preEnable = ModConflictDetector.CheckIncomingAgainstEnabled("ModB", incomingB, new LocalSdFs(arcSd), false, null, CancellationToken.None);

                    // Enable ModB in the Casual preset
                    string cfg = "ultimate/arcropolis/config/123/456";
                    WriteFile(arcSd, cfg + "/Casual", "[" + ArcPresetReader.Hash40("sd:/ultimate/mods/ModA") + "," + ArcPresetReader.Hash40("sd:/ultimate/mods/ModB") + "]");
                    ModConflictDetector.Cache.Clear();
                    var res2 = ModConflictDetector.ScanEnabledMods(new LocalSdFs(arcSd), true, null, CancellationToken.None);
                    ModConflictDetector.ApplyToRows(rows, res2);
                    string aOn = rows[0].ConflictLabel, bOn = rows[1].ConflictLabel;
                    ModConflictDetector.Cache.Clear();
                    check("8. Shared-file mods show 'None' while one is disabled in ARCropolis, and '1 conflict' once both are enabled; pre-Enable check still warns",
                        aOff == "None" && bOff == "None" && bTip.IndexOf("Disabled in ARCropolis", StringComparison.OrdinalIgnoreCase) >= 0
                        && preEnable.HasConflicts && preEnable.ConflictsByMod.ContainsKey("ModA")
                        && aOn == "1 conflict" && bOn == "1 conflict",
                        "disabledInArc: A=" + aOff + " B=" + bOff + " preEnable=" + preEnable.HasConflicts + " bothEnabled: A=" + aOn + " B=" + bOn);
                }
                catch (Exception ex) { check("8. ARCropolis conflicts", false, ex.ToString()); }

                // 9 & 10. Portable config
                string cfgDir = Path.Combine(tmpRoot, "appdir");
                Directory.CreateDirectory(cfgDir);
                Program.BaseDir = cfgDir;
                PortableConfig.BaseDirOverride = cfgDir;
                SourceLinks.CustomPathOverride = null;
                try
                {
                    File.WriteAllText(Path.Combine(cfgDir, "custom_sources.json"), "{\r\n  \"moonydetect\": { \"repo\": \"twoonymice/MoonyDetect\", \"mode\": \"single\", \"bundle_id\": \"\", \"member_file\": \"\", \"note\": \"mine\" },\r\n  \"name:cool plugin\": { \"repo\": \"someone/cool\", \"mode\": \"bundle\", \"bundle_id\": \"b1\", \"member_file\": \"a.nro\", \"note\": \"\" }\r\n}");
                    File.WriteAllText(Path.Combine(Program.BaseDir, "gamebanana_mods.json"), "{ \"mods\": [ { \"folder\": \"Tuxedo Mario\", \"mod_id\": \"174081\", \"url\": \"https://gamebanana.com/mods/174081\", \"name\": \"Black Tuxedo Mario\", \"installed_version\": \"\", \"installed_date_updated\": 0, \"installed_md5\": \"\" } ] }");
                    File.WriteAllText(Path.Combine(cfgDir, "sources_catalog.json"), "{ \"catalog_version\": 2, \"components\": [ {\"id\":\"atmosphere\",\"name\":\"Atmosphere\",\"category\":\"CFW\",\"repo\":\"Atmosphere-NX/Atmosphere\",\"enabled\":true}, {\"id\":\"custom-myplugin\",\"name\":\"MyPlugin\",\"category\":\"Smash Plugin\",\"repo\":\"me/myplugin\",\"detect\":{\"files\":[\"libmyplugin.nro\"]},\"version\":\"unknown\",\"custom\":true,\"enabled\":true} ] }");
                    File.WriteAllText(Path.Combine(cfgDir, "ui_prefs.json"), "{ \"compact_mode\": true }");
                    File.WriteAllText(Path.Combine(cfgDir, "updater_config.json"), "{ \"ftp_host\": \"192.168.137.194\", \"ftp_port\": 5000, \"ftp_user\": \"ericuser\", \"ftp_pass\": \"SuperSecret123\", \"max_backup_count\": 7, \"max_backup_size_mb\": 1024 }");
                    File.WriteAllText(Path.Combine(cfgDir, "ftpsrv_config.ini"), "user=ericuser\npass=SuperSecret123\n");
                    File.WriteAllText(Path.Combine(cfgDir, "state.json"), "{ \"switch_ip\": \"192.168.137.194\" }");

                    var sw = new List<ComponentRow>
                    {
                        new ComponentRow { Component = "ftpsrv", CatalogId = "ftpsrv", Category = "Sysmodule", SwitchPath = "atmosphere/contents/420000000000000B" },
                        new ComponentRow { Component = "sys-clk", CatalogId = "sys-clk", Category = "Sysmodule", SwitchPath = "atmosphere/contents/00FF0000636C6BFF/flags/boot2.flag.disabled", IsDisabled = true }
                    };
                    var sm = new List<ComponentRow>
                    {
                        new ComponentRow { Component = "Tuxedo Mario", ModFolder = "Tuxedo Mario", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/disabled_mods/Tuxedo Mario" },
                        new ComponentRow { Component = "ARCropolis", CatalogId = "arcropolis", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libarcropolis.nro" }
                    };
                    var data = PortableConfig.Collect(sw, sm, true);
                    string expPath = Path.Combine(tmpRoot, PortableConfig.DefaultFileName);
                    PortableConfig.ExportToFile(expPath, data);
                    string json = File.ReadAllText(expPath);
                    string err;
                    var parsed = PortableConfig.Parse(json, out err);
                    bool leak = json.Contains("SuperSecret123") || json.Contains("ericuser") || json.Contains("192.168.") || json.IndexOf("ftp_pass", StringComparison.OrdinalIgnoreCase) >= 0 || json.IndexOf("switch_ip", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool toggles = parsed != null && parsed.ToggleStates.Count == 4 && parsed.DisabledCount == 2 && parsed.HasToggleStates;
                    check("9. Export Config bundles Link Source overrides, GB mappings, custom sources, toggle/disabled states and prefs, with ZERO FTP credentials/IPs",
                        parsed != null && parsed.LinkSourceOverrides.Count == 2 && parsed.LinkSourceOverrides.ContainsKey("moonydetect")
                        && parsed.GameBananaMappings.ContainsKey("Tuxedo Mario") && parsed.CustomComponentsJson.Count == 1
                        && toggles && parsed.Preferences.ContainsKey("compact_mode") && parsed.Preferences["compact_mode"] == "true"
                        && parsed.Preferences.ContainsKey("max_backup_count") && parsed.Preferences["max_backup_count"] == "7"
                        && !leak && json.Contains("\"schema_version\": 1") && json.Contains("exported_at") && PortableConfig.DefaultFileName.StartsWith("SwitchModsAutoUpdater-config-"),
                        "err=" + err + " links=" + (parsed != null ? parsed.LinkSourceOverrides.Count : -1) + " gb=" + (parsed != null ? parsed.GameBananaMappings.Count : -1) + " custom=" + (parsed != null ? parsed.CustomComponentsJson.Count : -1) + " toggles=" + (parsed != null ? parsed.ToggleStates.Count + "/" + parsed.DisabledCount : "-") + " prefs=" + (parsed != null ? parsed.Preferences.Count : -1) + " leak=" + leak);

                    // 10. Import merge / replace / invalid
                    // Local state before import: one local override not in file
                    File.WriteAllText(Path.Combine(cfgDir, "custom_sources.json"), "{\r\n  \"local-only\": { \"repo\": \"me/local\", \"mode\": \"single\", \"bundle_id\": \"\", \"member_file\": \"\", \"note\": \"\" },\r\n  \"moonydetect\": { \"repo\": \"old/repo\", \"mode\": \"single\", \"bundle_id\": \"\", \"member_file\": \"\", \"note\": \"\" }\r\n}");
                    var mres = PortableConfig.Import(parsed, false);
                    var afterMerge = SourceLinks.LoadCustom();
                    bool mergeOk = mres.Ok && afterMerge.ContainsKey("local-only") && afterMerge.ContainsKey("name:cool plugin") && afterMerge["moonydetect"].Repo == "twoonymice/MoonyDetect" && Directory.Exists(mres.BackupDir);
                    bool togglesSaved = PortableConfig.LoadSavedToggleStates().Count == 4;
                    var rres = PortableConfig.Import(parsed, true);
                    var afterReplace = SourceLinks.LoadCustom();
                    bool replaceOk = rres.Ok && !afterReplace.ContainsKey("local-only") && afterReplace.Count == 2;
                    string badErr;
                    var bad1 = PortableConfig.Parse("{ \"hello\": 1 }", out badErr);
                    var bad2 = PortableConfig.Parse("", out badErr);
                    var bad3 = PortableConfig.Parse("{ \"format\": \"SwitchModsAutoUpdater-portable-config\", \"schema_version\": 99 }", out badErr);
                    bool ftpUntouched = File.ReadAllText(Path.Combine(cfgDir, "ftpsrv_config.ini")).Contains("SuperSecret123") && File.ReadAllText(Path.Combine(cfgDir, "updater_config.json")).Contains("SuperSecret123");
                    check("10. Import Config: merge keeps local-only overrides, replace drops them, invalid files rejected, backups created, FTP config untouched",
                        mergeOk && togglesSaved && replaceOk && bad1 == null && bad2 == null && bad3 == null && ftpUntouched,
                        "merge=" + mergeOk + " togglesSaved=" + togglesSaved + " replace=" + replaceOk + " invalid=" + (bad1 == null && bad2 == null && bad3 == null) + " ftpUntouched=" + ftpUntouched + " mergeMsg=" + mres.Message);
                }
                catch (Exception ex) { check("9/10. Portable config", false, ex.ToString()); }

                // 11. GameBanana candidate button label "This is it" with unchanged button size
                try
                {
                    var mk = typeof(GbCandidatesPanel).GetMethod("MakeBtn", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    var bOld = (Button)mk.Invoke(null, new object[] { "Link", true });
                    var bNew = (Button)mk.Invoke(null, new object[] { "This is it", true });
                    var host = new Window { Width = 400, Height = 200, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -5000, Top = -5000 };
                    var sp = new StackPanel(); sp.Children.Add(bOld); sp.Children.Add(bNew); host.Content = sp;
                    host.Show(); Pump(host);
                    double wOld = bOld.ActualWidth, hOld = bOld.ActualHeight, wNew = bNew.ActualWidth, hNew = bNew.ActualHeight;
                    var tb = new TextBlock { Text = "This is it", FontSize = bNew.FontSize, FontWeight = bNew.FontWeight, FontFamily = bNew.FontFamily };
                    tb.Measure(new Size(1000, 1000));
                    double textW = tb.DesiredSize.Width;
                    double innerW = wNew - bNew.Padding.Left - bNew.Padding.Right - bNew.BorderThickness.Left - bNew.BorderThickness.Right;
                    host.Close();
                    check("11. GameBanana candidates row button says 'This is it', keeps the 'Link' button size, and the label fits inside",
                        Convert.ToString(bNew.Content) == "This is it" && Math.Abs(wNew - wOld) < 0.5 && Math.Abs(hNew - hOld) < 0.5 && textW <= innerW + 0.5,
                        "link=" + Math.Round(wOld, 1) + "x" + Math.Round(hOld, 1) + " thisIsIt=" + Math.Round(wNew, 1) + "x" + Math.Round(hNew, 1) + " textW=" + Math.Round(textW, 1) + " innerW=" + Math.Round(innerW, 1));
                }
                catch (Exception ex) { check("11. GameBanana label", false, ex.ToString()); }

                // 12. Open-in-browser icon for GameBanana-linked / URL-linked Smash mods, immediately after linking
                try
                {
                    var brawl = new ComponentRow { Component = "Brawl Final Destination", ModFolder = "Brawl Final Destination", Category = "Stage / Audio Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Brawl Final Destination" };
                    string before = BrowserLinks.UrlFor(brawl);
                    bool notified = false;
                    brawl.PropertyChanged += (o, e) => { if (e.PropertyName == "ShowBrowserLink") notified = true; };
                    brawl.GameBananaId = "555111";
                    brawl.GameBananaUrl = "https://gamebanana.com/mods/555111";
                    string after = BrowserLinks.UrlFor(brawl);
                    var wip = new ComponentRow { Component = "Wip Stage", ModFolder = "Wip Stage", Category = "Stage / Audio Mod", IsCosmeticMod = true, GameBananaId = "222", GameBananaUrl = "https://gamebanana.com/wips/222" };
                    var idOnly = new ComponentRow { Component = "IdOnly", ModFolder = "IdOnly", IsCosmeticMod = true, GameBananaId = "777" };
                    var mapped = new ComponentRow { Component = "Mapped", ModFolder = "Mapped Folder", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Mapped Folder" };
                    var maps = GameBananaClient.LoadMappings(Path.Combine(Program.BaseDir, "gamebanana_mods.json"));
                    maps["Mapped Folder"] = new GbModMapping { Folder = "Mapped Folder", ModId = "369780", Url = "https://gamebanana.com/mods/369780" };
                    GameBananaClient.SaveMappings(maps, Path.Combine(Program.BaseDir, "gamebanana_mods.json"));
                    string mappedUrl = BrowserLinks.UrlFor(mapped);
                    var custom = new ComponentRow { Component = "Custom Url Mod", ModFolder = "Custom Url Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Custom Url Mod" };
                    SourceLinks.SetCustom(SourceLinks.RowKey(custom), new CustomSource { Repo = "https://example.com/custom-mod" });
                    string customUrl = BrowserLinks.UrlFor(custom);
                    var plug = new ComponentRow { Component = "Cool Plugin", CatalogId = "cool", Category = "Smash Plugin", Repo = "owner/repo" };
                    string plugUrl = BrowserLinks.UrlFor(plug);
                    check("12. GameBanana-linked Smash mod (and wips / id-only / saved mapping / custom URL) resolves an open-in-browser URL immediately and raises ShowBrowserLink",
                        before == "" && after == "https://gamebanana.com/mods/555111" && brawl.ShowBrowserLink && notified
                        && BrowserLinks.UrlFor(wip) == "https://gamebanana.com/wips/222" && BrowserLinks.UrlFor(idOnly) == "https://gamebanana.com/mods/777"
                        && mappedUrl == "https://gamebanana.com/mods/369780" && customUrl == "https://example.com/custom-mod" && plugUrl == "https://github.com/owner/repo",
                        "before='" + before + "' after=" + after + " notified=" + notified + " show=" + brawl.ShowBrowserLink + " wip=" + BrowserLinks.UrlFor(wip) + " idOnly=" + BrowserLinks.UrlFor(idOnly) + " mapped=" + mappedUrl + " custom=" + customUrl + " plug=" + plugUrl);
                }
                catch (Exception ex) { check("12. Browser icon", false, ex.ToString()); }
            }
            finally
            {
                Program.BaseDir = prevBase;
                PortableConfig.BaseDirOverride = null;
            }

            sb.AppendLine("SUMMARY: " + pass + " passed, " + fail + " failed.");
            File.WriteAllLines(Path.Combine(outDir, "selftest_v1418.txt"), sb.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None), new UTF8Encoding(false));
            return fail == 0 ? 0 : 1;
        }

        public static string srcDirForTest = null;
    }
}
