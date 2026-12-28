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
    public static class ThumbFallbackV217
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
            if (id.StartsWith("resultstage", StringComparison.Ordinal)) { titles.Add("File:UltimateResults.jpg"); return titles; }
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
                case "poke_kalos": return "Kalos Pokémon League";
                case "yoshi_yoster": return "Yoshi's Island (SSBM)";
                case "fox_lylatcruise": return "Lylat Cruise";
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
            string disk = Path.Combine(BaseDir(), SafeName(id) + ".png");
            try { if (File.Exists(disk)) bmp = ModThumbnailsV161.LoadNoLock(disk); } catch { }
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
                    }
                }
                catch { bytes = null; }
                if (bytes != null && bytes.Length > 0) bmp = GbThumbnails.Decode(bytes);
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
                if (g.Children[i] is Image || (fe != null && Convert.ToString(fe.Tag) == "StyledCardV217")) g.Children.RemoveAt(i);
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
