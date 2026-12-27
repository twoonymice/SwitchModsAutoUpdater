// v1.8.0: Bounded 2-worker off-UI-thread background texture decode queue.
// Moves first-time .bntx / .nutexb / .nro / UI artwork decoding off the WPF UI thread,
// deduplicates by normalized key, caches frozen BitmapSource in memory + disk, and marshals
// only the final Image swap back to the UI dispatcher.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class BackgroundTexDecodeQueueV180
    {
        public const int MaxWorkers = 2;

        sealed class DecodeJob
        {
            public string Key;
            public string ModDir;
            public string ModName;
            public bool PreferStage;
            public bool SmashPlaceholder;
            public string SourceKind;
            public Func<bool> StillValid;
            public Dispatcher UiDispatcher;
            public Action<string, BitmapSource> OnDecoded;
        }

        static readonly object gate = new object();
        static readonly Queue<DecodeJob> queue = new Queue<DecodeJob>();
        static readonly HashSet<string> inFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<int> workerThreads = new HashSet<int>();
        static int activeWorkers = 0;

        public static int CompletedCountForTest = 0;
        public static int DedupeSkippedCountForTest = 0;
        public static int WorkerThreadCountForTest { get { lock (gate) return workerThreads.Count; } }

        public static void ResetStatsForTest()
        {
            lock (gate)
            {
                CompletedCountForTest = 0;
                DedupeSkippedCountForTest = 0;
                workerThreads.Clear();
            }
        }

        public static bool Enqueue(
            string key,
            string modDir,
            string modName,
            bool preferStage,
            bool smashPlaceholder,
            string sourceKind,
            Func<bool> stillValid,
            Dispatcher uiDispatcher,
            Action<string, BitmapSource> onDecoded)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(modDir)) return false;
            lock (gate)
            {
                if (!inFlight.Add(key))
                {
                    DedupeSkippedCountForTest++;
                    return false;
                }
                queue.Enqueue(new DecodeJob
                {
                    Key = key,
                    ModDir = modDir,
                    ModName = modName ?? "",
                    PreferStage = preferStage,
                    SmashPlaceholder = smashPlaceholder,
                    SourceKind = sourceKind ?? ModThumbnailsV161.ThumbKindUnsourcedV17129,
                    StillValid = stillValid,
                    UiDispatcher = uiDispatcher,
                    OnDecoded = onDecoded
                });
                if (activeWorkers < MaxWorkers)
                {
                    activeWorkers++;
                    var t = new Thread(WorkerLoop);
                    t.IsBackground = true;
                    t.Priority = ThreadPriority.BelowNormal;
                    t.Name = "SuaTexDecodeWorkerV180";
                    t.Start();
                }
                return true;
            }
        }

        static void WorkerLoop()
        {
            int tid = Thread.CurrentThread.ManagedThreadId;
            lock (gate) workerThreads.Add(tid);

            while (true)
            {
                DecodeJob job;
                lock (gate)
                {
                    if (queue.Count == 0)
                    {
                        activeWorkers--;
                        return;
                    }
                    job = queue.Dequeue();
                }

                try
                {
                    if (job.StillValid == null || job.StillValid())
                    {
                        string path = "";
                        if (job.SmashPlaceholder)
                            path = ModThumbnailsV161.ResolveUiImageV17122(job.ModDir, job.ModName, "");
                        if (string.IsNullOrEmpty(path))
                            path = ModThumbnailsV161.Resolve(job.ModDir, job.ModName, job.PreferStage, null, null);

                        BitmapSource bmp = !string.IsNullOrEmpty(path) ? ModThumbnailsV161.LoadNoLock(path) : null;
                        if (bmp != null) ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.FromLocalPath(path));   // v1.8.8
                        if (bmp != null)
                        {
                            string kind = job.SourceKind == ModThumbnailsV161.ThumbKindUnsourcedV17129
                                ? ModThumbnailsV161.ThumbKindUnsourcedV17129
                                : ModThumbnailsV161.ThumbKindOfflineV17129;
                            ModThumbnailsV161.QueueStoreCachedThumbV17129(job.ModDir, job.ModName, kind, path, bmp, "");
                            if (job.OnDecoded != null)
                            {
                                var cb = job.OnDecoded;
                                string pCopy = path;
                                BitmapSource bCopy = bmp;
                                if (job.UiDispatcher != null)
                                    job.UiDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => cb(pCopy, bCopy)));
                                else
                                    cb(pCopy, bCopy);
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    lock (gate)
                    {
                        inFlight.Remove(job.Key);
                        CompletedCountForTest++;
                    }
                }
            }
        }

        public static bool WaitIdleForTest(int timeoutMs)
        {
            int waited = 0;
            while (waited < timeoutMs)
            {
                lock (gate)
                {
                    if (queue.Count == 0 && activeWorkers == 0 && inFlight.Count == 0)
                        return true;
                }
                Thread.Sleep(15);
                waited += 15;
            }
            return false;
        }
    }
}
