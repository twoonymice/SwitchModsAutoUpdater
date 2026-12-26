// v1.6.7: RCM Dongle Manager update-status styling.
//  - Up to date:        green "✓ Already up to date"  + enabled neutral-gray "Update"
//  - Update available:  orange "Update available"      + enabled green "Update"
//  - Master button:     green "✓ All payloads up to date" / orange "X update(s) available", same color rule; always enabled.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    // 1 = up to date, 2 = update available, 0 = unknown (custom payload / version could not be determined)
    public static class DongleSlotStatusV167
    {
        static readonly Dictionary<PayloadKindV166, string> latest = new Dictionary<PayloadKindV166, string>();
        static readonly HashSet<PayloadKindV166> pending = new HashSet<PayloadKindV166>();
        public static event Action LatestChanged;
        public static bool AnyPendingV1743 { get { lock (latest) { return pending.Count > 0; } } }   // v1.7.43

        public static string LatestFor(PayloadKindV166 kind, Action refresh)
        {
            if (PayloadFingerprintV166.LatestVersionHookForTest != null) return PayloadFingerprintV166.LatestVersionHookForTest(kind) ?? "";
            lock (latest)
            {
                string v;
                if (latest.TryGetValue(kind, out v)) return v;
                if (!pending.Contains(kind))
                {
                    pending.Add(kind);
                    Task.Factory.StartNew(() =>
                    {
                        string got = "";
                        try { got = PayloadFingerprintV166.FetchLatestVersion(kind); } catch { }
                        lock (latest) { latest[kind] = got ?? ""; pending.Remove(kind); }
                        var h = LatestChanged;
                        if (h != null) { try { h(); } catch { } }
                    });
                }
            }
            return "";
        }

        public static int Evaluate(string effTarget, PayloadInfoV166 detected)
        {
            if (detected == null) return 0;
            bool hekate = string.Equals(effTarget, DongleSlotTargetsV166.TargetHekate, StringComparison.OrdinalIgnoreCase);
            bool fusee = string.Equals(effTarget, DongleSlotTargetsV166.TargetFusee, StringComparison.OrdinalIgnoreCase);
            if (!hekate && !fusee) return 0;
            PayloadKindV166 want = hekate ? PayloadKindV166.Hekate : PayloadKindV166.Fusee;
            if (!detected.Exists || detected.Kind == PayloadKindV166.Empty) return 2;
            if (detected.Kind != want) return 2;
            if (string.IsNullOrEmpty(detected.DetectedVersion)) return 0;
            string up = LatestFor(want, null);
            if (string.IsNullOrEmpty(up)) return 0;
            int cmp = ReleaseChecker.Compare(up, detected.DetectedVersion) ?? 0;
            return cmp > 0 ? 2 : 1;
        }
    }

    public partial class MainWindow
    {
        internal static bool IsDescendantV167(DependencyObject root, DependencyObject d) { return true; }
        internal static readonly Brush DongleGreenTextV167 = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        internal static readonly Brush DongleOrangeTextV167 = new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x3D));
        internal static readonly Brush DongleGreenBtnV167 = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
        Button dongleMasterBtnV167;
        TextBlock dongleMasterStatusV167;
        readonly List<Tuple<Button, TextBlock, int>> dongleRowStatusV167 = new List<Tuple<Button, TextBlock, int>>();
        bool dongleStatusHookedV167;

        internal void ResetDongleStatusTrackingV167(Button master, TextBlock masterStatus)
        {
            dongleMasterBtnV167 = master;
            dongleMasterStatusV167 = masterStatus;
            dongleRowStatusV167.Clear();
            if (!dongleStatusHookedV167)
            {
                dongleStatusHookedV167 = true;
                DongleSlotStatusV167.LatestChanged += () => { try { Dispatcher.BeginInvoke(new Action(() => ApplyDongleStatusStylesV167())); } catch { } };
            }
        }

        internal void StyleDongleRowV167(Button upd, TextBlock st, int state)
        {
            dongleRowStatusV167.Add(Tuple.Create(upd, st, state));
        }

        void SetDongleButtonColorV167(Button b, bool green, Brush neutralBg, Brush neutralFg)
        {
            if (b == null) return;
            b.IsEnabled = true;
            if (green) { b.Background = DongleGreenBtnV167; b.Foreground = Brushes.White; }
            else { b.Background = neutralBg; b.Foreground = neutralFg; }
        }

        internal void ApplyDongleStatusStylesV167()
        {
            Brush nBg = dongleNeutralBgV167, nFg = dongleNeutralFgV167;
            int updates = 0, known = 0;
            foreach (var t in dongleRowStatusV167)
            {
                if (t.Item3 == 2)
                {
                    updates++; known++;
                    t.Item2.Text = "Update available"; t.Item2.Foreground = DongleOrangeTextV167; t.Item2.Visibility = Visibility.Visible;
                    SetDongleButtonColorV167(t.Item1, true, nBg, nFg);
                }
                else if (t.Item3 == 1)
                {
                    known++;
                    t.Item2.Text = "\u2713 Already up to date"; t.Item2.Foreground = DongleGreenTextV167; t.Item2.Visibility = Visibility.Visible;
                    SetDongleButtonColorV167(t.Item1, false, nBg, nFg);
                }
                else
                {
                    t.Item2.Text = ""; t.Item2.Visibility = Visibility.Collapsed;
                    SetDongleButtonColorV167(t.Item1, false, nBg, nFg);
                }
            }
            if (dongleMasterStatusV167 != null)
            {
                if (updates > 0)
                {
                    dongleMasterStatusV167.Text = updates + " update(s) available";
                    dongleMasterStatusV167.Foreground = DongleOrangeTextV167;
                    dongleMasterStatusV167.Visibility = Visibility.Visible;
                    SetDongleButtonColorV167(dongleMasterBtnV167, true, nBg, nFg);
                }
                else if (known > 0)
                {
                    dongleMasterStatusV167.Text = "\u2713 All payloads up to date";
                    dongleMasterStatusV167.Foreground = DongleGreenTextV167;
                    dongleMasterStatusV167.Visibility = Visibility.Visible;
                    SetDongleButtonColorV167(dongleMasterBtnV167, false, nBg, nFg);
                }
                else
                {
                    dongleMasterStatusV167.Visibility = Visibility.Collapsed;
                    SetDongleButtonColorV167(dongleMasterBtnV167, false, nBg, nFg);
                }
            }
        }

        Brush dongleNeutralBgV167 = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38));
        Brush dongleNeutralFgV167 = Brushes.White;
    }
}
