// v2.1.7 (Eric): no more blank Smash Ball placeholders in Stage Mod Manager / Smash Music Tracks.
// - Single-stage and results-screen mods with no local stage .bntx and no preview image: use the main Smash Mods gallery
//   disk cache, then asynchronously fetch the linked source / info.toml / GameBanana-mapping preview, then a
//   high-confidence GameBanana search by mod name (same sources the main gallery uses), and cache the result.
// - Stages inside a multi-stage pack with no custom .bntx of their own: never borrow another stage's picture or the pack
//   cover; instead use the same stage's own picture from another installed mod, then the official SSBU stage image
//   (SmashWiki, cached under %LOCALAPPDATA%), marked with a subtle "Base Stage" badge. Offline -> styled stage card.
// - Music mods: local preview -> gallery cache -> async linked-source / GameBanana fetch -> styled music card.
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
    public static partial class ThumbFallbackV217
    {
        public static Func<string, string> SearchHookForTest;      // mod name -> source URL
        public static Func<string, byte[]> BaseStageHookForTest;   // stage codename -> image bytes
        public static int SearchesForTest, BaseFetchesForTest;

        static readonly object gate = new object();
        static readonly Dictionary<string, string> searchCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, BitmapSource> baseMem = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        public static bool NetworkAllowed
        {
            get { return !Program.SelfTestRunV1422 && !StageFullViewV171.DisableNetworkForTest; }
        }

        public static void ClearForTest() { lock (gate) { searchCache.Clear(); baseMem.Clear(); } }

        // ---------- mod source preview (single-stage / results-screen / music) ----------
        public static string SearchSourceUrl(string modName)
        {
            string name = (modName ?? "").Trim();
            if (name.Length < 3) return "";
            lock (gate) { string c; if (searchCache.TryGetValue(name, out c)) return c; }
            string url = "";
            try
            {
                Interlocked.Increment(ref SearchesForTest);
                if (SearchHookForTest != null) url = SearchHookForTest(name) ?? "";
                else if (NetworkAllowed)
                {
                    string id = GameBananaClient.TryHighConfidenceSearchSsbu(name);
                    if (!string.IsNullOrEmpty(id)) url = "https://gamebanana.com/mods/" + id;
                }
            }
            catch { url = ""; }
            lock (gate) searchCache[name] = url;
            return url;
        }

        public static StageThumbV190 ResolveModPreview(string modDir, string modName, string knownUrl)
        {
            try
            {
                string cp, ck;
                if (ModThumbnailsV161.TryGetCachedThumbV17129(modDir, modName, "", out cp, out ck) && !string.IsNullOrEmpty(cp))
                {
                    var bmp0 = ModThumbnailsV161.LoadNoLock(cp);
                    if (bmp0 != null) return new StageThumbV190 { Image = bmp0, SourcePath = cp, Label = "Cached mod thumbnail" };
                }
                string url = StageThumbnailsV190.SourceUrlFor(modDir, modName, knownUrl);
                if (url.Length == 0) url = SearchSourceUrl(modName);
                if (url.Length == 0) return null;
                var cachedBmp = ModThumbnailsV161.LoadCachedOnlineThumbV189(url);
                if (cachedBmp != null) return new StageThumbV190 { Image = cachedBmp, SourceUrl = url, Label = ThumbSourceLabelV188.FromOnlineArtwork(url) };
                return StageThumbnailsV190.ResolveOnline(url);
            }
            catch { return null; }
        }

        // ---------- base stage (multi-stage pack slot without its own picture) ----------
        public static StageThumbV190 ResolveBaseStage(string modDir, string stageFolder)
        {
            try
            {
                var wiki = VanillaStageV217(stageFolder);
                if (wiki != null) return wiki;
                var other = FromOtherInstalledMod(modDir, stageFolder);
                if (other != null) { other.Label = "Base Stage"; return other; }
            }
            catch { }
            return null;
        }

        static StageThumbV190 FromOtherInstalledMod(string modDir, string stageFolder)
        {
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return null;
            string parent = Path.GetDirectoryName(modDir.TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(parent)) return null;
            string ult = Path.GetDirectoryName(parent);
            var roots = new List<string> { parent };
            if (!string.IsNullOrEmpty(ult))
            {
                foreach (string sib in new[] { "mods", "disabled_mods" })
                {
                    string d = Path.Combine(ult, sib);
                    if (!roots.Contains(d, StringComparer.OrdinalIgnoreCase) && Directory.Exists(d)) roots.Add(d);
                }
            }
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string other in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.Equals(other.TrimEnd('\\', '/'), modDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) continue;
                    var t = StageThumbnailsV190.ResolveScopedOnlyV217(other, stageFolder);
                    if (t != null) return t;
                }
            }
            return null;
        }

        static string BaseDir()
        {
            string dir = Path.Combine(BntxDecoderV166.GetThumbCacheDir(), "base_stage_v217");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        static string SafeName(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (s ?? "").ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
            return sb.ToString();
        }

        public static string WikiFileTitle(string stageFolder)
        {
            var titles = WikiFileTitlesV2110(stageFolder);
            return titles.Count > 0 ? titles[0] : "";
        }

        // v2.1.10 (Eric): vanilla stage renders for codenames the stage catalog does not name
        // (resultstage, punchoutsb, poke_kalos, yoshi_yoster, ...) and SmashWiki files stored as .jpg.
        public static List<string> WikiFileTitlesV2110(string stageFolder)
        {
            var titles = new List<string>();
            string id = "";
            try { id = StageThumbnailsV190.NormalizeId(stageFolder ?? ""); } catch { id = (stageFolder ?? "").Trim().ToLowerInvariant(); }
            // v2.1.15 (Eric): resultstage no longer uses File:UltimateResults.jpg (a Palutena-vs-Isabelle victory screenshot
            // that repeated on every results-stage mod). Results stages use a neutral rendered Results Stage card instead.
            if (id.StartsWith("resultstage", StringComparison.Ordinal)) return titles;
            if (id == "training" || id == "shamfight") { titles.Add("File:Training stage.jpg"); return titles; }   // v2.1.15: SSBU-Training.png/.jpg do not exist on SmashWiki
            // v2.1.15: explicit vanilla titles for codenames missing from the stage catalog (Ice Blue Yoshi's Island, SmashWaveV2 fox_lylatcruise).
            string aliasV2115 = VanillaDisplayAliasV2110(id);
            if (aliasV2115.Length > 0)
            {
                titles.Add("File:SSBU-" + aliasV2115 + ".png");
                titles.Add("File:SSBU-" + aliasV2115 + ".jpg");
                return titles;
            }
            string disp = "";
            try { disp = StageModManagerV160.Lookup(stageFolder).DisplayName ?? ""; } catch { }
            if (disp.Length == 0 || string.Equals(disp, stageFolder, StringComparison.OrdinalIgnoreCase))
                disp = VanillaDisplayAliasV2110(id);
            if (disp.Length == 0) return titles;
            titles.Add("File:SSBU-" + disp + ".png");
            titles.Add("File:SSBU-" + disp + ".jpg");
            return titles;
        }

        static string VanillaDisplayAliasV2110(string id)
        {
            switch (id ?? "")
            {
                case "punchoutsb": return "Boxing Ring";
                case "poke_kalos": case "pokekalos": return "Kalos Pokémon League";
                // v2.1.15: NormalizeId strips underscores, so match the normalized ids too.
                case "yoshi_yoster": case "yoshiyoster": return "Yoshi's Island (SSBM)";
                case "fox_lylatcruise": case "foxlylatcruise": return "Lylat Cruise";
                case "75m": return "75m";
                default: return "";
            }
        }

        static BitmapSource OfficialStageImage(string stageFolder)
        {
            string id = StageThumbnailsV190.NormalizeId(stageFolder ?? "");
            if (id.Length == 0) return null;
            lock (gate) { BitmapSource m; if (baseMem.TryGetValue(id, out m)) return m; }
            BitmapSource bmp = null;
            // v2.1.15: results stages always get the neutral rendered card (never the cached Palutena victory screenshot).
            if (id.StartsWith("resultstage", StringComparison.Ordinal))
            {
                bmp = NeutralResultsCardV2115();
                if (bmp != null) ThumbSourceLabelV188.Set(bmp, "Base Stage");
                lock (gate) baseMem[id] = bmp;
                return bmp;
            }
            string disk = Path.Combine(BaseDir(), SafeName(id) + "_v2117.png");
            try { if (File.Exists(disk)) bmp = ImageLightbox.DecodeFull(File.ReadAllBytes(disk)) ?? ModThumbnailsV161.LoadNoLock(disk); } catch { }
            if (bmp == null)
            {
                byte[] bytes = null;
                try
                {
                    if (BaseStageHookForTest != null) { Interlocked.Increment(ref BaseFetchesForTest); bytes = BaseStageHookForTest(stageFolder); }
                    else if (NetworkAllowed)
                    {
                        Interlocked.Increment(ref BaseFetchesForTest);
                        foreach (string title in WikiFileTitlesV2110(stageFolder))
                        {
                            string api = "https://www.ssbwiki.com/api.php?action=query&titles=" + Uri.EscapeDataString(title) + "&prop=imageinfo&iiprop=url&format=json";
                            byte[] jb = AvatarThumbFallbackV186.GetBytes(api);
                            string img = jb != null ? ImageUrlFromApi(System.Text.Encoding.UTF8.GetString(jb)) : "";
                            if (img.Length > 0) bytes = AvatarThumbFallbackV186.GetBytes(img);
                            if (bytes != null && bytes.Length > 0) break;
                        }
                        // v2.1.15: direct SmashWiki image URLs (verified live) if the API lookup failed.
                        if (bytes == null || bytes.Length == 0)
                        {
                            string direct = DirectWikiImageV2115(id);
                            if (direct.Length > 0) bytes = AvatarThumbFallbackV186.GetBytes(direct);
                        }
                    }
                }
                catch { bytes = null; }
                if (bytes != null && bytes.Length > 0) bmp = ImageLightbox.DecodeFull(bytes) ?? GbThumbnails.Decode(bytes);
                if (bmp != null)
                {
                    try
                    {
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(bmp));
                        using (var fs = File.Create(disk)) enc.Save(fs);
                    }
                    catch { }
                }
            }
            if (bmp != null) ThumbSourceLabelV188.Set(bmp, "Base Stage");
            lock (gate) baseMem[id] = bmp;
            return bmp;
        }

        public static string ImageUrlFromApi(string json)
        {
            try
            {
                var m = Regex.Match(json ?? "", "\"url\"\\s*:\\s*\"(https:[^\"]+)\"");
                if (m.Success) return m.Groups[1].Value.Replace("\\/", "/");
            }
            catch { }
            return "";
        }

        // v2.1.17: returns the full-resolution official base stage image for the enlarged viewer.
        public static BitmapSource OfficialStageImageFullV2117(string stageFolder)
        {
            try { return OfficialStageImage(stageFolder); } catch { return null; }
        }

        public static StageThumbV190 VanillaStageV217(string stageFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(stageFolder)) return null;
                var bmp = OfficialStageImage(stageFolder);
                if (bmp == null) return null;
                return new StageThumbV190 { Image = bmp, SourcePath = "vanilla:" + stageFolder, Label = "Base Stage" };
            }
            catch { return null; }
        }

        // Stage UI .bntx shipped inside the same mod folder (music mods bundled with a stage mod).
        public static StageThumbV190 StageBntxInModV217(string modDir, string preferStage)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return null;
                var stages = new List<string>();
                string sd = Path.Combine(modDir, "stage");
                if (Directory.Exists(sd)) stages.AddRange(Directory.GetDirectories(sd).Select(Path.GetFileName));
                if (!string.IsNullOrEmpty(preferStage)) stages.Insert(0, preferStage);
                foreach (string st in stages.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var t = StageThumbnailsV190.ResolveScopedOnlyV217(modDir, st);
                    if (t != null) return t;
                }
            }
            catch { }
            return null;
        }

        public static string StageForTrackV217(BgmTrackV1514 t)
        {
            try
            {
                if (t != null && !string.IsNullOrEmpty(t.ModPath))
                {
                    string sd = Path.Combine(t.ModPath, "stage");
                    if (Directory.Exists(sd))
                    {
                        var dirs = Directory.GetDirectories(sd).Select(Path.GetFileName).Where(x => !x.StartsWith("resultstage", StringComparison.OrdinalIgnoreCase)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                        if (dirs.Count > 0) return dirs[0];
                    }
                }
                return StageForSeriesV217(t != null ? t.Series : "");
            }
            catch { return "battlefield"; }
        }

        public static string StageForSeriesV217(string series)
        {
            string s = (series ?? "").ToLowerInvariant();
            if (s.Contains("donkey")) return "dk_lodge";
            if (s.Contains("zelda")) return "zelda_hyrule";
            if (s.Contains("kirby")) return "kirby_pupupu64";
            if (s.Contains("pokemon")) return "poke_kalos";
            if (s.Contains("star fox")) return "fox_lylatcruise";
            if (s.Contains("f-zero")) return "fzero_bigblue";
            if (s.Contains("metroid")) return "metroid_zebes";
            if (s.Contains("earthbound") || s.Contains("mother")) return "mother_onett";
            if (s.Contains("yoshi")) return "yoshi_story";
            if (s.Contains("fire emblem")) return "fe_arena";
            if (s.Contains("animal crossing")) return "animal_village";
            if (s.Contains("pikmin")) return "pikmin_garden";
            if (s.Contains("wario")) return "wario_madein";
            if (s.Contains("sonic")) return "sonic_greenhill";
            if (s.Contains("mega man")) return "rockman_wily";
            if (s.Contains("pac-man")) return "pacman_pacland";
            if (s.Contains("metal gear")) return "mg_shadowmoses";
            if (s.Contains("king of fighters") || s.Contains("fatal fury")) return "kof_stadium";
            if (s.Contains("punch-out")) return "punchoutsb";
            if (s.Contains("duck hunt")) return "duckhunt_stage";
            if (s.Contains("balloon")) return "balloonfight";
            if (s.Contains("ice climber")) return "ic_top";
            if (s.Contains("game & watch")) return "gw_flatzone2";
            if (s.Contains("r.o.b")) return "robot_famicom";
            if (s.Contains("mario")) return "mario_castle64";
            return "battlefield";
        }


        // ---------- v2.1.15 helpers ----------
        static bool IsTrainingStageV2115(string id)
        {
            return id == "training" || id == "shamfight";
        }

        // Verified live (HTTP 200) SmashWiki image URLs, used only when the API lookup returns nothing.
        static string DirectWikiImageV2115(string id)
        {
            switch (id ?? "")
            {
                case "training":
                case "shamfight": return "https://ssb.wiki.gallery/images/1/14/Training_stage.jpg";
                case "yoshi_yoster": case "yoshiyoster": return "https://ssb.wiki.gallery/images/9/9a/SSBU-Yoshi%27s_Island_%28SSBM%29.png";
                case "fox_lylatcruise": case "foxlylatcruise":
                case "fox_lylat": case "foxlylat":
                case "lylatcruise":
                case "lylat_cruise": return "https://ssb.wiki.gallery/images/5/5f/SSBU-Lylat_Cruise.jpg";
                default: return "";
            }
        }

        static BitmapSource neutralResultsV2115;

        // v2.1.15 (Eric): clean, neutral, non-character-specific Results Stage card drawn in code
        // (night-blue gradient, podium ring and a small results bar motif). Never a character victory screenshot.
        public static BitmapSource NeutralResultsCardV2115()
        {
            if (neutralResultsV2115 != null) return neutralResultsV2115;
            try
            {
                const int W = 320, H = 180;
                byte[] px = new byte[W * H * 4];
                for (int y = 0; y < H; y++)
                {
                    double t = (double)y / (H - 1);
                    byte r = (byte)(0x14 + (0x2A - 0x14) * t);
                    byte g = (byte)(0x1C + (0x33 - 0x1C) * t);
                    byte b = (byte)(0x33 + (0x55 - 0x33) * t);
                    for (int x = 0; x < W; x++)
                    {
                        int i = (y * W + x) * 4;
                        px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 0xFF;
                    }
                }
                // podium: ellipse ring near the bottom
                double cx = W / 2.0, cy = H * 0.70, rx = 118, ry = 30;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        double dx = (x - cx) / rx, dy = (y - cy) / ry;
                        double d = dx * dx + dy * dy;
                        int i = (y * W + x) * 4;
                        if (d <= 1.0)
                        {
                            bool ring = d > 0.80;
                            px[i] = ring ? (byte)0xC8 : (byte)0x6A;
                            px[i + 1] = ring ? (byte)0xB0 : (byte)0x5C;
                            px[i + 2] = ring ? (byte)0x78 : (byte)0x44;
                        }
                    }
                // three neutral result bars (1st taller in the middle)
                int[] bh = { 34, 52, 26 };
                int[] bx = { 112, 150, 188 };
                for (int k = 0; k < 3; k++)
                {
                    int top = (int)cy - 8 - bh[k];
                    for (int y = top; y < (int)cy - 4; y++)
                        for (int x = bx[k]; x < bx[k] + 22; x++)
                        {
                            if (y < 0 || x < 0 || x >= W) continue;
                            int i = (y * W + x) * 4;
                            px[i] = (byte)(k == 1 ? 0xE6 : 0xB8);
                            px[i + 1] = (byte)(k == 1 ? 0xD2 : 0xB0);
                            px[i + 2] = (byte)(k == 1 ? 0x9A : 0xA0);
                        }
                }
                var wb = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, px, W * 4);
                wb.Freeze();
                neutralResultsV2115 = wb;
                return wb;
            }
            catch { return null; }
        }

        // v2.1.15: neutral offline stage card (slate gradient + simple platform silhouette), used only when no picture could be resolved.
        public static BitmapSource NeutralStageCardV2115(string stageFolder)
        {
            try
            {
                const int W = 320, H = 180;
                byte[] px = new byte[W * H * 4];
                for (int y = 0; y < H; y++)
                {
                    double t = (double)y / (H - 1);
                    byte r = (byte)(0x1E + 0x10 * t), g = (byte)(0x26 + 0x12 * t), b = (byte)(0x36 + 0x16 * t);
                    for (int x = 0; x < W; x++)
                    {
                        int i = (y * W + x) * 4;
                        px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 0xFF;
                    }
                }
                for (int y = 112; y < 132; y++)
                    for (int x = 50; x < 270; x++)
                    {
                        int i = (y * W + x) * 4;
                        bool top = y < 117;
                        px[i] = top ? (byte)0xA8 : (byte)0x70;
                        px[i + 1] = top ? (byte)0xB4 : (byte)0x7C;
                        px[i + 2] = top ? (byte)0xC4 : (byte)0x84;
                    }
                var wb = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, px, W * 4);
                wb.Freeze();
                return wb;
            }
            catch { return null; }
        }

        // v2.1.15 (Eric): "red (Wifi) Training mode" ships stage_2_training.bntx, a stage-select icon that is ~77% near-black
        // (dark grid with a red strip), so its Stage Mod Manager card looked like it had no thumbnail. A training-stage
        // picture that is mostly near-black is treated as missing so the vanilla Training stage image is used instead.
        public static bool IsMostlyDarkV2115(BitmapSource bmp)
        {
            try
            {
                if (bmp == null) return false;
                BitmapSource src = bmp.Format == PixelFormats.Bgra32 ? bmp : new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                int w = src.PixelWidth, h = src.PixelHeight;
                if (w <= 0 || h <= 0) return false;
                byte[] px = new byte[w * h * 4];
                src.CopyPixels(px, w * 4, 0);
                int dark = 0, total = w * h;
                for (int i = 0; i < px.Length; i += 4)
                    if (px[i] < 24 && px[i + 1] < 24 && px[i + 2] < 24) dark++;
                return dark > total * 0.65;
            }
            catch { return false; }
        }

        public static bool IsUnhelpfulTrainingThumbV2115(string stageFolder, StageThumbV190 t)
        {
            try
            {
                string id = StageThumbnailsV190.NormalizeId(stageFolder ?? "");
                if (!IsTrainingStageV2115(id) || t == null || t.Image == null) return false;
                return IsMostlyDarkV2115(t.Image);
            }
            catch { return false; }
        }

        // ---------- badges / styled cards ----------
        public static void AddBaseBadge(Border box)
        {
            var g = box != null ? box.Child as Grid : null;
            if (g == null) return;
            if (g.Children.OfType<Border>().Any(b => Convert.ToString(b.Tag) == "BaseStageBadgeV217")) return;
            var badge = new Border
            {
                Tag = "BaseStageBadgeV217", Background = new SolidColorBrush(Color.FromArgb(0xC0, 0x10, 0x14, 0x1E)), CornerRadius = new CornerRadius(3),
                Padding = new Thickness(3, 0, 3, 1), Margin = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
                Child = new TextBlock { Text = "Base Stage", FontSize = 8, Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD2, 0xE3)) }
            };
            g.Children.Add(badge);
        }

        public static Border StyledCard(string title, string sub, string glyph)
        {
            var g = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x24, 0x36)) };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(3) };
            if (!string.IsNullOrEmpty(glyph)) sp.Children.Add(new TextBlock { Text = glyph, FontSize = 16, Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xA8, 0xF0)), HorizontalAlignment = HorizontalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = title ?? "", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8)), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 30 });
            if (!string.IsNullOrEmpty(sub)) sp.Children.Add(new TextBlock { Text = "[" + sub + "]", FontSize = 8.5, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xC0)), TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            g.Children.Add(sp);
            return new Border { Child = g, BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x4A, 0x66)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Tag = "StyledCardV217" };
        }

        public static void PutImage(Border box, BitmapSource bmp, string tagSuffix)
        {
            var g = box != null ? box.Child as Grid : null;
            if (g == null || bmp == null) return;
            for (int i = g.Children.Count - 1; i >= 0; i--)
            {
                var fe = g.Children[i] as FrameworkElement;
                string ct = fe != null ? Convert.ToString(fe.Tag) : "";
                // v2.1.20: also drop the centered-crop brush layer and placeholders, or the old picture stays underneath.
                if (g.Children[i] is Image || ct == "StyledCardV217" || ct == ThumbCenterCropV185.BrushTagV185 || ct == "StagePlaceholderBadgeV216") g.Children.RemoveAt(i);
            }
            var img = new Image { Source = bmp, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            ThumbCenterCropV185.Center(img);
            g.Children.Insert(0, img);
            box.Background = Brushes.Transparent;
            box.BorderBrush = Brushes.Transparent;
            string tag = Convert.ToString(box.Tag) ?? "";
            int colon = tag.IndexOf(':');
            box.Tag = (colon > 0 ? tag.Substring(0, colon) : tag) + tagSuffix;
        }

        // ---------- music ----------
        sealed class MusicJob { public Border Box; public string ModDir, ModName, Title, KnownUrl, Stage; }

        public static Border MakeMusicBox(string modDir, string modName, string title, string knownUrl, double w, double h)
        {
            return MakeMusicBox(modDir, modName, title, knownUrl, w, h, "");
        }

        public static Border MakeMusicBox(string modDir, string modName, string title, string knownUrl, double w, double h, string stageFolder)
        {
            var box = ModThumbnailsV161.MakeMusicBoxV171(modDir, modName, w, h, "\u266A", "MusicTrackThumbV170", true);
            try
            {
                if ((Convert.ToString(box.Tag) ?? "").EndsWith(":image", StringComparison.Ordinal)) return box;
                var sb = StageBntxInModV217(modDir, stageFolder);   // v2.1.7 priority 1: bundled stage mod UI .bntx
                if (sb != null && sb.Image != null) { PutImage(box, sb.Image, ":image"); return box; }
                string cp, ck;
                if (ModThumbnailsV161.TryGetCachedThumbV17129(modDir, modName, "", out cp, out ck) && !string.IsNullOrEmpty(cp))
                {
                    var bmp = ModThumbnailsV161.LoadNoLock(cp);
                    if (bmp != null) { PutImage(box, bmp, ":image"); return box; }
                }
                ShowMusicCard(box, title, modName);
                var job = new MusicJob { Box = box, ModDir = modDir ?? "", ModName = modName ?? "", Title = title ?? "", KnownUrl = knownUrl ?? "", Stage = stageFolder ?? "" };
                ThreadPool.QueueUserWorkItem(delegate { MusicWork(job); });
            }
            catch { }
            return box;
        }

        static void ShowMusicCard(Border box, string title, string modName)
        {
            var g = box.Child as Grid;
            if (g == null) return;
            g.Children.Clear();
            var card = StyledCard(string.IsNullOrEmpty(title) ? modName : title, modName, "\u266A");
            g.Children.Add(card.Child is Grid ? Detach(card) : card);
            box.Tag = "MusicTrackThumbV170:musiccard";
        }

        static UIElement Detach(Border card)
        {
            var c = card.Child;
            card.Child = null;
            var wrap = new Border { Child = c, Tag = "StyledCardV217", BorderBrush = card.BorderBrush, BorderThickness = card.BorderThickness, CornerRadius = card.CornerRadius };
            return wrap;
        }

        static void MusicWork(MusicJob job)
        {
            StageThumbV190 t = null;
            try { t = ResolveModPreview(job.ModDir, job.ModName, job.KnownUrl); } catch { }
            bool vanilla = false;
            if (t == null || t.Image == null) { try { t = VanillaStageV217(job.Stage); vanilla = t != null; } catch { } }   // v2.1.7 priority 3
            if (t == null || t.Image == null) return;
            var bmp = t.Image;
            try
            {
                ThumbSwapBatcherV189.Post(job.Box.Dispatcher, delegate { PutImage(job.Box, bmp, ":image"); if (vanilla) AddBaseBadge(job.Box); });
            }
            catch { }
        }
    }

    public static partial class ThumbFallbackV217
    {
        // v2.1.16 (Eric): main mod list (Gallery cards, compact Gallery, mod menu / Mod Details header thumbnail) stage fallback.
        // Stage mods such as CBB Ring (Punchout) (punchoutsb), Dark / Brawl Final Destination (end) and Ice Blue Yoshi's Island
        // (yoshi_yoster) showed the generic Smash Ball placeholder in the main list although the Stage Mod Manager resolved them.
        // This calls the SAME shared resolver the Stage Mod Manager uses (VanillaStageV217: 2.1.10 aliases incl. the .jpg fallback,
        // 2.1.15 underscore-stripped ids, neutral drawn Results Stage card). Only used when the mod has no preview / GameBanana image.
        public static List<string> StageFoldersOfModV2116(string modDir)
        {
            var hitV2123 = SoundsScanCacheV2123.Lookup(modDir);
            return hitV2123 != null && hitV2123.StageIds != null ? hitV2123.StageIds : StageFoldersUncachedV2123(modDir);
        }

        internal static List<string> StageFoldersUncachedV2123(string modDir)
        {
            var stages = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return stages;
                foreach (string root in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
                {
                    string st = Path.Combine(root, "stage");
                    if (!Directory.Exists(st)) continue;
                    foreach (string d in Directory.GetDirectories(st))
                    {
                        string n = Path.GetFileName(d);
                        if (n.EndsWith(".__swap_tmp__", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!stages.Contains(n, StringComparer.OrdinalIgnoreCase)) stages.Add(n);
                    }
                }
                if (stages.Count == 0)
                {
                    // Stage-select icon only (ui/replace/stage/stage_N/stage_N_<id>.bntx), no stage/ folder.
                    foreach (string root in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
                        foreach (string rep in new[] { "replace", "replace_patch" })
                        {
                            string sd = Path.Combine(root, "ui", rep, "stage");
                            if (!Directory.Exists(sd)) continue;
                            foreach (string f in Directory.GetFiles(sd, "*", SearchOption.AllDirectories))
                            {
                                int tier;
                                string id = StageThumbnailsV190.StageIdOfFile(f, out tier);
                                if (id.Length > 0 && !stages.Contains(id, StringComparer.OrdinalIgnoreCase)) stages.Add(id);
                            }
                        }
                }
            }
            catch { }
            stages.Sort(StringComparer.OrdinalIgnoreCase);
            return stages;
        }

        // Stage codename the main-list fallback uses for a mod, or "" when the mod is not a stage mod
        // (or is a multi-stage pack, whose own cover / preview is the right picture).
        public static string MainListStageIdV2116(string modDir)
        {
            var stages = StageFoldersOfModV2116(modDir);
            if (stages.Count == 0) return "";
            var real = stages.Where(s => !s.StartsWith("resultstage", StringComparison.OrdinalIgnoreCase)).ToList();
            if (real.Count == 0) return stages[0];          // results-screen-only mod -> neutral Results Stage card
            if (real.Count > 1) return "";                  // multi-stage pack
            return real[0];
        }

        public static StageThumbV190 MainListStageFallbackV2116(string modDir)
        {
            try
            {
                // v2.1.17: prefer the mod's own highest-res valid non-near-black local image (subfolder preview or stage_4/3/2 BNTX),
                // then try source discovery / exact GameBanana name match before falling back to vanilla stage / results cards.
                string localPath;
                var localBmp = ModImagePickerV2117.PickBestLocalImage(modDir, false, out localPath);
                if (localBmp != null)
                    return new StageThumbV190 { Image = localBmp, SourcePath = localPath, Label = "" };

                string modName = !string.IsNullOrEmpty(modDir) ? Path.GetFileName(modDir.TrimEnd('\\', '/')) : "";
                string discoveredUrl = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(modDir, modName);
                if (!string.IsNullOrEmpty(discoveredUrl))
                {
                    var onlineThumb = ResolveModPreview(modDir, modName, discoveredUrl);
                    if (onlineThumb != null && onlineThumb.Image != null) return onlineThumb;
                }

                string id = MainListStageIdV2116(modDir);
                if (id.Length == 0) return null;
                var t = VanillaStageV217(id);
                if (t == null)
                {
                    var card = NeutralStageCardV2115(id);
                    if (card != null) t = new StageThumbV190 { Image = card, SourcePath = "vanilla-card:" + id, Label = "Base Stage" };
                }
                return t;
            }
            catch { return null; }
        }
    }

    public static partial class StageThumbnailsV190
    {
        // Scoped (this stage's own) picture only: never a mod-wide preview.
        public static StageThumbV190 ResolveScopedOnlyV217(string modDir, string stageFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return null;
                int tried = 0;
                foreach (string f in ScopedCandidates(modDir, stageFolder))
                {
                    if (IsRawStageTexture(modDir, f) || !Usable(f)) continue;
                    if (++tried > 6) break;
                    var t = DecodeLocal(f, true);
                    if (t != null) return t;
                }
            }
            catch { }
            return null;
        }
    }
}
