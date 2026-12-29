// v1.8.9 (Eric): keep scrolling responsive during startup, background Smash loading and gallery population.
// - Low-priority background workers (ThreadPriority.BelowNormal).
// - Coalesced UI updates drained in small time-sliced batches at DispatcherPriority.Background,
//   so input and rendering always run first.
// - Read-only snapshot cache for source-link JSON files that were re-read from disk for every row.
// - Dark/gray backing panels for the SD free readout and the grouped ARCropolis controls.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class LowPriorityWorkerV189
    {
        public const ThreadPriority Priority = ThreadPriority.BelowNormal;

        public static Thread Start(string name, Action work)
        {
            var t = new Thread(delegate ()
            {
                try { work(); } catch { }
            });
            t.IsBackground = true;
            t.Priority = Priority;
            t.Name = name;
            t.Start();
            return t;
        }

        // Temporarily lowers the current thread (safe on thread-pool threads because it restores).
        public static void RunLowered(Action work)
        {
            Thread t = Thread.CurrentThread;
            ThreadPriority prev = ThreadPriority.Normal;
            bool changed = false;
            try
            {
                prev = t.Priority;
                if (prev > Priority) { t.Priority = Priority; changed = true; }
            }
            catch { }
            try { work(); }
            finally { if (changed) { try { t.Priority = prev; } catch { } } }
        }
    }

    // FIFO of UI-thread actions, flushed by ONE DispatcherPriority.Background callback per slice.
    public sealed class UiBatchQueueV189
    {
        public const DispatcherPriority Priority = DispatcherPriority.Background;
        readonly Dispatcher dispatcher;
        readonly object gate = new object();
        readonly Queue<Action> items = new Queue<Action>();
        readonly int budgetMs, maxItems;
        bool scheduled;
        public Action AfterBatch;
        public Func<bool> DeferWhile;
        public int SlicesRun;
        public int ItemsRun;

        public UiBatchQueueV189(Dispatcher d, int budgetMs, int maxItems)
        {
            dispatcher = d;
            this.budgetMs = budgetMs;
            this.maxItems = maxItems;
        }

        public int Pending { get { lock (gate) return items.Count; } }

        public void Post(Action a)
        {
            if (a == null || dispatcher == null) return;
            lock (gate)
            {
                items.Enqueue(a);
                if (scheduled) return;
                scheduled = true;
            }
            Schedule();
        }

        void Schedule()
        {
            try { dispatcher.BeginInvoke(Priority, new Action(Drain)); }
            catch { lock (gate) scheduled = false; }
        }

        void Drain()
        {
            if (DeferWhile != null && DeferWhile())
            {
                var retry = new DispatcherTimer(Priority, dispatcher) { Interval = TimeSpan.FromMilliseconds(80) };
                retry.Tick += delegate { retry.Stop(); Schedule(); };
                retry.Start();
                return;
            }
            var sw = Stopwatch.StartNew();
            int n = 0;
            while (n < maxItems)
            {
                Action a;
                lock (gate)
                {
                    if (items.Count == 0) break;
                    a = items.Dequeue();
                }
                try { a(); } catch { }
                n++;
                if (sw.ElapsedMilliseconds >= budgetMs) break;
            }
            SlicesRun++;
            ItemsRun += n;
            if (AfterBatch != null) { try { AfterBatch(); } catch { } }
            lock (gate)
            {
                if (items.Count == 0) { scheduled = false; return; }
            }
            Schedule();
        }
    }

    public static class ThumbSwapBatcherV189
    {
        public const int BudgetMs = 6;
        public const int MaxPerSlice = 12;
        static readonly object gate = new object();
        static UiBatchQueueV189 queue;
        static Dispatcher owner;

        public static UiBatchQueueV189 For(Dispatcher d)
        {
            lock (gate)
            {
                if (queue == null || !ReferenceEquals(owner, d))
                {
                    owner = d;
                    queue = new UiBatchQueueV189(d, BudgetMs, MaxPerSlice);
                    queue.DeferWhile = ScrollActivityV189.IsScrolling;
                }
                return queue;
            }
        }

        public static void Post(Dispatcher d, Action a)
        {
            if (d == null || a == null) return;
            For(d).Post(a);
        }
    }

    // Remembers when the user last scrolled, so background UI work can step aside.
    public static class ScrollActivityV189
    {
        public const int QuietMs = 220;
        static long lastTicks;
        public static void Note() { Interlocked.Exchange(ref lastTicks, DateTime.UtcNow.Ticks); }
        public static void Clear() { Interlocked.Exchange(ref lastTicks, 0); }
        public static bool IsScrolling()
        {
            long t = Interlocked.Read(ref lastTicks);
            if (t == 0) return false;
            long age = (DateTime.UtcNow.Ticks - t) / TimeSpan.TicksPerMillisecond;
            return age >= 0 && age < QuietMs;
        }
    }

    // Read-only parsed snapshots of sources_catalog.json, custom_sources.json and gamebanana_mods.json.
    // Previously every SourceUrl lookup re-read and re-parsed these files from disk.
    public static class SourceLinkSnapshotV189
    {
        public const int RevalidateMs = 750;
        static readonly object gate = new object();
        public static int DiskReadsForTest;

        sealed class Slot<T> where T : class
        {
            public string Path = "";
            public string Stamp = "";
            public T Value;
            public int CheckedAt;
        }

        static Slot<List<CatalogEntry>> catalog = new Slot<List<CatalogEntry>>();
        static Slot<Dictionary<string, string>> catalogRepos = new Slot<Dictionary<string, string>>();
        static Slot<Dictionary<string, CustomSource>> custom = new Slot<Dictionary<string, CustomSource>>();
        static Slot<Dictionary<string, GbModMapping>> mappings = new Slot<Dictionary<string, GbModMapping>>();
        static Slot<string> titleId = new Slot<string>();
        static Slot<Dictionary<string, BundleMeta>> meta = new Slot<Dictionary<string, BundleMeta>>();

        public static void Invalidate()
        {
            lock (gate)
            {
                catalog = new Slot<List<CatalogEntry>>();
                catalogRepos = new Slot<Dictionary<string, string>>();
                custom = new Slot<Dictionary<string, CustomSource>>();
                mappings = new Slot<Dictionary<string, GbModMapping>>();
                titleId = new Slot<string>();
                meta = new Slot<Dictionary<string, BundleMeta>>();
            }
        }

        static string StampOf(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                return fi.Exists ? fi.LastWriteTimeUtc.Ticks + "|" + fi.Length : "missing";
            }
            catch { return "missing"; }
        }

        static T Get<T>(Slot<T> s, string path, Func<T> load) where T : class
        {
            lock (gate)
            {
                int now = Environment.TickCount;
                bool samePath = s.Value != null && s.Path == path;
                if (samePath && !Program.SelfTestRunV1422 && unchecked(now - s.CheckedAt) < RevalidateMs) return s.Value;
                string stamp = StampOf(path);
                s.CheckedAt = now;
                if (samePath && s.Stamp == stamp) return s.Value;
                Interlocked.Increment(ref DiskReadsForTest);
                T v = load();
                s.Path = path; s.Stamp = stamp; s.Value = v;
                return v;
            }
        }

        public static List<CatalogEntry> CatalogEntries()
        {
            Slot<List<CatalogEntry>> s; lock (gate) s = catalog;
            return Get(s, Catalog.Path_, delegate { return Catalog.Load(); });
        }

        public static string CatalogRepo(string id)
        {
            Slot<Dictionary<string, string>> s; lock (gate) s = catalogRepos;
            var d = Get(s, Catalog.Path_, delegate
            {
                var m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in CatalogEntries()) if (e.Id != null && !m.ContainsKey(e.Id)) m[e.Id] = e.Repo;
                return m;
            });
            string repo;
            return d.TryGetValue(id ?? "", out repo) ? repo : null;
        }

        public static Dictionary<string, CustomSource> Custom()
        {
            Slot<Dictionary<string, CustomSource>> s; lock (gate) s = custom;
            return Get(s, SourceLinks.CustomPath, delegate { return SourceLinks.LoadCustom(); });
        }

        public static Dictionary<string, GbModMapping> Mappings()
        {
            Slot<Dictionary<string, GbModMapping>> s; lock (gate) s = mappings;
            return Get(s, GameBananaClient.MappingPath, delegate { return GameBananaClient.LoadMappings(); });
        }

        public static Dictionary<string, BundleMeta> Meta()
        {
            Slot<Dictionary<string, BundleMeta>> s; lock (gate) s = meta;
            return Get(s, Catalog.Path_, delegate { return SourceLinks.CatalogMeta(); });
        }

        public static string SmashTitleId()
        {
            Slot<string> s; lock (gate) s = titleId;
            return Get(s, Catalog.Path_, delegate { return Catalog.SmashTitleIdUncachedV189(); });
        }

        public static void WarmAsync()
        {
            LowPriorityWorkerV189.Start("SuaSourceSnapshotV189", delegate
            {
                try { CatalogRepo(""); } catch { }
                try { Custom(); } catch { }
                try { Mappings(); } catch { }
                try { Meta(); } catch { }
                try { SmashTitleId(); } catch { }
            });
        }
    }

    // Buffers desktop_app.log appends and writes them off the UI thread.
    public static class AsyncLogWriterV189
    {
        static readonly object gate = new object();
        static readonly object writeGate = new object();
        static StringBuilder buffer = new StringBuilder();
        static string path = "";
        static bool running;

        public static void Append(string file, string text)
        {
            if (string.IsNullOrEmpty(file)) return;
            bool start = false;
            lock (gate)
            {
                path = file;
                buffer.Append(text);
                if (!running) { running = true; start = true; }
            }
            if (start)
            {
                try { LowPriorityWorkerV189.Start("SuaLogWriterV189", Loop); }
                catch { lock (gate) running = false; Flush(); }
            }
        }

        static void Loop()
        {
            while (true)
            {
                Thread.Sleep(400);
                Flush();
                lock (gate)
                {
                    if (buffer.Length == 0) { running = false; return; }
                }
            }
        }

        public static void Flush()
        {
            lock (writeGate)
            {
                string text, file;
                lock (gate)
                {
                    if (buffer.Length == 0) return;
                    text = buffer.ToString(); file = path;
                    buffer = new StringBuilder();
                }
                try { File.AppendAllText(file, text); } catch { }
            }
        }
    }

    // Background loader for gallery card thumbnails: mod-folder lookup, disk cache, sidecars,
    // folder scans and texture decodes all run here instead of on the UI thread.
    public static class GalleryThumbLoaderV189
    {
        public const int MaxWorkers = 2;

        public sealed class Job
        {
            public string Key;
            public string Root;
            public ComponentRow Row;
            public string ModName;
            public string SourceKind;
            public string SourceUrl;
            public bool Smash;
            public bool KnownDir;
            public string Dir = "";
            public Dispatcher Ui;
            public List<Action<Job>> Waiters = new List<Action<Job>>();
            public BitmapSource Result;
            public string ResultKind = "";
            public bool Promoted;
        }

        static readonly object gate = new object();
        static readonly LinkedList<Job> high = new LinkedList<Job>();
        static readonly LinkedList<Job> low = new LinkedList<Job>();
        static readonly Dictionary<string, Job> inFlight = new Dictionary<string, Job>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, DateTime> misses = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        static int workers;
        public static int CompletedForTest;
        public static ThreadPriority LastWorkerPriorityForTest = ThreadPriority.Normal;
        public static int LastWorkerThreadForTest;

        public static void ClearMissesForTest() { lock (gate) misses.Clear(); }

        public static void Enqueue(Job job, Action<Job> done, bool urgent)
        {
            lock (gate)
            {
                Job existing;
                if (inFlight.TryGetValue(job.Key, out existing))
                {
                    existing.Waiters.Add(done);
                    if (urgent && low.Remove(existing)) high.AddLast(existing);
                    return;
                }
                job.Waiters.Add(done);
                inFlight[job.Key] = job;
                (urgent ? high : low).AddLast(job);
                if (workers < MaxWorkers)
                {
                    workers++;
                    LowPriorityWorkerV189.Start("SuaGalleryThumbV189", Loop);
                }
            }
        }

        public static void Promote(string key)
        {
            lock (gate)
            {
                Job j;
                if (inFlight.TryGetValue(key, out j) && !j.Promoted) { j.Promoted = true; if (low.Remove(j) || high.Remove(j)) high.AddFirst(j); }
            }
        }

        static void Loop()
        {
            LastWorkerPriorityForTest = Thread.CurrentThread.Priority;
            while (true)
            {
                Job job;
                lock (gate)
                {
                    var list = high.Count > 0 ? high : low;
                    if (list.Count == 0) { workers--; return; }
                    job = list.First.Value;
                    list.RemoveFirst();
                }
                try
                {
                    LastWorkerThreadForTest = Thread.CurrentThread.ManagedThreadId;
                    if (!job.KnownDir) job.Dir = MainWindow.ResolveLocalModDirV189(job.Root, job.Row) ?? "";
                    string missKey = job.Key + "|" + job.Dir;
                    bool missed;
                    lock (gate)
                    {
                        DateTime at;
                        missed = misses.TryGetValue(missKey, out at) && (DateTime.UtcNow - at).TotalMinutes < 10;
                    }
                    if (!missed)
                    {
                        string kind;
                        job.Result = ModThumbnailsV161.LoadGalleryThumbV189(job.Dir, job.ModName, job.Smash, job.SourceKind, job.SourceUrl, out kind);
                        job.ResultKind = kind ?? "";
                        if (job.Result == null)
                            lock (gate)
                            {
                                if (misses.Count > 2000) misses.Clear();
                                misses[missKey] = DateTime.UtcNow;
                            }
                    }
                }
                catch { job.Result = null; }
                List<Action<Job>> waiters;
                lock (gate)
                {
                    inFlight.Remove(job.Key);
                    waiters = job.Waiters;
                    CompletedForTest++;
                }
                Job finished = job;
                foreach (var w in waiters)
                {
                    var cb = w;
                    if (finished.Ui != null) ThumbSwapBatcherV189.Post(finished.Ui, delegate { cb(finished); });
                    else { try { cb(finished); } catch { } }
                }
            }
        }

        public static bool WaitIdleForTest(int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                lock (gate) if (inFlight.Count == 0 && workers == 0) return true;
                Thread.Sleep(15);
            }
            return false;
        }
    }

    public static partial class ModThumbnailsV161
    {
        // UI-thread side: only the in-memory cache is consulted. No disk access.
        public static Border MakeGalleryBoxV189(string modDir, string modName, double size, string tag, bool smashPlaceholder,
            string sourceKind, string sourceUrl, bool mayBeNro, out bool needsLoad)
        {
            BitmapSource bmp = null; string kind = "";
            bool hit = TryGetMemThumbV17130(modDir, modName, sourceKind, out bmp, out kind);
            if (hit && mayBeNro && kind == ThumbKindOnlineV17129) { hit = false; bmp = null; kind = ""; }
            if (!hit && !mayBeNro && !string.IsNullOrEmpty(sourceUrl))
            {
                BitmapSource online;
                if (TryGetMemOnlineThumbV17130(sourceUrl, out online))
                {
                    bmp = online; kind = ThumbKindOnlineV17129; hit = true;
                    RememberThumbV17130(modDir, modName, ThumbKindOnlineV17129, online);
                }
            }
            needsLoad = !hit;
            var g = new Grid();
            if (hit)
            {
                var img = new Image { Source = bmp, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                g.Children.Add(img);
                ThumbCenterCropV185.Center(img);
            }
            else g.Children.Add(PlaceholderV1785(smashPlaceholder));
            var clip = new RectangleGeometry(new Rect(0, 0, size, size), 6, 6);
            clip.Freeze();
            var box = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                Background = hit ? Brushes.Transparent : ThumbFallbackBgFrozenV17136,
                BorderBrush = hit ? Brushes.Transparent : ThumbBorderFrozenV17136, BorderThickness = new Thickness(1),
                Child = g, Tag = tag + (hit ? ":image" : ":fallback"),
                ToolTip = hit ? "Mod thumbnail (" + kind + " cache)" : "No mod thumbnail",
                Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center,
                Clip = clip
            };
            if (hit) box.DataContext = kind;
            return box;
        }

        // Worker side: same priority order as MakeBoxV17130.
        
        static bool HasUndecodablePreviewWebpV2118(string modDir)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return false;
                string p = Path.Combine(modDir, "preview.webp");
                if (!File.Exists(p)) p = Path.Combine(modDir, "Preview.webp");
                if (!File.Exists(p)) return false;
                return LoadNoLock(p) == null;
            }
            catch { return false; }
        }
