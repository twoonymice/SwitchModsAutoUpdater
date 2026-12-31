// v2.2.17: ETA helpers for the Link Sources dialogs (batch bar, per-mod Deep Scan / Full check bars).
using System;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public partial class BulkLinkSourcesDialogV2125
    {
        internal ScanEtaV2217 batchEtaV2217;
        string statusBaseV2217 = "";
        static readonly System.Collections.Generic.List<BulkLinkSourcesDialogV2125> liveV2217 = new System.Collections.Generic.List<BulkLinkSourcesDialogV2125>();

        internal void InitEtaV2217()
        {
            liveV2217.Add(this);
            ScanEtaUiV2217.EnsureTimer(Dispatcher);
            Closed += (s, e) => liveV2217.Remove(this);
        }

        // Called about once a second: refresh the batch ETA in the status line while a scan runs.
        internal static void TickBatchV2217()
        {
            foreach (var d in liveV2217.ToArray())
            {
                try
                {
                    if (d.batchEtaV2217 == null || !d.scanning || d.status == null) continue;
                    string cur = d.status.Text ?? "";
                    int k = cur.IndexOf("  ·  ~", StringComparison.Ordinal);
                    int k2 = cur.IndexOf("  ·  Estimating", StringComparison.Ordinal);
                    int k3 = cur.IndexOf("  ·  Almost done", StringComparison.Ordinal);
                    foreach (int kk in new[] { k2, k3 }) if (kk >= 0 && (k < 0 || kk < k)) k = kk;
                    string baseText = k >= 0 ? cur.Substring(0, k) : cur;
                    d.status.Text = baseText + EtaSuffixV2217(d.batchEtaV2217);
                }
                catch { }
            }
        }

        internal static string EtaSuffixV2217(ScanEtaV2217 eta)
        {
            if (eta == null) return "";
            try { return "  \u00B7  " + eta.Text(); } catch { return ""; }
        }

        internal static void ObserveItemEtaV2217(BulkLinkItemV2125 it, int d, int t, string stage)
        {
            try
            {
                if (it == null) return;
                if (it.EtaV2217 == null)
                {
                    bool full = stage != null && stage.StartsWith("Full check", StringComparison.Ordinal);
                    it.EtaV2217 = new ScanEtaV2217(full ? "full" : "deep", null, full ? 0 : DeepFileMatchV2211.MaxScanSeconds, false);
                }
                it.EtaV2217.Observe(d, t, stage);
            }
            catch { }
        }

        internal BulkLinkItemV2125 ItemsForTestV2217()
        {
            if (items.Count == 0)
            {
                foreach (var r in scopeRows)
                    items.Add(new BulkLinkItemV2125 { Row = r, ModName = r.Component ?? "", IsGameBanana = true });
                SetShowAllForTestV2210();
            }
            foreach (var i in items) i.Pinned = true;   // keep the test row visible under any threshold filter
            SetShowAllForTestV2210();
            return items.Count > 0 ? items[0] : null;
        }
        internal void ShowRunningDeepForTestV2217(BulkLinkItemV2125 it)
        {
            SetDeepStateV2210(it, "running");
            it.ProgStageV2210 = "Comparing candidates 1 of 4"; it.ProgDoneV2210 = 1; it.ProgTotalV2210 = 4;
            ObserveItemEtaV2217(it, 1, 4, it.ProgStageV2210);
            cards.Remove(it);
            Render();
        }

        internal void AttachItemEtaV2217(ProgressBar pb, BulkLinkItemV2125 it)
        {
            try
            {
                if (it.EtaV2217 == null) it.EtaV2217 = new ScanEtaV2217("deep", null, DeepFileMatchV2211.MaxScanSeconds, false);
                ScanEtaUiV2217.Attach(pb, it.EtaV2217);
            }
            catch { }
        }
    }
}
