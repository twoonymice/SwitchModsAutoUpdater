// v2.2.1 (Eric): modpack thumbnails. A modpack (SmashWaveV2 ModPack etc.) must not show one fighter's
// character render. It shows a title-screen / boot / logo / cover picture from the pack itself, like the
// hexagon title-screen mod, or a "Modpack" Smash Ball placeholder. A user's Link Source still wins (checked
// by the callers before this). Works for local folders and, read-only, over Wi-Fi FTP.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class ModpackThumbV221
    {
        public const string PlaceholderSource = "modpack-placeholder";
        public const string Kind = "modpack";
        static readonly Regex PlainPack = new Regex(@"\bpack\b", RegexOptions.IgnoreCase);
        static readonly Regex PackWord = new Regex(@"(mod\s*pack|overhaul|collection|compilation)", RegexOptions.IgnoreCase);

        public static bool LooksLikePackName(string s) { return !string.IsNullOrEmpty(s) && PackWord.IsMatch(s.Replace('_', ' ')); }

        static bool IsFighter(string n) { try { return GbFighterName(n).Length > 0; } catch { return false; } }
        static string GbFighterName(string n) { return SourceRankerV2200.GbFighter(n) ?? ""; }

        static string ReadToml(string dir)
        {
            try { string f = Path.Combine(dir, "info.toml"); if (!File.Exists(f) || new FileInfo(f).Length > 65536) return ""; return File.ReadAllText(f); } catch { return ""; }
        }

        public static bool IsModpackDir(string dir, string name)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
                string toml = ReadToml(dir);
                string folder = Path.GetFileName(dir.TrimEnd('\\', '/'));
                if (LooksLikePackName(folder) || LooksLikePackName(name) || LooksLikePackName(toml)) return true;
                var fighters = SubDirs(Path.Combine(dir, "fighter")).Where(IsFighter).ToList();
                var stages = SubDirs(Path.Combine(dir, "stage")).Where(s => !s.Equals("common", StringComparison.OrdinalIgnoreCase)).ToList();
                bool ui = Directory.Exists(Path.Combine(dir, "ui"));
                bool sound = Directory.Exists(Path.Combine(dir, "sound")) || Directory.Exists(Path.Combine(dir, "stream;", "sound"));
                int cats = (fighters.Count > 0 ? 1 : 0) + (stages.Count > 0 ? 1 : 0) + (ui ? 1 : 0) + (sound ? 1 : 0);
                if (fighters.Count >= 3) return true;
                if (fighters.Count >= 2 && cats >= 2) return true;
                if (fighters.Count >= 2 && stages.Count >= 2) return true;
                if (stages.Count >= 3 && cats >= 3) return true;
                // A plain "pack" in the name only counts when the mod also spans more than one category.
                if (cats >= 2 && (PlainPack.IsMatch(folder ?? "") || PlainPack.IsMatch(name ?? ""))) return true;
                return false;
            }
            catch { return false; }
        }

        static List<string> SubDirs(string d)
        {
            try { return Directory.Exists(d) ? Directory.GetDirectories(d).Select(Path.GetFileName).ToList() : new List<string>(); } catch { return new List<string>(); }
        }

        // Score of a title-screen candidate, 0 = not a title image. Character renders never qualify.
        public static int TitleScore(string rel)
        {
            string p = "/" + (rel ?? "").Replace('\\', '/').ToLowerInvariant().Trim('/');
            string n = p.Substring(p.LastIndexOf('/') + 1);
            if (Regex.IsMatch(n, @"^chara_\d")) return 0;
            if (p.Contains("/fighter/")) return 0;
            string ext = Path.GetExtension(n);
            bool raster = ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif" || ext == ".webp";
            bool bntx = ext == ".bntx";
            if (!raster && !bntx) return 0;
            bool inUi = p.StartsWith("/ui/", StringComparison.Ordinal);
            bool titleWord = Regex.IsMatch(p, @"(title|boot|opening|logo|splash)");
            int depth = p.Count(c => c == '/');
            if (raster && depth == 1 && Regex.IsMatch(n, @"^(preview|cover|banner|thumb|thumbnail|title|logo)")) return 120;
            if (raster && Regex.IsMatch(n, @"(title|logo|cover|banner)")) return 110;
            if (inUi && titleWord && (bntx || raster)) return 100;
            if (inUi && raster && Regex.IsMatch(n, @"(menu|bg|background)")) return 80;
            if (inUi && bntx && Regex.IsMatch(p, @"/(title|boot|menu)/") ) return 90;
            return 0;
        }

        static void Collect(string root, string dir, int depth, List<KeyValuePair<string, int>> hits, ref int visited)
        {
            if (depth > 7 || visited > 4000) return;
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    visited++;
                    string rel = f.Substring(root.Length).TrimStart('\\', '/');
                    int s = TitleScore(rel);
                    if (s > 0) { long len = 0; try { len = new FileInfo(f).Length; } catch { } if (len >= 128) hits.Add(new KeyValuePair<string, int>(f, s)); }
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    string sn = Path.GetFileName(sub).ToLowerInvariant();
                    if (sn == "sound" || sn == "stream;" || sn == "motion" || sn == "fighter" || sn == ".git") continue;
                    Collect(root, sub, depth + 1, hits, ref visited);
                }
            }
            catch { }
        }

        static BitmapSource Decode(string path, bool fullRes)
        {
            try
            {
                if (path.EndsWith(".bntx", StringComparison.OrdinalIgnoreCase)) return StageFullViewV171.DecodeBntxFull(path);
                byte[] b = File.ReadAllBytes(path);
                return fullRes ? ImageLightbox.DecodeFull(b) : ModThumbnailsV161.LoadNoLock(path);
            }
            catch { return null; }
        }

        // Title image from the pack, else the Modpack placeholder. Never a fighter render.
        public static BitmapSource PickLocal(string dir, string name, bool fullRes, out string sourcePath)
        {
            sourcePath = "";
            var hits = new List<KeyValuePair<string, int>>();
            int visited = 0;
            Collect(dir.TrimEnd('\\', '/'), dir.TrimEnd('\\', '/'), 0, hits, ref visited);
            foreach (var h in hits.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                var bmp = Decode(h.Key, fullRes);
                if (bmp == null || bmp.PixelWidth < 16 || bmp.PixelHeight < 16) continue;
                if (ThumbFallbackV217.IsMostlyDarkV2115(bmp)) continue;
                sourcePath = h.Key;
                return bmp;
            }
            // Title-screen layout archives (ui/layout/.../title/...), as used by title wallpaper mods.
            try
            {
                string arc = LayoutArcThumbV1810.ResolveFallback(dir, name ?? "");
                if (arc.Length > 0 && (arc.Replace('\\', '/').ToLowerInvariant().Contains("title") || ThumbSourceLabelV188.FromLocalPath(arc) == LayoutArcThumbV1810.LabelTitle))
                {
                    var bmp = ModThumbnailsV161.LoadNoLock(arc);
                    if (bmp != null) { sourcePath = arc; return bmp; }
                }
            }
            catch { }
            sourcePath = PlaceholderSource;
            return Placeholder();
        }

        static BitmapSource placeholder;
        public static BitmapSource Placeholder()
        {
            if (placeholder != null) return placeholder;
            try
            {
                const int W = 320, H = 180;
                using (var bmp = new System.Drawing.Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.Clear(System.Drawing.Color.Transparent);
                        var ball = ModThumbnailsV161.SmashBallGreyImageV1794();
                        int size = 120, bx = (W - size) / 2, by = 8;
                        if (ball != null)
                        {
                            var enc = new PngBitmapEncoder();
                            enc.Frames.Add(BitmapFrame.Create(ball));
                            using (var ms = new MemoryStream())
                            {
                                enc.Save(ms); ms.Position = 0;
                                using (var sb = System.Drawing.Image.FromStream(ms)) g.DrawImage(sb, bx, by, size, size * ball.PixelHeight / Math.Max(1, ball.PixelWidth));
                            }
                        }
                        else
                        {
                            using (var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(170, 170, 176, 190), 6)) g.DrawEllipse(pen, bx, by, size, size);
                        }
                        using (var font = new System.Drawing.Font("Segoe UI", 26, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Pixel))
                        using (var bg = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(210, 22, 25, 34)))
                        using (var fg = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 235, 238, 245)))
                        {
                            var sz = g.MeasureString("Modpack", font);
                            float x = (W - sz.Width) / 2, y = H - sz.Height - 8;
                            g.FillRectangle(bg, x - 8, y - 2, sz.Width + 16, sz.Height + 4);
                            g.DrawString("Modpack", font, fg, x, y);
                        }
                    }
                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        ms.Position = 0;
                        var bi = new BitmapImage();
                        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit();
                        bi.Freeze();
                        placeholder = bi;
                    }
                }
            }
            catch { placeholder = null; }
            return placeholder;
        }

        public static bool IsPlaceholder(BitmapSource b) { return b != null && placeholder != null && ReferenceEquals(b, placeholder); }

        // ---------------- Wi-Fi FTP ----------------
        // Returns the modpack thumbnail for a remote mod, or null when the mod is not a modpack / not remote.
        public static BitmapSource PickRemote(ComponentRow row, string modName, out string sourcePath)
        {
            sourcePath = "";
            try
            {
                var tree = RemoteModScanV221.OpenFor(row, null);
                if (tree == null) return null;
                var files = tree.AllFiles();
                string toml = tree.ReadSmall("info.toml");
                string folder = row != null ? (row.ModFolder ?? "") : "";
                bool pack = LooksLikePackName(folder) || LooksLikePackName(modName) || LooksLikePackName(tree.Base.Substring(tree.Base.LastIndexOf('/') + 1)) || LooksLikePackName(toml);
                bool plainPack = PlainPack.IsMatch(folder ?? "") || PlainPack.IsMatch(modName ?? "");
                {
                    var fighters = tree.Dirs("fighter").Where(IsFighter).ToList();
                    var stages = tree.Dirs("stage").Where(s => !s.Equals("common", StringComparison.OrdinalIgnoreCase)).ToList();
                    bool ui = tree.Has("ui");
                    bool sound = tree.Has("sound") || tree.Has("stream;/sound");
                    int cats = (fighters.Count > 0 ? 1 : 0) + (stages.Count > 0 ? 1 : 0) + (ui ? 1 : 0) + (sound ? 1 : 0);
                    pack = pack || fighters.Count >= 3 || (fighters.Count >= 2 && cats >= 2) || (fighters.Count >= 2 && stages.Count >= 2) || (stages.Count >= 3 && cats >= 3) || (plainPack && cats >= 2);
                }
                if (!pack) return null;
                var hits = files.Select(f => new KeyValuePair<string, int>(f.Key, TitleScore(f.Key))).Where(x => x.Value > 0 && x.Key.IndexOf("/fighter/", StringComparison.Ordinal) < 0)
                    .OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Take(6).ToList();
                foreach (var h in hits)
                {
                    byte[] b = tree.ReadImage(h.Key, 6 * 1024 * 1024);
                    if (b == null || b.Length < 128) continue;
                    BitmapSource bmp = null;
                    try
                    {
                        if (h.Key.EndsWith(".bntx", StringComparison.Ordinal))
                        {
                            string tmp = Path.Combine(Path.GetTempPath(), "sua_ftp_thumb_" + Guid.NewGuid().ToString("N") + ".bntx");
                            File.WriteAllBytes(tmp, b);
                            try { bmp = StageFullViewV171.DecodeBntxFull(tmp); } finally { try { File.Delete(tmp); } catch { } }
                        }
                        else bmp = ModThumbnailsV161.LoadNoLock(WriteTemp(b, Path.GetExtension(h.Key)));
                    }
                    catch { bmp = null; }
                    if (bmp == null || bmp.PixelWidth < 16 || bmp.PixelHeight < 16) continue;
                    if (ThumbFallbackV217.IsMostlyDarkV2115(bmp)) continue;
                    sourcePath = "ftp:/" + tree.Base + "/" + h.Key;
                    return bmp;
                }
                sourcePath = PlaceholderSource;
                return Placeholder();
            }
            catch { return null; }
        }

        static string WriteTemp(byte[] b, string ext)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_ftp_thumb_" + Guid.NewGuid().ToString("N") + (ext ?? ".png"));
            File.WriteAllBytes(tmp, b);
            return tmp;
        }
    }
}
