// v1.4.35: smarter busy-state button enabling on both the Switch Mods and Smash Mods pages.
//  - Scanning / loading (read-only page load, Check for Updates, Scan Switch / SD): only the controls that depend on the
//    scan or would start a duplicate scan are grayed out (Check for Updates, Scan Switch / SD, Push Updates to Switch /
//    Offline Push = "Update All", Ping Switch Wi-Fi, Sync Metadata…, category Link Unlinked). Everything else stays usable:
//    Popular Mods, Install from File/Folder…, Install from Link… / Install Mod from Link…, Open SD Card, How to Connect?,
//    Payloads / TegraRcmGUI, the page switcher, Settings, Backups, Starter Essentials, Update App, etc.
//  - Mutating (an SD/FTP install, update, uninstall, push, firmware staging or restore is running): competing write actions
//    are grayed out so two writes never collide, while read-only / browsing controls stay enabled (Popular Mods, Open SD Card,
//    How to Connect?, Payloads / TegraRcmGUI, Settings, the page switcher, Cancel).
//  - Starting an install while a scan is running supersedes (cancels) the in-flight scan before the SD/FTP access begins,
//    and marks the main window as mutating until the install finishes, so a stale scan can never overwrite the result.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        bool gridHookedV1435 = false;
        bool externalWriteV1435 = false;
        bool readOnlyBusyV168 = false;   // v1.6.8: a read-only switch_updater.ps1 run (Status / Check / dry run) is in progress          // an install started from a dialog / local file while the main window itself is not "busy"
        int externalWriteDepthV1435 = 0;
        public int ScanSupersededByWriteCountForTestV1435 { get; private set; }
        public bool ExternalWriteForTestV1435 { get { return externalWriteV1435; } }

        public bool ScanningOnlyV1435 { get { return scanLoading && !externalWriteV1435; } }
        public bool MutatingBusyV1435 { get { return externalWriteV1435 || (busy && !scanLoading && !readOnlyBusyV168); } }   // v1.6.8
        // True when a NEW SD/FTP write must not start (another write is running). A running scan does not block writes.
        public bool WriteBlockedV1435 { get { return MutatingBusyV1435; } }

        static string ButtonTextV1435(Button b)
        {
            if (b == null || b.Content == null) return "";
            var s = b.Content as string;
            if (s != null) return s;
            var tb = b.Content as TextBlock;
            if (tb != null) return tb.Text ?? "";
            var p = b.Content as Panel;
            if (p != null) foreach (var c in p.Children) { var t = c as TextBlock; if (t != null) return t.Text ?? ""; }
            return b.Content.ToString();
        }

        // Read-only / browsing / informational controls: enabled in every busy state.
        bool IsAlwaysAvailableV1435(Button b)
        {
            if (b == null) return false;
            if (b == popularSmashBtn || b == popularSwitchBtn || b == openSdCardBtn || b == howToConnectBtn || b == payloadsBtn) return true;
            if (b == startUnmoddedBtn) return true;   // v1.5.0: Start from Unmodded is read-only until user confirms injection
            if (b == pageSwitchBtn || b == appUpdateBtn) return true;
            if (b == creditsBtnV1436) return true;   // v1.4.36: Credits is read-only and always available
            string t = ButtonTextV1435(b);
            return t == "Settings…" || t == "Backups…" || t == "Open C:\\SwitchModding" || t.StartsWith("How to Connect", StringComparison.Ordinal)
                || t == "Open Settings…" || t == "Starter Essentials…" || t.StartsWith("Support Me", StringComparison.Ordinal)
                || t.StartsWith("GitHub:", StringComparison.Ordinal) || t.StartsWith("Discord:", StringComparison.Ordinal);
        }

        // Scan launchers / scan-dependent actions: disabled while scanning and while mutating.
        bool IsScanDependentV1435(Button b)
        {
            if (b == null) return false;
            if (b == checkBtn || b == scanBtn || b == pushBtn || b == pushInsteadBtn || b == bundleBtnTop || b == syncMetadataBtnV1430) return true;
            return ButtonTextV1435(b) == "Ping Switch Wi-Fi";
        }

        void ApplyBusyButtonStatesV1435()
        {
            bool scanning = ScanningOnlyV1435;
            bool mutating = MutatingBusyV1435;
            foreach (var b in buttons)
            {
                if (b == null) continue;
                bool enable;
                if (!scanning && !mutating) enable = true;
                else if (IsAlwaysAvailableV1435(b)) enable = true;
                else if (scanning) enable = !IsScanDependentV1435(b);
                else enable = false;   // mutating: competing write actions
                if (b.IsEnabled != enable) b.IsEnabled = enable;
            }
            if (cancelScanBtnV1425 != null) cancelScanBtnV1425.IsEnabled = true;
            ApplyGridBusyStateV1435(mutating, scanning);
            UpdateFixArchiveButtonV159();   // v1.5.9
            UpdateOfflineDisabledControlsV1510();   // v1.5.10
        }

        static IEnumerable<T> FindDescendantsV1435<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                var t = c as T;
                if (t != null) yield return t;
                foreach (var d in FindDescendantsV1435<T>(c)) yield return d;
            }
        }

        // Row Update / Link Source / Uninstall / Toggle buttons and category batch buttons are disabled only while a write is running.
        // Category "Link Unlinked" is also disabled while the list is still being populated by a scan.
        void ApplyGridBusyStateV1435(bool mutating, bool scanning)
        {
            if (grid == null) return;
            if (!gridHookedV1435) { gridHookedV1435 = true; grid.LoadingRow += (s, e) => { if (MutatingBusyV1435 || ScanningOnlyV1435) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => ApplyGridBusyStateV1435(MutatingBusyV1435, ScanningOnlyV1435))); }; }
            foreach (var b in FindDescendantsV1435<Button>(grid))
            {
                string tag = b.Tag as string;
                if (tag == "CategoryBulkLinkV1420")
                {
                    if (mutating || scanning) { if (b.IsEnabled) b.IsEnabled = false; b.SetValue(BusyDisabledMarkV1435Property, true); }
                    else if ((bool)b.GetValue(BusyDisabledMarkV1435Property)) { b.ClearValue(BusyDisabledMarkV1435Property); b.IsEnabled = true; }
                    continue;
                }
                if (tag == "BrowserLink") continue;   // read-only
                string bt = ButtonTextV1435(b);
                bool rowAction = b.TemplatedParent is DataGridCell || tag == "DisableToggle" || tag == "ConflictInspect"
                    || bt == "Uninstall" || bt == "Update" || bt.StartsWith("Link Source", StringComparison.Ordinal)
                    || tag == "CategoryEnableAllV1426" || tag == "CategoryDisableAllV1426" || tag == "CategoryUninstallAllV1427";
                if (!rowAction) continue;
                if (mutating) { if (b.IsEnabled) { b.IsEnabled = false; b.SetValue(BusyDisabledMarkV1435Property, true); } }
                else if ((bool)b.GetValue(BusyDisabledMarkV1435Property))
                {
                    b.ClearValue(BusyDisabledMarkV1435Property);
                    b.ClearValue(UIElement.IsEnabledProperty);   // fall back to bindings (e.g. ToggleButtonEnabledV1426)
                    if (tag == "CategoryEnableAllV1426" || tag == "CategoryDisableAllV1426") { try { RefreshCategoryHeadersV1420(); } catch { } }
                }
            }
        }

        static readonly DependencyProperty BusyDisabledMarkV1435Property = DependencyProperty.RegisterAttached(
            "BusyDisabledMarkV1435", typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

        public void RefreshBusyGridButtonsV1435() { ApplyGridBusyStateV1435(MutatingBusyV1435, ScanningOnlyV1435); }

        // Cancels an in-flight page scan / update check before an SD/FTP write starts (no-op when nothing is scanning).
        // v1.7.10: run UI work on the UI thread (slot moves/swaps run async).
        internal void RunOnUiV1710(Action act)
        {
            try
            {
                if (Dispatcher.CheckAccess()) act();
                else Dispatcher.BeginInvoke(act);
            }
            catch { }
        }

        public bool SupersedeScanForWriteV1435(string why)
        {
            if (!scanLoading) return false;
            ScanSupersededByWriteCountForTestV1435++;
            if (scanCts != null) { try { scanCts.Cancel(); } catch { } }
            scanGeneration++;
            scanLoading = false;
            busy = false;
            RunOnUiV1710(() =>
            {
                RestoreLoadingRowsV1425();
                StopProgress(null);
                AppendLog("Background scan cancelled — " + (why ?? "an install") + " is starting (the install takes priority over the scan).");
                ApplyBusyButtonStatesV1435();
            });
            return true;
        }

        // Marks the main window as writing (install from link / local file / Popular Mods) until EndExternalWriteV1435.
        string activeWriteWhyV1737;
        // v1.7.37: central atomic write gate. Returns false (with a visible refusal) if a write is already running.
        public bool TryBeginWriteV1737(string why)
        {
            if (externalWriteDepthV1435 > 0 || (busy && !scanLoading && !readOnlyBusyV168))
            {
                string msg = "⚠ Another SD write is already running" + (activeWriteWhyV1737 != null ? " (" + activeWriteWhyV1737 + ")" : "") + ". Wait for it to finish before starting another write.";
                AppendLog(msg);
                RunOnUiV1710(() => { if (busyText != null) busyText.Text = msg; });
                return false;
            }
            if (EmulatorModeV200.On && !ConfirmEmulatorWriteV200(why)) return false;   // v2.0.0
            BeginExternalWriteV1435(why);
            return true;
        }

        public void BeginExternalWriteV1435(string why)
        {
            if (externalWriteDepthV1435 == 0) activeWriteWhyV1737 = why;
            SupersedeScanForWriteV1435(why);
            externalWriteDepthV1435++;
            externalWriteV1435 = true;
            UpdateSleepGuardV159();   // v1.5.9
            // v1.7.10: slot moves run on a background thread; marshal UI updates.
            RunOnUiV1710(() =>
            {
                if (busyText != null) { busyText.Text = "⏳ " + (why ?? "Installing") + "…"; }
                ApplyBusyButtonStatesV1435();
                SyncProgressPillV213();   // v2.1.3
            });
        }

        public void EndExternalWriteV1435()
        {
            if (externalWriteDepthV1435 > 0) externalWriteDepthV1435--;
            if (externalWriteDepthV1435 == 0) { externalWriteV1435 = false; activeWriteWhyV1737 = null; }
            UpdateSleepGuardV159();   // v1.5.9
            RunOnUiV1710(() =>
            {
                if (!externalWriteV1435 && !busy && busyText != null && busyText.Text.StartsWith("⏳", StringComparison.Ordinal)) busyText.Text = "";
                ApplyBusyButtonStatesV1435();
                SyncProgressPillV213();   // v2.1.3
                QueueProfileSyncV190();   // v1.9.0
            });
        }
    }

    // v1.4.35: lets install dialogs tell the main window when an SD/FTP write begins / ends.
    public static class MainWriteNotifierV1435
    {
        public static void Begin(Window owner, string why)
        {
            var m = owner as MainWindow;
            if (m == null) return;
            try { if (m.Dispatcher.CheckAccess()) m.BeginExternalWriteV1435(why); else m.Dispatcher.Invoke(new Action(() => m.BeginExternalWriteV1435(why))); } catch { }
        }
        public static bool TryBegin(Window owner, string why)
        {
            var m = owner as MainWindow;
            if (m == null) return true;
            try { return m.Dispatcher.CheckAccess() ? m.TryBeginWriteV1737(why) : (bool)m.Dispatcher.Invoke(new Func<bool>(() => m.TryBeginWriteV1737(why))); } catch { return true; }
        }
        public static void End(Window owner)
        {
            var m = owner as MainWindow;
            if (m == null) return;
            try { if (m.Dispatcher.CheckAccess()) m.EndExternalWriteV1435(); else m.Dispatcher.Invoke(new Action(() => m.EndExternalWriteV1435())); } catch { }
        }
    }
}

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public Button CheckButtonForTestV1435 { get { return checkBtn; } }
        public Button ScanButtonForTestV1435 { get { return scanBtn; } }
        public Button PushButtonForTestV1435 { get { return pushBtn; } }
        public Button PageSwitchButtonForTestV1435 { get { return pageSwitchBtn; } }
        public Button PayloadsButtonForTestV1435 { get { return payloadsBtn; } }
        public Button InstallFromLinkSwitchButtonForTestV1435 { get { return installFromLinkSwitchBtn; } }
        public Button InstallModFromLinkButtonForTestV1435 { get { return installModFromLinkBtn; } }
        public Button InstallFromFileSwitchButtonForTestV1435 { get { return installFromFileSwitchBtnV1428; } }
        public Button InstallFromFileSmashButtonForTestV1435 { get { return installFromFileSmashBtnV1428; } }
        public System.Collections.Generic.List<Button> ToolbarButtonsForTestV1435 { get { return buttons; } }

        public void EndScanStateForTestV1435()
        {
            if (scanCts != null) { try { scanCts.Cancel(); } catch { } }
            scanGeneration++;
            scanLoading = false;
            RestoreLoadingRowsV1425();
            SetBusy(false, null);
            StopProgress(null);
        }

        public void BeginMutatingStateForTestV1435(bool smash)
        {
            SwitchPageForTest(smash);
            SetBusy(true, "Installing mod");
        }

        public void EndMutatingStateForTestV1435() { SetBusy(false, null); }

        public System.Collections.Generic.List<Button> GridButtonsForTestV1435(string tag)
        {
            UpdateLayout();
            return FindDescendantsV1435<Button>(grid).Where(b => Equals(b.Tag, tag)).ToList();
        }

        public System.Collections.Generic.List<Button> RowActionButtonsForTestV1435()
        {
            UpdateLayout();
            return FindDescendantsV1435<Button>(grid).Where(b =>
                {
                    if (Equals(b.Tag, "BrowserLink")) return false;
                    string tag = b.Tag as string;
                    if (tag != null && tag.StartsWith("Category", StringComparison.Ordinal)) return false;
                    string t = ButtonTextV1435(b);
                    return t == "Uninstall" || t == "Update" || t.StartsWith("Link Source", StringComparison.Ordinal) || tag == "DisableToggle";
                }).ToList();
        }
    }
}
