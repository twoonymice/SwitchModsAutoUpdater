// v1.5.8: remembers the last successfully injected payload (last_payload.json in the app folder) and adds the adaptive
// quick-inject button ("Inject Hekate" / "Inject <CustomName>") beside Inject Payload in the offline RCM detector panel.
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed class LastPayloadV158
    {
        public string Kind = "hekate";      // "hekate" | "custom"
        public string Path = "";
        public string DisplayName = "";

        public static string FilePath { get { return System.IO.Path.Combine(Program.BaseDir ?? ".", "last_payload.json"); } }
        public static string OverridePathForTest;

        static string StorePath { get { return OverridePathForTest ?? FilePath; } }

        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
        static string Unesc(string s) { return (s ?? "").Replace("\\\"", "\"").Replace("\\\\", "\\"); }

        public static LastPayloadV158 Load()
        {
            try
            {
                string p = StorePath;
                if (!File.Exists(p)) return null;
                string t = File.ReadAllText(p, Encoding.UTF8);
                var r = new LastPayloadV158();
                var m = Regex.Match(t, "\"kind\"\\s*:\\s*\"([^\"]*)\""); if (m.Success) r.Kind = m.Groups[1].Value;
                m = Regex.Match(t, "\"path\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""); if (m.Success) r.Path = Unesc(m.Groups[1].Value);
                m = Regex.Match(t, "\"displayName\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""); if (m.Success) r.DisplayName = Unesc(m.Groups[1].Value);
                return r;
            }
            catch { return null; }
        }

        public static void Save(LastPayloadV158 r)
        {
            try
            {
                string json = "{\n  \"kind\": \"" + Esc(r.Kind) + "\",\n  \"path\": \"" + Esc(r.Path) + "\",\n  \"displayName\": \"" + Esc(r.DisplayName) + "\"\n}\n";
                File.WriteAllText(StorePath, json, new UTF8Encoding(false));
            }
            catch { }
        }

        public static bool IsHekatePath(string path)
        {
            string n = "";
            try { n = System.IO.Path.GetFileName(path ?? ""); } catch { }
            return n.StartsWith("hekate", StringComparison.OrdinalIgnoreCase);
        }

        // Record a successful injection. Hekate (by kind or file name) resets the quick button to "Inject Hekate".
        public static void RecordSuccess(string kind, string path)
        {
            var r = new LastPayloadV158();
            if (string.Equals(kind, "hekate", StringComparison.OrdinalIgnoreCase) || IsHekatePath(path) || string.IsNullOrEmpty(path))
            {
                r.Kind = "hekate"; r.Path = path ?? ""; r.DisplayName = "Hekate";
            }
            else
            {
                r.Kind = "custom"; r.Path = path; r.DisplayName = FriendlyName(path);
            }
            Save(r);
            try { var h = Changed; if (h != null) h(); } catch { }
        }

        public static event Action Changed;

        public static string FriendlyName(string path)
        {
            string n = "";
            try { n = System.IO.Path.GetFileNameWithoutExtension(path ?? ""); } catch { }
            if (n.Length > 22) n = n.Substring(0, 21).TrimEnd() + "\u2026";
            return n;
        }

        // The custom payload to offer, or null when the quick button should fall back to Hekate.
        public static LastPayloadV158 CustomToOffer()
        {
            var r = Load();
            if (r == null || r.Kind != "custom" || string.IsNullOrEmpty(r.Path)) return null;
            try { if (!File.Exists(r.Path)) return null; } catch { return null; }
            if (string.IsNullOrEmpty(r.DisplayName)) r.DisplayName = FriendlyName(r.Path);
            return r;
        }
    }

    public partial class MainWindow
    {
        Button emptyRcmQuickBtnV158;
        bool emptyRcmQuickBusyV158;
        public void RefreshQuickInjectLabelForTestV158() { RefreshQuickInjectLabelV158(); }
        public Button EmptyRcmQuickButtonForTestV158 { get { return emptyRcmQuickBtnV158; } }
        public InjectResult LastQuickInjectResultForTestV158 { get; private set; }

        void AddQuickInjectButtonV158(StackPanel btnRow)
        {
            emptyRcmQuickBtnV158 = MakeEmptyRcmButtonV157("", Color.FromRgb(0x2E, 0xB8, 0x6B));
            emptyRcmQuickBtnV158.Content = MakeGiantTwoLineContentV164(UsbSdToolLabelV164, UsbSdToolSubtitleV164, out usbSdTitleV164, out usbSdSubV164);   // v1.6.4
            emptyRcmQuickBtnV158.MinWidth = 200;   // v1.6.4: fits "Inject Hekate USB SD Tool" + subtitle
            emptyRcmQuickBtnV158.Padding = new Thickness(8, 8, 8, 8);
            emptyRcmQuickBtnV158.Margin = new Thickness(0, 0, 12, 0);   // v1.5.14: side by side with the restored giant Inject Payload
            emptyRcmQuickBtnV158.Template = MakeEjectTemplateSharedV155();
            ToolTipService.SetShowOnDisabled(emptyRcmQuickBtnV158, true);
            emptyRcmQuickBtnV158.Click += (s, e) => StartQuickInjectV158();
            btnRow.Children.Insert(0, emptyRcmQuickBtnV158);
            AddStandardInjectButtonV164(btnRow);   // v1.6.4: middle giant "Inject Hekate (Standard)" button
            LastPayloadV158.Changed += () => { try { Dispatcher.BeginInvoke(new Action(() => RefreshQuickInjectLabelV158())); } catch { } };
            RefreshQuickInjectLabelV158();
        }

        // v1.5.12: the offline panel button is locked to "Inject Hekate USB Tools" (never adapts to last_payload.json).
        internal void RefreshQuickInjectLabelV158()
        {
            if (emptyRcmQuickBtnV158 == null || emptyRcmQuickBusyV158) return;
            bool usbV1512 = PayloadInjector.UseUsbToolsModeV1512();
            // v1.6.4: locked two-line label "Inject Hekate USB SD Tool" / "(Access SD card via USB)" (nyx.bin fallback only changes what is sent).
            if (usbSdTitleV164 != null) usbSdTitleV164.Text = UsbSdToolLabelV164;
            emptyRcmQuickBtnV158.ToolTip = usbV1512
                ? "One-click inject the latest Hekate payload (downloaded automatically if needed) and boot straight into Hekate USB Tools \u2192 SD Card (access the SD card via USB)."
                : "One-click inject the latest Hekate payload (downloaded automatically if needed). The mounted SD card has no bootloader/sys/nyx.bin, so standard unpatched Hekate is sent.";
        }

        void SetQuickInjectEnabledV158(bool ready)
        {
            if (emptyRcmQuickBtnV158 == null) return;
            bool on = ready && !emptyRcmQuickBusyV158;
            emptyRcmQuickBtnV158.Visibility = Visibility.Visible;
            emptyRcmQuickBtnV158.IsEnabled = on;
            emptyRcmQuickBtnV158.Background = on ? EmptyRcmGreenV157 : EmptyRcmGrayBgV157;
            emptyRcmQuickBtnV158.Foreground = on ? Brushes.White : EmptyRcmGrayFgV157;
            emptyRcmQuickBtnV158.Cursor = on ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
            SetGiantSubtitleColorV164(usbSdSubV164, on);   // v1.6.4
        }

        void StartQuickInjectV158()
        {
            if (emptyRcmQuickBusyV158) return;
            var dev = emptyRcmDeviceV157;
            if (dev == null || !RcmDriverStates.IsReady(dev.Driver)) return;
            bool usbV1512 = PayloadInjector.UseUsbToolsModeV1512();   // v1.5.12: fall back to unpatched Hekate only if a mounted SD lacks nyx.bin
            string label = usbV1512 ? "Hekate USB Tools" : "Hekate";
            emptyRcmQuickBusyV158 = true;
            SetQuickInjectEnabledV158(false);
            emptyRcmInjectBtnV157.IsEnabled = false;
            if (emptyRcmStandardBtnV164 != null) emptyRcmStandardBtnV164.IsEnabled = false;   // v1.6.4
            emptyRcmDetailV157.Text = "Checking for updates\u2026";
            emptyRcmDetailV157.Foreground = new SolidColorBrush(Color.FromRgb(0xA4, 0xAC, 0xBE));
            Task.Factory.StartNew(() =>
            {
                string path = HekateFreshnessV158.EnsureLatestOrCached(null);   // v1.5.8: latest Hekate, cached fallback offline
                InjectResult res;
                if (path.Length == 0)
                    res = new InjectResult { Ok = false, Message = "Could not download a Hekate .bin payload. Check your internet connection or use Inject Payload to browse for a .bin." };
                else
                    res = usbV1512 ? PayloadInjector.InjectHekateUsbSd(path, msg => Dispatcher.BeginInvoke(new Action(() => { emptyRcmDetailV157.Text = msg; }))) : PayloadInjector.Inject(path, msg => Dispatcher.BeginInvoke(new Action(() => { emptyRcmDetailV157.Text = msg; })));
                var rr = res ?? new InjectResult { Ok = false, Message = "Injection failed." };
                Dispatcher.BeginInvoke(new Action(() => FinishQuickInjectV158(rr, "hekate", path, label)));
            });
        }

        void FinishQuickInjectV158(InjectResult res, string kind, string path, string label)
        {
            emptyRcmQuickBusyV158 = false;
            LastQuickInjectResultForTestV158 = res;
            if (res.Ok) LastPayloadV158.RecordSuccess(kind, path);
            RefreshQuickInjectLabelV158();
            ApplyEmptyRcmStateV157(emptyRcmDeviceV157);
            if (res.Ok)
            {
                emptyRcmDetailV157.Text = "\u2713 " + label + " injected. " + res.Message;
                emptyRcmDetailV157.Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
            }
            else
            {
                emptyRcmDetailV157.Text = "\u2717 " + label + " injection failed: " + res.Message;
                emptyRcmDetailV157.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
            }
            PollEmptyRcmV157(true);
        }

        public InjectResult QuickInjectSyncForTestV158()
        {
            string path = HekateFreshnessV158.EnsureLatestOrCached(null);   // v1.5.12: always Hekate USB Tools
            bool usbT = PayloadInjector.UseUsbToolsModeV1512();
            InjectResult res = path.Length == 0 ? new InjectResult { Ok = false, Message = "No payload." } : (usbT ? PayloadInjector.InjectHekateUsbSd(path, null) : PayloadInjector.Inject(path, null));
            FinishQuickInjectV158(res, "hekate", path, usbT ? "Hekate USB Tools" : "Hekate");
            return res;
        }
    }
}

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public TextBlock FwBadgeForTestV158 { get { return fwBadgeText; } }
        public TextBlock SsbuBadgeForTestV158 { get { return ssbuBadgeText; } }
        public TextBlock HeartbeatTextForTestV158 { get { return hbText; } }
        public void UpdateVersionBadgesForTestV158(ConsoleVersions cv) { UpdateVersionBadges(cv); }
        // Applies the same heartbeat result mapping as RefreshHeartbeatAsync (r: 1 = Smash running, 0 = off, <0 = unknown).
        // v1.5.14 colors: green = Smash off (safe), orange = unknown / heartbeat unavailable, red = not reachable or Smash running.
        internal void ApplyHeartbeatResultV158(bool online, int r)
        {
            if (EmulatorModeV200.On) { UpdateEmulatorRunningV200(); return; }   // v2.0.0
            if (!online) { hbText.Text = "Smash heartbeat: unknown"; hbText.ToolTip = "Smash heartbeat unknown — Switch not reachable"; hbText.Foreground = Red; }
            else if (r < 0) { hbText.Text = "Smash heartbeat: unknown"; hbText.ToolTip = "Smash heartbeat unavailable"; hbText.Foreground = Amber; }
            else if (r == 1) { hbText.Text = "Smash heartbeat: Smash running"; hbText.ToolTip = "Smash is running — plugin push paused"; hbText.Foreground = Red; }
            else { hbText.Text = "Smash heartbeat: safe"; hbText.ToolTip = "Home Menu — safe to push"; hbText.Foreground = Green; }
            UpdateSmashBallFlamesV180();
        }
    }
}

