// v1.8.0: Pure C# 5 BC4, BC5, and BC6H texture block decoders (shared by BntxDecoderV166
// and NutexbDecoderV17136) + ui_stage_db.prcxml stage ID parser for direct stage_2/stage_3 preview mapping.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace SwitchAutoUpdater
{
    public static class ExtraTexDecodersV180
    {
        static void DecodeBc4Channel(byte[] src, int off, bool signed, byte[] out16)
        {
            if (off + 8 > src.Length) return;
            int e0 = signed ? (int)(sbyte)src[off] : (int)src[off];
            int e1 = signed ? (int)(sbyte)src[off + 1] : (int)src[off + 1];
            int[] pal = new int[8];
            pal[0] = e0;
            pal[1] = e1;
            if (e0 > e1)
            {
                pal[2] = (6 * e0 + 1 * e1) / 7;
                pal[3] = (5 * e0 + 2 * e1) / 7;
                pal[4] = (4 * e0 + 3 * e1) / 7;
                pal[5] = (3 * e0 + 4 * e1) / 7;
                pal[6] = (2 * e0 + 5 * e1) / 7;
                pal[7] = (1 * e0 + 6 * e1) / 7;
            }
            else
            {
                pal[2] = (4 * e0 + 1 * e1) / 5;
                pal[3] = (3 * e0 + 2 * e1) / 5;
                pal[4] = (2 * e0 + 3 * e1) / 5;
                pal[5] = (1 * e0 + 4 * e1) / 5;
                pal[6] = signed ? -127 : 0;
                pal[7] = signed ? 127 : 255;
            }

            ulong bits = 0;
            for (int i = 0; i < 6; i++)
                bits |= ((ulong)src[off + 2 + i]) << (8 * i);

            for (int i = 0; i < 16; i++)
            {
                int idx = (int)((bits >> (i * 3)) & 7UL);
                int v = pal[idx];
                if (signed) v = Math.Max(0, Math.Min(255, v + 128));
                else v = Math.Max(0, Math.Min(255, v));
                out16[i] = (byte)v;
            }
        }

        public static void DecodeBc4(byte[] src, int w, int h, byte[] bgra, bool signed)
        {
            int bxCount = (w + 3) / 4;
            int byCount = (h + 3) / 4;
            byte[] ch = new byte[16];
            for (int by = 0; by < byCount; by++)
            {
                for (int bx = 0; bx < bxCount; bx++)
                {
                    int off = (by * bxCount + bx) * 8;
                    DecodeBc4Channel(src, off, signed, ch);
                    for (int py = 0; py < 4; py++)
                    {
                        int y = by * 4 + py;
                        if (y >= h) continue;
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px;
                            if (x >= w) continue;
                            byte v = ch[py * 4 + px];
                            int d = (y * w + x) * 4;
                            bgra[d + 0] = v;
                            bgra[d + 1] = v;
                            bgra[d + 2] = v;
                            bgra[d + 3] = 255;
                        }
                    }
                }
            }
        }

        public static void DecodeBc5(byte[] src, int w, int h, byte[] bgra, bool signed)
        {
            int bxCount = (w + 3) / 4;
            int byCount = (h + 3) / 4;
            byte[] rCh = new byte[16];
            byte[] gCh = new byte[16];
            for (int by = 0; by < byCount; by++)
            {
                for (int bx = 0; bx < bxCount; bx++)
                {
                    int off = (by * bxCount + bx) * 16;
                    DecodeBc4Channel(src, off, signed, rCh);
                    DecodeBc4Channel(src, off + 8, signed, gCh);
                    for (int py = 0; py < 4; py++)
                    {
                        int y = by * 4 + py;
                        if (y >= h) continue;
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px;
                            if (x >= w) continue;
                            byte rv = rCh[py * 4 + px];
                            byte gv = gCh[py * 4 + px];
                            double nx = (rv / 127.5) - 1.0;
                            double ny = (gv / 127.5) - 1.0;
                            double nz2 = Math.Max(0.0, 1.0 - nx * nx - ny * ny);
                            byte bv = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((Math.Sqrt(nz2) * 0.5 + 0.5) * 255.0)));
                            int d = (y * w + x) * 4;
                            bgra[d + 0] = bv;
                            bgra[d + 1] = gv;
                            bgra[d + 2] = rv;
                            bgra[d + 3] = 255;
                        }
                    }
                }
            }
        }

        // Half-float (IEEE 754 binary16) -> Reinhard tone-mapped sRGB 8-bit
        static byte HalfToSrgbByte(int h16, bool signed)
        {
            int sign = (h16 >> 15) & 1;
            int exp = (h16 >> 10) & 0x1F;
            int mant = h16 & 0x3FF;
            double val;
            if (exp == 0) val = (mant / 1024.0) * Math.Pow(2.0, -14.0);
            else if (exp == 31) val = 65504.0;
            else val = (1.0 + mant / 1024.0) * Math.Pow(2.0, exp - 15);
            if (signed && sign != 0) val = -val;
            if (val <= 0.0) return 0;
            double mapped = val / (1.0 + val);
            double srgb = Math.Pow(mapped, 1.0 / 2.2);
            int b = (int)Math.Round(srgb * 255.0);
            return (byte)Math.Max(0, Math.Min(255, b));
        }

        static int ReadBits128(byte[] buf, int off, int bitPos, int count)
        {
            int val = 0;
            for (int i = 0; i < count; i++)
            {
                int bp = bitPos + i;
                int byteIdx = off + (bp >> 3);
                if (byteIdx < buf.Length)
                {
                    int bit = (buf[byteIdx] >> (bp & 7)) & 1;
                    val |= (bit << i);
                }
            }
            return val;
        }

        static int UnquantizeBc6h(int val, int bits, bool signed)
        {
            if (!signed)
            {
                if (bits >= 15) return val;
                if (val == 0) return 0;
                if (val == ((1 << bits) - 1)) return 0xFFFF;
                return ((val << 16) + 0x8000) >> bits;
            }
            bool neg = false;
            if (bits < 16 && (val & (1 << (bits - 1))) != 0)
            {
                val |= ~((1 << bits) - 1);
            }
            if (val < 0) { neg = true; val = -val; }
            int unq;
            if (bits >= 16) unq = val;
            else if (val == 0) unq = 0;
            else if (val >= ((1 << (bits - 1)) - 1)) unq = 0x7FFF;
            else unq = ((val << 15) + 0x4000) >> (bits - 1);
            return neg ? -unq : unq;
        }

        static int FinishUnquantizeBc6h(int val, bool signed)
        {
            if (!signed) return (val * 31) >> 6;
            if (val < 0) return (int)((((-val) * 31) >> 5) | 0x8000);
            return (val * 31) >> 5;
        }

        static readonly int[] Bc6Weights3 = { 0, 9, 18, 27, 37, 46, 55, 64 };
        static readonly int[] Bc6Weights4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

        // Compact BC6H HDR decoder (handles 1-subset modes 10..13 cleanly and extracts
        // base RGB endpoints for 2-subset modes 0..9, tone-mapping HDR half-float -> sRGB).
        public static void DecodeBc6h(byte[] src, int w, int h, byte[] bgra, bool signed)
        {
            int bxCount = (w + 3) / 4;
            int byCount = (h + 3) / 4;
            for (int by = 0; by < byCount; by++)
            {
                for (int bx = 0; bx < bxCount; bx++)
                {
                    int off = (by * bxCount + bx) * 16;
                    if (off + 16 > src.Length) continue;
                    int m2 = ReadBits128(src, off, 0, 2);
                    int m5 = ReadBits128(src, off, 0, 5);
                    bool oneSubset = (m2 >= 2) && (m5 == 3 || m5 == 7 || m5 == 11 || m5 == 15);
                    int r0, g0, b0, r1, g1, b1;
                    int epBits = 10;

                    if (m5 == 3) // Mode 10: 10-bit untransformed endpoints, 1 subset
                    {
                        epBits = 10;
                        r0 = ReadBits128(src, off, 5, 10);
                        g0 = ReadBits128(src, off, 15, 10);
                        b0 = ReadBits128(src, off, 25, 10);
                        r1 = ReadBits128(src, off, 35, 10);
                        g1 = ReadBits128(src, off, 45, 10);
                        b1 = ReadBits128(src, off, 55, 10);
                    }
                    else if (m5 == 7) // Mode 11: 11-bit base + 9-bit delta, 1 subset
                    {
                        epBits = 11;
                        r0 = ReadBits128(src, off, 5, 10) | (ReadBits128(src, off, 44, 1) << 10);
                        g0 = ReadBits128(src, off, 15, 10) | (ReadBits128(src, off, 54, 1) << 10);
                        b0 = ReadBits128(src, off, 25, 10) | (ReadBits128(src, off, 64, 1) << 10);
                        int dr = SignExtend(ReadBits128(src, off, 35, 9), 9);
                        int dg = SignExtend(ReadBits128(src, off, 45, 9), 9);
                        int db = SignExtend(ReadBits128(src, off, 55, 9), 9);
                        r1 = (r0 + dr) & 0x7FF; g1 = (g0 + dg) & 0x7FF; b1 = (b0 + db) & 0x7FF;
                    }
                    else if (m5 == 11) // Mode 12: 12-bit base + 8-bit delta, 1 subset
                    {
                        epBits = 12;
                        r0 = ReadBits128(src, off, 5, 10) | (ReadBits128(src, off, 43, 2) << 10);
                        g0 = ReadBits128(src, off, 15, 10) | (ReadBits128(src, off, 53, 2) << 10);
                        b0 = ReadBits128(src, off, 25, 10) | (ReadBits128(src, off, 63, 2) << 10);
                        int dr = SignExtend(ReadBits128(src, off, 35, 8), 8);
                        int dg = SignExtend(ReadBits128(src, off, 45, 8), 8);
                        int db = SignExtend(ReadBits128(src, off, 55, 8), 8);
                        r1 = (r0 + dr) & 0xFFF; g1 = (g0 + dg) & 0xFFF; b1 = (b0 + db) & 0xFFF;
                    }
                    else
                    {
                        // 2-subset modes (0..9) or mode 13: extract primary 10-bit base RGB endpoints
                        epBits = 10;
                        int bitStart = (m2 < 2) ? 5 : 5;
                        r0 = ReadBits128(src, off, bitStart, 10);
                        g0 = ReadBits128(src, off, bitStart + 10, 10);
                        b0 = ReadBits128(src, off, bitStart + 20, 10);
                        r1 = r0; g1 = g0; b1 = b0;
                    }

                    int ur0 = UnquantizeBc6h(r0, epBits, signed);
                    int ug0 = UnquantizeBc6h(g0, epBits, signed);
                    int ub0 = UnquantizeBc6h(b0, epBits, signed);
                    int ur1 = UnquantizeBc6h(r1, epBits, signed);
                    int ug1 = UnquantizeBc6h(g1, epBits, signed);
                    int ub1 = UnquantizeBc6h(b1, epBits, signed);

                    int idxBit = oneSubset ? 65 : 82;
                    for (int py = 0; py < 4; py++)
                    {
                        int y = by * 4 + py;
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px;
                            int pix = py * 4 + px;
                            int wgt = 0;
                            if (oneSubset)
                            {
                                int nb = (pix == 0) ? 3 : 4;
                                int idx = ReadBits128(src, off, idxBit, nb);
                                idxBit += nb;
                                wgt = Bc6Weights4[idx & 15];
                            }
                            else
                            {
                                int nb = (pix == 0) ? 2 : 3;
                                int idx = ReadBits128(src, off, idxBit, nb);
                                idxBit += nb;
                                wgt = Bc6Weights3[idx & 7];
                            }
                            if (y >= h || x >= w) continue;
                            int ir = FinishUnquantizeBc6h(((64 - wgt) * ur0 + wgt * ur1 + 32) >> 6, signed);
                            int ig = FinishUnquantizeBc6h(((64 - wgt) * ug0 + wgt * ug1 + 32) >> 6, signed);
                            int ib = FinishUnquantizeBc6h(((64 - wgt) * ub0 + wgt * ub1 + 32) >> 6, signed);
                            int d = (y * w + x) * 4;
                            bgra[d + 0] = HalfToSrgbByte(ib, signed);
                            bgra[d + 1] = HalfToSrgbByte(ig, signed);
                            bgra[d + 2] = HalfToSrgbByte(ir, signed);
                            bgra[d + 3] = 255;
                        }
                    }
                }
            }
        }

        static int SignExtend(int val, int bits)
        {
            int shift = 32 - bits;
            return (val << shift) >> shift;
        }
    }

    // v1.8.0: Parses ui_stage_db.prcxml inside a stage mod (including prebuilt;/stream;/romfs roots)
    // to map custom stage folder names directly to their ui_stage_id / name_id preview filenames.
    public static class StageDbPrcXmlV180
    {
        public static List<string> ExtractStageHints(string modDir)
        {
            var hints = new List<string>();
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return hints;
            try
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string root in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
                {
                    string dbDir = Path.Combine(root, "ui", "param", "database");
                    if (!Directory.Exists(dbDir)) continue;
                    string[] files;
                    try { files = Directory.GetFiles(dbDir, "*stage_db*.prcxml", SearchOption.TopDirectoryOnly); }
                    catch { continue; }
                    foreach (string f in files)
                    {
                        try
                        {
                            var doc = XDocument.Load(f);
                            foreach (var el in doc.Descendants())
                            {
                                var hashAttr = el.Attribute("hash");
                                if (hashAttr == null) continue;
                                string h = (hashAttr.Value ?? "").Trim().ToLowerInvariant();
                                if (h != "ui_stage_id" && h != "name_id" && h != "stage_place_id" && h != "ui_series_id")
                                    continue;
                                string val = (el.Value ?? "").Trim().ToLowerInvariant();
                                if (val.Length == 0) continue;
                                if (val.StartsWith("ui_stage_")) val = val.Substring("ui_stage_".Length);
                                if (val.StartsWith("stage_")) val = val.Substring("stage_".Length);
                                if (val.Length >= 2 && val != "none" && val != "random" && seen.Add(val))
                                    hints.Add(val);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return hints;
        }
    }
}
