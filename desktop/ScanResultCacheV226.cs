
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace SwitchAutoUpdater
{
    // v2.2.6: persistent Quick / Deep Scan result cache in the app folder.
    public static class ScanResultCacheV226
    {
        public const string SCORING_VERSION = "2.2.18-3";   // v2.2.17: image matching (2.2.15) changed scores
        public const int TtlDays = 7;   // v2.2.19: no longer used for per-mod scan results (kept for other caches)
        public const int ConfidentPercentV2219 = 85;
        public static string DirOverrideForTest;
        public static bool IgnoreCacheV226;
        [ThreadStatic] public static bool BypassThreadV226;          // "Rescan all (ignore cache)"
        public static int HitsForTest, MissesForTest;
        [ThreadStatic] static bool ProvisionalForCallerV2217;
        public static bool LastHitProvisionalV2217 { get { return ProvisionalForCallerV2217; } }
        public static bool IsScoringVersionV2217(string v)
        {
            return !string.IsNullOrEmpty(v) && System.Text.RegularExpressions.Regex.IsMatch(v, @"^\d+\.\d+\.\d+-\d+$");
        }
        public static Action<ComponentRow, string> BackgroundRefreshV226;   // set by the dialog to refresh stale entries

        public class Entry
        {
            public string Key = "";
            public string Fingerprint = "";
            public string Scoring = "";
            public long SavedTicks;
            public bool Cached;   // runtime only
            public List<BulkCandV2200> Items = new List<BulkCandV2200>();
            public WifiLimitInfoV2212 WifiLimitV2212;   // v2.2.12 optional; older cached results stay valid
        }

        static readonly object gate = new object();

        static string Dir
        {
            get
            {
                string d = DirOverrideForTest ?? Path.Combine(Program.BaseDir ?? ".", "scan_cache_v226");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern bool GetVolumeInformation(string root, StringBuilder name, int nameSize, out uint serial, out uint maxComp, out uint flags, StringBuilder fsName, int fsSize);

        static string Hash(string s)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""))).Replace("-", "").Substring(0, 24);
        }

        public static string DeviceId(ComponentRow row)
        {
            try
            {
                if (EmulatorModeV200.On)
                {
                    string root = SourceRankerV2200.RootOverride ?? (ModStateBusV2121.RootProvider != null ? ModStateBusV2121.RootProvider() : "");
                    return "emu|" + (root ?? "").ToLowerInvariant();
                }
                var ftp = SwitchScanner.CachedSourceV221 as FtpFs;
                if (ftp != null && string.IsNullOrEmpty(SourceRankerV2200.ResolveDir(row))) return "ftp|" + ftp.Ip + "|" + ftp.Port;
                string dir = SourceRankerV2200.ResolveDir(row);
                if (dir.Length > 0)
                {
                    string root = Path.GetPathRoot(Path.GetFullPath(dir)) ?? "";
                    string serial = "";
                    try
                    {
                        var n = new StringBuilder(261); var f = new StringBuilder(261); uint s, m, fl;
                        if (GetVolumeInformation(root, n, n.Capacity, out s, out m, out fl, f, f.Capacity)) serial = s.ToString("X8") + "|" + n;
                    }
                    catch { }
                    return "local|" + root.ToLowerInvariant() + "|" + serial;
                }
                return "none";
            }
            catch { return "unknown"; }
        }

        public static string ModKey(ComponentRow row)
        {
            return ((row.SwitchPath ?? "") + "|" + (row.ModFolder ?? "") + "|" + (row.Component ?? "")).ToLowerInvariant();
        }

        public static string Fingerprint(ComponentRow row)
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append(row.Component ?? "").Append('|').Append(row.ModAuthors ?? "").Append('|');
                string dir = SourceRankerV2200.ResolveDir(row);
                IModTreeV221 tree = null;
                if (dir.Length > 0) tree = new LocalModTreeV221(dir);
                else { var rt = RemoteModScanV221.OpenFor(row, null); if (rt != null) tree = rt; }
                if (tree != null)
                {
                    foreach (var f in tree.AllFiles().OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                        sb.Append(f.Key.ToLowerInvariant()).Append(':').Append(f.Value).Append(';');
                    string toml = tree.ReadSmall("info.toml") ?? "";
                    sb.Append("|toml:").Append(Hash(toml));
                }
                return Hash(sb.ToString());
            }
            catch { return "nofp"; }
        }

        static string FileFor(string device, string mod, string mode, int page)
        {
            return Path.Combine(Dir, Hash(device + "|" + mod + "|" + mode + "|" + page) + ".json");
        }

        public static List<BulkCandV2200> TryGet(ComponentRow row, string mode, int page, out bool stale)
        {
            stale = false;
            if (IgnoreCacheV226 || BypassThreadV226 || row == null) return null;
            try
            {
                string path = FileFor(DeviceId(row), ModKey(row), mode, page);
                if (!File.Exists(path)) { MissesForTest++; return null; }
                Entry e;
                try { e = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 }.Deserialize<Entry>(File.ReadAllText(path)); }
                catch { try { File.Delete(path); } catch { } MissesForTest++; return null; }   // corrupt: ignore and rebuild
                if (e == null || e.Items == null) { MissesForTest++; return null; }
                bool olderScoringV2217 = e.Scoring != SCORING_VERSION;
                // v2.2.17: results scored by an earlier version are still shown right away, as provisional,
                // and refreshed in the background instead of blocking on a rescan.
                if (olderScoringV2217 && !IsScoringVersionV2217(e.Scoring)) { MissesForTest++; return null; }
                if (e.Fingerprint != Fingerprint(row)) { MissesForTest++; return null; }
                // v2.2.19: no time-based expiry. A saved result stays valid until the mod's files change,
                // the scoring version changes, or the source turns out to be missing. After a scoring change only
                // results that were not confidently matched (best pick under 85%) are refreshed in the background.
                bool confidentV2219 = e.Items.Count > 0 && e.Items.Max(c => c != null ? c.Confidence : 0) >= ConfidentPercentV2219;
                stale = olderScoringV2217 && !confidentV2219;
                ProvisionalForCallerV2217 = stale;
                HitsForTest++;
                WifiLimitV2212.Attach(e.Items, e.WifiLimitV2212);
                return e.Items;
            }
            catch { return null; }
        }

        public static void Put(ComponentRow row, string mode, int page, List<BulkCandV2200> items)
        {
            if (row == null || items == null) return;
            try
            {
                if (StorageJanitorV2218.SkipOptionalCaching) return;   // v2.2.18: low disk, skip optional caching
                var e = new Entry { Key = ModKey(row), Fingerprint = Fingerprint(row), Scoring = SCORING_VERSION, SavedTicks = DateTime.UtcNow.Ticks, Items = items };
                e.WifiLimitV2212 = WifiLimitV2212.Of(items);
                string path = FileFor(DeviceId(row), ModKey(row), mode, page);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 }.Serialize(e));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch { }
        }

        // The single-mod dialog keeps its own marker in the same cache, without changing other cached results.
        public static void PutSingleWifiLimitV2212(ComponentRow row, WifiLimitInfoV2212 info)
        {
            if (row == null) return;
            try
            {
                if (info == null || info.Count() == 0)
                {
                    string old = FileFor(DeviceId(row), ModKey(row), "Single Deep Scan limit v2212", 1);
                    if (File.Exists(old)) File.Delete(old);
                    return;
                }
                var list = new List<BulkCandV2200>();
                WifiLimitV2212.Attach(list, info);
                Put(row, "Single Deep Scan limit v2212", 1, list);
            }
            catch { }
        }

        public static WifiLimitInfoV2212 GetSingleWifiLimitV2212(ComponentRow row)
        {
            try
            {
                if (row == null || WifiLimitV2212.RemoteFor(row) == null) return null;
                bool stale;
                return WifiLimitV2212.Of(TryGet(row, "Single Deep Scan limit v2212", 1, out stale));
            }
            catch { return null; }
        }

        public static void ClearAll()
        {
            try { foreach (var f in Directory.GetFiles(Dir)) try { File.Delete(f); } catch { } } catch { }
        }
    
        // v2.2.17: default background refresh (used when no Link Sources dialog has registered one yet),
        // with a background ETA readout. Refreshes run one at a time on a low-priority thread.
        static readonly System.Collections.Generic.Queue<System.Collections.Generic.KeyValuePair<ComponentRow, string>> refreshQueueV2217 = new System.Collections.Generic.Queue<System.Collections.Generic.KeyValuePair<ComponentRow, string>>();
        static readonly System.Collections.Generic.HashSet<string> refreshSeenV2217 = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static bool refreshRunningV2217;
        static int refreshDoneV2217, refreshTotalV2217;
        public static int RefreshedForTestV2217;

        public static void EnsureBackgroundRefreshV2217()
        {
            if (BackgroundRefreshV226 == null) BackgroundRefreshV226 = QueueRefreshV2217;
        }

        public static void QueueRefreshV2217(ComponentRow row, string mode)
        {
            if (row == null) return;
            lock (refreshQueueV2217)
            {
                string k = ModKey(row) + "|" + mode;
                if (!refreshSeenV2217.Add(k)) return;
                refreshQueueV2217.Enqueue(new System.Collections.Generic.KeyValuePair<ComponentRow, string>(row, mode));
                refreshTotalV2217++;
                if (refreshRunningV2217) { BackgroundEtaV2217.Report("bgrefresh", refreshDoneV2217, refreshTotalV2217, null); return; }
                refreshRunningV2217 = true;
            }
            BackgroundEtaV2217.Start("bgrefresh", "Background refresh of saved scan results", refreshTotalV2217, "mods", true, 0);
            BackgroundEtaV2217.Report("bgrefresh", refreshDoneV2217, refreshTotalV2217, null);
            var t = new System.Threading.Thread(RefreshLoopV2217) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal };
            t.Start();
        }

        static void RefreshLoopV2217()
        {
            try
            {
                while (true)
                {
                    System.Collections.Generic.KeyValuePair<ComponentRow, string> job;
                    lock (refreshQueueV2217)
                    {
                        if (refreshQueueV2217.Count == 0)
                        {
                            refreshRunningV2217 = false; refreshSeenV2217.Clear(); refreshDoneV2217 = 0; refreshTotalV2217 = 0;
                            break;
                        }
                        job = refreshQueueV2217.Dequeue();
                    }
                    try
                    {
                        BypassThreadV226 = true;
                        BulkLinkEngineV2125.Candidates(job.Key, job.Value, 1, System.Threading.CancellationToken.None);
                        RefreshedForTestV2217++;
                    }
                    catch { }
                    finally { BypassThreadV226 = false; }
                    lock (refreshQueueV2217)
                    {
                        refreshDoneV2217++;
                        BackgroundEtaV2217.Report("bgrefresh", refreshDoneV2217, refreshTotalV2217, null);
                        BackgroundEtaV2217.ModFinished("bgrefresh");
                    }
                }
            }
            finally { BackgroundEtaV2217.End("bgrefresh"); }
        }
    }
}