namespace SwitchAutoUpdater
{
    // v1.5.8: before injecting Hekate, check GitHub for the latest Hekate release (short timeout) and fall back to the
    // cached local Hekate .bin when offline. Also notifies the main window after any injection completes.
    public static class HekateFreshnessV158
    {
        public const int TimeoutMs = 8000;
        public static Func<string> EnsureHookForTest;          // returns the Hekate path to use (self-tests: no network)
        public static int EnsureCallsForTest;

        public static string EnsureLatestOrCached(Action<string> progress)
        {
            EnsureCallsForTest++;
            if (EnsureHookForTest != null) return EnsureHookForTest() ?? "";
            string cached = "";
            try { cached = InjectPayloadCatalog.FindHekate() ?? ""; } catch { }
            try
            {
                if (progress != null) progress("Checking GitHub for the latest Hekate release");
                var t = Task.Factory.StartNew(() => { try { Payloads.Fetch(null); } catch { } });
                t.Wait(TimeoutMs);
            }
            catch { }
            string latest = "";
            try { latest = InjectPayloadCatalog.FindHekate() ?? ""; } catch { }
            return latest.Length > 0 ? latest : cached;
        }

    }
}

namespace SwitchAutoUpdater
{
    // v1.6.4: offline RCM panel - three giant green buttons side by side:
    //   [Inject Hekate USB SD Tool / (Recommended. Access SD card via USB for immediate app connection)]
    //   [Inject Hekate / (Standard)]  [Inject Custom Payload]
    public partial class MainWindow
    {
        public const string UsbSdToolLabelV164 = "Inject Hekate USB SD Tool";
        public const string UsbSdToolSubtitleV164 = "(Recommended. Access SD card via USB for immediate app connection)";
        public const string StandardHekateLabelV164 = "Inject Hekate";
        public const string StandardHekateSubtitleV164 = "(Standard)";
        public const string CustomPayloadLabelV164 = "Inject Custom Payload";

