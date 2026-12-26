// v1.3.9: asynchronous front-page preview thumbnails for GameBanana candidate rows
// (GameBanana Candidates picker and the candidate list inside Update Cosmetic Mod).
// Rows render a dark placeholder immediately; images download/decode on the thread pool and are cached (frozen).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class GbThumbnails
    {
        public const double BoxWidth = 64, BoxHeight = 40;
        static readonly Dictionary<string, BitmapSource> Cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> ProfileThumbCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly object Gate = new object();

        // Test hooks: replace network access; counters prove row construction never waits on image I/O.
        public static Func<string, byte[]> DownloadHook = null;
        public static Func<string, string> ProfileJsonHook = null;
        public static int DownloadsStarted = 0, ProfileLookups = 0;
        public static bool DisableLoading = false;   // tests can turn loading off entirely

        class ClosedFlag { public volatile bool Closed; }

        static readonly Brush PlaceholderBg = Frozen(Color.FromRgb(0x14, 0x16, 0x1C));
        static readonly Brush PlaceholderBorder = Frozen(Color.FromRgb(0x2E, 0x34, 0x42));

        static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static int CachedCount { get { lock (Gate) return Cache.Count; } }
        public static void ClearCache() { lock (Gate) { Cache.Clear(); ProfileThumbCache.Clear(); } }

        // Builds the thumbnail box for a candidate. Never blocks: loading starts on the thread pool.
        public static FrameworkElement MakeThumbnailBox(GbSearchCandidate cand, FrameworkElement owner)
        {
            var img = new Image { Stretch = Stretch.UniformToFill, SnapsToDevicePixels = true };
            var border = new Border
            {
                Width = BoxWidth, Height = BoxHeight, CornerRadius = new CornerRadius(4), Background = PlaceholderBg,
                BorderBrush = PlaceholderBorder, BorderThickness = new Thickness(1), ClipToBounds = true,
                Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Child = img,
                Cursor = Cursors.Hand, ToolTip = ImageLightbox.ExpandTooltip   // v1.4.10: click expands the image (Open Page button still opens the mod page)
            };
            border.Clip = new RectangleGeometry(new Rect(0, 0, BoxWidth - 2, BoxHeight - 2), 3, 3);
            var candRef = cand;
            ImageLightbox.AttachExpand(border, () => candRef != null ? candRef.Name : "", () => candRef != null ? candRef.ThumbnailUrl : "", () => img.Source);   // v1.4.10
            if (cand == null || DisableLoading) return border;

            BitmapSource cached = null;
            string url = cand.ThumbnailUrl ?? "";
            if (url.Length > 0) lock (Gate) Cache.TryGetValue(url, out cached);
            if (cached != null) { img.Source = cached; return border; }

            var c = cand;
            if (owner != null && !(owner.Tag is ClosedFlag))
            {
                var flag = new ClosedFlag();
                owner.Tag = flag;
                owner.Unloaded += (s2, e2) => { var w = Window.GetWindow(owner); if (w == null || !w.IsVisible) flag.Closed = true; };
            }
            var dispatcher = owner != null ? owner.Dispatcher : border.Dispatcher;
            Task.Run(() => LoadAsync(c, img, owner, dispatcher));
            return border;
        }

        static void LoadAsync(GbSearchCandidate c, Image img, FrameworkElement owner, System.Windows.Threading.Dispatcher dispatcher)
        {
            try
            {
                string url = c.ThumbnailUrl ?? "";
                if (url.Length == 0 && !string.IsNullOrEmpty(c.ModId))
                {
                    // Candidate came from an endpoint without preview media: look up ProfilePage lazily (background only).
                    lock (Gate) ProfileThumbCache.TryGetValue(c.ModId, out url);
                    if (url == null)
                    {
                        Interlocked.Increment(ref ProfileLookups);
                        string json = ProfileJsonHook != null ? ProfileJsonHook(c.ModId) : GameBananaClient.HttpGet("https://gamebanana.com/apiv11/Mod/" + c.ModId + "/ProfilePage");
                        url = GameBananaClient.ExtractPreviewThumbnail(json) ?? "";
                        lock (Gate) ProfileThumbCache[c.ModId] = url;
                    }
                    if (url.Length > 0) c.ThumbnailUrl = url;
                }
                if (string.IsNullOrEmpty(url)) return;

                BitmapSource bmp;
                lock (Gate) Cache.TryGetValue(url, out bmp);
                if (bmp == null)
                {
                    Interlocked.Increment(ref DownloadsStarted);
                    byte[] bytes = DownloadHook != null ? DownloadHook(url) : Download(url);
                    if (bytes == null || bytes.Length == 0) return;
                    bmp = Decode(bytes);
                    if (bmp == null) return;
                    lock (Gate) Cache[url] = bmp;
                }
                var b = bmp;
                if (dispatcher == null) return;
                dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        // Dialog already closed: drop the image quietly.
                        var closedFlag = owner != null ? owner.Tag as ClosedFlag : null;
                        if (closedFlag != null && closedFlag.Closed) return;
                        img.Source = b;
                    }
                    catch { }
                }));
            }
            catch { }   // offline / 404 / bad image: keep the placeholder, never crash or pop up
        }

        static byte[] Download(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        // v1.7.66: full-resolution decode for the Popular Mods details main image (cap 2048px wide).
        public static BitmapSource DecodeFull(byte[] bytes)
        {
            try
            {
                var bi = new BitmapImage();
                using (var ms = new MemoryStream(bytes))
                {
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.DecodePixelWidth = 2048;
                    bi.StreamSource = ms;
                    bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        // Decodes off the UI thread and freezes the result so it can be handed to the UI thread.
        public static BitmapSource Decode(byte[] bytes)
        {
            try
            {
                var bi = new BitmapImage();
                using (var ms = new MemoryStream(bytes))
                {
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.DecodePixelWidth = 128;
                    bi.StreamSource = ms;
                    bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }
    }
}
