// v1.9.0: per-stage thumbnails for the Smash Stage Mod Manager.
// Every stage slot of a mod (or a multi-stage mod pack) gets that stage's own picture:
// ui/replace(_patch)/stage/stage_N/stage_N_<stageId> (.bntx / .nutexb / raster) or artwork scoped to that stage.
// Raw stage/.../model/*.nutexb textures and character renders are never used. Missing local art falls back to the
// linked GameBanana / GitHub preview. Decoding and fetching run on background workers.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed class StageThumbV190
    {
        public BitmapSource Image;
        public string SourcePath = "";   // original local file (or the layout cache PNG)
        public string SourceUrl = "";
        public string Label = "";
        public bool StageScoped;
        public bool Online { get { return SourceUrl.Length > 0; } }
    }

    public static class StageThumbnailsV190
    {
        sealed class ModIndex
        {
            public string Dir;
            public DateTime At;
            public List<string> Stages = new List<string>();
            public Dictionary<string, List<string>> StageUi = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            public List<string> Scoped = new List<string>();
            public List<string> Arcs = new List<string>();
            public Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        static readonly object gate = new object();
        static readonly Dictionary<string, ModIndex> indexes = new Dictionary<string, ModIndex>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, StageThumbV190> cache = new Dictionary<string, StageThumbV190>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> knownUrls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, StageThumbV190> online = new Dictionary<string, StageThumbV190>(StringComparer.OrdinalIgnoreCase);

        // Tests: source URL -> thumbnail bytes. Network is off during self-tests unless this is set.
        public static Func<string, byte[]> OnlineHookForTest;
        public static int LastWorkerThreadForTest;
        public static int OnlineFetchesForTest;

        public static void ClearCache()
        {
            lock (gate) { indexes.Clear(); cache.Clear(); }
        }
        public static void ClearAllForTest()
        {
            lock (gate) { indexes.Clear(); cache.Clear(); online.Clear(); knownUrls.Clear(); }
            OnlineFetchesForTest = 0;
        }

        // battlefield_s == battlefields == battle_field_s, _75m == 75m.
        public static string NormalizeId(string id)
        {
            string s = (id ?? "").Trim().ToLowerInvariant();
            if (s.StartsWith("ui_stage_", StringComparison.Ordinal)) s = s.Substring(9);
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char c in s) if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
            return sb.ToString();
        }

        static readonly Regex StageUiRx = new Regex(@"^stage_(\d)_(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string StageIdOfFile(string path, out int tier)
        {
            tier = -1;
            var m = StageUiRx.Match(Path.GetFileNameWithoutExtension(path ?? "") ?? "");
            if (!m.Success) return "";
            tier = int.Parse(m.Groups[1].Value);
            return NormalizeId(m.Groups[2].Value);
        }

        static bool IsRawStageTexture(string modDir, string path)
        {
            string rel = Rel(modDir, path);
            return ExpandedThumbDiscoveryV17136.IsTextureExt(path)
                && (rel.StartsWith("stage/", StringComparison.Ordinal) || (rel.Contains("/stage/") && !rel.Contains("ui/")));
        }

        static string Rel(string modDir, string path)
        {
            string a = (modDir ?? "").TrimEnd('\\', '/');
            string p = path ?? "";
            if (a.Length > 0 && p.StartsWith(a, StringComparison.OrdinalIgnoreCase)) p = p.Substring(a.Length);
            return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
        }

        static IEnumerable<string> Files(string dir, bool deep)
        {
            if (!Directory.Exists(dir)) return new string[0];
            try
            {
                var f = Directory.GetFiles(dir, "*", deep ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly);
                Array.Sort(f, StringComparer.OrdinalIgnoreCase);
                return f;
            }
            catch { return new string[0]; }
        }

        static ModIndex Index(string modDir)
        {
            lock (gate)
            {
                ModIndex hit;
                if (indexes.TryGetValue(modDir, out hit) && (DateTime.UtcNow - hit.At).TotalSeconds < 60) return hit;
            }
            var ix = new ModIndex { Dir = modDir, At = DateTime.UtcNow };
            foreach (string root in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
            {
                string st = Path.Combine(root, "stage");
                if (Directory.Exists(st))
                {
                    try
                    {
                        foreach (string d in Directory.GetDirectories(st))
                        {
                            string n = Path.GetFileName(d);
                            if (n.EndsWith(".__swap_tmp__", StringComparison.OrdinalIgnoreCase)) continue;
                            if (!ix.Stages.Contains(n, StringComparer.OrdinalIgnoreCase)) ix.Stages.Add(n);
                        }
                    }
                    catch { }
                }
                foreach (string rep in new[] { "replace", "replace_patch" })
                    foreach (string f in Files(Path.Combine(root, "ui", rep, "stage"), true))
                    {
                        if (!ThumbProminenceScorerV181.IsCandidateExt(f)) continue;
                        int tier;
                        string id = StageIdOfFile(f, out tier);
                        if (id.Length == 0) continue;
                        List<string> l;
                        if (!ix.StageUi.TryGetValue(id, out l)) ix.StageUi[id] = l = new List<string>();
                        l.Add(f);
                    }
                string layout = Path.Combine(root, "ui", "layout");
                if (Directory.Exists(layout))
                {
                    try { ix.Arcs.AddRange(Directory.GetFiles(layout, "*.arc", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)); }
                    catch { }
                }
                ReadAliases(root, ix.Aliases);
            }
            foreach (string f in Files(modDir, false)) if (ThumbProminenceScorerV181.IsRasterImageExt(f)) ix.Scoped.Add(f);
            foreach (string sub in new[] { "preview", "previews", "screenshots", "screenshot", "thumb", "thumbs", "thumbnails", "images", "media", "stages" })
                foreach (string f in Files(Path.Combine(modDir, sub), false)) if (ThumbProminenceScorerV181.IsRasterImageExt(f)) ix.Scoped.Add(f);
            lock (gate)
            {
                if (indexes.Count > 400) indexes.Clear();
                indexes[modDir] = ix;
            }
            return ix;
        }

        // Custom ui_stage_db.prcxml entries: stage_place_id -> name_id.
        static void ReadAliases(string root, Dictionary<string, string> map)
        {
            string db = Path.Combine(root, "ui", "param", "database");
            if (!Directory.Exists(db)) return;
            try
            {
                foreach (string f in Directory.GetFiles(db, "*stage_db*.prcxml"))
                {
                    var doc = System.Xml.Linq.XDocument.Load(f);
                    foreach (var el in doc.Descendants())
                    {
                        var h = el.Attribute("hash");
                        if (h == null || !string.Equals(h.Value, "stage_place_id", StringComparison.OrdinalIgnoreCase) || el.Parent == null) continue;
                        string place = NormalizeId(el.Value);
                        foreach (var sib in el.Parent.Elements())
                        {
                            var sh = sib.Attribute("hash");
                            if (sh == null || !string.Equals(sh.Value, "name_id", StringComparison.OrdinalIgnoreCase)) continue;
                            string name = NormalizeId(sib.Value);
                            if (place.Length > 0 && name.Length > 0 && place != name) map[place] = name;
                        }
                    }
                }
            }
            catch { }
        }

        public static bool IsMultiStage(string modDir)
        {
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return false;
            var ix = Index(modDir);
            return ix.Stages.Count > 1;
        }

        static int TierRank(int tier)
        {
            switch (tier)
            {
                case 2: return 0;
                case 3: return 1;
                case 4: return 2;
                case 1: return 3;
                case 0: return 4;
                default: return 5;
            }
        }

        static string ScopedStem(string path)
        {
            string stem = (Path.GetFileNameWithoutExtension(path) ?? "").ToLowerInvariant();
            stem = Regex.Replace(stem, @"^(preview|thumb|thumbnail|stage|screenshot|banner|cover)[_\-\s.]+", "");
            stem = Regex.Replace(stem, @"[_\-\s.]+(preview|thumb|thumbnail|stage|screenshot|banner|cover)$", "");
            return NormalizeId(stem);
        }

        // Candidate files that belong to exactly this stage slot, best first.
        public static List<string> ScopedCandidates(string modDir, string stageFolder)
        {
            var res = new List<string>();
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return res;
            var ix = Index(modDir);
            string id = NormalizeId(stageFolder);
            if (id.Length == 0) return res;
            var ids = new List<string> { id };
            string alias;
            if (ix.Aliases.TryGetValue(id, out alias)) ids.Add(alias);

            var ui = new List<string>();
            foreach (string k in ids)
            {
                List<string> l;
                if (ix.StageUi.TryGetValue(k, out l)) ui.AddRange(l);
            }
            if (ui.Count == 0)
                foreach (var kv in ix.StageUi)
                    foreach (string k in ids)
                        if (kv.Key.StartsWith(k, StringComparison.Ordinal) && Regex.IsMatch(kv.Key.Substring(k.Length), @"^s\d{2}$")) ui.AddRange(kv.Value);
            res.AddRange(ui.OrderBy(f => { int t; StageIdOfFile(f, out t); return TierRank(t); }).ThenBy(f => f, StringComparer.OrdinalIgnoreCase));

            var names = new HashSet<string>(ids, StringComparer.Ordinal);
            string disp = NormalizeId(StageModManagerV160.Lookup(stageFolder).DisplayName);
            if (disp.Length > 2) names.Add(disp);
            foreach (string f in ix.Scoped)
                if (names.Contains(ScopedStem(f)) && !res.Contains(f)) res.Add(f);

            // Raster artwork kept inside this stage's own folder (never its 3D model textures).
            foreach (string root in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
            {
                string own = Path.Combine(root, "stage", stageFolder);
                foreach (string f in Files(own, false))
                    if (ThumbProminenceScorerV181.IsRasterImageExt(f) && !res.Contains(f)) res.Add(f);
            }
            return res;
        }

        static StageThumbV190 DecodeLocal(string path, bool scoped)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string png = ExpandedThumbDiscoveryV17136.IsTextureExt(path) ? ExpandedThumbDiscoveryV17136.DecodeAnyTextureToCachedPng(path, 256) : path;
            if (string.IsNullOrEmpty(png)) return null;
            BitmapSource bmp = ModThumbnailsV161.LoadNoLock(png);
            if (bmp == null) return null;
            string label = ThumbSourceLabelV188.FromLocalPath(path);
            if (scoped && label != ThumbSourceLabelV188.StagePreview && LayoutArcThumbV1810.LabelForGeneratedPath(path).Length == 0)
                label = ThumbSourceLabelV188.StagePreview;
            ThumbSourceLabelV188.Set(bmp, label);
            return new StageThumbV190 { Image = bmp, SourcePath = path, Label = label, StageScoped = scoped };
        }

        static bool Usable(string path)
        {
            int w, h;
            if (!ThumbProminenceScorerV181.TryGetCandidateDimensions(path, out w, out h)) return true;
            return w >= 32 && h >= 32;
        }

        public static StageThumbV190 ResolveLocal(string modDir, string modName, string stageFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return null;
                var ix = Index(modDir);
                int tried = 0;
                foreach (string f in ScopedCandidates(modDir, stageFolder))
                {
                    if (IsRawStageTexture(modDir, f) || !Usable(f)) continue;
                    if (++tried > 8) break;
                    var t = DecodeLocal(f, true);
                    if (t != null) return t;
                }

                string id = NormalizeId(stageFolder);
                foreach (string arc in ix.Arcs)
                {
                    string[] segs = Rel(modDir, arc).Split('/');
                    if (!segs.Any(s => NormalizeId(s) == id)) continue;
                    var t = DecodeLocal(LayoutArcThumbV1810.ResolveArchiveV190(arc), true);
                    if (t != null) return t;
                }

                // A pack never borrows one mod-wide picture for all of its stages.
                if (IsMultiStage(modDir)) return null;

                if (ix.StageUi.Count == 1)
                {
                    var only = ix.StageUi.First();
                    if (!IsKnownStage(only.Key) && !only.Key.StartsWith("random", StringComparison.Ordinal))
                        foreach (string f in only.Value.OrderBy(x => { int tt; StageIdOfFile(x, out tt); return TierRank(tt); }).Take(4))
                        {
                            var t = Usable(f) ? DecodeLocal(f, true) : null;
                            if (t != null) return t;
                        }
                }

                ModThumbArchetypeV181 arch;
                var ranked = ThumbProminenceScorerV181.CollectAndScoreCandidates(modDir, modName, true, stageFolder, null, out arch);
                tried = 0;
                foreach (var c in ranked)
                {
                    if (c.Score < ThumbProminenceScorerV181.MinQualityScoreV181) break;
                    if (!AllowedModWide(modDir, c.Path)) continue;
                    if (++tried > 8) break;
                    var t = DecodeLocal(c.Path, false);
                    if (t != null) return t;
                }
                string lay = LayoutArcThumbV1810.ResolveFallback(modDir, modName);
                if (lay.Length > 0) return DecodeLocal(lay, false);
            }
            catch { }
            return null;
        }

        static HashSet<string> knownStages;
        static bool IsKnownStage(string id)
        {
            lock (gate)
            {
                if (knownStages == null) knownStages = new HashSet<string>(StageModManagerV160.AllKnownStages().Select(s => NormalizeId(s.InternalName)), StringComparer.Ordinal);
                return knownStages.Contains(id);
            }
        }

        public static bool AllowedModWide(string modDir, string path)
        {
            if (string.IsNullOrEmpty(path) || IsRawStageTexture(modDir, path)) return false;
            string rel = "/" + Rel(modDir, path);
            string stem = (Path.GetFileNameWithoutExtension(path) ?? "").ToLowerInvariant();
            if (rel.Contains("/ui/replace/chara/") || rel.Contains("/ui/replace_patch/chara/") || Regex.IsMatch(stem, @"^chara_\d")) return false;
            if (rel.Contains("/fighter/") || rel.Contains("/effect/") || rel.Contains("/item/")) return false;
            int tier;
            if (StageIdOfFile(path, out tier).Length > 0) return false;   // another stage's picture
            return true;
        }

        // ---------- online ----------
        public static string SourceUrlFor(string modDir, string modName, string knownUrl)
        {
            if (BrowserLinks.IsWebUrl(knownUrl)) return knownUrl.Trim();
            lock (gate) { string k; if (knownUrls.TryGetValue(modDir ?? "", out k)) return k; }
            try
            {
                string info = Path.Combine(modDir ?? "", "info.toml");
                if (File.Exists(info))
                {
                    string txt = File.ReadAllText(info);
                    var t = GameBananaClient.ParseInfoToml(txt);
                    if (t.GameBananaUrl.Length > 0) return t.GameBananaUrl;
                    var m = Regex.Match(txt, @"(?m)^\s*(gamebanana_id|gb_id|mod_id)\s*=\s*[\u0022\u0027]?(\d+)");
                    if (m.Success) return "https://gamebanana.com/mods/" + m.Groups[2].Value;
                    var gh = Regex.Match(txt, @"https?://(?:www\.)?github\.com/([A-Za-z0-9_.\-]+)/([A-Za-z0-9_.\-]+)", RegexOptions.IgnoreCase);
                    if (gh.Success) return "https://github.com/" + gh.Groups[1].Value + "/" + Regex.Replace(gh.Groups[2].Value, @"\.git$", "");
                    if (BrowserLinks.IsWebUrl(t.Url)) return t.Url.Trim();
                }
                string folder = Path.GetFileName((modDir ?? "").TrimEnd('\\', '/'));
                GbModMapping map;
                if (folder.Length > 0 && GameBananaClient.LoadMappings().TryGetValue(folder, out map) && map != null)
                {
                    if (BrowserLinks.IsWebUrl(map.Url)) return map.Url;
                    if (!string.IsNullOrEmpty(map.ModId)) return "https://gamebanana.com/mods/" + map.ModId;
                }
            }
            catch { }
            return "";
        }

        static bool NetworkAllowed { get { return OnlineHookForTest != null || (!Program.SelfTestRunV1422 && !StageFullViewV171.DisableNetworkForTest); } }

        public static StageThumbV190 ResolveOnline(string url)
        {
            if (string.IsNullOrEmpty(url) || !NetworkAllowed) return null;
            lock (gate) { StageThumbV190 hit; if (online.TryGetValue(url, out hit)) return hit; }
            StageThumbV190 res = null;
            try
            {
                Interlocked.Increment(ref OnlineFetchesForTest);
                BitmapSource bmp = null;
                var hook = OnlineHookForTest;
                if (hook != null)
                {
                    byte[] b = hook(url);
                    bmp = b != null && b.Length > 0 ? GbThumbnails.Decode(b) : null;
                    if (bmp != null) ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.FromOnlineArtwork(url));
                }
                else
                {
                    bmp = ModThumbnailsV161.LoadCachedOnlineThumbV189(url);
                    if (bmp == null)
                    {
                        bmp = FetchOnline(url);
                        if (bmp != null) ModThumbnailsV161.QueueStoreCachedOnlineThumbV17129(url, bmp);
                    }
                }
                if (bmp != null)
                {
                    string label = ThumbSourceLabelV188.Get(bmp);
                    if (label.Length == 0) { label = ThumbSourceLabelV188.FromOnlineArtwork(url); ThumbSourceLabelV188.Set(bmp, label); }
                    res = new StageThumbV190 { Image = bmp, SourceUrl = url, Label = label };
                }
            }
            catch { res = null; }
            lock (gate) online[url] = res;
            return res;
        }

        static BitmapSource FetchOnline(string url)
        {
            BitmapSource bmp = null;
            EssentialsLiveDetailsV171 d = null;
            try
            {
                d = EssentialsDetailsFetcherV171.Fetch(url);
                if (d != null && d.PreviewBytes != null && d.PreviewBytes.Length > 0) bmp = GbThumbnails.Decode(d.PreviewBytes);
                if (bmp == null && d != null && d.ImageUrls != null)
                    foreach (string img in d.ImageUrls.Take(4))
                    {
                        if (string.IsNullOrEmpty(img)) continue;
                        byte[] b = AvatarThumbFallbackV186.GetBytes(img);
                        bmp = b != null && b.Length > 0 ? GbThumbnails.Decode(b) : null;
                        if (bmp != null) break;
                    }
            }
            catch { bmp = null; }
            if (bmp != null) { ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.FromOnlineArtwork(url)); return bmp; }
            bool pfp; string owner, layer;
            bmp = AvatarThumbFallbackV186.FetchLastLayerThumbV188(url, d != null ? d.AvatarUrl : "", d != null ? d.Author : "", out pfp, out owner, out layer);
            if (bmp == null) return null;
            OwnerPfpLabelV187.Mark(bmp, pfp, owner);
            if (pfp) ThumbSourceLabelV188.Set(bmp, OwnerPfpLabelV187.ProfileCaption(owner));
            else if (layer == "site") ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.SitePreviewImage);
            else if (layer == "icon") ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.SiteIcon);
            return bmp;
        }

        // ---------- background loading ----------
        sealed class Job
        {
            public string Key, ModDir, ModName, Stage, KnownUrl;
            public Dispatcher Ui;
            public List<Action<StageThumbV190>> Waiters = new List<Action<StageThumbV190>>();
        }

        static readonly Queue<Job> localQueue = new Queue<Job>();
        static readonly Queue<Job> onlineQueue = new Queue<Job>();
        static readonly Dictionary<string, Job> inFlight = new Dictionary<string, Job>(StringComparer.OrdinalIgnoreCase);
        static int localWorkers, onlineWorkers;

        static string KeyOf(string modDir, string stage) { return (modDir ?? "") + "|" + (stage ?? ""); }

        public static Border MakeBox(string modDir, string modName, string stageFolder, string knownUrl, Func<bool> stillValid)
        {
            string key = KeyOf(modDir, stageFolder);
            if (BrowserLinks.IsWebUrl(knownUrl)) lock (gate) knownUrls[modDir ?? ""] = knownUrl.Trim();
            StageThumbV190 hit; bool cached;
            lock (gate) cached = cache.TryGetValue(key, out hit);
            var box = ModThumbnailsV161.MakeStageBoxV190(48, 28, "StageModThumbV161");
            if (cached)
            {
                if (hit != null) Apply(box, hit);
                return box;
            }
            Action<StageThumbV190> done = t =>
            {
                if (t == null) return;
                if (stillValid != null && !stillValid()) return;
                Apply(box, t);
            };
            lock (gate)
            {
                Job job;
                if (inFlight.TryGetValue(key, out job)) { job.Waiters.Add(done); return box; }
                job = new Job { Key = key, ModDir = modDir ?? "", ModName = modName ?? "", Stage = stageFolder ?? "", KnownUrl = knownUrl ?? "", Ui = box.Dispatcher };
                job.Waiters.Add(done);
                inFlight[key] = job;
                localQueue.Enqueue(job);
                if (localWorkers < 2) { localWorkers++; LowPriorityWorkerV189.Start("SuaStageThumbV190", LocalLoop); }
            }
            return box;
        }

        static void LocalLoop()
        {
            while (true)
            {
                Job job;
                lock (gate)
                {
                    if (localQueue.Count == 0) { localWorkers--; return; }
                    job = localQueue.Dequeue();
                }
                LastWorkerThreadForTest = Thread.CurrentThread.ManagedThreadId;
                StageThumbV190 t = ResolveLocal(job.ModDir, job.ModName, job.Stage);
                if (t == null && NetworkAllowed)
                {
                    job.KnownUrl = SourceUrlFor(job.ModDir, job.ModName, job.KnownUrl);
                    if (job.KnownUrl.Length > 0)
                    {
                        lock (gate)
                        {
                            onlineQueue.Enqueue(job);
                            if (onlineWorkers < 2) { onlineWorkers++; LowPriorityWorkerV189.Start("SuaStageOnlineV190", OnlineLoop); }
                        }
                        continue;
                    }
                }
                Finish(job, t);
            }
        }

        static void OnlineLoop()
        {
            while (true)
            {
                Job job;
                lock (gate)
                {
                    if (onlineQueue.Count == 0) { onlineWorkers--; return; }
                    job = onlineQueue.Dequeue();
                }
                Finish(job, ResolveOnline(job.KnownUrl));
            }
        }

        static void Finish(Job job, StageThumbV190 t)
        {
            List<Action<StageThumbV190>> waiters;
            lock (gate)
            {
                if (cache.Count > 2000) cache.Clear();
                cache[job.Key] = t;
                inFlight.Remove(job.Key);
                waiters = job.Waiters;
            }
            foreach (var w in waiters)
            {
                var cb = w;
                ThumbSwapBatcherV189.Post(job.Ui, () => cb(t));
            }
        }

        public static bool WaitIdleForTest(int timeoutMs)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                lock (gate) if (inFlight.Count == 0 && localWorkers == 0 && onlineWorkers == 0) return true;
                Thread.Sleep(10);
            }
            return false;
        }

        static void Apply(Border box, StageThumbV190 t)
        {
            var g = box.Child as Grid;
            if (g == null || t.Image == null) return;
            if (g.Children.Count > 0) g.Children.RemoveAt(0);
            var img = new Image { Source = t.Image, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            ThumbCenterCropV185.Center(img);
            g.Children.Insert(0, img);   // keep the hover eye overlay on top
            ModThumbnailsV161.ApplyImageSlotChromeV184(box);
            box.Tag = "StageModThumbV161:image";
            box.DataContext = t;
            box.Cursor = System.Windows.Input.Cursors.Hand;
            box.ToolTip = (t.Online ? t.Label : "Mod thumbnail: " + Path.GetFileName(t.SourcePath)) + " — click to preview";
        }

        public static StageThumbV190 Shown(Border box) { return box == null ? null : box.DataContext as StageThumbV190; }
    }

    public static partial class ModThumbnailsV161
    {
        public static Border MakeStageBoxV190(double w, double h, string tag)
        {
            var g = new Grid();
            g.Children.Add(PlaceholderV1785(true));
            var clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
            clip.Freeze();
            return new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                Background = ThumbFallbackBgFrozenV17136, BorderBrush = ThumbBorderFrozenV17136, BorderThickness = new Thickness(1),
                Child = g, Tag = tag + ":fallback", ToolTip = "No mod thumbnail",
                Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center, Clip = clip
            };
        }
    }
}
