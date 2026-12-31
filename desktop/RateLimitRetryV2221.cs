// v2.2.21 (Eric): when GameBanana rate limiting (429 / Retry-After, or 503 throttling) weakens a Deep Scan result,
// rescan that mod automatically after a cooldown, at most 2 retry rounds, keeping the better result.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;

namespace SwitchAutoUpdater
{
    public class RateLimitScanStateV2221
    {
        public int Hits;
        public double LostSeconds;
        public int RetryAfterSeconds;
        public bool BudgetRanOut;
        public DateTime WallStartUtc = DateTime.UtcNow;
    }

    public static class RateLimitRetryV2221
    {
        public const int MaxRetryRounds = 2;
        public const int DefaultCooldownSeconds = 45;
        public const int MaxWallSecondsPerRetry = 240;   // v2.2.22: 4 minutes (raised proportionally with 120 s budget)
        public const string BusyNote = "GameBanana was busy — scan again later";
        public static int CooldownOverrideForTest = -1;   // ms

        [ThreadStatic] static RateLimitScanStateV2221 current;
        [ThreadStatic] static RateLimitScanStateV2221 lastCompleted;
        public static RateLimitScanStateV2221 LastCompleted { get { return lastCompleted; } }
        public static void StoreFor(ComponentRow row, RateLimitScanStateV2221 s)
        {
            if (row != null && s != null) lock (gate) lastByMod[Key(row)] = s;
        }
        [ThreadStatic] public static bool RetryActive;          // during a retry, backoff waits do not consume the 120 s budget
        [ThreadStatic] static double pausedSeconds;
        [ThreadStatic] static DateTime retryWallStart;

        static readonly object gate = new object();
        static readonly Dictionary<string, RateLimitScanStateV2221> lastByMod = new Dictionary<string, RateLimitScanStateV2221>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> stillBusy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static RateLimitScanStateV2221 Current { get { return current; } }

        public static void BeginScan()
        {
            current = new RateLimitScanStateV2221();
            pausedSeconds = 0;
            if (RetryActive) retryWallStart = DateTime.UtcNow;
        }

        static string Key(ComponentRow row) { return row == null ? "" : ((row.SwitchPath ?? "") + "|" + (row.ModFolder ?? "") + "|" + (row.Component ?? "")); }

        public static RateLimitScanStateV2221 EndScan(ComponentRow row)
        {
            var s = current;
            current = null;
            if (s != null) lastCompleted = s;
            if (s != null && row != null) lock (gate) lastByMod[Key(row)] = s;
            return s;
        }

        public static RateLimitScanStateV2221 LastFor(ComponentRow row)
        {
            lock (gate) { RateLimitScanStateV2221 s; return row != null && lastByMod.TryGetValue(Key(row), out s) ? s : null; }
        }

        static int StatusCode(Exception ex)
        {
            var we = ex as WebException;
            var r = we != null ? we.Response as HttpWebResponse : null;
            return r != null ? (int)r.StatusCode : 0;
        }

        public static bool IsRateLimit(Exception ex)
        {
            int c = StatusCode(ex);
            return c == 429 || c == 503;
        }

        static int RetryAfter(Exception ex)
        {
            try
            {
                var r = ((WebException)ex).Response as HttpWebResponse;
                string h = r != null ? r.Headers["Retry-After"] : null;
                int s;
                if (!string.IsNullOrEmpty(h) && int.TryParse(h.Trim(), out s)) return Math.Max(0, Math.Min(600, s));
                DateTime d;
                if (!string.IsNullOrEmpty(h) && DateTime.TryParse(h, out d)) return (int)Math.Max(0, Math.Min(600, (d.ToUniversalTime() - DateTime.UtcNow).TotalSeconds));
            }
            catch { }
            return 0;
        }

        // Called when a GameBanana request failed; records 429 / 503 responses for the current scan.
        public static void NoteException(Exception ex)
        {
            try
            {
                var s = current;
                if (s == null || !IsRateLimit(ex)) return;
                s.Hits++;
                int ra = RetryAfter(ex);
                if (ra > s.RetryAfterSeconds) s.RetryAfterSeconds = ra;
            }
            catch { }
        }

        public static void NoteRateLimitForTest(int retryAfterSeconds)
        {
            var s = current;
            if (s == null) return;
            s.Hits++;
            if (retryAfterSeconds > s.RetryAfterSeconds) s.RetryAfterSeconds = retryAfterSeconds;
        }

