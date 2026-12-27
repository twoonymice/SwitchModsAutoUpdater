// v1.3.6: Progressive row-by-row loading. Phase 1 builds every row from local info only (no network) and reports it
// immediately; phase 2 resolves GitHub / GameBanana lookups in parallel and reports each row as it finishes.
// A CancellationToken stops both phases cleanly; cancelled scans never report rows.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SwitchAutoUpdater
{
    public class ProgressiveBuildOptions
    {
        public Action<ComponentRow, int, int> OnLocalRow;      // row (local info), index (1-based), total
        public Action<ComponentRow, int, int> OnResolvedRow;   // row (after lookup), resolved count, total
        public Action<int> OnTotal;                            // total rows known after local scan
        public CancellationToken Cancel = CancellationToken.None;
        public int Parallelism = 6;
        public bool QueryRemote = true;
        // Test hooks
        public Action<DetectedComponent> BeforeResolveForTest;
    }

    public class ProgressiveBuildResult
    {
        public List<ComponentRow> Rows = new List<ComponentRow>();
        public bool Cancelled = false;
        public int LocalEmitted = 0;
        public int Resolved = 0;
        public int Total = 0;
    }

    public static class ProgressiveRowBuilder
    {
        public static bool NeedsRemote(DetectedComponent c)
        {
            if (c == null || c.Disabled) return false;
            if (c.IsCosmeticMod) return !c.IsDisabledPlugin;
            if (c.IsDisabledPlugin) return false;
            if (c.Companions != null && c.Companions.Count > 0) return true;
            if (c.CompanionParent != null) return true;
            if (c.Entry != null && c.Entry.IsAssetComponent) return !string.IsNullOrEmpty(c.Repo);
            if (c.Custom) return false;
            return !string.IsNullOrEmpty(c.Repo);
        }

        static ScanResult Single(ScanResult scan, DetectedComponent c)
        {
            var s = new ScanResult { Ok = scan.Ok, Scope = scan.Scope, SourceDescription = scan.SourceDescription, Fs = scan.Fs };   // v1.4.7
            s.Components.Add(c);
            return s;
        }

        // Builds one row for one component. includeCompanions=false is used for the local phase so companion status
        // (which may hit GitHub) is deferred to the resolve phase.
        static ComponentRow BuildOne(ScanResult scan, DetectedComponent c, Dictionary<string, string> known, bool remote, List<string> log)
        {
            var rows = ReleaseChecker.BuildRows(Single(scan, c), known, remote, log);
            return rows.Count > 0 ? rows[0] : null;
        }

        public static ProgressiveBuildResult Build(ScanResult scan, Dictionary<string, string> known, List<string> log, ProgressiveBuildOptions o)
        {
            if (o == null) o = new ProgressiveBuildOptions();
            var res = new ProgressiveBuildResult();
            var comps = scan.Components.Where(c => !c.Disabled).ToList();
            res.Total = comps.Count;
            if (o.OnTotal != null) o.OnTotal(res.Total);

            // Phase 1: local rows, one by one.
            var pairs = new List<KeyValuePair<DetectedComponent, ComponentRow>>();
            foreach (var c in comps)
            {
                if (o.Cancel.IsCancellationRequested) { res.Cancelled = true; return res; }
                ComponentRow row;
                try { row = BuildOne(scan, c, known, false, log); }
                catch (Exception ex) { if (log != null) log.Add("Row build failed for " + c.Name + ": " + ex.Message); continue; }
                if (row == null) continue;
                if (o.QueryRemote && NeedsRemote(c))
                {
                    row.Latest = ModListCacheV1423.LoadingText;
                    row.Status = ModListCacheV1423.LoadingText;
                    row.StatusKind = "checking";
                    if (string.IsNullOrEmpty(row.Compat) || row.Compat == "—")
                        row.Compat = ModListCacheV1423.LoadingText;
                }
                pairs.Add(new KeyValuePair<DetectedComponent, ComponentRow>(c, row));
                res.Rows.Add(row);
                res.LocalEmitted++;
                if (o.Cancel.IsCancellationRequested) { res.Cancelled = true; return res; }
                if (o.OnLocalRow != null) o.OnLocalRow(row, res.LocalEmitted, res.Total);
            }
            res.Total = pairs.Count;

            if (!o.QueryRemote) { res.Resolved = pairs.Count; return res; }

            // Phase 2: remote lookups in parallel; each row is reported as soon as its lookup finishes.
            int resolved = 0;
            var logLock = new object();
            try
            {
                Parallel.ForEach(pairs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, o.Parallelism), CancellationToken = o.Cancel }, pair => LowPriorityWorkerV189.RunLowered(() =>
                {
                    var c = pair.Key; var row = pair.Value;
                    if (o.BeforeResolveForTest != null) o.BeforeResolveForTest(c);
                    if (NeedsRemote(c))
                    {
                        var localLog = new List<string>();
                        ComponentRow fresh = null;
                        try { fresh = BuildOne(scan, c, known, true, localLog); }
                        catch (Exception ex) { localLog.Add("Lookup failed for " + c.Name + ": " + ex.Message); }
                        if (log != null && localLog.Count > 0) lock (logLock) log.AddRange(localLog);
                        if (o.Cancel.IsCancellationRequested) return;
                        if (fresh != null) row.CopyFrom(fresh);
                        else { row.Status = "Check failed"; row.StatusKind = "error"; }
                    }
                    int n = Interlocked.Increment(ref resolved);
                    if (o.Cancel.IsCancellationRequested) return;
                    if (o.OnResolvedRow != null) o.OnResolvedRow(row, n, pairs.Count);
                }));
            }
            catch (OperationCanceledException) { res.Cancelled = true; }
            res.Resolved = resolved;
            if (o.Cancel.IsCancellationRequested) res.Cancelled = true;
            return res;
        }
    }
}
