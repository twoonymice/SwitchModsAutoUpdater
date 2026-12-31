// v2.2.14 (Eric): visible "Recommended (85%)" marker on the confidence threshold slider in the Link Sources menus
// (Link Sources for All Mods / for Category, Hardware Mode and Emulator Mode).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SwitchAutoUpdater
{
    public partial class BulkLinkSourcesDialogV2125
    {
        public const string RecommendedTipV2214 = "Below this, matches are more likely to be the wrong mod or a sibling variant.";
        internal Canvas RecommendedMarkerForTestV2214;
        internal Rectangle RecommendedTickForTestV2214;
        internal TextBlock RecommendedLabelForTestV2214;

        FrameworkElement BuildThresholdSliderWithRecommendedV2214()
        {
            var host = new Grid { Width = slider.Width, VerticalAlignment = VerticalAlignment.Center };
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            slider.Width = double.NaN;
            slider.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetRow(slider, 0);
            host.Children.Add(slider);

            var accent = new SolidColorBrush(Color.FromRgb(0xF2, 0xC9, 0x4C));
            accent.Freeze();
            var canvas = new Canvas { Height = 17, IsHitTestVisible = true, Tag = "RecommendedMarkerV2214" };
            var tick = new Rectangle { Width = 2, Height = 6, Fill = accent, Tag = "RecommendedTickV2214", ToolTip = RecommendedTipV2214 };
            var label = new TextBlock { Text = "Recommended (" + BulkLinkEngineV2125.DefaultThreshold + "%)", FontSize = 10.5, Foreground = accent, Tag = "RecommendedLabelV2214", ToolTip = RecommendedTipV2214 };
            canvas.Children.Add(tick);
            canvas.Children.Add(label);
            Grid.SetRow(canvas, 1);
            host.Children.Add(canvas);
            RecommendedMarkerForTestV2214 = canvas;
            RecommendedTickForTestV2214 = tick;
            RecommendedLabelForTestV2214 = label;

            Action place = () => PlaceRecommendedMarkerV2214(host, canvas, tick, label);
            slider.Loaded += (s, e) => place();
            slider.SizeChanged += (s, e) => place();
            host.SizeChanged += (s, e) => place();
            return host;
        }

        void PlaceRecommendedMarkerV2214(FrameworkElement host, Canvas canvas, Rectangle tick, TextBlock label)
        {
            try
            {
                double w = slider.ActualWidth > 0 ? slider.ActualWidth : host.ActualWidth;
                if (w <= 0) return;
                double frac = (BulkLinkEngineV2125.DefaultThreshold - slider.Minimum) / Math.Max(1, slider.Maximum - slider.Minimum);
                double x = frac * w;
                var track = slider.Template != null ? slider.Template.FindName("PART_Track", slider) as Track : null;
                if (track != null && track.ActualWidth > 0)
                {
                    Point p = track.TransformToAncestor(slider).Transform(new Point(0, 0));
                    double thumbW = track.Thumb != null ? track.Thumb.ActualWidth : 11;
                    x = p.X + thumbW / 2 + frac * Math.Max(0, track.ActualWidth - thumbW);
                }
                else
                {
                    x = 5.5 + frac * Math.Max(0, w - 11);
                }
                Canvas.SetLeft(tick, Math.Round(x - tick.Width / 2));
                Canvas.SetTop(tick, 0);
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double lw = label.DesiredSize.Width;
                double left = x - lw / 2;
                if (left + lw > w) left = w - lw;
                if (left < 0) left = 0;
                Canvas.SetLeft(label, left);
                Canvas.SetTop(label, 5);
            }
            catch { }
        }
    }
}
