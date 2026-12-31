// v2.2.12: Wi-Fi / USB limit notices, per-mod markers and Full check buttons in the shared Link Sources dialog
// (used by both Link Sources for All Mods and Link Sources for Category).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public partial class BulkLinkSourcesDialogV2125
    {
        readonly TextBlock wifiNoticeV2212 = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed, Tag = "WifiLimitNoticeV2212" };
        Button fullSelV2212;
        bool fullRunningV2212;

        void InitWifiLimitV2212(StackPanel head, WrapPanel scans)
        {
            wifiNoticeV2212.Foreground = Warn;
            head.Children.Add(wifiNoticeV2212);
            fullSelV2212 = Btn("Full check selected", "update", () => FullCheckV2212(SelectedFullV2212()));
            fullSelV2212.Height = 30; fullSelV2212.Margin = new Thickness(0, 0, 8, 0); fullSelV2212.Padding = new Thickness(14, 0, 14, 0);
            fullSelV2212.Tag = "FullCheckSelectedV2212";
            fullSelV2212.Visibility = Visibility.Collapsed;
            fullSelV2212.ToolTip = "Read the skipped files of the checked mods that show a Wi-Fi or USB limit. Read-only on the Switch.";
            scans.Children.Add(fullSelV2212);
            UpdateWifiLimitV2212();
        }

        List<BulkLinkItemV2125> SelectedFullV2212()
        {
            if (unlinkMode) return new List<BulkLinkItemV2125>();
            return items.Where(i => i.Checked && WifiLimitV2212.Visible(i) != null && i.WifiLimitV2212.HasReadable()).ToList();
        }

        void UpdateWifiLimitV2212()
        {
            if (fullSelV2212 == null) return;
            ISwitchFs fs = null;
            try
            {
                if (!EmulatorModeV200.On)
                {
                    fs = RemoteModScanV221.RemoteSource(null);
                    if (fs != null && scopeRows != null && scopeRows.Count > 0 && !scopeRows.Any(r => WifiLimitV2212.RemoteFor(r) != null)) fs = null;
                }
            }
            catch { fs = null; }
            string notice = WifiLimitV2212.Notice(fs);
            wifiNoticeV2212.Text = notice;
            wifiNoticeV2212.Visibility = notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            var sel = fs != null ? SelectedFullV2212() : new List<BulkLinkItemV2125>();
            bool any = fs != null && !unlinkMode && items.Any(i => WifiLimitV2212.Visible(i) != null);
            fullSelV2212.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            long total = sel.Sum(i => i.WifiLimitV2212.Downloadable());
            fullSelV2212.Content = "Full check selected (" + sel.Count + (sel.Count > 0 ? ", " + WifiLimitV2212.Size(total) : "") + ")";
            fullSelV2212.IsEnabled = sel.Count > 0 && !scanning && !fullRunningV2212;
        }

        void AddWifiLimitV2212(StackPanel cand, BulkLinkItemV2125 it)
        {
            var m = WifiLimitV2212.Visible(it);
            if (m == null) return;
            var line = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var marker = new TextBlock { Text = "⚠ " + m.Marker(), Foreground = Warn, FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center, Tag = "WifiLimitMarkerV2212" };
            marker.ToolTip = string.Join("\n", m.Files.Take(20).Select(f => f.Path + " — " + WifiLimitV2212.Size(f.Size) + (f.Size > m.FullCap() ? " (too large for Full check)" : "")).ToArray())
                + (m.Files.Count > 20 ? "\n…" : "");
            var b = Btn("Full check (" + WifiLimitV2212.Size(m.Downloadable()) + ")", "update", () => FullCheckV2212(new List<BulkLinkItemV2125> { it }));
            b.Tag = "FullCheckV2212";
            b.IsEnabled = !it.Busy && !fullRunningV2212 && !unlinkMode && m.HasReadable();
            b.ToolTip = m.HasReadable() ? "Read the previously skipped files from the Switch and run Deep Scan again. Read-only on the Switch."
                : "All skipped files are too large for Full check.";
            line.Children.Add(marker);
            line.Children.Add(b);
            cand.Children.Add(line);
        }

        public void FullCheckV2212(List<BulkLinkItemV2125> targets)
        {
            if (targets == null) return;
            targets = targets.Where(i => i != null && !i.Busy && WifiLimitV2212.Visible(i) != null && i.WifiLimitV2212.HasReadable()).Distinct().ToList();
            if (targets.Count == 0) { status.Text = "Check the mods marked with a Wi-Fi or USB limit first."; return; }
            if (scanning || fullRunningV2212) { status.Text = "Wait for the current scan to finish, or cancel it, before starting a Full check."; return; }
            if (!WifiLimitV2212.Confirm(this, WifiLimitV2212.ConfirmText(targets))) return;

            int gen = ++generation;
            cts = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
            var ct = cts.Token;
            scanning = true; fullRunningV2212 = true; cancel.Content = "Cancel";
            bar.Maximum = Math.Max(1, targets.Count); bar.Value = 0; bar.Visibility = Visibility.Visible;
            foreach (var it in targets) { it.Busy = true; it.Pinned = true; SetDeepStateV2210(it, "queued"); }
            status.Text = "Full check 0 / " + targets.Count + "…";
            batchEtaV2217 = new ScanEtaV2217("fullbatch", null, 0, true);   // v2.2.17
            batchEtaV2217.SetMods(0, targets.Count);
            Render();

            var requests = targets.Select(i => new FullCheckRequestV2212 { Info = i.WifiLimitV2212, Ct = ct }).ToList();
            int done = 0;
            Run(() =>
            {
                try
                {
                    for (int n = 0; n < targets.Count; n++)
                    {
                        if (ct.IsCancellationRequested) break;
                        var it = targets[n];
                        var req = requests[n];
                        OnUi(() => { if (gen != generation) return; SetDeepStateV2210(it, "running"); it.ProgStageV2210 = "Starting Full check…"; Render(); });
                        ScanProgressV2210.Current = (d, t, msg) => OnUi(() =>
                        {
                            if (gen != generation || it.DeepStateV2210 != "running") return;
                            it.ProgDoneV2210 = d; it.ProgTotalV2210 = t; it.ProgStageV2210 = msg; ObserveItemEtaV2217(it, d, t, msg);
                            cards.Remove(it); QueueRender();
                        });
                        BulkLinkItemV2125 fresh = null;
                        bool wasCancelled = false;
                        bool previousBypass = ScanResultCacheV226.BypassThreadV226;
                        try
                        {
                            req.Total = req.Info.Files.Where(f => f.Size <= req.Info.FullCap()).Sum(f => f.Size);
                            var rt = RemoteModScanV221.OpenFor(it.Row, null);
                            if (rt == null) throw new InvalidOperationException("The Switch is no longer connected over Wi-Fi or USB.");
                            if (rt.Base != req.Info.Base) throw new InvalidOperationException("The selected mod folder changed. Run Deep Scan again.");
                            long cached = 0;
                            foreach (var f in req.Info.Files)
                            {
                                uint c;
                                if (f.Size <= req.Info.FullCap() && WifiLimitV2212.TryCached(rt, f.Path, out c)) cached += f.Size;
                            }
                            req.Total -= cached;
                            WifiLimitV2212.Full = req;
                            ScanResultCacheV226.BypassThreadV226 = true;
                            fresh = BulkLinkEngineV2125.ScanItem(it.Row, BulkLinkEngineV2125.Deep, ct);
                            if (ct.IsCancellationRequested) wasCancelled = true;
                        }
                        catch (OperationCanceledException) { wasCancelled = true; }
                        catch (Exception ex) { req.Error = ex.Message; }
                        finally
                        {
                            WifiLimitV2212.Full = null;
                            ScanProgressV2210.Current = null;
                            ScanResultCacheV226.BypassThreadV226 = previousBypass;
                        }
                        var result = fresh; bool cancelNow = wasCancelled;
                        OnUi(() =>
                        {
                            if (gen != generation) return;
                            it.Busy = false;
                            if (cancelNow)
                            {
                                SetDeepStateV2210(it, "cancelled");
                            }
                            else
                            {
                                done++;
                                bar.Value = done;
                                if (batchEtaV2217 != null) { batchEtaV2217.ModFinished(); batchEtaV2217.SetMods(done, targets.Count); }   // v2.2.17
                                if (result != null && !result.Note.StartsWith("Scan failed"))
                                {
                                    Accept(result, true);
                                    SetDeepStateV2210(it, "done");
                                }
                                else SetDeepStateV2210(it, "failed");
                                string err = req.Error.Length > 0 ? req.Error : result != null && result.Note.StartsWith("Scan failed") ? result.Note : "";
                                status.Text = "Full check " + done + " / " + targets.Count + "  ·  " + it.ModName + (err.Length > 0 ? "  ·  " + err : "") + EtaSuffixV2217(batchEtaV2217);
                            }
                            cards.Remove(it);
                            Render();
                        });
                    }
                }
                finally
                {
                    OnUi(() =>
                    {
                        fullRunningV2212 = false;
                        if (batchEtaV2217 != null) { batchEtaV2217.Finish(); batchEtaV2217 = null; }   // v2.2.17
                        if (gen == generation)
                        {
                            scanning = false;
                            bar.Visibility = Visibility.Collapsed;
                            cancel.Content = "Close";
                            foreach (var it in targets)
                            {
                                it.Busy = false;
                                if (it.DeepStateV2210 == "queued" || it.DeepStateV2210 == "running")
                                    SetDeepStateV2210(it, ct.IsCancellationRequested ? "cancelled" : "failed");
                                cards.Remove(it);
                            }
                            if (ct.IsCancellationRequested) status.Text = "Full check cancelled — previous results kept for unfinished mods.";
                            else status.Text = "Full check finished — " + done + " of " + targets.Count + " mod(s).";
                        }
                        Render();
                    });
                }
            });
        }
    }
}

