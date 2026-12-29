// v2.1.23 (Eric): Sounds Manager speed-up. One in-memory cache of each mod's stage folders, music tracks, sound effects,
// audio presence and sound count, validated by last-write times, so a refresh only rescans the mods that changed.
// Also: timing log, cached conflict results and a refresh coalescer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class PerfLogV2123
    {
        public const string FileName = "desktop_app_perf.log";
        static readonly object gate = new object();

        public static void Write(string phase, string detail)
        {
            if (Program.SelfTestRunV1422) return;
            try
            {
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + phase + "] " + detail + "\r\n";
                lock (gate)
                {
                    string p = Path.Combine(Program.BaseDir ?? ".", FileName);
                    var fi = new FileInfo(p);
                    if (fi.Exists && fi.Length > 512 * 1024) File.Delete(p);
                    File.AppendAllText(p, line);
                }
            }
            catch { }
        }

        public static void Time(string phase, Stopwatch sw, string detail = "") { Write(phase, sw.ElapsedMilliseconds + " ms" + (string.IsNullOrEmpty(detail) ? "" : " " + detail)); }
    }

    // Folds any number of requests made close together into one run.
    public sealed class RefreshCoalescerV2123
    {
        readonly Dispatcher d;
        readonly Action run;
        readonly DispatcherTimer timer;
        readonly int delay;
        volatile bool pending, stopped;
        public int Requests, Runs;
        public RefreshCoalescerV2123(Dispatcher d, int delayMs, Action run)
        {
            this.d = d; this.run = run; delay = delayMs;
            timer = new DispatcherTimer(DispatcherPriority.Background, d) { Interval = TimeSpan.FromMilliseconds(Math.Max(1, delayMs)) };
            timer.Tick += (s, e) => Flush();
        }
        public void Request()
        {
            Interlocked.Increment(ref Requests);
            if (stopped || pending) return;
            if (!d.CheckAccess()) { try { d.BeginInvoke(new Action(Arm)); } catch { } return; }
            Arm();
        }
        void Arm()
        {
            if (stopped || pending) return;
            pending = true;
            if (delay <= 0) d.BeginInvoke(DispatcherPriority.Background, new Action(Flush));
            else timer.Start();
        }
        public void Flush()
        {
            timer.Stop();
            if (!pending || stopped) return;
            pending = false;
            Runs++;
            run();
        }
        public void Stop() { stopped = true; pending = false; timer.Stop(); }
    }

    public sealed class CachedModV2123
    {
        public string Path = "", Name = "";
        public long RootStamp, RootCreated;
        public int Generation;
        public List<KeyValuePair<string, long>> Watch = new List<KeyValuePair<string, long>>();
        public List<string> Stages = new List<string>();
        public List<string> StageIds = new List<string>();
        public List<BgmTrackV1514> Tracks = new List<BgmTrackV1514>();
        public List<SfxEntryV217> Sfx = new List<SfxEntryV217>();
        public bool HasStageDir, HasAudio;
        public string CountLabel = "", BestAudio = "", BestNote = "";
        public Dictionary<string, string> TrackStages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SfxStages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class SoundsSnapshotV2123
    {
        public string Root = "";
        public WorkspaceStateV217 Workspace;
        public List<string> EnabledDirs;
        public List<StageModEntryV160> Stages = new List<StageModEntryV160>();
        public List<BgmTrackV1514> Tracks = new List<BgmTrackV1514>();
        public List<SfxEntryV217> Sfx = new List<SfxEntryV217>();
        public HashSet<string> StageModNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, CachedModV2123> Mods = new Dictionary<string, CachedModV2123>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> ConflictCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<BgmTrackV1514, SoundCategoryV2117> TrackCats = new Dictionary<BgmTrackV1514, SoundCategoryV2117>();
        public ILookup<string, BgmTrackV1514> TracksByMod;
        public ILookup<string, SfxEntryV217> SfxByMod;
        public int Rescanned;
        public long ScanMs, ConflictMs;

        public CachedModV2123 Mod(string path)
        {
            CachedModV2123 m;
            if (path != null && Mods.TryGetValue(path, out m)) return m;
            return SoundsScanCacheV2123.ScanAndStore(path ?? "");
        }
        public CachedModV2123 Find(string path) { CachedModV2123 m; return path != null && Mods.TryGetValue(path, out m) ? m : null; }
        public int Conflicts(string folder) { int n; return folder != null && ConflictCounts.TryGetValue(folder, out n) ? n : 0; }
        public string Link(string path) { string l; return path != null && Links.TryGetValue(path, out l) ? l : ""; }
    }

    public static class SoundsScanCacheV2123
    {
        public static bool InSelfTest;          // run the fast path inside the self-test (synchronously)
        public static bool Legacy;              // benchmark: 2.1.22 behaviour
        public static bool Active { get { return !Legacy && (!Program.SelfTestRunV1422 || InSelfTest); } }

        [ThreadStatic] public static SoundsSnapshotV2123 Scope;
        [ThreadStatic] public static bool Rendering;

        static readonly object gate = new object();
        static readonly object scanGate = new object();
        static readonly Dictionary<string, CachedModV2123> mods = new Dictionary<string, CachedModV2123>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> dirty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly string[] WatchRoots = { "sound", "stream;" };
        public static int ScanCount;
        public static string LastScanned = "";
        static int generation;
        static volatile SoundsSnapshotV2123 latest;

        public static SoundsSnapshotV2123 Latest(string root) { var l = latest; return l != null && string.Equals(l.Root, root, StringComparison.OrdinalIgnoreCase) ? l : null; }

        public static void Clear() { lock (gate) { mods.Clear(); dirty.Clear(); latest = null; } }

        public static void Invalidate(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            lock (gate) dirty.Add(folder);
        }

        // Which bus events can have changed files inside a mod. Toggles only flip enabled state.
        public static void OnChange(ModStateChangeV2121 c)
        {
            if (c == null || c.Reason == "toggle" || c.Reason == "workspace" || c.Reason == "detector") return;
            foreach (var f in c.Folders) Invalidate(f);
        }

        internal static CachedModV2123 Lookup(string path)
        {
            if (!Active || string.IsNullOrEmpty(path)) return null;
            lock (gate) { CachedModV2123 m; return mods.TryGetValue(path, out m) ? m : null; }
        }

        internal static bool TryLink(string path, out string link)
        {
            link = "";
            var l = latest;
            return l != null && Active && path != null && l.Links.TryGetValue(path, out link);
        }

        public static string CountLabel(string path)
        {
            var m = Lookup(path);
            return m != null ? m.CountLabel : SoundBankV2120.QuickLabel(path);
        }

        static long Stamp(string p, bool file)
        {
            try
            {
                if (file) { var fi = new FileInfo(p); return fi.Exists ? fi.LastWriteTimeUtc.Ticks ^ (fi.Length << 1) : 0; }
                return Directory.GetLastWriteTimeUtc(p).Ticks;
            }
            catch { return -1; }
        }

        static bool FileWatch(string p) { return p.EndsWith(".xmsbt", StringComparison.OrdinalIgnoreCase) || SoundBankV2120.IsAudio(p); }

        static bool Valid(CachedModV2123 m)
        {
            foreach (var w in m.Watch) if (Stamp(w.Key, FileWatch(w.Key)) != w.Value) return false;
            return true;
        }

        internal static CachedModV2123 ScanAndStore(string path)
        {
            var di = new DirectoryInfo(path);
            var m = ScanMod(path, di.LastWriteTimeUtc.Ticks, di.CreationTimeUtc.Ticks);
            lock (gate) mods[path] = m;
            return m;
        }

        // One walk over the mod replaces the separate presence, best-file and count walks.
        static CachedModV2123 ScanMod(string path, long stamp, long created)
        {
            var prev = Scope; Scope = null;
            try
            {
                Interlocked.Increment(ref ScanCount);
                LastScanned = path;
                var m = new CachedModV2123 { Path = path, Name = System.IO.Path.GetFileName(path), RootStamp = stamp, RootCreated = created, Generation = Interlocked.Increment(ref generation), StageIds = null };
                var watch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string stDir = System.IO.Path.Combine(path, "stage");
                m.HasStageDir = Directory.Exists(stDir);
                if (m.HasStageDir)
                {
                    Watch(m, watch, stDir, false);
                    foreach (var sub in Directory.GetDirectories(stDir))
                    {
                        string f = System.IO.Path.GetFileName(sub);
                        if (!string.IsNullOrEmpty(f) && !f.EndsWith(".__swap_tmp__", StringComparison.OrdinalIgnoreCase)) m.Stages.Add(f);
                    }
                }
                foreach (var r in WatchRoots)
                {
                    string rd = System.IO.Path.Combine(path, r);
                    if (!Directory.Exists(rd)) continue;
                    Watch(m, watch, rd, false);
                    try { foreach (var sub in Directory.GetDirectories(rd, "*", SearchOption.AllDirectories)) Watch(m, watch, sub, false); } catch { }
                }
                var audio = new List<string>();
                try
                {
                    foreach (string f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                        if (SoundBankV2120.IsAudio(f)) audio.Add(f);
                }
                catch { }
                m.HasAudio = audio.Count > 0;
                if (m.HasAudio)
                {
                    m.Tracks = MusicManagerV1514.ScanOneV2123(path);
                    m.Sfx = SfxScannerV217.ScanOneV2123(path);
                    if (m.Tracks.Count > 0) Watch(m, watch, MusicManagerV1514.XmsbtPath(path), true);
                    int files = 0, sounds = 0, banks = 0, bankWatch = 0;
                    var playable = new List<string>();
                    foreach (string f in audio)
                    {
                        string parent = System.IO.Path.GetDirectoryName(f);
                        for (string up = parent; up != null && up.Length > path.Length; up = System.IO.Path.GetDirectoryName(up)) Watch(m, watch, up, false);
                        bool canPlay = SoundAudioDiscoveryV2118.IsPlayableAudioFile(f);
                        if (canPlay) playable.Add(f);
                        if (SoundBankV2120.ExtOf(f) == ".nus3bank") { banks++; continue; }
                        files++; sounds += SoundBankV2120.QuickCount(f);   // container table only, cached; never starts vgmstream
                        if (f.IndexOf("\\bank\\", StringComparison.OrdinalIgnoreCase) >= 0 && bankWatch++ < 8) Watch(m, watch, f, true);
                    }
                    m.CountLabel = files == 0 ? (banks > 0 ? SoundBankV2120.CountLabel(banks, 0) : "") : SoundBankV2120.CountLabel(files, sounds);
                    var note = "";
                    m.BestAudio = SoundAudioDiscoveryV2118.BestOfV2123(path, playable, banks > 0, out note);
                    m.BestNote = note;
                }
                if (m.HasAudio)
                {
                    m.StageIds = ThumbFallbackV217.StageFoldersUncachedV2123(path);
                    lock (gate) mods[path] = m;
                    foreach (var t in m.Tracks) m.TrackStages[t.FilePath] = TrackStageV2118.StageForTrack(t) ?? "";
                    foreach (var e in m.Sfx) m.SfxStages[e.SampleFile] = SoundsThumbResolverV2118.StageForSfx(e) ?? "";
                }
                return m;
            }
            finally { Scope = prev; }
        }

        static void Watch(CachedModV2123 m, HashSet<string> seen, string p, bool file)
        {
            if (seen.Add(p)) m.Watch.Add(new KeyValuePair<string, long>(p, Stamp(p, file)));
        }

        public static SoundsSnapshotV2123 Build(string root, bool withConflicts = true)
        {
            lock (scanGate)
            {
                var sw = Stopwatch.StartNew();
                var snap = new SoundsSnapshotV2123 { Root = root };
                var todo = new List<KeyValuePair<string, long[]>>();
                HashSet<string> forced;
                lock (gate) { forced = new HashSet<string>(dirty, StringComparer.OrdinalIgnoreCase); dirty.Clear(); }
                var checks = new List<CachedModV2123>();
                foreach (string sub in new[] { "mods", "disabled_mods" })
                {
                    var parent = new DirectoryInfo(System.IO.Path.Combine(root, "ultimate", sub));
                    if (!parent.Exists) continue;
                    string basePath = System.IO.Path.Combine(root, "ultimate", sub);
                    foreach (var di in parent.GetDirectories())
                    {
                        string p = System.IO.Path.Combine(basePath, di.Name);   // same spelling Directory.GetDirectories returns
                        long st = di.LastWriteTimeUtc.Ticks, cr = di.CreationTimeUtc.Ticks;
                        CachedModV2123 hit;
                        lock (gate) mods.TryGetValue(p, out hit);
                        if (hit != null && hit.RootStamp == st && hit.RootCreated == cr && !forced.Contains(di.Name)) { snap.Mods[p] = hit; if (hit.Watch.Count > 0) checks.Add(hit); }
                        else todo.Add(new KeyValuePair<string, long[]>(p, new[] { st, cr }));
                    }
                }
                var po = new ParallelOptions { MaxDegreeOfParallelism = 4 };
                var stale = new List<CachedModV2123>();
                Parallel.ForEach(checks, po, c => { if (!Valid(c)) lock (stale) stale.Add(c); });
                foreach (var c in stale) todo.Add(new KeyValuePair<string, long[]>(c.Path, new[] { c.RootStamp, c.RootCreated }));
                if (todo.Count > 0)
                {
                    try { BgmCatalogV1514.All(); BgmCatalogV1514.Lookup(""); } catch { }   // load the catalog before scanning in parallel
                    var fresh = new CachedModV2123[todo.Count];
                    Action<int> one = i =>
                    {
                        try { fresh[i] = ScanMod(todo[i].Key, todo[i].Value[0], todo[i].Value[1]); }
                        catch { fresh[i] = new CachedModV2123 { Path = todo[i].Key, Name = System.IO.Path.GetFileName(todo[i].Key), RootStamp = -1, StageIds = null }; }
                    };
                    if (todo.Count > 6) Parallel.For(0, todo.Count, po, one); else for (int i = 0; i < todo.Count; i++) one(i);
                    foreach (var f in fresh) { snap.Mods[f.Path] = f; lock (gate) mods[f.Path] = f; }
                }
                lock (gate)
                    foreach (var k in mods.Keys.ToList())
                        if (!snap.Mods.ContainsKey(k) && k.StartsWith(root, StringComparison.OrdinalIgnoreCase)) mods.Remove(k);
                snap.Rescanned = todo.Count;

                snap.Workspace = WorkspaceStateV217.Read(root, null);
                snap.EnabledDirs = MusicManagerV1514.EnabledModDirs(root, null);
                Scope = snap;
                try
                {
                    snap.Stages = StageModManagerV160.Scan(root) ?? snap.Stages;
                    snap.Tracks = MusicManagerV1514.ScanAllV190(root, null) ?? snap.Tracks;
                    snap.Sfx = SfxScannerV217.Scan(root) ?? snap.Sfx;
                }
                finally { Scope = null; }
                foreach (var s in snap.Stages) snap.StageModNames.Add((s.ModName ?? "").Trim());
                snap.TracksByMod = snap.Tracks.ToLookup(t => t.ModName ?? "", StringComparer.OrdinalIgnoreCase);
                snap.SfxByMod = snap.Sfx.ToLookup(t => t.ModName ?? "", StringComparer.OrdinalIgnoreCase);
                foreach (var t in snap.Tracks) snap.TrackCats[t] = SoundClassifierV2117.ClassifyTrackV2123(t, snap.StageModNames, snap.Mod(t.ModPath).HasStageDir);
                SourceLinkSnapshotV189.Invalidate();
                foreach (var m in snap.Mods.Values) if (m.HasAudio) snap.Links[m.Path] = UserLinkedSourceV2118.UrlForFolder(m.Path) ?? "";
                snap.ScanMs = sw.ElapsedMilliseconds;
                if (withConflicts)
                {
                    var cw = Stopwatch.StartNew();
                    snap.ConflictCounts = ManagerConflictCountsV2115.SnapshotV2123(root);
                    snap.ConflictMs = cw.ElapsedMilliseconds;
                }
                latest = snap;
                return snap;
            }
        }
    }

    public partial class ModConflictCache
    {
        int versionV2123;
        readonly object computeGateV2123 = new object();
        string memoKeyV2123;
        ConflictScanResult memoV2123;
        ArcEnabledState memoArcV2123;
        public int ComputesV2123;

        internal ConflictScanResult ComputedV2123()
        {
            lock (computeGateV2123)
            {
                Dictionary<string, HashSet<string>> view;
                ArcEnabledState arc;
                string key;
                lock (sync)
                {
                    arc = arcState;
                    // Stored sets are never edited in place, so a shallow view is safe for computing.
                    view = new Dictionary<string, HashSet<string>>(index, StringComparer.OrdinalIgnoreCase);
                    key = versionV2123 + "|";
                }
                if (arc != null)
                {
                    var sb = new StringBuilder(key).Append('A');
                    foreach (var k in view.Keys) sb.Append(arc.IsDisabledInArc(k) ? '0' : '1');
                    key = sb.ToString();
                }
                if (memoV2123 != null && memoKeyV2123 == key && ReferenceEquals(memoArcV2123, arc)) return memoV2123;
                var res = ModConflictDetector.ComputeFromIndex(view, arc);
                ComputesV2123++;
                memoKeyV2123 = key; memoArcV2123 = arc; memoV2123 = res;
                return res;
            }
        }
    }

    public static partial class ModConflictDetector
    {
        public static ConflictScanResult ComputeCachedV2123() { return Cache.ComputedV2123(); }
    }

    public static partial class ManagerConflictCountsV2115
    {
        public static Dictionary<string, int> SnapshotV2123(string root)
        {
            Clear();
            return CountsFor(root);
        }
        public static void SeedV2123(string root, Dictionary<string, int> map) { lock (gate) cache[root ?? ""] = map; }
    }
}
