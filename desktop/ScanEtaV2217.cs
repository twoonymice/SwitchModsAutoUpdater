// v2.2.17 (Eric): realtime dynamic ETA for every scan progress bar, including background scans.
// One shared estimator: exponentially smoothed progress rate blended with a per-connection-type historical
// rate (SD card / USB / Wi-Fi / Emulator) saved in ui_prefs.json. Deep Scans of one mod are capped by the
// 55 s scan budget. Multi-mod scans combine the mods left with the average time per mod.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed class ScanEtaV2217
    {
        public const string Estimating = "Estimating\u2026";
        public const string AlmostDone = "Almost done\u2026";
        public const double MinSeconds = 0.7;      // no live estimate before this much time has passed
        public const int MinSamples = 2;           // ... or before this many progress advances
        const double Alpha = 0.35;                 // smoothing of the live rate
        const double MaxUpPerSecond = 3.0;         // ETA may rise at most this many seconds per second ...
        const double MaxUpFraction = 0.25;         // ... plus this fraction of the shown ETA, unless the rate really changed

        public static Func<double> ClockForTest;   // seconds
        public static bool NoPersistForTest;
        static readonly System.Diagnostics.Stopwatch wall = System.Diagnostics.Stopwatch.StartNew();
        public static double Now { get { return ClockForTest != null ? ClockForTest() : wall.Elapsed.TotalSeconds; } }

        readonly string kind, conn;
        readonly double budget;
        readonly bool multiMod;
        double start, lastT, lastDone, lastTotal = -1;
        string lastStage = "";
        double rate;            // smoothed units per second
        bool haveRate;
        int samples;
        double done, total;
        double shown = -1, shownAt;
        double histRate;
        bool finished;
        // multi-mod: average seconds per finished mod
        int modsDone, modsTotal;
        double modStart, modSecondsSum;
        int modsTimed;

        public ScanEtaV2217(string kind, string conn, double budgetSeconds, bool multiMod)
        {
            this.kind = string.IsNullOrEmpty(kind) ? "scan" : kind;
            this.conn = string.IsNullOrEmpty(conn) ? CurrentConnection() : conn;
            this.budget = budgetSeconds;
            this.multiMod = multiMod;
            start = lastT = modStart = Now;
            histRate = LoadRate(this.kind, this.conn);
        }

        public string Kind { get { return kind; } }
        public bool Staged { get { return kind == "deep" || kind == "full"; } }
        public string Connection { get { return conn; } }
        public int SamplesForTest { get { return samples; } }
        public double ShownSecondsForTest { get { return shown; } }
        public double HistoricalRateForTest { get { return histRate; } }

        public static string CurrentConnection()
        {
            try
            {
                if (EmulatorModeV200.On) return "emulator";
                var fs = SwitchScanner.CachedSourceV221;
                if (fs is RemoteUsbFsV210) return "usb";
                string k = (SwitchScanner.CachedKindV221 ?? "").ToLowerInvariant();
                if (UsbConnectionsV210.IsUsbKind(k)) return "usb";
                if (k == "ftp" || k == "wifi" || fs is FtpFs) return "wifi";
                return "sd";
            }
            catch { return "sd"; }
        }

        static string Key(string kind, string conn) { return "eta_rate_" + kind + "_" + conn; }

        public static double LoadRate(string kind, string conn)
        {
            if (NoPersistForTest) { double m; return memRates.TryGetValue(Key(kind, conn), out m) ? m : 0; }
            try { return UiPrefsV166.ReadNumberV2217(Key(kind, conn), 0); } catch { return 0; }
        }

        static readonly Dictionary<string, double> memRates = new Dictionary<string, double>();
        public static void ClearMemoryRatesForTest() { memRates.Clear(); }

        public static void SaveRate(string kind, string conn, double unitsPerSecond)
        {
            if (unitsPerSecond <= 0 || double.IsInfinity(unitsPerSecond) || double.IsNaN(unitsPerSecond)) return;
            double old = LoadRate(kind, conn);
            double v = old > 0 ? 0.4 * unitsPerSecond + 0.6 * old : unitsPerSecond;
            if (NoPersistForTest) { memRates[Key(kind, conn)] = v; return; }
            try { UiPrefsV166.WriteNumberV2217(Key(kind, conn), v); } catch { }
        }

        // Feed a progress report. stage may be null. Units are whatever the bar counts.
        public void Observe(double d, double t, string stage)
        {
            ObserveAt(d, t, stage, Now);
        }

        public void ObserveAt(double d, double t, string stage, double now)
        {
            if (finished) return;
            stage = stage ?? "";
            bool newStage = t != lastTotal || d < lastDone || (stage.Length > 0 && StageKey(stage) != lastStage && lastStage.Length > 0);
            if (lastTotal < 0) newStage = false;
            if (newStage)
            {
                // A new step (Deep Scan steps restart their own counters): keep the smoothed rate, restart the delta.
                lastDone = d; lastT = now;
            }
            else if (d > lastDone && now > lastT)
            {
                double inst = (d - lastDone) / (now - lastT);
                if (inst > 0 && !double.IsInfinity(inst))
                {
                    rate = haveRate ? Alpha * inst + (1 - Alpha) * rate : inst;
                    haveRate = true;
                    samples++;
                }
                lastDone = d; lastT = now;
            }
            lastTotal = t;
            if (stage.Length > 0) lastStage = StageKey(stage);
            done = d; total = t;
        }

        static string StageKey(string s)
        {
            // "Comparing candidates 3 of 10" -> "Comparing candidates"
            int i = 0;
            while (i < s.Length && !char.IsDigit(s[i])) i++;
            return s.Substring(0, i).Trim();
        }

        // Multi-mod scans: call when one mod finishes.
        public void ModFinished()
        {
            ModFinishedAt(Now);
        }

        public void ModFinishedAt(double now)
        {
            modsDone++;
            double took = now - modStart;
            if (took > 0) { modSecondsSum += took; modsTimed++; }
            modStart = now;
        }

        public void SetMods(int doneMods, int totalMods) { modsDone = doneMods; modsTotal = totalMods; }

        // Remaining seconds, or -1 when there is not enough data yet.
        public double RemainingSeconds(double now)
        {
            double elapsed = Math.Max(0, now - start);
            if (multiMod && modsTotal > 0)
            {
                int left = Math.Max(0, modsTotal - modsDone);
                if (left == 0) return 0;
                double perMod = -1;
                if (modsTimed > 0) perMod = modSecondsSum / modsTimed;
                double histPerMod = histRate > 0 ? 1.0 / histRate : -1;
                if (perMod < 0 && histPerMod < 0)
                {
                    // fall back to the unit rate of the current mod's own bar
                    if (!(haveRate && samples >= MinSamples && total > 0)) return -1;
                }
                double avg;
                if (perMod >= 0 && histPerMod >= 0) { double w = Math.Min(0.85, modsTimed / (modsTimed + 1.5)); avg = w * perMod + (1 - w) * histPerMod; }
                else if (perMod >= 0) avg = perMod;
                else if (histPerMod >= 0) avg = histPerMod;
                else avg = -1;
                double curFrac = total > 0 ? Math.Max(0, Math.Min(1, done / total)) : 0;
                double eta;
                if (avg >= 0) eta = Math.Max(0, left - curFrac) * avg;
                else eta = Math.Max(0, left - curFrac) * Math.Max(0, total - done) / rate + Math.Max(0, left - 1) * Math.Max(0, done) / rate;
                if (budget > 0) eta = Math.Min(eta, left * budget);
                return Math.Max(0, eta);
            }

            // Deep Scan / Full check bars restart their counters for every step, so one step's progress is not
            // the whole scan's progress. Use the saved duration of earlier scans of this kind on this connection,
            // and never report "done" just because the current step is nearly finished.
            if (Staged)
            {
                double histDur = LoadRate(kind + "_dur", conn);
                if (histDur <= 0) return -1;
                double left = Math.Max(0, histDur - elapsed);
                if (budget > 0) left = Math.Min(left, Math.Max(0, budget - elapsed));
                return left;
            }
            double remaining = total > 0 ? Math.Max(0, total - done) : -1;
            bool liveOk = haveRate && samples >= MinSamples && elapsed >= MinSeconds && rate > 0;
            double blended;
            if (liveOk && histRate > 0)
            {
                double w = Math.Min(0.85, samples / (samples + 2.0));
                blended = w * rate + (1 - w) * histRate;
            }
            else if (liveOk) blended = rate;
            else if (histRate > 0) blended = histRate;
            else return -1;

            double etaU;
            if (remaining >= 0) etaU = remaining / blended;
            else
            {
                // Indeterminate bar: use the historical time for this kind of scan, if known.
                double histDur = LoadRate(kind + "_dur", conn);
                if (histDur <= 0) return -1;
                etaU = histDur - elapsed;
            }
            if (budget > 0) etaU = Math.Min(etaU, Math.Max(0, budget - elapsed));
            return Math.Max(0, etaU);
        }

        public string Text() { return TextAt(Now); }

        public string TextAt(double now)
        {
            double raw = RemainingSeconds(now);
            if (raw < 0) return Estimating;
            double dt = Math.Max(0, now - shownAt);
            if (shown < 0) shown = raw;
            else
            {
                double projected = Math.Max(0, shown - dt);   // countdown between updates
                if (raw <= projected) shown = raw;
                else
                {
                    double allowed = MaxUpPerSecond * Math.Max(dt, 0.25) + MaxUpFraction * projected;
                    bool rateChanged = raw > projected * 2.0 + 5.0;   // the rate really dropped
                    shown = rateChanged ? raw : Math.Min(raw, projected + allowed);
                }
            }
            shownAt = now;
            if (shown < 0) shown = 0;
            double frac = total > 0 ? done / total : 0;
            if (multiMod && modsTotal > 0) frac = (double)modsDone / modsTotal;
            if (shown <= 3.0 || (!Staged && frac >= 0.97 && shown <= 8.0)) return AlmostDone;
            return Format(shown);
        }

        public static string Format(double seconds)
        {
            if (seconds < 0) seconds = 0;
            int s = (int)Math.Ceiling(seconds);
            if (s < 60) return "~" + s.ToString(CultureInfo.InvariantCulture) + "s left";
            if (s < 3600)
            {
                int m = s / 60, r = s % 60;
                return "~" + m.ToString(CultureInfo.InvariantCulture) + "m" + (r > 0 ? " " + r.ToString(CultureInfo.InvariantCulture) + "s" : "") + " left";
            }
            int h = s / 3600, mm = (s % 3600) / 60;
            return "~" + h.ToString(CultureInfo.InvariantCulture) + "h" + (mm > 0 ? " " + mm.ToString(CultureInfo.InvariantCulture) + "m" : "") + " left";
        }

        // Record the observed rate for next time.
        public void Finish()
        {
            FinishAt(Now);
        }

        public void FinishAt(double now)
        {
            if (finished) return;
            finished = true;
            double elapsed = now - start;
            if (elapsed < 1.0) return;
            if (multiMod && modsTimed > 0 && modSecondsSum > 0) SaveRate(kind, conn, modsTimed / modSecondsSum);
            else if (total > 0 && done > 0) SaveRate(kind, conn, Math.Max(done, total * 0.5) / elapsed);
            SaveRate(kind + "_dur", conn, elapsed);
        }
    }

    // v2.2.17: attaches a small live ETA label to a progress bar and ticks it about once a second.
    public static class ScanEtaUiV2217
    {
        public const string Tag = "ScanEtaV2217";
        sealed class Bind
        {
            public ScanEtaV2217 Eta;
            public TextBlock Label;
            public ProgressBar Bar;
        }
        static readonly List<Bind> binds = new List<Bind>();
        static DispatcherTimer timer;

        public static TextBlock MakeLabel()
        {
            return new TextBlock
            {
                Text = ScanEtaV2217.Estimating, Tag = Tag, FontSize = 11, Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xFE)),
                ToolTip = "Estimated time left, updated about once a second from this scan's speed and your earlier scans on this connection."
            };
        }

        // Puts a label right after the bar (same row when the parent is horizontal, otherwise under it).
        public static TextBlock Attach(ProgressBar bar, ScanEtaV2217 eta)
        {
            if (bar == null || eta == null) return null;
            var label = MakeLabel();
            try
            {
                var panel = bar.Parent as Panel;
                if (panel != null)
                {
                    int idx = panel.Children.IndexOf(bar);
                    var dock = panel as DockPanel;
                    if (dock != null)
                    {
                        label.Margin = new Thickness(8, 0, 0, 0);
                        DockPanel.SetDock(label, Dock.Right);
                        panel.Children.Insert(idx + 1, label);
                    }
                    else
                    {
                        var stack = panel as StackPanel;
                        if (stack != null && stack.Orientation == Orientation.Horizontal) panel.Children.Insert(idx + 1, label);
                        else
                        {
                            var row = new DockPanel { LastChildFill = true, Margin = bar.Margin };
                            panel.Children.RemoveAt(idx);
                            bar.Margin = new Thickness(0);
                            DockPanel.SetDock(label, Dock.Right);
                            label.VerticalAlignment = VerticalAlignment.Center;
                            row.Children.Add(label);
                            row.Children.Add(bar);
                            panel.Children.Insert(idx, row);
                        }
                    }
                }
            }
            catch { }
            BindLabel(label, eta, bar);
            return label;
        }

        public static void BindLabel(TextBlock label, ScanEtaV2217 eta, ProgressBar bar)
        {
            if (label == null || eta == null) return;
            binds.Add(new Bind { Eta = eta, Label = label, Bar = bar });
            try { label.Text = eta.Text(); } catch { }
            EnsureTimer(label.Dispatcher);
        }

        public static void EnsureTimer(Dispatcher d)
        {
            if (timer != null || d == null) return;
            timer = new DispatcherTimer(DispatcherPriority.Background, d) { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        public static void Tick()
        {
            for (int i = binds.Count - 1; i >= 0; i--)
            {
                var b = binds[i];
                try
                {
                    if (b.Bar != null && !b.Bar.IsVisible && b.Label != null && !b.Label.IsVisible) { binds.RemoveAt(i); continue; }
                    b.Label.Text = b.Eta.Text();
                }
                catch { binds.RemoveAt(i); }
            }
            try { BackgroundEtaV2217.Tick(); } catch { }
            try { BulkLinkSourcesDialogV2125.TickBatchV2217(); } catch { }
            try { PillEtaV2217.Tick(); } catch { }
        }

        public static int BoundCountForTest { get { return binds.Count; } }
    }
}
