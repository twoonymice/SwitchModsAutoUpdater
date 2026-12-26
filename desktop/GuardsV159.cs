// v1.5.9: sleep/close guards, SD pre-flight checks (exFAT / low free space), opt-in auto-inject on RCM, Fix SD Archive Bits.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class SleepGuardV159
    {
        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint esFlags);
        const uint ES_CONTINUOUS = 0x80000000;
        const uint ES_SYSTEM_REQUIRED = 0x00000001;
        public static Action<uint> HookForTest;
        public static bool Active { get; private set; }
        public static uint LastFlagsForTest { get; private set; }

        static void Call(uint flags)
        {
            LastFlagsForTest = flags;
            try { if (HookForTest != null) HookForTest(flags); else SetThreadExecutionState(flags); } catch { }
        }

        public static void Set(bool active)
        {
            if (active == Active) return;
            Active = active;
            Call(active ? (ES_CONTINUOUS | ES_SYSTEM_REQUIRED) : ES_CONTINUOUS);
        }
    }

    public class SdDriveInfoV159
    {
        public string Format = "";
        public long FreeBytes = -1;
        public bool Ok;
    }

    public static class SdPreflightV159
    {
        public const long BufferBytes = 64L * 1024 * 1024;
        public const long LowFreeBytes = 512L * 1024 * 1024;
        public static Func<string, SdDriveInfoV159> DriveInfoProviderForTest;
        public static Func<string, bool> ConfirmHookForTest;      // warning text -> continue?
        public static string LastWarningForTest = "";

        public static SdDriveInfoV159 Read(string root)
        {
            if (DriveInfoProviderForTest != null) return DriveInfoProviderForTest(root) ?? new SdDriveInfoV159();
            var r = new SdDriveInfoV159();
            try
            {
                var di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root)));
                if (!di.IsReady) return r;
                r.Format = di.DriveFormat ?? "";
                r.FreeBytes = di.AvailableFreeSpace;
                r.Ok = true;
            }
            catch { }
            return r;
        }

        public static long DirectorySize(string dir)
        {
            long n = 0;
            try { if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) try { n += new FileInfo(f).Length; } catch { } } catch { }
            return n;
        }

        public static List<string> Warnings(string root, long estimatedBytes)
        {
            var w = new List<string>();
            if (string.IsNullOrEmpty(root)) return w;
            var info = Read(root);
            if (!info.Ok) return w;
            if (string.Equals(info.Format, "exFAT", StringComparison.OrdinalIgnoreCase))
                w.Add("⚠ This SD card (" + root + ") is formatted as exFAT. exFAT on Nintendo Switch is prone to SD card corruption — FAT32 is strongly recommended.");
            if (info.FreeBytes >= 0)
            {
                long need = Math.Max(0, estimatedBytes) + BufferBytes;
                if (info.FreeBytes < need || info.FreeBytes < LowFreeBytes)
                    w.Add("⚠ Low free space on " + root + ": " + Mb(info.FreeBytes) + " free" + (estimatedBytes > 0 ? ", about " + Mb(need) + " needed (transfer + 64 MB buffer)" : "") + ". Writing may fail or leave files incomplete.");
            }
            return w;
        }

        static string Mb(long b) { return (b / 1024.0 / 1024.0).ToString("0.#") + " MB"; }

        // Returns true to continue writing. estimatedBytes may be 0 when unknown (then the 512 MB rule applies).
        public static bool ConfirmIfNeeded(Window owner, string root, long estimatedBytes, string action)
        {
            var w = Warnings(root, estimatedBytes);
            LastWarningForTest = string.Join("\n", w.ToArray());
            if (w.Count == 0) return true;
            string msg = string.Join("\n\n", w.ToArray()) + "\n\nContinue with " + action + " anyway?";
            if (ConfirmHookForTest != null) return ConfirmHookForTest(msg);
            try { return MessageBox.Show(owner, msg, "SD Card Check", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes; }
            catch { return MessageBox.Show(msg, "SD Card Check", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes; }
        }
    }

    public static class AutoInjectSettingV159
    {
        public static string OverridePathForTest;
        public static string FilePath { get { return System.IO.Path.Combine(Program.BaseDir ?? ".", "auto_inject_rcm.json"); } }
        static string StorePath { get { return OverridePathForTest ?? FilePath; } }
        public static bool Load()
        {
            try
            {
                if (!File.Exists(StorePath)) return false;
                var m = Regex.Match(File.ReadAllText(StorePath), "\"enabled\"\\s*:\\s*(true|false)");
                return m.Success && m.Groups[1].Value == "true";
            }
            catch { return false; }
        }
        public static void Save(bool enabled)
        {
            Write(enabled, LoadMode(), LoadCustomPath());
        }

        // v1.6.2: auto-inject payload choice: "usb_tools" (default), "hekate" or "custom".
        static void Write(bool enabled, string mode, string custom)
        {
            try
            {
                string c = (custom ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
                File.WriteAllText(StorePath, "{\n  \"enabled\": " + (enabled ? "true" : "false") + ",\n  \"payload_mode\": \"" + (mode ?? "usb_tools") + "\",\n  \"custom_bin\": \"" + c + "\"\n}\n", new UTF8Encoding(false));
            }
            catch { }
        }
        public static string LoadMode()
        {
            try
            {
                if (!File.Exists(StorePath)) return "usb_tools";
                var m = Regex.Match(File.ReadAllText(StorePath), "\"payload_mode\"\\s*:\\s*\"([a-z_]+)\"");
                string v = m.Success ? m.Groups[1].Value : "usb_tools";
                return v == "hekate" || v == "custom" ? v : "usb_tools";
            }
            catch { return "usb_tools"; }
        }
        public static string LoadCustomPath()
        {
            try
            {
                if (!File.Exists(StorePath)) return "";
                var m = Regex.Match(File.ReadAllText(StorePath), "\"custom_bin\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"") : "";
            }
            catch { return ""; }
        }
        public static void SavePayload(string mode, string custom)
        {
            Write(Load(), mode, custom);
        }
    }

    public class ArchiveFixResultV159
    {
        public int Repaired;
        public int Scanned;
        public List<string> Errors = new List<string>();
        public string Message
        {
            get { return Repaired == 0 ? "All archive bits already clean" : "Fixed archive bits on " + Repaired + " file(s)/folder(s)"; }
        }
    }

    public static class ArchiveBitFixerV159
    {
        public static readonly string[] Folders = { "atmosphere", "bootloader", "switch", "ultimate", "config", "sept" };

        static void Fix(string path, ArchiveFixResultV159 r)
        {
            try
            {
                var a = File.GetAttributes(path);
                r.Scanned++;
                if ((a & FileAttributes.Archive) != 0)
                {
                    File.SetAttributes(path, a & ~FileAttributes.Archive);
                    r.Repaired++;
                }
            }
            catch (Exception ex) { r.Errors.Add(path + ": " + ex.Message); }
        }

        static void Walk(string dir, ArchiveFixResultV159 r)
        {
            Fix(dir, r);
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(dir); } catch (Exception ex) { r.Errors.Add(dir + ": " + ex.Message); return; }
            foreach (var e in entries)
            {
                try
                {
                    if ((File.GetAttributes(e) & FileAttributes.Directory) != 0)
                    {
                        if ((File.GetAttributes(e) & FileAttributes.ReparsePoint) != 0) continue;   // don't follow links
                        Walk(e, r);
                    }
                    else Fix(e, r);
                }
                catch (Exception ex) { r.Errors.Add(e + ": " + ex.Message); }
            }
        }

        // Clears FileAttributes.Archive on homebrew folders and root .bin/.ini files. Never touches Nintendo\.
        public static ArchiveFixResultV159 Fix(string root)
        {
            var r = new ArchiveFixResultV159();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) { r.Errors.Add("SD card root not found: " + root); return r; }
            foreach (var f in Folders)
            {
                string d = Path.Combine(root, f);
                if (Directory.Exists(d)) Walk(d, r);
            }
            try
            {
                foreach (var file in Directory.GetFiles(root))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext == ".bin" || ext == ".ini") Fix(file, r);
                }
            }
            catch (Exception ex) { r.Errors.Add(root + ": " + ex.Message); }
            return r;
        }
    }

    public partial class MainWindow
    {
        Button fixArchiveBtnV159;
        Button rcmDongleBtnV1742;
        public Button RcmDongleButtonForTestV1742 { get { return rcmDongleBtnV1742; } }
        CheckBox autoInjectCheckV159;
        bool autoInjectEnabledV159;
        bool autoInjectReadyLatchedV159;
        public int AutoInjectTriggerCountForTestV159 { get; private set; }
        public ArchiveFixResultV159 LastArchiveFixForTestV159 { get; private set; }
        public static Func<bool> CloseConfirmHookForTestV159;    // returns true to close anyway
        public int CloseBlockedCountForTestV159 { get; private set; }
        public Button FixArchiveButtonForTestV159 { get { return fixArchiveBtnV159; } }
        public CheckBox AutoInjectCheckForTestV159 { get { return autoInjectCheckV159; } }
        public bool SleepGuardActiveForTestV159 { get { return SleepGuardV159.Active; } }

        internal bool OperationActiveV159 { get { return IsSdWriteBusyV1510; } }   // v1.5.10: write/transfer operations only

        internal void InitGuardsV159()
        {
            Closing += OnClosingGuardV159;
            Closed += (s, e) => SleepGuardV159.Set(false);
            UpdateSleepGuardV159();
        }

        internal void UpdateSleepGuardV159()
        {
            try { SleepGuardV159.Set(OperationActiveV159); } catch { }
        }

        void OnClosingGuardV159(object sender, CancelEventArgs e)
        {
            if (!OperationActiveV159) return;
            CloseBlockedCountForTestV159++;
            bool closeAnyway;
            const string msg = "An operation is still running — closing now could leave your Switch SD card half-written or corrupted. Close anyway?";
            if (CloseConfirmHookForTestV159 != null) closeAnyway = CloseConfirmHookForTestV159();
            else closeAnyway = MessageBox.Show(this, msg, "Operation still running", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
            if (!closeAnyway) { e.Cancel = true; CloseBlockedCountForTestV159 += 0; }
            else CloseBlockedCountForTestV159--;
        }

        // ---------- Fix SD Archive Bits ----------
        internal void AddFixArchiveButtonV159(Panel bar)
        {
            fixArchiveBtnV159 = MakeButton("Fix SD Archive Bits", false, (s, e) => StartFixArchiveBitsV159());
            fixArchiveBtnV159.ToolTip = "Clear the Archive attribute on homebrew folders (atmosphere, bootloader, switch, ultimate, config, sept) and root .bin/.ini files on the connected SD card. The Nintendo folder is never touched.";
            int idx = -1;
            for (int i = 0; i < bar.Children.Count; i++)
            {
                var b = bar.Children[i] as Button;
                if (b != null && Convert.ToString(b.Content) == "Backups…") { idx = i; break; }
            }
            if (idx >= 0) bar.Children.Insert(idx + 1, fixArchiveBtnV159); else bar.Children.Add(fixArchiveBtnV159);
            // v1.7.42: RCM Dongle broken out of Tools into the utility bar.
            rcmDongleBtnV1742 = MakeButton("RCM Dongle…", false, (s, e) => ShowToolWindowV1514(BuildDongleDialogV1514()));
            rcmDongleBtnV1742.ToolTip = "RCM Dongle Manager: detect your dongle, assign payload targets per slot, and update payloads.";
            int fi = bar.Children.IndexOf(fixArchiveBtnV159);
            bar.Children.Insert(fi + 1, rcmDongleBtnV1742);
            rcmDongleBtnV1742.Margin = new Thickness(rcmDongleBtnV1742.Margin.Left, rcmDongleBtnV1742.Margin.Top, rcmDongleBtnV1742.Margin.Right, ToolbarRowGapV1424);
            fixArchiveBtnV159.Margin = new Thickness(fixArchiveBtnV159.Margin.Left, fixArchiveBtnV159.Margin.Top, fixArchiveBtnV159.Margin.Right, ToolbarRowGapV1424);
            UpdateFixArchiveButtonV159();
        }

        internal void UpdateFixArchiveButtonV159()
        {
            if (fixArchiveBtnV159 == null) return;
            bool sd = connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd && !string.IsNullOrEmpty(ActiveSdRootV154());
            fixArchiveBtnV159.IsEnabled = sd && !busy && !scanLoading && !externalWriteV1435 && !ejectBusyV154;
        }

        void StartFixArchiveBitsV159()
        {
            string root = ActiveSdRootV154();
            if (string.IsNullOrEmpty(root) || busy || externalWriteV1435) return;
            // v1.6.2: background thread + progress popup + SD write-busy guard (eject button red) handled by the shared helper.
            RunFixArchiveBitsAsyncV162(this, root, "toolbar", null);
        }

        void FinishFixArchiveBitsV159(ArchiveFixResultV159 res, string root)
        {
            LastArchiveFixForTestV159 = res;
            SetBusy(false, null);
            string msg = res.Message + " on " + root + (res.Errors.Count > 0 ? " (" + res.Errors.Count + " error(s))" : "");
            AppendLog("Fix SD Archive Bits: " + msg + ". Nintendo folder skipped.");
            if (busyText != null) { busyText.Text = msg; busyText.Foreground = res.Errors.Count > 0 ? Amber : Green; }
            UpdateFixArchiveButtonV159();
        }

        public ArchiveFixResultV159 FixArchiveBitsSyncForTestV159(string root)
        {
            var res = ArchiveBitFixerV159.Fix(root);
            LastArchiveFixForTestV159 = res;
            return res;
        }

        // ---------- Auto-inject when RCM is detected ----------
        internal void AddAutoInjectCheckV159(Grid grid)
        {
            autoInjectEnabledV159 = AutoInjectSettingV159.Load();
            HookAutoInjectSyncV165();   // v1.6.5: stay in sync with the Settings dialog
            autoInjectCheckV159 = new CheckBox
            {
                Content = "Auto-inject when RCM is detected",
                IsChecked = autoInjectEnabledV159,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xEA, 0xF2)),
                FontSize = 12.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = "When enabled, the configured auto-inject payload (Hekate USB Tools by default, same as Inject Hekate USB SD Tool) is sent once each time a Switch freshly enters RCM with libusbK ready."
            };
            autoInjectCheckV159.Checked += (s, e) => { autoInjectEnabledV159 = true; AutoInjectSettingV159.Save(true); if (!autoInjectSyncingV165) AutoInjectSyncV165.Raise(); };   // v1.6.5
            autoInjectCheckV159.Unchecked += (s, e) => { autoInjectEnabledV159 = false; AutoInjectSettingV159.Save(false); if (!autoInjectSyncingV165) AutoInjectSyncV165.Raise(); };   // v1.6.5
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // v1.6.2: checkbox + configured auto-inject payload name + "Choose Payload…" picker on one row (v1.6.4: "Choose Auto-Inject Payload…").
            var rowV162 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            autoInjectCheckV159.Margin = new Thickness(0);
            autoInjectCheckV159.VerticalAlignment = VerticalAlignment.Center;
            rowV162.Children.Add(autoInjectCheckV159);
            autoInjectPayloadLabelV162 = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0), Tag = "AutoInjectPayloadLabelV162" };
            rowV162.Children.Add(autoInjectPayloadLabelV162);
            autoInjectChooseBtnV162 = new Button { Content = "Choose Auto-Inject Payload\u2026", FontSize = 12, Padding = new Thickness(8, 2, 8, 2), Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Tag = "AutoInjectChoosePayloadV162", ToolTip = "Pick which payload is auto-injected when RCM is detected: Hekate USB Tools, Hekate (Standard) or a custom .bin." };
            autoInjectChooseBtnV162.Click += (s, e) => ShowAutoInjectPayloadMenuV162();
            rowV162.Children.Add(autoInjectChooseBtnV162);
            Grid.SetRow(rowV162, grid.RowDefinitions.Count - 1);
            Grid.SetColumn(rowV162, 0);
            Grid.SetColumnSpan(rowV162, 2);
            grid.Children.Add(rowV162);
            RefreshAutoInjectPayloadLabelV162();
        }

        // Edge-triggered: fires only on a fresh transition into RCM + libusbK ready; re-arms when the Switch leaves RCM.
        internal void EvaluateAutoInjectV159(RcmDeviceInfo dev)
        {
            bool ready = dev != null && RcmDriverStates.IsReady(dev.Driver);
            if (!ready) { autoInjectReadyLatchedV159 = false; return; }
            if (autoInjectReadyLatchedV159) return;
            autoInjectReadyLatchedV159 = true;
            if (!autoInjectEnabledV159 || emptyRcmQuickBusyV158) return;
            try { if (ModalDialogOpenV157()) return; } catch { }
            if (emptyRcmQuickBtnV158 == null || !emptyRcmQuickBtnV158.IsEnabled) return;
            AutoInjectTriggerCountForTestV159++;
            StartAutoInjectV162();   // v1.6.2: inject the configured auto-inject payload
        }
    }
}

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Border exfatBannerV159;
        TextBlock exfatBannerTextV159;
        string exfatCheckedRootV159 = "";
        public Border ExfatBannerForTestV159 { get { return exfatBannerV159; } }
        public string ExfatBannerTextForTestV159 { get { return exfatBannerTextV159 != null ? exfatBannerTextV159.Text : ""; } }

        internal void InitExfatBannerV159()
        {
            if (connectBanner == null) return;
            var parent = connectBanner.Parent as Panel;
            if (parent == null) return;
            exfatBannerTextV159 = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D)) };
            exfatBannerV159 = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x24, 0x18)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0x82, 0x2E)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Collapsed,
                Child = exfatBannerTextV159
            };
            DockPanel.SetDock(exfatBannerV159, Dock.Top);
            int i = parent.Children.IndexOf(connectBanner);
            parent.Children.Insert(i + 1, exfatBannerV159);
        }

        // Called whenever the connection state UI is applied; checks the SD format once per connected root.
        internal void UpdateExfatBannerV159()
        {
            if (exfatBannerV159 == null) return;
            try
            {
                bool sd = connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd;
                string root = sd ? ActiveSdRootV154() : "";
                if (string.IsNullOrEmpty(root)) { exfatCheckedRootV159 = ""; exfatBannerV159.Visibility = Visibility.Collapsed; return; }
                if (root == exfatCheckedRootV159) return;
                exfatCheckedRootV159 = root;
                var info = SdPreflightV159.Read(root);
                bool exfat = info.Ok && string.Equals(info.Format, "exFAT", StringComparison.OrdinalIgnoreCase);
                exfatBannerTextV159.Text = "\u26a0 SD card " + root + " is formatted as exFAT. exFAT on Nintendo Switch is prone to SD card corruption — FAT32 is strongly recommended.";
                exfatBannerV159.Visibility = exfat ? Visibility.Visible : Visibility.Collapsed;
            }
            catch { }
        }

        public void ResetExfatCheckForTestV159() { exfatCheckedRootV159 = ""; UpdateExfatBannerV159(); }
    }
}

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        // v1.5.10: connection-dependent Smash/Switch toolbar controls are grayed out while no Switch (Wi-Fi FTP or SD) is connected.
        internal bool SwitchConnectedV1510 { get { return connCoreV1438 != null && connCoreV1438.State != ConnKindV1438.Offline; } }

        bool offlineDisabledV1510;
        internal void UpdateOfflineDisabledControlsV1510()
        {
            try
            {
                bool online = SwitchConnectedV1510 && !isSwitchDisconnectedV152;
                bool freeV1510 = !busy && !scanLoading && !externalWriteV1435;
                foreach (var b in new[] { scanBtn, newWorkspaceBtnV1429, pushLocalPluginBtn, installFromFileSmashBtnV1428, installFromFileSwitchBtnV1428, installModFromLinkBtn, installFromLinkSwitchBtn, checkConflictsBtn })
                {
                    if (b == null) continue;
                    if (!online) b.IsEnabled = false;
                    else if (offlineDisabledV1510 && freeV1510) b.IsEnabled = true;
                }
                // v1.7.49: Open SD Card enabled when Switch detected OR any removable drive present (picker); gray only when neither.
                if (openSdCardBtn != null && freeV1510)
                {
                    bool canOpen = online || SdFormatDialogV1742.RemovableDrivesV1749().Count > 0;
                    openSdCardBtn.IsEnabled = canOpen;
                    openSdCardBtn.Opacity = canOpen ? 1.0 : 0.45;
                }
                offlineDisabledV1510 = !online;
                if (arcProfileBoxV1420 != null)
                {
                    arcProfileBoxV1420.IsEnabled = online;
                    arcProfileBoxV1420.Opacity = online ? 1.0 : 0.45;
                }
                if (arcProfileLabelV1420 != null) arcProfileLabelV1420.Opacity = online ? 1.0 : 0.45;
            }
            catch { }
        }

        public Button ScanButtonForTestV1510 { get { return scanBtn; } }
        public Button NewWorkspaceButtonForTestV1510 { get { return newWorkspaceBtnV1429; } }
        public Button PushLocalPluginButtonForTestV1510 { get { return pushLocalPluginBtn; } }
        public Button[] InstallButtonsForTestV1510 { get { return new[] { installFromFileSmashBtnV1428, installFromFileSwitchBtnV1428, installModFromLinkBtn, installFromLinkSwitchBtn }; } }
        public Button CheckConflictsButtonForTestV1510 { get { return checkConflictsBtn; } }
        public ComboBox ArcProfileBoxForTestV1510 { get { return arcProfileBoxV1420; } }
    }
}

