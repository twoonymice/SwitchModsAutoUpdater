// v1.4.26: luminous "Popular Mods" spotlight button (gradient, gold border, soft glow, vector sparkle icon).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace SwitchAutoUpdater
{
    // v1.7.129: shared so the Homebrew menu's Popular Mods button uses
    // exactly the utilities-section design.
    public static class PopularButtonStyleV17129
    {
        public static void Apply(Button b)
        {
            if (b == null) return;
            b.Tag = "PopularModsV1426";
            string label = (b.Content as string) ?? "Browse Mods";
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var star = new Path
            {
                Tag = "PopularSparkleV1426",
                Data = Geometry.Parse("M7,0 L8.8,5.2 L14,7 L8.8,8.8 L7,14 L5.2,8.8 L0,7 L5.2,5.2 Z M12.5,0.5 L13.1,2.2 L14.8,2.8 L13.1,3.4 L12.5,5.1 L11.9,3.4 L10.2,2.8 L11.9,2.2 Z"),
                Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xE7, 0xA3)),
                Width = 14, Height = 14, Stretch = Stretch.Uniform, Margin = new Thickness(-3, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center   // v2.1.7 nudge
            };
            sp.Children.Add(star);
            sp.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            b.Content = sp;
            b.Padding = new Thickness(10, 3, 11, 3);   // v2.1.4: tighter Utilities buttons
            b.BorderThickness = new Thickness(1);
            Action apply = () =>
            {
                if (!b.IsEnabled)
                {
                    b.Background = new SolidColorBrush(UiThemeV1423.DisabledBgColor);
                    b.BorderBrush = new SolidColorBrush(UiThemeV1423.DisabledBorderColor);
                    b.Effect = null;
                    star.Fill = new SolidColorBrush(UiThemeV1423.DisabledFgColor);
                }
                else
                {
                    bool hover = b.IsMouseOver;
                    b.Background = MainWindow.PopularGradientForStyleV17129(hover);
                    b.BorderBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
                    b.Effect = MainWindow.PopularGlowForStyleV17129(hover);
                    star.Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xE7, 0xA3));
                }
            };
            b.MouseEnter += (s, e) => apply();
            b.MouseLeave += (s, e) => apply();
            b.IsEnabledChanged += (s, e) => apply();
            apply();
        }
    }

    public partial class MainWindow
    {
        internal static LinearGradientBrush PopularGradientForStyleV17129(bool hover) { return PopularGradientV1426(hover); }
        internal static DropShadowEffect PopularGlowForStyleV17129(bool hover) { return PopularGlowV1426(hover); }
        static LinearGradientBrush PopularGradientV1426(bool hover)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            if (!hover)
            {
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x4C, 0x1D, 0x95), 0.0));   // deep royal violet
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xBE, 0x2F, 0x7A), 0.55));  // magenta-rose
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xD9, 0x8A, 0x1E), 1.0));   // warm amber-gold
            }
            else
            {
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x6D, 0x28, 0xD9), 0.0));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xE0, 0x3C, 0x8E), 0.55));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xF5, 0xA8, 0x24), 1.0));
            }
            g.Freeze();
            return g;
        }

        static DropShadowEffect PopularGlowV1426(bool hover)
        {
            return new DropShadowEffect { Color = Color.FromRgb(0xF5, 0x9E, 0x0B), BlurRadius = hover ? 16 : 10, ShadowDepth = 0, Opacity = hover ? 0.85 : 0.55 };
        }

        public void StylePopularButtonV1426(Button b) { PopularButtonStyleV17129.Apply(b); }
        void StylePopularButtonOldV1426(Button b)
        {
            if (b == null) return;
            b.Tag = "PopularModsV1426";
            string label = (b.Content as string) ?? "Browse Mods";
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var star = new Path
            {
                Tag = "PopularSparkleV1426",
                Data = Geometry.Parse("M7,0 L8.8,5.2 L14,7 L8.8,8.8 L7,14 L5.2,8.8 L0,7 L5.2,5.2 Z M12.5,0.5 L13.1,2.2 L14.8,2.8 L13.1,3.4 L12.5,5.1 L11.9,3.4 L10.2,2.8 L11.9,2.2 Z"),
                Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xE7, 0xA3)),
                Width = 14, Height = 14, Stretch = Stretch.Uniform, Margin = new Thickness(-3, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center   // v2.1.7 nudge
            };
            sp.Children.Add(star);
            sp.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            b.Content = sp;
            b.Padding = new Thickness(10, 3, 11, 3);   // v2.1.4: tighter Utilities buttons
            b.BorderThickness = new Thickness(1);
            Action apply = () =>
            {
                if (!b.IsEnabled)
                {
                    b.Background = new SolidColorBrush(UiThemeV1423.DisabledBgColor);
                    b.BorderBrush = new SolidColorBrush(UiThemeV1423.DisabledBorderColor);
                    b.Effect = null;
                    star.Fill = new SolidColorBrush(UiThemeV1423.DisabledFgColor);
                }
                else
                {
                    bool hover = b.IsMouseOver;
                    b.Background = PopularGradientV1426(hover);
                    b.BorderBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
                    b.Effect = PopularGlowV1426(hover);
                    star.Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xE7, 0xA3));
                }
            };
            b.MouseEnter += (s, e) => apply();
            b.MouseLeave += (s, e) => apply();
            b.IsEnabledChanged += (s, e) => apply();
            apply();
        }
    }
}