        // Records time lost waiting because of rate limiting.
        public static void NoteWait(double seconds)
        {
            var s = current;
            if (s != null && seconds > 0) s.LostSeconds += seconds;
        }

        // Sleep that, during a retry, pauses the 120 s budget clock (deadline and scan start move forward),
        // while the retry's total wall time stays capped at 4 minutes.
        public static void BackoffSleep(int ms)
        {
            if (ms <= 0) return;
            var started = DateTime.UtcNow;
            try
            {
                if (RetryActive && DeepFileMatchV2211.BudgetDeadlineUtc != DateTime.MaxValue)
                {
                    double wall = (DateTime.UtcNow - retryWallStart).TotalSeconds;
                    int allowed = (int)Math.Max(0, (MaxWallSecondsPerRetry - wall) * 1000);
                    ms = Math.Min(ms, allowed);
                }
                if (ms > 0) Thread.Sleep(ms);
            }
            finally
            {
                double slept = (DateTime.UtcNow - started).TotalSeconds;
                NoteWait(slept);
                if (RetryActive)
                {
                    pausedSeconds += slept;
                    if (DeepFileMatchV2211.BudgetDeadlineUtc != DateTime.MaxValue) DeepFileMatchV2211.BudgetDeadlineUtc = DeepFileMatchV2211.BudgetDeadlineUtc.AddSeconds(slept);
                    if (DeepFileMatchV2211.ScanStartedUtcV2218 != DateTime.MinValue) DeepFileMatchV2211.ScanStartedUtcV2218 = DeepFileMatchV2211.ScanStartedUtcV2218.AddSeconds(slept);
                }
            }
        }

        public static double PausedSeconds { get { return RetryActive ? pausedSeconds : 0; } }

        // Stopwatch elapsed without the time spent waiting on rate limits during a retry.
        public static double ElapsedSeconds(System.Diagnostics.Stopwatch sw)
        {
            return sw.Elapsed.TotalSeconds - PausedSeconds;
        }

        public static bool WallCapReached()
        {
            return RetryActive && (DateTime.UtcNow - retryWallStart).TotalSeconds > MaxWallSecondsPerRetry;
        }

        public static int BestConfidence(List<BulkCandV2200> list)
        {
            if (list == null || list.Count == 0) return 0;
            return list.Max(c => c != null ? c.Confidence : 0);
        }

        public static bool Weak(List<BulkCandV2200> list, RateLimitScanStateV2221 s)
        {
            if (s != null && s.BudgetRanOut) return true;
            if (list == null || list.Count == 0) return true;
            if (BulkLinkEngineV2125.IsNoReliableMatchV2218(list)) return true;
            return BestConfidence(list) < 85;
        }

        // Affected = hit rate limiting AND the result came out weak.
        public static bool Affected(ComponentRow row, List<BulkCandV2200> list)
        {
            var s = LastFor(row);
            return s != null && s.Hits > 0 && Weak(list, s);
        }

        public static int CooldownMs(IEnumerable<ComponentRow> rows)
        {
            if (CooldownOverrideForTest >= 0) return CooldownOverrideForTest;
            int ra = 0;
            if (rows != null) foreach (var r in rows) { var s = LastFor(r); if (s != null && s.RetryAfterSeconds > ra) ra = s.RetryAfterSeconds; }
            return (ra > 0 ? ra : DefaultCooldownSeconds) * 1000;
        }

        // Better = higher best confidence; a "No reliable match" result loses to any real pick.
        public static bool Better(List<BulkCandV2200> candidate, List<BulkCandV2200> currentBest)
        {
            if (candidate == null) return false;
            if (currentBest == null) return true;
            bool cn = candidate.Count == 0 || BulkLinkEngineV2125.IsNoReliableMatchV2218(candidate);
            bool bn = currentBest.Count == 0 || BulkLinkEngineV2125.IsNoReliableMatchV2218(currentBest);
            if (cn != bn) return !cn;
            return BestConfidence(candidate) > BestConfidence(currentBest);
        }

        public static List<BulkCandV2200> CachedDeep(ComponentRow row)
        {
            try { bool stale; return ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Deep, 1, out stale); } catch { return null; }
        }

