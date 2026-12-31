// v2.2.17 (Eric): ETA for background scans and indexing jobs (background preload of the other page,
// background Deep Scan, background conflict scan, background refresh of provisional cached scan results).
// Shown in the small background-task readout in the toolbar row, next to the background preload percent.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public static class BackgroundEtaV2217
    {
        sealed class Job
        {
            public string Name;
            public ScanEtaV2217 Eta;
            public double Done, Total;
            public string Unit = "mods";
            public bool Multi;
        }
        static readonly object gate = new object();
        static readonly Dictionary<string, Job> jobs = new Dictionary<string, Job>();
        static readonly List<string> order = new List<string>();
        static TextBlock label;
        public static string LastTextForTest = "";

        public static void Install(Panel bar)
        {
            try
            {
                if (bar == null || label != null) return;
                label = new TextBlock
                {
                    Text = "", FontSize = 11.5, Foreground = System.Windows.Media.Brushes.LightGray,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0),
                    Visibility = Visibility.Collapsed, Tag = "BackgroundEtaV2217",
                    ToolTip = "Background scans and indexing jobs, with an estimated time left."
                };
                bar.Children.Add(label);
                ScanEtaUiV2217.EnsureTimer(label.Dispatcher);   // tick about once a second
            }
            catch { }
        }

        public static ScanEtaV2217 Start(string id, string name, double total, string unit, bool multiMod, double budgetSeconds)
        {
            var eta = new ScanEtaV2217(id, null, budgetSeconds, multiMod);
            lock (gate)
            {
                if (!jobs.ContainsKey(id)) order.Add(id);
                jobs[id] = new Job { Name = name, Eta = eta, Total = total, Unit = unit ?? "", Multi = multiMod };
            }
            return eta;
        }

        public static void Report(string id, double done, double total, string stage)
        {
            lock (gate)
            {
                Job j;
                if (!jobs.TryGetValue(id, out j)) return;
                j.Done = done; if (total > 0) j.Total = total;
                j.Eta.Observe(done, total, stage);
            }
        }

        public static void ModFinished(string id)
        {
            lock (gate)
            {
                Job j;
                if (jobs.TryGetValue(id, out j)) j.Eta.ModFinished();
            }
        }

        public static void End(string id)
        {
            lock (gate)
            {
                Job j;
                if (!jobs.TryGetValue(id, out j)) return;
                j.Eta.Finish();
                jobs.Remove(id); order.Remove(id);
            }
        }

        public static bool RunningForTest(string id) { lock (gate) return jobs.ContainsKey(id); }
        public static TextBlock LabelForTest { get { return label; } }

        public static string Describe()
        {
            var parts = new List<string>();
            lock (gate)
            {
                foreach (var id in order)
                {
                    Job j;
                    if (!jobs.TryGetValue(id, out j)) continue;
                    string s = j.Name;
                    if (j.Total > 0)
                        s += ": " + ((int)Math.Min(j.Done, j.Total)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " of "
                            + ((int)j.Total).ToString(System.Globalization.CultureInfo.InvariantCulture) + (j.Unit.Length > 0 ? " " + j.Unit : "");
                    s += " \u00B7 " + j.Eta.Text();
                    parts.Add(s);
                }
            }
            return string.Join("   ", parts.ToArray());
        }

        public static void Tick()
        {
            string text = Describe();
            LastTextForTest = text;
            if (label == null) return;
            if (!label.Dispatcher.CheckAccess()) { label.Dispatcher.BeginInvoke(new Action(Tick)); return; }
            label.Text = text;
            label.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    // v2.2.17: ETA for the main window progress pill (page scan / Quick Scan, background Deep Scan).
    public static class PillEtaV2217
    {
        public static Action Refresh;
        public static void Tick() { var r = Refresh; if (r != null) r(); }
    }
}
