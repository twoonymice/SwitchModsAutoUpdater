// v1.4.32: "Discord: MoonySB" badge directly under the Support Me (Ko-fi) button in the top-right header (Smash + Switch pages).
// Eric's animated Discord avatar is embedded in the exe (desktop\assets\moonysb_avatar.gif, 80x80, 104 frames) so it works fully offline.
// At rest the badge shows the static first frame with no timer running (zero CPU). While the pointer is over the badge the GIF plays
// with its real frame delays via a DispatcherTimer over pre-decoded, frozen BitmapSource frames (decoded once on a background thread).
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string DiscordBadgeTextV1432 = "Discord: MoonySB";
        public const string DiscordHandleV1432 = "MoonySB";
        public const string DiscordAvatarResourceV1432 = "moonysb_avatar.gif";
        public const double DiscordAvatarSizeV1432 = 26;

        Border discordBadgeV1432;
        Image discordAvatarImgV1432;
        TextBlock discordLabelV1432;
        TextBlock discordCopiedV1432;
        DispatcherTimer discordAnimTimerV1432;
        DispatcherTimer discordCopiedTimerV1432;
        BitmapSource discordStaticFrameV1432;
        BitmapSource[] discordFramesV1432;
        int[] discordDelaysV1432;
        int discordFrameIndexV1432;
        bool discordHoverV1432;
        int discordDecodeStartedV1432;
        int discordDecodeThreadIdV1432;

        public Border DiscordBadgeForTestV1432 { get { return discordBadgeV1432; } }
        public Image DiscordAvatarImageForTestV1432 { get { return discordAvatarImgV1432; } }
        public TextBlock DiscordLabelForTestV1432 { get { return discordLabelV1432; } }
        public bool DiscordAnimatingForTestV1432 { get { return discordAnimTimerV1432 != null && discordAnimTimerV1432.IsEnabled; } }
        public int DiscordFrameIndexForTestV1432 { get { return discordFrameIndexV1432; } }
        public int DiscordFrameCountForTestV1432 { get { return discordFramesV1432 != null ? discordFramesV1432.Length : 0; } }
        public int[] DiscordDelaysForTestV1432 { get { return discordDelaysV1432; } }
        public BitmapSource DiscordStaticFrameForTestV1432 { get { return discordStaticFrameV1432; } }
        public bool DiscordShowingStaticFrameForTestV1432 { get { return discordAvatarImgV1432 != null && discordStaticFrameV1432 != null && ReferenceEquals(discordAvatarImgV1432.Source, discordStaticFrameV1432); } }
        public int DiscordDecodeThreadIdForTestV1432 { get { return discordDecodeThreadIdV1432; } }
        public BitmapSource[] DiscordFramesForTestV1432 { get { return discordFramesV1432; } }

        // Header column 2: Support Me on top, GitHub: MoonyTwice badge (v1.4.33), then Discord badge (all right-aligned).
        FrameworkElement BuildHeaderRightColumnV1432()
        {
            var col = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Tag = "HeaderRightColumnV1432" };
            var supportBtn = BuildSupportMeButtonV1428();   // v1.4.28: Ko-fi Support Me button in top-right corner of header
            supportBtn.HorizontalAlignment = HorizontalAlignment.Right;
            // v1.4.36: top row = Credits | Support Me (right-aligned), then GitHub: MoonyTwice, then Discord: MoonySB.
            var topRowV1436 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Tag = "HeaderTopRowV1436" };
            topRowV1436.Children.Add(BuildCreditsButtonV1436());
            topRowV1436.Children.Add(supportBtn);
            col.Children.Add(topRowV1436);
            col.Children.Add(BuildGitHubBadgeV1433());    // v1.4.33: GitHub: MoonyTwice badge between Support Me and Discord
            col.Children.Add(BuildDiscordBadgeV1432());
            AddMoonyModsButtonV171(col);   // v1.7.1: hidden "MoonyMods.com" placeholder below GitHub + Discord
            return col;
        }

        Border BuildDiscordBadgeV1432()
        {
            double sz = DiscordAvatarSizeV1432;
            var img = new Image
            {
                Width = sz, Height = sz, Stretch = Stretch.UniformToFill, Tag = "DiscordAvatarV1432",
                Clip = new EllipseGeometry(new Point(sz / 2, sz / 2), sz / 2, sz / 2)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            discordAvatarImgV1432 = img;

            var ring = new Ellipse
            {
                Width = sz + 2, Height = sz + 2, StrokeThickness = 1, IsHitTestVisible = false,
                Stroke = new SolidColorBrush(Color.FromArgb(0xB0, 0x8E, 0xA6, 0xFF)),
                Fill = Brushes.Transparent
            };
            var avatarHost = new Grid { Width = sz + 2, Height = sz + 2, VerticalAlignment = VerticalAlignment.Center };
            avatarHost.Children.Add(img);
            avatarHost.Children.Add(ring);

            var label = new TextBlock
            {
                Text = DiscordBadgeTextV1432,
                Tag = "DiscordLabelV1432",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xEE, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            discordLabelV1432 = label;
            var copied = new TextBlock
            {
                Text = "Copied!", FontSize = 10.5, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x9B, 0xE7, 0xB0)),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
                Visibility = Visibility.Collapsed, Tag = "DiscordCopiedV1432"
            };
            discordCopiedV1432 = copied;

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(avatarHost);
            row.Children.Add(label);
            row.Children.Add(copied);

            var normalBg = new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00));
            var hoverBg = new SolidColorBrush(Color.FromArgb(0x66, 0x3A, 0x46, 0x7A));
            var badge = new Border
            {
                Tag = "DiscordBadgeV1432",
                Child = row,
                Background = normalBg,
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(3, 2, 8, 2),
                Margin = new Thickness(10, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                Cursor = Cursors.Hand,
                ToolTip = "Discord: " + DiscordHandleV1432 + " — click to copy the username"
            };
            badge.MouseEnter += (s, e) => { badge.Background = hoverBg; DiscordHoverChangedV1432(true); };
            badge.MouseLeave += (s, e) => { badge.Background = normalBg; DiscordHoverChangedV1432(false); };
            badge.MouseLeftButtonUp += (s, e) => { CopyDiscordHandleV1432(); e.Handled = true; };
            badge.Loaded += (s, e) => StartDiscordDecodeV1432();
            discordBadgeV1432 = badge;
            StartDiscordDecodeV1432();
            return badge;
        }

        // Stage 1 (startup): decode ONLY the static first frame on a background thread, at low priority, so the header costs
        // almost nothing at launch. Stage 2 (first hover): decode all animation frames once, on a background thread.
        void StartDiscordDecodeV1432()
        {
            if (Interlocked.CompareExchange(ref discordDecodeStartedV1432, 1, 0) != 0) return;
            var disp = Dispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapSource first = null;
                try
                {
                    try { Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; } catch { }
                    discordDecodeThreadIdV1432 = Thread.CurrentThread.ManagedThreadId;
                    int[] d;
                    var f = DecodeDiscordAvatarV1432(out d, 1);
                    if (f != null && f.Length > 0) first = f[0];
                }
                catch { first = null; }
                var fr = first;
                try
                {
                    disp.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                    {
                        if (fr == null) return;
                        if (discordStaticFrameV1432 == null) discordStaticFrameV1432 = fr;
                        if (discordFrameIndexV1432 == 0 && discordAvatarImgV1432 != null && discordAvatarImgV1432.Source == null) discordAvatarImgV1432.Source = discordStaticFrameV1432;
                        if (discordHoverV1432) StartDiscordFullDecodeV1432();
                    }));
                }
                catch { }
            });
        }

        int discordFullDecodeStartedV1432;

        void StartDiscordFullDecodeV1432()
        {
            if (discordFramesV1432 != null) { StartDiscordAnimationV1432(); return; }
            if (Interlocked.CompareExchange(ref discordFullDecodeStartedV1432, 1, 0) != 0) return;
            var disp = Dispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapSource[] frames = null; int[] delays = null;
                try { frames = DecodeDiscordAvatarV1432(out delays, int.MaxValue); }
                catch { frames = null; }
                var f = frames; var d = delays;
                try
                {
                    disp.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                    {
                        if (f == null || f.Length == 0) return;
                        discordFramesV1432 = f;
                        discordDelaysV1432 = d;
                        discordStaticFrameV1432 = f[0];
                        if (discordFrameIndexV1432 == 0 && discordAvatarImgV1432 != null) discordAvatarImgV1432.Source = f[0];
                        if (discordHoverV1432) StartDiscordAnimationV1432();
                    }));
                }
                catch { }
            });
        }

        public static byte[] ReadDiscordAvatarResourceV1432()
        {
            using (var src = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(DiscordAvatarResourceV1432))
            {
                if (src == null) return null;
                var ms = new MemoryStream();
                src.CopyTo(ms);
                return ms.ToArray();
            }
        }

        // Fully composited frames (handles frame offsets, transparency and disposal methods) as frozen BitmapSources.
        public static BitmapSource[] DecodeDiscordAvatarV1432(out int[] delaysMs) { return DecodeDiscordAvatarV1432(out delaysMs, int.MaxValue); }

        // maxFrames = 1 decodes only the first frame (static rest image).
        public static BitmapSource[] DecodeDiscordAvatarV1432(out int[] delaysMs, int maxFrames)
        {
            return DecodeGifBytesV151(ReadDiscordAvatarResourceV1432(), out delaysMs, maxFrames);
        }

        // v1.5.1: same fully composited GIF decoder, reusable for any GIF bytes (Step 2 RCM jig / paperclip animations).
        public static BitmapSource[] DecodeGifBytesV151(byte[] data, out int[] delaysMs) { return DecodeGifBytesV151(data, out delaysMs, int.MaxValue); }

        public static BitmapSource[] DecodeGifBytesV151(byte[] data, out int[] delaysMs, int maxFrames)
        {
            delaysMs = null;
            if (data == null) return null;
            GifBitmapDecoder dec;
            using (var ms = new MemoryStream(data))
                dec = new GifBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            int n = Math.Min(dec.Frames.Count, Math.Max(1, maxFrames));
            if (n == 0) return null;
            int cw = MetaInt(dec.Metadata, "/logscrdesc/Width", dec.Frames[0].PixelWidth);
            int ch = MetaInt(dec.Metadata, "/logscrdesc/Height", dec.Frames[0].PixelHeight);
            var result = new BitmapSource[n];
            var delays = new int[n];
            byte[] canvas = new byte[cw * ch * 4];
            byte[] prevCanvas = null;
            int prevDisposal = 0, prevL = 0, prevT = 0, prevW = 0, prevH = 0;
            for (int i = 0; i < n; i++)
            {
                var fr = dec.Frames[i];
                var meta = fr.Metadata as BitmapMetadata;
                int left = MetaInt(meta, "/imgdesc/Left", 0), top = MetaInt(meta, "/imgdesc/Top", 0);
                int disposal = MetaInt(meta, "/grctlext/Disposal", 0);
                int delay = MetaInt(meta, "/grctlext/Delay", 10) * 10;   // GIF delay is in 1/100 s
                if (delay < 20) delay = 100;
                delays[i] = delay;

                // apply previous frame's disposal
                if (i > 0)
                {
                    if (prevDisposal == 2) ClearRect(canvas, cw, ch, prevL, prevT, prevW, prevH);
                    else if (prevDisposal == 3 && prevCanvas != null) canvas = (byte[])prevCanvas.Clone();
                }
                if (disposal == 3) prevCanvas = (byte[])canvas.Clone();

                var conv = new FormatConvertedBitmap(fr, PixelFormats.Bgra32, null, 0);
                int fw = conv.PixelWidth, fh = conv.PixelHeight;
                var px = new byte[fw * fh * 4];
                conv.CopyPixels(px, fw * 4, 0);
                for (int y = 0; y < fh; y++)
                {
                    int cy = top + y; if (cy < 0 || cy >= ch) continue;
                    for (int x = 0; x < fw; x++)
                    {
                        int cx = left + x; if (cx < 0 || cx >= cw) continue;
                        int so = (y * fw + x) * 4, dof = (cy * cw + cx) * 4;
                        byte a = px[so + 3];
                        if (a == 0) continue;
                        if (a == 255) { canvas[dof] = px[so]; canvas[dof + 1] = px[so + 1]; canvas[dof + 2] = px[so + 2]; canvas[dof + 3] = 255; }
                        else
                        {
                            int da = canvas[dof + 3];
                            int oa = a + da * (255 - a) / 255;
                            for (int k = 0; k < 3; k++)
                                canvas[dof + k] = (byte)(oa == 0 ? 0 : (px[so + k] * a + canvas[dof + k] * da * (255 - a) / 255) / oa);
                            canvas[dof + 3] = (byte)oa;
                        }
                    }
                }
                var bs = BitmapSource.Create(cw, ch, 96, 96, PixelFormats.Bgra32, null, canvas, cw * 4);
                bs.Freeze();
                result[i] = bs;
                prevDisposal = disposal; prevL = left; prevT = top; prevW = fw; prevH = fh;
            }
            delaysMs = delays;
            return result;
        }

        static void ClearRect(byte[] c, int cw, int ch, int l, int t, int w, int h)
        {
            for (int y = Math.Max(0, t); y < Math.Min(ch, t + h); y++)
                for (int x = Math.Max(0, l); x < Math.Min(cw, l + w); x++)
                {
                    int o = (y * cw + x) * 4;
                    c[o] = c[o + 1] = c[o + 2] = c[o + 3] = 0;
                }
        }

        static int MetaInt(ImageMetadata m, string q, int def)
        {
            try
            {
                var bm = m as BitmapMetadata;
                if (bm == null || !bm.ContainsQuery(q)) return def;
                object v = bm.GetQuery(q);
                return v == null ? def : Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch { return def; }
        }

        public void DiscordHoverChangedV1432(bool enter)
        {
            discordHoverV1432 = enter;
            if (enter) { if (discordFramesV1432 == null) StartDiscordFullDecodeV1432(); else StartDiscordAnimationV1432(); }
            else StopDiscordAnimationV1432();
        }

        void StartDiscordAnimationV1432()
        {
            if (discordFramesV1432 == null || discordFramesV1432.Length < 2) return;   // starts when background decode finishes if still hovered
            if (discordAnimTimerV1432 == null)
            {
                discordAnimTimerV1432 = new DispatcherTimer(DispatcherPriority.Render);
                discordAnimTimerV1432.Tick += (s, e) => DiscordAnimTickV1432();
            }
            if (discordAnimTimerV1432.IsEnabled) return;
            discordAnimTimerV1432.Interval = TimeSpan.FromMilliseconds(discordDelaysV1432[discordFrameIndexV1432]);
            discordAnimTimerV1432.Start();
        }

        void DiscordAnimTickV1432()
        {
            if (discordFramesV1432 == null || discordFramesV1432.Length == 0 || !discordHoverV1432) { StopDiscordAnimationV1432(); return; }
            discordFrameIndexV1432 = (discordFrameIndexV1432 + 1) % discordFramesV1432.Length;
            discordAvatarImgV1432.Source = discordFramesV1432[discordFrameIndexV1432];
            discordAnimTimerV1432.Interval = TimeSpan.FromMilliseconds(discordDelaysV1432[discordFrameIndexV1432]);
        }

        void StopDiscordAnimationV1432()
        {
            if (discordAnimTimerV1432 != null) discordAnimTimerV1432.Stop();
            discordFrameIndexV1432 = 0;
            if (discordAvatarImgV1432 != null && discordStaticFrameV1432 != null) discordAvatarImgV1432.Source = discordStaticFrameV1432;
        }

        public bool CopyDiscordHandleV1432()
        {
            bool ok = false;
            for (int attempt = 0; attempt < 3 && !ok; attempt++)
            {
                try { Clipboard.SetDataObject(DiscordHandleV1432, true); ok = true; }
                catch { Thread.Sleep(40); }
            }
            if (discordCopiedV1432 != null)
            {
                discordCopiedV1432.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
                if (discordCopiedTimerV1432 == null)
                {
                    discordCopiedTimerV1432 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
                    discordCopiedTimerV1432.Tick += (s, e) => { discordCopiedTimerV1432.Stop(); discordCopiedV1432.Visibility = Visibility.Collapsed; };
                }
                discordCopiedTimerV1432.Stop();
                if (ok) discordCopiedTimerV1432.Start();
            }
            if (!isTestMode) AppendLog(ok ? "Copied Discord username " + DiscordHandleV1432 + " to the clipboard." : "Could not copy the Discord username to the clipboard.");
            return ok;
        }
    }
}