public static BitmapSource LoadGalleryThumbV189(string modDir, string modName, bool smashPlaceholder, string sourceKind, string sourceUrl, out string kind)
        {
            kind = "";
            modDir = modDir ?? "";
            if (HomebrewNroThumbV185.IsNroFile(modDir))
            {
                string own = HomebrewNroThumbV185.OwnIconPng(modDir);
                BitmapSource ownBmp = own.Length > 0 ? LoadNoLock(own) : null;
                if (ownBmp != null)
                {
                    ThumbSourceLabelV188.Set(ownBmp, ThumbSourceLabelV188.EmbeddedNroIcon);
                    RememberThumbV17130(modDir, modName, ThumbKindOfflineV17129, ownBmp);
                    kind = ThumbKindOfflineV17129;
                    return ownBmp;
                }
            }
            // v2.1.18 (Eric): a user Link Source always wins over cached / local thumbnails.
            string linkedV2118 = UserLinkedSourceV2118.UrlForFolder(modDir);
            if (linkedV2118.Length == 0 && modDir.Length == 0) linkedV2118 = UserLinkedSourceV2118.UrlForFolder(modName);   // v2.2.1: Wi-Fi FTP has no local folder
            if (linkedV2118.Length > 0)
            {
                sourceUrl = linkedV2118;
                BitmapSource linkedBmp = linkedV2118.IndexOf("gamebanana.com", StringComparison.OrdinalIgnoreCase) >= 0 ? LoadCachedOnlineThumbV189(linkedV2118) : null;
                if (linkedBmp == null && linkedV2118.IndexOf("gamebanana.com", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    try { var lt = StageThumbnailsV190.ResolveOnline(linkedV2118); if (lt != null) linkedBmp = lt.Image; } catch { }
                }
                if (linkedBmp != null)
                {
                    RememberThumbV17130(modDir, modName, ThumbKindOnlineV17129, linkedBmp);
                    kind = ThumbKindOnlineV17129;
                    return linkedBmp;
                }
            }
            // v2.2.1: over Wi-Fi FTP a modpack shows its own title-screen picture or the Modpack placeholder
            // (a user Link Source above still wins).
            if (smashPlaceholder && modDir.Length == 0 && linkedV2118.Length == 0 && !EmulatorModeV200.On)
            {
                string mp;
                var remotePack = ModpackThumbV221.PickRemote(new ComponentRow { Component = modName ?? "", ModFolder = modName ?? "" }, modName, out mp);
                if (remotePack != null)
                {
                    kind = ModpackThumbV221.IsPlaceholder(remotePack) ? ModpackThumbV221.Kind : ThumbKindUnsourcedV17129;
                    return remotePack;
                }
            }
            // v2.1.24 (Eric): with no user Link Source, a picture inside the mod beats any cached auto-matched
            // GameBanana thumbnail (including online thumbnails cached by older versions).
            if (smashPlaceholder && linkedV2118.Length == 0 && modDir.Length > 0 && Directory.Exists(modDir))
            {
                string lp2124;
                BitmapSource local2124 = null;
                try { local2124 = ModImagePickerV2117.PickBestLocalImage(modDir, false, out lp2124); } catch { lp2124 = ""; }
                if (local2124 != null && (lp2124 ?? "").IndexOf("layout.arc", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    ThumbSourceLabelV188.Set(local2124, ThumbSourceLabelV188.FromLocalPath(lp2124 ?? ""));
                    RememberThumbV17130(modDir, modName, ThumbKindUnsourcedV17129, local2124);
                    kind = ThumbKindUnsourcedV17129;
                    return local2124;
                }
            }
            BitmapSource mem; string memKind;
            if (TryGetMemThumbV17130(modDir, modName, sourceKind, out mem, out memKind))
            {
                bool staleLayout = false;
                if (smashPlaceholder && HasUndecodablePreviewWebpV2118(modDir))
                {
                    string memPath, memCachedKind;
                    if (TryGetCachedThumbV17129(modDir, modName, sourceKind, out memPath, out memCachedKind))
                    {
                        string sideM = "";
                        try { if (File.Exists(memPath + ".json")) sideM = File.ReadAllText(memPath + ".json"); } catch { }
                        if (sideM.IndexOf("layout.arc", StringComparison.OrdinalIgnoreCase) >= 0) staleLayout = true;
                    }
                }
                if (!staleLayout)
                {
                    EnsurePersistedV189(modDir, modName, memKind, mem);
                    kind = memKind;
                    return mem;
                }
            }
            string path, cachedKind;
            if (TryGetCachedThumbV17129(modDir, modName, sourceKind, out path, out cachedKind))
            {
                BitmapSource cached = LoadNoLock(path);
                if (cached != null && smashPlaceholder && HasUndecodablePreviewWebpV2118(modDir))
                {
                    string side = "";
                    try { if (File.Exists(path + ".json")) side = File.ReadAllText(path + ".json"); } catch { }
                    if (side.IndexOf("layout.arc", StringComparison.OrdinalIgnoreCase) >= 0) cached = null;   // v2.1.18 stale layout.arc thumb
                }
                if (cached != null)
                {
                    OwnerPfpLabelV187.RestoreFromSidecar(path, cached);
                    ThumbSourceLabelV188.RestoreFromSidecar(path, cached, cachedKind);
                    RememberThumbV17130(modDir, modName, cachedKind, cached);
                    string pKey = ThumbCacheDirV17129() + "|" + ModThumbKeyV17129(modDir, modName);
                    lock (thumbCacheGateV17129) persistedThumbKeysV17136.Add(pKey);
                    kind = cachedKind;
                    return cached;
                }
            }
            if (!string.IsNullOrEmpty(sourceUrl))
            {
                BitmapSource online = LoadCachedOnlineThumbV189(sourceUrl);
                if (online != null)
                {
                    RememberThumbV17130(modDir, modName, ThumbKindOnlineV17129, online);
                    kind = ThumbKindOnlineV17129;
                    return online;
                }
            }
            path = smashPlaceholder ? ResolveUiImageV17122(modDir, modName, "") : "";
            if (string.IsNullOrEmpty(path)) path = Resolve(modDir, modName, false, null, null);
            BitmapSource bmp = !string.IsNullOrEmpty(path) ? LoadNoLock(path) : null;
            // v2.1.17: reject mostly near-black local thumbs (e.g. red Wifi Training stage_1/2) and look deeper in mod folders / larger BNTX.
            if (bmp != null && smashPlaceholder && ThumbFallbackV217.IsMostlyDarkV2115(bmp)) { bmp = null; path = ""; }
            // v2.1.18: if the mod ships preview.webp that Windows cannot decode (e.g. animated WebP),
            // do not let layout.arc artwork win; fall through to source discovery / GameBanana.
            if (bmp != null && smashPlaceholder && HasUndecodablePreviewWebpV2118(modDir)
                && (path ?? "").IndexOf("layout.arc", StringComparison.OrdinalIgnoreCase) >= 0)
            { bmp = null; path = ""; }
            if (bmp == null && smashPlaceholder && !string.IsNullOrEmpty(modDir))
            {
                string pickedPath;
                var picked = ModImagePickerV2117.PickBestLocalImage(modDir, false, out pickedPath);
                if (picked != null && HasUndecodablePreviewWebpV2118(modDir) && (pickedPath ?? "").IndexOf("layout.arc", StringComparison.OrdinalIgnoreCase) >= 0) picked = null;
                if (picked != null) { bmp = picked; path = pickedPath; }
            }
            // v2.1.16/v2.1.17: stage mod / unsourced mod with no local preview -> source discovery / GameBanana exact match / vanilla stage fallback.
            if (bmp == null && smashPlaceholder && string.IsNullOrEmpty(sourceUrl))
            {
                var stageFb = ThumbFallbackV217.MainListStageFallbackV2116(modDir);
                if (stageFb != null && stageFb.Image != null) { kind = ThumbKindStageFallbackV2116; return stageFb.Image; }
            }
            if (bmp == null) return null;
            ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.FromLocalPath(path));
            kind = sourceKind == ThumbKindUnsourcedV17129 ? ThumbKindUnsourcedV17129 : ThumbKindOfflineV17129;
            QueueStoreCachedThumbV17129(modDir, modName, kind, path, bmp, "");
            return bmp;
        }

        public static BitmapSource LoadCachedOnlineThumbV189(string url)
        {
            BitmapSource online;
            if (TryGetMemOnlineThumbV17130(url, out online)) return online;
            string onlinePath;
            if (!TryGetCachedOnlineThumbV17129(url, out onlinePath)) return null;
            online = LoadNoLock(onlinePath);
            if (online == null) return null;
            OwnerPfpLabelV187.RestoreFromSidecar(onlinePath, online);
            ThumbSourceLabelV188.RestoreFromSidecar(onlinePath, online, ThumbKindOnlineV17129);
            RememberOnlineThumbV17130(url, online);
            return online;
        }

        public static void EnsurePersistedV189(string modDir, string modName, string kind, BitmapSource bmp)
        {
            try
            {
                string pKey = ThumbCacheDirV17129() + "|" + ModThumbKeyV17129(modDir, modName);
                lock (thumbCacheGateV17129) if (persistedThumbKeysV17136.Contains(pKey)) return;
                string p, k;
                if (TryGetCachedThumbV17129(modDir, modName, kind, out p, out k))
                {
                    lock (thumbCacheGateV17129) persistedThumbKeysV17136.Add(pKey);
                }
                else QueueStoreCachedThumbV17129(modDir, modName, kind, "", bmp, "");
            }
            catch { }
        }
    }

    public static class UtilityPanelV189
    {
        public static readonly Color BackColor = Color.FromArgb(0xD9, 0x14, 0x18, 0x24);
        public static readonly Color EdgeColor = Color.FromRgb(0x3A, 0x41, 0x55);
        public static readonly Brush Back = Freeze(BackColor);
        public static readonly Brush Edge = Freeze(EdgeColor);
        public static readonly Brush Text = Freeze(Color.FromRgb(0xC9, 0xD1, 0xE0));

        static Brush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static Border Make(UIElement child, string tag)
        {
            return new Border
            {
                Child = child, Tag = tag,
                Background = Back, BorderBrush = Edge, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true
            };
        }
    }

    public partial class MainWindow
    {
        // ---------- gallery thumbnail pipeline ----------
        public static string ResolveLocalModDirV189(string root, ComponentRow row)
        {
            if (row == null || string.IsNullOrEmpty(root) || !Directory.Exists(root)) return "";
            if (!string.IsNullOrWhiteSpace(row.SwitchPath))
            {
                string cand = Path.Combine(root, row.SwitchPath.Split(',')[0].Trim().Trim('/').Replace('/', '\\'));
                if (Directory.Exists(cand)) return cand;
            }
            string nro = HomebrewNroThumbV185.FindLocalNro(root, row);
            if (nro.Length > 0) return nro;
            string folder = !string.IsNullOrWhiteSpace(row.ModFolder) ? row.ModFolder : ModConflictDetector.ExtractModFolderName(row);
            if (!string.IsNullOrWhiteSpace(folder))
            {
                string enabledDir = Path.Combine(root, "ultimate", "mods", folder);
                if (Directory.Exists(enabledDir)) return enabledDir;
                string disabledDir = Path.Combine(root, "ultimate", "disabled_mods", folder);
                if (Directory.Exists(disabledDir)) return disabledDir;
            }
            return "";
        }

        // Same inputs as ToolSdRootV1514 without touching the disk.
        string ToolSdRootNoIoV189()
        {
            if (ToolRootOverrideForTestV1514 != null) return ToolRootOverrideForTestV1514;
            string root = ActiveSdRootV154();
            return connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd && !string.IsNullOrEmpty(root) ? root : "";
        }

        static bool MayBeNroRowV189(ComponentRow r, string modDir, bool smash)
        {
            if (!string.IsNullOrEmpty(modDir)) return modDir.EndsWith(".nro", StringComparison.OrdinalIgnoreCase);
            if (smash) return false;
            string p = (r.SwitchPath ?? "") + "," + (r.TargetPath ?? "");
            return p.IndexOf(".nro", StringComparison.OrdinalIgnoreCase) >= 0
                || (r.Category ?? "").Trim() == "Homebrew App"
                || (r.CatalogId ?? "").StartsWith("hb-", StringComparison.OrdinalIgnoreCase);
        }

        static readonly DependencyProperty StageFallbackDirV2116 = DependencyProperty.RegisterAttached("StageFallbackDirV2116", typeof(string), typeof(MainWindow), new PropertyMetadata(""));
        internal void RememberStageFallbackDirV2116(Border thumb, string modDir)
        {
            if (thumb == null || string.IsNullOrEmpty(modDir)) return;
            thumb.SetValue(StageFallbackDirV2116, modDir);
        }

        // v2.1.16 (Eric): main mod list stage fallback (Gallery cards + compact Gallery), applied only while the card still
        // shows the placeholder, so a mod preview / GameBanana image always wins. Resolution runs off the UI thread.
        internal static void QueueMainListStageFallbackV2116(Border thumb, string modDir, string modName)
        {
            if (thumb == null) return;
            if (!Convert.ToString(thumb.Tag).EndsWith(":fallback", StringComparison.Ordinal)) return;
            string dir0 = modDir ?? "";
            if (dir0.Length == 0) dir0 = Convert.ToString(thumb.GetValue(StageFallbackDirV2116)) ?? "";
            dir0 = dir0 ?? "";
            ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapSource img = null;
                try
                {
                    if (dir0.Length == 0 || !Directory.Exists(dir0)) return;
                    var t = ThumbFallbackV217.MainListStageFallbackV2116(dir0);
                    if (t != null) img = t.Image;
                }
                catch { img = null; }
                if (img == null) return;
                var bmp = img;
                ThumbSwapBatcherV189.Post(thumb.Dispatcher, delegate
                {
                    if (!Convert.ToString(thumb.Tag).EndsWith(":fallback", StringComparison.Ordinal)) return;
                    SetThumbImageV1784(thumb, bmp);
                    thumb.DataContext = ModThumbnailsV161.ThumbKindStageFallbackV2116;
                    thumb.ToolTip = "Vanilla stage artwork (no mod preview) - click for gallery";
                });
            });
        }

        readonly Dictionary<Border, string> loadingThumbsV189 = new Dictionary<Border, string>();
        public int GalleryThumbsLoadingForTestV189 { get { return loadingThumbsV189.Count; } }

        Border BuildGalleryThumbV189(ComponentRow r, GalleryEntryV17100 entry, string url, bool compact, bool smash, out string modDir)
        {
            string key = GalleryRowKeyV17100(r);
            KeyValuePair<string, DateTime> hit;
            bool known = galleryModDirCacheV17134.TryGetValue(key, out hit) && (DateTime.UtcNow - hit.Value).TotalSeconds < 300;
            modDir = known ? hit.Key : "";
            string kind = url.Length > 0 ? ModThumbnailsV161.ThumbKindOfflineV17129 : ModThumbnailsV161.ThumbKindUnsourcedV17129;
            bool needsLoad;
            var thumb = ModThumbnailsV161.MakeGalleryBoxV189(modDir, r.Component, compact ? 72 : 104, "GalleryThumbV1780", smash,
                kind, url, MayBeNroRowV189(r, modDir, smash), out needsLoad);
            if (smash) RememberStageFallbackDirV2116(thumb, modDir);   // v2.1.16
            string root = ToolSdRootNoIoV189();
            if (!needsLoad)
            {
                if (!known && root.Length > 0) QueueModDirLookupV189(r, key, root, entry, thumb);
                return thumb;
            }
            var job = new GalleryThumbLoaderV189.Job
            {
                Key = root + "|" + key + "|" + kind + "|" + url + "|" + (smash ? "s" : "w"),
                Root = root, Row = r, ModName = r.Component ?? "", SourceKind = kind, SourceUrl = url,
                Smash = smash, KnownDir = known, Dir = modDir, Ui = Dispatcher
            };
            loadingThumbsV189[thumb] = job.Key;
            bool urgent = entry == null || !entry.PreloadOnly;
            GalleryThumbLoaderV189.Enqueue(job, delegate (GalleryThumbLoaderV189.Job done)
            {
                loadingThumbsV189.Remove(thumb);
                if (!done.KnownDir) galleryModDirCacheV17134[key] = new KeyValuePair<string, DateTime>(done.Dir ?? "", DateTime.UtcNow);
                if (entry != null && ReferenceEquals(entry.Thumb, thumb)) entry.ModDir = done.Dir ?? "";
                foreach (var pt in pendingThumbsV1793) if (ReferenceEquals(pt.Thumb, thumb)) pt.ModDir = done.Dir ?? "";
                RememberStageFallbackDirV2116(thumb, done.Dir);   // v2.1.16
                if (done.Result != null && Convert.ToString(thumb.Tag).EndsWith(":fallback", StringComparison.Ordinal))
                {
                    SetThumbImageV1784(thumb, done.Result);
                    thumb.DataContext = done.ResultKind;
                    if (done.ResultKind == ModThumbnailsV161.ThumbKindStageFallbackV2116) thumb.ToolTip = "Vanilla stage artwork (no mod preview) - click for gallery";
                }
                else if (done.Result == null && smash && url.Length == 0 && Convert.ToString(thumb.Tag).EndsWith(":fallback", StringComparison.Ordinal))
                {
                    QueueMainListStageFallbackV2116(thumb, done.Dir, "");   // v2.1.16: earlier miss cached before the stage fallback existed
                }
                else if (pendingThumbSetV17134.Contains(thumb)) ScheduleVisibleThumbsV1793();
            }, urgent);
            return thumb;
        }

        void QueueModDirLookupV189(ComponentRow r, string key, string root, GalleryEntryV17100 entry, Border thumb)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string dir = "";
                LowPriorityWorkerV189.RunLowered(delegate { try { dir = ResolveLocalModDirV189(root, r) ?? ""; } catch { } });
                ThumbSwapBatcherV189.Post(Dispatcher, delegate
                {
                    galleryModDirCacheV17134[key] = new KeyValuePair<string, DateTime>(dir, DateTime.UtcNow);
                    if (entry != null && ReferenceEquals(entry.Thumb, thumb)) entry.ModDir = dir;
                });
            });
        }

        // ---------- coalesced scan streaming ----------
        UiBatchQueueV189 NewScanUiQueueV189()
        {
            var q = new UiBatchQueueV189(Dispatcher, 8, 40);
            q.AfterBatch = FlushScanChromeV189;
            return q;
        }
        bool scanChromePillsV189, scanChromeSummaryV189, scanChromePushV189, scanChromeProgressV189, scanChromeGalleryV189;
        void FlushScanChromeV189()
        {
            if (scanChromeProgressV189) { scanChromeProgressV189 = false; UpdateProgressText(); }
            if (scanChromePillsV189) { scanChromePillsV189 = false; BuildFilterPills(); }
            if (scanChromeSummaryV189) { scanChromeSummaryV189 = false; UpdateSummary(); }
            if (scanChromePushV189) { scanChromePushV189 = false; UpdatePushButton(); }
            if (scanChromeGalleryV189) { scanChromeGalleryV189 = false; ScheduleGalleryRefreshV1789(); }
        }

        static Dictionary<string, ComponentRow> RowIndexV189(List<ComponentRow> rows)
        {
            var d = new Dictionary<string, ComponentRow>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows)
            {
                string k = ModListCacheV1423.RowIdentityKey(r);
                if (k.Length > 0 && !d.ContainsKey(k)) d[k] = r;
            }
            return d;
        }

        void AppendLogsV189(List<string> lines)
        {
            if (lines == null || lines.Count == 0) return;
            var sb = new StringBuilder();
            string stamp = DateTime.Now.ToString("hh:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture);
            string fileStamp = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] ";
            var file = new StringBuilder();
            string last = null;
            foreach (var text in lines)
            {
                if (text == null) continue;
                foreach (string l in text.Replace("\r\n", "\n").Split('\n'))
                {
                    if (l.TrimEnd().Length == 0) continue;
                    sb.Append('[').Append(stamp).Append("] ").Append(l.TrimEnd()).Append("\r\n");
                    if (l.Trim().Length > 0) last = l.Trim();
                }
                file.Append(fileStamp).Append(text.TrimEnd()).Append("\r\n");
            }
            if (sb.Length > 0) { log.AppendText(sb.ToString()); log.ScrollToEnd(); }
            if (logSummaryText != null && last != null) { logSummaryText.Text = stamp + "  " + last; logSummaryText.ToolTip = last; }
            WriteLogFileV189(file.ToString());
        }

        void WriteLogFileV189(string text)
        {
            if (isTestMode || Program.SelfTestRunV1422) { try { File.AppendAllText(logFile, text); } catch { } return; }
            AsyncLogWriterV189.Append(logFile, text);
        }

        // ---------- utility panels ----------
        Border sdFreePanelV189, arcGroupPanelV189;
        WrapPanel arcGroupRowV189;
        public Border SdFreePanelForTestV189 { get { return sdFreePanelV189; } }
        public Border ArcGroupPanelForTestV189 { get { return arcGroupPanelV189; } }
        public WrapPanel ArcGroupRowForTestV189 { get { return arcGroupRowV189; } }
        public TextBlock ArcProfileLabelForTestV189 { get { return arcProfileLabelV1420; } }

        Border BuildSdFreePanelV189()
        {
            sdFreeTextV1514.Margin = new Thickness(0);
            sdFreeTextV1514.Foreground = UtilityPanelV189.Text;
            sdFreePanelV189 = UtilityPanelV189.Make(sdFreeTextV1514, "SdFreePanelV189");
            sdFreePanelV189.Margin = new Thickness(4, 0, 6, ToolbarRowGapV1424);
            sdFreePanelV189.Visibility = Visibility.Collapsed;
            return sdFreePanelV189;
        }

        void SyncSdFreePanelV189()
        {
            if (sdFreePanelV189 == null || sdFreeTextV1514 == null) return;
            sdFreePanelV189.Visibility = string.IsNullOrEmpty(sdFreeTextV1514.Text) ? Visibility.Collapsed : Visibility.Visible;
            sdFreePanelV189.ToolTip = sdFreeTextV1514.ToolTip;
        }
        public void SetSdFreeTextForTestV189(string text) { sdFreeTextV1514.Text = text; SyncSdFreePanelV189(); }

        Border BuildArcGroupPanelV189()
        {
            arcGroupRowV189 = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            arcProfileLabelV1420.Foreground = UtilityPanelV189.Text;
            arcProfileLabelV1420.FontWeight = FontWeights.SemiBold;
            arcProfileLabelV1420.Margin = new Thickness(0, 2, 6, 2);
            arcProfileBoxV1420.MinWidth = 130;
            arcProfileBoxV1420.MaxWidth = 220;
            arcProfileBoxV1420.Margin = new Thickness(0, 2, 4, 2);
            arcGroupRowV189.Children.Add(arcProfileLabelV1420);
            arcGroupRowV189.Children.Add(arcProfileBoxV1420);
            var sync = BuildSyncMetadataButtonV1430();
            foreach (var b in new[] { newWorkspaceBtnV1429, checkConflictsBtn, sync })
            {
                b.Background = newWorkspaceBtnV1429.Background;
                b.BorderBrush = newWorkspaceBtnV1429.BorderBrush;
                b.Foreground = newWorkspaceBtnV1429.Foreground;
                b.FontSize = newWorkspaceBtnV1429.FontSize;
                b.Padding = newWorkspaceBtnV1429.Padding;
                b.Height = newWorkspaceBtnV1429.Height;
                b.VerticalAlignment = VerticalAlignment.Center;
                b.Margin = new Thickness(2, 2, 2, 2);
                arcGroupRowV189.Children.Add(b);
            }
            arcPresetStatusV1426.Foreground = UtilityPanelV189.Text;
            arcPresetStatusV1426.Margin = new Thickness(6, 2, 0, 2);
            arcGroupRowV189.Children.Add(arcPresetStatusV1426);
            arcGroupPanelV189 = UtilityPanelV189.Make(arcGroupRowV189, "ArcGroupPanelV189");
            arcGroupPanelV189.Padding = new Thickness(8, 1, 6, 1);
            arcGroupPanelV189.Margin = new Thickness(0, 0, 8, ToolbarRowGapV1424);
            arcGroupPanelV189.Visibility = Visibility.Collapsed;
            return arcGroupPanelV189;
        }

        void SyncArcGroupPanelV189()
        {
            if (arcGroupPanelV189 == null) return;
            bool any = false;
            if (activePage == AppPage.Smash)
                foreach (UIElement c in arcGroupRowV189.Children) if (c.Visibility == Visibility.Visible) { any = true; break; }
            arcGroupPanelV189.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            ApplyArcGroupVisibilityV215();   // v2.1.5 (Eric): Check Conflicts / Sync Metadata visibility + standalone Check Conflicts
        }
    }
}
