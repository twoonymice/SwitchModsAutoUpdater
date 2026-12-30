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
        public const int MaxDecodedTextures = 3;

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

        public static CompareResult Compare(LayoutSig local, LayoutSig cand)
        {
            var r = new CompareResult();
            if (local == null || cand == null || !local.HasData || !cand.HasData) return r;

            double weightSum = 0, scoreSum = 0;
            var parts = new List<string>();

            // 1. SARC inner file names & per-entry CRC32 hashes
            if (local.SarcEntryCrc.Count > 0 && cand.SarcEntryCrc.Count > 0)
            {
                int nameHit = 0, crcHit = 0;
                foreach (var kv in local.SarcEntryCrc)
                {
                    uint cc;
                    if (cand.SarcEntryCrc.TryGetValue(kv.Key, out cc))
                    {
                        nameHit++;
                        if (cc == kv.Value) crcHit++;
                    }
                }
                r.InnerMatched = crcHit;
                r.InnerTotal = local.SarcEntryCrc.Count;
                double nameFrac = (double)nameHit / local.SarcEntryCrc.Count;
                double crcFrac = (double)crcHit / local.SarcEntryCrc.Count;
                scoreSum += (0.75 * crcFrac + 0.25 * nameFrac) * 0.55;
                weightSum += 0.55;
                parts.Add(crcHit + "/" + local.SarcEntryCrc.Count + " inner files match");
            }

            // 2. BFLYT pane names
            if (local.BflytPanes.Count > 0 && cand.BflytPanes.Count > 0)
            {
                r.PaneJaccard = Jaccard(local.BflytPanes, cand.BflytPanes);
                if (r.PaneJaccard >= 0)
                {
                    scoreSum += r.PaneJaccard * 0.15;
                    weightSum += 0.15;
                    if (r.PaneJaccard >= 0.5) parts.Add("panes " + (int)Math.Round(r.PaneJaccard * 100) + "%");
                }
            }

            // 3. BNTX / NUTEXB texture names, dimensions, and dHash visual similarity
            if (local.Textures.Count > 0 && cand.Textures.Count > 0)
            {
                var cmap = new Dictionary<string, TextureSig>(StringComparer.OrdinalIgnoreCase);
                foreach (var ct in cand.Textures) if (ct.Name.Length > 0 && !cmap.ContainsKey(ct.Name)) cmap[ct.Name] = ct;
                int nameDimHit = 0, dhashCount = 0;
                double dhashSum = 0;
                foreach (var lt in local.Textures)
                {
                    TextureSig ct;
                    if (lt.Name.Length > 0 && cmap.TryGetValue(lt.Name, out ct))
                    {
                        if (ct.Width == lt.Width && ct.Height == lt.Height) nameDimHit++;
                        if (lt.HasDHash && ct.HasDHash) { dhashSum += DHashSimilarity(lt.DHash, ct.DHash); dhashCount++; }
                    }
                    else if (local.Textures.Count == 1 && cand.Textures.Count == 1)
                    {
                        ct = cand.Textures[0];
                        if (ct.Width == lt.Width && ct.Height == lt.Height) nameDimHit++;
                        if (lt.HasDHash && ct.HasDHash) { dhashSum += DHashSimilarity(lt.DHash, ct.DHash); dhashCount++; }
                    }
                }
                double ndFrac = (double)nameDimHit / local.Textures.Count;
                double texSim = dhashCount > 0 ? (0.4 * ndFrac + 0.6 * (dhashSum / dhashCount)) : ndFrac;
                r.TextureSim = texSim;
                scoreSum += texSim * 0.30;
                weightSum += 0.30;
                if (dhashCount > 0) parts.Add("textures " + (int)Math.Round((dhashSum / dhashCount) * 100) + "% visual");
                else if (nameDimHit > 0) parts.Add(nameDimHit + "/" + local.Textures.Count + " textures");
            }

            if (weightSum <= 0) return r;
            r.Similarity = Math.Max(0.0, Math.Min(1.0, scoreSum / weightSum));
            // Partial similarity never produces 100% (strictly capped at MaxScore = 94).
            if (r.Similarity >= 0.35)
            {
                int sc = (int)Math.Round(55.0 + 39.0 * r.Similarity);
                r.Score = Math.Min(MaxScore, Math.Max(0, sc));
            }
            if (parts.Count > 0) r.Hint = "layout/texture: " + string.Join(", ", parts.ToArray());
            return r;
        }
    }
}