namespace SwitchAutoUpdater
{
    // v1.5.11: Live-FTP core system push guard.
    public enum LiveFtpGuardKindV1511 { Allow, WarnCore, BlockFtpsrv }

    public static class LiveFtpGuardV1511
    {
        public const string SdRoute = "Hekate → Tools → USB Tools → SD Card (or a PC SD card reader)";

        public static bool IsFtpsrv(string catalogId, string name)
        {
            string id = (catalogId ?? "").ToLowerInvariant(), n = (name ?? "").ToLowerInvariant();
            return id == "ftpsrv" || n.Contains("ftpsrv");
        }

        public static bool IsCoreSystem(string category, string catalogId, string name)
        {
            string c = (category ?? "").Trim().ToLowerInvariant();
            string id = (catalogId ?? "").ToLowerInvariant(), n = (name ?? "").ToLowerInvariant();
            if (c == "cfw" || c == "sysmodule" || c == "sysmodules" || c == "patches") return true;
            if (id == "atmosphere" || id == "hekate" || id == "sys-patch" || id == "sigpatches") return true;
            return n.Contains("atmosphère") || n.Contains("atmosphere") || n.Contains("hekate") || n.Contains("sys-patch") || n.Contains("sigpatch");
        }

        public static LiveFtpGuardKindV1511 Classify(bool isLiveFtp, string category, string catalogId, string name)
        {
            if (!isLiveFtp) return LiveFtpGuardKindV1511.Allow;
            if (IsFtpsrv(catalogId, name)) return LiveFtpGuardKindV1511.BlockFtpsrv;
            if (IsCoreSystem(category, catalogId, name)) return LiveFtpGuardKindV1511.WarnCore;
            return LiveFtpGuardKindV1511.Allow;
        }

