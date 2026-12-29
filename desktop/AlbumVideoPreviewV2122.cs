// v2.1.22 (Eric): the Album / Replays Preview pane shows a frame of the selected clip or replay video
// (Hardware and Emulator Mode share this window), with the gallery's play badge and a caption underneath.
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed partial class AlbumBrowserWindowV211
    {
        Grid videoPreviewV2122;
        Border videoFallbackV2122, videoPlayV2122;
        TextBlock videoCaptionV2122, videoFallbackTextV2122, videoKindV2122;
        AlbumEntryV211 videoShownV2122;
        int videoGenV2122;
        public static Action<AlbumEntryV211> VideoPreviewPlayHookForTest;

        internal Image PreviewImageForTestV2122 { get { return previewImage; } }
        internal TextBlock PreviewHintForTestV2122 { get { return previewHint; } }
        internal TextBlock VideoCaptionForTestV2122 { get { return videoCaptionV2122; } }
        internal bool VideoPreviewShownForTestV2122 { get { return videoPreviewV2122.Visibility == Visibility.Visible; } }
        internal bool VideoFallbackShownForTestV2122 { get { return videoFallbackV2122.Visibility == Visibility.Visible; } }
        internal void SelectForTestV2122(AlbumEntryV211 it) { SelectOnlyV216(it); }

        void BuildVideoPreviewV2122(Grid imgGrid, DockPanel paneStack)
        {
            var grad = new LinearGradientBrush(Color.FromRgb(0x24, 0x2C, 0x40), Color.FromRgb(0x12, 0x15, 0x1E), 90);
            grad.Freeze();
            videoFallbackTextV2122 = new TextBlock { Foreground = MutedFg, FontSize = 11, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(44, 0, 44, 10), TextWrapping = TextWrapping.Wrap };
            var holes = new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), null, new RectangleGeometry(new Rect(0, 0, 10, 6), 1.5, 1.5));
            var strip = new DrawingBrush(new DrawingGroup());
            var grp = (DrawingGroup)strip.Drawing;
            grp.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(-4, -3, 18, 12))));
            grp.Children.Add(holes);
            strip.TileMode = TileMode.Tile; strip.Viewport = new Rect(0, 0, 18, 12); strip.ViewportUnits = BrushMappingMode.Absolute;
            strip.Freeze();
            var fb = new Grid();
            fb.Children.Add(new Border { Height = 12, VerticalAlignment = VerticalAlignment.Top, Background = strip });
            fb.Children.Add(videoFallbackTextV2122);
            videoFallbackV2122 = new Border { Background = grad, Child = fb, Margin = new Thickness(2), Tag = "AlbumVideoPreviewFallbackV2122" };

            videoPlayV2122 = new Border
            {
                Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Background = new SolidColorBrush(Color.FromArgb(0xC0, 0x10, 0x14, 0x20)),
                BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Tag = "AlbumPreviewPlayV2122", Cursor = Cursors.Hand,
                Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 2,1 L 12,7 L 2,13 Z"), Fill = Brushes.White, Width = 17, Height = 17, Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0), IsHitTestVisible = false
                }
            };
            var normal = videoPlayV2122.Background;
            var hover = new SolidColorBrush(Color.FromArgb(0xE6, 0x2F, 0x6F, 0xDB)); hover.Freeze();
            videoPlayV2122.MouseEnter += delegate { videoPlayV2122.Background = hover; };
            videoPlayV2122.MouseLeave += delegate { videoPlayV2122.Background = normal; };
            videoPlayV2122.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (e.ClickCount <= 1) PlayVideoPreviewV2122();
            };
            videoKindV2122 = new TextBlock
            {
                Foreground = SmashFg, FontSize = 10, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 5),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0, Opacity = 0.9 }
            };
            videoPreviewV2122 = new Grid { Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
            videoPreviewV2122.Children.Add(videoPlayV2122);
            videoPreviewV2122.Children.Add(videoKindV2122);
            videoPreviewV2122.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ClickCount == 2) { e.Handled = true; PlayVideoPreviewV2122(); } };
            imgGrid.Children.Insert(0, videoFallbackV2122);   // behind the frame
            videoFallbackV2122.Visibility = Visibility.Collapsed;
            imgGrid.Children.Insert(imgGrid.Children.IndexOf(previewImage) + 1, videoPreviewV2122);

            videoCaptionV2122 = new TextBlock { Text = "Click play or double-click to play", Foreground = MutedFg, FontSize = 11, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, -2, 0, 6), Visibility = Visibility.Collapsed, Tag = "AlbumPreviewCaptionV2122" };
            DockPanel.SetDock(videoCaptionV2122, Dock.Top);
            paneStack.Children.Add(videoCaptionV2122);
        }

        internal void PlayVideoPreviewV2122()
        {
            var it = videoShownV2122;
            if (it == null) return;
            if (VideoPreviewPlayHookForTest != null) { VideoPreviewPlayHookForTest(it); return; }
            OpenEntryV216(it);
        }

        void ResetVideoPreviewV2122()
        {
            videoGenV2122++;
            videoShownV2122 = null;
            if (videoPreviewV2122 == null) return;
            videoPreviewV2122.Visibility = videoFallbackV2122.Visibility = videoCaptionV2122.Visibility = Visibility.Collapsed;
        }

        void PaintVideoPreviewV2122(BitmapSource frame, bool loading)
        {
            previewImage.Stretch = Stretch.Uniform;
            previewImage.Source = frame;
            videoFallbackV2122.Visibility = frame == null ? Visibility.Visible : Visibility.Collapsed;
            videoFallbackTextV2122.Text = loading ? "Loading preview\u2026" : "No preview frame";
        }

        void ShowVideoPreviewV2122(AlbumEntryV211 it)
        {
            videoShownV2122 = it;
            previewHint.Text = "";
            previewHint.Visibility = Visibility.Collapsed;
            videoPreviewV2122.Visibility = videoCaptionV2122.Visibility = Visibility.Visible;
            videoPlayV2122.ToolTip = "Play " + it.Name;
            videoKindV2122.Text = it.Kind == AlbumKindV211.SmashReplayVideo ? "REPLAY" : "CLIP";
            if (fs == null) { PaintVideoPreviewV2122(null, false); return; }
            string local = AlbumVideoThumbV2111.PreviewHookForTest != null ? LocalVideoPathV2111(fs, it) : null;
            if (local != null) { PaintVideoPreviewV2122(AlbumVideoThumbV2111.GetPreview(local), false); return; }
            BitmapSource small;
            videoThumbCacheV2111.TryGetValue(it.RelPath, out small);
            PaintVideoPreviewV2122(small, small == null);
            if (small == null)
            {
                // Shares the gallery's loader, so a remote video is downloaded only once.
                QueueVideoThumbV2111(it);
                if (!videoThumbPendingV2111.Contains(it.RelPath)) PaintVideoPreviewV2122(null, false);
                return;
            }
            LoadLargeFrameV2122(it, small);
        }

        void VideoThumbDoneV2122(string rel, BitmapSource small)
        {
            var it = videoShownV2122;
            if (it == null || !string.Equals(it.RelPath, rel, StringComparison.OrdinalIgnoreCase) || AlbumVideoThumbV2111.PreviewHookForTest != null) return;
            PaintVideoPreviewV2122(small, false);
            if (small != null) LoadLargeFrameV2122(it, small);
        }

        void LoadLargeFrameV2122(AlbumEntryV211 it, BitmapSource small)
        {
            int gen = videoGenV2122;
            var src = fs;
            ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapSource big = null;
                try { string p = LocalVideoPathV2111(src, it); if (p != null) big = AlbumVideoThumbV2111.GetPreview(p); } catch { }
                if (big == null || big.PixelWidth < small.PixelWidth) return;
                try { Dispatcher.BeginInvoke(new Action(delegate { if (gen == videoGenV2122) PaintVideoPreviewV2122(big, false); })); } catch { }
            });
        }
    }
}
