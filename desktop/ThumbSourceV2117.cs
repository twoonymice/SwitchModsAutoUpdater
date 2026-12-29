// v2.1.17 (Eric): Better thumbnail source discovery, in-mod largest valid image picker,
// and full-resolution image viewer (main mod list Gallery, Mod Details, Sounds Mod Manager).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class ModSourceDiscoveryV2117
    {
        // Mockable HTTP hook for CI self-tests (URL -> JSON body). Never hits network when set.
        public static Func<string, string> SearchHttpHookForTestV2117;
        public static int SearchHttpCallsForTestV2117;

        static readonly object gate = new object();
        static readonly Dictionary<string, string> memCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static bool diskLoaded = false;

        static readonly Regex GbUrlRx = new Regex(
            @"https?://(?:www\.)?gamebanana\.com/(?:mods|skins|sounds)/(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex TomlFieldRx = new Regex(
            @"^\s*([a-zA-Z0-9_]+)\s*=\s*""([^""]*)""",
            RegexOptions.Multiline | RegexOptions.Compiled);
        static readonly Regex TrailingVerRx = new Regex(
            @"(?:\s+v?\d+(?:\.\d+)+|\s*\[\s*final\s*\]|\s*\(\s*final\s*\)|\s+final)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static void ClearCacheForTest()
        {
            lock (gate) { memCache.Clear(); diskLoaded = true; }
            SearchHttpCallsForTestV2117 = 0;
        }

        static string CacheFilePath()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "gb_search_cache_v2117.txt");
            }
            catch { return ""; }
        }

        static void EnsureDiskLoaded()
        {
            if (diskLoaded || Program.SelfTestRunV1422) return;
            diskLoaded = true;
            try
            {
                string p = CacheFilePath();
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) return;
                foreach (string line in File.ReadAllLines(p))
                {
                    int tab = line.IndexOf('\t');
                    if (tab <= 0) continue;
                    string k = line.Substring(0, tab);
                    string v = line.Substring(tab + 1);
                    if (!memCache.ContainsKey(k)) memCache[k] = v;
                }
            }
            catch { }
        }

        static void PersistCacheEntry(string key, string val)
        {
            if (Program.SelfTestRunV1422) return;
            try
            {
                string p = CacheFilePath();
                if (string.IsNullOrEmpty(p)) return;
                File.AppendAllText(p, key.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ') + "\t" + (val ?? "") + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        // Reads info.toml and small text/json/ini/md files in the mod folder to extract any GameBanana URL, display_name, and authors.
        public static string DiscoverLocalSourceUrl(string modDir, out string displayName, out string author)
        {
            displayName = "";
            author = "";
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
            try
            {
                string tomlPath = Path.Combine(modDir, "info.toml");
                if (File.Exists(tomlPath))
                {
                    string txt = File.ReadAllText(tomlPath);
                    var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Match m in TomlFieldRx.Matches(txt))
                    {
                        string k = m.Groups[1].Value.Trim();
                        string v = m.Groups[2].Value.Trim();
                        if (!fields.ContainsKey(k)) fields[k] = v;
                    }
                    string vTmp;
                    if (fields.TryGetValue("display_name", out vTmp) && vTmp.Length > 0) displayName = vTmp;
                    if (fields.TryGetValue("authors", out vTmp) && vTmp.Length > 0) author = vTmp;
                    else if (fields.TryGetValue("author", out vTmp) && vTmp.Length > 0) author = vTmp;

                    foreach (string urlKey in new[] { "url", "source", "gamebanana", "homepage", "website" })
                    {
                        if (fields.TryGetValue(urlKey, out vTmp) && !string.IsNullOrEmpty(vTmp))
                        {
                            var gm = GbUrlRx.Match(vTmp);
                            if (gm.Success) return "https://gamebanana.com/mods/" + gm.Groups[1].Value;
                        }
                    }
                    if (fields.TryGetValue("id", out vTmp) && Regex.IsMatch(vTmp, @"^\d{4,9}$"))
                        return "https://gamebanana.com/mods/" + vTmp;

                    var anyGb = GbUrlRx.Match(txt);
                    if (anyGb.Success) return "https://gamebanana.com/mods/" + anyGb.Groups[1].Value;
                }
            }
            catch { }

            // Scan small text/meta files in root and immediate subfolders for a GameBanana URL.
            try
            {
                var candidates = new List<string>();
                candidates.AddRange(Directory.GetFiles(modDir));
                foreach (string sub in Directory.GetDirectories(modDir).Take(8))
                {
                    try { candidates.AddRange(Directory.GetFiles(sub).Take(12)); } catch { }
                }
                foreach (string f in candidates)
                {
                    string ext = (Path.GetExtension(f) ?? "").ToLowerInvariant();
                    if (ext != ".txt" && ext != ".md" && ext != ".json" && ext != ".ini" && ext != ".url" && ext != ".toml") continue;
                    if (string.Equals(Path.GetFileName(f), "info.toml", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        var fi = new FileInfo(f);
                        if (fi.Length <= 0 || fi.Length > 65536) continue;
                        string body = File.ReadAllText(f);
                        var m = GbUrlRx.Match(body);
                        if (m.Success) return "https://gamebanana.com/mods/" + m.Groups[1].Value;
                    }
                    catch { }
                }
            }
            catch { }
            return "";
        }

        public static string NormalizeExactRaw(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Regex.Replace(s.Trim().ToLowerInvariant(), @"\s+", " ");
        }

        public static string NormalizeStripVersion(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = TrailingVerRx.Replace(s.Trim(), "").Trim();
            t = Regex.Replace(t.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
            return t;
        }

        public static string NormalizeStripParens(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = Regex.Replace(s.ToLowerInvariant(), @"\[[^\]]*\]|\([^\)]*\)", " ");
            t = TrailingVerRx.Replace(t, "");
            return Regex.Replace(t, @"[^a-z0-9]+", " ").Trim();
        }

        // High-confidence SSBU (6498) GameBanana search with exact-raw priority, trailing-version tolerance,
        // and optional author confirmation. Returns ModId string or "".
        public static string SearchSsbuModId(string queryTitle, string expectedAuthor)
        {
            string q = (queryTitle ?? "").Trim();
            if (q.Length < 3) return "";
            string cacheKey = q.ToLowerInvariant() + "|" + (expectedAuthor ?? "").Trim().ToLowerInvariant();
            lock (gate)
            {
                EnsureDiskLoaded();
                string cached;
                if (memCache.TryGetValue(cacheKey, out cached)) return cached;
            }

            if (SearchHttpHookForTestV2117 == null && !ThumbFallbackV217.NetworkAllowed) return "";

            string foundId = "";
            try
            {
                string url = "https://gamebanana.com/apiv11/Util/Search/Results?_sModelName=Mod&_idGameRow=" + GameBananaClient.SsbuGameId +
                             "&_sSearchString=" + Uri.EscapeDataString(q) + "&_nPerpage=15";
                string json = "";
                if (SearchHttpHookForTestV2117 != null)
                {
                    SearchHttpCallsForTestV2117++;
                    json = SearchHttpHookForTestV2117(url) ?? "";
                }
                else
                {
                    SearchHttpCallsForTestV2117++;
                    json = GameBananaClient.HttpGetForSearchV2117(url);
                }
                foundId = MatchBestSsbuRecord(json, q, expectedAuthor);
            }
            catch { foundId = ""; }

            lock (gate)
            {
                memCache[cacheKey] = foundId ?? "";
                PersistCacheEntry(cacheKey, foundId ?? "");
            }
            return foundId ?? "";
        }

        public static string MatchBestSsbuRecord(string json, string targetTitle, string expectedAuthor)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(targetTitle)) return "";
            string rawTarget = NormalizeExactRaw(targetTitle);
            string verTarget = NormalizeStripVersion(targetTitle);
            string parenTarget = NormalizeStripParens(targetTitle);
            string normAuthor = NormalizeExactRaw(expectedAuthor);
            if (verTarget.Length < 4 && rawTarget.Length < 4) return "";

            string arr = GameBananaClient.ExtractJsonArrayForV2117(json, "_aRecords");
            var objs = GameBananaClient.SplitTopLevelObjectsForV2117(arr);
            string bestId = "";
            int bestScore = 0;

            foreach (string obj in objs)
            {
                string model = GameBananaClient.JsonStrForV2117(obj, "_sModelName");
                if (!string.IsNullOrEmpty(model) && !string.Equals(model, "Mod", StringComparison.OrdinalIgnoreCase)) continue;
                string recName = GameBananaClient.JsonStrForV2117(obj, "_sName");
                long idRow = GameBananaClient.JsonLongForV2117(obj, "_idRow");
                if (idRow <= 0 || string.IsNullOrEmpty(recName)) continue;

                string recAuthor = "";
                int subIdx = obj.IndexOf("\"_aSubmitter\"", StringComparison.Ordinal);
                if (subIdx >= 0) recAuthor = NormalizeExactRaw(GameBananaClient.JsonStrForV2117(obj.Substring(subIdx), "_sName"));
                bool authorMatch = normAuthor.Length >= 2 && recAuthor.Length >= 2 &&
                                   (recAuthor == normAuthor || recAuthor.Contains(normAuthor) || normAuthor.Contains(recAuthor));

                string rawRec = NormalizeExactRaw(recName);
                string verRec = NormalizeStripVersion(recName);
                string parenRec = NormalizeStripParens(recName);

                int score = 0;
                // Tier 1: exact raw lowercase match (preserves "(Omega Mode)" vs "(Alpha Mode)").
                if (rawRec == rawTarget) score = 100 + (authorMatch ? 20 : 0);
                // Tier 2: exact match after stripping trailing version / [Final] (e.g. "Dark Final Destination v0.91").
                else if (verTarget.Length >= 4 && verRec == verTarget) score = 80 + (authorMatch ? 20 : 0);
                // Tier 3: paren-stripped match ONLY when author matches OR target had no parens and record has trailing tag.
                else if (parenTarget.Length >= 5 && parenRec == parenTarget && authorMatch) score = 70;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = idRow.ToString();
                }
            }
            return bestId;
        }

        // Full source resolution pipeline for a mod folder: local URL/ID -> display_name search -> folder name search.
        public static string ResolveSourceUrlForMod(string modDir, string modName)
        {
            string disp, author;
            string localUrl = DiscoverLocalSourceUrl(modDir, out disp, out author);
            if (!string.IsNullOrEmpty(localUrl)) return localUrl;

            var queries = new List<string>();
            if (!string.IsNullOrEmpty(disp)) queries.Add(disp);
            string folder = !string.IsNullOrEmpty(modName) ? modName.Trim() : (!string.IsNullOrEmpty(modDir) ? Path.GetFileName(modDir.TrimEnd('\\', '/')) : "");
            if (!string.IsNullOrEmpty(folder) && !queries.Any(x => string.Equals(x, folder, StringComparison.OrdinalIgnoreCase)))
                queries.Add(folder);

            foreach (string q in queries)
            {
                string id = SearchSsbuModId(q, author);
                if (!string.IsNullOrEmpty(id)) return "https://gamebanana.com/mods/" + id;
            }
            return "";
        }
    }

    // Scans a mod folder for the highest-resolution valid non-near-black local image (raster previews anywhere + UI BNTX).
    public static class ModImagePickerV2117
    {
        sealed class Candidate
        {
            public string Path;
            public bool IsBntx;
            public int Priority;
            public long FileSize;
        }

        static bool IsRasterExt(string ext)
        {
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif" || ext == ".webp";
        }

        static int BntxPriority(string relLower)
        {
            // Prefer larger stage banners/previews (stage_4/3/2) over tiny stage_1/stage_0 icons.
            if (relLower.Contains("stage_4")) return 95;
            if (relLower.Contains("stage_3")) return 90;
            if (relLower.Contains("stage_2")) return 85;
            if (relLower.Contains("stage_0")) return 55;
            if (relLower.Contains("stage_1")) return 50;
            // Fighter portraits: chara_3 (full portrait), chara_4 (results), chara_6 (VS), chara_1 (CSS), chara_0 (icon).
            if (relLower.Contains("chara_3")) return 92;
            if (relLower.Contains("chara_4")) return 88;
            if (relLower.Contains("chara_6")) return 84;
            if (relLower.Contains("chara_1")) return 75;
            if (relLower.Contains("chara_0")) return 60;
            if (relLower.Contains("chara_2")) return 20;   // tiny stock icon
            return 40;
        }

        static void CollectCandidates(string root, string dir, int depth, List<Candidate> list, ref int visited)
        {
            if (depth > 6 || visited > 600) return;
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    visited++;
                    if (visited > 600) return;
                    string ext = (Path.GetExtension(f) ?? "").ToLowerInvariant();
                    string name = (Path.GetFileName(f) ?? "").ToLowerInvariant();
                    string rel = f.Length > root.Length ? f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/').ToLowerInvariant() : name;

                    if (IsRasterExt(ext))
                    {
                        long len = 0; try { len = new FileInfo(f).Length; } catch { }
                        if (len < 128) continue;
                        int prio = 70;
                        if (name.StartsWith("preview.", StringComparison.Ordinal) || name.StartsWith("thumb.", StringComparison.Ordinal) || name.StartsWith("cover.", StringComparison.Ordinal))
                            prio = depth == 0 ? 120 : 110;
                        else if (name.Contains("preview") || name.Contains("screenshot") || name.Contains("banner"))
                            prio = 100;
                        list.Add(new Candidate { Path = f, IsBntx = false, Priority = prio, FileSize = len });
                    }
                    else if (ext == ".bntx" && (rel.StartsWith("ui/", StringComparison.Ordinal) || rel.Contains("/ui/")))
                    {
                        long len = 0; try { len = new FileInfo(f).Length; } catch { }
                        if (len < 1024) continue;
                        list.Add(new Candidate { Path = f, IsBntx = true, Priority = BntxPriority(rel), FileSize = len });
                    }
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    string sn = (Path.GetFileName(sub) ?? "").ToLowerInvariant();
                    if (sn == ".git" || sn == "sound" || sn == "stream;" || sn == "motion") continue;
                    CollectCandidates(root, sub, depth + 1, list, ref visited);
                }
            }
            catch { }
        }

        public static BitmapSource PickBestLocalImage(string modDir, bool fullRes, out string sourcePath)
        {
            sourcePath = "";
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return null;
            // v2.2.1 (Eric): modpacks show their own title-screen picture or the Modpack placeholder, never one fighter render.
            if (ModpackThumbV221.IsModpackDir(modDir, Path.GetFileName(modDir.TrimEnd('\\', '/'))))
                return ModpackThumbV221.PickLocal(modDir, Path.GetFileName(modDir.TrimEnd('\\', '/')), fullRes, out sourcePath);
            var cands = new List<Candidate>();
            int visited = 0;
            CollectCandidates(modDir, modDir, 0, cands, ref visited);
            if (cands.Count == 0) return null;

            // Sort by Priority desc, then FileSize desc, and inspect top candidates to pick the largest valid non-near-black image.
            cands.Sort((a, b) =>
            {
                int pc = b.Priority.CompareTo(a.Priority);
                if (pc != 0) return pc;
                return b.FileSize.CompareTo(a.FileSize);
            });

            // v2.2.0 (Eric): fighter skins use a fixed portrait order instead of the largest downscaled area.
            if (cands.Any(c => { int k = CharaRankV2200(c.Path); return k >= 0 && k <= 4; }) && !cands.Any(c => c.IsBntx && Path.GetFileName(c.Path).StartsWith("stage_", StringComparison.OrdinalIgnoreCase)))
            {
                var ordered = cands.Where(c => !c.IsBntx && c.Priority >= 100).Concat(cands.Where(c => CharaRankV2200(c.Path) >= 0).OrderBy(c => CharaRankV2200(c.Path)).ThenBy(c => Path.GetFileName(c.Path), StringComparer.OrdinalIgnoreCase));
                int tried = 0;
                foreach (var c in ordered)
                {
                    if (++tried > 12) break;
                    BitmapSource bmp = null;
                    try { bmp = c.IsBntx ? (fullRes ? StageFullViewV171.DecodeBntxFull(c.Path) : DecodeBntxThumb(c.Path)) : (fullRes ? ImageLightbox.DecodeFull(File.ReadAllBytes(c.Path)) : DecodeCardRaster(File.ReadAllBytes(c.Path))); } catch { }
                    if (bmp == null || bmp.PixelWidth < 16 || bmp.PixelHeight < 16) continue;
                    if (c.IsBntx ? IsBlankRenderV2200(bmp) : ThumbFallbackV217.IsMostlyDarkV2115(bmp)) continue;
                    sourcePath = c.Path;
                    return bmp;
                }
            }

            BitmapSource bestBmp = null;
            string bestPath = "";
            long bestScore = -1;
            int tested = 0;

            foreach (var c in cands)
            {
                if (tested >= 10) break;
                tested++;
                BitmapSource bmp = null;
                try
                {
                    if (c.IsBntx)
                    {
                        bmp = fullRes ? StageFullViewV171.DecodeBntxFull(c.Path) : DecodeBntxThumb(c.Path);
                    }
                    else
                    {
                        byte[] bytes = File.ReadAllBytes(c.Path);
                        bmp = fullRes ? ImageLightbox.DecodeFull(bytes) : DecodeCardRaster(bytes);
                    }
                }
                catch { bmp = null; }

                if (bmp == null || bmp.PixelWidth < 16 || bmp.PixelHeight < 16) continue;
                if (ThumbFallbackV217.IsMostlyDarkV2115(bmp)) continue;

                long area = (long)bmp.PixelWidth * bmp.PixelHeight;
                // Prefer raster previews over BNTX unless BNTX is dramatically larger; within same kind, prefer largest pixel area.
                long score = area + (c.Priority >= 110 ? 500000L : 0L);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestBmp = bmp;
                    bestPath = c.Path;
                }
                // Fast exit if we already found a crisp >= 480p named preview.
                if (c.Priority >= 110 && area >= StageFullViewV171.Density480pPixels) break;
            }

            sourcePath = bestPath;
            return bestBmp;
        }

        // chara_3 is the full-body render; chara_1 (CSS bust), chara_0, chara_4 follow; chara_6 (face close-up) and chara_2 come last.
        public static int CharaRankV2200(string path)
        {
            string n = (Path.GetFileName(path ?? "") ?? "").ToLowerInvariant();
            if (!n.EndsWith(".bntx") || n.Length < 9 || !n.StartsWith("chara_") || n[7] != '_') return -1;
            switch (n[6])
            {
                case '3': return 0;
                case '1': return 1;
                case '0': return 2;
                case '4': return 3;
                case '6': return 4;
                case '2': return 6;
                default: return 5;
            }
        }

        // Renders sit on a transparent canvas, so only the visible pixels say whether the picture is blank.
        public static bool IsBlankRenderV2200(BitmapSource bmp)
        {
            try
            {
                BitmapSource src = bmp.Format == PixelFormats.Bgra32 ? bmp : new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                int w = src.PixelWidth, h = src.PixelHeight;
                var px = new byte[w * h * 4];
                src.CopyPixels(px, w * 4, 0);
                int seen = 0, dark = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i + 3] < 64) continue;
                    seen++;
                    if (px[i] < 24 && px[i + 1] < 24 && px[i + 2] < 24) dark++;
                }
                return seen < w * h * 0.01 || dark > seen * 0.9;
            }
            catch { return false; }
        }

        static BitmapSource DecodeCardRaster(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                var bi = new BitmapImage();
                using (var ms = new MemoryStream(bytes))
                {
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    bi.DecodePixelWidth = 320;
                    bi.StreamSource = ms;
                    bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        static BitmapSource DecodeBntxThumb(string path)
        {
            try
            {
                var full = StageFullViewV171.DecodeBntxFull(path);
                if (full == null) return null;
                if (full.PixelWidth <= 320) return full;
                double scale = 320.0 / full.PixelWidth;
                var tb = new TransformedBitmap(full, new ScaleTransform(scale, scale));
                tb.Freeze();
                return tb;
            }
            catch { return null; }
        }
    }

    // Tracks full-resolution source metadata on thumbnail Borders so clicking to enlarge ALWAYS loads full resolution.
    public static class FullResViewerV2117
    {
        public static readonly DependencyProperty ModDirProp = DependencyProperty.RegisterAttached(
            "ModDirV2117", typeof(string), typeof(FullResViewerV2117), new PropertyMetadata(""));
        public static readonly DependencyProperty StageFolderProp = DependencyProperty.RegisterAttached(
            "StageFolderV2117", typeof(string), typeof(FullResViewerV2117), new PropertyMetadata(""));
        public static readonly DependencyProperty SourceUrlProp = DependencyProperty.RegisterAttached(
            "SourceUrlV2117", typeof(string), typeof(FullResViewerV2117), new PropertyMetadata(""));

        public static void TagThumb(Border thumb, string modDir, string stageFolder, string sourceUrl)
        {
            if (thumb == null) return;
            try
            {
                if (!string.IsNullOrEmpty(modDir)) thumb.SetValue(ModDirProp, modDir);
                if (!string.IsNullOrEmpty(stageFolder)) thumb.SetValue(StageFolderProp, stageFolder);
                if (!string.IsNullOrEmpty(sourceUrl)) thumb.SetValue(SourceUrlProp, sourceUrl);
            }
            catch { }
        }

        public static string GetModDir(Border thumb) { return thumb == null ? "" : (thumb.GetValue(ModDirProp) as string ?? ""); }
        public static string GetStageFolder(Border thumb) { return thumb == null ? "" : (thumb.GetValue(StageFolderProp) as string ?? ""); }
        public static string GetSourceUrl(Border thumb) { return thumb == null ? "" : (thumb.GetValue(SourceUrlProp) as string ?? ""); }

        // Resolves the highest-resolution local image available for the full-screen lightbox.
        public static BitmapSource ResolveBestFullResLocal(string modDir, string stageFolder, ImageSource fallback, out string sourceLabel)
        {
            sourceLabel = "";
            BitmapSource best = fallback as BitmapSource;
            long bestPx = best != null ? (long)best.PixelWidth * best.PixelHeight : 0;

            if (!string.IsNullOrEmpty(modDir) && Directory.Exists(modDir))
            {
                string localPath;
                var localFull = ModImagePickerV2117.PickBestLocalImage(modDir, true, out localPath);
                if (localFull != null)
                {
                    long px = (long)localFull.PixelWidth * localFull.PixelHeight;
                    if (px > bestPx)
                    {
                        best = localFull;
                        bestPx = px;
                        sourceLabel = localPath;
                    }
                }
                if (string.IsNullOrEmpty(stageFolder))
                {
                    // v2.1.18: only use a stage fallback when the mod has a single stage; never the first folder of a multi-stage pack.
                    stageFolder = ThumbFallbackV217.MainListStageIdV2116(modDir);
                }
            }

            if (!string.IsNullOrEmpty(stageFolder))
            {
                var stageFull = ThumbFallbackV217.OfficialStageImageFullV2117(stageFolder);
                if (stageFull != null)
                {
                    long px = (long)stageFull.PixelWidth * stageFull.PixelHeight;
                    if (px > bestPx && string.IsNullOrEmpty(sourceLabel))
                    {
                        best = stageFull;
                        bestPx = px;
                        sourceLabel = "vanilla:" + stageFolder;
                    }
                }
            }
            return best;
        }
    }
}
