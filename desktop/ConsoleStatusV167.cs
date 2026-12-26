// v1.6.8: background Switch console screen status = a slowly pulsing glowing border tracing the perimeter of the
// Switch screen in the background Switch picture. Zero text, zero icons, no RCM status.
// Green while connected (Wi-Fi or SD card), red while not connected. Lives between the background artwork and the UI,
// IsHitTestVisible = false, so it never blocks foreground controls. Hidden on the Smash Mods page (different artwork).
using System;
using System.Collections.Generic;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Grid consoleStatusOverlayV167;
        Border consoleScreenBorderV168;
        Border consoleSmashBallBorderV168;   // v1.6.8: same glow tracing the Smash Ball on the Smash Mods page
        Border consoleSmashBallInnerBorderV1783;   // v1.7.83: brighter inner accent ring (inner side 15% thicker)
        System.Windows.Shapes.Ellipse consoleSmashBallWhiteGlowV17101;   // v1.7.101: whole-ball white glow while active
        Image consoleSmashBallArtV17117;   // v1.7.117: ball art overlay, 70% effective opacity while glowing
        public Image ConsoleSmashBallArtForTestV17117 { get { return consoleSmashBallArtV17117; } }
        public Border ConsoleSmashBallBorderForTestV168 { get { return consoleSmashBallBorderV168; } }
        public Border ConsoleSmashBallInnerBorderForTestV1783 { get { return consoleSmashBallInnerBorderV1783; } }
        public System.Windows.Shapes.Ellipse ConsoleSmashBallWhiteGlowForTestV17101 { get { return consoleSmashBallWhiteGlowV17101; } }
        bool ballGlowLatchV17105;
        readonly List<long> ballTapTimesV17105 = new List<long>();
        public bool BallGlowLatchForTestV17105 { get { return ballGlowLatchV17105; } }
        public Border ConsoleActiveBorderForTestV168 { get { return activePage == AppPage.Smash ? consoleSmashBallBorderV168 : consoleScreenBorderV168; } }
        public double ConsoleBgOpacityForTestV168 { get { return pageBgImage != null ? pageBgImage.Opacity : 1.0; } }
        // Smash Ball outer edge measured on bg_smash_mods.jpg (1280x720): x 521..757, y 83..306 (slightly wider than tall).
        // v1.7.67: left edge nudged 521 -> 519.5; v1.7.70: Eric: slightly too far left, so half the nudge
        // back -> 520.25; v1.7.75: slightly more right -> 521, outer edge fuzzier (blur 28 -> 36, opacity 0.95 -> 0.85). Ring inner edge + clip ellipse derive from this bound and trace the ball.
        public const double SmashBallLV168 = 521, SmashBallTV168 = 83, SmashBallRV168 = 757, SmashBallBV168 = 306;
        // v1.7.65: the red/green glow ring sits OUTSIDE the Smash Ball: its inner edge traces the ball's
        // outer edge and neither the stroke nor the blurred glow may cover the ball edge. Same colours,
        // pulse, opacity and blur as before; only the geometry moved outward.
        public const double SmashBallGlowBlurV1765 = 36;
        // v1.7.70: 25% thicker ring (4 -> 5 at scale 1); inner edge still traces the ball, clip kept.
        // v1.7.78: another 15% thicker (5.5 -> 6.325 at scale 1, floor 2.75 -> 3.1625). One border
        // for both colours (brush/glow colour swapped in UpdateConsoleStatusV167), so red
        // and green thicken together.
        public static double SmashBallGlowThicknessV1765(double scale) { return Math.Max(3.1625, 6.325 * scale); }
        // v1.7.83: Eric: make the glow's inner side 15% thicker. The inner edge must still trace
        // the ball (never cover it), so instead of growing inward, a brighter accent ring now
        // occupies the inner 57.5% of the ring (15% thicker than the inner half) with its own
        // inner edge on the ball; total thickness and the fuzzy outer edge are unchanged.
        public const double SmashBallGlowInnerWeightV1783 = 1.15;
        public static double SmashBallGlowInnerThicknessV1783(double scale) { return SmashBallGlowThicknessV1765(scale) * 0.5 * SmashBallGlowInnerWeightV1783; }
        // Inner size = the ball itself; outer size = inner + one stroke thickness on every side, so the
        // stroke's inner edge lands exactly on the ball's outer edge.
        public static void SmashBallGlowGeometryV1765(double scale, out double thickness, out double innerWidth, out double innerHeight, out double outerWidth, out double outerHeight)
        {
            thickness = SmashBallGlowThicknessV1765(scale);
            innerWidth = (SmashBallRV168 - SmashBallLV168) * scale;
            innerHeight = (SmashBallBV168 - SmashBallTV168) * scale;
            outerWidth = innerWidth + 2 * thickness;
            outerHeight = innerHeight + 2 * thickness;
        }
        // v1.6.9: glow layer opacity 85% (Eric: glows should stand out a little more than the 0.38 artwork opacity).
        public const double ConsoleGlowLayerOpacityV169 = 0.85;
        DoubleAnimation consolePulseAnimV168;
        bool consolePulseRunningV168;
        // Kept for compatibility with older test accessors (never shown).
        TextBlock consoleConnTextV167 = null, consoleRcmTextV167 = null;
        bool consoleRcmDetectedV167;

        // v1.6.9: INNER Switch display (inside the black bezel) measured on bg_switch_mods.jpg (1280x720): x 343..937, y 228..500.
        // (v1.6.8 used x 306..974, y 205..522, which is the outer edge of the black bezel.)
        public const double ConsoleBgImageWV168 = 1280, ConsoleBgImageHV168 = 720;
        public const double ConsoleScreenLV168 = 343, ConsoleScreenTV168 = 228, ConsoleScreenRV168 = 937, ConsoleScreenBV168 = 500;
        public const double ConsoleScreenRadiusV169 = 3;   // inner display corners are nearly square

        public Grid ConsoleStatusOverlayForTestV167 { get { return consoleStatusOverlayV167; } }
        public Border ConsoleScreenBorderForTestV168 { get { return consoleScreenBorderV168; } }
        public DoubleAnimation ConsolePulseAnimationForTestV168 { get { return consolePulseAnimV168; } }
        public bool ConsolePulseRunningForTestV168 { get { return consolePulseRunningV168 && consoleScreenBorderV168 != null && consoleScreenBorderV168.HasAnimatedProperties; } }
        public TextBlock ConsoleConnTextForTestV167 { get { return consoleConnTextV167; } }
        public TextBlock ConsoleRcmTextForTestV167 { get { return consoleRcmTextV167; } }
        public bool ConsoleRcmDetectedForTestV167 { get { return consoleRcmDetectedV167; } }
        public void SetConsoleRcmForTestV167(bool detected) { consoleRcmDetectedV167 = detected; UpdateConsoleStatusV167(); }
        public bool ConsoleBorderConnectedForTestV168;

        static readonly Color ConsoleGreenV168 = Color.FromRgb(0x22, 0xC5, 0x5E);
        static readonly Color ConsoleRedV168 = Color.FromRgb(0xEF, 0x44, 0x44);
        static readonly Color ConsoleGreenBrightV168 = Color.FromRgb(0x4A, 0xDE, 0x80);
        static readonly Color ConsoleRedBrightV168 = Color.FromRgb(0xF8, 0x71, 0x71);
        // v1.7.83: whiter tints for the inner accent ring, both colours.
        static readonly Color ConsoleGreenInnerV1783 = Color.FromRgb(0x86, 0xEF, 0xAC);
        static readonly Color ConsoleRedInnerV1783 = Color.FromRgb(0xFC, 0xA5, 0xA5);
        // v1.7.101 (Eric): the regular glow rings stay GREEN while the
        // heartbeat/connection is active and RED while inactive (reverts the
        // v1.7.100 white ring); instead the WHOLE Smash Ball itself glows
        // white at 85% opacity while active (white overlay clipped to the
        // ball ellipse, pulsing with the rings). Inactive: no white overlay,
        // red rings only. The Switch screen glow keeps green/red as before.
        public const double SmashBallWhiteGlowOpacityV17101 = 0.85;
        public static Color SmashBallWhiteGlowColorV17101()
        {
            return Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF);   // white, 0xD9 = 85% alpha
        }
        public static bool SmashBallWhiteGlowVisibleV17101(bool active, bool smashPage)
        {
            return active && smashPage;
        }
        public static bool SmashBallWhiteGlowVisibleV17105(bool active, bool smashPage, bool latch)
        {
            return smashPage && (active || latch);
        }
        // v1.7.106 (Eric): the gaps between the Smash Ball pieces stay
        // 100% transparent - the white glow covers the ball pieces only,
        // never the cross gaps. Gap rects measured on the real art crop
        // (236x223 at x521..757, y83..306): vertical gap x50..98,
        // horizontal gap y134..151. The overlay is clipped to the ball
        // ellipse MINUS both gap rects, and additionally opacity-masked
        // by the alpha-keyed ball art (gaps alpha 0) when it loads.
        public static Rect SmashBallVerticalGapV17106(double bw, double bh)
        {
            return new Rect(bw * 50.0 / 236.0, 0, bw * 48.0 / 236.0, bh);
        }
        public static Rect SmashBallHorizontalGapV17106(double bw, double bh)
        {
            return new Rect(0, bh * 134.0 / 223.0, bw, bh * 17.0 / 223.0);
        }
        public static bool SmashBallWhiteGlowCoversV17106(double x, double y, double bw, double bh)
        {
            if (bw <= 0 || bh <= 0) return false;
            double dx = (x - bw / 2) / (bw / 2), dy = (y - bh / 2) / (bh / 2);
            if (dx * dx + dy * dy > 1.0) return false;
            if (SmashBallVerticalGapV17106(bw, bh).Contains(x, y)) return false;
            if (SmashBallHorizontalGapV17106(bw, bh).Contains(x, y)) return false;
            return true;
        }
        public static Geometry SmashBallWhiteGlowClipV17106(double bw, double bh)
        {
            Geometry g = new EllipseGeometry(new Point(bw / 2, bh / 2), bw / 2, bh / 2);
            g = new CombinedGeometry(GeometryCombineMode.Exclude, g,
                new RectangleGeometry(SmashBallVerticalGapV17106(bw, bh)));
            g = new CombinedGeometry(GeometryCombineMode.Exclude, g,
                new RectangleGeometry(SmashBallHorizontalGapV17106(bw, bh)));
            g.Freeze();
            return g;
        }
        // Ten taps inside a short window flip the latch; slower taps expire.
        public const int BallTapCountV17105 = 10;
        public const long BallTapWindowMsV17105 = 5000;   // v1.7.117: 3s was too tight to land 10 clicks
        public static bool BallTapSequenceV17105(List<long> times, long nowMs)
        {
            if (times == null) return false;
            times.RemoveAll(t => nowMs - t > BallTapWindowMsV17105 || t > nowMs);
            times.Add(nowMs);
            if (times.Count < BallTapCountV17105) return false;
            times.Clear();
            return true;
        }
        public static bool PointInSmashBallV17105(double x, double y, double scale, double ox, double oy)
        {
            if (scale <= 0) return false;
            double cx = ox + (SmashBallLV168 + SmashBallRV168) / 2 * scale;
            double cy = oy + (SmashBallTV168 + SmashBallBV168) / 2 * scale;
            double rx = (SmashBallRV168 - SmashBallLV168) / 2 * scale;
            double ry = (SmashBallBV168 - SmashBallTV168) / 2 * scale;
            double dx = (x - cx) / rx, dy = (y - cy) / ry;
            return dx * dx + dy * dy <= 1.0;
        }
        // v1.7.117 (Eric): 10-click toggle was not working - the ball area is
        // mostly covered by gallery panels / list rows, which the old blank
        // check rejected, and the exact ellipse was hard to hit. Hit area is
        // now the ball bounding box padded 15%, and panel/row/text clicks
        // count; only real controls (buttons, inputs, sliders, menus) don't,
        // so repeated clicking never fires an action.
        public static bool PointInSmashBallHitV17117(double x, double y, double scale, double ox, double oy)
        {
            if (scale <= 0) return false;
            double padX = (SmashBallRV168 - SmashBallLV168) * 0.15 * scale;
            double padY = (SmashBallBV168 - SmashBallTV168) * 0.15 * scale;
            return x >= ox + SmashBallLV168 * scale - padX && x <= ox + SmashBallRV168 * scale + padX
                && y >= oy + SmashBallTV168 * scale - padY && y <= oy + SmashBallBV168 * scale + padY;
        }
        public static bool IsBlankTapSourceV17117(object source)
        {
            var d = source as DependencyObject;
            while (d != null)
            {
                if (d is ButtonBase || d is TextBoxBase || d is PasswordBox || d is ComboBox
                    || d is Slider || d is ScrollBar || d is MenuItem)
                    return false;
                if (!(d is Visual)) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return true;
        }
        // v1.7.117 (Eric): while the whole ball glows white, the background
        // Smash ball itself sits at 70% opacity (off by default until the
        // latch is triggered or the heartbeat reads green/connected).
        public const double SmashBallBgGlowOpacityV17117 = 0.70;
        public static double SmashBallArtOverlayOpacityV17117(double bgOpacity)
        {
            if (bgOpacity >= SmashBallBgGlowOpacityV17117) return 0;
            if (bgOpacity < 0) bgOpacity = 0;
            return (SmashBallBgGlowOpacityV17117 - bgOpacity) / (1.0 - bgOpacity);
        }
        public bool RegisterBallTapForTestV17105(long nowMs)
        {
            if (activePage != AppPage.Smash) return false;
            if (!BallTapSequenceV17105(ballTapTimesV17105, nowMs)) return false;
            ballGlowLatchV17105 = !ballGlowLatchV17105;
            UpdateConsoleStatusV167();
            return true;
        }
        void OnBallTapV17105(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (activePage != AppPage.Smash || consoleStatusOverlayV167 == null) return;
                if (!IsBlankTapSourceV17117(e.OriginalSource)) return;
                Point p = e.GetPosition(consoleStatusOverlayV167);
                double scale, ox, oy;
                GetConsoleBgMappingV169(out scale, out ox, out oy);
                if (!PointInSmashBallHitV17117(p.X, p.Y, scale, ox, oy)) return;
                RegisterBallTapForTestV17105(Environment.TickCount);
            }
            catch { }
        }
        public static Color SmashBallGlowRingColorV17101(bool active)
        {
            return active ? ConsoleGreenV168 : ConsoleRedV168;
        }
        public static Color SmashBallGlowRingStrokeV17101(bool active)
        {
            return active ? ConsoleGreenBrightV168 : ConsoleRedBrightV168;
        }
        public static Color SmashBallGlowInnerStrokeV17101(bool active)
        {
            return active ? ConsoleGreenInnerV1783 : ConsoleRedInnerV1783;
        }

        internal void InitConsoleStatusV167(Grid bgRoot)
        {
            try
            {
                if (bgRoot == null || consoleStatusOverlayV167 != null) return;
                consoleScreenBorderV168 = new Border
                {
                    Tag = "ConsoleScreenGlowBorderV168",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(4),
                    CornerRadius = new CornerRadius(ConsoleScreenRadiusV169),
                    BorderBrush = new SolidColorBrush(ConsoleRedBrightV168),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = false,
                    Effect = new DropShadowEffect { Color = ConsoleRedV168, BlurRadius = 28, ShadowDepth = 0, Opacity = 0.95 }
                };
                consoleStatusOverlayV167 = new Grid
                {
                    Tag = "ConsoleStatusOverlayV167",
                    IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    ClipToBounds = false
                };
                consoleSmashBallBorderV168 = new Border
                {
                    Tag = "ConsoleSmashBallGlowBorderV168",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(4),
                    BorderBrush = new SolidColorBrush(ConsoleRedBrightV168),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed,
                    Effect = new DropShadowEffect { Color = ConsoleRedV168, BlurRadius = SmashBallGlowBlurV1765, ShadowDepth = 0, Opacity = 0.85 }
                };
                consoleSmashBallInnerBorderV1783 = new Border
                {
                    Tag = "ConsoleSmashBallGlowInnerBorderV1783",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(2),
                    BorderBrush = new SolidColorBrush(ConsoleRedInnerV1783),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed,
                    Effect = new DropShadowEffect { Color = ConsoleRedV168, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.9 }
                };
                // v1.7.101: whole-ball white glow overlay (clipped to the ball in
                // LayoutConsoleScreenBorderV168; shown only while active).
                consoleSmashBallWhiteGlowV17101 = new System.Windows.Shapes.Ellipse
                {
                    Tag = "ConsoleSmashBallWhiteGlowV17101",
                    Fill = new SolidColorBrush(SmashBallWhiteGlowColorV17101()),
                    StrokeThickness = 0,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed
                };
                // v1.7.106: mask the white glow with the alpha-keyed ball
                // art itself (cross gaps alpha 0, pieces alpha 255), so
                // the gaps are 100% transparent exactly as drawn. The
                // geometry clip in Layout is the fallback if art fails.
                try
                {
                    var ballMask = ModThumbnailsV161.SmashBallGreyImageV1794();
                    if (ballMask != null)
                        consoleSmashBallWhiteGlowV17101.OpacityMask =
                            new ImageBrush(ballMask) { Stretch = Stretch.Fill };
                }
                catch { }
                // v1.7.117: ball-art overlay (alpha-keyed pieces, gaps clear)
                // shown only while glowing, lifting the background ball to
                // 70% effective opacity over the dimmed artwork.
                try
                {
                    var ballArt = ModThumbnailsV161.SmashBallGreyImageV1794();
                    if (ballArt != null)
                        consoleSmashBallArtV17117 = new Image
                        {
                            Tag = "ConsoleSmashBallArtV17117", Source = ballArt, Stretch = Stretch.Fill,
                            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                            IsHitTestVisible = false, Visibility = Visibility.Collapsed,
                            Opacity = SmashBallArtOverlayOpacityV17117(UiPrefsV166.BgArtworkOpacity)
                        };
                }
                catch { }
                consoleStatusOverlayV167.Children.Add(consoleScreenBorderV168);
                if (consoleSmashBallArtV17117 != null) consoleStatusOverlayV167.Children.Add(consoleSmashBallArtV17117);
                consoleStatusOverlayV167.Children.Add(consoleSmashBallWhiteGlowV17101);
                consoleStatusOverlayV167.Children.Add(consoleSmashBallBorderV168);
                consoleStatusOverlayV167.Children.Add(consoleSmashBallInnerBorderV1783);
                int idx = bgRoot.Children.IndexOf(pageBgImage);
                if (idx >= 0) bgRoot.Children.Insert(idx + 1, consoleStatusOverlayV167); else bgRoot.Children.Insert(0, consoleStatusOverlayV167);

                // v1.6.8: glow layer opacity capped by the background artwork opacity, pulsing gently
                // between ~0.35 * bgOpacity and 1.0 * bgOpacity so it never looks brighter than the background.
                // v1.6.9: glow layer at 85% opacity, pulsing gently between ~0.35 * 0.85 and 0.85.
                consoleStatusOverlayV167.Opacity = ConsoleGlowLayerOpacityV169;
                consolePulseAnimV168 = new DoubleAnimation
                {
                    From = 0.35, To = 1.0, Duration = TimeSpan.FromSeconds(2.4),
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                consoleScreenBorderV168.BeginAnimation(UIElement.OpacityProperty, consolePulseAnimV168);
                if (consoleSmashBallBorderV168 != null) consoleSmashBallBorderV168.BeginAnimation(UIElement.OpacityProperty, consolePulseAnimV168);
                if (consoleSmashBallInnerBorderV1783 != null) consoleSmashBallInnerBorderV1783.BeginAnimation(UIElement.OpacityProperty, consolePulseAnimV168);
                if (consoleSmashBallWhiteGlowV17101 != null) consoleSmashBallWhiteGlowV17101.BeginAnimation(UIElement.OpacityProperty, consolePulseAnimV168);
                consolePulseRunningV168 = true;
                Closed += (cs, ce) =>
                {
                    try
                    {
                        if (consoleScreenBorderV168 != null) consoleScreenBorderV168.BeginAnimation(UIElement.OpacityProperty, null);
                        if (consoleSmashBallBorderV168 != null) consoleSmashBallBorderV168.BeginAnimation(UIElement.OpacityProperty, null);
                        if (consoleSmashBallInnerBorderV1783 != null) consoleSmashBallInnerBorderV1783.BeginAnimation(UIElement.OpacityProperty, null);
                        if (consoleSmashBallWhiteGlowV17101 != null) consoleSmashBallWhiteGlowV17101.BeginAnimation(UIElement.OpacityProperty, null);
                    }
                    catch { }
                };

                consoleStatusOverlayV167.SizeChanged += (s, e) => LayoutConsoleScreenBorderV168();
                bgRoot.SizeChanged += (s, e) => LayoutConsoleScreenBorderV168();
                if (pageBgImage != null) pageBgImage.SizeChanged += (s, e) => LayoutConsoleScreenBorderV168();   // v1.6.9

                linkText.TargetUpdated += (s, e) => UpdateConsoleStatusV167();
                var dpd = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
                if (dpd != null && linkText != null)
                {
                    // v1.6.9: the descriptor keeps a static reference to the handler's target; detach on close so closed windows can be collected.
                    EventHandler onLinkTextV169 = (s, e) => UpdateConsoleStatusV167();
                    var linkTextV169 = linkText;
                    dpd.AddValueChanged(linkTextV169, onLinkTextV169);
                    Closed += (cs169, ce169) => { try { dpd.RemoveValueChanged(linkTextV169, onLinkTextV169); } catch { } };
                }
                PreviewMouseLeftButtonDown += OnBallTapV17105;
                UpdateConsoleStatusV167();
                LayoutConsoleScreenBorderV168();
                InitSmashBallFlamesV180();   // v1.8.0: flames inside the Smash ball while the heartbeat is active
            }
            catch { }
        }

        // v1.6.9: WPF Image with Stretch=UniformToFill measures/arranges itself to the *scaled artwork* size (larger than
        // its slot on the overflowing axis) and, with Stretch alignment, is placed at the TOP-LEFT of its parent Grid; the
        // overflow is clipped on the right / bottom only. v1.6.8 assumed the overflow was centered, which shifted the glows
        // up (or left) by half the overflow. Read the artwork element's real rendered bounds instead of assuming.
        internal void GetConsoleBgMappingV169(out double scale, out double ox, out double oy)
        {
            double vw = consoleStatusOverlayV167 != null ? consoleStatusOverlayV167.ActualWidth : 0;
            double vh = consoleStatusOverlayV167 != null ? consoleStatusOverlayV167.ActualHeight : 0;
            scale = Math.Max(vw / ConsoleBgImageWV168, vh / ConsoleBgImageHV168);
            ox = 0; oy = 0;
            try
            {
                if (pageBgImage != null && consoleStatusOverlayV167 != null && pageBgImage.ActualWidth > 0 && pageBgImage.ActualHeight > 0)
                {
                    var src = pageBgImage.Source as System.Windows.Media.Imaging.BitmapSource;
                    double iw = src != null && src.Width > 0 ? src.Width : ConsoleBgImageWV168;
                    double ih = src != null && src.Height > 0 ? src.Height : ConsoleBgImageHV168;
                    // UniformToFill keeps aspect: the rendered artwork scale is the larger of the element's two axis scales.
                    scale = Math.Max(pageBgImage.ActualWidth / iw, pageBgImage.ActualHeight / ih);
                    Point o = pageBgImage.TranslatePoint(new Point(0, 0), consoleStatusOverlayV167);
                    ox = o.X; oy = o.Y;
                }
            }
            catch { ox = 0; oy = 0; }
        }

        // Maps the measured screen rectangle through the actual UniformToFill placement of the background image.
        internal void LayoutConsoleScreenBorderV168()
        {
            try
            {
                if (consoleStatusOverlayV167 == null || consoleScreenBorderV168 == null) return;
                double vw = consoleStatusOverlayV167.ActualWidth, vh = consoleStatusOverlayV167.ActualHeight;
                if (vw <= 0 || vh <= 0) return;
                double scale, ox, oy;
                GetConsoleBgMappingV169(out scale, out ox, out oy);
                consoleScreenBorderV168.Margin = new Thickness(ox + ConsoleScreenLV168 * scale, oy + ConsoleScreenTV168 * scale, 0, 0);
                consoleScreenBorderV168.Width = (ConsoleScreenRV168 - ConsoleScreenLV168) * scale;
                consoleScreenBorderV168.Height = (ConsoleScreenBV168 - ConsoleScreenTV168) * scale;
                consoleScreenBorderV168.CornerRadius = new CornerRadius(Math.Max(2, ConsoleScreenRadiusV169 * scale));
                consoleScreenBorderV168.BorderThickness = new Thickness(Math.Max(2, 4 * scale));
                if (consoleSmashBallBorderV168 != null)
                {
                    // v1.7.65: expand the ring outward by its own stroke thickness so the stroke's inner
                    // edge traces the outside of the ball instead of being drawn over the ball edge.
                    double gt, bw, bh, ow, oh;
                    SmashBallGlowGeometryV1765(scale, out gt, out bw, out bh, out ow, out oh);
                    consoleSmashBallBorderV168.Margin = new Thickness(ox + SmashBallLV168 * scale - gt, oy + SmashBallTV168 * scale - gt, 0, 0);
                    consoleSmashBallBorderV168.Width = ow;
                    consoleSmashBallBorderV168.Height = oh;
                    consoleSmashBallBorderV168.CornerRadius = new CornerRadius(Math.Max(bw, bh) / 2 + gt);
                    consoleSmashBallBorderV168.BorderThickness = new Thickness(gt);
                    // Clip away everything inside the ball ellipse (stroke corners + inward blur), leaving
                    // only the outward glow; the clip's inner edge is the ball's outer edge.
                    var clip = new GeometryGroup { FillRule = FillRule.EvenOdd };
                    clip.Children.Add(new RectangleGeometry(new Rect(-SmashBallGlowBlurV1765, -SmashBallGlowBlurV1765,
                        ow + 2 * SmashBallGlowBlurV1765, oh + 2 * SmashBallGlowBlurV1765)));
                    clip.Children.Add(new EllipseGeometry(new Point(gt + bw / 2, gt + bh / 2), bw / 2, bh / 2));
                    consoleSmashBallBorderV168.Clip = clip;
                    // v1.7.83: inner accent ring — inner edge on the ball, stroke = inner 57.5%
                    // of the main ring, same EvenOdd ball clip so it never covers the ball.
                    if (consoleSmashBallInnerBorderV1783 != null)
                    {
                        double it = SmashBallGlowInnerThicknessV1783(scale);
                        double iow = bw + 2 * it, ioh = bh + 2 * it;
                        consoleSmashBallInnerBorderV1783.Margin = new Thickness(ox + SmashBallLV168 * scale - it, oy + SmashBallTV168 * scale - it, 0, 0);
                        consoleSmashBallInnerBorderV1783.Width = iow;
                        consoleSmashBallInnerBorderV1783.Height = ioh;
                        consoleSmashBallInnerBorderV1783.CornerRadius = new CornerRadius(Math.Max(bw, bh) / 2 + it);
                        consoleSmashBallInnerBorderV1783.BorderThickness = new Thickness(it);
                        var iclip = new GeometryGroup { FillRule = FillRule.EvenOdd };
                        iclip.Children.Add(new RectangleGeometry(new Rect(-SmashBallGlowBlurV1765, -SmashBallGlowBlurV1765,
                            iow + 2 * SmashBallGlowBlurV1765, ioh + 2 * SmashBallGlowBlurV1765)));
                        iclip.Children.Add(new EllipseGeometry(new Point(it + bw / 2, it + bh / 2), bw / 2, bh / 2));
                        consoleSmashBallInnerBorderV1783.Clip = iclip;
                    }
                    // v1.7.101: white overlay covers the whole ball (bw x bh at the
                    // ball's own bounds), never spilling past the ball onto the
                    // rings/artwork. v1.7.106 (Eric): clipped to the ball ellipse
                    // MINUS the cross gaps, so the gaps between the pieces stay
                    // 100% transparent (plus the alpha-art opacity mask above).
                    if (consoleSmashBallWhiteGlowV17101 != null)
                    {
                        consoleSmashBallWhiteGlowV17101.Margin = new Thickness(ox + SmashBallLV168 * scale, oy + SmashBallTV168 * scale, 0, 0);
                        consoleSmashBallWhiteGlowV17101.Width = bw;
                        consoleSmashBallWhiteGlowV17101.Height = bh;
                        consoleSmashBallWhiteGlowV17101.Clip = SmashBallWhiteGlowClipV17106(bw, bh);
                    }
                    if (consoleSmashBallArtV17117 != null)
                    {
                        consoleSmashBallArtV17117.Margin = new Thickness(ox + SmashBallLV168 * scale, oy + SmashBallTV168 * scale, 0, 0);
                        consoleSmashBallArtV17117.Width = bw;
                        consoleSmashBallArtV17117.Height = bh;
                        consoleSmashBallArtV17117.Clip = SmashBallWhiteGlowClipV17106(bw, bh);
                    }
                    LayoutSmashBallFlamesV180();
                }
            }
            catch { }
        }

        public void UpdateConsoleStatusV167PublicForTest() { UpdateConsoleStatusV167(); LayoutConsoleScreenBorderV168(); }

        internal void UpdateConsoleStatusV167()
        {
            try
            {
                if (consoleStatusOverlayV167 == null || linkText == null || consoleScreenBorderV168 == null) return;
                string t = linkText.Text ?? "";
                bool connected = t.IndexOf("connected", StringComparison.OrdinalIgnoreCase) >= 0 && t.IndexOf("Not connected", StringComparison.OrdinalIgnoreCase) < 0
                    && t.IndexOf("Checking", StringComparison.OrdinalIgnoreCase) < 0;
                ConsoleBorderConnectedForTestV168 = connected;
                bool smash = activePage == AppPage.Smash;
                // Regular glow rings (Switch screen + Smash Ball outer ring):
                // green while active, red while inactive (v1.7.101 reverts the
                // v1.7.100 white ring).
                foreach (var b in new[] { consoleScreenBorderV168, consoleSmashBallBorderV168 })
                {
                    if (b == null) continue;
                    b.BorderBrush = new SolidColorBrush(SmashBallGlowRingStrokeV17101(connected));
                    var ds = b.Effect as DropShadowEffect;
                    if (ds != null) ds.Color = SmashBallGlowRingColorV17101(connected);
                }
                if (consoleSmashBallInnerBorderV1783 != null)
                {
                    consoleSmashBallInnerBorderV1783.BorderBrush = new SolidColorBrush(SmashBallGlowInnerStrokeV17101(connected));
                    var ids = consoleSmashBallInnerBorderV1783.Effect as DropShadowEffect;
                    if (ids != null) { ids.Color = SmashBallGlowRingColorV17101(connected); ids.Opacity = 0.9; }
                }
                // v1.7.101: the whole ball glows white only while active (Smash page).
                bool ballGlowingV17117 = SmashBallWhiteGlowVisibleV17105(connected, smash, ballGlowLatchV17105);
                if (consoleSmashBallWhiteGlowV17101 != null)
                    consoleSmashBallWhiteGlowV17101.Visibility = ballGlowingV17117 ? Visibility.Visible : Visibility.Collapsed;
                if (consoleSmashBallArtV17117 != null)
                {
                    consoleSmashBallArtV17117.Opacity = SmashBallArtOverlayOpacityV17117(UiPrefsV166.BgArtworkOpacity);
                    consoleSmashBallArtV17117.Visibility = ballGlowingV17117 ? Visibility.Visible : Visibility.Collapsed;
                }
                consoleStatusOverlayV167.Opacity = ConsoleGlowLayerOpacityV169;   // v1.6.9
                // Switch Mods page: Switch screen border. Smash Mods page: Smash Ball perimeter.
                consoleStatusOverlayV167.Visibility = Visibility.Visible;
                consoleScreenBorderV168.Visibility = smash ? Visibility.Collapsed : Visibility.Visible;
                if (consoleSmashBallBorderV168 != null) consoleSmashBallBorderV168.Visibility = smash ? Visibility.Visible : Visibility.Collapsed;
                if (consoleSmashBallInnerBorderV1783 != null) consoleSmashBallInnerBorderV1783.Visibility = smash ? Visibility.Visible : Visibility.Collapsed;
                UpdateSmashBallFlamesV180();
                LayoutConsoleScreenBorderV168();
            }
            catch { }
        }
    }

    public static class ConsoleSdProbeV167
    {
        static DateTime sdScanCacheUtcV167 = DateTime.MinValue;
        static bool sdScanCacheValV167;
        // Cached (5 s) check so the console overlay never enumerates drives on every text change.
        public static bool FindSwitchSdDrivesCachedV167()
        {
            if ((DateTime.UtcNow - sdScanCacheUtcV167).TotalSeconds < 5) return sdScanCacheValV167;
            sdScanCacheUtcV167 = DateTime.UtcNow;
            try { sdScanCacheValV167 = LocalSdFs.FindSwitchSdDrives().Count > 0; } catch { sdScanCacheValV167 = false; }
            return sdScanCacheValV167;
        }
    }
}
