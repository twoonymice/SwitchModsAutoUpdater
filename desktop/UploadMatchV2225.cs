// v2.2.25: light, serialized upload checks for fresh and cached Quick Scan results (Switch and Emulator Mode).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static partial class UploadMatchV2218
    {
        [ThreadStatic] static bool BackgroundUploadV2225;
        static readonly object uploadQueueGateV2225 = new object();
        static readonly List<UploadJobV2225> uploadQueueV2225 = new List<UploadJobV2225>();
        static readonly Dictionary<string, DateTime> uploadAttemptsV2225 = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        static bool uploadWorkerV2225;
        static long uploadCooldownTicksV2225;
        static DateTime lastUploadRequestV2225 = DateTime.MinValue;

        sealed class UploadJobV2225
        {
            public string Folder, Id, Page, Path;
            public bool AllScreens;
            public int Retries;
            public List<Tuple<FrameworkElement, Action>> Panels = new List<Tuple<FrameworkElement, Action>>();
        }

        internal static bool UploadCooldownV2225()
        {
            return DateTime.UtcNow.Ticks < Interlocked.Read(ref uploadCooldownTicksV2225);
        }

        internal static void NoteUploadErrorV2225(Exception ex)
        {
            try
            {
                var we = ex as WebException;
                var r = we != null ? we.Response as HttpWebResponse : null;
                if (r == null) return;
                int code = (int)r.StatusCode;
                if (code != 429 && code != 503) return;
                int seconds = 60;
                string h = r.Headers["Retry-After"];
                int parsed;
                DateTime date;
                if (!string.IsNullOrEmpty(h))
                {
                    if (int.TryParse(h.Trim(), out parsed)) seconds = Math.Max(seconds, Math.Min(parsed, 3600));
                    else if (DateTime.TryParse(h, out date)) seconds = Math.Max(seconds, (int)Math.Min(3600, (date.ToUniversalTime() - DateTime.UtcNow).TotalSeconds + 1));
                }
                long until = DateTime.UtcNow.AddSeconds(seconds).Ticks;
                long old;
                do { old = Interlocked.Read(ref uploadCooldownTicksV2225); if (old >= until) break; }
                while (Interlocked.CompareExchange(ref uploadCooldownTicksV2225, until, old) != old);
            }
            catch { }
        }

        internal static bool StopBackgroundUploadV2225()
        {
            return BackgroundUploadV2225 && UploadCooldownV2225();
        }

        static bool UploadCheckInterruptedV2225()
        {
            if (BackgroundUploadV2225 && UploadCooldownV2225()) return true;
            return false;
        }

        static UploadLinkV2218 PendingV2225(string id, UploadLinkV2218 from)
        {
            return new UploadLinkV2218
            {
                ModId = id ?? "",
                Status = "pending",
                Files = from != null && from.Files != null ? from.Files.ToList() : new List<string>()
            };
        }

        public static bool NeedsUploadCheckV2225(UploadLinkV2218 link)
        {
            return link == null || (!link.Manual && (link.Status == "pending" || link.LegacyUnresolvedV2225 || link.Status == "unmatched"));
        }

        public static void CleanCachedUploadHintsV2225(List<BulkCandV2200> items)
        {
            if (items == null) return;
            const string old = "upload ambiguous: choose which GameBanana upload to use";
            foreach (var c in items)
            {
                if (c == null) continue;
                c.Hints = RemoveUploadHintV2225(c.Hints, old);
                if (c.Gb != null) c.Gb.HintsV2200 = RemoveUploadHintV2225(c.Gb.HintsV2200, old);
            }
        }

        static string RemoveUploadHintV2225(string text, string hint)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(hint, StringComparison.Ordinal) < 0) return text;
            return string.Join(" · ", text.Split(new[] { " · " }, StringSplitOptions.None).Where(x => x != hint).ToArray());
        }

        static void QueueUploadCheckV2225(string folder, string id, string page, FrameworkElement panel, Action render, bool allScreens)
        {
            if (Program.SelfTestRunV1422 || string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(id)) return;
            try
            {
                GbModMapping m = null;
                SourceLinkSnapshotV189.Mappings().TryGetValue(folder, out m);
                bool same = m != null && m.ModId == id;
                UploadLinkV2218 link = same ? m.Upload : null;
                bool userChoice = false;
                lock (gate) userChoice = pending.ContainsKey(Key(folder, id));
                if (userChoice) return;
                if (link == null)
                {
                    var cached = CachedResult(folder, id);
                    if (cached != null) link = cached.Link;
                }
                if (link != null && link.Manual) return;
                if (link != null && !NeedsUploadCheckV2225(link)) return;
                if (allScreens && (m == null || m.Upload == null || m.Upload.Manual || !(m.Upload.LegacyUnresolvedV2225 || m.Upload.Status == "pending"))) return;

                string path = GameBananaClient.MappingPath;
                string key = Key(folder, id);
                lock (uploadQueueGateV2225)
                {
                    var existing = uploadQueueV2225.FirstOrDefault(j => string.Equals(Key(j.Folder, j.Id), key, StringComparison.OrdinalIgnoreCase));
                    if (existing != null)
                    {
                        if (panel != null) existing.Panels.Add(new Tuple<FrameworkElement, Action>(panel, render));
                        if (allScreens) existing.AllScreens = true;
                        return;
                    }
                    DateTime last;
                    if (uploadAttemptsV2225.TryGetValue(key, out last) && (DateTime.UtcNow - last).TotalMinutes < 5) return;
                    var job = new UploadJobV2225 { Folder = folder, Id = id, Page = page, Path = path, AllScreens = allScreens };
                    if (panel != null) job.Panels.Add(new Tuple<FrameworkElement, Action>(panel, render));
                    uploadQueueV2225.Add(job);
                    if (!uploadWorkerV2225)
                    {
                        uploadWorkerV2225 = true;
                        var t = new Thread(RunUploadQueueV2225) { IsBackground = true, Name = "Upload checks", Priority = ThreadPriority.BelowNormal };
                        t.Start();
                    }
                }
            }
            catch { }
        }

        public static void QueueLegacyUploadCheckV2225(string folder, string id)
        {
            QueueUploadCheckV2225(folder, id, "", null, null, true);
        }

        static bool UploadJobActiveV2225(UploadJobV2225 job)
        {
            if (job.AllScreens) return true;
            List<Tuple<FrameworkElement, Action>> panels;
            lock (uploadQueueGateV2225) panels = job.Panels.ToList();
            foreach (var p in panels)
            {
                try
                {
                    var panel = p.Item1;
                    if (!panel.Dispatcher.HasShutdownStarted && (bool)panel.Dispatcher.Invoke(new Func<bool>(() => panel.IsLoaded))) return true;
                }
                catch { }
            }
            return false;
        }

        static void RunUploadQueueV2225()
        {
            while (true)
            {
                UploadJobV2225 job;
                lock (uploadQueueGateV2225)
                {
                    if (uploadQueueV2225.Count == 0) { uploadWorkerV2225 = false; return; }
                    job = uploadQueueV2225[0];
                }
                try
                {
                    // Wait out rate limits without blocking the UI. Drop work for closed dialogs.
                    while (UploadCooldownV2225())
                    {
                        if (!UploadJobActiveV2225(job)) break;
                        Thread.Sleep(1000);
                    }
                    int wait = (int)(1000 - (DateTime.UtcNow - lastUploadRequestV2225).TotalMilliseconds);
                    if (wait > 0) Thread.Sleep(Math.Min(wait, 1000));

                    if (UploadJobActiveV2225(job) && !UploadCooldownV2225() && job.Path == GameBananaClient.MappingPath)
                    {
                        string key = Key(job.Folder, job.Id);
                        lock (uploadQueueGateV2225)
                        {
                            if (uploadAttemptsV2225.Count > 1000) uploadAttemptsV2225.Clear();
                            uploadAttemptsV2225[key] = DateTime.UtcNow;
                        }
                        var m = GetMapping(job.Folder);
                        bool same = m != null && m.ModId == job.Id;
                        string before = same && m.Upload != null ? m.Upload.Encode() : null;
                        UploadLinkV2218 current = same ? m.Upload : null;
                        if (current == null)
                        {
                            var cached = CachedResult(job.Folder, job.Id);
                            if (cached != null) current = cached.Link;
                        }
                        bool manualPending;
                        lock (gate) manualPending = pending.ContainsKey(key);
                        if (!manualPending && NeedsUploadCheckV2225(current))
                        {
                            lastUploadRequestV2225 = DateTime.UtcNow;
                            BackgroundUploadV2225 = true;
                            bool interrupted = false;
                            try
                            {
                                if (same) GameBananaClient.RememberModel(job.Id, m.Url);
                                var profile = GameBananaClient.FetchProfile(job.Id, true);
                                interrupted = UploadCooldownV2225();
                                if (profile != null && !interrupted)
                                {
                                    UploadLinkV2218 link;
                                    if (same && m.Upload != null)
                                    {
                                        var r = Resolve(m, profile, true);
                                        interrupted = UploadCooldownV2225();
                                        link = r.Link;
                                        if (!interrupted && link != null && link.Status != "pending" && !link.LegacyUnresolvedV2225)
                                        {
                                            var now = GetMapping(job.Folder);
                                            string nowText = now != null && now.Upload != null ? now.Upload.Encode() : null;
                                            if (now != null && now.ModId == job.Id && nowText == before && job.Path == GameBananaClient.MappingPath)
                                                SaveLink(job.Folder, job.Id, link);
                                        }
                                    }
                                    else
                                    {
                                        var r = Identify(job.Folder, job.Id, profile, true);
                                        interrupted = UploadCooldownV2225();
                                        link = r.Link;
                                    }
                                }
                            }
                            finally { BackgroundUploadV2225 = false; }

                            if (interrupted && job.Retries < 1)
                            {
                                job.Retries++;
                                continue;   // leave at the head of the queue until the cooldown ends
                            }
                        }
                    }
                }
                catch { BackgroundUploadV2225 = false; }

                List<Tuple<FrameworkElement, Action>> done;
                lock (uploadQueueGateV2225)
                {
                    uploadQueueV2225.Remove(job);
                    done = job.Panels.ToList();
                }
                foreach (var p in done)
                {
                    try { p.Item1.Dispatcher.BeginInvoke(p.Item2); } catch { }
                }
            }
        }
    }
}
