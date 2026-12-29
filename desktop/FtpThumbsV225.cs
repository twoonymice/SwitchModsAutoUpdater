using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{

    // v2.2.5: after the listing-only pass, download only the one image each mod's thumbnail would use, in the background.
    public static partial class FtpSoundEditV223
    {
        public const long ThumbMaxBytesV225 = 2 * 1024 * 1024;
        public const int ThumbConcurrencyV225 = 3;
        public static readonly List<string> ThumbDownloadsV225 = new List<string>();   // tests: remote paths downloaded as thumbnails
        public static bool SyncThumbsForTestV225;

        static bool IsImageNameV225(string n)
        {
            string e = (Path.GetExtension(n) ?? "").ToLowerInvariant();
            return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".webp" || e == ".bmp" || e == ".bntx";
        }

        static long RemoteSizeV225(string r)
        {
            string st;
            if (!remoteStamp.TryGetValue(r, out st)) return -1;
            int i = st.IndexOf('|');
            long v;
            return long.TryParse(i < 0 ? st : st.Substring(0, i), out v) ? v : -1;
        }

        static bool LinkedCachedV225(string modDir, string modName)
        {
            try
            {
                string linked = UserLinkedSourceV2118.UrlForFolder(modDir);
                if (string.IsNullOrEmpty(linked)) return false;
                string cp, ck;
                if (ModThumbnailsV161.TryGetCachedThumbV17129(modDir, modName, "", out cp, out ck) && !string.IsNullOrEmpty(cp) && File.Exists(cp)) return true;
                return ModThumbnailsV161.LoadCachedOnlineThumbV189(linked) != null;
            }
            catch { return false; }
        }

        static int RasterPriorityV225(string name, string rel, int depth)
        {
            if (name.StartsWith("preview.") || name.StartsWith("thumb.") || name.StartsWith("cover.")) return depth == 0 ? 120 : 110;
            if (name.Contains("preview") || name.Contains("screenshot") || name.Contains("banner")) return 100;
            if (rel.Contains("chara_3")) return 92;
            if (rel.Contains("chara_4")) return 88;
            if (rel.Contains("chara_6")) return 84;
            if (rel.Contains("chara_1")) return 75;
            if (rel.Contains("chara_0")) return 60;
            if (rel.Contains("chara_2")) return 20;
            return 70;
        }

        static int BntxPriorityV225(string rel)
        {
            if (rel.Contains("stage_4")) return 95;
            if (rel.Contains("stage_3")) return 90;
            if (rel.Contains("stage_2")) return 85;
            if (rel.Contains("stage_0")) return 55;
            if (rel.Contains("stage_1")) return 50;
            if (rel.Contains("chara_3")) return 92;
            if (rel.Contains("chara_4")) return 88;
            if (rel.Contains("chara_6")) return 84;
            if (rel.Contains("chara_1")) return 75;
            if (rel.Contains("chara_0")) return 60;
            if (rel.Contains("chara_2")) return 20;
            return 40;
        }

        static bool LooksPackV225(string modRel, string name, List<string> files)
        {
            string n = name.ToLowerInvariant();
            if (n.Contains("modpack") || n.Contains("mod pack") || n.Contains("pack")) return true;
            var fighters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                string rel = f.Substring(modRel.Length + 1);
                var seg = rel.Split('/');
                if (seg.Length >= 3 && seg[0].Equals("fighter", StringComparison.OrdinalIgnoreCase)) fighters.Add(seg[1]);
            }
            return fighters.Count >= 3;
        }

        // Picks the remote path of the image the local thumbnail priority would try first, or "" when none.
        public static string PickThumbCandidateV225(string modRel)
        {
            string prefix = modRel + "/";
            var files = remoteStamp.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            string name = modRel.Substring(modRel.LastIndexOf('/') + 1);
            bool pack = LooksPackV225(modRel, name, files);
            string best = ""; int bestScore = 0; long bestSize = -1;
            foreach (string f in files)
            {
                string fn = f.Substring(f.LastIndexOf('/') + 1);
                if (!IsImageNameV225(fn)) continue;
                long size = RemoteSizeV225(f);
                if (size < 128) continue;
                string rel = f.Substring(prefix.Length).ToLowerInvariant();
                int depth = rel.Count(c => c == '/');
                int score;
                if (pack)
                {
                    score = ModpackThumbV221.TitleScore(rel);
                    if (score <= 0 || rel.Contains("/fighter/")) continue;
                }
                else
                {
                    // in-mod preview first, as OwnPreview does
                    string ln = fn.ToLowerInvariant();
                    if (depth == 0 && (ln == "preview.png" || ln == "preview.jpg" || ln == "preview.jpeg" || ln == "preview.webp")) score = 1000;
                    else if (ln.EndsWith(".bntx")) score = BntxPriorityV225(rel);
                    else score = RasterPriorityV225(ln, rel, depth);
                }
                if (score > bestScore || (score == bestScore && (pack ? string.Compare(f, best, StringComparison.OrdinalIgnoreCase) < 0 : size > bestSize)))
                { best = f; bestScore = score; bestSize = size; }
            }
            return best;
        }

        // Plans one image per mod. Returns remote paths that still need downloading.
        public static List<string> PlanThumbsV225()
        {
            var need = new List<string>();
            if (mirrorRoot == null) return need;
            foreach (string sub in new[] { "mods", "disabled_mods" })
            {
                string local = Path.Combine(mirrorRoot, "ultimate", sub);
                if (!Directory.Exists(local)) continue;
                foreach (string d in Directory.GetDirectories(local))
                {
                    string modRel = "ultimate/" + sub + "/" + Path.GetFileName(d);
                    if (LinkedCachedV225(d, Path.GetFileName(d))) continue;
                    string c = PickThumbCandidateV225(modRel);
                    if (c.Length == 0) continue;
                    if (RemoteSizeV225(c) > ThumbMaxBytesV225) continue;   // too big: keep the placeholder
                    if (IsFetched(Path.Combine(mirrorRoot, c.Replace('/', Path.DirectorySeparatorChar)))) continue;
                    need.Add(c);
                }
            }
            return need;
        }

        // Downloads planned thumbnails with limited concurrency. progress(done, total) is called after each file.
        public static void DownloadThumbsV225(List<string> need, Action<int, int> progress, Action finished)
        {
            ThumbDownloadsV225.Clear();
            int total = need.Count;
            Action work = () =>
            {
                int next = 0, done = 0;
                int workers = Math.Min(ThumbConcurrencyV225, Math.Max(1, total));
                var threads = new List<System.Threading.Thread>();
                for (int w = 0; w < workers && total > 0; w++)
                {
                    var t = new System.Threading.Thread(() =>
                    {
                        while (true)
                        {
                            int i;
                            lock (need) { if (next >= total) return; i = next++; }
                            string r = need[i];
                            try
                            {
                                string local = Path.Combine(mirrorRoot, r.Replace('/', Path.DirectorySeparatorChar));
                                string tmp = local + ".thumb225";
                                DownloadsForTest++;
                                if (target.Get(r, tmp) && File.Exists(tmp))
                                {
                                    lock (need)
                                    {
                                        if (File.Exists(local)) File.Delete(local);
                                        File.Move(tmp, local);
                                        fetched.Add(r);
                                        string st;
                                        if (remoteStamp.TryGetValue(r, out st)) cachedStamp[r] = st;
                                        ThumbDownloadsV225.Add(r);
                                    }
                                }
                            }
                            catch { }
                            int d;
                            lock (need) { d = ++done; }
                            if (progress != null) try { progress(d, total); } catch { }
                        }
                    });
                    t.IsBackground = true;
                    threads.Add(t);
                    t.Start();
                }
                foreach (var t in threads) t.Join();
                lock (need) SaveStamps();
                if (finished != null) try { finished(); } catch { }
            };
            if (SyncThumbsForTestV225) work();
            else { var bg = new System.Threading.Thread(() => work()); bg.IsBackground = true; bg.Start(); }
        }

        // UI entry: plans, shows "N of M thumbnails" on the page-loading bar, and refreshes thumbnails as they arrive.
        public static void StartThumbsV225(Window win)
        {
            try
            {
                if (mirrorRoot == null || target == null) return;
                var need = PlanThumbsV225();
                if (need.Count == 0) return;
                int total = need.Count;
                PageLoadBarV221.Begin(win, total);
                PageLoadBarV221.Report(win, 0, total);
                win.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => PageLoadBarV221.SetLabelV225(win, "0 of " + total + " thumbnails")));
                DownloadThumbsV225(need, (d, t) =>
                {
                    if (win == null) return;
                    win.Dispatcher.BeginInvoke(new Action(() => { PageLoadBarV221.Report(win, d, t); PageLoadBarV221.SetLabelV225(win, d + " of " + t + " thumbnails"); RefreshThumbsV225(win); }));
                }, () =>
                {
                    if (win == null) return;
                    win.Dispatcher.BeginInvoke(new Action(() => { RefreshThumbsV225(win); PageLoadBarV221.SetLabelV225(win, ""); PageLoadBarV221.End(win); }));
                });
            }
            catch { }
        }

        static void RefreshThumbsV225(DependencyObject root)
        {
            try
            {
                SoundsThumbV2120.ClearCache();
                StageThumbnailsV190.ClearCache();
                ReloadBoxesV225(root);
            }
            catch { }
        }

        static void ReloadBoxesV225(DependencyObject o)
        {
            if (o == null) return;
            var b = o as Border;
            if (b != null && SoundsThumbV2120.IsManaged(b)) SoundsThumbV2120.ReloadV225(b);
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(o);
            for (int i = 0; i < n; i++) ReloadBoxesV225(System.Windows.Media.VisualTreeHelper.GetChild(o, i));
        }
    }
}
