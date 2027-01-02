using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace SwitchAutoUpdater
{
    // v2.2.8: shared per-fighter skin index in the app folder.
    //  - category listings (candidate metadata) per Skins category
    //  - per candidate mod: its uploads (file id, name, size, url)
    //  - per upload: RawFileList paths, and sizes read from zip central directories / 7z headers
    // Reused across mods of the same fighter and across sessions. Within the TTL a warm run makes no network calls.
    // After the TTL, the category listing is refreshed (newest first; stops at mods already known and unchanged)
    // and existing entries are re-validated. A corrupt file is ignored and rebuilt.
    public static class SkinIndexV228
    {
        public const int TtlDays = 7;
        public const int MaxParallel = 5;
        public static int NetworkCallsForTest;
        // v2.2.10: the index stores raw GameBanana listings and file lists, not scores, so a scoring-version bump
        // must not throw the saved index away (2.2.9 did, which rebuilt whole fighter categories over the network).
        public static bool IndexVersionOkV2210(string v)
        {
            if (string.IsNullOrEmpty(v)) return false;
            return System.Text.RegularExpressions.Regex.IsMatch(v, @"^\d+\.\d+\.\d+-\d+$");
        }
        public static int RangeCallsForTest;
        // Test hooks: url -> body / url -> (from, length, total) -> bytes
        public static Func<string, string> TextHookForTest;
        public static Func<string, long, long, byte[]> RangeHookForTest;
        public static Dictionary<string, long> RangeTotalsForTest = new Dictionary<string, long>();


        // v2.2.23: do not wait for a download slot past the scan budget.
        static bool WaitGateV2223()
        {
            if (DeepFileMatchV2211.BudgetDeadlineUtc == DateTime.MaxValue || ExtraCheckConsentV2218.AllowExtraNow)
                return gate.WaitOne();
            int remain = (int)(DeepFileMatchV2211.BudgetDeadlineUtc - DateTime.UtcNow).TotalMilliseconds;
            if (remain < 1) return false;
            return gate.WaitOne(remain);
        }

        static readonly Semaphore gate = new Semaphore(MaxParallel, MaxParallel);
        static readonly Dictionary<string, DateTime> hostPause = new Dictionary<string, DateTime>();
        static readonly object fileLock = new object();

        public static string Dir { get { return Path.Combine(Program.BaseDir ?? ".", "scan_cache_v226", "skinindex_v228"); } }

        static void CountNet() { Interlocked.Increment(ref NetworkCallsForTest); }


        static void SetScanTimeoutV2218(HttpWebRequest req)
        {
            int timeout = 20000, rw = 30000;
            if (DeepFileMatchV2211.BudgetDeadlineUtc != DateTime.MaxValue && !ExtraCheckConsentV2218.AllowExtraNow)
            {
                int remain = (int)(DeepFileMatchV2211.BudgetDeadlineUtc - DateTime.UtcNow).TotalMilliseconds;
                if (remain < timeout) timeout = Math.Max(1, remain);
                if (remain < rw) rw = Math.Max(1, remain);
            }
            req.Timeout = timeout;
            req.ReadWriteTimeout = rw;
        }

        static void WaitHost(string url)
        {
            string host;
            try { host = new Uri(url).Host; } catch { return; }
            DateTime until;
            lock (hostPause) { if (!hostPause.TryGetValue(host, out until)) return; }
            double ms = (until - DateTime.UtcNow).TotalMilliseconds;
            if (ms > 0)
            {
                // v2.2.18: do not sleep past the Deep Scan ceiling.
                double cap = 30000;
                if (DeepFileMatchV2211.BudgetDeadlineUtc != DateTime.MaxValue && !ExtraCheckConsentV2218.AllowExtraNow)
                {
                    double remain = (DeepFileMatchV2211.BudgetDeadlineUtc - DateTime.UtcNow).TotalMilliseconds;
                    if (remain < cap) cap = Math.Max(0, remain);
                }
                if (cap > 0)
                {
                    var w0 = DateTime.UtcNow;
                    RateLimitRetryV2221.BackoffSleep((int)Math.Min(ms, cap));   // v2.2.21: records the wait; pauses the budget during retries
                    RateLimitRetryV2221.NoteWait(0);
                }
            }
        }

        [ThreadStatic] static bool lastGetTextFailedV2226;
        public static bool LastGetTextFailedV2226 { get { return lastGetTextFailedV2226; } }

        static void PauseHost(string url, int attempt, int retryAfterSec)
        {
            string host;
            try { host = new Uri(url).Host; } catch { return; }
            double ms = 1200 * Math.Pow(2, attempt);
            if (retryAfterSec > 0) ms = Math.Max(ms, Math.Min(retryAfterSec, 15) * 1000.0);
            lock (hostPause) hostPause[host] = DateTime.UtcNow.AddMilliseconds(ms);
        }

        static void PauseHost(string url, int attempt) { PauseHost(url, attempt, 0); }

        static int ParseRetryAfterSecV2226(Exception ex)
        {
            var we = ex as WebException;
            var r = we == null ? null : we.Response as HttpWebResponse;
            if (r == null) return 0;
            int sec;
            string ra = r.Headers == null ? null : r.Headers["Retry-After"];
            return !string.IsNullOrEmpty(ra) && int.TryParse(ra.Trim(), out sec) && sec > 0 ? sec : 0;
        }

        static bool Retryable(Exception ex)
        {
            var we = ex as WebException;
            if (we == null) return false;
            var r = we.Response as HttpWebResponse;
            if (r == null) return we.Status == WebExceptionStatus.Timeout || we.Status == WebExceptionStatus.ConnectFailure;
            int code = (int)r.StatusCode;
            return code == 429 || code >= 500;
        }

        // GET text with polite backoff on 429/5xx and a global parallelism limit.
        public static string GetText(string url)
        {
            lastGetTextFailedV2226 = false;
            if (TextHookForTest != null) { CountNet(); return TextHookForTest(url) ?? ""; }
            if (SourceRankerV2200.HttpHookForTest != null) { CountNet(); return SourceRankerV2200.HttpHookForTest(url) ?? ""; }
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (DeepFileMatchV2211.BudgetExpired) { lastGetTextFailedV2226 = true; return ""; }
                WaitHost(url);
                if (!WaitGateV2223()) { lastGetTextFailedV2226 = true; return ""; }
                try
                {
                    CountNet();
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    if (ServicePointManager.DefaultConnectionLimit < MaxParallel + 2) ServicePointManager.DefaultConnectionLimit = MaxParallel + 2;
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                    SetScanTimeoutV2218(req);
                    using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                    using (var r = req.GetResponse())
                    using (var s = new StreamReader(r.GetResponseStream())) return s.ReadToEnd();
                }
                catch (Exception ex)
                {
                    RateLimitRetryV2221.NoteException(ex);   // v2.2.21
                    UploadMatchV2218.NoteUploadErrorV2225(ex);
                    if (UploadMatchV2218.StopBackgroundUploadV2225()) { lastGetTextFailedV2226 = true; return ""; }
                    if (!Retryable(ex) || attempt == 3) { lastGetTextFailedV2226 = true; return ""; }
                    PauseHost(url, attempt, ParseRetryAfterSecV2226(ex));
                }
                finally { gate.Release(); }
            }
            lastGetTextFailedV2226 = true;
            return "";
        }

        // Range GET. from < 0 means the last -from bytes (size learned with HEAD). total receives the full size.
        public static byte[] GetRange(string url, long from, long len, out long total)
        {
            total = -1;
            if (RangeHookForTest != null)
            {
                CountNet(); Interlocked.Increment(ref RangeCallsForTest);
                long t; if (RangeTotalsForTest.TryGetValue(url, out t)) total = t;
                return RangeHookForTest(url, from, len);
            }
            if (SourceRankerV2200.HttpHookForTest != null) return null;   // offline tests never touch the network
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (DeepFileMatchV2211.BudgetExpired) return null;
                WaitHost(url);
                if (!WaitGateV2223()) return null;
                try
                {
                    CountNet(); Interlocked.Increment(ref RangeCallsForTest);
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    if (ServicePointManager.DefaultConnectionLimit < MaxParallel + 2) ServicePointManager.DefaultConnectionLimit = MaxParallel + 2;
                    long start = from, end;
                    if (from < 0)
                    {
                        long size = HeadSize(url);
                        if (size <= 0) return null;
                        start = Math.Max(0, size + from); end = size - 1;
                    }
                    else end = from + len - 1;
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                    req.AllowAutoRedirect = true; SetScanTimeoutV2218(req);
                    req.AddRange(start, end);
                    using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                    using (var r = (HttpWebResponse)req.GetResponse())
                    {
                        string cr = r.Headers["Content-Range"];
                        if (r.StatusCode != HttpStatusCode.PartialContent || string.IsNullOrEmpty(cr)) return null;
                        int slash = cr.LastIndexOf('/');
                        if (slash > 0) long.TryParse(cr.Substring(slash + 1).Trim(), out total);
                        using (var st = r.GetResponseStream())
                        using (var ms = new MemoryStream()) { using (var bs = new DeepFileMatchV2211.DlBudgetStream(st)) bs.CopyTo(ms); return ms.ToArray(); }
                    }
                }
                catch (Exception ex)
                {
                    RateLimitRetryV2221.NoteException(ex);   // v2.2.21
                    if (!Retryable(ex) || attempt == 3) return null;
                    PauseHost(url, attempt);
                }
                finally { gate.Release(); }
            }
            return null;
        }

        static long HeadSize(string url)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; SetScanTimeoutV2218(req); req.Method = "HEAD";
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var r = (HttpWebResponse)req.GetResponse()) if (r.ContentLength > 0) return r.ContentLength;
            }
            catch { }
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; SetScanTimeoutV2218(req);
                req.AddRange(0, 0);
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var r = (HttpWebResponse)req.GetResponse())
                {
                    string cr = r.Headers["Content-Range"];
                    int slash = (cr ?? "").LastIndexOf('/');
                    long t;
                    if (slash > 0 && long.TryParse(cr.Substring(slash + 1).Trim(), out t)) return t;
                }
            }
            catch { }
            return -1;
        }

        public static void ForEachParallel<T>(IList<T> items, Action<T> work, CancellationToken ct)
        {
            if (items.Count == 0) return;
            int next = -1;
            int n = Math.Min(MaxParallel, items.Count);
            var threads = new List<Thread>();
            for (int w = 0; w < n; w++)
            {
                var th = new Thread(() =>
                {
                    while (true)
                    {
                        if (ct.IsCancellationRequested) return;
                        int i = Interlocked.Increment(ref next);
                        if (i >= items.Count) return;
                        try { work(items[i]); } catch (OperationCanceledException) { return; } catch { }
                    }
                });
                th.IsBackground = true; threads.Add(th); th.Start();
            }
            foreach (var th in threads) th.Join();
            ct.ThrowIfCancellationRequested();
        }

        // ---------------- category listing ----------------
        public class CatMod
        {
            public string Id, Name, Author, Root, Sub, CatUrl, Version;
            public long Added, Modified;
        }

        class CatIndex { public DateTime Refreshed; public List<CatMod> Mods = new List<CatMod>(); }
        static readonly Dictionary<string, CatIndex> cats = new Dictionary<string, CatIndex>();

        static string CatFile(string cid) { return Path.Combine(Dir, "cat_" + cid + ".txt"); }

        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", " ").Replace("\r", ""); }
        static string Unesc(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length) { char c = s[++i]; sb.Append(c == 't' ? '\t' : c); }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        static CatIndex ReadCat(string cid)
        {
            try
            {
                string f = CatFile(cid);
                if (!File.Exists(f)) return null;
                var lines = File.ReadAllLines(f);
                if (lines.Length < 2 || lines[0] != "SKINIDX1" || !SkinIndexV228.IndexVersionOkV2210(lines[1])) return null;
                var ci = new CatIndex();
                if (!lines[2].StartsWith("REFRESH\t")) return null;
                ci.Refreshed = new DateTime(long.Parse(lines[2].Substring(8)), DateTimeKind.Utc);
                for (int i = 3; i < lines.Length; i++)
                {
                    if (lines[i].Length == 0) continue;
                    var p = lines[i].Split('\t');
                    if (p.Length < 9 || p[0] != "M") return null;
                    ci.Mods.Add(new CatMod { Id = p[1], Name = Unesc(p[2]), Author = Unesc(p[3]), Root = Unesc(p[4]), Sub = Unesc(p[5]), CatUrl = Unesc(p[6]), Version = Unesc(p[7]), Added = long.Parse(p[8]), Modified = p.Length > 9 ? long.Parse(p[9]) : 0 });
                }
                return ci.Mods.Count > 0 ? ci : null;
            }
            catch { return null; }   // corrupt index: ignore and rebuild
        }

        static void WriteCat(string cid, CatIndex ci)
        {
            try
            {
                lock (fileLock)
                {
                    Directory.CreateDirectory(Dir);
                    var sb = new StringBuilder();
                    sb.Append("SKINIDX1\n").Append(ScanResultCacheV226.SCORING_VERSION).Append('\n').Append("REFRESH\t").Append(ci.Refreshed.Ticks).Append('\n');
                    foreach (var m in ci.Mods)
                        sb.Append("M\t").Append(m.Id).Append('\t').Append(Esc(m.Name)).Append('\t').Append(Esc(m.Author)).Append('\t').Append(Esc(m.Root)).Append('\t').Append(Esc(m.Sub)).Append('\t').Append(Esc(m.CatUrl)).Append('\t').Append(Esc(m.Version)).Append('\t').Append(m.Added).Append('\t').Append(m.Modified).Append('\n');
                    string f = CatFile(cid), tmp = f + ".tmp";
                    File.WriteAllText(tmp, sb.ToString());
                    if (File.Exists(f)) File.Delete(f);
                    File.Move(tmp, f);
                }
            }
            catch { }
        }

        static string Obj(string o, string key)
        {
            int i = o.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (i < 0) return "";
            int b = o.IndexOf('{', i);
            if (b < 0) return "";
            int depth = 0;
            for (int j = b; j < o.Length; j++)
            {
                if (o[j] == '{') depth++;
                else if (o[j] == '}') { depth--; if (depth == 0) return o.Substring(b, j - b + 1); }
            }
            return "";
        }

        static List<CatMod> ParseCat(string json)
        {
            var res = new List<CatMod>();
            if (string.IsNullOrEmpty(json)) return res;
            foreach (var o in GameBananaClient.SplitTopLevelObjects(GameBananaClient.ExtractJsonArray(json, "_aRecords") ?? ""))
            {
                string model = GameBananaClient.JsonStr(o, "_sModelName");
                if (model.Length > 0 && !model.Equals("Mod", StringComparison.OrdinalIgnoreCase)) continue;
                long id = GameBananaClient.JsonLong(o, "_idRow");
                string name = GameBananaClient.JsonStr(o, "_sName");
                if (id <= 0 || name.Length == 0) continue;
                string sub = Obj(o, "_aSubCategory"), root = Obj(o, "_aRootCategory");
                res.Add(new CatMod
                {
                    Id = id.ToString(), Name = name, Author = GameBananaClient.JsonStr(Obj(o, "_aSubmitter"), "_sName"),
                    Root = GameBananaClient.JsonStr(root, "_sName"), Sub = GameBananaClient.JsonStr(sub, "_sName"),
                    CatUrl = GameBananaClient.JsonStr(sub, "_sProfileUrl"), Version = GameBananaClient.JsonStr(o, "_sVersion"),
                    Added = GameBananaClient.JsonLong(o, "_tsDateAdded"), Modified = GameBananaClient.JsonLong(o, "_tsDateModified")
                });
            }
            return res;
        }

        static string CatUrl(string cid, int page)
        {
            return "https://gamebanana.com/apiv11/Mod/Index?_nPage=" + page + "&_nPerpage=50&_aFilters[Generic_Category]=" + cid;
        }

        // Category candidates. Fresh index: no network. Stale index: pages newest-first until a page has no new or updated mods.
        public static List<CatMod> Category(string cid, CancellationToken ct)
        {
            CatIndex ci;
            lock (cats) { if (!cats.TryGetValue(cid, out ci)) { ci = ReadCat(cid); if (ci != null) cats[cid] = ci; } }
            if (ci != null && (DateTime.UtcNow - ci.Refreshed).TotalDays < TtlDays) return ci.Mods.ToList();
            var known = new Dictionary<string, CatMod>();
            if (ci != null) foreach (var m in ci.Mods) known[m.Id] = m;
            var merged = new Dictionary<string, CatMod>(known);
            bool ok = false;
            for (int page = 1; page <= 12; page++)
            {
                ct.ThrowIfCancellationRequested();
                string body = GetText(CatUrl(cid, page));
                var got = ParseCat(body);
                if (got.Count == 0) { if (page == 1 && ci == null) return new List<CatMod>(); if (page == 1) break; ok = true; break; }
                ok = true;
                int changed = 0;
                foreach (var m in got)
                {
                    CatMod old;
                    if (!known.TryGetValue(m.Id, out old) || old.Modified != m.Modified) changed++;
                    if (known.ContainsKey(m.Id) && known[m.Id].Modified != m.Modified) InvalidateMod(m.Id);
                    merged[m.Id] = m;
                }
                if (ci != null && changed == 0) break;      // nothing new or updated on this page: older pages are unchanged
                if (got.Count < 50) break;
            }
            if (!ok && ci != null) return ci.Mods.ToList();
            var nci = new CatIndex { Refreshed = DateTime.UtcNow, Mods = merged.Values.OrderByDescending(m => m.Added).ToList() };
            lock (cats) cats[cid] = nci;
            WriteCat(cid, nci);
            return nci.Mods.ToList();
        }

        // ---------------- per candidate mod ----------------
        public class Upload
        {
            public string Id, Name, Url;
            public long Size;
            public List<string> Raw;                                   // RawFileList paths
            public List<KeyValuePair<string, long>> Sized;             // path -> size (null = not read yet)
            public bool SizedTried;
        }

        public class ModEntry
        {
            public string ModId;
            public DateTime Fetched;
            public List<Upload> Uploads = new List<Upload>();
        }

        static readonly Dictionary<string, ModEntry> mods = new Dictionary<string, ModEntry>();

        static string ModFile(string id) { return Path.Combine(Dir, "mod_" + id + ".txt"); }

        static ModEntry ReadMod(string id)
        {
            try
            {
                string f = ModFile(id);
                if (!File.Exists(f)) return null;
                var lines = File.ReadAllLines(f);
                if (lines.Length < 3 || lines[0] != "SKINMOD1" || !SkinIndexV228.IndexVersionOkV2210(lines[1])) return null;
                var me = new ModEntry { ModId = id, Fetched = new DateTime(long.Parse(lines[2]), DateTimeKind.Utc) };
                Upload cur = null; string section = "";
                for (int i = 3; i < lines.Length; i++)
                {
                    string l = lines[i];
                    if (l.StartsWith("U\t"))
                    {
                        var p = l.Split('\t');
                        if (p.Length < 5) return null;
                        cur = new Upload { Id = p[1], Name = Unesc(p[2]), Size = long.Parse(p[3]), Url = Unesc(p[4]) };
                        me.Uploads.Add(cur); section = "";
                    }
                    else if (l == "RAW") { section = "RAW"; if (cur != null && cur.Raw == null) cur.Raw = new List<string>(); }
                    else if (l == "SIZED") { section = "SIZED"; if (cur != null) { cur.Sized = new List<KeyValuePair<string, long>>(); cur.SizedTried = true; } }
                    else if (l == "NOSIZES") { if (cur != null) cur.SizedTried = true; }
                    else if (cur != null && section == "RAW") cur.Raw.Add(Unesc(l));
                    else if (cur != null && section == "SIZED")
                    {
                        int t = l.IndexOf('\t');
                        if (t > 0) cur.Sized.Add(new KeyValuePair<string, long>(Unesc(l.Substring(t + 1)), long.Parse(l.Substring(0, t))));
                    }
                }
                // v2.2.26: auto-heal poisoned 0-upload cache files written by earlier versions during 429/timeout bursts
                if (me.Uploads.Count == 0 && lines[1] != ScanResultCacheV226.SCORING_VERSION) return null;
                return me;
            }
            catch { return null; }
        }

        static void WriteMod(ModEntry me)
        {
            try
            {
                lock (fileLock)
                {
                    Directory.CreateDirectory(Dir);
                    var sb = new StringBuilder();
                    sb.Append("SKINMOD1\n").Append(ScanResultCacheV226.SCORING_VERSION).Append('\n').Append(me.Fetched.Ticks).Append('\n');
                    foreach (var u in me.Uploads)
                    {
                        sb.Append("U\t").Append(u.Id).Append('\t').Append(Esc(u.Name)).Append('\t').Append(u.Size).Append('\t').Append(Esc(u.Url)).Append('\n');
                        if (u.Raw != null) { sb.Append("RAW\n"); foreach (var p in u.Raw) sb.Append(Esc(p)).Append('\n'); }
                        if (u.Sized != null) { sb.Append("SIZED\n"); foreach (var kv in u.Sized) sb.Append(kv.Value).Append('\t').Append(Esc(kv.Key)).Append('\n'); }
                        else if (u.SizedTried) sb.Append("NOSIZES\n");
                    }
                    string f = ModFile(me.ModId), tmp = f + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.WriteAllText(tmp, sb.ToString());
                    if (File.Exists(f)) File.Delete(f);
                    File.Move(tmp, f);
                }
            }
            catch { }
        }

        static void InvalidateMod(string id)
        {
            lock (mods) mods.Remove(id);
            try { if (File.Exists(ModFile(id))) File.Delete(ModFile(id)); } catch { }
        }

        public static ModEntry GetMod(string id)
        {
            lock (mods)
            {
                ModEntry me;
                if (mods.TryGetValue(id, out me)) return me;
                me = ReadMod(id);
                if (me != null) mods[id] = me;
                return me;
            }
        }

        // Uploads + RawFileList for one candidate (cheap). Uses the index when present.
        public static ModEntry EnsureRaw(string modId)
        {
            var me = GetMod(modId);
            if (me != null && (DateTime.UtcNow - me.Fetched).TotalDays < TtlDays && me.Uploads.All(u => u.Raw != null)) return me;
            string prof = GetText("https://gamebanana.com/apiv11/Mod/" + modId + "/ProfilePage");
            // v2.2.26: never cache an empty 0-upload ModEntry on transient failures (429 / 5xx / timeout / budget).
            if (string.IsNullOrEmpty(prof) && (lastGetTextFailedV2226 || DeepFileMatchV2211.BudgetExpired))
                return (me != null && me.Uploads.Count > 0) ? me : null;
            if (string.IsNullOrEmpty(prof) && me == null)
            {
                var none = new ModEntry { ModId = modId, Fetched = DateTime.UtcNow };
                lock (mods) mods[modId] = none;
                WriteMod(none);
                return none;
            }
            if (string.IsNullOrEmpty(prof)) return me;
            var nme = new ModEntry { ModId = modId, Fetched = DateTime.UtcNow };
            foreach (var o in GameBananaClient.SplitTopLevelObjects(GameBananaClient.ExtractJsonArray(prof, "_aFiles") ?? ""))
            {
                if (nme.Uploads.Count >= 6) break;
                long fid = GameBananaClient.JsonLong(o, "_idRow");
                if (fid <= 0) continue;
                nme.Uploads.Add(new Upload { Id = fid.ToString(), Name = GameBananaClient.JsonStr(o, "_sFile") ?? "", Url = GameBananaClient.JsonStr(o, "_sDownloadUrl") ?? "", Size = GameBananaClient.JsonLong(o, "_nFilesize") });
            }
            if (nme.Uploads.Count == 0) return (me != null && me.Uploads.Count > 0) ? me : null;
            bool anyRawFailed = false;
            foreach (var u in nme.Uploads)
            {
                Upload old = me == null ? null : me.Uploads.FirstOrDefault(x => x.Id == u.Id);
                if (old != null && me != null && (DateTime.UtcNow - me.Fetched).TotalDays < TtlDays && old.Raw != null) { u.Raw = old.Raw; u.Sized = old.Sized; u.SizedTried = old.SizedTried; }
                if (u.Raw == null)
                {
                    string body = GetText("https://gamebanana.com/apiv11/File/" + u.Id + "/RawFileList");
                    if (string.IsNullOrEmpty(body) && (lastGetTextFailedV2226 || DeepFileMatchV2211.BudgetExpired))
                    {
                        anyRawFailed = true;
                        continue;   // v2.2.26: do not poison u.Raw with an empty list on transient failure
                    }
                    u.Raw = (body ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("{") && !x.StartsWith("<")).ToList();
                }
            }
            if (!anyRawFailed || nme.Uploads.Any(u => u.Raw != null && u.Raw.Count > 0))
            {
                lock (mods) mods[modId] = nme;
                WriteMod(nme);
            }
            return nme;
        }

        public static void SaveMod(ModEntry me) { WriteMod(me); }

        public static RankedCandidateV2200 ToCandidate(CatMod m)
        {
            return new RankedCandidateV2200
            {
                Gb = new GbSearchCandidate { ModId = m.Id, Name = m.Name, Author = m.Author ?? "", ProfileUrl = "https://gamebanana.com/mods/" + m.Id, ThumbnailUrl = "" },
                Root = m.Root ?? "", Sub = m.Sub ?? "", CatUrl = m.CatUrl ?? "", Version = m.Version ?? ""
            };
        }

        public static void ClearMemoryForTest() { lock (cats) cats.Clear(); lock (mods) mods.Clear(); }
    }
}
