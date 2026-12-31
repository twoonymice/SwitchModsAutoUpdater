// v2.2.21: lean self-tests for rate-limit rescans.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2221
    {
        static WebException Http(int code)
        {
            var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:9/");
            return new WebException("test", null, WebExceptionStatus.ProtocolError, new FakeRespV2221(code));
        }

        class FakeRespV2221 : WebResponse
        {
            readonly int code;
            public FakeRespV2221(int c) { code = c; }
            public override WebHeaderCollection Headers { get { return new WebHeaderCollection(); } }
        }

        public static void Run(Action<string, bool, string> check)
        {
            const string n1 = "252. v2.2.21: a Deep Scan weakened by GameBanana rate limiting is retried and the better result is kept; a strong result is not retried";
            string prevDir = ScanResultCacheV226.DirOverrideForTest;
            var prevHook = BulkLinkEngineV2125.ScanHookForTestV2200;
            int prevCd = RateLimitRetryV2221.CooldownOverrideForTest;
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_v2221_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(tmp, "scan_results");
                RateLimitRetryV2221.CooldownOverrideForTest = 0;
                var weak = new ComponentRow { Component = "Weak RL", ModFolder = "Weak RL", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Weak RL" };
                var strong = new ComponentRow { Component = "Strong RL", ModFolder = "Strong RL", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Strong RL" };
                ScanResultCacheV226.Put(weak, BulkLinkEngineV2125.Deep, 1, new List<BulkCandV2200> { new BulkCandV2200 { Title = "Weak RL", Confidence = 55 } });
                ScanResultCacheV226.Put(strong, BulkLinkEngineV2125.Deep, 1, new List<BulkCandV2200> { new BulkCandV2200 { Title = "Strong RL", Confidence = 96 } });
                foreach (var r in new[] { weak, strong })
                {
                    RateLimitRetryV2221.BeginScan();
                    RateLimitRetryV2221.NoteRateLimitForTest(0);
                    RateLimitRetryV2221.EndScan(r);
                }
                bool affWeak = RateLimitRetryV2221.Affected(weak, RateLimitRetryV2221.CachedDeep(weak));
                bool affStrong = RateLimitRetryV2221.Affected(strong, RateLimitRetryV2221.CachedDeep(strong));
                int calls = 0;
                BulkLinkEngineV2125.ScanHookForTestV2200 = (r, mode, page) =>
                {
                    calls++;
                    return new List<BulkCandV2200> { new BulkCandV2200 { Title = r.Component, Confidence = 93 } };
                };
                RateLimitRetryV2221.RetryAffected(new List<ComponentRow> { weak, strong }, System.Threading.CancellationToken.None, null);
                var retry = RateLimitRetryV2221.CachedDeep(weak);
                bool retriedWeak = calls == 1 && retry != null && RateLimitRetryV2221.BestConfidence(retry) == 93;
                bool strongKept = RateLimitRetryV2221.BestConfidence(RateLimitRetryV2221.CachedDeep(strong)) == 96;
                bool better = RateLimitRetryV2221.Better(retry, new List<BulkCandV2200> { new BulkCandV2200 { Title = "Weak RL", Confidence = 55 } });
                bool worseNotBetter = !RateLimitRetryV2221.Better(new List<BulkCandV2200> { new BulkCandV2200 { Confidence = 40 } }, retry);
                RateLimitRetryV2221.MarkBusy(weak, true);
                string note = RateLimitRetryV2221.WithBusyNote(weak, "No reliable match found");
                bool noted = note.Contains(RateLimitRetryV2221.BusyNote) && !note.Contains("Source missing");
                RateLimitRetryV2221.MarkBusy(weak, false);
                check(n1, affWeak && !affStrong && retriedWeak && strongKept && better && worseNotBetter && noted, "retriedWeak=" + retriedWeak + " strongKept=" + strongKept +  "affWeak=" + affWeak + " affStrong=" + affStrong + " better=" + better + " worseNotBetter=" + worseNotBetter + " noted=" + noted);
            }
            catch (Exception ex) { check(n1, false, ex.ToString()); }
            finally
            {
                ScanResultCacheV226.DirOverrideForTest = prevDir;
                BulkLinkEngineV2125.ScanHookForTestV2200 = prevHook;
                RateLimitRetryV2221.CooldownOverrideForTest = prevCd;
            }

            const string n2 = "253. v2.2.21: during a retry, time spent waiting on rate limits pauses the 120 s budget clock; outside retries it still counts";
            try
            {
                var prevDeadline = DeepFileMatchV2211.BudgetDeadlineUtc;
                var prevStart = DeepFileMatchV2211.ScanStartedUtcV2218;
                bool prevRetry = RateLimitRetryV2221.RetryActive;
                DeepFileMatchV2211.BudgetDeadlineUtc = DateTime.UtcNow.AddSeconds(DeepFileMatchV2211.MaxScanSeconds);
                DeepFileMatchV2211.ScanStartedUtcV2218 = DateTime.UtcNow;
                var d0 = DeepFileMatchV2211.BudgetDeadlineUtc;
                var s0 = DeepFileMatchV2211.ScanStartedUtcV2218;
                RateLimitRetryV2221.RetryActive = true;
                RateLimitRetryV2221.BeginScan();
                RateLimitRetryV2221.BackoffSleep(400);
                double movedDeadline = (DeepFileMatchV2211.BudgetDeadlineUtc - d0).TotalSeconds;
                double movedStart = (DeepFileMatchV2211.ScanStartedUtcV2218 - s0).TotalSeconds;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                System.Threading.Thread.Sleep(50);
                double elapsed = RateLimitRetryV2221.ElapsedSeconds(sw);
                bool paused = movedDeadline >= 0.35 && movedStart >= 0.35 && elapsed < sw.Elapsed.TotalSeconds - 0.3;
                RateLimitRetryV2221.EndScan(null);
                RateLimitRetryV2221.RetryActive = false;
                var d1 = DeepFileMatchV2211.BudgetDeadlineUtc;
                RateLimitRetryV2221.BackoffSleep(200);
                bool notPaused = Math.Abs((DeepFileMatchV2211.BudgetDeadlineUtc - d1).TotalSeconds) < 0.05;
                RateLimitRetryV2221.RetryActive = prevRetry;
                DeepFileMatchV2211.BudgetDeadlineUtc = prevDeadline;
                DeepFileMatchV2211.ScanStartedUtcV2218 = prevStart;
                check(n2, paused && notPaused, "movedDeadline=" + movedDeadline.ToString("0.00") + " movedStart=" + movedStart.ToString("0.00") + " elapsed=" + elapsed.ToString("0.00") + " notPaused=" + notPaused);
            }
            catch (Exception ex) { check(n2, false, ex.ToString()); }
        }
    }
}