        public static bool IsLiveFtpTarget(IPushTarget t) { return t is FtpPushTarget; }

        public static string BlockMessage(IEnumerable<string> blocked)
        {
            return "ftpsrv cannot be updated over live Wi-Fi FTP, because that would overwrite the FTP server that is running the transfer.\n\nBlocked: " + string.Join(", ", blocked.ToArray())
                + "\n\nPlease connect the SD card via " + SdRoute + " and push ftpsrv again.";
        }

        public static string WarnMessage(IEnumerable<string> core, bool anyRemoved)
        {
            return "You are about to push core system files over live Wi-Fi FTP:\n\n  • " + string.Join("\n  • ", core.ToArray())
                + "\n\nOverwriting live system files (Atmosphère, Hekate, sys-patch, sysmodules) over Wi-Fi can leave the Switch unbootable if the transfer drops mid-write."
                + "\n\nThe safe route is to connect the SD card via " + SdRoute + "."
                + (anyRemoved ? "\n\nftpsrv was removed from this push because it can never be updated over live Wi-Fi FTP." : "")
                + "\n\nCancel and use the SD card instead?";
        }

        // Shows the confirmation with "Cancel / Use SD Card Instead" as the default. Returns true only for "Push over Wi-Fi Anyway".
        public static bool ConfirmCoreOverWifi(Window owner, IEnumerable<string> core, bool anyRemoved)
        {
            var w = new Window
            {
                Title = "Core system push over Wi-Fi FTP", Width = 560, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize, Background = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B))
            };
            if (owner != null && owner.IsVisible) w.Owner = owner;
            var sp = new StackPanel { Margin = new Thickness(18) };
            sp.Children.Add(new TextBlock { Text = WarnMessage(core, anyRemoved), Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, FontSize = 13 });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var anyway = new Button { Content = "Push over Wi-Fi Anyway", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0), IsDefault = false };
            var cancel = new Button { Content = "Cancel / Use SD Card Instead", Padding = new Thickness(12, 5, 12, 5), IsDefault = true, IsCancel = true };
            bool ok = false;
            anyway.Click += (s, e) => { ok = true; w.Close(); };
            cancel.Click += (s, e) => { ok = false; w.Close(); };
            row.Children.Add(anyway); row.Children.Add(cancel);
            sp.Children.Add(row);
            w.Content = sp;
            w.Loaded += (s, e) => cancel.Focus();
            w.ShowDialog();
            return ok;
        }

        // Filters a Push dialog selection. Returns the items allowed to proceed, or null if the push is cancelled.
        public static List<PushItem> FilterPushSelection(Window owner, IPushTarget target, List<PushItem> sel, Action<string> log)
        {
            if (!IsLiveFtpTarget(target) || sel == null) return sel;
            var blocked = sel.Where(x => Classify(true, x.Category, x.CatalogId, x.Name) == LiveFtpGuardKindV1511.BlockFtpsrv).ToList();
            var keep = sel.Where(x => !blocked.Contains(x)).ToList();
            var core = keep.Where(x => Classify(true, x.Category, x.CatalogId, x.Name) == LiveFtpGuardKindV1511.WarnCore).ToList();
            if (blocked.Count > 0)
            {
                if (log != null) log("Live-FTP guard: blocked " + string.Join(", ", blocked.Select(x => x.Name).ToArray()) + " over Wi-Fi FTP — use " + SdRoute + ".");
                if (keep.Count == 0 || core.Count == 0)
                    MessageBox.Show(owner, BlockMessage(blocked.Select(x => x.Name)) + (keep.Count > 0 ? "\n\nThe other selected item(s) will still be pushed." : ""), "ftpsrv blocked over Wi-Fi FTP", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            if (keep.Count == 0) return null;
            if (core.Count > 0)
            {
                if (!ConfirmCoreOverWifi(owner, core.Select(x => x.Name + "  (" + x.Category + ")"), blocked.Count > 0))
                {
                    if (log != null) log("Live-FTP guard: core system push over Wi-Fi FTP cancelled — use " + SdRoute + ". Nothing written.");
                    return null;
                }
                if (log != null) log("Live-FTP guard: user chose to push core system files over Wi-Fi FTP anyway.");
            }
            return keep;
        }
    }
}
