// v1.5.14: optional Windows system tray mode with quiet periodic update / firmware hold-off notifications.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class TraySettingV1514
    {
        public static string OverridePathForTest;
        static string Path_() { return OverridePathForTest ?? System.IO.Path.Combine(Program.BaseDir ?? ".", "tray_mode.json"); }
        public static bool Load()
        {
            try { return File.Exists(Path_()) && System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(Path_()), "\"enabled\"\\s*:\\s*true"); } catch { return false; }
        }
        public static double IntervalHours()
        {
            try { var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path_()), "\"interval_hours\"\\s*:\\s*([0-9.]+)"); double v; if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0) return v; } catch { }
            return 24;
        }
        public static void Save(bool enabled)
        {
            try { File.WriteAllText(Path_(), "{\n  \"enabled\": " + (enabled ? "true" : "false") + ",\n  \"interval_hours\": " + IntervalHours().ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n}\n", new UTF8Encoding(false)); } catch { }
        }
    }

    public sealed class TrayAlertV1514
    {
        public List<string> Updates = new List<string>();
        public string FirmwareWarning = "";
        public bool HasAlert { get { return Updates.Count > 0 || FirmwareWarning.Length > 0; } }
        public string Signature { get { return string.Join("|", Updates.OrderBy(x => x)) + "#" + FirmwareWarning; } }
        public string Message()
        {
            var parts = new List<string>();
            if (Updates.Count > 0) parts.Add(Updates.Count + " update(s) available: " + string.Join(", ", Updates.Take(4)) + (Updates.Count > 4 ? ", …" : ""));
            if (FirmwareWarning.Length > 0) parts.Add(FirmwareWarning);
            return string.Join("\n", parts);
        }
    }

    public static class TrayAlertsV1514
    {
        // Only rows that really report an available update count.
        public static TrayAlertV1514 Evaluate(IEnumerable<ComponentRow> rows, string firmwareHoldOffMessage)
        {
            var a = new TrayAlertV1514();
            if (rows != null)
                foreach (var r in rows)
                    if (r != null && string.Equals(r.StatusKind, "update", StringComparison.OrdinalIgnoreCase))
                        a.Updates.Add(string.IsNullOrEmpty(r.Component) ? "(unnamed)" : r.Component);
            a.Updates = a.Updates.Distinct().ToList();
            a.FirmwareWarning = firmwareHoldOffMessage ?? "";
            return a;
        }

        public static bool ShouldNotify(TrayAlertV1514 a, string lastSignature) { return a != null && a.HasAlert && a.Signature != (lastSignature ?? ""); }
    }

    public partial class MainWindow
    {
        System.Windows.Forms.NotifyIcon trayIconV1514;
        DispatcherTimer trayTimerV1514;
        string trayLastSignatureV1514 = "";
        bool trayExitV1514, trayHookedV1514;
        public int TrayNotificationsForTestV1514;
        public string LastTrayNotificationForTestV1514 = "";
        public bool TrayVisibleForTestV1514 { get { return trayIconV1514 != null && trayIconV1514.Visible; } }

        internal void InitTrayV1514()
        {
            if (Program.SelfTestRunV1422 && TraySettingV1514.OverridePathForTest == null) return;
            if (TraySettingV1514.Load()) SetTrayModeV1514(true);
        }

        internal void SetTrayModeV1514(bool on)
        {
            TraySettingV1514.Save(on);
            if (on)
            {
                EnsureTrayIconV1514();
                if (trayTimerV1514 == null)
                {
                    trayTimerV1514 = new DispatcherTimer { Interval = TimeSpan.FromHours(TraySettingV1514.IntervalHours()) };
                    trayTimerV1514.Tick += (s, e) => RunTrayCheckV1514(false);
                }
                trayTimerV1514.Start();
                if (!trayHookedV1514)
                {
                    trayHookedV1514 = true;
                    StateChanged += (s, e) => { if (TraySettingV1514.Load() && WindowState == WindowState.Minimized && trayIconV1514 != null) { Hide(); trayIconV1514.Visible = true; } };
                    Closing += (s, e) =>
                    {
                        if (!trayExitV1514 && TraySettingV1514.Load() && trayIconV1514 != null && !Program.SelfTestRunV1422) { e.Cancel = true; Hide(); trayIconV1514.Visible = true; }
                        else if (trayIconV1514 != null) { trayIconV1514.Visible = false; trayIconV1514.Dispose(); trayIconV1514 = null; }
                    };
                }
            }
            else
            {
                if (trayTimerV1514 != null) trayTimerV1514.Stop();
                if (trayIconV1514 != null) { trayIconV1514.Visible = false; trayIconV1514.Dispose(); trayIconV1514 = null; }
                if (!IsVisible) Show();
            }
        }

        void EnsureTrayIconV1514()
        {
            if (trayIconV1514 != null) { trayIconV1514.Visible = true; return; }
            trayIconV1514 = new System.Windows.Forms.NotifyIcon { Text = "Switch Mods Auto-Updater" };
            try { trayIconV1514.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); } catch { trayIconV1514.Icon = System.Drawing.SystemIcons.Application; }
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Open", null, (s, e) => RestoreFromTrayV1514());
            menu.Items.Add("Check Now", null, (s, e) => RunTrayCheckV1514(true));
            menu.Items.Add("Exit", null, (s, e) => { trayExitV1514 = true; if (trayIconV1514 != null) trayIconV1514.Visible = false; Close(); });
            trayIconV1514.ContextMenuStrip = menu;
            trayIconV1514.DoubleClick += (s, e) => RestoreFromTrayV1514();
            trayIconV1514.Visible = true;
        }

        void RestoreFromTrayV1514()
        {
            Show(); WindowState = WindowState.Normal; Activate();
        }

        internal TrayAlertV1514 CurrentTrayAlertV1514()
        {
            string fw = "";
            try { if (fwHoldOffBannerV150 != null && fwHoldOffBannerV150.Visibility == Visibility.Visible) fw = "Firmware hold-off warning: don't update Switch firmware until Atmosphère / sys-patch support it."; } catch { }
            List<ComponentRow> rows;
            try { rows = allRows.ToList(); } catch { rows = new List<ComponentRow>(); }
            return TrayAlertsV1514.Evaluate(rows, fw);
        }

        internal TrayAlertV1514 RunTrayCheckV1514(bool manual)
        {
            var a = CurrentTrayAlertV1514();
            if (TrayAlertsV1514.ShouldNotify(a, trayLastSignatureV1514))
            {
                trayLastSignatureV1514 = a.Signature;
                TrayNotificationsForTestV1514++;
                LastTrayNotificationForTestV1514 = a.Message();
                try { if (trayIconV1514 != null && !Program.SelfTestRunV1422) trayIconV1514.ShowBalloonTip(8000, "Switch Mods Auto-Updater", a.Message(), System.Windows.Forms.ToolTipIcon.Info); } catch { }
            }
            else if (!a.HasAlert) trayLastSignatureV1514 = "";
            return a;
        }
    }
}
