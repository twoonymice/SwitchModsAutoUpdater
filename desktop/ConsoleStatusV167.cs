// v1.6.8: background Switch console screen status = a slowly pulsing glowing border tracing the perimeter of the
// Switch screen in the background Switch picture. Zero text, zero icons, no RCM status.
// Green while connected (Wi-Fi or SD card), red while not connected. Lives between the background artwork and the UI,
// IsHitTestVisible = false, so it never blocks foreground controls. Hidden on the Smash Mods page (different artwork).
using System;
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
        public Border ConsoleSmashBallBorderForTestV168 { get { return consoleSmashBallBorderV168; } }
        public Border ConsoleActiveBorderForTestV168 { get { return activePage == AppPage.Smash ? consoleSmashBallBorderV168 : consoleScreenBorderV168; } }
        public double ConsoleBgOpacityForTestV168 { get { return pageBgImage != null ? pageBgImage.Opacity : 1.0; } }
        // Smash Ball circle measured on bg_smash_mods.jpg (1280x720): x 521..757, y 83..306.
        public const double SmashBallLV168 = 521, SmashBallTV168 = 83, SmashBallRV168 = 757, SmashBallBV168 = 306;
        DoubleAnimation consolePulseAnimV168;
        bool consolePulseRunningV168;
        // Kept for compatibility with older test accessors (never shown).
        TextBlock consoleConnTextV167, consoleRcmTextV167;
        bool consoleRcmDetectedV167;

        // Switch screen perimeter measured on bg_switch_mods.jpg (1280x720): x 306..974, y 205..522.
        public const double ConsoleBgImageWV168 = 1280, ConsoleBgImageHV168 = 720;
        public const double ConsoleScreenLV168 = 306, ConsoleScreenTV168 = 205, ConsoleScreenRV168 = 974, ConsoleScreenBV168 = 522;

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
                    CornerRadius = new CornerRadius(10),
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
                    Effect = new DropShadowEffect { Color = ConsoleRedV168, BlurRadius = 28, ShadowDepth = 0, Opacity = 0.95 }
                };
                consoleStatusOverlayV167.Children.Add(consoleScreenBorderV168);
                consoleStatusOverlayV167.Children.Add(consoleSmashBallBorderV168);
                int idx = bgRoot.Children.IndexOf(pageBgImage);
                if (idx >= 0) bgRoot.Children.Insert(idx + 1, consoleStatusOverlayV167); else bgRoot.Children.Insert(0, consoleStatusOverlayV167);

                // v1.6.8: glow layer opacity capped by the background artwork opacity, pulsing gently
                // between ~0.35 * bgOpacity and 1.0 * bgOpacity so it never looks brighter than the background.
                double bgOp = pageBgImage != null ? pageBgImage.Opacity : 0.38;
                consoleStatusOverlayV167.Opacity = bgOp;
                consolePulseAnimV168 = new DoubleAnimation
                {
                    From = 0.35, To = 1.0, Duration = TimeSpan.FromSeconds(2.4),
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                consoleScreenBorderV168.BeginAnimation(UIElement.OpacityProperty, consolePulseAnimV168);
                if (consoleSmashBallBorderV168 != null) consoleSmashBallBorderV168.BeginAnimation(UIElement.OpacityProperty, consolePulseAnimV168);
                consolePulseRunningV168 = true;
                Closed += (cs, ce) =>
                {
                    try
                    {
                        if (consoleScreenBorderV168 != null) consoleScreenBorderV168.BeginAnimation(UIElement.OpacityProperty, null);
                        if (consoleSmashBallBorderV168 != null) consoleSmashBallBorderV168.BeginAnimation(UIElement.OpacityProperty, null);
                    }
                    catch { }
                };

                consoleStatusOverlayV167.SizeChanged += (s, e) => LayoutConsoleScreenBorderV168();
                bgRoot.SizeChanged += (s, e) => LayoutConsoleScreenBorderV168();

                linkText.TargetUpdated += (s, e) => UpdateConsoleStatusV167();
                var dpd = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
                if (dpd != null && linkText != null) dpd.AddValueChanged(linkText, (s, e) => UpdateConsoleStatusV167());
                UpdateConsoleStatusV167();
                LayoutConsoleScreenBorderV168();
            }
            catch { }
        }

        // Maps the measured screen rectangle through the UniformToFill transform of the background image.
        internal void LayoutConsoleScreenBorderV168()
        {
            try
            {
                if (consoleStatusOverlayV167 == null || consoleScreenBorderV168 == null) return;
                double vw = consoleStatusOverlayV167.ActualWidth, vh = consoleStatusOverlayV167.ActualHeight;
                if (vw <= 0 || vh <= 0) return;
                double scale = Math.Max(vw / ConsoleBgImageWV168, vh / ConsoleBgImageHV168);
                double ox = (vw - ConsoleBgImageWV168 * scale) / 2, oy = (vh - ConsoleBgImageHV168 * scale) / 2;
                consoleScreenBorderV168.Margin = new Thickness(ox + ConsoleScreenLV168 * scale, oy + ConsoleScreenTV168 * scale, 0, 0);
                consoleScreenBorderV168.Width = (ConsoleScreenRV168 - ConsoleScreenLV168) * scale;
                consoleScreenBorderV168.Height = (ConsoleScreenBV168 - ConsoleScreenTV168) * scale;
                consoleScreenBorderV168.CornerRadius = new CornerRadius(Math.Max(4, 10 * scale));
                consoleScreenBorderV168.BorderThickness = new Thickness(Math.Max(2, 4 * scale));
                if (consoleSmashBallBorderV168 != null)
                {
                    consoleSmashBallBorderV168.Margin = new Thickness(ox + SmashBallLV168 * scale, oy + SmashBallTV168 * scale, 0, 0);
                    double bw = (SmashBallRV168 - SmashBallLV168) * scale, bh = (SmashBallBV168 - SmashBallTV168) * scale;
                    consoleSmashBallBorderV168.Width = bw;
                    consoleSmashBallBorderV168.Height = bh;
                    consoleSmashBallBorderV168.CornerRadius = new CornerRadius(Math.Max(bw, bh) / 2);
                    consoleSmashBallBorderV168.BorderThickness = new Thickness(Math.Max(2, 4 * scale));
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
                var stroke = connected ? ConsoleGreenBrightV168 : ConsoleRedBrightV168;
                var glow = connected ? ConsoleGreenV168 : ConsoleRedV168;
                bool smash = activePage == AppPage.Smash;
                foreach (var b in new[] { consoleScreenBorderV168, consoleSmashBallBorderV168 })
                {
                    if (b == null) continue;
                    b.BorderBrush = new SolidColorBrush(stroke);
                    var ds = b.Effect as DropShadowEffect;
                    if (ds != null) ds.Color = glow;
                }
                if (pageBgImage != null) consoleStatusOverlayV167.Opacity = pageBgImage.Opacity;
                // Switch Mods page: Switch screen border. Smash Mods page: Smash Ball perimeter.
                consoleStatusOverlayV167.Visibility = Visibility.Visible;
                consoleScreenBorderV168.Visibility = smash ? Visibility.Collapsed : Visibility.Visible;
                if (consoleSmashBallBorderV168 != null) consoleSmashBallBorderV168.Visibility = smash ? Visibility.Visible : Visibility.Collapsed;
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
