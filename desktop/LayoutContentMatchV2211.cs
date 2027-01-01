using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    // v2.2.11 Step 3 (last resort only): look inside UI layouts (SARC layout.arc, .bflyt panes)
    // and textures (.bntx, .nutexb) to match edited or older-release mods when Steps 1 and 2
    // did not settle a match. Partial similarity never produces 100% (capped at MaxScore = 94).
    public static class LayoutContentMatchV2211
    {
        public const int MaxScore = 94;
        public const int MaxCandidates = 3;
        public const long MaxEntryBytes = 64L * 1024 * 1024;
        public const long MaxFullArchiveBytes = 100L * 1024 * 1024;
        public const int MaxDecodedTextures = 6;   // v2.2.24: decode top 6 largest textures for CSS/SSS/UI visual comparison

        public sealed class TextureSig
        {
            public string Name = "";
            public int Width;
            public int Height;
            public ulong DHash;
            public bool HasDHash;
        }

        public sealed class LayoutSig
        {
            public Dictionary<string, uint> SarcEntryCrc = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> BflytPanes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public List<TextureSig> Textures = new List<TextureSig>();
            public bool HasData
            {
                get { return SarcEntryCrc.Count > 0 || BflytPanes.Count > 0 || Textures.Count > 0; }
            }
        }

        public sealed class CompareResult
        {
            public double Similarity;       // 0.0 .. 1.0
            public int Score;               // 0 .. MaxScore (never 100)
            public int InnerMatched;
            public int InnerTotal;
            public double PaneJaccard;
            public double TextureSim;
            public string Hint = "";
            public bool Distinctive;        // unique inner CRC matches or uniquely strong visual similarity
            public int UniqueInner;
            public double VisualSim = -1;
            public int VisualMatchedV2224;
            public int VisualTotalV2224;
            public bool VisualVerifiedV2224;
            public bool VisualMismatchV2224;
        }

        // 8x8 grayscale dHash (9x8 sample -> 64 horizontal gradient bits). Cheap perceptual hash.
        public static ulong ComputeDHash(Bitmap bmp)
        {
            if (bmp == null || bmp.Width <= 0 || bmp.Height <= 0) return 0;
            try
            {
                int[,] g = new int[9, 8];
                int w = bmp.Width, h = bmp.Height;
                for (int y = 0; y < 8; y++)
                {
                    int sy = Math.Min(h - 1, (int)((y + 0.5) * h / 8.0));
                    for (int x = 0; x < 9; x++)
                    {
                        int sx = Math.Min(w - 1, (int)((x + 0.5) * w / 9.0));
                        Color c = bmp.GetPixel(sx, sy);
                        g[x, y] = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                    }
                }
                ulong hash = 0;
                int bit = 0;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        if (g[x, y] > g[x + 1, y]) hash |= (1UL << bit);
                        bit++;
                    }
                }
                return hash;
            }
            catch { return 0; }
        }

        public static double DHashSimilarity(ulong a, ulong b)
        {
            ulong x = a ^ b;
            int dist = 0;
            while (x != 0) { dist += (int)(x & 1UL); x >>= 1; }
            return 1.0 - (double)dist / 64.0;
        }

        // Extracts pane names from a Nintendo BFLYT ("FLYT") binary layout file.
        public static List<string> ExtractBflytPanes(byte[] d, int offset, int length)
        {
            var res = new List<string>();
            if (d == null || length < 0x14 || offset < 0 || offset + length > d.Length) return res;
            if (d[offset] != 'F' || d[offset + 1] != 'L' || d[offset + 2] != 'Y' || d[offset + 3] != 'T') return res;
            try
            {
                int hdrSize = BitConverter.ToUInt16(d, offset + 6);
                if (hdrSize < 0x14 || hdrSize >= length) return res;
                int pos = offset + hdrSize;
                int end = offset + length;
                int guard = 0;
                while (pos + 8 <= end && guard++ < 4096)
                {
                    string tag = Encoding.ASCII.GetString(d, pos, 4);
                    int size = (int)BitConverter.ToUInt32(d, pos + 4);
                    if (size < 8 || pos + size > end) break;
                    if (tag == "pan1" || tag == "pic1" || tag == "txt1" || tag == "wnd1" || tag == "bnd1" || tag == "prt1")
                    {
                        if (pos + 0x0C < end && size >= 0x24)
                        {
                            int nameStart = pos + 0x0C;
                            int maxLen = Math.Min(24, end - nameStart);
                            int z = 0;
                            while (z < maxLen && d[nameStart + z] != 0) z++;
                            if (z > 0)
                            {
                                string name = Encoding.ASCII.GetString(d, nameStart, z).Trim();
                                if (name.Length > 0) res.Add(name);
                            }
                        }
                    }
                    pos += size;
                }
            }
            catch { }
            return res;
        }

        // Builds a LayoutSig from a single .arc (SARC), .bntx, or .nutexb byte buffer.
        public static LayoutSig Extract(string fileName, byte[] data)
        {
            var sig = new LayoutSig();
            if (data == null || data.Length < 16) return sig;
            string lower = (fileName ?? "").ToLowerInvariant();
            if (lower.EndsWith(".arc") || (data[0] == 'S' && data[1] == 'A' && data[2] == 'R' && data[3] == 'C'))
            {
                var entries = LayoutArcThumbV1810.ReadSarc(data);
                if (entries != null)
                {
                    var bntxList = new List<LayoutArcThumbV1810.SarcEntry>();
                    foreach (var e in entries)
                    {
                        string en = (e.Name ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
                        if (en.Length == 0 || e.Size <= 0 || e.Offset < 0 || e.Offset + e.Size > data.Length) continue;
                        sig.SarcEntryCrc[en] = DeepFileMatchV2211.Crc32Bytes(data, e.Offset, e.Size);
                        if (en.EndsWith(".bflyt"))
                        {
                            foreach (var pn in ExtractBflytPanes(data, e.Offset, e.Size)) sig.BflytPanes.Add(pn);
                        }
                        else if (en.EndsWith(".bntx"))
                        {
                            bntxList.Add(e);
                        }
                    }
                    // Extract texture names/dimensions and decode up to MaxDecodedTextures largest textures
                    int decoded = 0;
                    foreach (var be in bntxList)
                    {
                        byte[] bdata = new byte[be.Size];
                        Buffer.BlockCopy(data, be.Offset, bdata, 0, be.Size);
                        ExtractBntx(bdata, sig, ref decoded);
                    }
                }
                return sig;
            }
            if (lower.EndsWith(".bntx") || (data[0] == 'B' && data[1] == 'N' && data[2] == 'T' && data[3] == 'X'))
            {
                int decoded = 0;
                ExtractBntx(data, sig, ref decoded);
                return sig;
            }
            if (lower.EndsWith(".nutexb"))
            {
                ExtractNutexb(fileName, data, sig);
                return sig;
            }
            return sig;
        }

        static void ExtractBntx(byte[] bdata, LayoutSig sig, ref int decoded)
        {
            var texs = LayoutArcThumbV1810.ListBntxTextures(bdata);
            if (texs == null || texs.Count == 0) return;
            // Pick largest textures for dHash decoding
            var topIdx = new HashSet<int>(
                texs.Where(t => t.Width >= 32 && t.Height >= 32 && t.Width <= 4096 && t.Height <= 4096)
                    .OrderByDescending(t => (long)t.Width * t.Height)
                    .Take(Math.Max(0, MaxDecodedTextures - decoded))
                    .Select(t => t.Index));
            foreach (var t in texs)
            {
                var ts = new TextureSig { Name = t.Name ?? "", Width = t.Width, Height = t.Height };
                if (topIdx.Contains(t.Index) && decoded < MaxDecodedTextures)
                {
                    try
                    {
                        using (var bmp = LayoutArcThumbV1810.DecodeBntxTexture(bdata, t.Index))
                        {
                            if (bmp != null) { ts.DHash = ComputeDHash(bmp); ts.HasDHash = true; decoded++; }
                        }
                    }
                    catch { }
                }
                sig.Textures.Add(ts);
            }
        }

        static void ExtractNutexb(string fileName, byte[] data, LayoutSig sig)
        {
            try
            {
                var info = NutexbDecoderV17136.ParseFooter(data);
                if (info == null) return;
                var ts = new TextureSig { Name = string.IsNullOrEmpty(info.TextureName) ? Path.GetFileName(fileName ?? "") : info.TextureName, Width = info.Width, Height = info.Height };
                try
                {
                    using (var bmp = NutexbDecoderV17136.DecodeBytes(data))
                    {
                        if (bmp != null) { ts.DHash = ComputeDHash(bmp); ts.HasDHash = true; }
                    }
                }
                catch { }
                sig.Textures.Add(ts);
            }
            catch { }
        }

        static double Jaccard(HashSet<string> a, HashSet<string> b)
        {
            if (a.Count == 0 && b.Count == 0) return -1;
            if (a.Count == 0 || b.Count == 0) return 0;
            int inter = 0;
            foreach (var x in a) if (b.Contains(x)) inter++;
            int uni = a.Count + b.Count - inter;
            return uni > 0 ? (double)inter / uni : 0;
        }

        public const int WeakCap = 84;          // step 3 stays below 85% unless distinctive evidence is strong
        public const double StrongVisual = 0.90;

        static string TexKey(TextureSig t) { return (t.Name ?? "").ToLowerInvariant() + "|" + t.Width + "x" + t.Height; }

        static double BestVisual(LayoutSig local, LayoutSig cand, out int compared)
        {
            compared = 0;
            double sum = 0;
            foreach (var lt in local.Textures)
            {
                if (!lt.HasDHash) continue;
                double best = -1;
                foreach (var ct in cand.Textures)
                {
                    if (!ct.HasDHash) continue;
                    if (lt.Name.Length > 0 && !string.Equals(lt.Name, ct.Name, StringComparison.OrdinalIgnoreCase)) continue;
                    double d = DHashSimilarity(lt.DHash, ct.DHash);
                    if (d > best) best = d;
                }
                if (best >= 0) { sum += best; compared++; }
            }
            return compared > 0 ? sum / compared : -1;
        }

        public static CompareResult Compare(LayoutSig local, LayoutSig cand)
        {
            return Compare(local, cand, new List<LayoutSig>());
        }

        // peers: signatures of the other inspected candidates for the same file. Evidence that also appears in a peer
        // (identical vanilla inner entries, shared panes, shared textures) is discounted; only evidence unique to this
        // candidate counts as distinctive.
        public static CompareResult Compare(LayoutSig local, LayoutSig cand, List<LayoutSig> peers)
        {
            var r = new CompareResult();
            if (local == null || cand == null || !local.HasData || !cand.HasData) return r;
            if (peers == null) peers = new List<LayoutSig>();
            bool havePeers = peers.Count > 0;
            var parts = new List<string>();

            // 1. SARC inner entries: CRC matches, split into unique vs shared-with-peers
            int nameHit = 0, crcHit = 0, shared = 0, unique = 0;
            if (local.SarcEntryCrc.Count > 0 && cand.SarcEntryCrc.Count > 0)
            {
                foreach (var kv in local.SarcEntryCrc)
                {
                    uint cc;
                    if (!cand.SarcEntryCrc.TryGetValue(kv.Key, out cc)) continue;
                    nameHit++;
                    if (cc != kv.Value) continue;
                    crcHit++;
                    bool inPeer = false;
                    foreach (var p in peers)
                    {
                        uint pc;
                        if (p.SarcEntryCrc.TryGetValue(kv.Key, out pc) && pc == kv.Value) { inPeer = true; break; }
                    }
                    if (inPeer) shared++; else unique++;
                }
                r.InnerMatched = crcHit;
                r.InnerTotal = local.SarcEntryCrc.Count;
                r.UniqueInner = unique;
                parts.Add(crcHit + "/" + local.SarcEntryCrc.Count + " inner files match" + (havePeers ? " (" + unique + " unique)" : ""));
            }

            // 2. BFLYT pane names (generic: panes are shared by every mod of the same menu)
            if (local.BflytPanes.Count > 0 && cand.BflytPanes.Count > 0)
                r.PaneJaccard = Jaccard(local.BflytPanes, cand.BflytPanes);

            // 3. Textures: names/dimensions are generic; dHash visual similarity can be distinctive if non-flat and unique to this candidate
            int cmpN;
            double vis = BestVisual(local, cand, out cmpN);
            r.VisualSim = vis;
            double peerVis = -1;
            foreach (var p in peers)
            {
                int n2;
                double v = BestVisual(local, p, out n2);
                if (v > peerVis) peerVis = v;
            }
            int visHit = 0, visTot = 0, largeTightHit = 0;
            foreach (var lt in local.Textures)
            {
                if (!lt.HasDHash || lt.DHash == 0UL) continue;
                int bestDist = 65;
                foreach (var ct in cand.Textures)
                {
                    if (!ct.HasDHash || ct.DHash == 0UL) continue;
                    if (lt.Name.Length > 0 && !string.Equals(lt.Name, ct.Name, StringComparison.OrdinalIgnoreCase)) continue;
                    int d = ImageMatchV2215.HammingDistance(lt.DHash, ct.DHash);
                    if (d < bestDist) bestDist = d;
                }
                if (bestDist <= 64)
                {
                    visTot++;
                    if (bestDist <= 6) visHit++;
                    if (bestDist <= 4 && (long)lt.Width * lt.Height >= 65536L) largeTightHit++;
                }
            }
            r.VisualMatchedV2224 = visHit;
            r.VisualTotalV2224 = visTot;

            int total = Math.Max(1, local.SarcEntryCrc.Count);
            double crcFrac = (double)crcHit / total;
            double uniqueFrac = (double)unique / total;
            double generic = 0.5 * crcFrac + 0.25 * Math.Max(0, (double)nameHit / total) + 0.25 * Math.Max(0, r.PaneJaccard);
            if (local.SarcEntryCrc.Count == 0) generic = Math.Max(0, r.PaneJaccard) * 0.5 + (vis >= 0 ? vis * 0.5 : 0);
            int weak = (int)Math.Round(45.0 + 35.0 * Math.Max(0, Math.Min(1, generic)));
            weak = Math.Min(WeakCap - 4, weak);   // generic evidence alone tops out at 80

            bool uniqueCrcStrong = havePeers ? ((unique >= 3 && uniqueFrac >= 0.05) || (unique >= 2 && crcFrac >= 0.999)) : crcFrac >= 0.999 && crcHit >= 2;
            bool visualStrong = vis >= StrongVisual && (havePeers ? (vis >= peerVis + 0.06 && visHit >= 1) : (visHit >= 2 || largeTightHit >= 1));
            r.VisualVerifiedV2224 = visualStrong;
            if (visualStrong && visTot > 0) parts.Add("textures match visually (" + visHit + "/" + visTot + ")");
            else if (vis >= 0) parts.Add("textures " + (int)Math.Round(vis * 100) + "% visual");
            int score = weak;
            if (uniqueCrcStrong)
            {
                double f = havePeers ? uniqueFrac : crcFrac;
                score = Math.Max(score, (int)Math.Round(85.0 + 9.0 * Math.Min(1.0, Math.Max(f, unique >= 2 ? 0.5 : 0.2))));
            }
            if (visualStrong)
                score = Math.Max(score, Math.Min(90, (int)Math.Round(85.0 + 5.0 * Math.Min(1.0, (vis - StrongVisual) / (1.0 - StrongVisual)))));
            // v2.2.24: detect active visual mismatch on the largest non-flat texture (e.g. swapped CSS wallpaper).
            // Shared vanilla SARC entries (.bflan/.bflyt) must not mask a completely different primary background texture.
            if (!visualStrong)
            {
                TextureSig topLocal = null;
                long topArea = 0;
                foreach (var lt in local.Textures)
                {
                    if (!lt.HasDHash || lt.DHash == 0UL) continue;
                    long area = (long)lt.Width * lt.Height;
                    if (area > topArea) { topArea = area; topLocal = lt; }
                }
                if (topLocal != null && topArea >= 262144L)
                {
                    int bestTopDist = -1;
                    bool sawCandSame = false;
                    foreach (var ct in cand.Textures)
                    {
                        if (!ct.HasDHash) continue;
                        if (topLocal.Name.Length > 0 && !string.Equals(topLocal.Name, ct.Name, StringComparison.OrdinalIgnoreCase)) continue;
                        sawCandSame = true;
                        int d = ct.DHash == 0UL ? 64 : ImageMatchV2215.HammingDistance(topLocal.DHash, ct.DHash);
                        if (bestTopDist < 0 || d < bestTopDist) bestTopDist = d;
                    }
                    if (sawCandSame && bestTopDist >= 20)
                    {
                        r.VisualMismatchV2224 = true;
                        uniqueCrcStrong = false;
                        score = Math.Min(score, 35);
                    }
                }
            }
            r.Distinctive = !r.VisualMismatchV2224 && (uniqueCrcStrong || visualStrong);
            if (!r.Distinctive) score = Math.Min(score, WeakCap);
            r.Score = Math.Max(0, Math.Min(MaxScore, score));
            r.Similarity = r.Score / 100.0;
            if (r.VisualMismatchV2224) r.Hint = "textures differ visually ✗";
            else if (parts.Count > 0) r.Hint = "layout/texture: " + string.Join(", ", parts.ToArray()) + (r.Distinctive ? " ✓" : " (generic)");
            return r;
        }

        // ---- signature cache ----
        public static void SaveSig(string path, LayoutSig s)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var sb = new StringBuilder("LSIG2224\n");
                foreach (var kv in s.SarcEntryCrc) sb.Append("S\t").Append(kv.Key.Replace('\t', ' ')).Append('\t').Append(kv.Value).Append('\n');
                foreach (var p in s.BflytPanes) sb.Append("P\t").Append(p.Replace('\t', ' ')).Append('\n');
                foreach (var t in s.Textures) sb.Append("T\t").Append((t.Name ?? "").Replace('\t', ' ')).Append('\t').Append(t.Width).Append('\t').Append(t.Height).Append('\t').Append(t.DHash).Append('\t').Append(t.HasDHash ? "1" : "0").Append('\n');
                File.WriteAllText(path, sb.ToString());
            }
            catch { }
        }

        public static LayoutSig LoadSig(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var lines = File.ReadAllLines(path);
                if (lines.Length == 0 || lines[0] != "LSIG2224") return null;
                var s = new LayoutSig();
                for (int i = 1; i < lines.Length; i++)
                {
                    var p = lines[i].Split('\t');
                    if (p[0] == "S" && p.Length >= 3) s.SarcEntryCrc[p[1]] = uint.Parse(p[2]);
                    else if (p[0] == "P" && p.Length >= 2) s.BflytPanes.Add(p[1]);
                    else if (p[0] == "T" && p.Length >= 6) s.Textures.Add(new TextureSig { Name = p[1], Width = int.Parse(p[2]), Height = int.Parse(p[3]), DHash = ulong.Parse(p[4]), HasDHash = p[5] == "1" });
                }
                return s.HasData ? s : null;
            }
            catch { return null; }
        }
    }
}
