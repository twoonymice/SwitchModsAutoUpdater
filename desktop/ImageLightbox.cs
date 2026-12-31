// v1.4.10: reusable browser-style click-to-expand image lightbox for mod thumbnails.
// Covers ~90% of the owner window with a dimmed dark backdrop (#CC090D16) and a rounded dark-glass frame.
// Closes via the top-right ✕ button, a click on the backdrop (outside the image), or Escape.
// Shows the already-loaded thumbnail instantly, then swaps in the full-resolution image asynchronously;
// if the full-resolution image fails to load, the thumbnail stays (never a broken image).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class ImageLightbox
    {
        public const string ExpandTooltip = "Click to expand";
        public const double Coverage = 1.0;   // v1.7.64: full owner window so click-off anywhere in app hits backdrop and dismisses

        static readonly Dictionary<string, BitmapSource> FullCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        static readonly object Gate = new object();

        // Test hooks: replace network access for full-resolution downloads.
        public static Func<string, byte[]> DownloadHook = null;
        public static int FullDownloadsStarted = 0;
        public static ImageLightboxDialog LastOpened = null;
        public static bool NonModalForTest = false;   // tests open non-modally so the test thread keeps running

        public static void ClearCache() { lock (Gate) FullCache.Clear(); }

        // Derives the full-size GameBanana image URL from a thumbnail URL by stripping the
        // "100-90_" / "220-90_" / "530-90_" (any "<w>-<h>_") size prefix from the file name.
        // Already-full GameBanana URLs and non-GameBanana URLs are returned unchanged.
        public static string FullResolutionUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return url ?? "";
            string u = url.Trim();
            Uri uri;
            if (!Uri.TryCreate(u, UriKind.Absolute, out uri)) return u;
            string host = (uri.Host ?? "").ToLowerInvariant();
            if (!(host == "gamebanana.com" || host.EndsWith(".gamebanana.com", StringComparison.Ordinal))) return u;
            string path = uri.AbsolutePath;
            int slash = path.LastIndexOf('/');
            string dir = slash >= 0 ? path.Substring(0, slash + 1) : "/";
            string file = slash >= 0 ? path.Substring(slash + 1) : path;
            var m = Regex.Match(file, @"^\d{2,4}-\d{1,3}_(.+)$");
            if (!m.Success || m.Groups[1].Value.Length == 0) return u;
            string rebuilt = uri.GetLeftPart(UriPartial.Authority) + dir + m.Groups[1].Value;
            if (!string.IsNullOrEmpty(uri.Query)) rebuilt += uri.Query;
            return rebuilt;
        }

        // Opens the lightbox for a thumbnail. thumbUrl is the (thumbnail) URL the preview came from.
        public static ImageLightboxDialog Show(Window owner, string caption, string thumbUrl, ImageSource preview)
        {
            var dlg = new ImageLightboxDialog(owner, caption, thumbUrl, preview);
            LastOpened = dlg;
            if (owner != null && owner.IsVisible && !NonModalForTest) dlg.ShowDialog();
            else dlg.Show();
            return dlg;
        }

        // v1.7.63: gallery lightbox. lazyFetch (optional) runs on a background thread and may return
        // the full image list; navigation appears when it arrives with >1 image.
        public static ImageLightboxDialog ShowGallery(Window owner, string caption, IList<string> urls, int startIndex, ImageSource preview, Func<List<string>> lazyFetch)
        {
            var dlg = new ImageLightboxDialog(owner, caption, urls, startIndex, preview, lazyFetch);
            LastOpened = dlg;
            if (owner != null && owner.IsVisible && !NonModalForTest) dlg.ShowDialog();
            else dlg.Show();
            return dlg;
        }

        public static void AttachExpandGallery(FrameworkElement thumbBox, Func<string> caption, Func<string> thumbUrl, Func<ImageSource> preview, Func<List<string>> lazyFetch)
        {
            if (thumbBox == null) return;
            thumbBox.Cursor = Cursors.Hand;
            thumbBox.ToolTip = ExpandTooltip;
            thumbBox.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                try
                {
                    string url = thumbUrl != null ? (thumbUrl() ?? "") : "";
                    ImageSource prev = preview != null ? preview() : null;
                    if (url.Length == 0 && prev == null) return;
                    var urls = new List<string>();
                    if (url.Length > 0) urls.Add(url);
                    ShowGallery(Window.GetWindow(thumbBox), caption != null ? (caption() ?? "") : "", urls, 0, prev, lazyFetch);
                }
                catch { }
            };
            thumbBox.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
        }

        internal static BitmapSource GetCachedFull(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            lock (Gate) { BitmapSource b; return FullCache.TryGetValue(url, out b) ? b : null; }
        }

        internal static BitmapSource LoadFull(string url)
        {
            var c = GetCachedFull(url);
            if (c != null) return c;
            System.Threading.Interlocked.Increment(ref FullDownloadsStarted);
            byte[] bytes = DownloadHook != null ? DownloadHook(url) : Download(url);
            if (bytes == null || bytes.Length == 0) return null;
            var bmp = DecodeFull(bytes);
            if (bmp != null) lock (Gate) FullCache[url] = bmp;
            return bmp;
        }

        static byte[] Download(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 20000;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        // Full resolution decode (no DecodePixelWidth), frozen for cross-thread use.
        public static BitmapSource DecodeFull(byte[] bytes)
        {
            try
            {
                var bi = new BitmapImage();
                using (var ms = new MemoryStream(bytes))
                {
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = ms;
                    bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        // v1.7.0: Computes a tight panel enclosure around the image that closely traces its actual aspect ratio
        // while still fitting cleanly inside the available window bounds (no oversized letterbox/pillarbox frame).
        public sealed class EnclosureSize
        {
            public double ImageWidth;
            public double ImageHeight;
            public double FrameWidth;
            public double FrameHeight;
        }

        public static EnclosureSize ComputeEnclosureSize(double imgWidth, double imgHeight, double availWidth, double availHeight, double chromeWidth, double chromeHeight)
        {
            double aw = Math.Max(160.0, availWidth);
            double ah = Math.Max(140.0, availHeight);
            double cw = Math.Max(0.0, chromeWidth);
            double ch = Math.Max(0.0, chromeHeight);
            double maxImgW = Math.Max(80.0, aw - cw);
            double maxImgH = Math.Max(80.0, ah - ch);

            double iw = imgWidth > 0 ? imgWidth : 16.0;
            double ih = imgHeight > 0 ? imgHeight : 9.0;
            double aspect = iw / ih;
            if (double.IsNaN(aspect) || double.IsInfinity(aspect) || aspect <= 0.01) aspect = 16.0 / 9.0;

            double drawW = maxImgW;
            double drawH = drawW / aspect;
            if (drawH > maxImgH)
            {
                drawH = maxImgH;
                drawW = drawH * aspect;
            }
            drawW = Math.Max(1.0, Math.Floor(drawW));
            drawH = Math.Max(1.0, Math.Floor(drawH));

            double fw = Math.Min(aw, Math.Ceiling(drawW + cw));
            double fh = Math.Min(ah, Math.Ceiling(drawH + ch));
            return new EnclosureSize { ImageWidth = drawW, ImageHeight = drawH, FrameWidth = fw, FrameHeight = fh };
        }

        // v2.2.0 (Eric): the panel takes at most 85% of the owner, upscales at most 2x, and never shrinks below
        // min(320 px, 35% of the owner), so a clickable margin always surrounds it.
        public const double MaxOwnerShareV2200 = 0.85, MaxUpscaleV2200 = 2.0;
        public static EnclosureSize ComputeBoundedSizeV2200(double imgWidth, double imgHeight, double ownerW, double ownerH, double chromeW, double chromeH)
        {
            double aw = Math.Floor(ownerW * MaxOwnerShareV2200), ah = Math.Floor(ownerH * MaxOwnerShareV2200);
            bool known = imgWidth > 0 && imgHeight > 0;
            double iw = known ? imgWidth : 16.0, ih = known ? imgHeight : 9.0;
            double fit = Math.Min(Math.Max(1.0, aw - chromeW) / iw, Math.Max(1.0, ah - chromeH) / ih);
            double scale = fit;
            if (known)
            {
                double minW = Math.Min(320.0, ownerW * 0.35), minH = Math.Min(320.0, ownerH * 0.35);
                double floorScale = Math.Min(minW / iw, minH / ih);
                scale = Math.Min(fit, Math.Max(MaxUpscaleV2200, floorScale));
            }
            double dw = Math.Max(1.0, Math.Floor(iw * scale)), dh = Math.Max(1.0, Math.Floor(ih * scale));
            return new EnclosureSize { ImageWidth = dw, ImageHeight = dh, FrameWidth = Math.Min(aw, dw + chromeW), FrameHeight = Math.Min(ah, dh + chromeH) };
        }

        // Makes any thumbnail container click-to-expand. Marks the click handled so row / link actions never fire.
        public static void AttachExpand(FrameworkElement thumbBox, Func<string> caption, Func<string> thumbUrl, Func<ImageSource> preview)
        {
            if (thumbBox == null) return;
            thumbBox.Cursor = Cursors.Hand;
            thumbBox.ToolTip = ExpandTooltip;
            thumbBox.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                try
                {
                    string url = thumbUrl != null ? (thumbUrl() ?? "") : "";
                    ImageSource prev = preview != null ? preview() : null;
                    if (url.Length == 0 && prev == null) return;   // nothing to show yet
                    Show(Window.GetWindow(thumbBox), caption != null ? (caption() ?? "") : "", url, prev);
                }
                catch { }
            };
            thumbBox.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
        }
    }

    public partial class ImageLightboxDialog : Window
    {
        readonly Image image;
        readonly Border frame, backdrop, closeBtn;
        readonly TextBlock captionText, loadingText;
        TextBlock ownerPfpTextV187;   // v1.8.7: "Profile picture of <owner>" under the viewable image
        readonly Grid root;
        Grid frameGrid;   // v1.7.63
        public string FullUrl { get; private set; }
        public string ThumbUrl { get; private set; }
        public bool FullResLoaded { get; private set; }
        public bool FullResFailed { get; private set; }
        public string CloseReason { get; private set; }
        bool closingV1768;   // v1.7.68: guard Deactivated re-entry during Close
        public Task LoadTask { get; private set; }

        public Image ImageForTest { get { return image; } }
        public Border CloseButtonForTest { get { return closeBtn; } }
        public Border FrameForTest { get { return frame; } }
        public Border BackdropForTest { get { return backdrop; } }
        public string CaptionForTest { get { return captionText.Text; } }
        public string OwnerPfpCaptionForTestV187 { get { return ownerPfpTextV187 != null ? ownerPfpTextV187.Text : ""; } }
        public bool OwnerPfpCaptionVisibleForTestV187 { get { return ownerPfpTextV187 != null && ownerPfpTextV187.Visibility == Visibility.Visible; } }
        // v1.8.7: show "Profile picture of <owner>" under the viewable image ("" hides it).
        public void SetOwnerPfpCaptionV187(string text)
        {
            if (ownerPfpTextV187 == null) return;
            ownerPfpTextV187.Text = text ?? "";
            ownerPfpTextV187.Visibility = string.IsNullOrWhiteSpace(ownerPfpTextV187.Text) ? Visibility.Collapsed : Visibility.Visible;
            ApplyEnclosureSizing(image.Source);
        }
        // v1.7.63 gallery state
        readonly List<string> galleryUrls = new List<string>();
        int galleryIndex;
        Border prevBtn, nextBtn;
        TextBlock counterText;
        public int GalleryCountForTest { get { return galleryUrls.Count; } }
        internal List<string> GalleryUrlsForTestV2218 { get { return new List<string>(galleryUrls); } }
        public int GalleryIndexForTest { get { return galleryIndex; } }
        public string CounterForTest { get { return counterText != null ? counterText.Text : ""; } }

        static Brush B(byte a, byte r, byte g, byte bl) { var b = new SolidColorBrush(Color.FromArgb(a, r, g, bl)); b.Freeze(); return b; }

        public ImageLightboxDialog(Window owner, string caption, string thumbUrl, ImageSource preview)
        {
            ThumbUrl = thumbUrl ?? "";
            FullUrl = ImageLightbox.FullResolutionUrl(ThumbUrl);

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Title = "Image preview";
            FontFamily = new FontFamily("Segoe UI");
            Owner = owner != null && owner.IsVisible ? owner : null;
            SizeToOwner(owner);

            backdrop = new Border { Background = B(0xCC, 0x09, 0x0D, 0x16) };
            root = new Grid();
            root.Children.Add(backdrop);

            image = new Image { Stretch = Stretch.Uniform, SnapsToDevicePixels = true, Source = preview };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

            captionText = new TextBlock
            {
                Text = caption ?? "", Foreground = B(0xFF, 0xE6, 0xEC, 0xF6), FontSize = 14, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(14, 8, 14, 10), TextAlignment = TextAlignment.Center
            };
            loadingText = new TextBlock
            {
                Text = "", Foreground = B(0xFF, 0x9A, 0xA6, 0xBC), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed
            };

            var stack = new DockPanel { LastChildFill = true };
            var capBar = new StackPanel { Background = B(0xB0, 0x10, 0x15, 0x22) };
            capBar.Children.Add(captionText);
            ownerPfpTextV187 = new TextBlock
            {
                Text = "", Foreground = B(0xFF, 0x9A, 0xA6, 0xBC), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center, Margin = new Thickness(14, 0, 14, 8), Visibility = Visibility.Collapsed,
                Tag = "LightboxOwnerPfpCaptionV187"
            };
            capBar.Children.Add(ownerPfpTextV187);   // v1.8.7: directly under the viewable thumbnail (caption bar is docked below the image)
            capBar.Children.Add(loadingText);
            DockPanel.SetDock(capBar, Dock.Bottom);
            stack.Children.Add(capBar);
            var imgHost = new Border { Padding = new Thickness(6, 6, 6, 4), Child = image };
            stack.Children.Add(imgHost);

            // Top-right ✕ close button: high-contrast white ✕ on a dark circle with hover highlight.
            var xText = new TextBlock
            {
                Text = "✕", Foreground = Brushes.White, FontSize = 16, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2, 0, 0)
            };
            closeBtn = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = B(0xE6, 0x1A, 0x20, 0x30),
                BorderBrush = B(0xAA, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1), Child = xText,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 10, 10, 0), Cursor = Cursors.Hand, ToolTip = "Close (Esc)"
            };
            var normalBg = closeBtn.Background;
            var hoverBg = B(0xFF, 0xC0, 0x39, 0x3F);
            closeBtn.MouseEnter += (s, e) => closeBtn.Background = hoverBg;
            closeBtn.MouseLeave += (s, e) => closeBtn.Background = normalBg;
            closeBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; CloseWith("x"); };

            frameGrid = new Grid();
            frameGrid.Children.Add(stack);
            frameGrid.Children.Add(closeBtn);

            // v1.7.0: Center the panel enclosure and size it to closely trace the image's actual aspect ratio.
            frame = new Border
            {
                Background = B(0xE6, 0x12, 0x17, 0x24), BorderBrush = B(0x66, 0x6C, 0x7C, 0x9C), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Margin = new Thickness(12), Child = frameGrid, ClipToBounds = true,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            root.Children.Add(frame);
            ApplyEnclosureSizing(preview);

            Content = root;

            // Click outside the image (on the dimmed backdrop / empty area around the frame) closes.
            MouseButtonEventHandler backdropUp = (s, e) =>
            {
                var src = e.OriginalSource as DependencyObject;
                if (IsInside(src, closeBtn)) return;   // the close button closes itself with reason "x"
                // v1.7.0: only clicks OUTSIDE the frame (on the dimmed backdrop / empty area around the enclosure) close.
                // Clicks anywhere inside the frame (image, caption bar, frame padding / chrome) never close the preview.
                if (IsInside(src, frame)) return;
                e.Handled = true;
                CloseWith("backdrop");
            };
            // Attach on the Window and directly on the backdrop / frame (a Border does not bubble mouse events to its parent).
            MouseLeftButtonUp += backdropUp;
            backdrop.MouseLeftButtonUp += backdropUp;
            frame.MouseLeftButtonUp += backdropUp;

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; CloseWith("escape"); }
            };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; CloseWith("escape"); } };
            Loaded += (s, e) => { Activate(); Focus(); Keyboard.Focus(this); };
            Deactivated += (s, e) => { if (IsVisible && !closingV1768) CloseWith("deactivated"); };   // v1.7.64 click-off anywhere; v1.7.68: self only

            StartFullResLoad(preview);
        }

        // v1.7.63: gallery constructor — prev/next arrows, counter, arrow keys, lazy list fetch.
        public ImageLightboxDialog(Window owner, string caption, IList<string> urls, int startIndex, ImageSource preview, Func<List<string>> lazyFetch)
            : this(owner, caption, urls != null && urls.Count > 0 ? urls[Math.Max(0, Math.Min(startIndex, urls.Count - 1))] : "", preview)
        {
            if (urls != null) foreach (var u in urls) if (!string.IsNullOrEmpty(u) && !galleryUrls.Contains(u)) galleryUrls.Add(u);
            galleryIndex = galleryUrls.Count == 0 ? 0 : Math.Max(0, Math.Min(startIndex, galleryUrls.Count - 1));
            BuildGalleryChrome();
            UpdateGalleryChrome();
            if (lazyFetch != null)
            {
                var disp = Dispatcher;
                Task.Run(() =>
                {
                    List<string> fetched = null;
                    try { fetched = lazyFetch(); } catch { }
                    if (fetched == null || fetched.Count == 0) return;
                    try
                    {
                        disp.BeginInvoke(new Action(() =>
                        {
                            string current = galleryUrls.Count > 0 ? galleryUrls[galleryIndex] : ThumbUrl;
                            var merged = PopularGalleryV1763.Merge(current, fetched);
                            if (merged.Count <= galleryUrls.Count && galleryUrls.Count > 1) return;
                            galleryUrls.Clear(); galleryUrls.AddRange(merged);
                            galleryIndex = Math.Max(0, galleryUrls.FindIndex(u => string.Equals(ImageLightbox.FullResolutionUrl(u), ImageLightbox.FullResolutionUrl(current), StringComparison.OrdinalIgnoreCase)));
                            UpdateGalleryChrome();
                        }));
                    }
                    catch { }
                });
            }
        }

        Border MakeNavBtn(string glyph, HorizontalAlignment align, int delta)
        {
            var t = new TextBlock { Text = glyph, Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -3, 0, 0) };
            var b = new Border { Width = 40, Height = 56, CornerRadius = new CornerRadius(8), Background = B(0xB0, 0x1A, 0x20, 0x30),
                BorderBrush = B(0x88, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1), Child = t,
                HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center,
                Margin = align == HorizontalAlignment.Left ? new Thickness(10, 0, 0, 0) : new Thickness(0, 0, 10, 0),
                Cursor = Cursors.Hand, ToolTip = delta < 0 ? "Previous image (Left arrow)" : "Next image (Right arrow)", Visibility = Visibility.Collapsed };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; NavigateGallery(delta); };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            return b;
        }

        void BuildGalleryChrome()
        {
            prevBtn = MakeNavBtn("‹", HorizontalAlignment.Left, -1);
            nextBtn = MakeNavBtn("›", HorizontalAlignment.Right, 1);
            counterText = new TextBlock { Text = "", Foreground = B(0xFF, 0xE6, 0xEC, 0xF6), FontSize = 12, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 0, 0),
                Background = B(0xB0, 0x10, 0x15, 0x22), Padding = new Thickness(8, 2, 8, 2), Visibility = Visibility.Collapsed };
            frameGrid.Children.Add(prevBtn);
            frameGrid.Children.Add(nextBtn);
            frameGrid.Children.Add(counterText);
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Left) { e.Handled = true; NavigateGallery(-1); }
                else if (e.Key == Key.Right) { e.Handled = true; NavigateGallery(1); }
            };
        }

        void UpdateGalleryChrome()
        {
            bool multi = galleryUrls.Count > 1;
            if (prevBtn != null) prevBtn.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            if (nextBtn != null) nextBtn.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            if (counterText != null)
            {
                counterText.Text = PopularGalleryV1763.Counter(galleryIndex, galleryUrls.Count);
                counterText.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public void NavigateGallery(int delta)
        {
            if (galleryUrls.Count <= 1) return;
            galleryIndex = PopularGalleryV1763.WrapIndex(galleryIndex, delta, galleryUrls.Count);
            ThumbUrl = galleryUrls[galleryIndex];
            FullUrl = ImageLightbox.FullResolutionUrl(ThumbUrl);
            FullResLoaded = false; FullResFailed = false;
            UpdateGalleryChrome();
            var cached = ImageLightbox.GetCachedFull(FullUrl);
            if (cached != null) { image.Source = cached; FullResLoaded = true; ApplyEnclosureSizing(cached); return; }
            loadingText.Text = "Loading image…"; loadingText.Visibility = Visibility.Visible;
            string url = FullUrl;
            var disp = Dispatcher;
            LoadTask = Task.Run(() =>
            {
                BitmapSource bmp = null;
                try { bmp = ImageLightbox.LoadFull(url); } catch { }
                var b = bmp;
                try
                {
                    disp.BeginInvoke(new Action(() =>
                    {
                        if (!string.Equals(FullUrl, url, StringComparison.OrdinalIgnoreCase)) return;   // navigated away
                        loadingText.Visibility = Visibility.Collapsed;
                        if (b != null) { image.Source = b; FullResLoaded = true; ApplyEnclosureSizing(b); }
                        else FullResFailed = true;
                    }));
                }
                catch { }
            });
        }

        void SizeToOwner(Window owner)
        {
            double w, h, left, top;
            if (owner != null && owner.IsVisible && owner.ActualWidth > 0)
            {
                w = owner.ActualWidth; h = owner.ActualHeight;
                left = owner.Left; top = owner.Top;
                if (owner.WindowState == WindowState.Maximized)
                {
                    var wa = SystemParameters.WorkArea; left = wa.Left; top = wa.Top; w = wa.Width; h = wa.Height;
                }
            }
            else
            {
                var wa = SystemParameters.WorkArea; left = wa.Left; top = wa.Top; w = wa.Width; h = wa.Height;
            }
            Width = Math.Max(320, w * ImageLightbox.Coverage);
            Height = Math.Max(240, h * ImageLightbox.Coverage);
            WindowStartupLocation = WindowStartupLocation.Manual; UiThemeV1423.ApplyToWindow(this);
            Left = left + (w - Width) / 2;
            Top = top + (h - Height) / 2;
        }

        static bool IsInside(DependencyObject d, DependencyObject container)
        {
            while (d != null)
            {
                if (d == container) return true;
                DependencyObject p = null;
                if (d is Visual || d is System.Windows.Media.Media3D.Visual3D) p = VisualTreeHelper.GetParent(d);
                if (p == null) p = LogicalTreeHelper.GetParent(d);
                d = p;
            }
            return false;
        }

        internal void ApplyEnclosureSizing(ImageSource src)
        {
            double iw = 0, ih = 0;
            var bs = src as BitmapSource;
            if (bs != null && bs.PixelWidth > 0 && bs.PixelHeight > 0)
            {
                iw = bs.PixelWidth;
                ih = bs.PixelHeight;
            }
            else if (src != null && src.Width > 0 && src.Height > 0)
            {
                iw = src.Width;
                ih = src.Height;
            }
            bool hasCaption = !string.IsNullOrWhiteSpace(captionText != null ? captionText.Text : "");
            double chromeW = 14.0;   // 6px left + 6px right padding + 2px border
            double chromeH = (hasCaption ? 46.0 : 12.0) + 12.0;   // caption bar + top/bottom padding + border
            if (ownerPfpTextV187 != null && ownerPfpTextV187.Visibility == Visibility.Visible) chromeH += 22.0;   // v1.8.7
            var sz = ImageLightbox.ComputeBoundedSizeV2200(iw, ih, Width, Height, chromeW, chromeH);
            image.Width = sz.ImageWidth;
            image.Height = sz.ImageHeight;
            frame.Width = sz.FrameWidth;
            frame.Height = sz.FrameHeight;
        }

        void StartFullResLoad(ImageSource preview)
        {
            if (string.IsNullOrEmpty(FullUrl)) return;
            var cached = ImageLightbox.GetCachedFull(FullUrl);
            if (cached != null) { image.Source = cached; FullResLoaded = true; ApplyEnclosureSizing(cached); return; }
            // If the preview already is the full image (same URL), still fine to re-fetch; cheap and cached.
            if (preview == null) { loadingText.Text = "Loading full-size image…"; loadingText.Visibility = Visibility.Visible; }
            string url = FullUrl;
            var disp = Dispatcher;
            LoadTask = Task.Run(() =>
            {
                BitmapSource bmp = null;
                try { bmp = ImageLightbox.LoadFull(url); } catch { bmp = null; }
                var b = bmp;
                try
                {
                    disp.BeginInvoke(new Action(() =>
                    {
                        loadingText.Visibility = Visibility.Collapsed;
                        if (b != null) { image.Source = b; FullResLoaded = true; ApplyEnclosureSizing(b); }
                        else FullResFailed = true;   // keep the thumbnail / placeholder
                    }));
                }
                catch { }
            });
        }

        public void CloseWith(string reason)
        {
            if (closingV1768) return;   // v1.7.68
            closingV1768 = true;
            if (CloseReason == null) CloseReason = reason;
            Window owner = Owner;
            try { Close(); } catch { }
            if (reason != "deactivated") PopularDetailsDialogV1762.RestoreOwnerChainV1768(owner);   // v1.7.68: never leave owner minimized
        }

        // Test helpers: simulate the three dismissal paths.
        public void ClickCloseButtonForTest() { closeBtn.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = closeBtn }); }
        public void ClickBackdropForTest() { backdrop.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = backdrop }); }
        public void ClickImageForTest() { image.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = image }); }
        // v1.7.0 test helper: click on the frame chrome itself (inside the enclosure, not on image/caption/close).
        public void ClickFrameForTest() { frame.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = frame }); }
        public void PressEscapeForTest()
        {
            var src = PresentationSource.FromVisual(this);
            if (src == null) { CloseWith("escape"); return; }
            RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, src, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }
    }
}
