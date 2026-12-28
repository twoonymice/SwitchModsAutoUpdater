// v1.8.10 (Eric): unsourced Smash UI mods (arena backgrounds, title wallpapers, CSS / menu
// backgrounds, loading icons, fonts) keep their artwork inside ui/layout/.../layout.arc
// (an uncompressed SARC holding timg/__Combined.bntx with many textures) or in obfuscated
// ui/font/*.bfotf / *.bfttf files. This fallback runs ONLY when the existing local/preview
// finder found nothing. Pure C# 5, read-only on the mod folder, bounded sizes, and it is
// only reached from the existing background thumbnail workers (or explicit Resolve callers).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class LayoutArcThumbV1810
    {
        public const string LabelArena = "Arena background (layout.arc)";
        public const string LabelTitle = "Title wallpaper (layout.arc)";
        public const string LabelMenu = "Menu background (layout.arc)";
        public const string LabelLoading = "Loading icon (layout.arc)";
        public const string LabelLayout = "UI layout artwork (layout.arc)";
        public const string LabelFontBfotf = "Font specimen (.bfotf)";
        public const string LabelFontBfttf = "Font specimen (.bfttf)";

        public const int MaxArcBytes = 64 * 1024 * 1024;
        public const int MaxSarcNodes = 8192;
        public const int MaxTextures = 512;
        public const int MaxArchivesPerMod = 12;
        public const int MaxFontBytes = 8 * 1024 * 1024;

        public static int ArcScanCountForTest = 0;
        public static int FontRenderCountForTest = 0;

        // Generated thumbnail PNG path -> viewer source label (the PNG name is a hash, so the
        // label cannot be derived from the path; callers reach it through FromLocalPath).
        static readonly object labelGate = new object();
        static readonly Dictionary<string, string> labelByPng = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string LabelForGeneratedPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            lock (labelGate)
            {
                string l;
                return labelByPng.TryGetValue(path, out l) ? l : "";
            }
        }

        static void RememberLabel(string png, string label)
        {
            if (string.IsNullOrEmpty(png) || string.IsNullOrEmpty(label)) return;
            lock (labelGate) labelByPng[png] = label;
        }

        // ---------------- entry point ----------------
        public static string ResolveFallback(string modDir, string modName)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                string png = ResolveLayoutArc(modDir, modName);
                if (png.Length > 0) return png;
                return ResolveFontSpecimen(modDir);
            }
            catch { return ""; }
        }

        enum LayoutKind { Arena, Title, SelectBg, CharaSelect, Loading, StageSelect, Other }

        sealed class ArcHit
        {
            public string Path;
            public LayoutKind Kind;
            public int Priority;
        }

        static LayoutKind ClassifyLayout(string arcPath, string modName)
        {
            string p = "/" + arcPath.Replace('\\', '/').ToLowerInvariant();
            if (p.Contains("/online_buddy/")) return LayoutKind.Arena;
            if (p.Contains("/title/")) return LayoutKind.Title;
            if (p.Contains("/select_bg/")) return LayoutKind.SelectBg;
            if (p.Contains("/chara_select")) return LayoutKind.CharaSelect;
            if (p.Contains("/loading")) return LayoutKind.Loading;
            if (p.Contains("/stage_select")) return LayoutKind.StageSelect;
            return LayoutKind.Other;
        }

        static int KindPriority(LayoutKind k)
        {
            switch (k)
            {
                case LayoutKind.Arena: return 0;
                case LayoutKind.Title: return 1;
                case LayoutKind.SelectBg: return 2;
                case LayoutKind.Loading: return 3;
                case LayoutKind.CharaSelect: return 4;
                case LayoutKind.Other: return 5;
                default: return 6;
            }
        }

        static string LabelForKind(LayoutKind k)
        {
            switch (k)
            {
                case LayoutKind.Arena: return LabelArena;
                case LayoutKind.Title: return LabelTitle;
                case LayoutKind.SelectBg:
                case LayoutKind.CharaSelect: return LabelMenu;
                case LayoutKind.Loading: return LabelLoading;
                default: return LabelLayout;
            }
        }

        static string ResolveLayoutArc(string modDir, string modName)
        {
            var arcs = new List<ArcHit>();
            foreach (string root in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
            {
                string layout = Path.Combine(root, "ui", "layout");
                if (!Directory.Exists(layout)) continue;
                string[] files;
                try { files = Directory.GetFiles(layout, "*.arc", SearchOption.AllDirectories); }
                catch { continue; }
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string f in files)
                {
                    if (arcs.Count >= MaxArchivesPerMod) break;
                    LayoutKind k = ClassifyLayout(f, modName);
                    arcs.Add(new ArcHit { Path = f, Kind = k, Priority = KindPriority(k) });
                }
            }
            if (arcs.Count == 0) return "";
            arcs.Sort(delegate (ArcHit a, ArcHit b)
            {
                int c = a.Priority.CompareTo(b.Priority);
                if (c != 0) return c;
                return StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
            });

            foreach (ArcHit hit in arcs)
            {
                string label = LabelForKind(hit.Kind);
                string png = ResolveOneArchive(hit.Path, hit.Kind, label);
                if (png.Length > 0) return png;
            }
            return "";
        }

        // v1.9.0: one layout archive scoped to a single stage slot.
        public static string ResolveArchiveV190(string arcPath)
        {
            return ResolveOneArchive(arcPath, LayoutKind.Other, LabelLayout);
        }

        static string ResolveOneArchive(string arcPath, LayoutKind kind, string label)
        {
            try
            {
                var fi = new FileInfo(arcPath);
                if (!fi.Exists || fi.Length < 0x20 || fi.Length > MaxArcBytes) return "";
                ArcScanCountForTest++;
                byte[] arc = File.ReadAllBytes(arcPath);
                List<SarcEntry> entries = ReadSarc(arc);
                if (entries == null) return "";

                // Prefer timg/__Combined.bntx, then any other timg/*.bntx.
                var bntxEntries = new List<SarcEntry>();
                foreach (SarcEntry e in entries)
                {
                    string n = (e.Name ?? "").Replace('\\', '/').ToLowerInvariant();
                    if (!n.EndsWith(".bntx", StringComparison.Ordinal)) continue;
                    if (!(n.StartsWith("timg/", StringComparison.Ordinal) || n.Contains("/timg/"))) continue;
                    if (n.EndsWith("__combined.bntx", StringComparison.Ordinal)) bntxEntries.Insert(0, e);
                    else bntxEntries.Add(e);
                }
                int decoded = 0;
                foreach (SarcEntry be in bntxEntries)
                {
                    if (be.Size < 0xC0 || be.Size > MaxArcBytes) continue;
                    byte[] bntx = new byte[be.Size];
                    Buffer.BlockCopy(arc, be.Offset, bntx, 0, be.Size);
                    List<BntxTextureInfo> texs = ListBntxTextures(bntx);
                    if (texs == null || texs.Count == 0) continue;
                    List<int> order = RankTextures(texs, kind);
                    foreach (int idx in order)
                    {
                        if (++decoded > 3) break;
                        BntxTextureInfo t = texs[idx];
                        string cached = BntxDecoderV166.CacheKeyPathInternal(arcPath, 256, "lay1810_" + idx + "_" + t.Name.ToLowerInvariant() + "_");
                        if (File.Exists(cached) && new FileInfo(cached).Length > 0)
                        {
                            RememberLabel(cached, label);
                            return cached;
                        }
                        using (Bitmap bmp = DecodeBntxTexture(bntx, idx))
                        {
                            if (bmp == null) continue;
                            if (!IsVisuallyUseful(bmp, kind == LayoutKind.Loading ? 24 : 48)) continue;
                            string saved = BntxDecoderV166.SaveBitmapToCachedPngInternal(bmp, cached, 256);
                            if (saved.Length > 0)
                            {
                                RememberLabel(saved, label);
                                return saved;
                            }
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        // ---------------- SARC ----------------
        public sealed class SarcEntry
        {
            public string Name;
            public int Offset;
            public int Size;
        }

        static ushort U16(byte[] d, int o) { return BitConverter.ToUInt16(d, o); }
        static uint U32(byte[] d, int o) { return BitConverter.ToUInt32(d, o); }
        static long I64(byte[] d, int o) { return BitConverter.ToInt64(d, o); }
        static bool Magic(byte[] d, int o, string m)
        {
            if (o < 0 || o + m.Length > d.Length) return false;
            for (int i = 0; i < m.Length; i++) if (d[o + i] != (byte)m[i]) return false;
            return true;
        }

        // Parses an uncompressed little-endian SARC. Returns null for Yaz0/Zstd/other data or malformed archives.
        public static List<SarcEntry> ReadSarc(byte[] d)
        {
            try
            {
                if (d == null || d.Length < 0x20 || d.Length > MaxArcBytes) return null;
                if (!Magic(d, 0, "SARC")) return null;   // Yaz0 / Zstandard compressed archives are skipped
                int hdr = U16(d, 4);
                ushort bom = U16(d, 6);
                if (bom != 0xFEFF) return null;           // little-endian (Switch) only
                if (hdr < 0x14 || hdr + 12 > d.Length) return null;
                uint fileSize = U32(d, 8);
                uint dataOff = U32(d, 0x0C);
                if (fileSize > d.Length) return null;
                if (dataOff > d.Length) return null;

                int sfat = hdr;
                if (!Magic(d, sfat, "SFAT")) return null;
                int sfatHdr = U16(d, sfat + 4);
                int count = U16(d, sfat + 6);
                if (count <= 0 || count > MaxSarcNodes) return null;
                if (sfatHdr < 0x0C) return null;
                long nodesStart = sfat + sfatHdr;
                long nodesEnd = nodesStart + (long)count * 16;
                if (nodesEnd > d.Length) return null;
                int sfnt = (int)nodesEnd;
                if (!Magic(d, sfnt, "SFNT")) return null;
                int sfntHdr = U16(d, sfnt + 4);
                if (sfntHdr < 8) return null;
                long namesStart = sfnt + sfntHdr;
                if (namesStart > dataOff) return null;

                var list = new List<SarcEntry>();
                for (int i = 0; i < count; i++)
                {
                    int n = (int)nodesStart + i * 16;
                    uint attr = U32(d, n + 4);
                    uint start = U32(d, n + 8);
                    uint end = U32(d, n + 12);
                    if (end < start) return null;
                    long abs = (long)dataOff + start;
                    long size = (long)end - start;
                    if (abs + size > d.Length) return null;
                    string name = "";
                    if ((attr >> 24) != 0)
                    {
                        long no = namesStart + (long)(attr & 0x00FFFFFF) * 4;
                        if (no >= namesStart && no < dataOff)
                        {
                            int e = (int)no;
                            while (e < dataOff && d[e] != 0 && e - no < 512) e++;
                            name = Encoding.UTF8.GetString(d, (int)no, e - (int)no);
                        }
                    }
                    list.Add(new SarcEntry { Name = name, Offset = (int)abs, Size = (int)size });
                }
                return list;
            }
            catch { return null; }
        }

        // ---------------- multi-texture BNTX ----------------
        public sealed class BntxTextureInfo
        {
            public int Index;
            public string Name = "";
            public int Width;
            public int Height;
            public uint Format;
            public int TileMode;
        }

        public static List<BntxTextureInfo> ListBntxTextures(byte[] d)
        {
            try
            {
                if (d == null || d.Length < 0xC0) return null;
                if (!Magic(d, 0, "BNTX")) return null;
                if (!Magic(d, 0x20, "NX  ")) return null;
                uint count = U32(d, 0x24);
                if (count == 0) return null;
                if (count > MaxTextures) count = MaxTextures;
                long ptrs = I64(d, 0x28);
                if (ptrs < 0 || ptrs + (long)count * 8 > d.Length) return null;
                var list = new List<BntxTextureInfo>();
                for (int i = 0; i < count; i++)
                {
                    long b64 = I64(d, (int)ptrs + i * 8);
                    if (b64 < 0 || b64 + 0x78 > d.Length) continue;
                    int b = (int)b64;
                    if (!Magic(d, b, "BRTI")) continue;
                    var t = new BntxTextureInfo();
                    t.Index = i;
                    t.TileMode = U16(d, b + 0x12);
                    t.Format = U32(d, b + 0x1C);
                    t.Width = (int)U32(d, b + 0x24);
                    t.Height = (int)U32(d, b + 0x28);
                    long nameOff = I64(d, b + 0x60);
                    if (nameOff > 0 && nameOff + 2 <= d.Length)
                    {
                        int len = U16(d, (int)nameOff);
                        if (len > 0 && len < 512 && nameOff + 2 + len <= d.Length)
                            t.Name = Encoding.UTF8.GetString(d, (int)nameOff + 2, len);
                    }
                    list.Add(t);
                }
                return list;
            }
            catch { return null; }
        }

        // Decodes texture #index by pointing the first info pointer at that texture and reusing the
        // existing single-texture decoder (Tegra X1 deswizzle, RGBA8/BC1/BC3/BC4/BC5/BC6H/BC7).
        public static Bitmap DecodeBntxTexture(byte[] d, int index)
        {
            try
            {
                if (d == null || d.Length < 0xC0 || index < 0) return null;
                uint count = U32(d, 0x24);
                if (index >= count) return null;
                long ptrs = I64(d, 0x28);
                if (ptrs < 0 || ptrs + (long)(index + 1) * 8 > d.Length) return null;
                if (index == 0) return BntxDecoderV166.DecodeBytes(d);
                byte[] copy = (byte[])d.Clone();
                Buffer.BlockCopy(d, (int)ptrs + index * 8, copy, (int)ptrs, 8);
                return BntxDecoderV166.DecodeBytes(copy);
            }
            catch { return null; }
        }

        static bool IsColorFormat(uint fmt)
        {
            uint t = (fmt >> 8) & 0xFF;
            return t == 0x0B || t == 0x0C || t == 0x1A || t == 0x1B || t == 0x1C || t == 0x20;
        }

        static readonly string[] RejectTokens = {
            "mask", "_eff", "eff_", "flare", "shadow", "stripe", "locus", "sunshaft", "noise", "grad",
            "_line", "line_", "focus", "glow", "cursor", "hand_", "thunder", "burst"
        };

        static bool NameRejected(string nameLower)
        {
            foreach (string tok in RejectTokens)
                if (nameLower.Contains(tok)) return true;
            return false;
        }

        static bool SizeOk(BntxTextureInfo t, int minSide)
        {
            // minSide applies to the long side; the short side only needs 64px (arena/CSS hero textures are 16:9).
            if (Math.Max(t.Width, t.Height) < minSide || Math.Min(t.Width, t.Height) < Math.Min(64, minSide)) return false;
            if (t.Width > 4096 || t.Height > 4096) return false;
            double aspect = (double)Math.Max(t.Width, t.Height) / Math.Max(1, Math.Min(t.Width, t.Height));
            return aspect <= 6.0;
        }

        // Returns texture indices (into texs) in preference order for this layout kind.
        static List<int> RankTextures(List<BntxTextureInfo> texs, LayoutKind kind)
        {
            var scored = new List<KeyValuePair<double, int>>();
            for (int i = 0; i < texs.Count; i++)
            {
                BntxTextureInfo t = texs[i];
                string n = (t.Name ?? "").ToLowerInvariant();
                double s = double.NegativeInfinity;
                double area = Math.Log(Math.Max(1.0, (double)t.Width * t.Height), 2.0);
                bool color = IsColorFormat(t.Format);
                switch (kind)
                {
                    case LayoutKind.Arena:
                        if (n.StartsWith("online_buddy_bg_00", StringComparison.Ordinal) && SizeOk(t, 256)) s = 10000 + area;
                        else if (n.Contains("online_buddy_bg") && color && SizeOk(t, 256)) s = 5000 + area;
                        else if (color && SizeOk(t, 512) && !NameRejected(n) && t.Width >= t.Height) s = 100 + area;
                        break;
                    case LayoutKind.Title:
                        // Wallpaper mods replace com_white32 with a full-screen picture; logo-only edits shrink it to 4x4.
                        if (n.StartsWith("com_white32", StringComparison.Ordinal) && t.Width >= 640 && t.Height >= 360) s = 10000 + area;
                        else if (n.StartsWith("title_front_us_01", StringComparison.Ordinal) && SizeOk(t, 64)) s = 3000 + area;
                        else if (color && SizeOk(t, 256) && !NameRejected(n)) s = 100 + area;
                        break;
                    case LayoutKind.SelectBg:
                        if (n.StartsWith("select_bg_bg_00", StringComparison.Ordinal) && SizeOk(t, 256)) s = 10000 + area;
                        else if (color && SizeOk(t, 256) && !NameRejected(n)) s = 100 + area;
                        break;
                    case LayoutKind.CharaSelect:
                        if (n.Contains("charaselect_bg") && color && SizeOk(t, 128)) s = 5000 + area;
                        else if (color && SizeOk(t, 256) && !NameRejected(n)) s = 100 + area;
                        break;
                    case LayoutKind.Loading:
                        if (n.StartsWith("loading_pic_01", StringComparison.Ordinal) && SizeOk(t, 32)) s = 10000 + area;
                        else if (n.StartsWith("loading_pic", StringComparison.Ordinal) && SizeOk(t, 32)) s = 5000 + area;
                        else if (color && SizeOk(t, 64) && !NameRejected(n)) s = 100 + area;
                        break;
                    case LayoutKind.StageSelect:
                        // Stage select layouts mostly hold frames/line art; only accept an explicit large colour background.
                        if (color && SizeOk(t, 512) && n.Contains("bg") && !NameRejected(n) && t.Width >= t.Height) s = 100 + area;
                        break;
                    default:
                        if (color && SizeOk(t, 256) && !NameRejected(n)) s = area + (n.Contains("bg") || n.Contains("back") ? 50 : 0);
                        break;
                }
                if (!double.IsNegativeInfinity(s)) scored.Add(new KeyValuePair<double, int>(s, i));
            }
            scored.Sort(delegate (KeyValuePair<double, int> a, KeyValuePair<double, int> b)
            {
                int c = b.Key.CompareTo(a.Key);
                if (c != 0) return c;
                return a.Value.CompareTo(b.Value);
            });
            var order = new List<int>();
            foreach (var kv in scored) order.Add(kv.Value);
            return order;
        }

        // Rejects near-uniform or almost fully transparent pictures (sampled grid).
        public static bool IsVisuallyUseful(Bitmap bmp, int minSide)
        {
            try
            {
                if (bmp == null || Math.Max(bmp.Width, bmp.Height) < minSide || Math.Min(bmp.Width, bmp.Height) < Math.Min(32, minSide)) return false;
                int stepX = Math.Max(1, bmp.Width / 48), stepY = Math.Max(1, bmp.Height / 48);
                int total = 0, opaque = 0;
                double sum = 0, sumSq = 0;
                var colors = new HashSet<int>();
                var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
                BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int stride = bd.Stride;
                    byte[] row = new byte[stride];
                    for (int y = 0; y < bmp.Height; y += stepY)
                    {
                        Marshal.Copy(IntPtr.Add(bd.Scan0, y * stride), row, 0, stride);
                        for (int x = 0; x < bmp.Width; x += stepX)
                        {
                            int o = x * 4;
                            byte bch = row[o], g = row[o + 1], r = row[o + 2], a = row[o + 3];
                            total++;
                            if (a < 24) continue;
                            opaque++;
                            double lum = 0.299 * r + 0.587 * g + 0.114 * bch;
                            sum += lum; sumSq += lum * lum;
                            colors.Add(((r >> 3) << 10) | ((g >> 3) << 5) | (bch >> 3));
                        }
                    }
                }
                finally { bmp.UnlockBits(bd); }
                if (total == 0 || opaque < total * 0.08) return false;
                double mean = sum / opaque;
                double var = sumSq / opaque - mean * mean;
                if (colors.Count <= 2) return false;
                if (var < 12.0 && colors.Count < 6) return false;
                return true;
            }
            catch { return false; }
        }

        // ---------------- fonts (.bfotf / .bfttf) ----------------
        // Switch BFTTF/BFOTF: 8-byte header (magic 0x1E1AF836 big-endian, original length XOR key),
        // then big-endian 32-bit words XORed with 0x49621806 -> plain TTF/OTF.
        public static byte[] DecryptNxFont(byte[] d)
        {
            try
            {
                if (d == null || d.Length < 12 + 12 || d.Length > MaxFontBytes) return null;
                uint magic = ReadBe32(d, 0);
                uint key;
                if (magic == 0x1E1AF836u) key = 1231165446u;       // NX (Switch)
                else if (magic == 0xC1DE68F3u) key = 2364726489u;  // Cafe (Wii U)
                else if (magic == 0x1A879BD9u) key = 2785117442u;  // Windows
                else return null;
                uint len = ReadBe32(d, 4) ^ key;
                int avail = ((d.Length - 8) / 4) * 4;
                if (len < 12 || len > avail) return null;
                byte[] outp = new byte[len];
                for (int p = 0, o = 0; p + 4 <= 8 + avail && o < len; p += 4)
                {
                    uint v = ReadBe32(d, 8 + p) ^ key;
                    for (int j = 0; j < 4 && o < len; j++, o++)
                        outp[o] = (byte)(v >> (8 * (3 - j)));
                }
                bool ttf = outp[0] == 0x00 && outp[1] == 0x01 && outp[2] == 0x00 && outp[3] == 0x00;
                bool otto = outp[0] == 'O' && outp[1] == 'T' && outp[2] == 'T' && outp[3] == 'O';
                bool ttc = outp[0] == 't' && outp[1] == 'r' && outp[2] == 'u' && outp[3] == 'e';
                if (!ttf && !otto && !ttc) return null;
                return outp;
            }
            catch { return null; }
        }

        static uint ReadBe32(byte[] d, int o)
        {
            return ((uint)d[o] << 24) | ((uint)d[o + 1] << 16) | ((uint)d[o + 2] << 8) | d[o + 3];
        }

        static string ResolveFontSpecimen(string modDir)
        {
            var fonts = new List<string>();
            foreach (string root in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
            {
                string fd = Path.Combine(root, "ui", "font");
                if (!Directory.Exists(fd)) continue;
                try
                {
                    fonts.AddRange(Directory.GetFiles(fd, "*.bfotf", SearchOption.AllDirectories));
                    fonts.AddRange(Directory.GetFiles(fd, "*.bfttf", SearchOption.AllDirectories));
                }
                catch { }
            }
            if (fonts.Count == 0) return "";
            fonts.Sort(delegate (string a, string b)
            {
                int pa = FontPreference(a), pb = FontPreference(b);
                if (pa != pb) return pa.CompareTo(pb);
                return StringComparer.OrdinalIgnoreCase.Compare(a, b);
            });
            int tried = 0;
            foreach (string f in fonts)
            {
                try
                {
                    var fi = new FileInfo(f);
                    if (!fi.Exists || fi.Length == 0 || fi.Length > MaxFontBytes) continue;   // 0-byte font files are skipped
                    if (++tried > 4) break;
                    string ext = (Path.GetExtension(f) ?? "").ToLowerInvariant();
                    string label = ext == ".bfttf" ? LabelFontBfttf : LabelFontBfotf;
                    string cached = BntxDecoderV166.CacheKeyPathInternal(f, 256, "font1810_");
                    if (File.Exists(cached) && new FileInfo(cached).Length > 0)
                    {
                        RememberLabel(cached, label);
                        return cached;
                    }
                    byte[] plain = DecryptNxFont(File.ReadAllBytes(f));
                    if (plain == null) continue;
                    using (Bitmap spec = RenderFontSpecimen(plain))
                    {
                        if (spec == null) continue;
                        FontRenderCountForTest++;
                        string saved = BntxDecoderV166.SaveBitmapToCachedPngInternal(spec, cached, 256);
                        if (saved.Length > 0)
                        {
                            RememberLabel(saved, label);
                            return saved;
                        }
                    }
                }
                catch { }
            }
            return "";
        }

        static int FontPreference(string path)
        {
            string n = Path.GetFileName(path).ToLowerInvariant();
            if (n.Contains("-eb.")) return 0;
            if (n.Contains("-ub.")) return 1;
            return 2;
        }

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, ref uint pcFonts);

        [DllImport("gdi32.dll")]
        static extern bool RemoveFontMemResourceEx(IntPtr fh);

        public static Bitmap RenderFontSpecimen(byte[] font)
        {
            if (font == null || font.Length < 12) return null;
            IntPtr mem = IntPtr.Zero;
            IntPtr gdiHandle = IntPtr.Zero;
            PrivateFontCollection pfc = null;
            try
            {
                mem = Marshal.AllocCoTaskMem(font.Length);
                Marshal.Copy(font, 0, mem, font.Length);
                uint added = 0;
                gdiHandle = AddFontMemResourceEx(mem, (uint)font.Length, IntPtr.Zero, ref added);
                pfc = new PrivateFontCollection();
                pfc.AddMemoryFont(mem, font.Length);
                if (pfc.Families.Length == 0) return null;
                FontFamily fam = pfc.Families[0];
                FontStyle style = FontStyle.Regular;
                if (!fam.IsStyleAvailable(FontStyle.Regular))
                {
                    if (fam.IsStyleAvailable(FontStyle.Bold)) style = FontStyle.Bold;
                    else if (fam.IsStyleAvailable(FontStyle.Italic)) style = FontStyle.Italic;
                    else return null;
                }
                const int S = 512;
                var bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(255, 24, 26, 32));
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var big = new Font(fam, 150, style, GraphicsUnit.Pixel))
                    using (var mid = new Font(fam, 64, style, GraphicsUnit.Pixel))
                    using (var small = new Font(fam, 44, style, GraphicsUnit.Pixel))
                    using (var nameFont = new Font(fam, 38, style, GraphicsUnit.Pixel))
                    {
                        DrawCentered(g, "Aa", big, Brushes.White, S, 36);
                        DrawCentered(g, "Bb Cc 123", mid, new SolidBrush(Color.FromArgb(255, 230, 230, 235)), S, 236);
                        DrawCentered(g, "Smash Ultimate", small, new SolidBrush(Color.FromArgb(255, 200, 205, 215)), S, 330);
                        string famName = fam.Name ?? "";
                        if (famName.Length > 26) famName = famName.Substring(0, 26);
                        if (famName.Length > 0)
                            DrawCentered(g, famName, nameFont, new SolidBrush(Color.FromArgb(255, 150, 200, 255)), S, 420);
                    }
                }
                return bmp;
            }
            catch { return null; }
            finally
            {
                if (pfc != null) { try { pfc.Dispose(); } catch { } }
                if (gdiHandle != IntPtr.Zero) { try { RemoveFontMemResourceEx(gdiHandle); } catch { } }
                if (mem != IntPtr.Zero) Marshal.FreeCoTaskMem(mem);
            }
        }

        static void DrawCentered(Graphics g, string text, Font font, Brush brush, int width, float y)
        {
            SizeF sz = g.MeasureString(text, font);
            float x = (width - sz.Width) / 2f;
            if (x < 4) x = 4;
            g.DrawString(text, font, brush, x, y);
        }

        // ---------------- self-test fixture builders ----------------
        public static byte[] BuildSarcForTest(List<KeyValuePair<string, byte[]>> files)
        {
            var names = new MemoryStream();
            var nameOff = new List<int>();
            foreach (var kv in files)
            {
                nameOff.Add((int)names.Length);
                byte[] nb = Encoding.UTF8.GetBytes(kv.Key);
                names.Write(nb, 0, nb.Length);
                names.WriteByte(0);
                while (names.Length % 4 != 0) names.WriteByte(0);
            }
            int sfat = 0x14;
            int sfnt = sfat + 12 + files.Count * 16;
            int dataOff = sfnt + 8 + (int)names.Length;
            while (dataOff % 16 != 0) dataOff++;
            var data = new MemoryStream();
            var starts = new List<int>();
            foreach (var kv in files)
            {
                while (data.Length % 16 != 0) data.WriteByte(0);
                starts.Add((int)data.Length);
                data.Write(kv.Value, 0, kv.Value.Length);
            }
            byte[] buf = new byte[dataOff + data.Length];
            Encoding.ASCII.GetBytes("SARC").CopyTo(buf, 0);
            BitConverter.GetBytes((ushort)0x14).CopyTo(buf, 4);
            BitConverter.GetBytes((ushort)0xFEFF).CopyTo(buf, 6);
            BitConverter.GetBytes((uint)buf.Length).CopyTo(buf, 8);
            BitConverter.GetBytes((uint)dataOff).CopyTo(buf, 0x0C);
            BitConverter.GetBytes((ushort)0x0100).CopyTo(buf, 0x10);
            Encoding.ASCII.GetBytes("SFAT").CopyTo(buf, sfat);
            BitConverter.GetBytes((ushort)0x0C).CopyTo(buf, sfat + 4);
            BitConverter.GetBytes((ushort)files.Count).CopyTo(buf, sfat + 6);
            BitConverter.GetBytes((uint)0x65).CopyTo(buf, sfat + 8);
            for (int i = 0; i < files.Count; i++)
            {
                int n = sfat + 12 + i * 16;
                BitConverter.GetBytes((uint)(0x01000000 | (nameOff[i] / 4))).CopyTo(buf, n + 4);
                BitConverter.GetBytes((uint)starts[i]).CopyTo(buf, n + 8);
                BitConverter.GetBytes((uint)(starts[i] + files[i].Value.Length)).CopyTo(buf, n + 12);
            }
            Encoding.ASCII.GetBytes("SFNT").CopyTo(buf, sfnt);
            BitConverter.GetBytes((ushort)0x08).CopyTo(buf, sfnt + 4);
            names.ToArray().CopyTo(buf, sfnt + 8);
            data.ToArray().CopyTo(buf, dataOff);
            return buf;
        }

        public sealed class TestTexture
        {
            public string Name;
            public int Width;
            public int Height;
            public uint Format;
            public byte[] Linear;
        }

        // Multi-texture little-endian BNTX with linear (tileMode 1) RGBA8 textures and names.
        public static byte[] BuildMultiBntxForTest(List<TestTexture> texs)
        {
            int count = texs.Count;
            int infoPtrs = 0x40;
            int brtiStart = infoPtrs + count * 8;
            brtiStart = (brtiStart + 15) & ~15;
            int brtiSize = 0xA0;
            int mipPtrs = brtiStart + count * brtiSize;
            int namesStart = mipPtrs + count * 8;
            var names = new MemoryStream();
            var nameOff = new List<int>();
            foreach (var t in texs)
            {
                nameOff.Add(namesStart + (int)names.Length);
                byte[] nb = Encoding.UTF8.GetBytes(t.Name ?? "");
                names.Write(BitConverter.GetBytes((ushort)nb.Length), 0, 2);
                names.Write(nb, 0, nb.Length);
                names.WriteByte(0);
                while (names.Length % 2 != 0) names.WriteByte(0);
            }
            int dataStart = namesStart + (int)names.Length;
            dataStart = (dataStart + 0xFF) & ~0xFF;
            var payloadOff = new List<int>();
            int cur = dataStart;
            foreach (var t in texs)
            {
                cur = (cur + 0x1FF) & ~0x1FF;
                payloadOff.Add(cur);
                cur += t.Linear.Length;
            }
            byte[] buf = new byte[cur];
            Encoding.ASCII.GetBytes("BNTX").CopyTo(buf, 0);
            BitConverter.GetBytes((ushort)0xFEFF).CopyTo(buf, 0x0C);
            Encoding.ASCII.GetBytes("NX  ").CopyTo(buf, 0x20);
            BitConverter.GetBytes((uint)count).CopyTo(buf, 0x24);
            BitConverter.GetBytes((long)infoPtrs).CopyTo(buf, 0x28);
            for (int i = 0; i < count; i++)
            {
                var t = texs[i];
                int b = brtiStart + i * brtiSize;
                BitConverter.GetBytes((long)b).CopyTo(buf, infoPtrs + i * 8);
                Encoding.ASCII.GetBytes("BRTI").CopyTo(buf, b);
                BitConverter.GetBytes((ushort)1).CopyTo(buf, b + 0x12);   // tileMode 1 = linear
                BitConverter.GetBytes((ushort)1).CopyTo(buf, b + 0x16);
                BitConverter.GetBytes((uint)1).CopyTo(buf, b + 0x18);
                BitConverter.GetBytes(t.Format).CopyTo(buf, b + 0x1C);
                BitConverter.GetBytes((uint)t.Width).CopyTo(buf, b + 0x24);
                BitConverter.GetBytes((uint)t.Height).CopyTo(buf, b + 0x28);
                BitConverter.GetBytes((uint)1).CopyTo(buf, b + 0x2C);
                BitConverter.GetBytes((uint)1).CopyTo(buf, b + 0x30);
                BitConverter.GetBytes((uint)t.Linear.Length).CopyTo(buf, b + 0x50);
                BitConverter.GetBytes((long)nameOff[i]).CopyTo(buf, b + 0x60);
                BitConverter.GetBytes((long)(mipPtrs + i * 8)).CopyTo(buf, b + 0x70);
                BitConverter.GetBytes((long)payloadOff[i]).CopyTo(buf, mipPtrs + i * 8);
                Buffer.BlockCopy(t.Linear, 0, buf, payloadOff[i], t.Linear.Length);
            }
            names.ToArray().CopyTo(buf, namesStart);
            return buf;
        }

        public static byte[] EncryptNxFontForTest(byte[] plain)
        {
            uint key = 1231165446u;
            int padded = ((plain.Length + 3) / 4) * 4;
            byte[] outp = new byte[8 + padded];
            WriteBe32(outp, 0, 0x1E1AF836u);
            WriteBe32(outp, 4, (uint)plain.Length ^ key);
            for (int p = 0; p < padded; p += 4)
            {
                uint v = 0;
                for (int j = 0; j < 4; j++)
                {
                    int k = p + j;
                    v |= (uint)(k < plain.Length ? plain[k] : 0) << (8 * (3 - j));
                }
                WriteBe32(outp, 8 + p, v ^ key);
            }
            return outp;
        }

        static void WriteBe32(byte[] d, int o, uint v)
        {
            d[o] = (byte)(v >> 24); d[o + 1] = (byte)(v >> 16); d[o + 2] = (byte)(v >> 8); d[o + 3] = (byte)v;
        }
    }
}
