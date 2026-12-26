// v1.7.136: Pure C# 5 Smash Ultimate .nutexb texture decoder (reusing BntxDecoderV166
// Tegra X1 deswizzle + BC1/BC3/BC7 decoders), Switch .nro embedded ASET icon extractor,
// and expanded stage/UI/packaging-root thumbnail discovery for both compact and regular gallery views.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class NutexbDecoderV17136
    {
        public const ushort FmtRgba8Unorm = 0x0400;
        public const ushort FmtRgba8Srgb  = 0x0405;
        public const ushort FmtBgra8Unorm = 0x0450;
        public const ushort FmtBgra8Srgb  = 0x0455;
        public const ushort FmtBc1Unorm   = 0x0480;
        public const ushort FmtBc1Srgb    = 0x0485;
        public const ushort FmtBc3Unorm   = 0x04A0;
        public const ushort FmtBc3Srgb    = 0x04A5;
        public const ushort FmtBc4Unorm   = 0x0180;
        public const ushort FmtBc4Snorm   = 0x0185;
        public const ushort FmtBc5Unorm   = 0x0280;
        public const ushort FmtBc5Snorm   = 0x0285;
        public const ushort FmtBc6hUfloat = 0x04D7;
        public const ushort FmtBc6hSfloat = 0x04D8;
        public const ushort FmtBc7Unorm   = 0x04E0;
        public const ushort FmtBc7Srgb    = 0x04E5;

        public static int NutexbDecodeCountForTest = 0;

        public sealed class NutexbHeaderInfo
        {
            public int Width;
            public int Height;
            public int Depth;
            public ushort Format;
            public int MipCount;
            public int Alignment;
            public int ArrayCount;
            public int ImageSize;
            public string TextureName;
        }

        static bool IsSupportedFormat(ushort fmt, out bool isRgba8, out bool isBgra8, out bool isBc1, out bool isBc3, out bool isBc4, out bool isBc5, out bool isBc6h, out bool isBc7, out bool isSigned)
        {
            isRgba8 = fmt == FmtRgba8Unorm || fmt == FmtRgba8Srgb || fmt == 0x0000 || fmt == 0x0005;
            isBgra8 = fmt == FmtBgra8Unorm || fmt == FmtBgra8Srgb || fmt == 0x0050 || fmt == 0x0055;
            isBc1   = fmt == FmtBc1Unorm   || fmt == FmtBc1Srgb   || fmt == 0x0080 || fmt == 0x0085;
            isBc3   = fmt == FmtBc3Unorm   || fmt == FmtBc3Srgb   || fmt == 0x00A0 || fmt == 0x00A5;
            isBc4   = fmt == FmtBc4Unorm   || fmt == FmtBc4Snorm;
            isBc5   = fmt == FmtBc5Unorm   || fmt == FmtBc5Snorm;
            isBc6h  = fmt == FmtBc6hUfloat || fmt == FmtBc6hSfloat;
            isBc7   = fmt == FmtBc7Unorm   || fmt == FmtBc7Srgb   || fmt == 0x00E0 || fmt == 0x00E5;
            isSigned = fmt == FmtBc4Snorm || fmt == FmtBc5Snorm || fmt == FmtBc6hSfloat;
            return isRgba8 || isBgra8 || isBc1 || isBc3 || isBc4 || isBc5 || isBc6h || isBc7;
        }

        // Exact Tegra X1 mip-0 block height in GOBs (next power of two >= ceil(hBlocks / 8), clamped to [1, 16]).
        public static int ComputeBlockHeight(int hBlocks)
        {
            int gobs = (hBlocks + 7) / 8;
            int bh = 16;
            while (bh > 1 && (bh >> 1) >= gobs) bh >>= 1;
            return bh;
        }

        public static NutexbHeaderInfo ParseFooter(byte[] footer112)
        {
            if (footer112 == null || footer112.Length < 112) return null;
            int len = footer112.Length;
            // Magic "XET" sits at EOF - 7 (footer112[len - 7 .. len - 5])
            if (footer112[len - 7] != 'X' || footer112[len - 6] != 'E' || footer112[len - 5] != 'T')
                return null;

            int h = len - 48;
            int width     = (int)BitConverter.ToUInt32(footer112, h + 0x04);
            int height    = (int)BitConverter.ToUInt32(footer112, h + 0x08);
            int depth     = (int)BitConverter.ToUInt32(footer112, h + 0x0C);
            ushort format = BitConverter.ToUInt16(footer112, h + 0x10);
            int mipCount  = (int)BitConverter.ToUInt32(footer112, h + 0x18);
            int alignment = BitConverter.ToInt32(footer112, h + 0x1C);
            int arrayCnt  = (int)BitConverter.ToUInt32(footer112, h + 0x20);
            int imgSize   = BitConverter.ToInt32(footer112, h + 0x24);

            if (width <= 0 || height <= 0 || width > 4096 || height > 4096) return null;

            // Optional texture name in bytes [len-112+4 .. len-48)
            string name = "";
            try
            {
                int nameStart = len - 112 + 4;
                int nameEnd = nameStart;
                int nameLimit = len - 48;
                while (nameEnd < nameLimit && footer112[nameEnd] != 0) nameEnd++;
                if (nameEnd > nameStart)
                    name = Encoding.ASCII.GetString(footer112, nameStart, nameEnd - nameStart);
            }
            catch { name = ""; }

            return new NutexbHeaderInfo
            {
                Width = width,
                Height = height,
                Depth = depth > 0 ? depth : 1,
                Format = format,
                MipCount = mipCount > 0 ? mipCount : 1,
                Alignment = alignment,
                ArrayCount = arrayCnt > 0 ? arrayCnt : 1,
                ImageSize = imgSize,
                TextureName = name
            };
        }

        // Fast header-only dimension read: seeks to EOF - 112 and reads only 112 bytes.
        public static bool TryGetDimensions(string path, out int width, out int height)
        {
            width = 0; height = 0;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                byte[] footer = new byte[112];
                using (var fs = File.OpenRead(path))
                {
                    if (fs.Length < 128) return false;
                    fs.Seek(-112, SeekOrigin.End);
                    int read = 0;
                    while (read < 112)
                    {
                        int r = fs.Read(footer, read, 112 - read);
                        if (r <= 0) break;
                        read += r;
                    }
                    if (read < 112) return false;
                }
                var info = ParseFooter(footer);
                if (info == null) return false;
                bool r8, b8, bc1, bc3, bc4, bc5, bc6h, bc7, sgn;
                if (!IsSupportedFormat(info.Format, out r8, out b8, out bc1, out bc3, out bc4, out bc5, out bc6h, out bc7, out sgn)) return false;
                width = info.Width;
                height = info.Height;
                return true;
            }
            catch { return false; }
        }

        public static Bitmap DecodeFile(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                byte[] data = File.ReadAllBytes(path);
                return DecodeBytes(data);
            }
            catch { return null; }
        }

        public static Bitmap DecodeBytes(byte[] data)
        {
            try
            {
                if (data == null || data.Length < 128) return null;
                var info = ParseFooter(data);
                if (info == null) return null;

                bool isRgba8, isBgra8, isBc1, isBc3, isBc4, isBc5, isBc6h, isBc7, isSigned;
                if (!IsSupportedFormat(info.Format, out isRgba8, out isBgra8, out isBc1, out isBc3, out isBc4, out isBc5, out isBc6h, out isBc7, out isSigned))
                    return null;

                bool isRaw = isRgba8 || isBgra8;
                int bpp = isRaw ? 4 : ((isBc1 || isBc4) ? 8 : 16);
                int wBlocks = isRaw ? info.Width : (info.Width + 3) / 4;
                int hBlocks = isRaw ? info.Height : (info.Height + 3) / 4;
                int linearLen = wBlocks * hBlocks * bpp;
                int maxData = data.Length - 112;
                if (info.ImageSize > 0 && info.ImageSize <= maxData) maxData = info.ImageSize;
                if (maxData <= 0) return null;

                byte[] linear;
                if (info.Alignment == 0)
                {
                    if (linearLen > maxData) return null;
                    linear = new byte[linearLen];
                    Buffer.BlockCopy(data, 0, linear, 0, linearLen);
                }
                else
                {
                    int bh = ComputeBlockHeight(hBlocks);
                    linear = BntxDecoderV166.DeswizzleTegraX1(data, 0, wBlocks, hBlocks, bpp, bh);
                    if (linear == null) return null;
                }

                byte[] bgra = new byte[info.Width * info.Height * 4];
                if (isRgba8)
                {
                    for (int i = 0; i < info.Width * info.Height; i++)
                    {
                        int s = i * 4;
                        bgra[s + 0] = linear[s + 2]; // B
                        bgra[s + 1] = linear[s + 1]; // G
                        bgra[s + 2] = linear[s + 0]; // R
                        bgra[s + 3] = linear[s + 3]; // A
                    }
                }
                else if (isBgra8)
                {
                    Buffer.BlockCopy(linear, 0, bgra, 0, bgra.Length);
                }
                else if (isBc1) BntxDecoderV166.DecodeBc1Internal(linear, info.Width, info.Height, bgra);
                else if (isBc3) BntxDecoderV166.DecodeBc3Internal(linear, info.Width, info.Height, bgra);
                else if (isBc4) ExtraTexDecodersV180.DecodeBc4(linear, info.Width, info.Height, bgra, isSigned);
                else if (isBc5) ExtraTexDecodersV180.DecodeBc5(linear, info.Width, info.Height, bgra, isSigned);
                else if (isBc6h) ExtraTexDecodersV180.DecodeBc6h(linear, info.Width, info.Height, bgra, isSigned);
                else if (isBc7) BntxDecoderV166.DecodeBc7Internal(linear, info.Width, info.Height, bgra);

                var bmp = new Bitmap(info.Width, info.Height, PixelFormat.Format32bppArgb);
                var rect = new Rectangle(0, 0, info.Width, info.Height);
                var bd = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int rowBytes = info.Width * 4;
                    for (int y = 0; y < info.Height; y++)
                        Marshal.Copy(bgra, y * rowBytes, IntPtr.Add(bd.Scan0, y * bd.Stride), rowBytes);
                }
                finally { bmp.UnlockBits(bd); }
                return bmp;
            }
            catch { return null; }
        }

        public static string DecodeToCachedPng(string nutexbPath, int maxDim = 256)
        {
            try
            {
                if (string.IsNullOrEmpty(nutexbPath) || !File.Exists(nutexbPath)) return "";
                string cached = BntxDecoderV166.CacheKeyPathInternal(nutexbPath, maxDim, "nutexb_");
                if (File.Exists(cached) && new FileInfo(cached).Length > 0) return cached;
                using (var bmp = DecodeFile(nutexbPath))
                {
                    if (bmp == null) return "";
                    NutexbDecodeCountForTest++;
                    return BntxDecoderV166.SaveBitmapToCachedPngInternal(bmp, cached, maxDim);
                }
            }
            catch { return ""; }
        }

        // Builds a valid Switch Ultimate .nutexb file from linear texture bytes (for self-tests).
        public static byte[] BuildSyntheticNutexbForTest(int width, int height, ushort format, byte[] linearData, bool swizzled = true, string texName = "test_tex")
        {
            bool isRgba8, isBgra8, isBc1, isBc3, isBc4, isBc5, isBc6h, isBc7, isSigned;
            if (!IsSupportedFormat(format, out isRgba8, out isBgra8, out isBc1, out isBc3, out isBc4, out isBc5, out isBc6h, out isBc7, out isSigned))
                throw new ArgumentException("Unsupported format");
            bool isRaw = isRgba8 || isBgra8;
            int bpp = isRaw ? 4 : ((isBc1 || isBc4) ? 8 : 16);
            int wBlocks = isRaw ? width : (width + 3) / 4;
            int hBlocks = isRaw ? height : (height + 3) / 4;
            int bh = ComputeBlockHeight(hBlocks);
            byte[] payload = swizzled ? BntxDecoderV166.SwizzleTegraX1(linearData, wBlocks, hBlocks, bpp, bh) : linearData;

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(payload);
                // 0x40-byte mip size section for 1 array level
                bw.Write((uint)payload.Length);
                bw.Write(new byte[0x40 - 4]);
                // 0x40-byte name block: 0x20 + "XNT" + zero-terminated name
                byte[] nameBlock = new byte[0x40];
                nameBlock[0] = 0x20;
                nameBlock[1] = (byte)'X'; nameBlock[2] = (byte)'N'; nameBlock[3] = (byte)'T';
                byte[] nb = Encoding.ASCII.GetBytes(texName ?? "tex");
                int nlen = Math.Min(nb.Length, 0x40 - 5);
                Buffer.BlockCopy(nb, 0, nameBlock, 4, nlen);
                bw.Write(nameBlock);
                // 0x30-byte (48-byte) footer header
                bw.Write((uint)0);                         // +0x00 padding2
                bw.Write((uint)width);                     // +0x04 width
                bw.Write((uint)height);                    // +0x08 height
                bw.Write((uint)1);                         // +0x0C depth
                bw.Write(format);                          // +0x10 format
                bw.Write((ushort)0);                       // +0x12 padding3
                bw.Write(0);                               // +0x14 unk2
                bw.Write((uint)1);                         // +0x18 mipCount
                bw.Write(swizzled ? 4096 : 0);             // +0x1C alignment
                bw.Write((uint)1);                         // +0x20 arrayCount
                bw.Write(payload.Length);                  // +0x24 imageSize
                bw.Write((byte)' '); bw.Write((byte)'X'); bw.Write((byte)'E'); bw.Write((byte)'T'); // +0x28 " XET"
                bw.Write((uint)131073);                    // +0x2C fileVersion
                return ms.ToArray();
            }
        }
    }

    public static class NroIconExtractorV17136
    {
        public static int NroIconExtractCountForTest = 0;

        // Reads embedded 256x256 JPEG/PNG icon from a Switch homebrew .nro file's ASET section.
        public static byte[] ReadEmbeddedIconBytes(string nroPath)
        {
            try
            {
                if (string.IsNullOrEmpty(nroPath) || !File.Exists(nroPath)) return null;
                using (var fs = File.OpenRead(nroPath))
                {
                    if (fs.Length < 0x40) return null;
                    byte[] hdr = new byte[0x20];
                    if (fs.Read(hdr, 0, 0x20) < 0x20) return null;
                    // "NRO0" at offset 0x10
                    if (hdr[0x10] != 'N' || hdr[0x11] != 'R' || hdr[0x12] != 'O' || hdr[0x13] != '0')
                        return null;
                    uint nroSize = BitConverter.ToUInt32(hdr, 0x18);
                    if (nroSize < 0x40 || (long)nroSize + 0x20 > fs.Length) return null;

                    fs.Seek(nroSize, SeekOrigin.Begin);
                    byte[] aset = new byte[0x20];
                    if (fs.Read(aset, 0, 0x20) < 0x20) return null;
                    if (aset[0] != 'A' || aset[1] != 'S' || aset[2] != 'E' || aset[3] != 'T')
                        return null;

                    long iconOff = BitConverter.ToInt64(aset, 0x08);
                    long iconSize = BitConverter.ToInt64(aset, 0x10);
                    if (iconOff < 0x20 || iconSize < 64 || iconSize > 2 * 1024 * 1024) return null;
                    long absOff = (long)nroSize + iconOff;
                    if (absOff + iconSize > fs.Length) return null;

                    fs.Seek(absOff, SeekOrigin.Begin);
                    byte[] icon = new byte[(int)iconSize];
                    int read = 0;
                    while (read < icon.Length)
                    {
                        int r = fs.Read(icon, read, icon.Length - read);
                        if (r <= 0) break;
                        read += r;
                    }
                    if (read < icon.Length) return null;
                    bool isJpg = icon.Length >= 3 && icon[0] == 0xFF && icon[1] == 0xD8 && icon[2] == 0xFF;
                    bool isPng = icon.Length >= 4 && icon[0] == 0x89 && icon[1] == 0x50 && icon[2] == 0x4E && icon[3] == 0x47;
                    if (!isJpg && !isPng) return null;
                    return icon;
                }
            }
            catch { return null; }
        }

        public static string ExtractIconToCachedPng(string nroPath, int maxDim = 256)
        {
            try
            {
                if (string.IsNullOrEmpty(nroPath) || !File.Exists(nroPath)) return "";
                string cached = BntxDecoderV166.CacheKeyPathInternal(nroPath, maxDim, "nro_");
                if (File.Exists(cached) && new FileInfo(cached).Length > 0) return cached;
                byte[] bytes = ReadEmbeddedIconBytes(nroPath);
                if (bytes == null) return "";
                using (var ms = new MemoryStream(bytes))
                using (var img = Image.FromStream(ms))
                using (var bmp = new Bitmap(img))
                {
                    NroIconExtractCountForTest++;
                    return BntxDecoderV166.SaveBitmapToCachedPngInternal(bmp, cached, maxDim);
                }
            }
            catch { return ""; }
        }

        public static string ResolveLocalNroIconAsPng(string modDir, int maxDim = 256)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir)) return "";
                if (File.Exists(modDir) && modDir.EndsWith(".nro", StringComparison.OrdinalIgnoreCase))
                    return ExtractIconToCachedPng(modDir, maxDim);
                if (!Directory.Exists(modDir)) return "";

                var nros = new List<string>();
                try { nros.AddRange(Directory.GetFiles(modDir, "*.nro", SearchOption.TopDirectoryOnly)); } catch { }
                // Also check 1 subfolder deep (e.g. switch/<app>/<app>.nro)
                if (nros.Count == 0)
                {
                    try
                    {
                        foreach (string sub in Directory.GetDirectories(modDir).Take(12))
                        {
                            try { nros.AddRange(Directory.GetFiles(sub, "*.nro", SearchOption.TopDirectoryOnly)); } catch { }
                        }
                    }
                    catch { }
                }
                if (nros.Count == 0) return "";

                string folderLeaf = Path.GetFileName(modDir.TrimEnd('\\', '/')).ToLowerInvariant();
                var ordered = nros
                    .OrderByDescending(p => Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Contains(folderLeaf) ? 1 : 0)
                    .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .Take(4);
                foreach (string nro in ordered)
                {
                    string png = ExtractIconToCachedPng(nro, maxDim);
                    if (png.Length > 0) return png;
                }
            }
            catch { }
            return "";
        }

        // Builds a minimal valid Switch .nro with an embedded ASET icon (for self-tests).
        public static byte[] BuildSyntheticNroWithIconForTest(byte[] iconBytes)
        {
            if (iconBytes == null) throw new ArgumentNullException("iconBytes");
            uint nroSize = 0x80;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                byte[] nro = new byte[nroSize];
                nro[0x10] = (byte)'N'; nro[0x11] = (byte)'R'; nro[0x12] = (byte)'O'; nro[0x13] = (byte)'0';
                Buffer.BlockCopy(BitConverter.GetBytes(nroSize), 0, nro, 0x18, 4);
                bw.Write(nro);
                // ASET header (0x38 bytes)
                bw.Write((byte)'A'); bw.Write((byte)'S'); bw.Write((byte)'E'); bw.Write((byte)'T');
                bw.Write((uint)0);            // version
                bw.Write((long)0x38);         // iconOffset
                bw.Write((long)iconBytes.Length); // iconSize
                bw.Write((long)0);            // nacpOffset
                bw.Write((long)0);            // nacpSize
                bw.Write((long)0);            // romfsOffset
                bw.Write((long)0);            // romfsSize
                bw.Write(iconBytes);
                return ms.ToArray();
            }
        }
    }

    public static class ExpandedThumbDiscoveryV17136
    {
        // Enumerates modDir plus standard ARCropolis/Atmosphere packaging roots inside it.
        public static List<string> EnumerateModRoots(string modDir)
        {
            var roots = new List<string>();
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return roots;
            roots.Add(modDir);
            string[] directSubs = { "prebuilt;", "stream;", "romfs" };
            foreach (string sub in directSubs)
            {
                string p = Path.Combine(modDir, sub);
                if (Directory.Exists(p)) roots.Add(p);
            }
            string atmoContents = Path.Combine(modDir, "atmosphere", "contents");
            if (Directory.Exists(atmoContents))
            {
                try
                {
                    foreach (string tid in Directory.GetDirectories(atmoContents).Take(4))
                    {
                        string rf = Path.Combine(tid, "romfs");
                        if (Directory.Exists(rf)) roots.Add(rf);
                    }
                }
                catch { }
            }
            return roots;
        }

        public static bool IsTextureExt(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            return ext == ".bntx" || ext == ".nutexb";
        }

        public static bool TryGetAnyTextureDimensions(string path, out int w, out int h)
        {
            w = 0; h = 0;
            if (string.IsNullOrEmpty(path)) return false;
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".bntx") return BntxDecoderV166.TryGetDimensionsV17122(path, out w, out h);
            if (ext == ".nutexb") return NutexbDecoderV17136.TryGetDimensions(path, out w, out h);
            return false;
        }

        public static string DecodeAnyTextureToCachedPng(string path, int maxDim = 256)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".bntx") return BntxDecoderV166.DecodeBntxToCachedPng(path, maxDim);
            if (ext == ".nutexb") return NutexbDecoderV17136.DecodeToCachedPng(path, maxDim);
            if (ext == ".nro") return NroIconExtractorV17136.ExtractIconToCachedPng(path, maxDim);
            return "";
        }

        static readonly string[] TechnicalMapTokens =
        {
            "_nor", "_nrm", "_normal", "_prm", "_emi", "_emissive", "_met", "_metal",
            "_ao", "_msk", "_mask", "_lut", "_env", "_cubemap", "_cube", "_shd", "_shadow",
            "_spe", "_spec", "_rgh", "_rough", "_lightmap", "_lmap", "_fog", "_noise",
            "_grad", "_ramp", "_alpha", "_opac", "_disp", "_height", "_bump", "_id",
            "def_", "dummy", "white", "black", "flat_", "blank", "empty"
        };

        static readonly string[] PreferredDiffuseTokens =
        {
            "_col", "_dif", "_diff", "_albedo", "_base", "bg", "sky", "back",
            "stage", "main", "floor", "ground", "wall", "preview", "thumb", "banner", "title"
        };

        static bool IsTechnicalMapName(string nameLower)
        {
            foreach (string tok in TechnicalMapTokens)
                if (nameLower.Contains(tok)) return true;
            return false;
        }

        // Fallback for stage mods that do not ship a ui/replace/stage/ preview:
        // scans stage/<stage_name>/... for large diffuse/albedo/backdrop .nutexb/.bntx textures.
        public static string ResolveStageModelTexAsPng(string modDir, int maxDim = 256)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                var scored = new List<KeyValuePair<double, string>>();
                int scanned = 0;

                foreach (string root in EnumerateModRoots(modDir))
                {
                    string stageRoot = Path.Combine(root, "stage");
                    if (!Directory.Exists(stageRoot)) continue;

                    var stack = new Stack<string>();
                    stack.Push(stageRoot);
                    while (stack.Count > 0 && scanned < 3000)
                    {
                        string dir = stack.Pop();
                        string[] files; string[] dirs;
                        try { files = Directory.GetFiles(dir); dirs = Directory.GetDirectories(dir); }
                        catch { continue; }
                        foreach (string d in dirs) stack.Push(d);
                        foreach (string f in files)
                        {
                            if (++scanned > 3000) break;
                            if (!IsTextureExt(f)) continue;
                            string fn = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                            if (IsTechnicalMapName(fn)) continue;
                            int w, h;
                            if (!TryGetAnyTextureDimensions(f, out w, out h)) continue;
                            int maxD = Math.Max(w, h);
                            int minD = Math.Min(w, h);
                            if (maxD < 64 || minD < 32) continue;
                            double aspect = (double)maxD / Math.Max(1, minD);
                            if (aspect > 6.0) continue; // skip 1D/ramp strips

                            double score = Math.Log10((double)w * h) * 14.0;
                            if (maxD >= 256) score += 15.0;
                            foreach (string pref in PreferredDiffuseTokens)
                                if (fn.Contains(pref)) { score += 20.0; break; }
                            string rel = f.Replace('\\', '/').ToLowerInvariant();
                            if (rel.Contains("/effect/") || rel.Contains("/particle/")) score -= 35.0;
                            if (rel.Contains("/model/")) score += 8.0;
                            scored.Add(new KeyValuePair<double, string>(score, f));
                        }
                    }
                }

                if (scored.Count == 0) return "";
                scored.Sort((a, b) => b.Key.CompareTo(a.Key));
                int tried = 0;
                foreach (var item in scored)
                {
                    if (++tried > 6) break;
                    string png = DecodeAnyTextureToCachedPng(item.Value, maxDim);
                    if (png.Length > 0) return png;
                }
            }
            catch { }
            return "";
        }

        // Checks common preview/screenshot subfolders and extra preview filenames in a mod folder.
        public static string ResolveExtraPreviewImage(string modDir, Func<string, bool> isImageExt, Func<string, bool> canDecodeImage)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                string[] extraRootNames = { "banner.png", "banner.jpg", "banner.jpeg", "cover.png", "cover.jpg", "cover.jpeg", "screenshot.png", "screenshot.jpg", "icon.jpg", "icon.jpeg" };
                foreach (string n in extraRootNames)
                {
                    string p = Path.Combine(modDir, n);
                    if (File.Exists(p) && canDecodeImage(p)) return p;
                }
                string[] previewDirs = { "preview", "previews", "screenshots", "screenshot", "thumb", "thumbs", "images", "media" };
                foreach (string sub in previewDirs)
                {
                    string dir = Path.Combine(modDir, sub);
                    if (!Directory.Exists(dir)) continue;
                    string[] files;
                    try { files = Directory.GetFiles(dir); } catch { continue; }
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    foreach (string f in files)
                    {
                        if (isImageExt(f) && canDecodeImage(f)) return f;
                    }
                }
            }
            catch { }
            return "";
        }
    }
}
