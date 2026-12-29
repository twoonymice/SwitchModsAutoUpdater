// v1.7.1: Smash Stage Mod Manager expanded full-view images.
// The expanded lightbox used to show the same low-res thumbnail (bntx decoded and cached at max 256 px).
// Now the expanded view picks the highest-resolution LOCAL image of that stage mod (preview images in the mod root and the
// stage_4 / stage_3 / stage_2 / stage_1 / stage_0 .bntx textures of that stage, decoded at full size), and only when that
// best local image is below 480p-equivalent density (width * height < 640 * 480 = 307,200 px) it opens with the local image
// and asynchronously fetches a higher-resolution GameBanana preview (mod's GameBanana id from info.toml, else SSBU search by
// mod name), swapping it in if it is larger. GameBanana results are cached in memory per mod for the session.
using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed class StageFullImageV171
    {
        public BitmapSource Image;
        public string Source = "";      // human readable source (file path or URL)
        public string Kind = "";        // "preview" | "bntx" | "gamebanana" | "thumbnail"
        public int Width { get { return Image != null ? Image.PixelWidth : 0; } }
        public int Height { get { return Image != null ? Image.PixelHeight : 0; } }
        public long Pixels { get { return (long)Width * Height; } }
    }

    public static partial class StageFullViewV171
    {
        public const long Density480pPixels = 640L * 480L;   // 307,200

        public static bool Meets480pEquivalentDensity(int width, int height)
        {
            if (width <= 0 || height <= 0) return false;
            return (long)width * height >= Density480pPixels;
        }

        static readonly Dictionary<string, StageFullImageV171> LocalCache = new Dictionary<string, StageFullImageV171>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, StageFullImageV171> GbCache = new Dictionary<string, StageFullImageV171>(StringComparer.OrdinalIgnoreCase);
        static readonly object Gate = new object();

        // Test hooks (no network in tests).
        public static Func<string, string> GbJsonHookForTest;          // url -> json
        public static Func<string, byte[]> GbDownloadHookForTest;      // url -> bytes
        public static int GbFetchCountForTest;
        public static bool DisableNetworkForTest;

        public static void ClearLocalCacheV190() { lock (Gate) LocalCache.Clear(); }

        public static void ClearCachesForTest() { lock (Gate) { LocalCache.Clear(); GbCache.Clear(); } GbFetchCountForTest = 0; }

        static bool IsImageExt(string p)
        {
            string e = (Path.GetExtension(p) ?? "").ToLowerInvariant();
            return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".bmp" || e == ".gif" || e == ".webp";
        }

        public static BitmapSource LoadFileFull(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                return ImageLightbox.DecodeFull(File.ReadAllBytes(path));
            }
            catch { return null; }
        }

        public static BitmapSource DecodeBntxFull(string path)
        {
            try
            {
                using (var bmp = BntxDecoderV166.DecodeFile(path))
                {
                    if (bmp == null) return null;
                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, ImageFormat.Png);
                        return ImageLightbox.DecodeFull(ms.ToArray());
                    }
                }
            }
            catch { return null; }
        }

        static BitmapSource DecodeAnyV190(string path)
        {
            string e = (Path.GetExtension(path ?? "") ?? "").ToLowerInvariant();
            if (e == ".bntx") return DecodeBntxFull(path);
            if (e != ".nutexb") return LoadFileFull(path);
            try
            {
                using (var bmp = NutexbDecoderV17136.DecodeFile(path))
                {
                    if (bmp == null) return null;
                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, ImageFormat.Png);
                        return ImageLightbox.DecodeFull(ms.ToArray());
                    }
                }
            }
            catch { return null; }
        }

        static int TierOf(string bntxPath)
        {
            var m = Regex.Match(bntxPath.Replace('/', '\\'), @"\\stage_(\d)\\", RegexOptions.IgnoreCase);
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        // All local candidate images for this stage mod, decoded at full resolution.
        public static List<StageFullImageV171> CollectLocalCandidates(string modDir, string stageFolder)
        {
            var res = new List<StageFullImageV171>();
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return res;
                // v1.9.0: this stage slot's own artwork wins; a pack never shows one mod-wide picture for every stage.
                foreach (var f in StageThumbnailsV190.ScopedCandidates(modDir, stageFolder).Take(6))
                {
                    var sb = DecodeAnyV190(f);
                    if (sb != null) res.Add(new StageFullImageV171 { Image = sb, Source = f, Kind = "bntx:stage_" + TierOf(f) });
                }
                if (res.Count > 0 || StageThumbnailsV190.IsMultiStage(modDir)) return res;
                var previewFiles = new List<string>();
                string info = Path.Combine(modDir, "info.toml");
                if (File.Exists(info))
                {
                    var m = Regex.Match(File.ReadAllText(info), @"(?m)^\s*preview\s*=\s*[\u0022\u0027]([^\u0022\u0027]+)[\u0022\u0027]");
                    if (m.Success)
                    {
                        try
                        {
                            string p = Path.GetFullPath(Path.Combine(modDir, m.Groups[1].Value.Replace('/', '\\').TrimStart('\\')));
                            if (File.Exists(p) && IsImageExt(p)) previewFiles.Add(p);
                        }
                        catch { }
                    }
                }
                foreach (var f in Directory.GetFiles(modDir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (!IsImageExt(f)) continue;
                    if (n.StartsWith("preview") || n.StartsWith("thumb") || n.StartsWith("icon")) previewFiles.Add(f);
                }
                foreach (var f in previewFiles.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!StageThumbnailsV190.AllowedModWide(modDir, f)) continue;
                    var b = LoadFileFull(f);
                    if (b != null) res.Add(new StageFullImageV171 { Image = b, Source = f, Kind = "preview" });
                }

                if (res.Count == 0)
                {
                    var local = StageThumbnailsV190.ResolveLocal(modDir, Path.GetFileName(modDir.TrimEnd('\\', '/')), stageFolder);
                    if (local != null)
                    {
                        var lb = DecodeAnyV190(local.SourcePath);
                        if (lb != null) res.Add(new StageFullImageV171 { Image = lb, Source = local.SourcePath, Kind = "preview" });
                    }
                }
            }
            catch { }
            return res;
        }

        // Highest-resolution local image (ties: preview files first, then higher stage tier).
        public static StageFullImageV171 PickBestLocal(List<StageFullImageV171> candidates)
        {
            StageFullImageV171 best = null;
            foreach (var c in candidates)
            {
                if (c == null || c.Image == null) continue;
                if (best == null || c.Pixels > best.Pixels) best = c;
            }
            return best;
        }

        public static StageFullImageV171 BestLocal(string modDir, string stageFolder)
        {
            string key = (modDir ?? "") + "|" + (stageFolder ?? "");
            lock (Gate) { StageFullImageV171 c; if (LocalCache.TryGetValue(key, out c)) return c; }
            var best = PickBestLocal(CollectLocalCandidates(modDir, stageFolder));
            lock (Gate) LocalCache[key] = best;
            return best;
        }

        static string HttpGetJson(string url)
        {
            if (GbJsonHookForTest != null) return GbJsonHookForTest(url);
            if (DisableNetworkForTest) return "";
            return GameBananaClient.HttpGet(url);
        }

        static string ReadInfoTomlGbId(string modDir)
        {
            try
            {
                string info = Path.Combine(modDir ?? "", "info.toml");
                if (!File.Exists(info)) return "";
                string txt = File.ReadAllText(info);
                var m = Regex.Match(txt, @"(?m)^\s*(gamebanana_id|gb_id|mod_id)\s*=\s*[\u0022\u0027]?(\d+)");
                if (m.Success) return m.Groups[2].Value;
                m = Regex.Match(txt, @"gamebanana\.com/mods/(\d+)", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value;
            }
            catch { }
            return "";
        }

        static string FullPreviewUrlFromProfile(string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json)) return "";
                var all = GameBananaClient.ExtractAllPreviewImages(json);
                string best = all.Count > 0 ? all[0] : "";
                // Prefer the original full-size file (_sFile) when listed.
                var m = Regex.Match(json, "\"_sBaseUrl\"\\s*:\\s*\"([^\"]+)\"[\\s\\S]*?\"_sFile\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success)
                {
                    string b = m.Groups[1].Value.Replace("\\/", "/").TrimEnd('/');
                    string f = m.Groups[2].Value.Replace("\\/", "/").TrimStart('/');
                    if (b.Length > 0 && f.Length > 0) return b + "/" + f;
                }
                return ImageLightbox.FullResolutionUrl(best);
            }
            catch { return ""; }
        }

        // Blocking GameBanana lookup; returns null when nothing usable. Cached per mod for the session.
        public static StageFullImageV171 FetchGameBanana(string modDir, string modName)
        {
            string key = (modDir ?? "") + "|" + (modName ?? "");
            lock (Gate)
            {
                StageFullImageV171 cached;
                if (GbCache.TryGetValue(key, out cached)) return cached;
            }
            StageFullImageV171 result = null;
            try
            {
                GbFetchCountForTest++;
                string id = ReadInfoTomlGbId(modDir);
                if (id.Length == 0)
                {
                    string linked190 = StageThumbnailsV190.SourceUrlFor(modDir, modName, "");
                    var lm = Regex.Match(linked190, @"gamebanana\.com/mods/(\d+)", RegexOptions.IgnoreCase);
                    if (lm.Success) id = lm.Groups[1].Value;
                    else if (AvatarThumbFallbackV186.IsGitHub(linked190))
                    {
                        var det = Program.SelfTestRunV1422 && EssentialsDetailsFetcherV171.HttpHookForTest == null ? null : EssentialsDetailsFetcherV171.Fetch(linked190);
                        var gbmp = det != null && det.PreviewBytes != null && det.PreviewBytes.Length > 0 ? ImageLightbox.DecodeFull(det.PreviewBytes) : null;
                        if (gbmp != null) result = new StageFullImageV171 { Image = gbmp, Source = linked190, Kind = "github" };
                        lock (Gate) GbCache[key] = result;
                        return result;
                    }
                }
                if (id.Length == 0 && !string.IsNullOrWhiteSpace(modName))
                {
                    string surl = "https://gamebanana.com/apiv11/Util/Search/Results?_sModelName=Mod&_idGameRow=" + GameBananaClient.SsbuGameId
                        + "&_sSearchString=" + Uri.EscapeDataString(modName.Trim()) + "&_nPerpage=5";
                    string sj = HttpGetJson(surl) ?? "";
                    var m = Regex.Match(sj, "\"_idRow\"\\s*:\\s*(\\d+)");
                    if (m.Success) id = m.Groups[1].Value;
                }
                if (id.Length > 0)
                {
                    string pj = HttpGetJson("https://gamebanana.com/apiv11/Mod/" + id + "/ProfilePage") ?? "";
                    string url = FullPreviewUrlFromProfile(pj);
                    if (url.Length > 0)
                    {
                        byte[] bytes = GbDownloadHookForTest != null ? GbDownloadHookForTest(url) : (DisableNetworkForTest ? null : ImageLightbox.DownloadHook != null ? ImageLightbox.DownloadHook(url) : DownloadBytes(url));
                        var bmp = bytes != null && bytes.Length > 0 ? ImageLightbox.DecodeFull(bytes) : null;
                        if (bmp != null) result = new StageFullImageV171 { Image = bmp, Source = url, Kind = "gamebanana" };
                    }
                }
            }
            catch { result = null; }
            lock (Gate) GbCache[key] = result;
            return result;
        }

        static byte[] DownloadBytes(string url)
        {
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = 15000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        public static bool ShouldFetchGameBanana(StageFullImageV171 local)
        {
            if (local == null || local.Image == null) return true;
            return !Meets480pEquivalentDensity(local.Width, local.Height);
        }

        // Opens the expanded view for a stage thumbnail.
        public static ImageLightboxDialog OpenStageFullView(Border thumb, Window owner, string caption, string modDir, string modName, string stageFolder, ImageSource thumbSource)
        {
            var shown190 = StageThumbnailsV190.Shown(thumb);
            var local = shown190 != null && shown190.Online ? null : BestLocal(modDir, stageFolder);
            ImageSource initial = local != null && local.Image != null ? (ImageSource)local.Image : thumbSource;
            var dlg = ImageLightbox.Show(owner ?? Window.GetWindow(thumb), caption ?? "", "", initial);
            dlg.Tag = "StageFullViewV171:" + (local != null ? local.Kind + ":" + local.Width + "x" + local.Height : "thumbnail");
            // v1.9.0: viewer source label, like every other thumbnail.
            string label190 = "";
            if (local != null)
            {
                label190 = shown190 != null && string.Equals(shown190.SourcePath, local.Source, StringComparison.OrdinalIgnoreCase)
                    ? shown190.Label : ThumbSourceLabelV188.FromLocalPath(local.Source);
                if (local.Kind.StartsWith("bntx:", StringComparison.Ordinal)) label190 = ThumbSourceLabelV188.StagePreview;
            }
            else label190 = ThumbSourceLabelV188.ViewerLabel(thumb);
            dlg.SetOwnerPfpCaptionV187(label190);
            LastLocalForTest = local;
            LastFetchStartedForTest = false;
            if (!ShouldFetchGameBanana(local)) return dlg;   // local >= 480p equivalent: skip GameBanana
            if (local != null && StageThumbnailsV190.IsMultiStage(modDir)) return dlg;   // keep this stage's own art
            LastFetchStartedForTest = true;
            var disp = dlg.Dispatcher;
            long localPx = local != null ? local.Pixels : 0;

            // Swap the larger GameBanana image into the still-open lightbox (on the UI thread).
            Action<StageFullImageV171> applyGb = gb =>
            {
                LastFetchResultForTest = gb == null ? "null" : (gb.Image == null ? "noimage" : gb.Width + "x" + gb.Height);
                if (gb == null || gb.Image == null) return;
                if (gb.Pixels <= localPx) return;
                Action swap = () =>
                {
                    try { if (dlg.IsVisible) { dlg.SetImageV171(gb.Image); dlg.Tag = "StageFullViewV171:gamebanana:" + gb.Width + "x" + gb.Height; dlg.SetOwnerPfpCaptionV187(gb.Kind == "github" ? ThumbSourceLabelV188.GitHubReadmeImage : ThumbSourceLabelV188.GameBananaPreview); } } catch { }
                };
                try
                {
                    if (disp.CheckAccess()) swap();
                    else disp.BeginInvoke(swap);
                }
                catch { }
            };

            // Session-cached GameBanana result: swap in right away on the UI thread instead of waiting for a worker thread.
            string gbKey = (modDir ?? "") + "|" + (modName ?? "");
            StageFullImageV171 cachedGb;
            bool haveCachedGb;
            lock (Gate) haveCachedGb = GbCache.TryGetValue(gbKey, out cachedGb);
            if (haveCachedGb)
            {
                applyGb(cachedGb);
                return dlg;
            }

            // Not cached: fetch on a dedicated background thread (not the thread pool, whose queued work items can be
            // delayed for many seconds while the pool is busy with scans / thumbnail decoding), then swap in on the UI thread.
            var worker = new System.Threading.Thread(() =>
            {
                StageFullImageV171 gb = null;
                try { gb = FetchGameBanana(modDir, modName); } catch { gb = null; }
                applyGb(gb);
            });
            worker.IsBackground = true;
            worker.Name = "StageFullViewV171.GameBanana";
            worker.Start();
            return dlg;
        }

        public static StageFullImageV171 LastLocalForTest;
        public static bool LastFetchStartedForTest;
        public static string LastFetchResultForTest = "";

        // Stage thumbnails: same hover eye overlay as AttachPreview, but clicking opens the full-view loader.
        public static void AttachStageFullView(Border thumb, Window owner, string caption, string modDir, string modName, string stageFolder)
        {
            if (thumb == null) return;
            ModThumbnailsV161.AttachPreview(thumb, owner, caption, null, null, () =>
            {
                var src = ModThumbnailsV161.ExtractImageSource(thumb);
                LastDialogForTest = OpenStageFullView(thumb, owner, caption, modDir, modName, stageFolder, src);
            });
        }

        public static ImageLightboxDialog LastDialogForTest;
    }

    public partial class ImageLightboxDialog
    {
        public void SetImageV171(ImageSource src)
        {
            if (src != null && image != null) { image.Source = src; ApplyEnclosureSizing(src); }
        }
    }
}
