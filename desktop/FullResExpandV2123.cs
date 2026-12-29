// v2.1.23 (Eric): every thumbnail that expands to the picture viewer, in the main mod list (Gallery + compact),
// the mod menu header and Smash Mod Details, opens at once with the small card thumbnail and then swaps in the
// full-resolution original, loaded off the UI thread. Cards keep their small decoded thumbnails.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed class FullResRequestV2123
    {
        public string ModDir = "", ModName = "", Url = "", StageFolder = "", Kind = "";
        public string KnownPath = "", PreferPath = "", HintName = "", HintSlot = "";
        public bool PreferStage, Smash = true, KeepLocal, SameOnly, GalleryAllowed = true;
        public BitmapSource Thumb;
        public Func<string> FindDir;
    }

    public sealed class FullResResultV2123
    {
        public BitmapSource Image;
        public string Source = "", Label = "";
        public List<string> GalleryUrls = new List<string>();
        public int Index;
    }

    public static partial class ModThumbnailsV161
    {
        // What the persistent thumbnail cache remembers about where a card thumbnail came from.
        internal static void CachedOriginV2123(string modDir, string modName, string preferKind, out string kind, out string path, out string url)
        {
            kind = ""; path = ""; url = "";
            try
            {
                string png, k;
                if (!TryGetCachedThumbV17129(modDir, modName, preferKind ?? "", out png, out k)) return;
                kind = k;
                if (!File.Exists(png + ".json")) return;
                string json = File.ReadAllText(png + ".json");
                path = SidecarFieldV17129(json, "sourcePath");
                url = SidecarFieldV17129(json, "sourceUrl");
            }
            catch { }
        }

        internal static bool UndecodableWebpV2123(string modDir) { return HasUndecodablePreviewWebpV2118(modDir); }
    }

    public static partial class StageFullViewV171
    {
        internal static BitmapSource DecodeAnyV2123(string path) { return DecodeAnyV190(path); }
    }

    public static class FullResExpandV2123
    {
        public static bool InSelfTest;
        public static bool Active { get { return !Program.SelfTestRunV1422 || InSelfTest; } }
        public static Func<string, List<string>> GalleryHookForTest;
        public static FullResRequestV2123 LastRequest;
        public static ImageLightboxDialog LastDialog;
        public static Task LastTask;

        static readonly object gate = new object();
        static readonly Dictionary<string, FullResResultV2123> cache = new Dictionary<string, FullResResultV2123>(StringComparer.OrdinalIgnoreCase);
        public static void ClearCache() { lock (gate) cache.Clear(); }

        static long Px(BitmapSource b) { return b == null ? 0 : (long)b.PixelWidth * b.PixelHeight; }
        static bool Big(BitmapSource b) { return b != null && StageFullViewV171.Meets480pEquivalentDensity(b.PixelWidth, b.PixelHeight); }

        public static ImageLightboxDialog Open(Window owner, Border thumb, string caption, ImageSource preview, FullResRequestV2123 req)
        {
            var t = req.Thumb;
            if (t != null && !t.IsFrozen)
            {
                try { var copy = new WriteableBitmap(t); copy.Freeze(); req.Thumb = copy; } catch { req.Thumb = null; }
            }
            var dlg = new ImageLightboxDialog(owner, caption ?? "", new List<string>(), 0, preview, null);
            ImageLightbox.LastOpened = dlg;
            LastDialog = dlg;
            LastRequest = req;
            if (thumb != null) OwnerPfpLabelV187.ApplyLightbox(dlg, thumb);
            dlg.BeginUpgradeV2123();
            var disp = dlg.Dispatcher;
            LastTask = Task.Factory.StartNew(() =>
            {
                var sw = Stopwatch.StartNew();
                FullResResultV2123 res = null;
                try { res = Resolve(req); } catch { res = null; }
                var r = res;
                PerfLogV2123.Write("viewer", "full-res " + sw.ElapsedMilliseconds + " ms " + (r != null && r.Image != null ? r.Image.PixelWidth + "x" + r.Image.PixelHeight : "kept thumbnail"));
                try { disp.BeginInvoke(new Action(() => { try { dlg.ApplyUpgradeV2123(r); } catch { } })); } catch { }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            // Modal in normal use, so the loader above has to be running before this call.
            if (owner != null && owner.IsVisible && !ImageLightbox.NonModalForTest) dlg.ShowDialog();
            else dlg.Show();
            return dlg;
        }

        // ---------- resolution (worker thread) ----------
        public static FullResResultV2123 Resolve(FullResRequestV2123 q)
        {
            string dir = q.ModDir ?? "";
            if (dir.Length == 0 && q.FindDir != null) { try { dir = q.FindDir() ?? ""; } catch { dir = ""; } }
            bool haveDir = dir.Length > 0 && Directory.Exists(dir);
            string folder = haveDir ? Path.GetFileName(dir.TrimEnd('\\', '/')) : (q.ModName ?? "");
            string linked = haveDir ? UserLinkedSourceV2118.UrlForFolder(dir) : "";
            string url = linked.Length > 0 ? linked : (q.Url ?? "");
            long stamp = 0;
            if (haveDir) { try { stamp = Directory.GetLastWriteTimeUtc(dir).Ticks; } catch { } }
            string key = dir + "|" + stamp + "|" + q.ModName + "|" + url + "|" + q.StageFolder + "|" + q.Kind + "|" + q.KnownPath + "|" + q.PreferPath + "|" + q.HintName + "|" + q.HintSlot
                + "|" + (q.KeepLocal ? 1 : 0) + "|" + (q.SameOnly ? 1 : 0) + "|" + (q.GalleryAllowed ? 1 : 0) + "|" + Px(q.Thumb) + "|" + (q.Thumb != null ? ThumbSourceLabelV188.Get(q.Thumb) : "");
            lock (gate) { FullResResultV2123 hit; if (cache.TryGetValue(key, out hit)) return hit; }

            var res = Compute(q, haveDir ? dir : "", folder, linked, url);
            if (res != null && res.Image != null && !res.Image.IsFrozen) { try { res.Image.Freeze(); } catch { res = null; } }
            if (res != null && res.Image != null)
            {
                lock (gate) { if (cache.Count >= 12) cache.Clear(); cache[key] = res; }
            }
            return res;
        }

        static FullResResultV2123 Compute(FullResRequestV2123 q, string dir, string folder, string linked, string url)
        {
            string label = q.Thumb != null ? (ThumbSourceLabelV188.Get(q.Thumb) ?? "") : "";
            string owner;
            bool avatar = q.Thumb != null && (OwnerPfpLabelV187.TryGet(q.Thumb, out owner) || label == ThumbSourceLabelV188.SiteIcon);
            bool onlineThumb = q.Kind == ModThumbnailsV161.ThumbKindOnlineV17129 || label == ThumbSourceLabelV188.GameBananaPreview || label == ThumbSourceLabelV188.GitHubReadmeImage;
            bool fallbackThumb = q.Kind == ModThumbnailsV161.ThumbKindStageFallbackV2116 || label == "Base Stage";

            string cKind = "", cPath = "", cUrl = "";
            if (dir.Length > 0 && q.KnownPath.Length == 0 && q.PreferPath.Length == 0 && !fallbackThumb)
                ModThumbnailsV161.CachedOriginV2123(dir, q.ModName, q.Kind, out cKind, out cPath, out cUrl);
            if (cKind == ModThumbnailsV161.ThumbKindOnlineV17129 && q.Kind.Length == 0) onlineThumb = true;

            // v2.1.24 (Eric) priority for every expanded picture:
            //   1) the user's own Link Source page (full-size images)
            //   2) the best picture inside the mod's own files
            //   3) an auto-matched GameBanana page (full-size image, labeled as an auto-match, never as linked)
            //   4) full-resolution vanilla stage art (results screens: none, the Smash Ball placeholder stays)

            // 1) User Link Source.
            if (linked.Length > 0 && q.GalleryAllowed)
            {
                var lg = Online(linked, q.Thumb, true);
                if (lg != null) return lg;
            }
            if (avatar && q.GalleryAllowed && linked.Length == 0 && !q.Smash) return null;

            // Same-picture viewers (slot / hover previews) keep the picture the card shows.
            if (!q.GalleryAllowed) return dir.Length > 0 ? Local(q, dir, folder, cPath) : null;

            // 2) The mod's own picture at full size.
            FullResResultV2123 local = dir.Length > 0 ? Local(q, dir, folder, cPath) : null;
            if (local != null) return local;   // an in-mod picture always beats an auto-matched GameBanana page

            // 3) Auto-matched source (row source URL, cached online origin, info.toml / README, exact GameBanana title match).
            if (q.Smash && linked.Length == 0)
            {
                string found = "";
                if (url.Length > 0 && !string.Equals(url, linked, StringComparison.OrdinalIgnoreCase)) found = url;
                if (found.Length == 0 && onlineThumb) found = cUrl ?? "";
                if (found.Length == 0 && dir.Length > 0)
                {
                    try { found = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(dir, folder) ?? ""; } catch { found = ""; }
                    if (found.Length == 0)
                    {
                        try { found = StageThumbnailsV190.SourceUrlFor(dir, folder, "") ?? ""; } catch { }
                    }
                    if (found.Length == 0)
                    {
                        try { found = ThumbFallbackV217.SearchSourceUrl(folder) ?? ""; } catch { }
                    }
                }
                // A source URL that is the user's own link was already handled in step 1.
                if (found.Length > 0 && UserLinkedSourceV2118.UrlForFolder(dir).Length > 0 && string.Equals(found, UserLinkedSourceV2118.UrlForFolder(dir), StringComparison.OrdinalIgnoreCase))
                {
                    var lg2 = Online(found, q.Thumb, true);
                    if (lg2 != null) return lg2;
                }
                else if (found.Length > 0)
                {
                    var g = Online(found, q.Thumb, false);
                    if (g != null) return g;
                }
            }
            else if (!q.Smash && url.Length > 0)
            {
                var g2 = Online(url, q.Thumb, false);
                if (g2 != null) return g2;
            }
            if (avatar) return null;

            // 4) Full-resolution vanilla stage art.
            if (q.Smash && dir.Length > 0 && (fallbackThumb || q.Thumb == null || url.Length == 0 || onlineThumb))
            {
                string st = q.StageFolder.Length > 0 ? q.StageFolder : ThumbFallbackV217.MainListStageIdV2116(dir);
                if (st.Length > 0 && !st.StartsWith("resultstage", StringComparison.OrdinalIgnoreCase))
                {
                    var v = ThumbFallbackV217.OfficialStageImageFullV2117(st);
                    if (v != null && Px(v) > Px(q.Thumb)) return new FullResResultV2123 { Image = v, Source = "vanilla:" + st, Label = "Base Stage" };
                }
            }
            return null;
        }

        static bool IsLocalLabel(string l)
        {
            return l == ThumbSourceLabelV188.ModPreviewImage || l == ThumbSourceLabelV188.CharacterRender || l == ThumbSourceLabelV188.StagePreview
                || l == ThumbSourceLabelV188.UiArtwork || l == ThumbSourceLabelV188.ModArtwork;
        }

        static FullResResultV2123 Local(FullResRequestV2123 q, string dir, string folder, string cachedPath)
        {
            string origin = q.KnownPath ?? "";
            if ((origin.Length == 0 || !File.Exists(origin)) && InsideDir(dir, q.PreferPath)) origin = q.PreferPath;
            if (origin.Length == 0 || !File.Exists(origin)) origin = InsideDir(dir, cachedPath) ? cachedPath : "";
            if (origin.Length == 0 && q.Kind != ModThumbnailsV161.ThumbKindStageFallbackV2116) origin = FindOrigin(q, dir);
            BitmapSource img = null;
            string path = origin;
            if (origin.Length > 0)
            {
                img = StageFullViewV171.DecodeAnyV2123(origin);
                if (img != null && q.KnownPath.Length == 0 && q.PreferPath.Length == 0 && ThumbFallbackV217.IsMostlyDarkV2115(img) && !(Similar(q.Thumb, img))) { img = null; path = ""; }
                if (img != null) img = BiggerSibling(origin, img, ref path);
            }
            bool single = q.SameOnly;
            if (single) return img == null ? null : Result(img, path);
            if (img == null)
            {
                string best;
                img = ModImagePickerV2117.PickBestLocalImage(dir, true, out best);
                path = best ?? "";
                if (img == null && q.Smash)
                {
                    string st = q.StageFolder.Length > 0 ? q.StageFolder : ThumbFallbackV217.MainListStageIdV2116(dir);
                    if (st.Length > 0)
                    {
                        try
                        {
                            var l = StageThumbnailsV190.ResolveLocal(dir, folder, st);
                            var b = l != null && !string.IsNullOrEmpty(l.SourcePath) ? StageFullViewV171.DecodeAnyV2123(l.SourcePath) : null;
                            if (b != null && !ThumbFallbackV217.IsMostlyDarkV2115(b)) { img = b; path = l.SourcePath; }
                        }
                        catch { }
                    }
                }
            }
            else if (!Big(img) && img.PixelWidth < 400)
            {
                // A genuinely tiny original: the shared best-local picker may hold a sharper preview of the same mod.
                string best;
                var bigger = ModImagePickerV2117.PickBestLocalImage(dir, true, out best);
                if (bigger != null && Px(bigger) > Px(img) * 2 && !IsChara(origin)) { img = bigger; path = best; }
            }
            return img == null ? null : Result(img, path);
        }

        static bool IsChara(string p) { return Regex.IsMatch(Path.GetFileName(p ?? "") ?? "", @"^chara_\d+_", RegexOptions.IgnoreCase); }

        static FullResResultV2123 Result(BitmapSource img, string path)
        {
            return new FullResResultV2123 { Image = img, Source = path ?? "", Label = ThumbSourceLabelV188.FromLocalPath(path ?? "") ?? "" };
        }

        static bool InsideDir(string dir, string p)
        {
            try
            {
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) return false;
                return Path.GetFullPath(p).StartsWith(Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // Replays the card thumbnail's resolver to find the original file behind a downscaled card image.
        static string FindOrigin(FullResRequestV2123 q, string dir)
        {
            try
            {
                ModThumbArchetypeV181 arch;
                string hint = q.HintName.Length > 0 ? q.HintName : null, slot = q.HintSlot.Length > 0 ? q.HintSlot : null;
                var ranked = ThumbProminenceScorerV181.CollectAndScoreCandidates(dir, q.PreferPath.Length > 0 ? q.ModName : "", q.PreferStage, hint, slot, out arch);
                string first = "";
                int tried = 0;
                foreach (var c in ranked)
                {
                    if (tried >= 10 || c.Score < ThumbProminenceScorerV181.MinQualityScoreV181) break;
                    tried++;
                    string small = ExpandedThumbDiscoveryV17136.IsTextureExt(c.Path) ? ExpandedThumbDiscoveryV17136.DecodeAnyTextureToCachedPng(c.Path, c.Tier == 3 ? 512 : 256) : c.Path;
                    if (string.IsNullOrEmpty(small)) continue;
                    var b = ModThumbnailsV161.LoadNoLock(small);
                    if (b == null) continue;
                    if (first.Length == 0) first = c.Path;
                    if (q.Thumb == null || Similar(q.Thumb, b)) return c.Path;
                    if (tried >= 4) break;
                }
                return first;
            }
            catch { return ""; }
        }

        // stage_0..stage_4 hold the same stage picture at different sizes: show the largest one.
        static BitmapSource BiggerSibling(string origin, BitmapSource img, ref string path)
        {
            try
            {
                string fn = Path.GetFileName(origin) ?? "";
                var m = Regex.Match(fn, @"^stage_(\d)_(.+)\.bntx$", RegexOptions.IgnoreCase);
                if (!m.Success) return img;
                string rest = m.Groups[2].Value;
                string parent = Path.GetDirectoryName(Path.GetDirectoryName(origin));
                if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return img;
                long bestPx = Px(img);
                string best = null;
                foreach (string f in Directory.GetFiles(parent, "*.bntx", SearchOption.AllDirectories))
                {
                    var s = Regex.Match(Path.GetFileName(f), @"^stage_(\d)_(.+)\.bntx$", RegexOptions.IgnoreCase);
                    if (!s.Success || !string.Equals(s.Groups[2].Value, rest, StringComparison.OrdinalIgnoreCase)) continue;
                    int w, h;
                    if (!ExpandedThumbDiscoveryV17136.TryGetAnyTextureDimensions(f, out w, out h)) continue;
                    if ((long)w * h > bestPx) { bestPx = (long)w * h; best = f; }
                }
                if (best == null) return img;
                var b = StageFullViewV171.DecodeBntxFull(best);
                if (b == null || Px(b) <= Px(img) || ThumbFallbackV217.IsMostlyDarkV2115(b)) return img;
                path = best;
                return b;
            }
            catch { return img; }
        }

        // v2.1.24: loads the largest full-size image of a source page. Every GameBanana size variant
        // (100-90_, 220-90_, 530-90_) is upgraded to the original _sFile, and the biggest decoded picture wins.
        static FullResResultV2123 Online(string url, BitmapSource thumb, bool userLinked)
        {
            var urls = new List<string>();
            string title = "";
            try
            {
                if (GalleryHookForTest != null) urls.AddRange(GalleryHookForTest(url) ?? new List<string>());
                else if ((!Program.SelfTestRunV1422 || EssentialsDetailsFetcherV171.HttpHookForTest != null) && !StageFullViewV171.DisableNetworkForTest)
                {
                    var d = EssentialsDetailsFetcherV171.Fetch(url);
                    if (d != null && d.ImageUrls != null) urls.AddRange(d.ImageUrls);
                    if (d != null) title = d.Title ?? "";
                }
            }
            catch { }
            var fulls = new List<string>();
            foreach (string u in urls)
            {
                if (string.IsNullOrEmpty(u)) continue;
                string f = ImageLightbox.FullResolutionUrl(u);
                if (string.IsNullOrEmpty(f)) f = u;
                if (!fulls.Contains(f, StringComparer.OrdinalIgnoreCase)) fulls.Add(f);
            }
            BitmapSource best = null;
            string bestUrl = "";
            int bestIndex = 0;
            for (int i = 0; i < fulls.Count && i < 8; i++)
            {
                BitmapSource b = null;
                try { b = ImageLightbox.LoadFull(fulls[i]); } catch { b = null; }
                if (b == null) continue;
                if (best == null || Px(b) > Px(best)) { best = b; bestUrl = fulls[i]; bestIndex = i; }
            }
            if (best == null) return null;
            string lab;
            if (userLinked) lab = "Linked source";
            else if (AvatarThumbFallbackV186.IsGameBanana(url))
                lab = "Auto-matched on GameBanana" + (title.Length > 0 ? ": " + title : "") + " (not linked) · Link Source to confirm";
            else
                lab = "Auto-matched source" + (title.Length > 0 ? ": " + title : "") + " (not linked) · Link Source to confirm";
            return new FullResResultV2123 { Image = best, Source = bestUrl, Label = lab, GalleryUrls = fulls, Index = bestIndex };
        }

        // Coarse 6x6 colour comparison between a card thumbnail and a candidate.
        internal static bool Similar(BitmapSource a, BitmapSource b)
        {
            try
            {
                if (a == null || b == null || a.PixelHeight == 0 || b.PixelHeight == 0) return false;
                double ra = (double)a.PixelWidth / a.PixelHeight, rb = (double)b.PixelWidth / b.PixelHeight;
                if (Math.Abs(ra - rb) > 0.06 * ra) return false;
                int diff = 0, n = 0;
                var ca = new FormatConvertedBitmap(a, PixelFormats.Bgra32, null, 0);
                var cb = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                var pa = new byte[4]; var pb = new byte[4];
                for (int y = 0; y < 6; y++)
                    for (int x = 0; x < 6; x++)
                    {
                        ca.CopyPixels(new Int32Rect((2 * x + 1) * a.PixelWidth / 12, (2 * y + 1) * a.PixelHeight / 12, 1, 1), pa, 4, 0);
                        cb.CopyPixels(new Int32Rect((2 * x + 1) * b.PixelWidth / 12, (2 * y + 1) * b.PixelHeight / 12, 1, 1), pb, 4, 0);
                        for (int k = 0; k < 3; k++) diff += Math.Abs(pa[k] * pa[3] / 255 - pb[k] * pb[3] / 255);
                        n += 3;
                    }
                return diff / n < 40;
            }
            catch { return true; }
        }
    }

    public partial class ImageLightboxDialog
    {
        public bool UpgradeDoneV2123 { get; private set; }
        public string UpgradeSourceV2123 { get; private set; }
        ImageSource upgradeFromV2123;

        internal void BeginUpgradeV2123()
        {
            upgradeFromV2123 = image.Source;
            UpgradeSourceV2123 = "";
            if (upgradeFromV2123 == null) { loadingText.Text = "Loading full-size image…"; loadingText.Visibility = Visibility.Visible; }
        }

        internal void ApplyUpgradeV2123(FullResResultV2123 r)
        {
            UpgradeDoneV2123 = true;
            if (closingV1768 && !FullResExpandV2123.InSelfTest) return;
            loadingText.Visibility = Visibility.Collapsed;
            if (r == null || r.Image == null) { FullResFailed = true; return; }
            var cur = upgradeFromV2123 as BitmapSource;
            bool gallery = r.GalleryUrls != null && r.GalleryUrls.Count > 0;
            bool sameShape = cur != null && cur.PixelHeight > 0 && r.Image.PixelHeight > 0
                && Math.Abs((double)cur.PixelWidth / cur.PixelHeight - (double)r.Image.PixelWidth / r.Image.PixelHeight) < 0.05;
            if (!gallery && sameShape && !(cur is RenderTargetBitmap) && r.Image.PixelWidth < cur.PixelWidth) return;
            if (gallery)
            {
                galleryUrls.Clear(); galleryUrls.AddRange(r.GalleryUrls);
                galleryIndex = Math.Max(0, Math.Min(r.Index, galleryUrls.Count - 1));
                ThumbUrl = galleryUrls[galleryIndex];
                FullUrl = ImageLightbox.FullResolutionUrl(ThumbUrl);
                UpdateGalleryChrome();
            }
            image.Source = r.Image;
            UpgradeSourceV2123 = r.Source;
            FullResLoaded = true;
            if (!string.IsNullOrEmpty(r.Label)) SetOwnerPfpCaptionV187(r.Label);
            ApplyEnclosureSizing(r.Image);
        }
    }

    public partial class MainWindow
    {
        // In-memory only: the folder lookup, if still needed, happens on the viewer's worker thread.
        void OpenMainThumbV2123(Window owner, ComponentRow row, string title, Border thumb, string url, bool smash, string knownDir, string hintName, string hintSlot)
        {
            if (!FullResExpandV2123.Active) { OpenThumbGalleryV17108(owner, title, thumb, url); return; }
            var preview = ModThumbnailsV161.ExtractPreviewImageSourceV17121(thumb);
            string dir = FullResViewerV2117.GetModDir(thumb);
            if (dir.Length == 0) dir = knownDir ?? "";
            if (dir.Length == 0 && thumb != null) dir = Convert.ToString(thumb.GetValue(StageFallbackDirV2116)) ?? "";
            string root = ToolRootForViewerV2123();
            var req = new FullResRequestV2123
            {
                ModDir = dir, ModName = row != null ? (row.Component ?? "") : (title ?? ""), Url = url ?? "", Smash = smash,
                Kind = thumb != null ? (thumb.DataContext as string ?? "") : "",
                Thumb = ModThumbnailsV161.ExtractImageSource(thumb) as BitmapSource,
                StageFolder = FullResViewerV2117.GetStageFolder(thumb),
                HintName = hintName ?? "", HintSlot = hintSlot ?? ""
            };
            if (row != null && root.Length > 0)
            {
                req.FindDir = () =>
                {
                    string p = (row.SwitchPath ?? "").Split(',')[0].Trim();
                    string mapped = p.Length > 0 ? EmulatorModeV200.Map(root, p) : null;
                    if (!string.IsNullOrEmpty(mapped) && Directory.Exists(mapped)) return mapped;
                    return ResolveLocalModDirV189(root, row) ?? "";
                };
            }
            FullResExpandV2123.Open(owner, thumb, title, preview, req);
        }

        string ToolRootForViewerV2123()
        {
            try
            {
                if (ToolRootOverrideForTestV1514 == null && EmulatorModeV200.On && EmulatorModeV200.Active != null) return EmulatorModeV200.Active.SdRoot ?? "";
                return ToolSdRootNoIoV189() ?? "";
            }
            catch { return ""; }
        }

        internal static void OpenKnownThumbV2123(Window owner, string title, Border thumb, string url)
        {
            if (!FullResExpandV2123.Active) { OpenThumbGalleryV17108(owner, title, thumb, url); return; }
            var req = new FullResRequestV2123
            {
                ModDir = FullResViewerV2117.GetModDir(thumb), ModName = title ?? "", Url = url ?? "",
                StageFolder = FullResViewerV2117.GetStageFolder(thumb),
                Thumb = (ModThumbnailsV161.ExtractImageSource(thumb) ?? SoundsThumbV2120.SourceOf(thumb)) as BitmapSource
            };
            var m = SoundsThumbV2120.MirrorOf(thumb);
            if (m != null)
            {
                req.ModName = m.Name;
                req.Kind = m.Kind.Length > 0 ? m.Kind : (m.Proxy != null ? (m.Proxy.DataContext as string ?? "") : "");
            }
            FullResExpandV2123.Open(owner, thumb, title, req.Thumb ?? ModThumbnailsV161.ExtractPreviewImageSourceV17121(thumb), req);
        }

        internal void OpenMainThumbForTestV2123(ComponentRow r, Border thumb, string url) { OpenMainThumbV2123(this, r, r.Component, thumb, url, true, "", "", ""); }

        internal Border GalleryThumbBoxForTestV2123(ComponentRow r)
        {
            PumpGalleryForTestV1793();
            var e = galleryEntriesV17100.FirstOrDefault(x => x != null && x.Thumb != null && ReferenceEquals(x.Row, r));
            return e != null ? e.Thumb : null;
        }
    }
}