        // One retry of a mod's Deep Scan, ignoring the saved result. Returns the fresh candidates.
        public static List<BulkCandV2200> RetryScan(ComponentRow row, CancellationToken ct)
        {
            bool prevBypass = ScanResultCacheV226.BypassThreadV226, prevRetry = RetryActive;
            RetryActive = true;
            ScanResultCacheV226.BypassThreadV226 = true;
            try
            {
                var fresh = BulkLinkEngineV2125.Candidates(row, BulkLinkEngineV2125.Deep, 1, ct);
                if (BulkLinkEngineV2125.ScanHookForTestV2200 != null || BulkLinkEngineV2125.LookupHookForTest != null)
                {
                    ScanResultCacheV226.Put(row, BulkLinkEngineV2125.Deep, 1, fresh);   // test hooks skip the cache path
                    return fresh;
                }
                return CachedDeep(row) ?? fresh;
            }
            finally { ScanResultCacheV226.BypassThreadV226 = prevBypass; RetryActive = prevRetry; }
        }

        // Retries affected mods at the end of a batch / background pass: cooldown, one at a time, paced, max 2 rounds.
        // progress(text) reports to the existing readout. Returns how many mods are still affected.
        public static int RetryAffected(List<ComponentRow> rows, CancellationToken ct, Action<string> progress)
        {
            var pending = (rows ?? new List<ComponentRow>()).Where(r => r != null).Distinct().Where(r => Affected(r, CachedDeep(r))).ToList();
            if (pending.Count == 0) return 0;
            var best = new Dictionary<ComponentRow, List<BulkCandV2200>>();
            foreach (var r in pending) best[r] = CachedDeep(r);
            for (int round = 1; round <= MaxRetryRounds && pending.Count > 0 && !ct.IsCancellationRequested; round++)
            {
                string head = "Rechecking " + pending.Count + " mod" + (pending.Count == 1 ? "" : "s") + " that were rate-limited";
                if (progress != null) progress(head + " (waiting for GameBanana)…");
                BackgroundEtaV2217.Start("rlretry", head, pending.Count, "mods", true, DeepFileMatchV2211.MaxScanSeconds);
                try
                {
                    int wait = CooldownMs(pending);
                    var until = DateTime.UtcNow.AddMilliseconds(wait);
                    while (DateTime.UtcNow < until && !ct.IsCancellationRequested) Thread.Sleep(250);
                    var next = new List<ComponentRow>();
                    int done = 0;
                    foreach (var row in pending)
                    {
                        if (ct.IsCancellationRequested) break;
                        if (progress != null) progress(head + ": " + (done + 1) + " of " + pending.Count + " (" + row.Component + ")");
                        BackgroundEtaV2217.Report("rlretry", done, pending.Count, row.Component);
                        List<BulkCandV2200> retry = null;
                        try { retry = RetryScan(row, ct); } catch { }
                        var orig = best[row];
                        if (Better(retry, orig)) best[row] = retry;
                        else if (orig != null)
                        {
                            try { ScanResultCacheV226.Put(row, BulkLinkEngineV2125.Deep, 1, orig); } catch { }
                        }
                        bool still = Affected(row, best[row]);
                        if (still && round < MaxRetryRounds) next.Add(row);
                        MarkBusy(row, still);
                        done++;
                        BackgroundEtaV2217.Report("rlretry", done, pending.Count, row.Component);
                        BackgroundEtaV2217.ModFinished("rlretry");
                        if (!ct.IsCancellationRequested) Thread.Sleep(1500);
                    }
                    pending = next;
                }
                finally { BackgroundEtaV2217.End("rlretry"); }
            }
            int busy = 0;
            foreach (var kv in best) if (IsBusy(kv.Key)) busy++;
            return busy;
        }

        public static void MarkBusy(ComponentRow row, bool busy)
        {
            if (row == null) return;
            lock (gate) { if (busy) stillBusy.Add(Key(row)); else stillBusy.Remove(Key(row)); }
        }

        public static bool IsBusy(ComponentRow row)
        {
            lock (gate) return row != null && stillBusy.Contains(Key(row));
        }

        public static string WithBusyNote(ComponentRow row, string text)
        {
            if (!IsBusy(row)) return text ?? "";
            string t = text ?? "";
            return t.Contains(BusyNote) ? t : (t.Length > 0 ? t + " · " : "") + BusyNote;
        }
    }
}
