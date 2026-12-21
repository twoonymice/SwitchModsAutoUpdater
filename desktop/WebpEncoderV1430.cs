// v1.4.30: Pure managed C# (.NET Framework 4.x) WebP Lossless (VP8L) encoder for ARCropolis preview.webp.
// Zero external DLLs or runtime dependencies — decodes PNG/JPEG/BMP/GIF via WPF BitmapDecoder, resizes cleanly
// to ARCropolis-friendly dimensions, and writes a spec-compliant RIFF....WEBP (VP8L) file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class WebpEncoderV1430
    {
        public const int DefaultMaxWidth = 480;
        public const int DefaultMaxHeight = 270;

        static readonly int[] CodeLengthCodeOrder = { 17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };

        sealed class BitWriter
        {
            readonly List<byte> buf = new List<byte>(4096);
            ulong bits = 0;
            int bitCount = 0;

            public void WriteBits(int value, int count)
            {
                if (count <= 0) return;
                bits |= ((ulong)(uint)value & ((1UL << count) - 1UL)) << bitCount;
                bitCount += count;
                while (bitCount >= 8)
                {
                    buf.Add((byte)(bits & 0xFF));
                    bits >>= 8;
                    bitCount -= 8;
                }
            }

            public byte[] Finish()
            {
                if (bitCount > 0)
                {
                    buf.Add((byte)(bits & 0xFF));
                    bits = 0;
                    bitCount = 0;
                }
                return buf.ToArray();
            }
        }

        public static bool IsValidWebp(byte[] data)
        {
            if (data == null || data.Length < 20) return false;
            if (data[0] != (byte)'R' || data[1] != (byte)'I' || data[2] != (byte)'F' || data[3] != (byte)'F') return false;
            if (data[8] != (byte)'W' || data[9] != (byte)'E' || data[10] != (byte)'B' || data[11] != (byte)'P') return false;
            uint riffSize = (uint)(data[4] | (data[5] << 8) | (data[6] << 16) | (data[7] << 24));
            if (riffSize + 8 != (uint)data.Length) return false;
            bool vp8 = data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8'
                && (data[15] == (byte)' ' || data[15] == (byte)'L' || data[15] == (byte)'X');
            return vp8;
        }

        // Converts PNG/JPEG/BMP/GIF/WebP bytes into a valid RIFF....WEBP (VP8L) byte array resized to fit maxWidth x maxHeight.
        public static byte[] ConvertImageBytesToWebp(byte[] imageBytes, int maxWidth = DefaultMaxWidth, int maxHeight = DefaultMaxHeight)
        {
            if (imageBytes == null || imageBytes.Length < 8)
                throw new ArgumentException("Image data is empty.");

            // If already a reasonably sized valid WebP and WPF cannot decode it (older Windows without WebP WIC), pass through.
            if (IsValidWebp(imageBytes))
            {
                try
                {
                    var decoded = DecodeAndResizeBgra32(imageBytes, maxWidth, maxHeight);
                    return EncodeBgra32ToWebp(decoded.Pixels, decoded.Width, decoded.Height);
                }
                catch
                {
                    return imageBytes;
                }
            }

            var img = DecodeAndResizeBgra32(imageBytes, maxWidth, maxHeight);
            return EncodeBgra32ToWebp(img.Pixels, img.Width, img.Height);
        }

        sealed class DecodedBgra
        {
            public byte[] Pixels;
            public int Width;
            public int Height;
        }

        static DecodedBgra DecodeAndResizeBgra32(byte[] imageBytes, int maxWidth, int maxHeight)
        {
            using (var ms = new MemoryStream(imageBytes))
            {
                var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (decoder.Frames == null || decoder.Frames.Count == 0)
                    throw new InvalidOperationException("No image frames found.");
                BitmapSource src = decoder.Frames[0];
                int w = src.PixelWidth;
                int h = src.PixelHeight;
                if (w <= 0 || h <= 0) throw new InvalidOperationException("Invalid image dimensions.");

                if (maxWidth > 0 && maxHeight > 0 && (w > maxWidth || h > maxHeight))
                {
                    double sx = (double)maxWidth / w;
                    double sy = (double)maxHeight / h;
                    double scale = Math.Min(sx, sy);
                    var tb = new TransformedBitmap(src, new ScaleTransform(scale, scale));
                    tb.Freeze();
                    src = tb;
                    w = Math.Max(1, src.PixelWidth);
                    h = Math.Max(1, src.PixelHeight);
                }

                if (src.Format != PixelFormats.Bgra32)
                {
                    var fcb = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                    fcb.Freeze();
                    src = fcb;
                }

                int stride = w * 4;
                var pixels = new byte[stride * h];
                src.CopyPixels(pixels, stride, 0);
                return new DecodedBgra { Pixels = pixels, Width = w, Height = h };
            }
        }

        // Encodes BGRA32 pixels into a spec-compliant RIFF....WEBP (VP8L lossless) byte array.
        public static byte[] EncodeBgra32ToWebp(byte[] bgra, int width, int height)
        {
            if (bgra == null) throw new ArgumentNullException("bgra");
            if (width <= 0 || height <= 0 || width > 16384 || height > 16384)
                throw new ArgumentOutOfRangeException("width", "Dimensions must be between 1 and 16384.");
            int pixelCount = width * height;
            if (bgra.Length < pixelCount * 4)
                throw new ArgumentException("BGRA buffer is too small for the given dimensions.");

            var gFreq = new int[280];
            var rFreq = new int[256];
            var bFreq = new int[256];
            var aFreq = new int[256];
            bool hasAlpha = false;

            for (int i = 0; i < pixelCount; i++)
            {
                int o = i * 4;
                bFreq[bgra[o]]++;
                gFreq[bgra[o + 1]]++;
                rFreq[bgra[o + 2]]++;
                byte a = bgra[o + 3];
                aFreq[a]++;
                if (a != 255) hasAlpha = true;
            }

            var bw = new BitWriter();
            // VP8L signature + header (5 bytes = 40 bits)
            bw.WriteBits(0x2F, 8);
            bw.WriteBits(width - 1, 14);
            bw.WriteBits(height - 1, 14);
            bw.WriteBits(hasAlpha ? 1 : 0, 1);
            bw.WriteBits(0, 3); // version = 0

            // No transforms, no color cache, no meta-Huffman
            bw.WriteBits(0, 1);
            bw.WriteBits(0, 1);
            bw.WriteBits(0, 1);

            int[] gCodes, gLens, rCodes, rLens, bCodes, bLens, aCodes, aLens, dCodes, dLens;
            WritePrefixCode(bw, gFreq, 280, out gCodes, out gLens);
            WritePrefixCode(bw, rFreq, 256, out rCodes, out rLens);
            WritePrefixCode(bw, bFreq, 256, out bCodes, out bLens);
            WritePrefixCode(bw, aFreq, 256, out aCodes, out aLens);
            WritePrefixCode(bw, new int[40], 40, out dCodes, out dLens);

            // Literal pixel stream (VP8L order: Green, Red, Blue, Alpha)
            for (int i = 0; i < pixelCount; i++)
            {
                int o = i * 4;
                byte b = bgra[o];
                byte g = bgra[o + 1];
                byte r = bgra[o + 2];
                byte a = bgra[o + 3];
                if (gLens[g] > 0) bw.WriteBits(gCodes[g], gLens[g]);
                if (rLens[r] > 0) bw.WriteBits(rCodes[r], rLens[r]);
                if (bLens[b] > 0) bw.WriteBits(bCodes[b], bLens[b]);
                if (aLens[a] > 0) bw.WriteBits(aCodes[a], aLens[a]);
            }

            byte[] vp8l = bw.Finish();
            int pad = (vp8l.Length & 1);
            int riffPayload = 4 + 8 + vp8l.Length + pad;
            var outBytes = new byte[8 + riffPayload];

            // RIFF header
            outBytes[0] = (byte)'R'; outBytes[1] = (byte)'I'; outBytes[2] = (byte)'F'; outBytes[3] = (byte)'F';
            WriteU32LE(outBytes, 4, (uint)riffPayload);
            outBytes[8] = (byte)'W'; outBytes[9] = (byte)'E'; outBytes[10] = (byte)'B'; outBytes[11] = (byte)'P';

            // VP8L chunk header
            outBytes[12] = (byte)'V'; outBytes[13] = (byte)'P'; outBytes[14] = (byte)'8'; outBytes[15] = (byte)'L';
            WriteU32LE(outBytes, 16, (uint)vp8l.Length);
            Buffer.BlockCopy(vp8l, 0, outBytes, 20, vp8l.Length);
            return outBytes;
        }

        static void WriteU32LE(byte[] dst, int offset, uint val)
        {
            dst[offset] = (byte)(val & 0xFF);
            dst[offset + 1] = (byte)((val >> 8) & 0xFF);
            dst[offset + 2] = (byte)((val >> 16) & 0xFF);
            dst[offset + 3] = (byte)((val >> 24) & 0xFF);
        }

        static int ReverseBits(int code, int len)
        {
            int rev = 0;
            for (int i = 0; i < len; i++)
            {
                rev = (rev << 1) | (code & 1);
                code >>= 1;
            }
            return rev;
        }

        static void WritePrefixCode(BitWriter bw, int[] freqs, int alphabetSize, out int[] codes, out int[] lens)
        {
            codes = new int[alphabetSize];
            lens = new int[alphabetSize];

            var used = new List<int>();
            for (int i = 0; i < alphabetSize; i++)
                if (freqs[i] > 0) used.Add(i);

            if (used.Count == 0)
            {
                // Simple 1-symbol code with symbol 0
                bw.WriteBits(1, 1); // is_simple
                bw.WriteBits(0, 1); // num_symbols - 1 = 0
                bw.WriteBits(0, 1); // is_first_8bits = 0
                bw.WriteBits(0, 1); // symbol0 = 0
                return;
            }

            if (used.Count == 1)
            {
                int s0 = used[0];
                bw.WriteBits(1, 1);
                bw.WriteBits(0, 1);
                if (s0 <= 1) { bw.WriteBits(0, 1); bw.WriteBits(s0, 1); }
                else { bw.WriteBits(1, 1); bw.WriteBits(s0, 8); }
                lens[s0] = 0;
                codes[s0] = 0;
                return;
            }

            if (used.Count == 2)
            {
                int s0 = used[0], s1 = used[1];
                bw.WriteBits(1, 1);
                bw.WriteBits(1, 1); // num_symbols - 1 = 1
                if (s0 <= 1) { bw.WriteBits(0, 1); bw.WriteBits(s0, 1); }
                else { bw.WriteBits(1, 1); bw.WriteBits(s0, 8); }
                bw.WriteBits(s1, 8);
                lens[s0] = 1; codes[s0] = 0;
                lens[s1] = 1; codes[s1] = 1;
                return;
            }

            // Normal canonical Huffman code (max length 15)
            lens = BuildLengthLimitedHuffman(freqs, alphabetSize, 15);
            codes = BuildCanonicalReversedCodes(lens);

            // RLE-encode lens[0..alphabetSize-1] using VP8L code-length symbols (0..15, 16, 17, 18)
            var rleSyms = new List<int>();
            var rleExtraBits = new List<int>();
            var rleExtraVal = new List<int>();
            int prevNonZero = 8;
            int idx = 0;
            while (idx < alphabetSize)
            {
                int cur = lens[idx];
                int run = 1;
                while (idx + run < alphabetSize && lens[idx + run] == cur) run++;

                if (cur == 0)
                {
                    while (run > 0)
                    {
                        if (run >= 11)
                        {
                            int take = Math.Min(run, 138);
                            rleSyms.Add(18); rleExtraBits.Add(7); rleExtraVal.Add(take - 11);
                            run -= take;
                        }
                        else if (run >= 3)
                        {
                            int take = Math.Min(run, 10);
                            rleSyms.Add(17); rleExtraBits.Add(3); rleExtraVal.Add(take - 3);
                            run -= take;
                        }
                        else
                        {
                            rleSyms.Add(0); rleExtraBits.Add(0); rleExtraVal.Add(0);
                            run--;
                        }
                    }
                }
                else
                {
                    // Emit first occurrence if it differs from prevNonZero (or always emit first then repeat rest)
                    rleSyms.Add(cur); rleExtraBits.Add(0); rleExtraVal.Add(0);
                    prevNonZero = cur;
                    run--;
                    while (run > 0)
                    {
                        if (run >= 3)
                        {
                            int take = Math.Min(run, 6);
                            rleSyms.Add(16); rleExtraBits.Add(2); rleExtraVal.Add(take - 3);
                            run -= take;
                        }
                        else
                        {
                            rleSyms.Add(cur); rleExtraBits.Add(0); rleExtraVal.Add(0);
                            run--;
                        }
                    }
                }
                idx += (lens[idx] == cur ? 0 : 0); // advance below
                // Advance by full run
                int adv = 1;
                while (idx + adv < alphabetSize && lens[idx + adv] == cur) adv++;
                idx += adv;
            }

            var clFreq = new int[19];
            for (int i = 0; i < rleSyms.Count; i++) clFreq[rleSyms[i]]++;
            // Ensure at least 2 distinct symbols in code-length Huffman tree for standard Kraft-complete tree
            int clDistinct = 0;
            int clFirst = -1;
            for (int i = 0; i < 19; i++) { if (clFreq[i] > 0) { clDistinct++; if (clFirst < 0) clFirst = i; } }
            if (clDistinct == 1) clFreq[clFirst == 0 ? 1 : 0] = 1;

            int[] clLens = BuildLengthLimitedHuffman(clFreq, 19, 7);
            int[] clCodes = BuildCanonicalReversedCodes(clLens);

            int numCl = 4;
            for (int i = 18; i >= 4; i--)
            {
                if (clLens[CodeLengthCodeOrder[i]] > 0) { numCl = i + 1; break; }
            }

            bw.WriteBits(0, 1); // is_simple = 0
            bw.WriteBits(numCl - 4, 4);
            for (int i = 0; i < numCl; i++)
                bw.WriteBits(clLens[CodeLengthCodeOrder[i]], 3);
            bw.WriteBits(0, 1); // use_max_symbol = 0 (read entire alphabetSize)

            for (int i = 0; i < rleSyms.Count; i++)
            {
                int sym = rleSyms[i];
                bw.WriteBits(clCodes[sym], clLens[sym]);
                if (rleExtraBits[i] > 0)
                    bw.WriteBits(rleExtraVal[i], rleExtraBits[i]);
            }
        }

        static int[] BuildCanonicalReversedCodes(int[] lens)
        {
            int n = lens.Length;
            int maxLen = 0;
            for (int i = 0; i < n; i++) if (lens[i] > maxLen) maxLen = lens[i];
            var blCount = new int[maxLen + 1];
            for (int i = 0; i < n; i++) if (lens[i] > 0) blCount[lens[i]]++;
            var nextCode = new int[maxLen + 1];
            int code = 0;
            for (int bits = 1; bits <= maxLen; bits++)
            {
                code = (code + blCount[bits - 1]) << 1;
                nextCode[bits] = code;
            }
            var codes = new int[n];
            for (int i = 0; i < n; i++)
            {
                int len = lens[i];
                if (len > 0)
                {
                    codes[i] = ReverseBits(nextCode[len], len);
                    nextCode[len]++;
                }
            }
            return codes;
        }

        // Builds exact Kraft-complete canonical Huffman code lengths capped at maxBits (<= 15).
        static int[] BuildLengthLimitedHuffman(int[] freqs, int alphabetSize, int maxBits)
        {
            var lens = new int[alphabetSize];
            var syms = new List<int>();
            for (int i = 0; i < alphabetSize; i++) if (freqs[i] > 0) syms.Add(i);
            if (syms.Count == 0) return lens;
            if (syms.Count == 1) { lens[syms[0]] = 1; return lens; }

            // Standard Huffman tree build
            int nodeCount = syms.Count;
            var weights = new List<long>(nodeCount * 2);
            var left = new List<int>(nodeCount * 2);
            var right = new List<int>(nodeCount * 2);
            var symId = new List<int>(nodeCount * 2);
            var active = new List<int>(nodeCount);

            for (int i = 0; i < nodeCount; i++)
            {
                weights.Add(freqs[syms[i]]);
                left.Add(-1); right.Add(-1);
                symId.Add(syms[i]);
                active.Add(i);
            }

            while (active.Count > 1)
            {
                int m1 = 0, m2 = 1;
                if (weights[active[m2]] < weights[active[m1]]) { int t = m1; m1 = m2; m2 = t; }
                for (int i = 2; i < active.Count; i++)
                {
                    long w = weights[active[i]];
                    if (w < weights[active[m1]]) { m2 = m1; m1 = i; }
                    else if (w < weights[active[m2]]) { m2 = i; }
                }
                int a = active[m1], b = active[m2];
                int parent = weights.Count;
                weights.Add(weights[a] + weights[b]);
                left.Add(a); right.Add(b);
                symId.Add(-1);
                if (m1 > m2) { active.RemoveAt(m1); active.RemoveAt(m2); }
                else { active.RemoveAt(m2); active.RemoveAt(m1); }
                active.Add(parent);
            }

            // Compute depths
            var stackNode = new Stack<int>();
            var stackDepth = new Stack<int>();
            stackNode.Push(active[0]);
            stackDepth.Push(0);
            int maxDepth = 0;
            while (stackNode.Count > 0)
            {
                int nd = stackNode.Pop();
                int dp = stackDepth.Pop();
                if (symId[nd] >= 0)
                {
                    lens[symId[nd]] = Math.Max(1, dp);
                    if (dp > maxDepth) maxDepth = dp;
                }
                else
                {
                    stackNode.Push(left[nd]); stackDepth.Push(dp + 1);
                    stackNode.Push(right[nd]); stackDepth.Push(dp + 1);
                }
            }

            if (maxDepth <= maxBits) return lens;

            // Clamp lengths > maxBits and rebalance Kraft sum to exactly (1 << maxBits)
            syms.Sort((a, b) =>
            {
                int c = freqs[b].CompareTo(freqs[a]); // descending frequency
                return c != 0 ? c : a.CompareTo(b);
            });

            int limit = 1 << maxBits;
            int kraft = 0;
            for (int i = 0; i < syms.Count; i++)
            {
                int s = syms[i];
                if (lens[s] > maxBits) lens[s] = maxBits;
                kraft += 1 << (maxBits - lens[s]);
            }

            // If oversubscribed (kraft > limit), lengthen least-frequent symbols (< maxBits)
            while (kraft > limit)
            {
                bool changed = false;
                for (int i = syms.Count - 1; i >= 0 && kraft > limit; i--)
                {
                    int s = syms[i];
                    if (lens[s] < maxBits)
                    {
                        kraft -= 1 << (maxBits - lens[s]);
                        lens[s]++;
                        kraft += 1 << (maxBits - lens[s]);
                        changed = true;
                    }
                }
                if (!changed) break;
            }

            // If undersubscribed (kraft < limit), shorten most-frequent symbols (> 1) when it fits
            while (kraft < limit)
            {
                bool changed = false;
                for (int i = 0; i < syms.Count && kraft < limit; i++)
                {
                    int s = syms[i];
                    if (lens[s] > 1)
                    {
                        int delta = 1 << (maxBits - lens[s]);
                        if (kraft + delta <= limit)
                        {
                            lens[s]--;
                            kraft += delta;
                            changed = true;
                        }
                    }
                }
                if (!changed) break;
            }

            return lens;
        }
    }
}
