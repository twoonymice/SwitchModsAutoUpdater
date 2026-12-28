// v1.7.1: SD card dirty-bit warning pop-up with "Scan and Repair".
// When a locally mounted Switch SD card drive is detected (startup, connect, or scan), a background thread checks whether
// Windows marks the volume dirty (fsutil dirty query, with a read-only Win32_Volume.DirtyBitSet WMI fallback). If it is,
// a dark-theme warning offers "Scan and Repair" (elevated chkdsk <X>: /f on that drive letter only) or "Not Now".
// Each drive letter is warned at most once per session. Never runs during self-tests; never touches raw emuMMC partitions.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SdDirtyWarningV171
    {
        static readonly object Gate = new object();
        static readonly HashSet<string> Warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Checking = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static DateTime lastSweepUtc = DateTime.MinValue;
        static DispatcherTimer timer;
        public static int PopupsShownForTest;

        static bool Disabled()
        {
            if (EmulatorModeV200.On) return true;   // v2.0.0
            try { if (Program.SelfTestRunV1422) return true; } catch { }
            try { foreach (var a in Environment.GetCommandLineArgs()) if ((a ?? "").StartsWith("--test", StringComparison.OrdinalIgnoreCase)) return true; } catch { }
            return false;
        }

        // Starts the startup check plus a light periodic sweep (detects an SD card plugged in later). UI thread.
        public static void Start(Window owner)
        {
            if (Disabled() || owner == null || timer != null) return;
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => CheckDetectedDrivesAsync(owner, true)));
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
            timer.Tick += (s, e) => CheckDetectedDrivesAsync(owner, false);
            timer.Start();
            owner.Closed += (s, e) => { try { timer.Stop(); } catch { } };
        }

        // Called from the connection/scan path (UI thread) when a local SD source is noted.
        public static void NoteSdRoot(Window owner, string root)
        {
            if (Disabled() || owner == null) return;
            string dl = SdVolumeHealthV162.DriveLetterRoot(root);
            if (dl.Length == 0) return;
            CheckDriveAsync(owner, dl);
        }

        static void CheckDetectedDrivesAsync(Window owner, bool force)
        {
            if (Disabled()) return;
            lock (Gate)
            {
                if (!force && (DateTime.UtcNow - lastSweepUtc).TotalSeconds < 25) return;
                lastSweepUtc = DateTime.UtcNow;
            }
            var th = new Thread(() =>
            {
                List<string> drives;
                try { drives = LocalSdFs.FindSwitchSdDrives(); } catch { return; }
                foreach (var d in drives)
                {
                    string dl = SdVolumeHealthV162.DriveLetterRoot(d);
                    if (dl.Length > 0) CheckDriveWorker(owner, dl);
                }
            });
            th.IsBackground = true; th.Start();
        }

        static void CheckDriveAsync(Window owner, string dl)
        {
            var th = new Thread(() => CheckDriveWorker(owner, dl));
            th.IsBackground = true; th.Start();
        }

        static void CheckDriveWorker(Window owner, string dl)
        {
            if (Disabled()) return;
            lock (Gate) { if (Warned.Contains(dl) || !Checking.Add(dl)) return; }
            bool dirty = false; string detail = "";
            try
            {
                string reason;
                if (!SdVolumeHealthV162.IsSafeRemovableDriveForRepair(dl, out reason)) return;   // only real removable / Switch SD drive roots
                if (!LocalSdFs.LooksLikeSwitchSd(dl)) return;
                dirty = QueryDirty(dl, out detail);
            }
            catch { dirty = false; }
            finally { lock (Gate) Checking.Remove(dl); }
            if (!dirty) return;
            lock (Gate) { if (!Warned.Add(dl)) return; }
            string det = detail;
            try
            {
                owner.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (Disabled()) return;
                        var dlg = new SdDirtyWarningDialogV171(owner, dl, det);
                        PopupsShownForTest++;
                        dlg.Show();   // non-modal: never blocks the app
                    }
                    catch { }
                }));
            }
            catch { }
        }

        // Read-only. fsutil dirty query first; WMI Win32_Volume.DirtyBitSet if fsutil is denied/unavailable.
        public static bool QueryDirty(string dl, out string detail)
        {
            detail = "";
            string letter = dl.Substring(0, 2);
            string output = "";
            try
            {
                if (SdVolumeHealthV162.DirtyQueryRunnerForTest != null) output = SdVolumeHealthV162.DirtyQueryRunnerForTest(dl) ?? "";
                else
                {
                    var psi = new ProcessStartInfo("fsutil", "dirty query " + letter) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    using (var p = Process.Start(psi))
                    {
                        output = p.StandardOutput.ReadToEnd() + "\n" + p.StandardError.ReadToEnd();
                        if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } output = ""; }
                    }
                }
            }
            catch { output = ""; }
            var q = SdVolumeHealthV162.ParseDirtyQueryOutput(output);
            if (q.Known)
            {
                detail = "fsutil: " + (output ?? "").Trim();
                return q.Dirty || q.RepairNeeded;
            }
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT DirtyBitSet FROM Win32_Volume WHERE DriveLetter = '" + letter + "'"))
                foreach (ManagementObject v in s.Get())
                {
                    object b = v["DirtyBitSet"];
                    if (b != null)
                    {
                        bool d = Convert.ToBoolean(b);
                        detail = "Windows reports DirtyBitSet = " + (d ? "true" : "false") + " for " + letter;
                        return d;
                    }
                }
            }
            catch { }
            return false;
        }
    }

    public class SdDirtyWarningDialogV171 : Window
    {
        static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        readonly string dl, letter;
        readonly Window ownerWin;
        TextBlock status;
        Button repair, later;
        bool closed;

        public SdDirtyWarningDialogV171(Window owner, string driveRoot, string detail)
        {
            dl = driveRoot; letter = driveRoot.Substring(0, 2); ownerWin = owner;
            Title = "SD Card Needs Scan and Repair";
            Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            Background = B(0x10, 0x15, 0x22); Foreground = Brushes.White; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            ShowInTaskbar = false;
            try { UiThemeV1423.ApplyToWindow(this); } catch { }
            Closed += (s, e) => closed = true;

            var root = new StackPanel { Margin = new Thickness(20) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock { Text = "\u26A0", FontSize = 22, Foreground = B(0xFF, 0xB8, 0x4D), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            titleRow.Children.Add(new TextBlock { Text = "SD Card Needs Scan and Repair", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Tag = "SdDirtyTitleV171" });
            root.Children.Add(titleRow);
            root.Children.Add(new TextBlock
            {
                Text = "Windows has flagged your Switch SD card (" + dl + ") as having file system errors (the volume \"dirty\" flag is set). " +
                       "It is recommended to scan and repair the card before writing mods or updates to it.\n\n" +
                       "\"Scan and Repair\" runs Windows Check Disk (chkdsk " + letter + " /f) on this SD drive only, in an administrator window. " +
                       "Do not unplug the SD card until it finishes.",
                Foreground = B(0xD6, 0xDB, 0xE6), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6), Tag = "SdDirtyMessageV171"
            });
            if (!string.IsNullOrEmpty(detail))
                root.Children.Add(new TextBlock { Text = detail, Foreground = B(0x9A, 0xA6, 0xBC), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            status = new TextBlock { Text = "", Foreground = B(0x4C, 0x8D, 0xFF), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8), Tag = "SdDirtyStatusV171" };
            root.Children.Add(status);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            repair = new Button { Content = "Scan and Repair", Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(0, 0, 8, 0), FontWeight = FontWeights.Bold, Cursor = System.Windows.Input.Cursors.Hand,
                Background = B(0x2B, 0x5E, 0xA8), Foreground = Brushes.White, BorderThickness = new Thickness(0), Tag = "SdDirtyScanRepairV171",
                ToolTip = "Run chkdsk " + letter + " /f as administrator on the Switch SD card " + dl };
            repair.Click += (s, e) => StartRepair();
            later = new Button { Content = "Not Now", Padding = new Thickness(16, 7, 16, 7), Cursor = System.Windows.Input.Cursors.Hand,
                Background = B(0x25, 0x29, 0x33), Foreground = Brushes.White, BorderThickness = new Thickness(0), Tag = "SdDirtyNotNowV171" };
            later.Click += (s, e) => Close();
            btns.Children.Add(repair); btns.Children.Add(later);
            root.Children.Add(btns);
            Content = root;
        }

        void StartRepair()
        {
            string reason;
            if (!SdVolumeHealthV162.IsSafeRemovableDriveForRepair(dl, out reason)) { status.Text = "Scan and Repair is not available: " + reason; status.Foreground = B(0xFF, 0xB8, 0x4D); return; }
            if (Program.SelfTestRunV1422) { status.Text = "self-test: chkdsk not run"; return; }
            repair.IsEnabled = false;
            status.Foreground = B(0x4C, 0x8D, 0xFF);
            status.Text = "Starting Windows Check Disk on " + letter + "… approve the Windows administrator (UAC) prompt.";
            var th = new Thread(() =>
            {
                string result; Brush color = B(0x3D, 0xD6, 0x8C);
                try
                {
                    // Elevated console shows live chkdsk progress; output is also captured to a temp log for the result summary.
                    var psi = new ProcessStartInfo("cmd.exe", "/c chkdsk " + letter + " /f & pause")
                    { UseShellExecute = true, Verb = "runas" };
                    using (var p = Process.Start(psi))
                    {
                        try { Dispatcher.BeginInvoke(new Action(() => { if (!closed) status.Text = "Windows Check Disk is running on " + letter + " in the administrator window… do not unplug the SD card."; })); } catch { }
                        p.WaitForExit();
                    }
                    string det;
                    bool stillDirty = SdDirtyWarningV171.QueryDirty(dl, out det);
                    string tail = "";
                    result = (stillDirty ? "Check Disk finished, but " + letter + " is still marked dirty. If Windows said the volume is in use, run the repair again or restart and retry."
                                         : "Check Disk finished on " + letter + ". Windows no longer reports the volume as dirty.") + (tail.Length > 0 ? "\n" + tail : "");
                    if (stillDirty) color = B(0xFF, 0xB8, 0x4D);
                }
                catch (Win32Exception wex)
                {
                    result = wex.NativeErrorCode == 1223 ? "Scan and Repair was cancelled at the Windows administrator prompt. Nothing was changed."
                                                         : "Could not start Windows Check Disk: " + wex.Message;
                    color = B(0xFF, 0xB8, 0x4D);
                }
                catch (Exception ex) { result = "Could not run Windows Check Disk: " + ex.Message; color = B(0xFF, 0xB8, 0x4D); }
                
                string res = result; Brush c = color;
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (closed) return;
                        status.Text = res; status.Foreground = c;
                        repair.IsEnabled = true; later.Content = "Close";
                    }));
                    if (ownerWin != null) ownerWin.Dispatcher.BeginInvoke(new Action(() => { try { var mw = ownerWin as MainWindow; if (mw != null) mw.AppendLogPublicV171(res.Replace("\n", " ")); } catch { } }));
                }
                catch { }
            });
            th.IsBackground = true; th.Start();
        }

        static string Tail(string output, int n)
        {
            var lines = (output ?? "").Replace("\r\n", "\n").Split('\n');
            var tail = new List<string>();
            for (int i = lines.Length - 1; i >= 0 && tail.Count < n; i--) if (lines[i].Trim().Length > 0) tail.Insert(0, lines[i].Trim());
            return string.Join("\n", tail.ToArray());
        }
    }

    public partial class MainWindow
    {
        internal void StartSdDirtyWarningV171() { try { SdDirtyWarningV171.Start(this); } catch { } }
        internal void AppendLogPublicV171(string s) { try { AppendLog(s); } catch { } }
    }
}
