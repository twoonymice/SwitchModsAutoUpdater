// v2.2.19 (Eric): a mod that only has a Quick Scan result (no Deep Scan result and no link) gets ONE background Deep Scan.
// After that it has a Deep Scan result and is never scanned automatically again. Low priority, paced, batched consent at the end.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        static readonly HashSet<string> quickOnlyAttemptedV2219 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int quickOnlyRunningV2219;
        public static int QuickOnlyDeepScansForTestV2219;

        // Quick-scan-only: saved Quick Scan result exists, no saved Deep Scan result, not linked.
        public static bool IsQuickOnlyV2219(ComponentRow row)
        {
            try
            {
                if (row == null || !row.IsCosmeticMod) return false;
                if (LinkedStatusRule.IsLinked(row)) return false;
                bool stale;
                if (ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Deep, 1, out stale) != null) return false;
                return ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Quick, 1, out stale) != null;
            }
            catch { return false; }
        }

        public static List<ComponentRow> QuickOnlyRowsV2219(IEnumerable<ComponentRow> rows)
        {
            var res = new List<ComponentRow>();
            if (rows == null) return res;
            foreach (var r in rows.Where(x => x != null).Distinct())
            {
                string k = ScanResultCacheV226.DeviceId(r) + "|" + ScanResultCacheV226.ModKey(r);
                lock (quickOnlyAttemptedV2219) if (quickOnlyAttemptedV2219.Contains(k)) continue;
                if (IsQuickOnlyV2219(r)) res.Add(r);
            }
            return res;
        }

        public void StartQuickOnlyDeepScansV2219()
        {
            try
            {
                if (isTestMode || Program.SelfTestRunV1422) return;
                var rows = smashRows.ToList();
                if (rows.Count == 0) return;
                if (Interlocked.CompareExchange(ref quickOnlyRunningV2219, 1, 0) != 0) return;
                var t = new Thread(() => QuickOnlyLoopV2219(rows)) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                t.Start();
            }
            catch { Interlocked.Exchange(ref quickOnlyRunningV2219, 0); }
        }

        void QuickOnlyLoopV2219(List<ComponentRow> rows)
        {
            bool prevBatch = ExtraCheckConsentV2218.BatchMode;
            int done = 0;
            try
            {
                Thread.Sleep(5000);   // let the list settle after the update check
                var todo = QuickOnlyRowsV2219(rows);
                if (todo.Count == 0) return;
                ExtraCheckConsentV2218.BatchMode = true;   // consent prompts are collected and asked once at the end
                BackgroundEtaV2217.Start("bgquickonly", "Background Deep Scan of quick-scan-only mods", todo.Count, "mods", true, DeepFileMatchV2211.MaxScanSeconds);
                foreach (var row in todo)
                {
                    string k = ScanResultCacheV226.DeviceId(row) + "|" + ScanResultCacheV226.ModKey(row);
                    lock (quickOnlyAttemptedV2219) quickOnlyAttemptedV2219.Add(k);   // one attempt per session
                    BackgroundEtaV2217.Report("bgquickonly", done, todo.Count, row.Component);
                    try
                    {
                        if (!LinkedStatusRule.IsLinked(row))
                        {
                            BulkLinkEngineV2125.Candidates(row, BulkLinkEngineV2125.Deep, 1, CancellationToken.None);
                            QuickOnlyDeepScansForTestV2219++;
                        }
                    }
                    catch { }
                    done++;
                    BackgroundEtaV2217.Report("bgquickonly", done, todo.Count, row.Component);
                    BackgroundEtaV2217.ModFinished("bgquickonly");
                    Thread.Sleep(1500);   // paced, to stay friendly with GameBanana's rate limit
                }
                BackgroundEtaV2217.End("bgquickonly");
                try
                {
                    RateLimitRetryV2221.RetryAffected(todo, CancellationToken.None, t => Dispatcher.BeginInvoke(new Action(() => AppendLog(t))));   // v2.2.21
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    AppendLog("Background Deep Scan finished for " + done + " quick-scan-only mod" + (done == 1 ? "" : "s") + ".");
                    OfferQuickOnlyExtraChecksV2219();
                }));
            }
            catch { }
            finally
            {
                ExtraCheckConsentV2218.BatchMode = prevBatch;
                try { BackgroundEtaV2217.End("bgquickonly"); } catch { }
                Interlocked.Exchange(ref quickOnlyRunningV2219, 0);
            }
        }

        void OfferQuickOnlyExtraChecksV2219()
        {
            try
            {
                var pending = ExtraCheckConsentV2218.TakeBatch();
                if (pending.Count == 0) return;
                if (!ExtraCheckConsentV2218.Ask(this, pending, true)) return;
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    ExtraCheckConsentV2218.AllowExtraNow = true;
                    try
                    {
                        foreach (var p in pending)
                        {
                            var row = p.Row ?? smashRows.FirstOrDefault(r => string.Equals(r.ModFolder ?? r.Component ?? "", p.Folder, StringComparison.OrdinalIgnoreCase));
                            if (row == null) continue;
                            ScanResultCacheV226.IgnoreCacheV226 = true;
                            try { BulkLinkEngineV2125.ScanItem(row, BulkLinkEngineV2125.Deep, CancellationToken.None); }
                            finally { ScanResultCacheV226.IgnoreCacheV226 = false; }
                        }
                    }
                    catch { }
                    finally { ExtraCheckConsentV2218.AllowExtraNow = false; }
                });
            }
            catch { }
        }
    }
}
