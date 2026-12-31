// v2.2.12: Wi-Fi / USB limit notice and Full check in the single-mod Deep Scan dialog.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class GameBananaCandidatesDialog
    {
        void AddWifiLimitV2212(StackPanel deepPanel, ComponentRow row, Action<string> log, Action onDone, DeepScanGbResult deepResult)
        {
            if (EmulatorModeV200.On || row == null) return;
            ISwitchFs fs = null;
            WifiLimitInfoV2212 m = null;
            try
            {
                if (deepResult != null)
                {
                    fs = deepResult.WifiFsV2212;
                    m = deepResult.WifiLimitV2212;
                }
                else
                {
                    fs = WifiLimitV2212.RemoteFor(row);
                    if (fs != null) m = ScanResultCacheV226.GetSingleWifiLimitV2212(row);
                }
            }
            catch { return; }
            string notice = WifiLimitV2212.Notice(fs);
            if (notice.Length == 0) return;

            var box = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            box.Children.Add(new TextBlock { Text = notice, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D)), FontSize = 12,
                TextWrapping = TextWrapping.Wrap, Tag = "WifiLimitNoticeV2212" });
            deepPanel.Children.Insert(0, box);
            if (m == null || m.Count() == 0) return;

            var line = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var marker = new TextBlock { Text = "⚠ " + m.Marker(), Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D)), FontSize = 12,
                FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Tag = "WifiLimitMarkerV2212" };
            marker.ToolTip = string.Join("\n", m.Files.Take(20).Select(f => f.Path + " — " + WifiLimitV2212.Size(f.Size)).ToArray());
            line.Children.Add(marker);
            var full = GbCandidatesPanel.MakeBtn("Full check (" + WifiLimitV2212.Size(m.Downloadable()) + ")", true);
            full.Margin = new Thickness(8, 0, 0, 0);
            full.Tag = "FullCheckV2212";
            full.IsEnabled = m.HasReadable();
            var cancel = GbCandidatesPanel.MakeBtn("Cancel", false);
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Visibility = Visibility.Collapsed;
            line.Children.Add(full); line.Children.Add(cancel);
            box.Children.Add(line);
            var pb = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed, Tag = "FullCheckProgressV2212" };
            var stage = new TextBlock { Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            box.Children.Add(pb); box.Children.Add(stage);
            ScanEtaV2217 fullEtaV2217 = null;   // v2.2.17

            CancellationTokenSource run = null;
            bool closedNow = false;
            Closed += (s, e) => { closedNow = true; if (run != null) try { run.Cancel(); } catch { } };
            cancel.Click += (s, e) => { if (run != null) { run.Cancel(); stage.Text = "Cancelling…"; } };
            var source = fs; var info = m;
            full.Click += (s, e) =>
            {
                if (run != null) return;
                var temp = new BulkLinkItemV2125 { Row = row, ModName = row.Component ?? "", WifiLimitV2212 = info };
                string text;
                // Confirmation uses the same connection as this dialog.
                text = WifiLimitV2212.ConfirmText(new List<BulkLinkItemV2125> { temp }, source);
                if (!WifiLimitV2212.Confirm(this, text)) return;
                run = new CancellationTokenSource();
                var token = run.Token;
                full.IsEnabled = false; cancel.Visibility = Visibility.Visible;
                pb.Visibility = Visibility.Visible; pb.IsIndeterminate = true; stage.Visibility = Visibility.Visible; stage.Text = "Starting Full check…";
                fullEtaV2217 = new ScanEtaV2217("full", null, 0, false);   // v2.2.17
                var etaLabelV2217 = ScanEtaUiV2217.Attach(pb, fullEtaV2217);
                if (etaLabelV2217 != null) etaLabelV2217.Visibility = Visibility.Visible;
                Action<int, int, string> report = (d, t, msg) =>
                {
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (closedNow) return;
                            pb.IsIndeterminate = t <= 0;
                            if (t > 0) pb.Value = Math.Max(0, Math.Min(100, 100.0 * d / t));
                            stage.Text = msg;
                            if (fullEtaV2217 != null) fullEtaV2217.Observe(d, t, msg);   // v2.2.17
                        }));
                    }
                    catch { }
                };
                var th = new Thread(() =>
                {
                    DeepScanGbResult result = null;
                    var req = new FullCheckRequestV2212 { Info = info, Ct = token };
                    try
                    {
                        var rt = RemoteModScanV221.OpenFor(row, source);
                        if (rt == null) throw new InvalidOperationException("The Switch is no longer connected over Wi-Fi or USB.");
                        foreach (var f in info.Files)
                        {
                            uint c;
                            if (f.Size <= info.FullCap() && !WifiLimitV2212.TryCached(rt, f.Path, out c)) req.Total += f.Size;
                        }
                        WifiLimitV2212.Full = req;
                        ScanProgressV2210.Current = report;
                        result = SourceRankerV2200.DeepForDialog(row, source, token, report);
                    }
                    catch (OperationCanceledException) { result = new DeepScanGbResult { Cancelled = true }; }
                    catch (Exception ex) { result = new DeepScanGbResult { Error = ex.Message }; }
                    finally { WifiLimitV2212.Full = null; ScanProgressV2210.Current = null; }
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            run = null;
                            if (closedNow) return;
                            pb.Visibility = Visibility.Collapsed; cancel.Visibility = Visibility.Collapsed; full.IsEnabled = info.HasReadable();
                            if (token.IsCancellationRequested || result == null || result.Cancelled) { stage.Text = "Full check cancelled — previous results kept."; return; }
                            if (!string.IsNullOrEmpty(result.Error)) { stage.Text = "Full check failed: " + result.Error; return; }
                            var next = new GameBananaCandidatesDialog(Owner, row, log, onDone, result, true);
                            next.Closed += (a, b) => { };
                            this.Close();
                            var mw = next.Owner as MainWindow;
                            if (mw == null) mw = Owner as MainWindow;
                            try
                            {
                                if (mw != null) mw.ShowFullCheckDialogV2212(next);
                                else next.Show();
                            }
                            catch (Exception ex) { if (log != null) log("Could not show Full check results: " + ex.Message); }
                        }));
                    }
                    catch { }
                });
                th.IsBackground = true;
                th.Start();
            };
        }
    }

    public partial class MainWindow
    {
        internal void ShowFullCheckDialogV2212(Window next) { ShowModelessV1736(next); }
    }
}
