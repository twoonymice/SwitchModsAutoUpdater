using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    // v1.5.11: Start from Unmodded Step 4 option "Install Switch Auto-Updater Overlay (SwitchUpdater.ovl)".
    public static class OverlayInstallOptionV1511
    {
        public static bool Include = true;   // checked by default
        public const string OverlayRel = "switch/.overlays/SwitchUpdater.ovl";
    }

    // v1.5.11: persisted "Don't ask again" for the post-connect overlay install prompt.
    public static class OverlayPromptDismissedV1511
    {
        public static string FilePath { get { return Path.Combine(Program.BaseDir ?? ".", "overlay_prompt_dismissed.json"); } }
        public static bool Load()
        {
            try { return File.Exists(FilePath) && File.ReadAllText(FilePath).Replace(" ", "").Contains("\"dismissed\":true"); }
            catch { return false; }
        }
        public static void Save(bool dismissed)
        {
            try { File.WriteAllText(FilePath, "{\"dismissed\":" + (dismissed ? "true" : "false") + "}"); } catch { }
        }
    }

    public partial class MainWindow
    {
        internal Border overlayPromptV1511;
        internal TextBlock overlayPromptTextV1511;
        internal Button overlayPromptInstallBtnV1511, overlayPromptNotNowBtnV1511, overlayPromptNeverBtnV1511;
        bool overlayPromptNotNowV1511 = false;
        bool? overlayPromptPersistentDismissV1511 = null;
        bool? overlayPresentCacheV1511 = null;   // null = unknown / not checked for this connection
        bool overlayPromptCheckingV1511 = false, overlayPromptInstallingV1511 = false;
        int overlayPromptGenV1511 = 0;

        internal Border BuildOverlayPromptV1511()
        {
            overlayPromptV1511 = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x12, 0x22, 0x2E)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0xC4, 0xC0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 5, 8, 5),
                Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Collapsed
            };
            var row = new DockPanel { LastChildFill = true };
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            overlayPromptInstallBtnV1511 = MakeButton("Install Overlay", true, (s, e) => InstallOverlayFromPromptV1511());
            overlayPromptNotNowBtnV1511 = MakeButton("Not now", false, (s, e) => { overlayPromptNotNowV1511 = true; UpdateOverlayPromptV1511(); });
            overlayPromptNeverBtnV1511 = MakeButton("Don't ask again", false, (s, e) => { OverlayPromptDismissedV1511.Save(true); overlayPromptPersistentDismissV1511 = true; UpdateOverlayPromptV1511(); });
            foreach (var b in new[] { overlayPromptInstallBtnV1511, overlayPromptNotNowBtnV1511, overlayPromptNeverBtnV1511 })
            {
                b.FontSize = 12; b.Padding = new Thickness(10, 3, 10, 3); b.Margin = new Thickness(6, 0, 0, 0);
                btns.Children.Add(b);
            }
            overlayPromptInstallBtnV1511.ToolTip = "Download SwitchUpdater.ovl and copy it to sd:/switch/.overlays/ on the connected Switch (SD card or Wi-Fi FTP).";
            DockPanel.SetDock(btns, Dock.Right);
            row.Children.Add(btns);
            overlayPromptTextV1511 = MakeText("Switch Auto-Updater overlay (SwitchUpdater.ovl) isn't installed on this Switch yet — install it to check mod updates right from Tesla / Ultrahand?", 12, Fg);
            overlayPromptTextV1511.TextWrapping = TextWrapping.Wrap;
            overlayPromptTextV1511.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(overlayPromptTextV1511);
            overlayPromptV1511.Child = row;
            return overlayPromptV1511;
        }

        bool OverlayPromptConnectedV1511()
        {
            if (EmulatorModeV200.On) return false;   // v2.0.0
            if (isSwitchDisconnectedV152) return false;
            if (connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Offline) return false;
            return switchRows.Count > 0 || smashRows.Count > 0;
        }

        bool IsOverlayPromptDismissedV1511()
        {
            if (overlayPromptPersistentDismissV1511 == null) overlayPromptPersistentDismissV1511 = OverlayPromptDismissedV1511.Load();
            return overlayPromptNotNowV1511 || overlayPromptPersistentDismissV1511.Value;
        }

        // Pure visibility rule (also used by self-tests).
        internal static bool OverlayPromptShouldShowV1511(bool connected, bool? overlayPresent, bool dismissed)
        {
            return connected && overlayPresent.HasValue && !overlayPresent.Value && !dismissed;
        }

        internal void UpdateOverlayPromptV1511()
        {
            if (overlayPromptV1511 == null) return;
            bool connected = OverlayPromptConnectedV1511();
            if (!connected)
            {
                overlayPresentCacheV1511 = null; overlayPromptGenV1511++;
                overlayPromptV1511.Visibility = Visibility.Collapsed;
                return;
            }
            if (overlayPresentCacheV1511 == null && !overlayPromptCheckingV1511 && !IsOverlayPromptDismissedV1511()) StartOverlayPresenceCheckV1511();
            bool show = OverlayPromptShouldShowV1511(connected, overlayPresentCacheV1511, IsOverlayPromptDismissedV1511());
            overlayPromptV1511.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            // Avoid two install prompts at once: the older overlay tip yields to this banner while it is shown.
            if (show && overlayBanner != null && overlayBannerMode == "install") overlayBanner.Visibility = Visibility.Collapsed;
            if (overlayPromptInstallBtnV1511 != null) overlayPromptInstallBtnV1511.IsEnabled = !overlayPromptInstallingV1511;
        }

        void StartOverlayPresenceCheckV1511()
        {
            overlayPromptCheckingV1511 = true;
            int gen = ++overlayPromptGenV1511;
            var open = OpenSwitchFunc();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool? present = null;
                try
                {
                    var fs = open();
                    if (fs != null)
                    {
                        string d = fs.Describe() ?? "";
                        if (d.Length > 0) present = fs.Exists(OverlayInstallOptionV1511.OverlayRel);
                    }
                }
                catch { present = null; }
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        overlayPromptCheckingV1511 = false;
                        if (gen != overlayPromptGenV1511) return;
                        overlayPresentCacheV1511 = present;
                        UpdateOverlayPromptV1511();
                    }));
                }
                catch { overlayPromptCheckingV1511 = false; }
            });
        }

        // Re-check after a scan finishes (overlay may have been installed or removed).
        internal void RecheckOverlayPresenceV1511()
        {
            overlayPresentCacheV1511 = null;
            UpdateOverlayPromptV1511();
        }

        void InstallOverlayFromPromptV1511()
        {
            if (overlayPromptInstallingV1511) return;
            if (!OverlayPromptConnectedV1511()) { UpdateOverlayPromptV1511(); return; }
            overlayPromptInstallingV1511 = true;
            overlayPromptTextV1511.Text = "Installing Switch Auto-Updater overlay (SwitchUpdater.ovl)…";
            BeginExternalWriteV1435("Installing Switch overlay");
            UpdateOverlayPromptV1511();
            var open = OpenSwitchFunc();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                StarterInstallResult res = null; string err = null;
                try
                {
                    var fs = open();
                    var target = fs == null ? null : PushEngine.Wrap(fs, null);
                    var ovl = StarterEssentials.Definitions().Find(x => x.Id == "switchupdater-ovl");
                    if (target == null || ovl == null) err = "Switch is not reachable.";
                    else
                    {
                        res = StarterEssentials.Install(target, new List<StarterEssential> { ovl }, fs is FtpFs, false, null, null);
                        if (res.Failed.Count == 0 && !fs.Exists(OverlayInstallOptionV1511.OverlayRel))
                            err = res.Message.Length > 0 ? res.Message : "SwitchUpdater.ovl was not found on the Switch after install.";
                        else if (res.Failed.Count > 0) err = string.Join("; ", res.Failed.ToArray());
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    EndExternalWriteV1435();
                    overlayPromptInstallingV1511 = false;
                    if (err == null) { overlayPresentCacheV1511 = true; AppendLog("Installed SwitchUpdater.ovl to switch/.overlays/ from the post-connect prompt."); }
                    else AppendLog("Overlay install from prompt failed: " + err);
                    overlayPromptTextV1511.Text = err == null
                        ? "Switch Auto-Updater overlay (SwitchUpdater.ovl) isn't installed on this Switch yet — install it to check mod updates right from Tesla / Ultrahand?"
                        : "Could not install SwitchUpdater.ovl: " + err + " — try again?";
                    UpdateOverlayPromptV1511();
                }));
            });
        }

        // ---- self-test hooks ----
        public bool OverlayPromptVisibleForTest { get { return overlayPromptV1511 != null && overlayPromptV1511.Visibility == Visibility.Visible; } }
        public void SetOverlayPromptStateForTestV1511(bool connected, bool? present)
        {
            overlayPromptCheckingV1511 = true;   // keep the background check from racing the test
            isSwitchDisconnectedV152 = !connected;
            switchRows.Clear();
            if (connected) switchRows.Add(new ComponentRow { CatalogId = "test-row", Component = "Test" });
            overlayPresentCacheV1511 = present;
            UpdateOverlayPromptV1511();
        }
        public void ReloadOverlayPromptDismissalForTestV1511() { overlayPromptPersistentDismissV1511 = null; }
        public void ClickOverlayPromptNotNowForTestV1511() { overlayPromptNotNowBtnV1511.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        public void ClickOverlayPromptNeverForTestV1511() { overlayPromptNeverBtnV1511.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
    }
}
