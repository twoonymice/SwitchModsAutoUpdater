// v1.6.6: Pure C# Switch .bntx texture decoder (BNTX -> NX -> BRTI) with Tegra X1 block-linear deswizzling
// and RGBA8, BC1 (DXT1), BC3 (DXT5), and BC7 (modes 0-7) decoders + local-first Smash mod thumbnail resolver
// with disk PNG cache in %LOCALAPPDATA%\SwitchModsAutoUpdater\thumb_cache.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class BntxDecoderV166
    {
        public const uint FmtRgba8Unorm = 0x0B01;
        public const uint FmtRgba8Srgb = 0x0B06;
        public const uint FmtBc1Unorm = 0x1A01;
        public const uint FmtBc1Srgb = 0x1A06;
        public const uint FmtBc3Unorm = 0x1C01;
        public const uint FmtBc3Srgb = 0x1C06;
        public const uint FmtBc4Unorm = 0x1D01;
        public const uint FmtBc4Snorm = 0x1D02;
        public const uint FmtBc5Unorm = 0x1E01;
        public const uint FmtBc5Snorm = 0x1E02;
        public const uint FmtBc6hUfloat = 0x1F01;
        public const uint FmtBc6hSfloat = 0x1F02;
        public const uint FmtBc7Unorm = 0x2001;
        public const uint FmtBc7Srgb = 0x2006;

        public sealed class BntxHeaderInfo
        {
            public int Width, Height, TileMode, BlockHeightLog2;
            public uint Format;
            public long DataOffset;
            public int ImageSize;
        }

        // v1.7.122: header-only dimensions (no full decode) so callers can
        // pick the highest-resolution UI texture in a mod before decoding.
        public static bool TryGetDimensionsV17122(string path, out int width, out int height)
        {
            width = 0; height = 0;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                byte[] head;
                using (var fs = File.OpenRead(path))
                {
                    int n = (int)Math.Min(fs.Length, 262144);
                    head = new byte[n];
                    int read = 0;
                    while (read < n) { int r = fs.Read(head, read, n - read); if (r <= 0) break; read += r; }
                    if (read < n) Array.Resize(ref head, read);
                }
                var hdr = ParseHeader(head);
                if (hdr == null || hdr.Width <= 0 || hdr.Height <= 0) return false;
                width = hdr.Width; height = hdr.Height;
                return true;
            }
            catch { return false; }
        }

        public static Bitmap DecodeFile(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                return DecodeBytes(bytes);
            }
            catch { return null; }
        }

        public static Bitmap DecodeBytes(byte[] data)
        {
            try
            {
                BntxHeaderInfo hdr = ParseHeader(data);
                if (hdr == null) return null;
                if (hdr.Width <= 0 || hdr.Height <= 0 || hdr.Width > 4096 || hdr.Height > 4096) return null;

                uint fmtType = (hdr.Format >> 8) & 0xFF;
                uint fmtSub = hdr.Format & 0xFF;
                bool isRgba8 = fmtType == 0x0B;
                bool isBc1 = fmtType == 0x1A;
                bool isBc3 = fmtType == 0x1C;
                bool isBc4 = fmtType == 0x1D;
                bool isBc5 = fmtType == 0x1E;
                bool isBc6h = fmtType == 0x1F;
                bool isBc7 = fmtType == 0x20;
                bool isSigned = fmtSub == 0x02;
                if (!isRgba8 && !isBc1 && !isBc3 && !isBc4 && !isBc5 && !isBc6h && !isBc7) return null;

                int bpp = isRgba8 ? 4 : ((isBc1 || isBc4) ? 8 : 16);
                int wBlocks = isRgba8 ? hdr.Width : (hdr.Width + 3) / 4;
                int hBlocks = isRgba8 ? hdr.Height : (hdr.Height + 3) / 4;
                int linearLen = wBlocks * hBlocks * bpp;
                if (hdr.DataOffset < 0 || hdr.DataOffset >= data.Length) return null;

                byte[] linear;
                if (hdr.TileMode == 1)
                {
                    if (hdr.DataOffset + linearLen > data.Length) return null;
                    linear = new byte[linearLen];
                    Buffer.BlockCopy(data, (int)hdr.DataOffset, linear, 0, linearLen);
                }
                else
                {
                    int bhLog2 = hdr.BlockHeightLog2;
                    if (bhLog2 < 0) bhLog2 = 0;
                    if (bhLog2 > 5) bhLog2 = 5;
                    linear = DeswizzleTegraX1(data, (int)hdr.DataOffset, wBlocks, hBlocks, bpp, 1 << bhLog2);
                    if (linear == null) return null;
                }

                byte[] bgra = new byte[hdr.Width * hdr.Height * 4];
                if (isRgba8)
                {
                    for (int i = 0; i < hdr.Width * hdr.Height; i++)
                    {
                        int s = i * 4;
                        bgra[s + 0] = linear[s + 2]; // B
                        bgra[s + 1] = linear[s + 1]; // G
                        bgra[s + 2] = linear[s + 0]; // R
                        bgra[s + 3] = linear[s + 3]; // A
                    }
                }
                else if (isBc1) DecodeBc1(linear, hdr.Width, hdr.Height, bgra);
                else if (isBc3) DecodeBc3(linear, hdr.Width, hdr.Height, bgra);
                else if (isBc4) ExtraTexDecodersV180.DecodeBc4(linear, hdr.Width, hdr.Height, bgra, isSigned);
                else if (isBc5) ExtraTexDecodersV180.DecodeBc5(linear, hdr.Width, hdr.Height, bgra, isSigned);
                else if (isBc6h) ExtraTexDecodersV180.DecodeBc6h(linear, hdr.Width, hdr.Height, bgra, isSigned);
                else if (isBc7) DecodeBc7(linear, hdr.Width, hdr.Height, bgra);

                var bmp = new Bitmap(hdr.Width, hdr.Height, PixelFormat.Format32bppArgb);
                var rect = new Rectangle(0, 0, hdr.Width, hdr.Height);
                var bd = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int rowBytes = hdr.Width * 4;
                    for (int y = 0; y < hdr.Height; y++)
                        Marshal.Copy(bgra, y * rowBytes, IntPtr.Add(bd.Scan0, y * bd.Stride), rowBytes);
                }
                finally { bmp.UnlockBits(bd); }
                return bmp;
            }
            catch { return null; }
        }

        public static BntxHeaderInfo ParseHeader(byte[] data)
        {
            if (data == null || data.Length < 0xC0) return null;
            if (data[0] != 'B' || data[1] != 'N' || data[2] != 'T' || data[3] != 'X') return null;
            // Little-endian Switch BNTX
            if (data[0x20] != 'N' || data[0x21] != 'X' || data[0x22] != ' ' || data[0x23] != ' ') return null;
            uint texCount = BitConverter.ToUInt32(data, 0x24);
            if (texCount == 0) return null;
            long infoPtrsOff = BitConverter.ToInt64(data, 0x28);
            if (infoPtrsOff < 0 || infoPtrsOff + 8 > data.Length) return null;
            long brtiOff = BitConverter.ToInt64(data, (int)infoPtrsOff);
            if (brtiOff < 0 || brtiOff + 0x78 > data.Length) return null;
            int b = (int)brtiOff;
            if (data[b] != 'B' || data[b + 1] != 'R' || data[b + 2] != 'T' || data[b + 3] != 'I') return null;

            int tileMode = BitConverter.ToUInt16(data, b + 0x12);
            uint fmt = BitConverter.ToUInt32(data, b + 0x1C);
            int width = (int)BitConverter.ToUInt32(data, b + 0x24);
            int height = (int)BitConverter.ToUInt32(data, b + 0x28);
            int bhLog2 = BitConverter.ToInt32(data, b + 0x34) & 0x7;
            int imgSize = (int)BitConverter.ToUInt32(data, b + 0x50);
            long ptrsOff = BitConverter.ToInt64(data, b + 0x70);
            if (ptrsOff < 0 || ptrsOff + 8 > data.Length) return null;
            long dataOff = BitConverter.ToInt64(data, (int)ptrsOff);
            if (dataOff < 0 || dataOff >= data.Length) return null;

            return new BntxHeaderInfo
            {
                Width = width,
                Height = height,
                TileMode = tileMode,
                Format = fmt,
                BlockHeightLog2 = bhLog2,
                ImageSize = imgSize,
                DataOffset = dataOff
            };
        }

        // Exact Tegra X1 Maxwell GOB block-linear deswizzle
        public static byte[] DeswizzleTegraX1(byte[] src, int srcBase, int wBlocks, int hBlocks, int bpp, int blockHeight)
        {
            if (blockHeight < 1) blockHeight = 1;
            int gobWidth = 64;
            int widthInGobs = (wBlocks * bpp + gobWidth - 1) / gobWidth;
            byte[] dst = new byte[wBlocks * hBlocks * bpp];
            int srcLen = src.Length - srcBase;

            for (int y = 0; y < hBlocks; y++)
            {
                int gobY = y >> 3;
                int blockY = gobY / blockHeight;
                int gobInBlockY = gobY % blockHeight;
                int iy = y & 7;
                for (int x = 0; x < wBlocks; x++)
                {
                    int xBytes = x * bpp;
                    int gobX = xBytes >> 6;
                    int ix = xBytes & 63;
                    int gobIdx = ((blockY * widthInGobs + gobX) * blockHeight + gobInBlockY);
                    int gobOff = ((ix >> 5) << 8) + ((iy >> 1) << 6) + (((ix & 31) >> 4) << 5) + ((iy & 1) << 4) + (ix & 15);
                    int sOff = gobIdx * 512 + gobOff;
                    int dOff = (y * wBlocks + x) * bpp;
                    if (sOff >= 0 && sOff + bpp <= srcLen)
                        Buffer.BlockCopy(src, srcBase + sOff, dst, dOff, bpp);
                }
            }
            return dst;
        }

        // Matching Tegra X1 swizzler (used by self-tests to synthesize authentic swizzled .bntx fixtures)
        public static byte[] SwizzleTegraX1(byte[] linear, int wBlocks, int hBlocks, int bpp, int blockHeight)
        {
            if (blockHeight < 1) blockHeight = 1;
            int widthInGobs = (wBlocks * bpp + 63) / 64;
            int blocksY = (hBlocks + blockHeight * 8 - 1) / (blockHeight * 8);
            int totalBytes = blocksY * widthInGobs * blockHeight * 512;
            byte[] dst = new byte[totalBytes];
            for (int y = 0; y < hBlocks; y++)
            {
                int gobY = y >> 3;
                int blockY = gobY / blockHeight;
                int gobInBlockY = gobY % blockHeight;
                int iy = y & 7;
                for (int x = 0; x < wBlocks; x++)
                {
                    int xBytes = x * bpp;
                    int gobX = xBytes >> 6;
                    int ix = xBytes & 63;
                    int gobIdx = ((blockY * widthInGobs + gobX) * blockHeight + gobInBlockY);
                    int gobOff = ((ix >> 5) << 8) + ((iy >> 1) << 6) + (((ix & 31) >> 4) << 5) + ((iy & 1) << 4) + (ix & 15);
                    int dOff = gobIdx * 512 + gobOff;
                    int sOff = (y * wBlocks + x) * bpp;
                    if (dOff + bpp <= dst.Length && sOff + bpp <= linear.Length)
                        Buffer.BlockCopy(linear, sOff, dst, dOff, bpp);
                }
            }
            return dst;
        }

        // Builds a minimal valid little-endian Switch .bntx file from linear texture bytes (for self-tests)
        public static byte[] BuildSyntheticBntxForTest(int width, int height, uint format, byte[] linearData, int blockHeightLog2 = 0, int tileMode = 0)
        {
            uint fmtType = (format >> 8) & 0xFF;
            bool isRgba8 = fmtType == 0x0B;
            int bpp = isRgba8 ? 4 : (fmtType == 0x1A ? 8 : 16);
            int wBlocks = isRgba8 ? width : (width + 3) / 4;
            int hBlocks = isRgba8 ? height : (height + 3) / 4;
            byte[] payload = tileMode == 1 ? linearData : SwizzleTegraX1(linearData, wBlocks, hBlocks, bpp, 1 << blockHeightLog2);

            const int infoPtrsOff = 0x40;
            const int brtiOff = 0x50;
            const int mipPtrOff = 0xD0;
            const int dataOff = 0x100;
            byte[] buf = new byte[dataOff + payload.Length];
            // BNTX header
            Encoding.ASCII.GetBytes("BNTX").CopyTo(buf, 0x00);
            BitConverter.GetBytes((ushort)0xFEFF).CopyTo(buf, 0x0C);
            // NX container at 0x20
            Encoding.ASCII.GetBytes("NX  ").CopyTo(buf, 0x20);
            BitConverter.GetBytes((uint)1).CopyTo(buf, 0x24);
            BitConverter.GetBytes((long)infoPtrsOff).CopyTo(buf, 0x28);
            BitConverter.GetBytes((long)brtiOff).CopyTo(buf, infoPtrsOff);
            // BRTI at 0x50
            Encoding.ASCII.GetBytes("BRTI").CopyTo(buf, brtiOff);
            BitConverter.GetBytes((ushort)tileMode).CopyTo(buf, brtiOff + 0x12);
            BitConverter.GetBytes((ushort)1).CopyTo(buf, brtiOff + 0x16);
            BitConverter.GetBytes((uint)1).CopyTo(buf, brtiOff + 0x18);
            BitConverter.GetBytes(format).CopyTo(buf, brtiOff + 0x1C);
            BitConverter.GetBytes((uint)width).CopyTo(buf, brtiOff + 0x24);
            BitConverter.GetBytes((uint)height).CopyTo(buf, brtiOff + 0x28);
            BitConverter.GetBytes((uint)1).CopyTo(buf, brtiOff + 0x2C);
            BitConverter.GetBytes((uint)1).CopyTo(buf, brtiOff + 0x30);
            BitConverter.GetBytes(blockHeightLog2).CopyTo(buf, brtiOff + 0x34);
            BitConverter.GetBytes((uint)payload.Length).CopyTo(buf, brtiOff + 0x50);
            BitConverter.GetBytes((long)mipPtrOff).CopyTo(buf, brtiOff + 0x70);
            BitConverter.GetBytes((long)dataOff).CopyTo(buf, mipPtrOff);
            Buffer.BlockCopy(payload, 0, buf, dataOff, payload.Length);
            return buf;
        }

        // ---------------- BC1 (DXT1) ----------------
        static void UnpackRgb565(ushort c, out int r, out int g, out int b)
        {
            r = ((c >> 11) & 31) * 255 / 31;
            g = ((c >> 5) & 63) * 255 / 63;
            b = (c & 31) * 255 / 31;
        }

        internal static void DecodeBc1Internal(byte[] src, int w, int h, byte[] bgra) { DecodeBc1(src, w, h, bgra); }
        internal static void DecodeBc3Internal(byte[] src, int w, int h, byte[] bgra) { DecodeBc3(src, w, h, bgra); }
        internal static void DecodeBc7Internal(byte[] src, int w, int h, byte[] bgra) { DecodeBc7(src, w, h, bgra); }

        static void DecodeBc1(byte[] src, int w, int h, byte[] bgra)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4;
            int[] cr = new int[4], cg = new int[4], cb = new int[4], ca = new int[4];
            for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++)
            {
                int off = (by * bw + bx) * 8;
                if (off + 8 > src.Length) continue;
                ushort c0 = BitConverter.ToUInt16(src, off);
                ushort c1 = BitConverter.ToUInt16(src, off + 2);
                uint bits = BitConverter.ToUInt32(src, off + 4);
                UnpackRgb565(c0, out cr[0], out cg[0], out cb[0]); ca[0] = 255;
                UnpackRgb565(c1, out cr[1], out cg[1], out cb[1]); ca[1] = 255;
                if (c0 > c1)
                {
                    cr[2] = (2 * cr[0] + cr[1]) / 3; cg[2] = (2 * cg[0] + cg[1]) / 3; cb[2] = (2 * cb[0] + cb[1]) / 3; ca[2] = 255;
                    cr[3] = (cr[0] + 2 * cr[1]) / 3; cg[3] = (cg[0] + 2 * cg[1]) / 3; cb[3] = (cb[0] + 2 * cb[1]) / 3; ca[3] = 255;
                }
                else
                {
                    cr[2] = (cr[0] + cr[1]) / 2; cg[2] = (cg[0] + cg[1]) / 2; cb[2] = (cb[0] + cb[1]) / 2; ca[2] = 255;
                    cr[3] = 0; cg[3] = 0; cb[3] = 0; ca[3] = 0;
                }
                for (int py = 0; py < 4; py++)
                for (int px = 0; px < 4; px++)
                {
                    int x = bx * 4 + px, y = by * 4 + py;
                    if (x >= w || y >= h) continue;
                    int idx = (int)((bits >> (2 * (py * 4 + px))) & 3);
                    int d = (y * w + x) * 4;
                    bgra[d + 0] = (byte)cb[idx];
                    bgra[d + 1] = (byte)cg[idx];
                    bgra[d + 2] = (byte)cr[idx];
                    bgra[d + 3] = (byte)ca[idx];
                }
            }
        }

        // ---------------- BC3 (DXT5) ----------------
        static void DecodeBc3(byte[] src, int w, int h, byte[] bgra)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4;
            int[] cr = new int[4], cg = new int[4], cb = new int[4], al = new int[8];
            for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++)
            {
                int off = (by * bw + bx) * 16;
                if (off + 16 > src.Length) continue;
                al[0] = src[off]; al[1] = src[off + 1];
                if (al[0] > al[1])
                {
                    for (int i = 1; i <= 6; i++) al[i + 1] = ((7 - i) * al[0] + i * al[1]) / 7;
                }
                else
                {
                    for (int i = 1; i <= 4; i++) al[i + 1] = ((5 - i) * al[0] + i * al[1]) / 5;
                    al[6] = 0; al[7] = 255;
                }
                ulong abits = 0;
                for (int i = 0; i < 6; i++) abits |= ((ulong)src[off + 2 + i]) << (8 * i);

                ushort c0 = BitConverter.ToUInt16(src, off + 8);
                ushort c1 = BitConverter.ToUInt16(src, off + 10);
                uint cbits = BitConverter.ToUInt32(src, off + 12);
                UnpackRgb565(c0, out cr[0], out cg[0], out cb[0]);
                UnpackRgb565(c1, out cr[1], out cg[1], out cb[1]);
                cr[2] = (2 * cr[0] + cr[1]) / 3; cg[2] = (2 * cg[0] + cg[1]) / 3; cb[2] = (2 * cb[0] + cb[1]) / 3;
                cr[3] = (cr[0] + 2 * cr[1]) / 3; cg[3] = (cg[0] + 2 * cg[1]) / 3; cb[3] = (cb[0] + 2 * cb[1]) / 3;

                for (int py = 0; py < 4; py++)
                for (int px = 0; px < 4; px++)
                {
                    int x = bx * 4 + px, y = by * 4 + py;
                    if (x >= w || y >= h) continue;
                    int p = py * 4 + px;
                    int cidx = (int)((cbits >> (2 * p)) & 3);
                    int aidx = (int)((abits >> (3 * p)) & 7);
                    int d = (y * w + x) * 4;
                    bgra[d + 0] = (byte)cb[cidx];
                    bgra[d + 1] = (byte)cg[cidx];
                    bgra[d + 2] = (byte)cr[cidx];
                    bgra[d + 3] = (byte)al[aidx];
                }
            }
        }

        // ---------------- BC7 (Modes 0-7) ----------------
        struct BitReader128
        {
            ulong lo, hi;
            int pos;
            public BitReader128(byte[] buf, int off)
            {
                lo = BitConverter.ToUInt64(buf, off);
                hi = BitConverter.ToUInt64(buf, off + 8);
                pos = 0;
            }
            public int Read(int count)
            {
                if (count <= 0) return 0;
                int v = 0;
                for (int i = 0; i < count; i++)
                {
                    int b = pos < 64 ? (int)((lo >> pos) & 1UL) : (int)((hi >> (pos - 64)) & 1UL);
                    v |= (b << i);
                    pos++;
                }
                return v;
            }
        }

        static readonly int[] Bc7Subsets = { 3, 2, 3, 2, 1, 1, 1, 2 };
        static readonly int[] Bc7PartBits = { 4, 6, 6, 6, 0, 0, 0, 6 };
        static readonly int[] Bc7RotBits = { 0, 0, 0, 0, 2, 2, 0, 0 };
        static readonly int[] Bc7IdxModeBits = { 0, 0, 0, 0, 1, 0, 0, 0 };
        static readonly int[] Bc7ColorBits = { 4, 6, 5, 7, 5, 7, 7, 5 };
        static readonly int[] Bc7AlphaBits = { 0, 0, 0, 0, 6, 8, 7, 5 };
        static readonly int[] Bc7EndpointP = { 1, 0, 0, 1, 0, 0, 1, 1 };
        static readonly int[] Bc7SharedP = { 0, 1, 0, 0, 0, 0, 0, 0 };
        static readonly int[] Bc7IndexBits = { 3, 3, 2, 2, 2, 2, 4, 2 };
        static readonly int[] Bc7Index2Bits = { 0, 0, 0, 0, 3, 2, 0, 0 };

        static readonly int[] Bc7Weight2 = { 0, 21, 43, 64 };
        static readonly int[] Bc7Weight3 = { 0, 9, 18, 27, 37, 46, 55, 64 };
        static readonly int[] Bc7Weight4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

        static readonly byte[] Bc7Part2 = {
            0,0,1,1,0,0,1,1,0,0,1,1,0,0,1,1, 0,0,0,1,0,0,0,1,0,0,0,1,0,0,0,1, 0,1,1,1,0,1,1,1,0,1,1,1,0,1,1,1, 0,0,0,1,0,0,1,1,0,0,1,1,0,1,1,1,
            0,0,0,0,0,0,0,1,0,0,0,1,0,0,1,1, 0,0,1,1,0,1,1,1,0,1,1,1,1,1,1,1, 0,0,0,1,0,0,1,1,0,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,1,0,0,1,1,0,1,1,1,
            0,0,0,0,0,0,0,0,0,0,0,1,0,0,1,1, 0,0,1,1,0,1,1,1,1,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,1,0,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,0,0,0,0,1,0,1,1,1,
            0,0,0,1,0,1,1,1,1,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,0,1,1,1,1,1,1,1,1, 0,0,0,0,1,1,1,1,1,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,0,0,0,0,0,1,1,1,1,
            0,0,0,0,1,0,0,0,1,1,1,0,1,1,1,1, 0,1,1,1,0,0,0,1,0,0,0,0,0,0,0,0, 0,0,0,0,0,0,0,0,1,0,0,0,1,1,1,0, 0,1,1,1,0,0,1,1,0,0,0,1,0,0,0,0,
            0,0,1,1,0,0,0,1,0,0,0,0,0,0,0,0, 0,0,0,0,1,0,0,0,1,1,0,0,1,1,1,0, 0,0,0,0,0,0,0,0,1,0,0,0,1,1,0,0, 0,1,1,1,0,0,1,1,0,0,1,1,0,0,0,1,
            0,0,1,1,0,0,0,1,0,0,0,1,0,0,0,0, 0,0,0,0,1,0,0,0,1,0,0,0,1,1,0,0, 0,1,1,0,0,1,1,0,0,1,1,0,0,1,1,0, 0,0,1,1,0,1,1,0,0,1,1,0,1,1,0,0,
            0,0,0,1,0,1,1,1,1,1,1,0,1,0,0,0, 0,0,0,0,1,1,1,1,1,1,1,1,0,0,0,0, 0,1,1,1,0,0,0,1,1,0,0,0,1,1,1,0, 0,0,1,1,1,0,0,1,1,0,0,1,1,1,0,0,
            0,1,0,1,0,1,0,1,0,1,0,1,0,1,0,1, 0,0,0,0,1,1,1,1,0,0,0,0,1,1,1,1, 0,1,0,1,1,0,1,0,0,1,0,1,1,0,1,0, 0,0,1,1,0,0,1,1,1,1,0,0,1,1,0,0,
            0,0,1,1,1,1,0,0,0,0,1,1,1,1,0,0, 0,1,0,1,0,1,0,1,1,0,1,0,1,0,1,0, 0,1,1,0,1,0,0,1,0,1,1,0,1,0,0,1, 0,1,0,1,1,0,1,0,1,0,1,0,0,1,0,1,
            0,1,1,1,0,0,1,1,1,1,0,0,1,1,1,0, 0,0,0,1,0,0,1,1,1,1,0,0,1,0,0,0, 0,0,1,1,0,0,1,0,0,1,0,0,1,1,0,0, 0,0,1,1,1,0,1,1,1,1,0,1,1,1,0,0,
            0,1,1,0,1,0,0,1,1,0,0,1,0,1,1,0, 0,0,1,1,1,1,0,0,1,1,0,0,0,0,1,1, 0,1,1,0,0,1,1,0,1,0,0,1,1,0,0,1, 0,0,0,0,0,1,1,0,0,1,1,0,0,0,0,0,
            0,1,0,0,1,1,1,0,0,1,0,0,0,0,0,0, 0,0,1,0,0,1,1,1,0,0,1,0,0,0,0,0, 0,0,0,0,0,0,1,0,0,1,1,1,0,0,1,0, 0,0,0,0,0,1,0,0,1,1,1,0,0,1,0,0,
            0,1,1,0,1,1,0,0,1,0,0,1,0,0,1,1, 0,0,1,1,0,1,1,0,1,1,0,0,1,0,0,1, 0,1,1,0,0,0,1,1,1,0,0,1,1,1,0,0, 0,0,1,1,1,0,0,1,1,1,0,0,0,1,1,0,
            0,1,1,0,1,1,0,0,1,1,0,0,1,0,0,1, 0,1,1,0,0,0,1,1,0,0,1,1,1,0,0,1, 0,1,1,1,1,1,1,0,1,0,0,0,0,0,0,1, 0,0,0,1,1,0,0,0,1,1,1,0,0,1,1,1,
            0,0,0,0,1,1,1,1,0,0,1,1,0,0,1,1, 0,0,1,1,0,0,1,1,1,1,1,1,0,0,0,0, 0,0,1,0,0,0,1,0,1,1,1,0,1,1,1,0, 0,1,0,0,0,1,0,0,0,1,1,1,0,1,1,1
        };

        static readonly byte[] Bc7Part3 = {
            0,0,1,1,0,0,1,1,0,2,2,1,2,2,2,2, 0,0,0,1,0,0,1,1,2,2,1,1,2,2,2,1, 0,0,0,0,2,0,0,1,2,2,1,1,2,2,1,1, 0,2,2,2,0,0,2,2,0,0,1,1,0,1,1,1,
            0,0,0,0,0,0,0,0,1,1,2,2,1,1,2,2, 0,0,1,1,0,0,1,1,0,0,2,2,0,0,2,2, 0,0,2,2,0,0,2,2,1,1,1,1,1,1,1,1, 0,0,1,1,0,0,1,1,2,2,1,1,2,2,1,1,
            0,0,0,0,0,0,0,0,1,1,1,1,2,2,2,2, 0,0,0,0,1,1,1,1,1,1,1,1,2,2,2,2, 0,0,0,0,1,1,1,1,2,2,2,2,2,2,2,2, 0,0,1,2,0,0,1,2,0,0,1,2,0,0,1,2,
            0,1,1,2,0,1,1,2,0,1,1,2,0,1,1,2, 0,1,2,2,0,1,2,2,0,1,2,2,0,1,2,2, 0,0,1,1,0,1,1,2,1,1,2,2,1,2,2,2, 0,0,1,1,2,0,0,1,2,2,0,0,2,2,2,0,
            0,0,0,1,0,0,1,1,0,1,1,2,1,1,2,2, 0,1,1,1,0,0,1,1,2,0,0,1,2,2,0,0, 0,0,0,0,1,1,2,2,1,1,2,2,1,1,2,2, 0,0,2,2,0,0,2,2,0,0,2,2,1,1,1,1,
            0,1,1,1,0,1,1,1,0,2,2,2,0,2,2,2, 0,0,0,1,0,0,0,1,2,2,2,1,2,2,2,1, 0,0,0,0,0,0,1,1,0,1,2,2,0,1,2,2, 0,0,0,0,1,1,0,0,2,2,1,0,2,2,1,0,
            0,1,2,2,0,1,2,2,0,0,1,1,0,0,0,0, 0,0,1,2,0,0,1,2,1,1,2,2,2,2,2,2, 0,1,1,0,1,2,2,1,1,2,2,1,0,1,1,0, 0,0,0,0,0,1,1,0,1,2,2,1,1,2,2,1,
            0,0,2,2,1,1,0,2,1,1,0,2,0,0,2,2, 0,1,1,0,0,1,1,0,2,0,0,2,2,2,2,2, 0,0,1,1,0,1,2,2,0,1,2,2,0,0,1,1, 0,0,0,0,2,0,0,0,2,2,1,1,2,2,2,1,
            0,0,0,0,0,0,0,2,1,1,2,2,1,2,2,2, 0,2,2,2,0,0,2,2,0,0,1,2,0,0,1,1, 0,0,1,1,0,0,1,2,0,0,2,2,0,2,2,2, 0,1,2,0,0,1,2,0,0,1,2,0,0,1,2,0,
            0,0,0,0,1,1,1,1,2,2,2,2,0,0,0,0, 0,1,2,0,1,2,0,1,2,0,1,2,0,1,2,0, 0,1,2,0,2,0,1,2,1,2,0,1,0,1,2,0, 0,0,1,1,2,2,0,0,1,1,2,2,0,0,1,1,
            0,0,1,1,1,1,2,2,2,2,0,0,0,0,1,1, 0,1,0,1,0,1,0,1,2,2,2,2,2,2,2,2, 0,0,0,0,0,0,0,0,2,1,2,1,2,1,2,1, 0,0,2,2,1,1,2,2,0,0,2,2,1,1,2,2,
            0,0,2,2,0,0,1,1,0,0,2,2,0,0,1,1, 0,2,2,0,1,2,2,1,0,2,2,0,1,2,2,1, 0,1,0,1,2,2,2,2,2,2,2,2,0,1,0,1, 0,0,0,0,2,1,2,1,2,1,2,1,2,1,2,1,
            0,1,0,1,0,1,0,1,0,1,0,1,2,2,2,2, 0,2,2,2,0,1,1,1,0,2,2,2,0,1,1,1, 0,0,0,2,1,1,1,2,0,0,0,2,1,1,1,2, 0,0,0,0,2,1,1,2,2,1,1,2,2,1,1,2,
            0,2,2,2,0,1,1,1,0,1,1,1,0,2,2,2, 0,0,0,2,1,1,1,2,1,1,1,2,0,0,0,2, 0,1,1,0,0,1,1,0,0,1,1,0,2,2,2,2, 0,0,0,0,0,0,0,0,2,1,1,2,2,1,1,2,
            0,1,1,0,0,1,1,0,2,2,2,2,2,2,2,2, 0,0,2,2,0,0,1,1,0,0,1,1,0,0,2,2, 0,0,2,2,1,1,2,2,1,1,2,2,0,0,2,2, 0,0,0,0,0,0,0,0,0,0,0,0,2,1,1,2,
            0,0,0,2,0,0,0,1,0,0,0,2,0,0,0,1, 0,2,2,2,1,2,2,2,0,2,2,2,1,2,2,2, 0,1,0,1,2,2,2,2,2,2,2,2,2,2,2,2, 0,1,1,1,2,0,1,1,2,2,0,1,2,2,2,0
        };

        static readonly byte[] Bc7Anchor2 = {
            15,15,15,15,15,15,15,15,15,15,15,15,15,15,15,15, 15,2,8,2,2,8,8,15,2,8,2,2,8,8,2,2,
            15,15,6,8,2,8,15,15,2,8,2,2,2,15,15,6, 6,2,6,8,15,15,2,2,15,15,15,15,15,2,2,15
        };
        static readonly byte[] Bc7Anchor3a = {
            3,3,15,15,8,3,15,15,8,8,6,6,6,5,3,3, 3,3,8,15,3,3,6,10,5,8,8,6,8,5,15,15,
            8,15,3,5,6,10,8,15,15,3,15,5,15,15,15,15, 3,15,5,5,5,8,5,10,5,10,8,13,15,12,3,3
        };
        static readonly byte[] Bc7Anchor3b = {
            15,8,8,3,15,15,3,8,15,15,15,15,15,15,15,8, 15,8,15,3,15,8,15,8,3,15,6,10,15,15,10,8,
            15,3,15,10,10,8,9,10,6,15,8,15,3,6,6,8, 15,3,15,15,15,15,15,15,15,15,15,15,3,15,15,8
        };

        static int Unquantize(int val, int bits)
        {
            if (bits >= 8) return val & 0xFF;
            return (val << (8 - bits)) | (val >> (2 * bits - 8));
        }

        static int Interp(int e0, int e1, int w)
        {
            return ((64 - w) * e0 + w * e1 + 32) >> 6;
        }

        static void DecodeBc7(byte[] src, int w, int h, byte[] bgra)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4;
            int[] ep = new int[6 * 4]; // up to 6 endpoints * 4 channels (R,G,B,A)
            int[] idx1 = new int[16];
            int[] idx2 = new int[16];

            for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++)
            {
                int off = (by * bw + bx) * 16;
                if (off + 16 > src.Length) continue;
                var br = new BitReader128(src, off);
                int mode = 0;
                while (mode < 8 && br.Read(1) == 0) mode++;
                if (mode >= 8) continue;

                int ns = Bc7Subsets[mode];
                int part = br.Read(Bc7PartBits[mode]);
                int rot = br.Read(Bc7RotBits[mode]);
                int idxMode = br.Read(Bc7IdxModeBits[mode]);
                int cb = Bc7ColorBits[mode];
                int ab = Bc7AlphaBits[mode];

                // Read RGB endpoints
                for (int ch = 0; ch < 3; ch++)
                    for (int i = 0; i < ns * 2; i++)
                        ep[i * 4 + ch] = br.Read(cb);
                // Read A endpoints
                for (int i = 0; i < ns * 2; i++)
                    ep[i * 4 + 3] = ab > 0 ? br.Read(ab) : 255;

                // P-bits
                int totalCb = cb, totalAb = ab;
                if (Bc7EndpointP[mode] != 0)
                {
                    for (int i = 0; i < ns * 2; i++)
                    {
                        int p = br.Read(1);
                        for (int ch = 0; ch < 3; ch++) ep[i * 4 + ch] = (ep[i * 4 + ch] << 1) | p;
                        if (ab > 0) ep[i * 4 + 3] = (ep[i * 4 + 3] << 1) | p;
                    }
                    totalCb++;
                    if (ab > 0) totalAb++;
                }
                else if (Bc7SharedP[mode] != 0)
                {
                    for (int s = 0; s < ns; s++)
                    {
                        int p = br.Read(1);
                        for (int k = 0; k < 2; k++)
                        {
                            int i = s * 2 + k;
                            for (int ch = 0; ch < 3; ch++) ep[i * 4 + ch] = (ep[i * 4 + ch] << 1) | p;
                        }
                    }
                    totalCb++;
                }

                // Expand endpoints to 8-bit
                for (int i = 0; i < ns * 2; i++)
                {
                    for (int ch = 0; ch < 3; ch++) ep[i * 4 + ch] = Unquantize(ep[i * 4 + ch], totalCb);
                    if (ab > 0) ep[i * 4 + 3] = Unquantize(ep[i * 4 + 3], totalAb);
                    else ep[i * 4 + 3] = 255;
                }

                int ib1 = Bc7IndexBits[mode];
                int ib2 = Bc7Index2Bits[mode];

                // Read primary indices
                for (int p = 0; p < 16; p++)
                {
                    bool isAnchor = (p == 0);
                    if (ns == 2 && p == Bc7Anchor2[part]) isAnchor = true;
                    if (ns == 3 && (p == Bc7Anchor3a[part] || p == Bc7Anchor3b[part])) isAnchor = true;
                    idx1[p] = br.Read(isAnchor ? ib1 - 1 : ib1);
                }
                // Read secondary indices (modes 4 and 5)
                if (ib2 > 0)
                {
                    for (int p = 0; p < 16; p++)
                        idx2[p] = br.Read(p == 0 ? ib2 - 1 : ib2);
                }

                int[] w1Table = ib1 == 2 ? Bc7Weight2 : (ib1 == 3 ? Bc7Weight3 : Bc7Weight4);
                int[] w2Table = ib2 == 2 ? Bc7Weight2 : Bc7Weight3;

                for (int p = 0; p < 16; p++)
                {
                    int px = p & 3, py = p >> 2;
                    int x = bx * 4 + px, y = by * 4 + py;
                    if (x >= w || y >= h) continue;

                    int subset = 0;
                    if (ns == 2) subset = Bc7Part2[part * 16 + p];
                    else if (ns == 3) subset = Bc7Part3[part * 16 + p];

                    int e0 = subset * 2, e1 = e0 + 1;
                    int wc, wa;
                    if (ib2 == 0)
                    {
                        wc = w1Table[idx1[p]];
                        wa = wc;
                    }
                    else if (idxMode == 0)
                    {
                        wc = w1Table[idx1[p]];
                        wa = w2Table[idx2[p]];
                    }
                    else
                    {
                        wc = w2Table[idx2[p]];
                        wa = w1Table[idx1[p]];
                    }

                    int r = Interp(ep[e0 * 4 + 0], ep[e1 * 4 + 0], wc);
                    int g = Interp(ep[e0 * 4 + 1], ep[e1 * 4 + 1], wc);
                    int b = Interp(ep[e0 * 4 + 2], ep[e1 * 4 + 2], wc);
                    int a = Interp(ep[e0 * 4 + 3], ep[e1 * 4 + 3], wa);

                    if (rot == 1) { int t = a; a = r; r = t; }
                    else if (rot == 2) { int t = a; a = g; g = t; }
                    else if (rot == 3) { int t = a; a = b; b = t; }

                    int d = (y * w + x) * 4;
                    bgra[d + 0] = (byte)b;
                    bgra[d + 1] = (byte)g;
                    bgra[d + 2] = (byte)r;
                    bgra[d + 3] = (byte)a;
                }
            }
        }

        // ---------------- Local-first Smash mod thumbnail resolver & PNG cache ----------------
        public static string CacheDirOverrideForTest;
        public static int BntxDecodeCountForTest;

        public static string GetThumbCacheDir()
        {
            if (!string.IsNullOrEmpty(CacheDirOverrideForTest))
            {
                Directory.CreateDirectory(CacheDirOverrideForTest);
                return CacheDirOverrideForTest;
            }
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater", "thumb_cache");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        static string CacheKeyPath(string sourcePath, int maxDim = 256)
        {
            return CacheKeyPathInternal(sourcePath, maxDim, "");
        }

        internal static string CacheKeyPathInternal(string sourcePath, int maxDim, string prefix)
        {
            var fi = new FileInfo(sourcePath);
            // v1.7.122/v1.7.136: maxDim + optional format prefix in key.
            string raw = (prefix ?? "") + sourcePath.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks + "|" + maxDim;
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                var sb = new StringBuilder(32);
                for (int i = 0; i < 16; i++) sb.Append(h[i].ToString("x2"));
                return Path.Combine(GetThumbCacheDir(), sb.ToString() + ".png");
            }
        }

        internal static string SaveBitmapToCachedPngInternal(Bitmap bmp, string cached, int maxDim)
        {
            if (bmp == null) return "";
            int tw = bmp.Width, th = bmp.Height;
            if (tw > maxDim || th > maxDim)
            {
                double scale = Math.Min((double)maxDim / tw, (double)maxDim / th);
                tw = Math.Max(1, (int)Math.Round(tw * scale));
                th = Math.Max(1, (int)Math.Round(th * scale));
            }
            using (var resized = new Bitmap(tw, th, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(resized))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, 0, 0, tw, th);
                }
                string tmp = cached + ".tmp";
                if (StorageJanitorV2218.SkipOptionalCaching) return "";   // v2.2.18: low disk, skip optional caching
                resized.Save(tmp, ImageFormat.Png);
                if (File.Exists(cached)) File.Delete(cached);
                File.Move(tmp, cached);
            }
            return cached;
        }

        // Decodes a .bntx to a resized PNG in thumb_cache (or returns cached PNG path if fresh). Never writes to SD.
        public static string DecodeBntxToCachedPng(string bntxPath, int maxDim = 256)
        {
            try
            {
                if (string.IsNullOrEmpty(bntxPath) || !File.Exists(bntxPath)) return "";
                string cached = CacheKeyPath(bntxPath, maxDim);
                if (File.Exists(cached) && new FileInfo(cached).Length > 0) return cached;
                using (var bmp = DecodeFile(bntxPath))
                {
                    if (bmp == null) return "";
                    BntxDecodeCountForTest++;
                    return SaveBitmapToCachedPngInternal(bmp, cached, maxDim);
                }
            }
            catch { return ""; }
        }

        static readonly string[] CharaPriority = { "chara_1", "chara_3", "chara_4", "chara_0", "chara_6" };
        static readonly string[] StagePriority = { "stage_2", "stage_3", "stage_4", "stage_1", "stage_0" };

        static List<string> FindBntxInGroup(string modDir, string group, string[] subPriority, string hintName, string hintSlot)
        {
            var found = new List<string>();
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return found;
            // v1.7.136: scan across packaging roots (mod root, prebuilt;, stream;, romfs, atmosphere/contents/<tid>/romfs)
            // and both ui/replace/ and ui/replace_patch/, matching both *.bntx and *.nutexb.
            var roots = new List<string>();
            foreach (string modRoot in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
            {
                roots.Add(Path.Combine(modRoot, "ui", "replace", group));
                roots.Add(Path.Combine(modRoot, "ui", "replace_patch", group));
            }
            string slotNum = "";
            if (!string.IsNullOrEmpty(hintSlot))
            {
                var sm = Regex.Match(hintSlot, @"(\d{2,3})");
                if (sm.Success) slotNum = sm.Groups[1].Value;
            }
            foreach (var sub in subPriority)
            {
                foreach (var r in roots)
                {
                    string dir = Path.Combine(r, sub);
                    if (!Directory.Exists(dir)) continue;
                    var list = new List<string>();
                    try { list.AddRange(Directory.GetFiles(dir, "*.bntx", SearchOption.TopDirectoryOnly)); } catch { }
                    try { list.AddRange(Directory.GetFiles(dir, "*.nutexb", SearchOption.TopDirectoryOnly)); } catch { }
                    if (list.Count == 0) continue;
                    list.Sort(StringComparer.OrdinalIgnoreCase);

                    // Prefer exact fighter+slot or stage match first
                    if (!string.IsNullOrEmpty(hintName))
                    {
                        string hn = hintName.ToLowerInvariant();
                        var exact = list.Where(f =>
                        {
                            string fn = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                            if (!fn.Contains(hn)) return false;
                            if (slotNum.Length > 0) return fn.EndsWith("_" + slotNum) || fn.Contains("_" + slotNum + "_");
                            return true;
                        }).ToList();
                        foreach (var e in exact) if (!found.Contains(e)) found.Add(e);

                        var nameOnly = list.Where(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant().Contains(hn)).ToList();
                        foreach (var e in nameOnly) if (!found.Contains(e)) found.Add(e);
                    }
                    foreach (var f in list) if (!found.Contains(f)) found.Add(f);
                }
            }
            return found;
        }

        // Finds the best decodable .bntx/.nutexb inside a mod folder and returns the cached PNG path (or "" if none decodable).
        public static string ResolveLocalBntxAsPng(string modDir, bool preferStage = false, string hintName = null, string hintSlot = null)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                string scored = ThumbProminenceScorerV181.ResolveBestThumb(modDir, "", preferStage, hintName, hintSlot, null);
                if (scored.Length > 0) return scored;
                return "";
            }
            catch { return ""; }
        }

        static string ResolveLocalBntxLegacyV180(string modDir, bool preferStage, string hintName, string hintSlot)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                var candidates = new List<string>();
                // v1.8.0: if no explicit hintName, extract stage IDs from ui_stage_db.prcxml when present.
                string effStageHint = hintName;
                if (string.IsNullOrEmpty(effStageHint))
                {
                    var prcHints = StageDbPrcXmlV180.ExtractStageHints(modDir);
                    if (prcHints.Count > 0) effStageHint = prcHints[0];
                }
                if (preferStage)
                {
                    candidates.AddRange(FindBntxInGroup(modDir, "stage", StagePriority, effStageHint, null));
                    candidates.AddRange(FindBntxInGroup(modDir, "chara", CharaPriority, hintName, hintSlot));
                }
                else
                {
                    candidates.AddRange(FindBntxInGroup(modDir, "chara", CharaPriority, hintName, hintSlot));
                    candidates.AddRange(FindBntxInGroup(modDir, "stage", StagePriority, effStageHint, null));
                }
                // v1.7.136: any other .bntx/.nutexb under ui/replace/, ui/replace_patch/, or ui/layout/ across packaging roots
                if (candidates.Count == 0)
                {
                    foreach (string modRoot in ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir))
                    {
                        string[] uiDirs = {
                            Path.Combine(modRoot, "ui", "replace"),
                            Path.Combine(modRoot, "ui", "replace_patch"),
                            Path.Combine(modRoot, "ui", "layout")
                        };
                        foreach (string rep in uiDirs)
                        {
                            if (!Directory.Exists(rep)) continue;
                            try
                            {
                                var found = Directory.GetFiles(rep, "*.*", SearchOption.AllDirectories)
                                    .Where(ExpandedThumbDiscoveryV17136.IsTextureExt)
                                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                                    .Take(8);
                                foreach (string f in found) if (!candidates.Contains(f)) candidates.Add(f);
                            }
                            catch { }
                        }
                    }
                }
                foreach (var tex in candidates)
                {
                    string png = ExpandedThumbDiscoveryV17136.DecodeAnyTextureToCachedPng(tex);
                    if (png.Length > 0) return png;
                }
            }
            catch { }
            return "";
        }
    }
}
