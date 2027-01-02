// v1.6.2: instant-opening Tools dialogs (on-demand / async-after-render loading), Windows dirty-bit check,
// Scan & Repair SD (chkdsk), non-blocking progress popup for Fix Archive Bits / Scan & Repair SD, and a reference-counted
// SD write-busy guard so "Safely Eject SD Card" turns red ("Busy — Do Not Unplug") during every real Tools SD operation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    // ---------------- Windows volume dirty-bit / health ----------------
    public sealed class DirtyQueryResultV162
    {
        public bool Known;        // output understood
        public bool Dirty;        // dirty bit set
        public bool RepairNeeded; // "Full Repair Needed" / scan recommended
        public string Raw = "";
    }

    public static class SdVolumeHealthV162
    {
        public static Func<string, string> DirtyQueryRunnerForTest;   // tests: supply fsutil output (or null = simulate failure)
        public static Func<string, bool> RemovableOverrideForTest;     // tests: treat a path as removable drive root / not
        public static Func<string, string> ChkdskRunnerForTest;        // tests: NEVER run real chkdsk; return fake output
        public static int ChkdskLaunchCountForTest;

        // Parses "fsutil dirty query X:" output: "Volume - X: is Dirty" / "Volume - X: is NOT Dirty".
        public static DirtyQueryResultV162 ParseDirtyQueryOutput(string output)
        {
            var r = new DirtyQueryResultV162();
            r.Raw = output ?? "";
            string o = r.Raw.ToLowerInvariant();
            if (o.Contains("full repair needed") || o.Contains("scan and fix") || o.Contains("repair needed")) r.RepairNeeded = true;
            if (o.Contains("not dirty")) { r.Known = true; r.Dirty = false; }
            else if (o.Contains("is dirty")) { r.Known = true; r.Dirty = true; }
            if (r.RepairNeeded && !r.Known) { r.Known = true; r.Dirty = true; }
            return r;
        }

        public static string DriveLetterRoot(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return "";
                string full = Path.GetFullPath(path);
                if (full.StartsWith(@"\\", StringComparison.Ordinal)) return "";   // UNC / network share
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':') return "";
                return char.ToUpperInvariant(root[0]) + @":\";
            }
            catch { return ""; }
        }

        // True only when 'root' is the root of a removable, non-system, non-network drive letter (e.g. F:\).
        public static bool IsSafeRemovableDriveForRepair(string root, out string reason)
        {
            reason = "";
            string dl = DriveLetterRoot(root);
            if (dl.Length == 0) { reason = "Not a local drive letter (network shares and unknown paths are never repaired)."; return false; }
            string full;
            try { full = Path.GetFullPath(root).TrimEnd('\\') + "\\"; } catch { full = ""; }
            if (!string.Equals(full, dl, StringComparison.OrdinalIgnoreCase)) { reason = "Only a whole SD drive root (e.g. F:\\) can be repaired, not a subfolder."; return false; }
            string sys = "";
            try { sys = (Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System)) ?? "").ToUpperInvariant(); } catch { }
            if (dl.StartsWith("C:", StringComparison.OrdinalIgnoreCase) || (sys.Length > 0 && dl.StartsWith(sys.Substring(0, 2), StringComparison.OrdinalIgnoreCase)))
            { reason = "The Windows system drive (" + dl + ") is never repaired by this tool."; return false; }
            if (RemovableOverrideForTest != null)
            {
                if (RemovableOverrideForTest(dl)) return true;
                reason = dl + " is not a removable SD card."; return false;
            }
            try
            {
                var di = new DriveInfo(dl);
                if (di.DriveType == DriveType.Removable) return true;
                // Some USB card readers report Fixed; accept only if it looks like a Switch SD card and is not the system disk.
                if (di.DriveType == DriveType.Fixed && LocalSdFs.LooksLikeSwitchSd(dl)) return true;
                reason = dl + " is not a removable SD card (" + di.DriveType + ").";
                return false;
            }
            catch (Exception ex) { reason = "Could not inspect " + dl + ": " + ex.Message; return false; }
        }

        static string RunCapture(string exe, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                var sb = new StringBuilder();
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return ""; }
                p.WaitForExit();
                lock (sb) return sb.ToString();
            }
        }

        // Read-only dirty-bit query. Returns a health item; never modifies anything.
        public static HealthItemV1514 CheckDirtyBit(string root)
        {
            var item = new HealthItemV1514 { Name = "Windows volume health", Level = "ok", Detail = "" };
            string dl = DriveLetterRoot(root);
            string reason;
            bool safe = IsSafeRemovableDriveForRepair(root, out reason);
            if (!safe)
            {
                item.Level = "ok";
                item.Detail = "Windows dirty-bit check skipped (" + reason + ")";
                return item;
            }
            string output = "";
            try
            {
                if (DirtyQueryRunnerForTest != null) output = DirtyQueryRunnerForTest(dl) ?? "";
                else if (!Program.SelfTestRunV1422) output = RunCapture("fsutil", "dirty query " + dl.Substring(0, 2), 8000);
            }
            catch { output = ""; }
            var q = ParseDirtyQueryOutput(output);
            string letter = dl.Substring(0, 2);
            if (!q.Known)
            {
                item.Level = "ok";
                item.Detail = "Windows dirty-bit status for " + letter + " could not be read (fsutil unavailable). Use Scan & Repair SD if Windows reports the card needs scanning.";
            }
            else if (q.Dirty || q.RepairNeeded)
            {
                item.Level = "warn";
                item.Detail = "Warning: " + letter + " is marked dirty" + (q.RepairNeeded ? " (Full Repair Needed)" : "") + " by Windows — a scan is recommended. Click Scan & Repair SD to run Windows Check Disk.";
            }
            else
            {
                item.Level = "ok";
                item.Detail = letter + " is NOT dirty — Windows reports the volume is clean.";
            }
            return item;
        }

        public static string SummarizeChkdsk(string letter, int exitCode, string output)
        {
            string o = (output ?? "").Trim();
            string verdict;
            if (exitCode == 0) verdict = "Scan & Repair SD finished: Windows Check Disk found no problems (or fixed them) on " + letter + ".";
            else if (exitCode == 1) verdict = "Scan & Repair SD finished: errors were found and fixed on " + letter + ".";
            else if (exitCode == 2) verdict = "Scan & Repair SD finished: disk cleanup was performed or not needed on " + letter + " (exit code 2).";
            else if (exitCode == 3) verdict = "Scan & Repair SD could not complete on " + letter + " (exit code 3). Try running Check Disk as administrator.";
            else verdict = "Scan & Repair SD finished with exit code " + exitCode + " on " + letter + ".";
            var lines = o.Replace("\r\n", "\n").Split('\n');
            var tail = new List<string>();
            for (int i = lines.Length - 1; i >= 0 && tail.Count < 4; i--) if (lines[i].Trim().Length > 0) tail.Insert(0, lines[i].Trim());
            return verdict + (tail.Count > 0 ? "\n" + string.Join("\n", tail.ToArray()) : "");
        }

        // Runs chkdsk <X>: /f (caller must have checked IsSafeRemovableDriveForRepair). Background thread only.
        public static string RunChkdsk(string root, Action<string> progress)
        {
            string dl = DriveLetterRoot(root);
            string letter = dl.Substring(0, 2);
            if (progress != null) progress("Running Windows Check Disk on " + letter + "…");
            if (ChkdskRunnerForTest != null) return ChkdskRunnerForTest(letter);
            if (Program.SelfTestRunV1422) return "self-test: chkdsk not run";
            ChkdskLaunchCountForTest++;
            var psi = new ProcessStartInfo("chkdsk", letter + " /f") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                var sb = new StringBuilder();
                p.OutputDataReceived += (s, e) =>
                {
                    if (e.Data == null) return;
                    lock (sb) sb.AppendLine(e.Data);
                    string t = e.Data.Trim();
                    if (progress != null && t.Length > 0) progress(t);
                };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                p.WaitForExit();
                string all; lock (sb) all = sb.ToString();
                LastChkdskExitCode = p.ExitCode;
                return p.ExitCode + "\u0001" + all;
            }
        }
        public static int LastChkdskExitCode;
    }

    // ---------------- archive bits with progress ----------------
    public static class ArchiveBitFixerProgressV162
    {
        public delegate void ProgressFn(int scanned, int repaired, string current);

        static void Fix(string path, ArchiveFixResultV159 r, ProgressFn p)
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
                if (p != null && (r.Scanned % 25 == 0)) p(r.Scanned, r.Repaired, path);
            }
            catch (Exception ex) { r.Errors.Add(path + ": " + ex.Message); }
        }

        static void Walk(string dir, ArchiveFixResultV159 r, ProgressFn p)
        {
            Fix(dir, r, p);
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(dir); } catch (Exception ex) { r.Errors.Add(dir + ": " + ex.Message); return; }
            foreach (var e in entries)
            {
                try
                {
                    if ((File.GetAttributes(e) & FileAttributes.Directory) != 0)
                    {
                        if ((File.GetAttributes(e) & FileAttributes.ReparsePoint) != 0) continue;
                        Walk(e, r, p);
                    }
                    else Fix(e, r, p);
                }
                catch (Exception ex) { r.Errors.Add(e + ": " + ex.Message); }
            }
        }

        // Same scope and rules as ArchiveBitFixerV159.Fix (never touches Nintendo\), with progress callbacks.
        public static ArchiveFixResultV159 Fix(string root, ProgressFn progress)
        {
            var r = new ArchiveFixResultV159();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) { r.Errors.Add("SD card root not found: " + root); return r; }
            if (progress != null) progress(0, 0, root);
            foreach (var f in ArchiveBitFixerV159.Folders)
            {
                string d = Path.Combine(root, f);
                if (Directory.Exists(d)) Walk(d, r, progress);
            }
            try
            {
                foreach (var file in Directory.GetFiles(root))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext == ".bin" || ext == ".ini") Fix(file, r, progress);
                }
            }
            catch (Exception ex) { r.Errors.Add(root + ": " + ex.Message); }
            if (progress != null) progress(r.Scanned, r.Repaired, "");
            return r;
        }

        public static string ProgressText(int scanned, int repaired)
        {
            return "Scanning & fixing… " + scanned.ToString("N0") + " items checked (" + repaired.ToString("N0") + " fixed)";
        }
    }

    // ---------------- non-blocking progress popup ----------------
    public sealed class ToolProgressPopupV162
    {
        public readonly Window Win;
        public readonly ProgressBar Bar;
        public readonly TextBlock Header, Warning, Status;
        bool allowClose;
        public bool CloseBlockedForTest;
        public bool IsClosedForTest;

        public ToolProgressPopupV162(Window owner, string title, string warning)
        {
            Header = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 8), Tag = "ProgressPopupHeaderV162" };
            Warning = new TextBlock { Text = warning, FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Tag = "ProgressPopupWarningV162" };
            Bar = new ProgressBar { Height = 18, Minimum = 0, Maximum = 100, IsIndeterminate = true, Margin = new Thickness(0, 0, 0, 8), Tag = "ProgressPopupBarV162" };
            Status = new TextBlock { Text = "Starting…", FontSize = 12, Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Tag = "ProgressPopupStatusV162" };
            var sp = new StackPanel { Margin = new Thickness(18) };
            sp.Children.Add(Header); sp.Children.Add(Warning); sp.Children.Add(Bar); sp.Children.Add(Status);
            Win = new Window
            {
                Title = title.TrimEnd('…'),
                Width = 480, Height = 210, ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x16, 0x19, 0x22)),
                Foreground = Brushes.White,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Content = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x5B, 0xDB)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1E, 0x22, 0x2C)), Child = sp }
            };
            try { if (owner != null) { Win.Owner = owner; Win.Icon = owner.Icon; } } catch { Win.WindowStartupLocation = WindowStartupLocation.CenterScreen; }
            Win.Closing += (s, e) => { if (!allowClose) { e.Cancel = true; CloseBlockedForTest = true; } };
            Win.Closed += (s, e) => { IsClosedForTest = true; };
            if (Program.SelfTestRunV1422 || (owner != null && owner.Opacity == 0))
            { Win.ShowActivated = false; Win.WindowStartupLocation = WindowStartupLocation.Manual; Win.Left = -32000; Win.Top = -32000; Win.Opacity = 0; }
            Win.Show();
        }

        public void Report(string text, double? percent)
        {
            try
            {
                Win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsClosedForTest) return;
                    if (text != null) Status.Text = text;
                    if (percent.HasValue) { Bar.IsIndeterminate = false; Bar.Value = Math.Max(0, Math.Min(100, percent.Value)); }
                }));
            }
            catch { }
        }

        public void CloseCleanly()
        {
            try { allowClose = true; Win.Close(); } catch { }
        }
    }

    public partial class MainWindow
    {
        // ---------------- SD write-busy guard (reference counted) ----------------
        int sdWriteOpsV162;
        public int SdWriteOpsForTestV162 { get { return sdWriteOpsV162; } }
        public Button EjectButtonForTestV162 { get { return ejectSdBtnV154; } }

        internal void BeginSdWriteOperationV162(string why)
        {
            sdWriteOpsV162++;
            BeginExternalWriteV1435(why ?? "SD operation");
            try { UpdateEjectSdButtonV154(); } catch { }
        }

        internal void EndSdWriteOperationV162()
        {
            if (sdWriteOpsV162 > 0) sdWriteOpsV162--;
            EndExternalWriteV1435();
            try { UpdateEjectSdButtonV154(); } catch { }
        }

        // Runs a synchronous SD-writing action inside the busy guard.
        internal void SdWriteGuardV162(string why, Action act)
        {
            if (EmulatorModeV200.On && !ConfirmEmulatorWriteV200(why)) return;   // v2.0.0
            BeginSdWriteOperationV162(why);
            try { act(); }
            finally { EndSdWriteOperationV162(); }
        }

        internal T SdWriteGuardV162<T>(string why, Func<T> fn)
        {
            BeginSdWriteOperationV162(why);
            try { return fn(); }
            finally { EndSdWriteOperationV162(); }
        }

        // ---------------- v1.6.2 async Fix Archive Bits (toolbar + SD Health Check) ----------------
        public ToolProgressPopupV162 LastProgressPopupForTestV162;
        public ArchiveFixResultV159 LastArchiveFixAsyncForTestV162;
        public bool EjectRedDuringArchiveFixForTestV162, EjectRedDuringRepairForTestV162;
        public static int ArchiveFixTestDelayMsV162;   // tests: slow the fix down so the busy state can be observed

        internal bool EjectShowsBusyWarningV162()
        {
            try
            {
                if (ejectSdBtnV154 == null) return false;
                var tb = ejectSdBtnV154.Content as TextBlock;
                var bg = ejectSdBtnV154.Background as SolidColorBrush;
                return !ejectSdBtnV154.IsEnabled && tb != null && tb.Text == EjectBusyWarningV156 && bg != null && bg.Color == Color.FromRgb(0xC9, 0x3B, 0x3B);
            }
            catch { return false; }
        }

        // Runs Fix Archive Bits on a background thread with a non-blocking progress popup; SD write-busy guard held for the whole write.
        internal void RunFixArchiveBitsAsyncV162(Window owner, string root, string source, Action<ArchiveFixResultV159> done)
        {
            var popup = new ToolProgressPopupV162(owner ?? this, "Fixing Archive Bits…", "Fix Archive Bits in progress — do not close the app or unplug your SD card.");
            LastProgressPopupForTestV162 = popup;
            BeginSdWriteOperationV162("Fixing SD archive bits");
            if (fixArchiveBtnV159 != null) fixArchiveBtnV159.IsEnabled = false;
            EjectRedDuringArchiveFixForTestV162 = EjectShowsBusyWarningV162();
            Task.Factory.StartNew(() =>
            {
                ArchiveFixResultV159 res;
                try
                {
                    if (ArchiveFixTestDelayMsV162 > 0) Thread.Sleep(ArchiveFixTestDelayMsV162);
                    res = ArchiveBitFixerProgressV162.Fix(root, (scanned, repaired, cur) =>
                        popup.Report(ArchiveBitFixerProgressV162.ProgressText(scanned, repaired), null));
                }
                catch (Exception ex) { res = new ArchiveFixResultV159(); res.Errors.Add(ex.Message); }
                var r2 = res;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        LastArchiveFixAsyncForTestV162 = r2;
                        popup.CloseCleanly();
                        string msg = r2.Message + " on " + root + " (" + r2.Scanned + " item(s) checked" + (r2.Errors.Count > 0 ? ", " + r2.Errors.Count + " error(s)" : "") + ")";
                        AppendLog("Fix SD Archive Bits (" + source + "): " + msg + ". Nintendo folder skipped.");
                        if (busyText != null && !busy) { busyText.Text = msg; busyText.Foreground = r2.Errors.Count > 0 ? Amber : Green; }
                    }
                    finally
                    {
                        EndSdWriteOperationV162();
                        UpdateFixArchiveButtonV159();
                    }
                    if (done != null) done(r2);
                }));
            });
        }

        // Runs chkdsk <X>: /f on a background thread with the same progress popup; guard held while it runs.
        internal void RunScanAndRepairAsyncV162(Window owner, string root, Action<string> done)
        {
            string reason;
            if (!SdVolumeHealthV162.IsSafeRemovableDriveForRepair(root, out reason))
            {
                if (done != null) done("Scan & Repair SD is not available: " + reason);
                return;
            }
            string letter = SdVolumeHealthV162.DriveLetterRoot(root).Substring(0, 2);
            var popup = new ToolProgressPopupV162(owner ?? this, "Scanning & Repairing SD…", "Scan & Repair SD in progress — do not close the app or unplug your SD card.");
            LastProgressPopupForTestV162 = popup;
            BeginSdWriteOperationV162("Scan & Repair SD");
            EjectRedDuringRepairForTestV162 = EjectShowsBusyWarningV162();
            Task.Factory.StartNew(() =>
            {
                string summary;
                try
                {
                    string raw = SdVolumeHealthV162.RunChkdsk(root, t => popup.Report(t, null));
                    int code = SdVolumeHealthV162.LastChkdskExitCode;
                    string output = raw ?? "";
                    int sep = output.IndexOf('\u0001');
                    if (sep >= 0) { int.TryParse(output.Substring(0, sep), out code); output = output.Substring(sep + 1); }
                    else if (SdVolumeHealthV162.ChkdskRunnerForTest != null) code = 0;
                    summary = SdVolumeHealthV162.SummarizeChkdsk(letter, code, output);
                }
                catch (Exception ex) { summary = "Scan & Repair SD failed: " + ex.Message + " (Windows Check Disk may need to be run as administrator)."; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { popup.CloseCleanly(); AppendLog(summary.Replace("\n", " ")); }
                    finally { EndSdWriteOperationV162(); }
                    if (done != null) done(summary);
                }));
            });
        }

        // ---------------- async runner ----------------
        // Runs 'work' on a background thread; 'done' runs on the UI thread only if the window is still open.
        internal static void RunToolWorkAsyncV162<T>(Window win, Func<T> work, Action<T> done, Action<Exception> failed)
        {
            bool closedV168 = false;   // v1.6.8: skip the callback only if the window was actually closed (IsLoaded can be false for a window that is still open)
            EventHandler closedHandlerV168 = (cs, ce) => { closedV168 = true; };
            try { win.Closed += closedHandlerV168; } catch { }
            Task.Factory.StartNew(() =>
            {
                T res = default(T);
                Exception err = null;
                try { res = work(); } catch (Exception ex) { err = ex; }
                var r2 = res; var e2 = err;
                try
                {
                    win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (closedV168) return;   // closed mid-scan
                        try { if (e2 != null) { if (failed != null) failed(e2); } else done(r2); }
                        catch (Exception ex) { if (failed != null) try { failed(ex); } catch { } }
                    }));
                }
                catch { }
            }, TaskCreationOptions.LongRunning);
        }

        // Browsing tools: load on a background thread right after the window is rendered.
        internal static void LoadAfterRenderV162(Window win, TextBlock status, string loadingText, Action startAsync)
        {
            if (status != null && loadingText != null) status.Text = loadingText;
            win.Tag = "ToolLoadV162:pending";
            // v1.6.8: start the load once the window is shown, even if the Loaded event was missed; a short fallback timer
            // guarantees the dialog never stays stuck on "Loading…".
            bool startedV168 = false;
            RoutedEventHandler h = null;
            EventHandler cr = null;
            var fallbackV168 = new System.Windows.Threading.DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            Action startV168 = () =>
            {
                if (startedV168) return;
                startedV168 = true;
                try { fallbackV168.Stop(); } catch { }
                if (h != null) win.Loaded -= h;
                if (cr != null) win.ContentRendered -= cr;
                win.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { try { startAsync(); } catch { } }));
            };
            h = (s, e) => startV168();
            cr = (s, e) => startV168();
            win.Loaded += h;
            win.ContentRendered += cr;
            fallbackV168.Tick += (s, e) => { startV168(); };
            win.SourceInitialized += (s, e) => { if (!startedV168) try { fallbackV168.Start(); } catch { } };
            win.Closed += (s, e) => { try { fallbackV168.Stop(); } catch { } };
        }

        internal static Button ProminentRunButtonV162(Button b, string tag)
        {
            b.FontWeight = FontWeights.Bold;
            b.Padding = new Thickness(14, 5, 14, 5);
            b.Tag = tag;
            return b;
        }
    }

    // ---------------- v1.6.2 automatic RCM dongle Hekate sync after Push Updates ----------------
    public static class DongleAutoSyncSettingV162
    {
        public static string OverridePathForTest;
        static string Path_() { return OverridePathForTest ?? System.IO.Path.Combine(Program.BaseDir ?? ".", "dongle_autosync.json"); }
        public static bool Load()
        {
            try { return File.Exists(Path_()) && System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(Path_()), "\"auto_push_hekate_to_dongle\"\\s*:\\s*true"); } catch { return false; }
        }
        public static void Save(bool enabled)
        {
            var slots = LoadSlots();
            Write(enabled, slots);
        }

        static void Write(bool enabled, List<string> slots)
        {
            try
            {
                string slotsJson = slots == null ? "null" : "[" + string.Join(", ", slots.Select(x => "\"" + x.Replace("\\", "").Replace("\"", "") + "\"").ToArray()) + "]";
                File.WriteAllText(Path_(), "{\n  \"auto_push_hekate_to_dongle\": " + (enabled ? "true" : "false") + ",\n  \"target_slots\": " + slotsJson + "\n}\n", new UTF8Encoding(false));
            }
            catch { }
        }

        // Saved target slot folder names, or null when none saved yet.
        public static List<string> LoadSlots()
        {
            try
            {
                if (!File.Exists(Path_())) return null;
                string txt = File.ReadAllText(Path_());
                var m = System.Text.RegularExpressions.Regex.Match(txt, @"""target_slots""\s*:\s*\[(.*?)\]", System.Text.RegularExpressions.RegexOptions.Singleline);
                if (!m.Success) return null;
                var res = new List<string>();
                foreach (System.Text.RegularExpressions.Match q in System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "\"([^\"]*)\""))
                    res.Add(q.Groups[1].Value);
                return res;
            }
            catch { return null; }
        }

        public static void SaveSlots(IEnumerable<string> slots)
        {
            Write(Load(), slots == null ? new List<string>() : slots.ToList());
        }
    }

    public sealed class DongleSlotV162
    {
        public string Name = "", Path = "";
        public bool HasPayload;
        public long Size;
        public DateTime Modified;
        public bool Selected;
        public string Describe()
        {
            return Name + (HasPayload ? "  —  payload.bin present (" + StorageReportV1514.Fmt(Size) + ", " + Modified.ToString("yyyy-MM-dd HH:mm") + ")" : "  —  (empty)");
        }
    }

    public static class DongleSlotsV162
    {
        public static readonly string[] Standard = { "ATMOSPHERE_HEKATE", "REINX", "SXOS", "USER1", "USER2", "USER3" };

        // All standard slot folders that exist, plus any other top-level folder containing payload.bin (backup folders excluded).
        public static List<DongleSlotV162> ListSlots(string root)
        {
            var res = new List<DongleSlotV162>();
            try
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return res;
                var names = new List<string>();
                foreach (var std in Standard) if (Directory.Exists(Path.Combine(root, std))) names.Add(std);
                foreach (var d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    if (n.StartsWith("payload_backup_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (n.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) || n.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)) continue;
                    if (names.Any(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) continue;
                    if (File.Exists(Path.Combine(d, "payload.bin"))) names.Add(n);
                }
                foreach (var n in names)
                {
                    var slot = new DongleSlotV162 { Name = n, Path = Path.Combine(root, n) };
                    string p = Path.Combine(slot.Path, "payload.bin");
                    if (File.Exists(p)) { var fi = new FileInfo(p); slot.HasPayload = true; slot.Size = fi.Length; slot.Modified = fi.LastWriteTime; }
                    res.Add(slot);
                }
                var saved = DongleAutoSyncSettingV162.LoadSlots();
                foreach (var slot in res)
                {
                    if (saved != null) slot.Selected = saved.Any(x => string.Equals(x, slot.Name, StringComparison.OrdinalIgnoreCase));
                    else slot.Selected = slot.Name.Equals("USER1", StringComparison.OrdinalIgnoreCase) || slot.Name.IndexOf("HEKATE", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { }
            return res;
        }

        // Backs up and writes Hekate ONLY into the selected slot folders.
        public static string UpdateSelectedSlots(string root, IEnumerable<string> selectedSlots, string hekateBin)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return "No RCM dongle detected.";
            if (string.IsNullOrEmpty(hekateBin) || !File.Exists(hekateBin)) return "No Hekate payload available. Use Inject Payload to download the latest Hekate first.";
            var sel = (selectedSlots ?? new List<string>()).Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (sel.Count == 0) return "No dongle slots selected — tick at least one slot to update.";
            string bkDir = Path.Combine(root, "payload_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            int n = 0; var done = new List<string>();
            foreach (var slot in sel)
            {
                if (slot.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 || slot == "..") continue;
                string dir = Path.Combine(root, slot);
                Directory.CreateDirectory(dir);
                string dst = Path.Combine(dir, "payload.bin");
                if (File.Exists(dst))
                {
                    Directory.CreateDirectory(bkDir);
                    File.Copy(dst, Path.Combine(bkDir, slot + "_payload.bin.bak"), true);
                }
                File.Copy(hekateBin, dst, true);
                n++; done.Add(slot);
            }
            return "Updated " + n + " dongle payload slot(s) [" + string.Join(", ", done.ToArray()) + "] to " + Path.GetFileName(hekateBin) + (Directory.Exists(bkDir) ? " (previous payloads backed up in " + Path.GetFileName(bkDir) + ")" : "") + ".";
        }
    }

    public static class DongleAutoSyncV162
    {
        public const string NotPluggedInNote = "RCM dongle not plugged in — plug it in and use Tools → RCM Dongle to sync Hekate.";
        public static Func<string> HekateProviderForTest;   // tests: local fake Hekate .bin

        public static bool PushIncludesHekate(IEnumerable<string> pushedOkNames)
        {
            return pushedOkNames != null && pushedOkNames.Any(n => (n ?? "").IndexOf("hekate", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // Returns a note for the push summary ("" when the setting is off or Hekate was not part of the push).
        public static string RunAfterPush(IEnumerable<string> pushedOkNames)
        {
            try
            {
                if (!DongleAutoSyncSettingV162.Load()) return "";
                if (!PushIncludesHekate(pushedOkNames)) return "";
                if (Program.SelfTestRunV1422 && RcmDongleSyncV1514.RootsOverrideForTest == null) return "";   // never probe real drives in self-tests
                var dongles = RcmDongleSyncV1514.Detect();
                if (dongles.Count == 0) return NotPluggedInNote;
                string hekate = "";
                try { hekate = HekateProviderForTest != null ? HekateProviderForTest() : HekateFreshnessV158.EnsureLatestOrCached(null); } catch { }
                if (string.IsNullOrEmpty(hekate) || !File.Exists(hekate)) return "RCM dongle auto-sync skipped: no Hekate payload available.";
                var notes = new List<string>();
                foreach (var d in dongles)
                {
                    var slots = DongleSlotsV162.ListSlots(d.Root).Where(x => x.Selected).Select(x => x.Name).ToList();
                    notes.Add("RCM dongle " + d.Root + " — " + DongleSlotsV162.UpdateSelectedSlots(d.Root, slots, hekate));
                }
                return string.Join(" ", notes.ToArray());
            }
            catch (Exception ex) { return "RCM dongle auto-sync skipped: " + ex.Message; }
        }
    }

    public partial class MainWindow
    {
        // Runs the dongle auto-sync on a background thread (busy guard engaged) and appends its note to the push summary.
        internal void MaybeAutoSyncDongleAfterPushV162(IEnumerable<string> pushedOkNames, Action<string> appendNote)
        {
            if (EmulatorModeV200.On) return;   // v2.0.0
            var names = pushedOkNames == null ? new List<string>() : pushedOkNames.ToList();
            if (!DongleAutoSyncSettingV162.Load() || !DongleAutoSyncV162.PushIncludesHekate(names)) return;
            BeginSdWriteOperationV162("RCM dongle Hekate sync");
            Task.Factory.StartNew(() =>
            {
                string note = DongleAutoSyncV162.RunAfterPush(names);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { if (!string.IsNullOrEmpty(note)) { if (appendNote != null) appendNote(note); AppendLog(note); } }
                    finally { EndSdWriteOperationV162(); }
                }));
            });
        }

        internal static List<string> PushedOkNamesV162(PushResult res, List<PushItem> sel)
        {
            var names = new List<string>();
            try
            {
                if (res != null) foreach (var i in res.Items) if (i.State == "ok") names.Add(i.Name);
                if (names.Count == 0 && sel != null && res != null && res.Ok > 0) foreach (var s in sel) names.Add(s.Name);
            }
            catch { }
            return names;
        }
    }
}

namespace SwitchAutoUpdater
{
    // v1.6.2: which payload "Auto-inject when RCM is detected" sends.
    public sealed class AutoInjectPlanV162
    {
        public string Mode = "usb_tools";
        public string Path = "";
        public bool Patch;          // apply the 4-byte Hekate UMS SD-Card patch (only for Hekate USB Tools mode)
        public string Label = "";
        public string Error = "";   // non-empty: do not inject, show this message
    }

    public static class AutoInjectPayloadV162
    {
        public const string UsbTools = "usb_tools", Hekate = "hekate", Custom = "custom";
        public static Func<string> HekateProviderForTest;
        public static Func<string> CustomPickerHookForTest;   // self-tests: path chosen in the .bin dialog ("" = cancelled)

        public static string DisplayName(string mode, string custom)
        {
            if (mode == Hekate) return "Hekate";
            if (mode == Custom) return string.IsNullOrEmpty(custom) ? "Custom .bin (none chosen)" : System.IO.Path.GetFileName(custom);
            bool usb = true;
            try { usb = PayloadInjector.UseUsbToolsModeV1512(); } catch { }
            return usb ? "Hekate USB Tools" : "Hekate";
        }

        // Pure decision (testable): custom .bin is always sent raw, never UMS-patched.
        public static AutoInjectPlanV162 Plan(string mode, string custom, string hekatePath, bool usbToolsMode)
        {
            var p = new AutoInjectPlanV162 { Mode = mode ?? UsbTools };
            if (p.Mode == Custom)
            {
                p.Path = custom ?? "";
                p.Patch = false;
                p.Label = string.IsNullOrEmpty(custom) ? "Custom .bin" : System.IO.Path.GetFileName(custom);
                if (string.IsNullOrEmpty(custom)) p.Error = "Auto-inject skipped: no custom .bin payload is chosen. Click Choose Auto-Inject Payload\u2026 to pick one.";
                else if (!System.IO.File.Exists(custom)) p.Error = "Auto-inject skipped: the saved custom payload " + custom + " no longer exists. Click Choose Auto-Inject Payload\u2026 to pick another .bin.";
                return p;
            }
            p.Path = hekatePath ?? "";
            if (p.Mode == Hekate) { p.Patch = false; p.Label = "Hekate"; }
            else { p.Mode = UsbTools; p.Patch = usbToolsMode; p.Label = usbToolsMode ? "Hekate USB Tools" : "Hekate"; }
            if (p.Path.Length == 0 || !System.IO.File.Exists(p.Path)) p.Error = "Could not download a Hekate .bin payload. Check your internet connection or use Inject Payload to browse for a .bin.";
            return p;
        }
    }

    public partial class MainWindow
    {
        TextBlock autoInjectPayloadLabelV162;
        Button autoInjectChooseBtnV162;
        public TextBlock AutoInjectPayloadLabelForTestV162 { get { return autoInjectPayloadLabelV162; } }
        public Button AutoInjectChooseButtonForTestV162 { get { return autoInjectChooseBtnV162; } }
        public string LastAutoInjectPlanForTestV162 = "";

        internal void RefreshAutoInjectPayloadLabelV162()
        {
            if (autoInjectPayloadLabelV162 == null) return;
            string mode = AutoInjectSettingV159.LoadMode(), custom = AutoInjectSettingV159.LoadCustomPath();
            autoInjectPayloadLabelV162.Text = "Payload: " + AutoInjectPayloadV162.DisplayName(mode, custom);
            bool missing = mode == AutoInjectPayloadV162.Custom && (string.IsNullOrEmpty(custom) || !System.IO.File.Exists(custom));
            autoInjectPayloadLabelV162.Foreground = new SolidColorBrush(missing ? Color.FromRgb(0xFF, 0xB8, 0x4D) : Color.FromRgb(0x3D, 0xD6, 0x8C));
            autoInjectPayloadLabelV162.ToolTip = mode == AutoInjectPayloadV162.Custom && !string.IsNullOrEmpty(custom) ? custom : "Payload sent automatically when RCM is detected (when auto-inject is checked).";
        }

        public void RefreshAutoInjectPayloadLabelForTestV162() { RefreshAutoInjectPayloadLabelV162(); }
        public void SetAutoInjectPayloadV162(string mode, string custom)
        {
            AutoInjectSettingV159.SavePayload(mode, custom ?? AutoInjectSettingV159.LoadCustomPath());
            RefreshAutoInjectPayloadLabelV162();
            AutoInjectSyncV165.Raise();   // v1.6.5: keep Settings in sync
        }

        void ShowAutoInjectPayloadMenuV162()
        {
            var menu = new ContextMenu { PlacementTarget = autoInjectChooseBtnV162, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            string cur = AutoInjectSettingV159.LoadMode();
            string hv2226 = Payloads.CurrentHekateVersionV2226();
            string hvTag = hv2226.Length > 0 ? " (" + hv2226 + ")" : "";
            var a = new MenuItem { Header = "Hekate USB Tools" + hvTag, IsCheckable = true, IsChecked = cur == AutoInjectPayloadV162.UsbTools, ToolTip = "Latest Hekate" + hvTag + " with the Hekate UMS SD-Card patch (same as Inject Hekate USB SD Tool)." };
            a.Click += (s, e) => SetAutoInjectPayloadV162(AutoInjectPayloadV162.UsbTools, null);
            var b = new MenuItem { Header = "Hekate (Standard)" + hvTag, IsCheckable = true, IsChecked = cur == AutoInjectPayloadV162.Hekate, ToolTip = "Latest Hekate" + hvTag + ", unpatched." };
            b.Click += (s, e) => SetAutoInjectPayloadV162(AutoInjectPayloadV162.Hekate, null);
            var c = new MenuItem { Header = "Custom .bin payload\u2026", IsCheckable = true, IsChecked = cur == AutoInjectPayloadV162.Custom, ToolTip = "Inject a chosen .bin file raw (never patched)." };
            c.Click += (s, e) => ChooseCustomAutoInjectPayloadV162();
            menu.Items.Add(a); menu.Items.Add(b); menu.Items.Add(c);
            if (Program.SelfTestRunV1422) { AutoInjectMenuForTestV162 = menu; return; }
            menu.IsOpen = true;
        }
        public ContextMenu AutoInjectMenuForTestV162;

        public void ChooseCustomAutoInjectPayloadV162()
        {
            string picked = "";
            if (AutoInjectPayloadV162.CustomPickerHookForTest != null) picked = AutoInjectPayloadV162.CustomPickerHookForTest() ?? "";
            else
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose the custom payload .bin to auto-inject", Filter = "Payload files (*.bin)|*.bin|All files (*.*)|*.*", CheckFileExists = true };
                string cur = AutoInjectSettingV159.LoadCustomPath();
                try { if (!string.IsNullOrEmpty(cur) && System.IO.File.Exists(cur)) dlg.InitialDirectory = System.IO.Path.GetDirectoryName(cur); } catch { }
                if (dlg.ShowDialog() == true) picked = dlg.FileName;
            }
            if (picked.Length == 0) return;
            SetAutoInjectPayloadV162(AutoInjectPayloadV162.Custom, picked);
        }

        // Auto-inject entry point: sends the configured payload.
        void StartAutoInjectV162()
        {
            string mode = AutoInjectSettingV159.LoadMode();
            if (mode == AutoInjectPayloadV162.UsbTools) { StartQuickInjectV158(); return; }   // unchanged Hekate USB Tools behavior
            if (emptyRcmQuickBusyV158) return;
            var dev = emptyRcmDeviceV157;
            if (dev == null || !RcmDriverStates.IsReady(dev.Driver)) return;
            string custom = AutoInjectSettingV159.LoadCustomPath();
            if (mode == AutoInjectPayloadV162.Custom && (string.IsNullOrEmpty(custom) || !System.IO.File.Exists(custom)))
            {
                var bad = AutoInjectPayloadV162.Plan(mode, custom, "", false);
                LastAutoInjectPlanForTestV162 = bad.Mode + " error";
                emptyRcmDetailV157.Text = "\u2717 " + bad.Error;
                emptyRcmDetailV157.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                RefreshAutoInjectPayloadLabelV162();
                return;
            }
            string label = mode == AutoInjectPayloadV162.Custom ? System.IO.Path.GetFileName(custom) : "Hekate";
            emptyRcmQuickBusyV158 = true;
            SetQuickInjectEnabledV158(false);
            emptyRcmInjectBtnV157.IsEnabled = false;
            emptyRcmDetailV157.Text = "Preparing " + label + "\u2026";
            emptyRcmDetailV157.Foreground = new SolidColorBrush(Color.FromRgb(0xA4, 0xAC, 0xBE));
            Task.Factory.StartNew(() =>
            {
                string hekate = "";
                if (mode != AutoInjectPayloadV162.Custom)
                {
                    try { hekate = AutoInjectPayloadV162.HekateProviderForTest != null ? AutoInjectPayloadV162.HekateProviderForTest() : HekateFreshnessV158.EnsureLatestOrCached(null); } catch { }
                }
                var plan = AutoInjectPayloadV162.Plan(mode, custom, hekate, false);
                LastAutoInjectPlanForTestV162 = plan.Mode + " patch=" + plan.Patch + " " + plan.Path;
                InjectResult res;
                if (plan.Error.Length > 0) res = new InjectResult { Ok = false, Message = plan.Error };
                else res = PayloadInjector.Inject(plan.Path, msg => Dispatcher.BeginInvoke(new Action(() => { emptyRcmDetailV157.Text = msg; })));   // raw, never UMS-patched
                var rr = res ?? new InjectResult { Ok = false, Message = "Injection failed." };
                Dispatcher.BeginInvoke(new Action(() => FinishQuickInjectV158(rr, mode == AutoInjectPayloadV162.Custom ? "custom" : "hekate", plan.Path, label)));
            });
        }
    }
}
