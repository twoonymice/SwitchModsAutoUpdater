// v2.1.11 (Eric): real full-frame video thumbnails for Switch Album clips and Smash replay videos.
// Primary: Windows Shell thumbnail (SHCreateItemFromParsingName + IShellItemImageFactory::GetImage), no external tools.
// Runs on a dedicated STA background thread with an in-memory cache keyed by path + last-write time + size.
// Any failure (headless session, unsupported codec, remote file not cached) returns null so the UI keeps the styled fallback card.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class AlbumVideoThumbV2111
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int cx; public int cy; public SIZE(int x, int y) { cx = x; cy = y; } }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, int flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        const int SIIGBF_BIGGERSIZEOK = 0x01;
        const int SIIGBF_THUMBNAILONLY = 0x08;

        static readonly object gate = new object();
        static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static string KeyFor(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                return Path.GetFullPath(path) + "|" + fi.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + fi.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            catch { return path ?? ""; }
        }

        // Cached result only (null when not extracted yet or extraction failed). Never blocks.
        public static BitmapSource TryGetCached(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string k = KeyFor(path);
            lock (gate) { BitmapSource b; return cache.TryGetValue(k, out b) ? b : null; }
        }

        public static bool KnownFailed(string path)
        {
            if (string.IsNullOrEmpty(path)) return true;
            string k = KeyFor(path);
            lock (gate) { return failed.Contains(k); }
        }

        // Larger frame for the right-side Preview pane. Falls back to the card-size frame.
        public const int PreviewWidth = 768, PreviewHeight = 432;
        static readonly Dictionary<string, BitmapSource> largeCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        public static Func<string, BitmapSource> PreviewHookForTest;

        public static BitmapSource TryGetCachedPreview(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string k = KeyFor(path);
            lock (gate) { BitmapSource b; return largeCache.TryGetValue(k, out b) ? b : null; }
        }

        public static BitmapSource GetPreview(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var hook = PreviewHookForTest;
            if (hook != null) return hook(path);
            var hit = TryGetCachedPreview(path);
            if (hit != null) return hit;
            try { if (!File.Exists(path) || new FileInfo(path).Length == 0) return null; } catch { return null; }
            if (KnownFailed(path)) return null;
            var bmp = ExtractOnSta(path, PreviewWidth, PreviewHeight) ?? Get(path);
            if (bmp != null) lock (gate) { if (largeCache.Count > 40) largeCache.Clear(); largeCache[KeyFor(path)] = bmp; }
            return bmp;
        }

        // Blocking extraction (call from a background thread). Returns a frozen BitmapSource or null.
        public static BitmapSource Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try { if (!File.Exists(path) || new FileInfo(path).Length == 0) return null; } catch { return null; }
            string k = KeyFor(path);
            lock (gate)
            {
                BitmapSource hit;
                if (cache.TryGetValue(k, out hit)) return hit;
                if (failed.Contains(k)) return null;
            }
            BitmapSource bmp = ExtractOnSta(path, 320, 180);
            lock (gate)
            {
                if (bmp != null)
                {
                    if (cache.Count > 400) cache.Clear();
                    cache[k] = bmp;
                }
                else
                {
                    if (failed.Count > 800) failed.Clear();
                    failed.Add(k);
                }
            }
            return bmp;
        }

        static BitmapSource ExtractOnSta(string path, int w, int h)
        {
            BitmapSource result = null;
            try
            {
                var t = new Thread(delegate()
                {
                    try { result = ExtractShell(path, w, h); } catch { result = null; }
                });
                t.IsBackground = true;
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                if (!t.Join(15000)) return null;
            }
            catch { return null; }
            return result;
        }

        static BitmapSource ExtractShell(string path, int w, int h)
        {
            IntPtr hbm = IntPtr.Zero;
            IShellItemImageFactory factory = null;
            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                SHCreateItemFromParsingName(Path.GetFullPath(path), IntPtr.Zero, ref iid, out factory);
                if (factory == null) return null;
                int hr = factory.GetImage(new SIZE(w, h), SIIGBF_THUMBNAILONLY | SIIGBF_BIGGERSIZEOK, out hbm);
                if (hr != 0 || hbm == IntPtr.Zero) return null;
                BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                if (src == null) return null;
                // Shell thumbnails can carry an empty alpha channel; copy pixels into an opaque Bgr32 bitmap.
                BitmapSource opaque = new FormatConvertedBitmap(src, System.Windows.Media.PixelFormats.Bgr32, null, 0);
                opaque.Freeze();
                return opaque;
            }
            catch { return null; }
            finally
            {
                if (hbm != IntPtr.Zero) { try { DeleteObject(hbm); } catch { } }
                if (factory != null) { try { Marshal.ReleaseComObject(factory); } catch { } }
            }
        }

        public static int CacheCountForTest { get { lock (gate) { return cache.Count; } } }
    }
}
