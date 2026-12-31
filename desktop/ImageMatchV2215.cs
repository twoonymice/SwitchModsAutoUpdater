// v2.2.15 (Eric): Visual image matching as an additional confidence-boost signal for Quick Scan and Deep Scan.
// Fingerprints the local mod's preview image (preview.webp/png/jpg) and skin/UI character portrait textures
// (chara_*.bntx/.nutexb/.png) using 64-bit dHash, and compares them against every image on each candidate's
// GameBanana page (thumbnail + full _aPreviewMedia._aImages gallery) using multi-tile (full, center, 2x2, 3x3)
// and mirror-flipped dHashes so collages and in-game shots still match.
// Boost-only: never decisive alone (capped at +12, weak-title cap 84%, overall cap 94%), never subtracts on miss.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class ImageMatchV2215
    {
        public const int MaxBoost = 12;
        public const int WeakTitleCap = 84;
        public const int MaxBoostedScore = LayoutContentMatchV2211.MaxScore;   // 94
        public const int StrongMaxDist = 8;     // <= 8 of 64 bits different (>= 87.5% similarity)
        public const int ModerateMaxDist = 10;  // <= 10 of 64 bits different (>= 84.4% similarity)

        const int QuickMaxCandidates = 3;
        const int QuickBudgetMs = 2500;
        const int DeepMaxCandidates = 6;
        const int DeepMaxImagesPerCand = 8;
        const int DeepBudgetMs = 12000;
        const long MaxSingleImageBytes = 16L * 1024 * 1024;
        const int MinImageDim = 16;

        // Test hooks (keep self-tests 100% offline).
        public static Func<string, byte[]> ImageBytesHookForTest = null;
        public static string CacheDirOverrideForTest = null;
        public static bool? EnabledOverrideForTest = null;

        static readonly Dictionary<string, ulong[]> MemCache = new Dictionary<string, ulong[]>(StringComparer.OrdinalIgnoreCase);

        public static void ClearMemCache() { lock (MemCache) MemCache.Clear(); }

        static string CacheDir()
        {
            string d = CacheDirOverrideForTest ?? Path.Combine(Program.BaseDir ?? ".", "scan_cache_v226", "img_dhash_v2215");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }

        static string UrlCachePath(string url)
        {
            using (var sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(url ?? ""));
                var sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                return Path.Combine(CacheDir(), sb.ToString() + ".txt");
            }
        }

        // ---------------- dHash + multi-tile helpers ----------------

        public static int HammingDistance(ulong a, ulong b)
        {
            ulong x = a ^ b;
            int d = 0;
            while (x != 0) { d += (int)(x & 1UL); x >>= 1; }
            return d;
        }

        // Computes a 64-bit dHash on a sub-rectangle of bmp (optionally horizontally mirrored).
        // Returns false if the region is too small or visually flat (low luminance contrast), avoiding false matches.
        public static bool TryComputeDHashRegion(Bitmap bmp, int rx, int ry, int rw, int rh, bool flipX, out ulong hash)
        {
            hash = 0;
            if (bmp == null || rw < 8 || rh < 8) return false;
            int bw = bmp.Width, bh = bmp.Height;
            if (rx < 0) { rw += rx; rx = 0; }
            if (ry < 0) { rh += ry; ry = 0; }
            if (rx + rw > bw) rw = bw - rx;
            if (ry + rh > bh) rh = bh - ry;
            if (rw < 8 || rh < 8) return false;
            try
            {
                int[,] g = new int[9, 8];
                int minL = 255, maxL = 0;
                for (int y = 0; y < 8; y++)
                {
                    int sy = Math.Min(bh - 1, ry + (int)((y + 0.5) * rh / 8.0));
                    for (int x = 0; x < 9; x++)
                    {
                        double fx = flipX ? (8.5 - x) : (x + 0.5);
                        int sx = Math.Min(bw - 1, Math.Max(0, rx + (int)(fx * rw / 9.0)));
                        System.Drawing.Color c = bmp.GetPixel(sx, sy);
                        // Blend transparent pixels onto mid-gray so alpha cutouts don't depend on arbitrary hidden RGB.
                        int r = c.A == 255 ? c.R : (c.R * c.A + 128 * (255 - c.A)) / 255;
                        int gr = c.A == 255 ? c.G : (c.G * c.A + 128 * (255 - c.A)) / 255;
                        int b = c.A == 255 ? c.B : (c.B * c.A + 128 * (255 - c.A)) / 255;
                        int lum = (r * 299 + gr * 587 + b * 114) / 1000;
                        g[x, y] = lum;
                        if (lum < minL) minL = lum;
                        if (lum > maxL) maxL = lum;
                    }
                }
                if (maxL - minL < 14) return false;   // flat / solid-color region
                ulong h = 0;
                int bit = 0;
                int ones = 0;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        if (g[x, y] > g[x + 1, y]) { h |= (1UL << bit); ones++; }
                        bit++;
                    }
                }
                if (ones < 4 || ones > 60) return false;   // degenerate single-gradient / blank tile
                hash = h;
                return true;
            }
            catch { return false; }
        }

        // Tight non-transparent bounding box for character renders (chara_1 / chara_3).
        static bool TryFindOpaqueBounds(Bitmap bmp, out int bx, out int by, out int bw, out int bh)
        {
            bx = 0; by = 0; bw = 0; bh = 0;
            if (bmp == null || bmp.Width < MinImageDim || bmp.Height < MinImageDim) return false;
            int w = bmp.Width, h = bmp.Height;
            int stepX = Math.Max(1, w / 32), stepY = Math.Max(1, h / 32);
            int minX = w, minY = h, maxX = -1, maxY = -1;
            int transparentCount = 0, totalCount = 0;
            for (int y = 0; y < h; y += stepY)
            {
                for (int x = 0; x < w; x += stepX)
                {
                    totalCount++;
                    if (bmp.GetPixel(x, y).A > 20)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                    else transparentCount++;
                }
            }
            if (transparentCount * 10 < totalCount || maxX <= minX || maxY <= minY) return false;
            bx = minX; by = minY; bw = Math.Min(w - minX, maxX - minX + stepX); bh = Math.Min(h - minY, maxY - minY + stepY);
            if (bw < MinImageDim || bh < MinImageDim) return false;
            // Only worthwhile if the crop trims at least 10% of the width or height.
            return bw < (int)(w * 0.90) || bh < (int)(h * 0.90);
        }

        // Fingerprints a local mod image: full + mirror-flipped (+ tight alpha crop if transparent margins exist).
        public static ulong[] ComputeLocalHashes(Bitmap bmp)
        {
            var list = new List<ulong>();
            if (bmp == null || bmp.Width < MinImageDim || bmp.Height < MinImageDim) return list.ToArray();
            ulong h;
            if (TryComputeDHashRegion(bmp, 0, 0, bmp.Width, bmp.Height, false, out h)) list.Add(h);
            if (TryComputeDHashRegion(bmp, 0, 0, bmp.Width, bmp.Height, true, out h) && !list.Contains(h)) list.Add(h);
            int bx, by, bw, bh;
            if (TryFindOpaqueBounds(bmp, out bx, out by, out bw, out bh))
            {
                if (TryComputeDHashRegion(bmp, bx, by, bw, bh, false, out h) && !list.Contains(h)) list.Add(h);
                if (TryComputeDHashRegion(bmp, bx, by, bw, bh, true, out h) && !list.Contains(h)) list.Add(h);
            }
            return list.ToArray();
        }

        // Fingerprints a GameBanana candidate image using full + center crop + 2x2 grid + 3x3 grid (plus mirror-flipped).
        public static ulong[] BuildCandidateTileHashes(Bitmap bmp)
        {
            var set = new HashSet<ulong>();
            if (bmp == null || bmp.Width < MinImageDim || bmp.Height < MinImageDim) return new ulong[0];
            int w = bmp.Width, h = bmp.Height;
            Action<int, int, int, int> addRect = delegate(int rx, int ry, int rw, int rh)
            {
                ulong d;
                if (TryComputeDHashRegion(bmp, rx, ry, rw, rh, false, out d)) set.Add(d);
                if (TryComputeDHashRegion(bmp, rx, ry, rw, rh, true, out d)) set.Add(d);
            };
            // Full image
            addRect(0, 0, w, h);
            // Center 60% crop
            int cw = (int)(w * 0.60), ch = (int)(h * 0.60);
            addRect((w - cw) / 2, (h - ch) / 2, cw, ch);
            // 2x2 grid
            int w2 = w / 2, h2 = h / 2;
            if (w2 >= MinImageDim && h2 >= MinImageDim)
            {
                for (int gy = 0; gy < 2; gy++)
                    for (int gx = 0; gx < 2; gx++)
                        addRect(gx * w2, gy * h2, gx == 1 ? w - w2 : w2, gy == 1 ? h - h2 : h2);
            }
            // 3x3 grid
            int w3 = w / 3, h3 = h / 3;
            if (w3 >= MinImageDim && h3 >= MinImageDim)
            {
                for (int gy = 0; gy < 3; gy++)
                    for (int gx = 0; gx < 3; gx++)
                        addRect(gx * w3, gy * h3, gx == 2 ? w - 2 * w3 : w3, gy == 2 ? h - 2 * h3 : h3);
            }
            return set.ToArray();
        }

        // Best match (minimum Hamming distance, 0..64) between local hashes and candidate tile hashes.
        public static int BestHammingDistance(ulong[] localHashes, ulong[] candHashes)
        {
            if (localHashes == null || candHashes == null || localHashes.Length == 0 || candHashes.Length == 0) return 64;
            int best = 64;
            for (int i = 0; i < localHashes.Length; i++)
            {
                ulong a = localHashes[i];
                for (int j = 0; j < candHashes.Length; j++)
                {
                    int d = HammingDistance(a, candHashes[j]);
                    if (d < best) { best = d; if (best == 0) return 0; }
                }
            }
            return best;
        }

        // ---------------- Confidence boost & caps (boost-only, never decisive alone) ----------------

        public static int RawBoostForDistance(int bestDist)
        {
            if (bestDist <= 4) return MaxBoost;   // >= 93.75%
            if (bestDist <= 6) return 9;          // >= 90.6%
            if (bestDist <= StrongMaxDist) return 6;   // >= 87.5%
            if (bestDist <= ModerateMaxDist) return 3; // >= 84.4% (tie-breaker)
            return 0;
        }

        public static int ApplyCappedBoost(int origConfidence, int bestDist, out int appliedBoost)
        {
            appliedBoost = 0;
            int raw = RawBoostForDistance(bestDist);
            if (raw <= 0) return origConfidence;
            if (origConfidence >= 95) return origConfidence;   // already settled by file/ID match; keep score, add evidence
            int cap = origConfidence < 70 ? WeakTitleCap : MaxBoostedScore;
            int target = Math.Min(cap, origConfidence + raw);
            if (target <= origConfidence) return origConfidence;
            appliedBoost = target - origConfidence;
            return target;
        }

        // ---------------- Decoding (PNG/JPG/BMP/WebP/BNTX/NUTEXB -> System.Drawing.Bitmap) ----------------

        public static Bitmap DecodeImageBytes(byte[] data, string fileNameOrUrl)
        {
            if (data == null || data.Length < 16) return null;
            string low = (fileNameOrUrl ?? "").ToLowerInvariant();
            try
            {
                if (low.EndsWith(".bntx"))
                {
                    var texs = LayoutArcThumbV1810.ListBntxTextures(data);
                    if (texs != null && texs.Count > 0) return LayoutArcThumbV1810.DecodeBntxTexture(data, texs[0].Index);
                    return null;
                }
                if (low.EndsWith(".nutexb"))
                {
                    return NutexbDecoderV17136.DecodeBytes(data);
                }
            }
            catch { return null; }

            // Standard raster via GDI+ (skip direct GDI+ for .webp because GDI+ doesn't support WebP).
            bool looksWebp = low.EndsWith(".webp") || (data.Length >= 12 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' && data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P');
            if (!looksWebp)
            {
                try
                {
                    using (var ms = new MemoryStream(data))
                    using (var tmp = new Bitmap(ms))
                        return new Bitmap(tmp);
                }
                catch { }
            }

            // Fallback via WPF WIC BitmapDecoder (handles WebP on Windows 10/11 when WIC WebP codec is present, plus tricky PNG/JPG).
            try
            {
                using (var ms = new MemoryStream(data))
                {
                    var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                    if (dec != null && dec.Frames != null && dec.Frames.Count > 0)
                    {
                        var frame = new FormatConvertedBitmap(dec.Frames[0], PixelFormats.Bgra32, null, 0);
                        int w = frame.PixelWidth, h = frame.PixelHeight;
                        if (w >= MinImageDim && h >= MinImageDim && w <= 4096 && h <= 4096)
                        {
                            int stride = w * 4;
                            byte[] px = new byte[stride * h];
                            frame.CopyPixels(px, stride, 0);
                            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            try { System.Runtime.InteropServices.Marshal.Copy(px, 0, bd.Scan0, px.Length); }
                            finally { bmp.UnlockBits(bd); }
                            return bmp;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        // ---------------- Local mod image discovery (SD, Emulator Mode, USB, Wi-Fi FTP) ----------------

        static int LocalImagePriority(string relLower)
        {
            string fn = Path.GetFileName(relLower);
            bool inRoot = !relLower.Contains("/");
            if (inRoot && (fn == "preview.png" || fn == "preview.jpg" || fn == "preview.jpeg" || fn == "preview.webp")) return 1000;
            if (inRoot && (fn == "thumbnail.png" || fn == "thumbnail.jpg" || fn == "thumb.png" || fn == "thumb.jpg")) return 900;
            bool isTex = fn.EndsWith(".bntx") || fn.EndsWith(".nutexb") || fn.EndsWith(".png") || fn.EndsWith(".jpg") || fn.EndsWith(".jpeg") || fn.EndsWith(".webp");
            if (!isTex) return 0;
            if (relLower.Contains("chara_1_") || relLower.Contains("/chara_1/")) return 800;   // full-body character render
            if (relLower.Contains("chara_3_") || relLower.Contains("/chara_3/")) return 760;   // large portrait
            if (relLower.Contains("chara_0_") || relLower.Contains("/chara_0/")) return 720;   // CSS bust
            if (relLower.Contains("chara_4_") || relLower.Contains("/chara_4/")) return 680;   // versus portrait
            if (relLower.Contains("chara_2_") || relLower.Contains("/chara_2/")) return 600;
            if (relLower.Contains("stage_2_") || relLower.Contains("/stage_2/")) return 700;   // stage preview
            if (relLower.Contains("stage_3_") || relLower.Contains("/stage_3/")) return 650;
            return 0;
        }

        public static ulong[] ExtractLocalModHashes(ScanHintsV2200 h, bool deep)
        {
            var result = new HashSet<ulong>();
            if (h == null) return new ulong[0];

            var rmt = h.TreeV226 as RemoteModTreeV221;
            bool isRemote = rmt != null && rmt.Fs != null;
            bool isWifi = isRemote && !FileReadLimitV2213.IsUsb(rmt.Fs);
            // Quick Scan skips remote FTP reads so it stays instant.
            if (!deep && isRemote) return new ulong[0];

            long limitBytes = isRemote
                ? Math.Min(FileReadLimitV2213.RemoteLimitBytes(rmt.Fs), MaxSingleImageBytes)
                : Math.Min(FileReadLimitV2213.LocalLimitBytes, MaxSingleImageBytes);
            if (limitBytes <= 0) return new ulong[0];

            int maxImages = isWifi ? 2 : (deep ? 4 : 2);
            var candidates = new List<KeyValuePair<string, int>>();

            if (!isRemote)
            {
                if (string.IsNullOrEmpty(h.Dir) || !Directory.Exists(h.Dir)) return new ulong[0];
                // Check root previews first without walking the whole tree (important for Quick Scan speed).
                foreach (var name in new[] { "preview.png", "preview.jpg", "preview.jpeg", "preview.webp", "Preview.png", "Preview.webp", "thumbnail.png", "thumb.png" })
                {
                    string full = Path.Combine(h.Dir, name);
                    try
                    {
                        var fi = new FileInfo(full);
                        if (fi.Exists && fi.Length > 16 && fi.Length <= limitBytes)
                            candidates.Add(new KeyValuePair<string, int>(name, 1000));
                    }
                    catch { }
                }
                if (deep || candidates.Count == 0)
                {
                    try
                    {
                        IModTreeV221 tree = h.TreeV226 ?? new LocalModTreeV221(h.Dir);
                        foreach (var kv in tree.AllFiles())
                        {
                            if (kv.Value <= 16 || kv.Value > limitBytes) continue;
                            int pri = LocalImagePriority(kv.Key);
                            if (pri > 0 && !candidates.Any(x => x.Key.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)))
                                candidates.Add(new KeyValuePair<string, int>(kv.Key, pri));
                        }
                    }
                    catch { }
                }
            }
            else
            {
                try
                {
                    foreach (var kv in rmt.AllFiles())
                    {
                        if (kv.Value <= 16 || kv.Value > limitBytes) continue;
                        int pri = LocalImagePriority(kv.Key);
                        if (pri > 0) candidates.Add(new KeyValuePair<string, int>(kv.Key, pri));
                    }
                }
                catch { }
            }

            int decoded = 0;
            foreach (var item in candidates.OrderByDescending(x => x.Value))
            {
                if (decoded >= maxImages) break;
                byte[] bytes = null;
                try
                {
                    if (!isRemote)
                    {
                        string full = Path.Combine(h.Dir, item.Key.Replace('/', Path.DirectorySeparatorChar));
                        if (File.Exists(full))
                        {
                            var fi = new FileInfo(full);
                            if (fi.Length > 16 && fi.Length <= limitBytes) bytes = File.ReadAllBytes(full);
                        }
                    }
                    else
                    {
                        int cap = (int)Math.Min(limitBytes, int.MaxValue - 16);
                        bytes = rmt.ReadImage(item.Key, cap);
                    }
                }
                catch { bytes = null; }
                if (bytes == null || bytes.Length < 16) continue;
                using (var bmp = DecodeImageBytes(bytes, item.Key))
                {
                    if (bmp == null) continue;
                    var hs = ComputeLocalHashes(bmp);
                    if (hs.Length > 0)
                    {
                        decoded++;
                        for (int i = 0; i < hs.Length; i++) result.Add(hs[i]);
                    }
                }
            }
            return result.ToArray();
        }

        // ---------------- Candidate GameBanana image fetch + disk cache ----------------

        public static ulong[] GetOrFetchCandidateImageHashes(string url, bool cacheOnly)
        {
            if (string.IsNullOrEmpty(url)) return null;
            lock (MemCache)
            {
                ulong[] mem;
                if (MemCache.TryGetValue(url, out mem)) return mem;
            }
            // Disk cache
            string cp = UrlCachePath(url);
            try
            {
                if (File.Exists(cp))
                {
                    string txt = File.ReadAllText(cp).Trim();
                    var parsed = ParseHexList(txt);
                    lock (MemCache) MemCache[url] = parsed;
                    return parsed;
                }
            }
            catch { }

            if (cacheOnly) return null;

            byte[] bytes = FetchImageBytes(url);
            if (bytes == null || bytes.Length < 16) return null;
            ulong[] hashes = null;
            using (var bmp = DecodeImageBytes(bytes, url))
            {
                if (bmp != null) hashes = BuildCandidateTileHashes(bmp);
            }
            if (hashes == null) hashes = new ulong[0];
            lock (MemCache) { if (MemCache.Count > 2000) MemCache.Clear(); MemCache[url] = hashes; }
            try { if (!StorageJanitorV2218.SkipOptionalCaching) File.WriteAllText(cp, FormatHexList(hashes)); } catch { }
            return hashes;
        }

        static string FormatHexList(ulong[] arr)
        {
            if (arr == null || arr.Length == 0) return "";
            var sb = new StringBuilder(arr.Length * 17);
            for (int i = 0; i < arr.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(arr[i].ToString("x16", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        static ulong[] ParseHexList(string txt)
        {
            if (string.IsNullOrEmpty(txt)) return new ulong[0];
            var list = new List<ulong>();
            foreach (var part in txt.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                ulong v;
                if (ulong.TryParse(part.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) list.Add(v);
            }
            return list.ToArray();
        }

        static byte[] FetchImageBytes(string url)
        {
            if (ImageBytesHookForTest != null) return ImageBytesHookForTest(url);
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = 5000;
                req.ReadWriteTimeout = 6000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    if (s == null) return null;
                    byte[] buf = new byte[16384];
                    int n;
                    long total = 0;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += n;
                        if (total > 4L * 1024 * 1024) return null;   // skip huge full-res PNGs
                        ms.Write(buf, 0, n);
                    }
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        static List<string> CandidateImageUrls(RankedCandidateV2200 c, bool deep)
        {
            var urls = new List<string>();
            Action<string> add = delegate(string u)
            {
                if (!string.IsNullOrWhiteSpace(u) && !urls.Contains(u)) urls.Add(u);
            };
            if (c.Gb != null) add(c.Gb.ThumbnailUrl);
            if (deep && c.Profile != null && c.Profile.PreviewImageUrls != null)
            {
                foreach (var u in c.Profile.PreviewImageUrls)
                {
                    add(u);
                    if (urls.Count >= DeepMaxImagesPerCand) break;
                }
            }
            return urls;
        }

        // v2.2.17: moderate penalty when a candidate has gallery images and EVERY checked image/tile is visually far apart.
        public const int MismatchMinDist = 26;
        public static int ApplyMismatchPenalty(int currentConfidence, int bestDist, int imagesChecked, bool hasStrongProof, out int penalty)
        {
            penalty = 0;
            if (hasStrongProof || imagesChecked < 2 || bestDist < MismatchMinDist || currentConfidence <= 25)
                return currentConfidence;
            int raw = bestDist >= 30 ? 14 : 10;
            int next = Math.Max(20, currentConfidence - raw);
            penalty = currentConfidence - next;
            return next;
        }

        // ---------------- Main integration hook for Quick Scan and Deep Scan ----------------

        public static void BoostCandidates(ScanHintsV2200 h, List<RankedCandidateV2200> ranked, bool deep, CancellationToken ct)
        {
            if (h == null || ranked == null || ranked.Count == 0) return;
            // v2.2.18: do not start image matching after the 60 s Deep Scan ceiling.
            if (deep && !ExtraCheckConsentV2218.AllowExtraNow && DeepFileMatchV2211.ScanStartedUtcV2218 != DateTime.MinValue
                && (DateTime.UtcNow - DeepFileMatchV2211.ScanStartedUtcV2218).TotalSeconds >= DeepFileMatchV2211.MaxScanSeconds) return;
            bool enabled = EnabledOverrideForTest.HasValue ? EnabledOverrideForTest.Value : (ImageBytesHookForTest != null || !Program.SelfTestRunV1422);
            if (!enabled) return;

            // Skip only if top candidate is already a solo 100% CRC32/ID-verified match with no tie.
            if (ranked[0].Confidence >= 100 && SkinCrcVerifyV2217.HasStrongContentProof(ranked[0]) && (ranked.Count < 2 || ranked[1].Confidence < 98)) return;

            ulong[] localHashes = ExtractLocalModHashes(h, deep);
            if (localHashes == null || localHashes.Length == 0) return;

            int maxCands = deep ? DeepMaxCandidates : QuickMaxCandidates;
            int budgetMs = deep ? DeepBudgetMs : QuickBudgetMs;
            // v2.2.18: image matching is inside the 60 s Deep Scan ceiling unless the user allowed extra time.
            if (deep && !ExtraCheckConsentV2218.AllowExtraNow && DeepFileMatchV2211.ScanStartedUtcV2218 != DateTime.MinValue)
            {
                int remainMs = (int)Math.Max(0, (DeepFileMatchV2211.MaxScanSeconds - (DateTime.UtcNow - DeepFileMatchV2211.ScanStartedUtcV2218).TotalSeconds) * 1000);
                if (remainMs < budgetMs) budgetMs = remainMs;
            }
            var sw = Stopwatch.StartNew();

            var top = ranked.Take(maxCands).ToList();
            // Collect unique URLs to fetch (so we can parallelize cleanly).
            var candUrls = new Dictionary<RankedCandidateV2200, List<string>>();
            var uniqueUrls = new List<string>();
            foreach (var c in top)
            {
                var ulist = CandidateImageUrls(c, deep);
                candUrls[c] = ulist;
                foreach (var u in ulist) if (!uniqueUrls.Contains(u)) uniqueUrls.Add(u);
            }
            if (uniqueUrls.Count == 0) return;

            // Fetch / hash candidate images (parallel up to 4 in Deep Scan, sequential/cache-fast in Quick Scan).
            if (deep && uniqueUrls.Count > 1 && ImageBytesHookForTest == null)
            {
                var sem = new SemaphoreSlim(4, 4);
                var tasks = new List<System.Threading.Tasks.Task>();
                foreach (var u0 in uniqueUrls)
                {
                    string u = u0;
                    tasks.Add(System.Threading.Tasks.Task.Factory.StartNew(() =>
                    {
                        if (ct.IsCancellationRequested || sw.ElapsedMilliseconds >= budgetMs) return;
                        bool entered = false;
                        try
                        {
                            sem.Wait(ct);
                            entered = true;
                            if (sw.ElapsedMilliseconds >= budgetMs) return;
                            GetOrFetchCandidateImageHashes(u, false);
                        }
                        catch { }
                        finally { if (entered) try { sem.Release(); } catch { } }
                    }));
                }
                try
                {
                    int rem = Math.Max(200, budgetMs - (int)sw.ElapsedMilliseconds);
                    System.Threading.Tasks.Task.WaitAll(tasks.ToArray(), rem);
                }
                catch { }
            }
            else
            {
                foreach (var u in uniqueUrls)
                {
                    if (ct.IsCancellationRequested) break;
                    bool cacheOnly = sw.ElapsedMilliseconds >= budgetMs;
                    GetOrFetchCandidateImageHashes(u, cacheOnly);
                }
            }

            // Score each candidate against its best matching image tile.
            foreach (var c in top)
            {
                int bestDist = 64;
                int checkedImgs = 0;
                foreach (var u in candUrls[c])
                {
                    ulong[] ch = GetOrFetchCandidateImageHashes(u, true);
                    if (ch == null || ch.Length == 0) continue;
                    checkedImgs++;
                    int d = BestHammingDistance(localHashes, ch);
                    if (d < bestDist) { bestDist = d; if (bestDist == 0) break; }
                }
                int raw = RawBoostForDistance(bestDist);
                if (raw <= 0)
                {
                    int pen;
                    int lowered = ApplyMismatchPenalty(c.Confidence, bestDist, checkedImgs, SkinCrcVerifyV2217.HasStrongContentProof(c), out pen);
                    if (pen > 0)
                    {
                        c.Confidence = lowered;
                        c.Order -= pen;
                        if (!c.Hints.Any(x => x.IndexOf("visual mismatch", StringComparison.OrdinalIgnoreCase) >= 0))
                            c.Hints.Add("visual mismatch ✗");
                        if (c.Gb != null)
                        {
                            c.Gb.Score = c.Confidence / 100.0;
                            c.Gb.Confidence = c.Confidence >= 85 ? "high" : c.Confidence >= 60 ? "medium" : "low";
                            c.Gb.HintsV2200 = c.HintText;
                        }
                    }
                    continue;
                }

                int applied;
                int newConf = ApplyCappedBoost(c.Confidence, bestDist, out applied);
                double sim = 1.0 - (double)bestDist / 64.0;
                int pct = (int)Math.Round(sim * 100.0);
                string badge = bestDist <= StrongMaxDist
                    ? "image match (" + pct + "%) ✓"
                    : "image match (" + pct + "%)";
                if (!c.Hints.Any(x => x.StartsWith("image match", StringComparison.OrdinalIgnoreCase)))
                    c.Hints.Add(badge);

                if (newConf > c.Confidence) c.Confidence = newConf;
                c.Order += applied + sim * 1.5;   // also breaks ties cleanly
                if (c.Gb != null)
                {
                    c.Gb.Score = c.Confidence / 100.0;
                    c.Gb.Confidence = c.Confidence >= 85 ? "high" : c.Confidence >= 60 ? "medium" : "low";
                    c.Gb.HintsV2200 = c.HintText;
                }
            }
        }
    }
}
