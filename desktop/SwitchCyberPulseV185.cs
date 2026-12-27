// v1.8.5 (Eric): pulsing cyber blue circuit lines on the Switch page background.
// The blue-line overlay is extracted lazily on a background thread after the first frame,
// aligned exactly like the page artwork, and animated with a GPU-composited opacity pulse.
// Hidden and stopped on the Smash page.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Image switchCyberLinesV185;
        BitmapSource switchCyberLinesBmpV185;
        DoubleAnimation switchCyberPulseV185;
        bool switchCyberPulseRunningV185;
        bool switchCyberScheduledV185;
        Grid switchCyberRootV185;

        public const double SwitchCyberLayerOpacityV185 = 0.85;   // same glow layer level as the Smash glow
        public const double SwitchCyberPulseFromV187 = 0.08;              // v1.8.7: deeper fade at the trough (was 0.35)
        public const double SwitchCyberPulseHalfCycleSecondsV187 = 1.6;   // v1.8.7: faster pulse (was 2.4s)
        public Image SwitchCyberLinesForTestV185 { get { return switchCyberLinesV185; } }
        public BitmapSource SwitchCyberLinesBitmapForTestV185 { get { return switchCyberLinesBmpV185; } }
        public bool SwitchCyberPulseRunningForTestV185 { get { return switchCyberPulseRunningV185; } }
        public DoubleAnimation SwitchCyberPulseForTestV185 { get { return switchCyberPulseV185; } }

        // Left Joy-Con body on bg_switch_mods.jpg (1280x720) is bright cyan; it is not a circuit line.
        public const int SwitchCyberJoyL = 150, SwitchCyberJoyT = 146, SwitchCyberJoyR = 292, SwitchCyberJoyB = 594;

        // Builds a frozen BGRA overlay containing only the bright blue/cyan circuit lines, with feathered alpha.
        public static BitmapSource BuildSwitchCyberLinesV185(BitmapSource src)
        {
            try
            {
                if (src == null) return null;
                var bgra = src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth, h = bgra.PixelHeight;
                int stride = w * 4;
                byte[] px = new byte[stride * h];
                bgra.CopyPixels(px, stride, 0);
                byte[] outPx = new byte[stride * h];
                double sx = w / 1280.0, sy = h / 720.0;
                for (int y = 0; y < h; y++)
                {
                    double ay = y / sy;
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        int b = px[i], g = px[i + 1], r = px[i + 2];
                        double lum = 0.30 * r + 0.59 * g + 0.11 * b;
                        double ax = x / sx;
                        bool joy = ax >= SwitchCyberJoyL && ax <= SwitchCyberJoyR && ay >= SwitchCyberJoyT && ay <= SwitchCyberJoyB;
                        if (joy || b - r < 40 || g - r < 30) continue;
                        // Feather: fully transparent at luminance 70, fully opaque at 140.
                        double a = (lum - 70.0) / 70.0;
                        if (a <= 0) continue;
                        if (a > 1) a = 1;
                        outPx[i] = (byte)b;
                        outPx[i + 1] = (byte)g;
                        outPx[i + 2] = (byte)r;
                        outPx[i + 3] = (byte)Math.Round(a * 255.0);
                    }
                }
                var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, outPx, stride);
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        internal void ScheduleSwitchCyberLinesV185()
        {
            try
            {
                if (switchCyberScheduledV185 || pageBgImage == null) return;
                switchCyberScheduledV185 = true;
                switchCyberRootV185 = VisualTreeHelper.GetParent(pageBgImage) as Grid;
                // After the first frame: extract off the UI thread, then attach on the UI thread.
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(delegate
                {
                    BitmapSource art = bgSwitchMods;
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate
                    {
                        BitmapSource lines = BuildSwitchCyberLinesV185(art);
                        try
                        {
                            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { AttachSwitchCyberLinesV185(lines); }));
                        }
                        catch { }
                    });
                }));
            }
            catch { }
        }

        void AttachSwitchCyberLinesV185(BitmapSource lines)
        {
            try
            {
                if (lines == null || switchCyberRootV185 == null || switchCyberLinesV185 != null) return;
                switchCyberLinesBmpV185 = lines;
                switchCyberLinesV185 = new Image
                {
                    Tag = "SwitchCyberLinesV185",
                    Source = lines,
                    Stretch = pageBgImage.Stretch,
                    HorizontalAlignment = pageBgImage.HorizontalAlignment,
                    VerticalAlignment = pageBgImage.VerticalAlignment,
                    IsHitTestVisible = false,
                    Opacity = SwitchCyberLayerOpacityV185,
                    Visibility = Visibility.Collapsed
                };
                RenderOptions.SetBitmapScalingMode(switchCyberLinesV185, BitmapScalingMode.LowQuality);
                var cache = new BitmapCache { RenderAtScale = 1.0 };
                cache.Freeze();
                switchCyberLinesV185.CacheMode = cache;
                int idx = switchCyberRootV185.Children.IndexOf(pageBgImage);
                if (idx >= 0) switchCyberRootV185.Children.Insert(idx + 1, switchCyberLinesV185);
                else switchCyberRootV185.Children.Add(switchCyberLinesV185);
                switchCyberPulseV185 = new DoubleAnimation
                {
                    // v1.8.7 (Eric): faster (~1.6s half-cycle) and deeper trough (0.08); peak unchanged (layer opacity stays 0.85).
                    From = SwitchCyberPulseFromV187, To = 1.0, Duration = TimeSpan.FromSeconds(SwitchCyberPulseHalfCycleSecondsV187),
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                Closed += delegate { StopSwitchCyberPulseV185(); };
                IsVisibleChanged += delegate { UpdateSwitchCyberLinesV185(); };
                StateChanged += delegate { UpdateSwitchCyberLinesV185(); };
                UpdateSwitchCyberLinesV185();
            }
            catch { }
        }

        void StopSwitchCyberPulseV185()
        {
            try
            {
                if (switchCyberLinesV185 != null)
                {
                    switchCyberLinesV185.BeginAnimation(UIElement.OpacityProperty, null);
                    switchCyberLinesV185.Visibility = Visibility.Collapsed;
                }
                switchCyberPulseRunningV185 = false;
            }
            catch { }
        }

        internal void UpdateSwitchCyberLinesV185()
        {
            try
            {
                if (switchCyberLinesV185 == null) return;
                bool on = activePage == AppPage.Switch && IsVisible && WindowState != WindowState.Minimized;
                if (on)
                {
                    switchCyberLinesV185.Visibility = Visibility.Visible;
                    if (!switchCyberPulseRunningV185)
                    {
                        switchCyberLinesV185.BeginAnimation(UIElement.OpacityProperty, switchCyberPulseV185);
                        switchCyberPulseRunningV185 = true;
                    }
                }
                else StopSwitchCyberPulseV185();
            }
            catch { }
        }
    }
}
