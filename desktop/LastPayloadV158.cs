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
            emptyRcmQuickBtnV158 = MakeEmptyRcmButtonV157("Inject Hekate", Color.FromRgb(0x2E, 0xB8, 0x6B));
            emptyRcmQuickBtnV158.MinWidth = 220;
            emptyRcmQuickBtnV158.Margin = new Thickness(0, 0, 12, 0);
            emptyRcmQuickBtnV158.Template = MakeEjectTemplateSharedV155();
            ToolTipService.SetShowOnDisabled(emptyRcmQuickBtnV158, true);
            emptyRcmQuickBtnV158.Click += (s, e) => StartQuickInjectV158();
            btnRow.Children.Insert(0, emptyRcmQuickBtnV158);
            LastPayloadV158.Changed += () => { try { Dispatcher.BeginInvoke(new Action(() => RefreshQuickInjectLabelV158())); } catch { } };
            RefreshQuickInjectLabelV158();
        }

        internal void RefreshQuickInjectLabelV158()
        {
            if (emptyRcmQuickBtnV158 == null || emptyRcmQuickBusyV158) return;
            var c = LastPayloadV158.CustomToOffer();
            if (c != null)
            {
                emptyRcmQuickBtnV158.Content = "Inject " + c.DisplayName;
                emptyRcmQuickBtnV158.ToolTip = "One-click inject your last injected payload: " + c.Path;
            }
            else
            {
                emptyRcmQuickBtnV158.Content = "Inject Hekate";
                emptyRcmQuickBtnV158.ToolTip = "One-click inject the latest Hekate payload (downloaded automatically if needed) into the Switch in RCM.";
            }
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
        }

        void StartQuickInjectV158()
        {
            if (emptyRcmQuickBusyV158) return;
            var dev = emptyRcmDeviceV157;
            if (dev == null || !RcmDriverStates.IsReady(dev.Driver)) return;
            var custom = LastPayloadV158.CustomToOffer();
            string label = custom != null ? custom.DisplayName : "Hekate";
            emptyRcmQuickBusyV158 = true;
            SetQuickInjectEnabledV158(false);
            emptyRcmInjectBtnV157.IsEnabled = false;
            emptyRcmDetailV157.Text = custom == null ? "Checking for updates…" : "Injecting " + label + "\u2026";
            emptyRcmDetailV157.Foreground = new SolidColorBrush(Color.FromRgb(0xA4, 0xAC, 0xBE));
            Task.Factory.StartNew(() =>
            {
                string path = custom != null ? custom.Path : HekateFreshnessV158.EnsureLatestOrCached(null);   // v1.5.8: latest Hekate, cached fallback offline
                InjectResult res;
                if (path.Length == 0)
                    res = new InjectResult { Ok = false, Message = "Could not download a Hekate .bin payload. Check your internet connection or use Inject Payload to browse for a .bin." };
                else
                    res = PayloadInjector.Inject(path, msg => Dispatcher.BeginInvoke(new Action(() => { emptyRcmDetailV157.Text = msg; })));
                var rr = res ?? new InjectResult { Ok = false, Message = "Injection failed." };
                HekateFreshnessV158.NotifyInjectionCompleted();
                Dispatcher.BeginInvoke(new Action(() => FinishQuickInjectV158(rr, custom != null ? "custom" : "hekate", path, label)));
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
            var custom = LastPayloadV158.CustomToOffer();
            string path = custom != null ? custom.Path : HekateFreshnessV158.EnsureLatestOrCached(null);
            InjectResult res = path.Length == 0 ? new InjectResult { Ok = false, Message = "No payload." } : PayloadInjector.Inject(path, null);
            HekateFreshnessV158.NotifyInjectionCompleted();
            FinishQuickInjectV158(res, custom != null ? "custom" : "hekate", path, custom != null ? custom.DisplayName : "Hekate");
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
        internal void ApplyHeartbeatResultV158(bool online, int r)
        {
            if (!online || r < 0) { hbText.Text = "Smash Heartbeat: unknown (Switch not reachable)"; hbText.Foreground = Red; }
            else if (r == 1) { hbText.Text = "Smash Heartbeat: Smash Running — plugin push paused"; hbText.Foreground = Red; }
            else { hbText.Text = "Smash Heartbeat: Home Menu / Safe to push"; hbText.Foreground = Green; }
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
        public static event Action InjectionCompleted;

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

        public static void NotifyInjectionCompleted()
        {
            try { var h = InjectionCompleted; if (h != null) h(); } catch { }
        }
    }

    public partial class MainWindow
    {
        internal static MainWindow InstanceV158;
        public int AfterInjectionRefreshCountForTestV158 { get; private set; }

        internal void InitAfterInjectionRefreshV158()
        {
            InstanceV158 = this;
            HekateFreshnessV158.InjectionCompleted -= OnAnyInjectionCompletedV158;
            HekateFreshnessV158.InjectionCompleted += OnAnyInjectionCompletedV158;
            Closed += (s, e) => { HekateFreshnessV158.InjectionCompleted -= OnAnyInjectionCompletedV158; if (InstanceV158 == this) InstanceV158 = null; };
        }

        void OnAnyInjectionCompletedV158()
        {
            try { Dispatcher.BeginInvoke(new Action(() => RefreshAfterInjectionV158())); } catch { }
        }

        // After any payload injection: drop stale firmware / SSBU values, then re-check the connection and versions so the
        // header shows fresh data as soon as the Switch boots and connects (staying "Not detected" in red until then).
        internal void RefreshAfterInjectionV158()
        {
            AfterInjectionRefreshCountForTestV158++;
            try
            {
                consoleVersions = null;
                bool connected = connCoreV1438 != null && connCoreV1438.State != ConnKindV1438.Offline;
                if (!connected || isSwitchDisconnectedV152) ApplyDisconnectedVersionBadgesV158();
                else { versionsNotDetectedV158 = false; versionsAwaitFreshV158 = true; }
            }
            catch { }
            try { RequestConnCheckV1438(true); } catch { }
            try { if (!isSwitchDisconnectedV152) RefreshVersionsAsync(); } catch { }
            try { RunCheckWithRemoteSources("Post-injection refresh", null, false); } catch { }
        }
    }
}