        Button emptyRcmStandardBtnV164;
        TextBlock usbSdTitleV164, usbSdSubV164, stdTitleV164, stdSubV164;
        public Button EmptyRcmStandardButtonForTestV164 { get { return emptyRcmStandardBtnV164; } }

        static readonly Brush GiantSubOnV164 = new SolidColorBrush(Color.FromRgb(0xDC, 0xE3, 0xEE));    // soft light gray on green
        static readonly Brush GiantSubOffV164 = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));   // muted gray when disabled

        // Title line of a giant offline button (handles the v1.6.4 two-line content and plain string content).
        public static string GiantButtonTitleV164(Button b)
        {
            if (b == null || b.Content == null) return "";
            var s = b.Content as string;
            if (s != null) return s;
            var p = b.Content as Panel;
            if (p != null)
                foreach (UIElement c in p.Children) { var tb = c as TextBlock; if (tb != null && Convert.ToString(tb.Tag) != "GiantSubtitleV164") return tb.Text ?? ""; }
            return Convert.ToString(b.Content) ?? "";
        }

        public static TextBlock GiantButtonSubtitleBlockV164(Button b)
        {
            var p = b != null ? b.Content as Panel : null;
            if (p != null)
                foreach (UIElement c in p.Children) { var tb = c as TextBlock; if (tb != null && Convert.ToString(tb.Tag) == "GiantSubtitleV164") return tb; }
            return null;
        }

        public static string GiantButtonSubtitleV164(Button b) { var tb = GiantButtonSubtitleBlockV164(b); return tb != null ? tb.Text ?? "" : ""; }

        static StackPanel MakeGiantTwoLineContentV164(string title, string sub, out TextBlock titleTb, out TextBlock subTb)
        {
            var sp = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Stretch };
            titleTb = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Tag = "GiantTitleV164" };
            subTb = new TextBlock { Text = sub, FontSize = 12, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0), Foreground = GiantSubOffV164, Tag = "GiantSubtitleV164" };
            sp.Children.Add(titleTb);
            sp.Children.Add(subTb);
            return sp;
        }

        static void SetGiantSubtitleColorV164(TextBlock sub, bool on)
        {
            if (sub != null) sub.Foreground = on ? GiantSubOnV164 : GiantSubOffV164;
        }

        void AddStandardInjectButtonV164(StackPanel btnRow)
        {
            emptyRcmStandardBtnV164 = MakeEmptyRcmButtonV157("", Color.FromRgb(0x2E, 0xB8, 0x6B));
            emptyRcmStandardBtnV164.Content = MakeGiantTwoLineContentV164(StandardHekateLabelV164, StandardHekateSubtitleV164, out stdTitleV164, out stdSubV164);
            emptyRcmStandardBtnV164.MinWidth = 140;
            emptyRcmStandardBtnV164.Padding = new Thickness(8, 8, 8, 8);
            emptyRcmStandardBtnV164.Margin = new Thickness(0, 0, 12, 0);
            emptyRcmStandardBtnV164.Template = MakeEjectTemplateSharedV155();
            emptyRcmStandardBtnV164.Tag = "StandardHekateBtnV164";
            ToolTipService.SetShowOnDisabled(emptyRcmStandardBtnV164, true);
            emptyRcmStandardBtnV164.ToolTip = "One-click inject the latest official Hekate payload (downloaded automatically if needed), unpatched: boots the normal Hekate menu (Standard), not Hekate USB Tools.";
            emptyRcmStandardBtnV164.Click += (s, e) => StartStandardHekateInjectV164();
            emptyRcmQuickBtnV158.Margin = new Thickness(0, 0, 12, 0);
            emptyRcmInjectBtnV157.Margin = new Thickness(0);
            // v1.6.4 order (Eric): left "Inject Hekate (Standard)", middle "Inject Hekate USB SD Tool", right "Inject Custom Payload".
            int i = btnRow.Children.IndexOf(emptyRcmQuickBtnV158);
            btnRow.Children.Insert(i, emptyRcmStandardBtnV164);
            // v1.6.4: give button 1 room for its longer wrapped subtitle; all three share the row height.
            emptyRcmQuickBtnV158.Width = 276;   // middle column a bit wider for the long subtitle
            foreach (var b in new[] { emptyRcmQuickBtnV158, emptyRcmStandardBtnV164, emptyRcmInjectBtnV157 })
            {
                b.MinHeight = 64;
                b.VerticalAlignment = VerticalAlignment.Stretch;
            }
            emptyRcmStandardBtnV164.Width = 150;
            emptyRcmInjectBtnV157.Width = 196;
            emptyRcmInjectBtnV157.MinWidth = 160;
            emptyRcmInjectBtnV157.Padding = new Thickness(8, 8, 8, 8);
            emptyRcmStandardBtnV164.Margin = new Thickness(0, 0, 8, 0);
            emptyRcmQuickBtnV158.Margin = new Thickness(0, 0, 8, 0);
        }

        void SetStandardInjectEnabledV164(bool ready)
        {
            if (emptyRcmStandardBtnV164 == null) return;
            bool on = ready && !emptyRcmQuickBusyV158;
            emptyRcmStandardBtnV164.Visibility = Visibility.Visible;
            emptyRcmStandardBtnV164.IsEnabled = on;
            emptyRcmStandardBtnV164.Background = on ? EmptyRcmGreenV157 : EmptyRcmGrayBgV157;
            emptyRcmStandardBtnV164.Foreground = on ? Brushes.White : EmptyRcmGrayFgV157;
            emptyRcmStandardBtnV164.Cursor = on ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
            SetGiantSubtitleColorV164(stdSubV164, on);
        }

        // Same path as the "Hekate (Standard)" auto-inject option: latest/cached official Hekate, injected raw (never UMS-patched).
        void StartStandardHekateInjectV164()
        {
            if (emptyRcmQuickBusyV158) return;
            var dev = emptyRcmDeviceV157;
            if (dev == null || !RcmDriverStates.IsReady(dev.Driver)) return;
            emptyRcmQuickBusyV158 = true;
            SetQuickInjectEnabledV158(false);
            SetStandardInjectEnabledV164(false);
            emptyRcmInjectBtnV157.IsEnabled = false;
            emptyRcmDetailV157.Text = "Checking for updates\u2026";
            emptyRcmDetailV157.Foreground = new SolidColorBrush(Color.FromRgb(0xA4, 0xAC, 0xBE));
            Task.Factory.StartNew(() =>
            {
                string path = "";
                try { path = AutoInjectPayloadV162.HekateProviderForTest != null ? AutoInjectPayloadV162.HekateProviderForTest() : HekateFreshnessV158.EnsureLatestOrCached(null); } catch { }
                path = path ?? "";
                InjectResult res;
                if (path.Length == 0 || !System.IO.File.Exists(path))
                    res = new InjectResult { Ok = false, Message = "Could not download a Hekate .bin payload. Check your internet connection or use Inject Custom Payload to browse for a .bin." };
                else
                    res = PayloadInjector.Inject(path, msg => Dispatcher.BeginInvoke(new Action(() => { emptyRcmDetailV157.Text = msg; })));   // raw, never UMS-patched
                var rr = res ?? new InjectResult { Ok = false, Message = "Injection failed." };
                string p = path;
                Dispatcher.BeginInvoke(new Action(() => FinishQuickInjectV158(rr, "hekate", p, "Hekate (Standard)")));
            });
        }

        public InjectResult StandardHekateInjectSyncForTestV164()
        {
            string path = "";
            try { path = AutoInjectPayloadV162.HekateProviderForTest != null ? AutoInjectPayloadV162.HekateProviderForTest() : HekateFreshnessV158.EnsureLatestOrCached(null); } catch { }
            path = path ?? "";
            InjectResult res = (path.Length == 0 || !System.IO.File.Exists(path)) ? new InjectResult { Ok = false, Message = "No payload." } : PayloadInjector.Inject(path, null);
            FinishQuickInjectV158(res, "hekate", path, "Hekate (Standard)");
            return res;
        }
    }
}
