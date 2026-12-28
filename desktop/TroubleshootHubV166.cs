// v1.6.6: Unified Troubleshoot Hub & Global Safe Boot / Disable All Mods (with exact JSON snapshot & Instant Restore).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed class GlobalModSnapshotV166
    {
        public string CreatedAt = "";
        public string SdRoot = "";
        public string Scope = "global"; // "global", "smash", "sysmodules"
        public List<string> DisabledPlugins = new List<string>();     // filenames moved from skyline/plugins -> temporarily disabled
        public List<string> DisabledCosmetics = new List<string>();   // folder names moved from ultimate/mods -> ultimate/disabled_mods
        public List<string> DisabledSysmodules = new List<string>();  // TIDs whose boot2.flag was renamed to boot2.flag.disabled
        public string ArcPresetRelPath = "";
        public string ArcPresetBackupBase64 = "";
    }

    public static class GlobalModSafeBootV166
    {
        public static string OverrideSnapshotPathForTest;

        // Essential sysmodules preserved by default (ftpsrv, sys-patch, nx-ovlloader)
        public static readonly HashSet<string> EssentialSysmodules = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "420000000000011B", // ftpsrv
            "420000000000000B", // sys-patch
            "420000000007E51A"  // nx-ovlloader
        };

        public static string SnapshotPath()
        {
            return OverrideSnapshotPathForTest ?? Path.Combine(Program.BaseDir ?? ".", "global_mod_restore_v166.json");
        }

        public static bool HasSnapshot() { return File.Exists(SnapshotPath()); }

        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }

        static string ListJson(List<string> items)
        {
            return "[" + string.Join(", ", (items ?? new List<string>()).Select(x => "\"" + Esc(x) + "\"").ToArray()) + "]";
        }

        static List<string> ParseList(string json, string key)
        {
            var res = new List<string>();
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (!m.Success) return res;
            foreach (Match q in Regex.Matches(m.Groups[1].Value, "\"((?:[^\"\\\\]|\\\\.)*)\""))
                res.Add(Regex.Unescape(q.Groups[1].Value));
            return res;
        }

        static string ParseString(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
        }

        public static GlobalModSnapshotV166 LoadSnapshot()
        {
            try
            {
                string p = SnapshotPath();
                if (!File.Exists(p)) return null;
                string txt = File.ReadAllText(p, Encoding.UTF8);
                return new GlobalModSnapshotV166
                {
                    CreatedAt = ParseString(txt, "created_at"),
                    SdRoot = ParseString(txt, "sd_root"),
                    Scope = ParseString(txt, "scope"),
                    DisabledPlugins = ParseList(txt, "disabled_plugins"),
                    DisabledCosmetics = ParseList(txt, "disabled_cosmetics"),
                    DisabledSysmodules = ParseList(txt, "disabled_sysmodules"),
                    ArcPresetRelPath = ParseString(txt, "arc_preset_rel"),
                    ArcPresetBackupBase64 = ParseString(txt, "arc_preset_b64")
                };
            }
            catch { return null; }
        }

        public static void SaveSnapshot(GlobalModSnapshotV166 snap)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"created_at\": \"" + Esc(snap.CreatedAt) + "\",");
            sb.AppendLine("  \"sd_root\": \"" + Esc(snap.SdRoot) + "\",");
            sb.AppendLine("  \"scope\": \"" + Esc(snap.Scope) + "\",");
            sb.AppendLine("  \"disabled_plugins\": " + ListJson(snap.DisabledPlugins) + ",");
            sb.AppendLine("  \"disabled_cosmetics\": " + ListJson(snap.DisabledCosmetics) + ",");
            sb.AppendLine("  \"disabled_sysmodules\": " + ListJson(snap.DisabledSysmodules) + ",");
            sb.AppendLine("  \"arc_preset_rel\": \"" + Esc(snap.ArcPresetRelPath) + "\",");
            sb.AppendLine("  \"arc_preset_b64\": \"" + Esc(snap.ArcPresetBackupBase64) + "\"");
            sb.AppendLine("}");
            FsSafeV1514.AtomicWriteText(SnapshotPath(), sb.ToString());
        }

        public static string DisableAll(string root, bool disableSmash, bool disableSysmodules, bool preserveEssentials = true)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return "Connect the Switch SD card first.";
            if (HasSnapshot()) return "A Safe Boot restore snapshot already exists. Click 'Restore Previous Mod State' before disabling again.";

            var snap = new GlobalModSnapshotV166
            {
                CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                SdRoot = root,
                Scope = (disableSmash && disableSysmodules) ? "global" : (disableSmash ? "smash" : "sysmodules")
            };

            if (disableSmash)
            {
                // 1. Smash Skyline plugins
                string plugDir = Path.Combine(root, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins");
                if (Directory.Exists(plugDir))
                {
                    string disPlug = Path.Combine(plugDir, DisableToggle.PluginDisabledDirName);
                    foreach (var nro in Directory.GetFiles(plugDir, "*.nro", SearchOption.TopDirectoryOnly))
                    {
                        string fn = Path.GetFileName(nro);
                        Directory.CreateDirectory(disPlug);
                        string dst = Path.Combine(disPlug, fn);
                        if (File.Exists(dst)) File.Delete(dst);
                        File.Move(nro, dst);
                        snap.DisabledPlugins.Add(fn);
                    }
                }
                // 2. ARCropolis cosmetic mods (ultimate/mods -> ultimate/disabled_mods)
                string modsDir = Path.Combine(root, "ultimate", "mods");
                if (Directory.Exists(modsDir))
                {
                    string disMods = Path.Combine(root, "ultimate", "disabled_mods");
                    foreach (var d in Directory.GetDirectories(modsDir))
                    {
                        string name = Path.GetFileName(d);
                        if (string.IsNullOrEmpty(name) || name.StartsWith(".")) continue;
                        Directory.CreateDirectory(disMods);
                        string dst = Path.Combine(disMods, name);
                        if (!Directory.Exists(dst))
                        {
                            Directory.Move(d, dst);
                            snap.DisabledCosmetics.Add(name);
                        }
                    }
                }
            }

            if (disableSysmodules)
            {
                string contents = Path.Combine(root, "atmosphere", "contents");
                if (Directory.Exists(contents))
                {
                    foreach (var tidDir in Directory.GetDirectories(contents))
                    {
                        string tid = Path.GetFileName(tidDir);
                        if (string.IsNullOrEmpty(tid) || tid.Length != 16) continue;
                        if (preserveEssentials && EssentialSysmodules.Contains(tid)) continue;
                        string boot2 = Path.Combine(tidDir, "flags", "boot2.flag");
                        if (!File.Exists(boot2)) continue;
                        string dst = boot2 + ".disabled";
                        if (File.Exists(dst)) File.Delete(dst);
                        File.Move(boot2, dst);
                        snap.DisabledSysmodules.Add(tid);
                    }
                }
            }

            int total = snap.DisabledPlugins.Count + snap.DisabledCosmetics.Count + snap.DisabledSysmodules.Count;
            if (total == 0) return "Nothing active to disable (already in clean state or only essential sysmodules present).";
            SaveSnapshot(snap);
            return string.Format("Safe Boot active: disabled {0} plugin(s), {1} Smash mod(s), and {2} sysmodule(s). Restore snapshot saved.",
                snap.DisabledPlugins.Count, snap.DisabledCosmetics.Count, snap.DisabledSysmodules.Count);
        }

        public static string Restore(string root)
        {
            var snap = LoadSnapshot();
            if (snap == null) return "No saved Safe Boot restore snapshot found.";
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) root = snap.SdRoot;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return "Connect the Switch SD card to restore the previous mod state.";

            int rPlug = 0, rCos = 0, rSys = 0;

            string plugDir = Path.Combine(root, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins");
            string disPlug = Path.Combine(plugDir, DisableToggle.PluginDisabledDirName);
            foreach (var fn in snap.DisabledPlugins)
            {
                string src = Path.Combine(disPlug, fn);
                string dst = Path.Combine(plugDir, fn);
                if (File.Exists(src) && !File.Exists(dst))
                {
                    Directory.CreateDirectory(plugDir);
                    File.Move(src, dst);
                    rPlug++;
                }
            }

            string modsDir = Path.Combine(root, "ultimate", "mods");
            string disMods = Path.Combine(root, "ultimate", "disabled_mods");
            foreach (var name in snap.DisabledCosmetics)
            {
                string src = Path.Combine(disMods, name);
                string dst = Path.Combine(modsDir, name);
                if (Directory.Exists(src) && !Directory.Exists(dst))
                {
                    Directory.CreateDirectory(modsDir);
                    Directory.Move(src, dst);
                    rCos++;
                }
            }

            foreach (var tid in snap.DisabledSysmodules)
            {
                string src = Path.Combine(root, "atmosphere", "contents", tid, "flags", "boot2.flag.disabled");
                string dst = Path.Combine(root, "atmosphere", "contents", tid, "flags", "boot2.flag");
                if (File.Exists(src) && !File.Exists(dst))
                {
                    File.Move(src, dst);
                    rSys++;
                }
            }

            try { File.Delete(SnapshotPath()); } catch { }
            return string.Format("✓ Restored previous mod state: {0} plugin(s), {1} Smash mod(s), {2} sysmodule(s).", rPlug, rCos, rSys);
        }
    }

    public partial class MainWindow
    {
        public Window LastTroubleshootHubForTestV166;

        public Window BuildTroubleshootHubDialogV166()
        {
            DockPanel body;
            var win = ToolShellV1514("Troubleshoot Hub", 880, 580, out body);
            win.Tag = "TroubleshootHubV166";
            LastTroubleshootHubForTestV166 = win;

            var status = ToolTextV1514("Pick the symptom that matches your issue, or use Global Safe Boot to isolate crashes.", 12, Brushes.LightGray);
            status.Tag = "TroubleshootStatusV166";
            DockPanel.SetDock(status, Dock.Bottom);
            body.Children.Add(status);

            var tabs = new TabControl { Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x32, 0x38, 0x48)), Tag = "TroubleshootTabsV166" };

            Func<string, ScrollViewer, TabItem> makeTab = (hdr, content) => new TabItem
            {
                Header = hdr,
                Content = content,
                Foreground = Brushes.White
            };

            string root = ToolSdRootV1514();
            bool hasSd = root.Length > 0 && Directory.Exists(root);

            // Helper for latest crash summary
            Func<string> latestCrashPreview = () =>
            {
                if (!hasSd) return "Connect Switch SD card to inspect Atmosphère crash logs.";
                try
                {
                    var reports = CrashLogDecoderV1514.Scan(root, 3);
                    if (reports.Count == 0) return "✓ No recent Atmosphère crash logs found on SD.";
                    var r = reports[0];
                    return "Latest crash: " + r.Timestamp + " — " + r.CulpritName + " [" + r.ErrorCode + "] (" + r.ErrorText + ")";
                }
                catch { return "Could not read crash logs."; }
            };

            // -------- Tab 1: Switch won't boot / Atmosphere error --------
            var sp1 = new StackPanel { Margin = new Thickness(12) };
            sp1.Children.Add(new TextBlock { Text = "Switch won't boot / Atmosphère error", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 6) });
            var crash1 = new TextBlock { Text = "Loading diagnostics…", Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            sp1.Children.Add(crash1);
            var row1 = new WrapPanel();
            row1.Children.Add(ToolBtnV1514("Open Crash Logs…", () => ShowToolWindowV1514(BuildCrashLogsDialogV1514())));
            row1.Children.Add(ToolBtnV1514("SD Health Check…", () => ShowToolWindowV1514(BuildHealthDialogV1514())));
            row1.Children.Add(ToolBtnV1514("Sysmodule RAM Budget…", () => ShowToolWindowV1514(BuildSysmoduleDialogV1514())));
            var fixArch1 = ToolBtnV1514("Fix Archive Bits", () =>
            {
                string r = ToolSdRootV1514();
                if (r.Length == 0) { status.Text = "Connect the Switch SD card first."; return; }
                RunFixArchiveBitsAsyncV162(win, r, "Troubleshoot Hub", res => { if (win.IsLoaded) status.Text = res.Message; });
            });
            fixArch1.IsEnabled = hasSd;
            row1.Children.Add(fixArch1);
            var disSysBtn = ToolBtnV1514("Disable Non-Essential Sysmodules (with Restore)", () =>
            {
                string r = ToolSdRootV1514();
                string msg = "";
                SdWriteGuardV162("Disable Non-Essential Sysmodules", () => { msg = GlobalModSafeBootV166.DisableAll(r, false, true, true); });
                status.Text = msg;
            });
            disSysBtn.IsEnabled = hasSd;
            row1.Children.Add(disSysBtn);
            sp1.Children.Add(row1);
            tabs.Items.Add(makeTab("Switch Won't Boot / Atmosphère", new ScrollViewer { Content = sp1, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }));

            // -------- Tab 2: Smash Ultimate crashes / won't launch --------
            var sp2 = new StackPanel { Margin = new Thickness(12) };
            sp2.Children.Add(new TextBlock { Text = "Smash Ultimate crashes / won't launch", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 6) });
            var crash2V167 = new TextBlock { Text = "Loading diagnostics…", Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            sp2.Children.Add(crash2V167);
                        var row2 = new WrapPanel();
            row2.Children.Add(ToolBtnV1514("Mod Conflict Detector…", () => { try { OpenConflictDetector(null); } catch (Exception ex) { status.Text = ex.Message; } }));
            row2.Children.Add(ToolBtnV1514("Mod-Crash Bisect Wizard…", () => ShowToolWindowV1514(BuildBisectDialogV160())));
            var disSmashBtn = ToolBtnV1514("Disable All Smash Mods (with Restore)", () =>
            {
                string r = ToolSdRootV1514();
                string msg = "";
                SdWriteGuardV162("Disable All Smash Mods", () => { msg = GlobalModSafeBootV166.DisableAll(r, true, false, true); });
                status.Text = msg;
            });
            disSmashBtn.IsEnabled = hasSd;
            row2.Children.Add(disSmashBtn);
            row2.Children.Add(ToolBtnV1514("Wi-Fi Safe Mode…", () => ShowToolWindowV1514(BuildWifiSafeDialogV1514())));
            sp2.Children.Add(row2);
            tabs.Items.Add(makeTab("Smash Crashes / Won't Launch", new ScrollViewer { Content = sp2, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }));

            // -------- Tab 3: Global Safe Boot / Disable All Mods (with Instant Restore) --------
            var sp3 = new StackPanel { Margin = new Thickness(12) };
            sp3.Children.Add(new TextBlock { Text = "Global Safe Boot / Disable All Mods (with Instant Restore)", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 6) });
            sp3.Children.Add(new TextBlock
            {
                Text = "Snapshots the exact current enabled/disabled state of Smash plugins, ARCropolis mods, and non-essential sysmodules to a JSON restore point, disables them in one click to isolate crashes, and lets you restore everything identically.",
                Foreground = Brushes.LightGray,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });
            var keepEssChk = new CheckBox
            {
                Content = "Preserve essential sysmodules (ftpsrv, sys-patch, nx-ovlloader)",
                IsChecked = true,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 10),
                Tag = "TroubleshootKeepEssentialsV166"
            };
            sp3.Children.Add(keepEssChk);

            var snapInfo = new TextBlock { FontSize = 12.5, Foreground = Brushes.LightGreen, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Tag = "TroubleshootSnapshotInfoV166" };
            Button disableAllBtn = null, restoreAllBtn = null;
            Action refreshSnapUi = () =>
            {
                var snap = GlobalModSafeBootV166.LoadSnapshot();
                if (snap != null)
                {
                    snapInfo.Text = string.Format("Active Safe Boot snapshot ({0}): {1} plugin(s), {2} Smash mod(s), {3} sysmodule(s) awaiting restore.",
                        snap.CreatedAt, snap.DisabledPlugins.Count, snap.DisabledCosmetics.Count, snap.DisabledSysmodules.Count);
                    snapInfo.Foreground = Brushes.Orange;
                }
                else
                {
                    snapInfo.Text = "No Safe Boot snapshot active. Click 'Disable All Mods (Safe Boot)' to snapshot & disable.";
                    snapInfo.Foreground = Brushes.LightGray;
                }
                if (disableAllBtn != null) disableAllBtn.IsEnabled = hasSd && snap == null;
                if (restoreAllBtn != null) restoreAllBtn.IsEnabled = snap != null;
            };

            var row3 = new WrapPanel();
            disableAllBtn = ToolBtnV1514("Disable All Mods (Safe Boot)", () =>
            {
                string r = ToolSdRootV1514();
                string msg = "";
                bool keepEss = keepEssChk.IsChecked == true;
                SdWriteGuardV162("Global Safe Boot Disable All", () => { msg = GlobalModSafeBootV166.DisableAll(r, true, true, keepEss); });
                status.Text = msg;
                refreshSnapUi();
            });
            disableAllBtn.Tag = "TroubleshootDisableAllBtnV166";
            disableAllBtn.Background = new SolidColorBrush(Color.FromRgb(0xB8, 0x5C, 0x2E));
            disableAllBtn.Foreground = Brushes.White;
            disableAllBtn.FontWeight = FontWeights.Bold;
            row3.Children.Add(disableAllBtn);

            restoreAllBtn = ToolBtnV1514("Restore Previous Mod State", () =>
            {
                string r = ToolSdRootV1514();
                string msg = "";
                SdWriteGuardV162("Global Safe Boot Restore", () => { msg = GlobalModSafeBootV166.Restore(r); });
                status.Text = msg;
                refreshSnapUi();
            });
            restoreAllBtn.Tag = "TroubleshootRestoreAllBtnV166";
            restoreAllBtn.Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
            restoreAllBtn.Foreground = Brushes.White;
            restoreAllBtn.FontWeight = FontWeights.Bold;
            row3.Children.Add(restoreAllBtn);

            sp3.Children.Add(snapInfo);
            sp3.Children.Add(row3);
            snapInfo.Text = "Loading diagnostics…";
            tabs.Items.Add(makeTab("Global Safe Boot (Disable All)", new ScrollViewer { Content = sp3, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }));

            // -------- Tab 4: Connection / RCM / SD Card issues --------
            var sp4 = new StackPanel { Margin = new Thickness(12) };
            sp4.Children.Add(new TextBlock { Text = "Connection / RCM / SD Card issues", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 6) });
            string connSummary = "Current connection: " + (hasSd ? "SD Card (" + root + ")" : (connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Ftp ? "Wi-Fi FTP" : connCoreV1438 != null && UsbConnectionsV210.IsUsbState(connCoreV1438.State) ? UsbConnectionsV210.Label(connCoreV1438.State) : "Disconnected"));
            string rcmSummary = "RCM / APX driver: " + (IsRcmReadyForPayloadDropV166() ? "RCM detected (libusbK ready)" : "Not in RCM or libusbK not detected");
            var diagTb = new TextBlock { Text = connSummary + "\n" + rcmSummary, Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            sp4.Children.Add(diagTb);
            var row4 = new WrapPanel();
            row4.Children.Add(ToolBtnV1514("Check RCM / libusbK Driver", () =>
            {
                try
                {
                    var dev = Program.SelfTestRunV1422 ? emptyRcmDeviceV157 : RcmDetector.Detect();
                    bool ok = dev != null && RcmDriverStates.IsReady(dev.Driver);
                    status.Text = ok ? "✓ Switch in RCM detected (libusbK ready)." : (dev != null ? "⚠ Switch in RCM detected, driver: " + dev.Driver : "No Switch in RCM detected right now.");
                }
                catch (Exception ex) { status.Text = "RCM check failed: " + ex.Message; }
            }));
            row4.Children.Add(ToolBtnV1514("How to Connect…", () => OpenConnectGuide()));
            row4.Children.Add(ToolBtnV1514("Copy Privacy-Redacted Support Report…", () => ShowToolWindowV1514(BuildSupportReportDialogV160())));
            row4.Children.Add(ToolBtnV1514("RCM Dongle…", () => ShowToolWindowV1514(BuildDongleDialogV1514())));
            sp4.Children.Add(row4);
            tabs.Items.Add(makeTab("Connection / RCM / SD Issues", new ScrollViewer { Content = sp4, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }));

            body.Children.Add(tabs);
            TabThemeV167.Apply(tabs);   // v1.6.7
            // v1.6.7: instant open - all SD/snapshot/crash-log scanning runs in the background after the window is shown.
            var loadRowV167 = new DockPanel { Tag = "TroubleshootLoadingV167", Margin = new Thickness(0, 0, 0, 6) };
            var loadBarV167 = new ProgressBar { IsIndeterminate = true, Width = 140, Height = 6, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)) };
            DockPanel.SetDock(loadBarV167, Dock.Left);
            loadRowV167.Children.Add(loadBarV167);
            loadRowV167.Children.Add(new TextBlock { Text = "Loading diagnostics…", Foreground = new SolidColorBrush(Color.FromRgb(0xD0, 0xDA, 0xE8)), VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(loadRowV167, Dock.Top);
            body.Children.Insert(0, loadRowV167);
            win.Tag = "TroubleshootHubV166:loading";
            Action startLoadV167 = () =>
            {
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    string crashText;
                    try { crashText = latestCrashPreview(); } catch { crashText = "Could not read crash logs."; }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            crash1.Text = crashText;
                            crash2V167.Text = crashText;
                            refreshSnapUi();
                            loadRowV167.Visibility = Visibility.Collapsed;
                            win.Tag = "TroubleshootHubV166:ready";
                        }
                        catch { }
                    }));
                }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
            };
            win.ContentRendered += (s2, e2) => startLoadV167();
            return win;
        }
    }
}
