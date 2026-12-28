// v1.5.1: multi-source Switch target picker.
// When more than one Switch source is available at the same time (e.g. a Switch SD card plugged into the PC AND a Switch
// reachable over Wi-Fi FTP, or two Switch SD cards), the app asks which target to work with in a dark-glass
// "Select Switch Target" dialog instead of silently guessing. The choice is remembered for the session and every
// SwitchScanner.OpenSource call (scans, pushes, toggles, installs, fingerprinting ...) honours it while that source is still
// available. The header connection label names the source explicitly: "SD Card (D:\)" vs "Switch Wi-Fi (IP)".
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed class SwitchTargetV151
    {
        public string Kind = "";        // "sd" | "ftp"
        public string SdRoot = "";      // sd only, e.g. "D:\\"
        public string FtpEndpoint = ""; // ftp only, "ip:port"

        public string Key
        {
            get { return Kind == "sd" ? "sd:" + SwitchTargetPickerV151.NormRoot(SdRoot).ToUpperInvariant() : "ftp:" + FtpEndpoint; }
        }

        public string Label
        {
            get
            {
                if (Kind == "sd") return "SD Card (" + SwitchTargetPickerV151.NormRoot(SdRoot) + ")";
                string ip = FtpEndpoint ?? "";
                int c = ip.LastIndexOf(':');
                if (c > 0) ip = ip.Substring(0, c);
                return "Switch Wi-Fi (" + ip + ")";
            }
        }

        public string Detail
        {
            get { return Kind == "sd" ? "Switch microSD card in this PC (card reader or Hekate USB mount)" : "Switch over Wi-Fi FTP (ftpsrv)"; }
        }

        public static SwitchTargetV151 Sd(string root) { return new SwitchTargetV151 { Kind = "sd", SdRoot = SwitchTargetPickerV151.NormRoot(root) }; }
        public static SwitchTargetV151 Ftp(string endpoint) { return new SwitchTargetV151 { Kind = "ftp", FtpEndpoint = endpoint ?? "" }; }
    }

    public static class SwitchTargetPickerV151
    {
        static readonly object Gate = new object();
        static SwitchTargetV151 selected;
        static string declinedSignature = "";
        static bool dialogOpen;

        // Test hooks
        public static Func<List<SwitchTargetV151>> DetectHookForTest = null;
        public static Func<List<SwitchTargetV151>, SwitchTargetV151> PromptHookForTest = null;
        public static bool ForcePromptForTest = false;
        public static int PromptsShownForTest = 0;
        public static List<SwitchTargetV151> LastPromptChoicesForTest = null;
        public static SelectSwitchTargetDialogV151 LastDialogForTest = null;

        public static string NormRoot(string root)
        {
            string r = (root ?? "").Trim().TrimEnd('\\', '/');
            if (r.Length == 0) return "";
            return r + "\\";
        }

        public static SwitchTargetV151 Selected { get { lock (Gate) return selected; } }

        public static void Select(SwitchTargetV151 t)
        {
            lock (Gate) { selected = t; if (t != null) declinedSignature = ""; }
        }

        public static void ResetForTest() { lock (Gate) { selected = null; declinedSignature = ""; } PromptsShownForTest = 0; LastPromptChoicesForTest = null; }

        static bool PromptAllowed()
        {
            if (ForcePromptForTest) return true;
            if (PromptHookForTest != null) return true;
            if (Program.SelfTestRunV1422) return false;
            try { return Application.Current != null; } catch { return false; }
        }

        // SD drives that look like Switch SD cards (respects a configured SD drive first).
        public static List<string> FindSdRoots(AppSettings s)
        {
            var res = new List<string>();
            try
            {
                if (s != null && !string.IsNullOrEmpty(s.SdDrive) && LocalSdFs.LooksLikeSwitchSd(s.SdDrive)) res.Add(NormRoot(s.SdDrive));
                foreach (string d in LocalSdFs.FindSwitchSdDrives())
                {
                    string n = NormRoot(d);
                    if (!res.Exists(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) res.Add(n);
                }
            }
            catch { }
            return res;
        }

        // Wi-Fi FTP endpoint if the Switch answers (fast TCP probe, no login). "" when not reachable.
        public static string ProbeFtpEndpoint(AppSettings s, string lastIp)
        {
            try
            {
                int port = s != null && s.FtpPort > 0 ? s.FtpPort : 5000;
                string host = "";
                if (s != null && !string.IsNullOrEmpty(s.FtpHost)) host = s.FtpHost;
                if (host.Length == 0 && !string.IsNullOrEmpty(lastIp)) host = lastIp;
                if (host.Length == 0) { try { host = Heartbeat.CachedIp() ?? ""; } catch { } }
                if (host.Length == 0) return "";
                return ConnProbeTcp(host, port) ? host + ":" + port : "";
            }
            catch { return ""; }
        }

        static bool ConnProbeTcp(string host, int port)
        {
            System.Net.Sockets.TcpClient c = null;
            try
            {
                c = new System.Net.Sockets.TcpClient();
                var ar = c.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(900)) return false;
                c.EndConnect(ar);
                return c.Connected;
            }
            catch { return false; }
            finally { try { if (c != null) c.Close(); } catch { } }
        }

        // All currently available sources: SD cards first, then Wi-Fi.
        public static List<SwitchTargetV151> Detect(AppSettings s, string mode, string lastIp)
        {
            if (DetectHookForTest != null) return DetectHookForTest() ?? new List<SwitchTargetV151>();
            var list = new List<SwitchTargetV151>();
            string m = (mode ?? "auto").ToLowerInvariant();
            if (m != "ftp") foreach (string r in FindSdRoots(s)) list.Add(SwitchTargetV151.Sd(r));
            if (m != "sd")
            {
                string ep = ProbeFtpEndpoint(s, lastIp);
                if (ep.Length > 0) list.Add(SwitchTargetV151.Ftp(ep));
            }
            return list;
        }

        static string Signature(List<SwitchTargetV151> l)
        {
            var keys = new List<string>();
            foreach (var t in l) keys.Add(t.Key);
            keys.Sort(StringComparer.Ordinal);
            return string.Join("|", keys.ToArray());
        }

        public static bool ContainsKey(List<SwitchTargetV151> l, SwitchTargetV151 t)
        {
            if (t == null) return false;
            foreach (var x in l) if (x.Key == t.Key) return true;
            // FTP endpoint may change port formatting; match by host.
            if (t.Kind == "ftp") foreach (var x in l) if (x.Kind == "ftp") return true;
            return false;
        }

        // True when the user should be asked: 2+ sources and no still-available selection.
        public static bool NeedsChoice(List<SwitchTargetV151> available)
        {
            if (available == null || available.Count < 2) return false;
            var sel = Selected;
            return !(sel != null && ContainsKey(available, sel));
        }

        // Shows the picker if needed. Returns the selected target (may be null).
        public static SwitchTargetV151 EnsureChoice(List<SwitchTargetV151> available, Window owner)
        {
            if (!NeedsChoice(available)) return Selected;
            if (!PromptAllowed()) return Selected;
            string sig = Signature(available);
            lock (Gate) { if (declinedSignature == sig || dialogOpen) return selected; dialogOpen = true; }
            SwitchTargetV151 pick = null;
            try
            {
                PromptsShownForTest++;
                LastPromptChoicesForTest = available;
                if (PromptHookForTest != null) pick = PromptHookForTest(available);
                else
                {
                    var disp = Application.Current.Dispatcher;
                    if (disp.CheckAccess()) pick = ShowDialog(available, owner);
                    else pick = (SwitchTargetV151)disp.Invoke(new Func<SwitchTargetV151>(() => ShowDialog(available, owner)));
                }
            }
            catch { pick = null; }
            finally { lock (Gate) { dialogOpen = false; } }
            if (pick != null) Select(pick);
            else lock (Gate) { declinedSignature = sig; }
            return Selected;
        }

        static SwitchTargetV151 ShowDialog(List<SwitchTargetV151> available, Window owner)
        {
            var dlg = new SelectSwitchTargetDialogV151(available, Selected);
            LastDialogForTest = dlg;
            try
            {
                Window o = owner;
                if (o == null && Application.Current != null)
                    foreach (Window w in Application.Current.Windows) if (w.IsActive && w.IsVisible) { o = w; break; }
                if (o != null && o.IsVisible) { dlg.Owner = o; dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            }
            catch { }
            bool? ok = dlg.ShowDialog();
            return ok == true ? dlg.SelectedTarget : null;
        }

        // Called from SwitchScanner.OpenSource. Returns an opened source when a target is selected / chosen, else null
        // (caller falls back to the normal auto logic).
        public static ISwitchFs TryOpenChosen(AppSettings s, string modeOverride, List<string> log, out string kind)
        {
            kind = "";
            try
            {
                if (modeOverride != null && (modeOverride.StartsWith("sd:", StringComparison.OrdinalIgnoreCase))) return null;   // explicit path
                string mode = (modeOverride ?? (s != null ? s.ConnectionMode : null) ?? "auto").ToLowerInvariant();
                if (mode != "auto" && mode != "sd" && mode != "ftp") return null;
                var avail = Detect(s, mode, "");
                if (avail.Count == 0) return null;
                EnsureChoice(avail, null);
                var sel = Selected;
                if (sel == null || !ContainsKey(avail, sel)) return null;
                if (sel.Kind == "sd")
                {
                    foreach (var a in avail)
                        if (a.Kind == "sd" && a.Key == sel.Key && LocalSdFs.LooksLikeSwitchSd(a.SdRoot))
                        {
                            kind = "sd";
                            if (log != null) log.Add("Using selected target " + a.Label + ".");
                            return new LocalSdFs(a.SdRoot);
                        }
                    return null;
                }
                if (sel.Kind == "ftp" && mode != "sd")
                {
                    var l = log ?? new List<string>();
                    var ftp = SwitchConnector.FindFtp(s, l);
                    if (ftp != null) { kind = "ftp"; l.Add("Using selected target " + SwitchTargetV151.Ftp(ftp.Ip + ":" + ftp.Port).Label + "."); return ftp; }
                }
            }
            catch { }
            return null;
        }
    }

    // Dark-glass "Select Switch Target" dialog.
    public class SelectSwitchTargetDialogV151 : Window
    {
        public const string DialogTitle = "Select Switch Target";
        readonly List<RadioButton> radios = new List<RadioButton>();
        readonly List<SwitchTargetV151> targets;
        public SwitchTargetV151 SelectedTarget { get; private set; }
        public List<RadioButton> RadiosForTest { get { return radios; } }
        public Button UseButtonForTest { get; private set; }

        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));

        public SelectSwitchTargetDialogV151(List<SwitchTargetV151> choices, SwitchTargetV151 current)
        {
            targets = choices ?? new List<SwitchTargetV151>();
            Title = DialogTitle;
            Width = 480; SizeToContent = SizeToContent.Height; MinWidth = 420;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            UiThemeV1423.ApplyToWindow(this);

            var root = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            root.Children.Add(new TextBlock { Text = DialogTitle, FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock
            {
                Text = "More than one Switch source is available right now. Choose which one to work with:",
                Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10)
            });
            bool any = false;
            foreach (var t in targets)
            {
                var card = new Border { Background = Panel, CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x33, 0x42)), BorderThickness = new Thickness(1) };
                var sp = new StackPanel();
                var rb = new RadioButton { GroupName = "switchTargetV151", Foreground = Fg, FontWeight = FontWeights.SemiBold, FontSize = 13, Content = t.Label, Cursor = Cursors.Hand };
                if (current != null && current.Key == t.Key) { rb.IsChecked = true; any = true; }
                sp.Children.Add(rb);
                sp.Children.Add(new TextBlock { Text = t.Detail, Foreground = Muted, FontSize = 11.5, Margin = new Thickness(20, 2, 0, 0) });
                card.Child = sp;
                var rbRef = rb;
                card.MouseLeftButtonUp += (s, e) => rbRef.IsChecked = true;
                radios.Add(rb);
                root.Children.Add(card);
            }
            if (!any && radios.Count > 0) radios[0].IsChecked = true;

            var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            var use = new Button { Content = "Use Selected Target", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0), Foreground = Fg, Background = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF)), BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, IsDefault = true };
            use.Click += (s, e) =>
            {
                for (int i = 0; i < radios.Count; i++) if (radios[i].IsChecked == true) SelectedTarget = targets[i];
                DialogResult = SelectedTarget != null;
            };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 5, 14, 5), Foreground = Fg, Background = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33)), BorderThickness = new Thickness(0), IsCancel = true };
            UseButtonForTest = use;
            nav.Children.Add(use); nav.Children.Add(cancel);
            root.Children.Add(nav);
            Content = root;
        }
    }
}

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        int targetCheckFlightV151;
        string lastTargetSignatureV151 = "";
        public string LastTargetSignatureForTestV151 { get { return lastTargetSignatureV151; } }

        // v1.5.1: detect all Switch sources off the UI thread; when 2+ exist and none is chosen, ask the user.
        internal void CheckMultiSourceTargetsV151(bool allowPrompt)
        {
            if (EmulatorModeV200.On) return;   // v2.0.0
            if (isTestMode || Program.SelfTestRunV1422) return;
            if (System.Threading.Interlocked.CompareExchange(ref targetCheckFlightV151, 1, 0) != 0) return;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                List<SwitchTargetV151> avail = null;
                try { avail = SwitchTargetPickerV151.Detect(AppSettings.Load(), "auto", lastKnownIp); } catch { avail = null; }
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (avail == null) return;
                            ApplyMultiSourceTargetsV151(avail, allowPrompt);
                        }
                        finally { System.Threading.Interlocked.Exchange(ref targetCheckFlightV151, 0); }
                    }));
                }
                catch { System.Threading.Interlocked.Exchange(ref targetCheckFlightV151, 0); }
            });
        }

        internal void ApplyMultiSourceTargetsV151(List<SwitchTargetV151> avail, bool allowPrompt)
        {
            var sel = SwitchTargetPickerV151.Selected;
            if (sel != null && !SwitchTargetPickerV151.ContainsKey(avail, sel)) SwitchTargetPickerV151.Select(null);   // chosen source went away
            if (allowPrompt && SwitchTargetPickerV151.NeedsChoice(avail) && !busy && !scanLoading)
            {
                SwitchTargetPickerV151.EnsureChoice(avail, this);
                var now = SwitchTargetPickerV151.Selected;
                if (now != null)
                {
                    scanModeOverride = null;
                    RunUniversalScan("Switch target selected: " + now.Label, null, true);
                }
            }
            UpdateTargetSwitcherV151(avail);
        }

        // Small "⇄ Switch Target" link next to the connection label, shown while 2+ sources are available.
        Button targetSwitchBtnV151;
        internal void UpdateTargetSwitcherV151(List<SwitchTargetV151> avail)
        {
            try
            {
                if (linkText == null) return;
                var linkHostV166 = HeaderTextHostV166(linkText);   // v1.6.6: marquee viewport sits where linkText used to be
                var panel = linkHostV166.Parent as Panel;
                if (panel == null) return;
                if (targetSwitchBtnV151 == null)
                {
                    targetSwitchBtnV151 = new Button
                    {
                        Content = "⇄ Change Target",
                        FontSize = 10.5,
                        Padding = new Thickness(6, 0, 6, 0),
                        Margin = new Thickness(6, 0, 0, 0),
                        Height = 18,
                        VerticalAlignment = VerticalAlignment.Center,
                        Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE)),
                        Background = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33)),
                        BorderThickness = new Thickness(0),
                        Cursor = System.Windows.Input.Cursors.Hand,
                        Visibility = Visibility.Collapsed,
                        ToolTip = "More than one Switch source is available (SD card / Wi-Fi). Choose which one to work with."
                    };
                    targetSwitchBtnV151.Click += (s, e) =>
                    {
                        System.Threading.Tasks.Task.Factory.StartNew(() =>
                        {
                            List<SwitchTargetV151> a = null;
                            try { a = SwitchTargetPickerV151.Detect(AppSettings.Load(), "auto", lastKnownIp); } catch { }
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (a == null || a.Count < 2) { UpdateTargetSwitcherV151(a ?? new List<SwitchTargetV151>()); return; }
                                var dlg = new SelectSwitchTargetDialogV151(a, SwitchTargetPickerV151.Selected) { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                                if (dlg.ShowDialog() == true && dlg.SelectedTarget != null)
                                {
                                    SwitchTargetPickerV151.Select(dlg.SelectedTarget);
                                    RunUniversalScan("Switch target selected: " + dlg.SelectedTarget.Label, null, true);
                                }
                            }));
                        });
                    };
                    int idx = panel.Children.IndexOf(linkHostV166);
                    panel.Children.Insert(idx + 1, targetSwitchBtnV151);
                }
                bool multi = avail != null && avail.Count >= 2;
                targetSwitchBtnV151.Visibility = multi && !EmulatorModeV200.On ? Visibility.Visible : Visibility.Collapsed;
            }
            catch { }
        }
        public Button TargetSwitchButtonForTestV151 { get { return targetSwitchBtnV151; } }
    }
}
