// v1.4.28: compact "Support Me" (Ko-fi) button placed in the top-right corner of the top header section on both pages.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string SupportMeUrlV1428 = "https://ko-fi.com/twoonymice";
        Button supportMeBtnV1428;

        public Button SupportMeButtonForTestV1428 { get { return supportMeBtnV1428; } }

        Button BuildSupportMeButtonV1428()
        {
            var normalBg = new SolidColorBrush(Color.FromArgb(0xD8, 0x3D, 0x1D, 0x2B));
            var hoverBg = new SolidColorBrush(Color.FromArgb(0xEC, 0x5A, 0x24, 0x39));
            var borderBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0x72, 0x8A));
            var heartFill = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x81));
            var cupStroke = new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0xDC));

            var iconGrid = new Grid { Width = 15, Height = 14, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            // Subtle Ko-fi coffee cup outline + warm coral heart inside
            var cup = new Path
            {
                Tag = "SupportMeCupV1428",
                Data = Geometry.Parse("M1,2 L10.5,2 L10.5,8.5 C10.5,11 8.5,12.5 5.75,12.5 C3,12.5 1,11 1,8.5 Z M10.5,3.5 L12.5,3.5 C13.6,3.5 14.3,4.3 14.3,5.4 C14.3,6.5 13.6,7.3 12.5,7.3 L10.5,7.3"),
                Stroke = cupStroke,
                StrokeThickness = 1.25,
                Fill = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0x8A, 0x9B)),
                Stretch = Stretch.Uniform
            };
            var heart = new Path
            {
                Tag = "SupportMeHeartV1428",
                Data = Geometry.Parse("M5.75,9.6 C5.75,9.6 3.1,7.8 3.1,6.0 C3.1,5.0 3.8,4.3 4.6,4.3 C5.15,4.3 5.55,4.6 5.75,5.0 C5.95,4.6 6.35,4.3 6.9,4.3 C7.7,4.3 8.4,5.0 8.4,6.0 C8.4,7.8 5.75,9.6 5.75,9.6 Z"),
                Fill = heartFill,
                Stretch = Stretch.None
            };
            iconGrid.Children.Add(cup);
            iconGrid.Children.Add(heart);

            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(iconGrid);
            sp.Children.Add(new TextBlock
            {
                Text = "Support Me",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xF1, 0xF3)),
                VerticalAlignment = VerticalAlignment.Center
            });

            var b = new Button
            {
                Tag = "SupportMeV1428",
                Content = sp,
                Background = normalBg,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 3, 10, 3),
                Margin = new Thickness(10, 0, 0, 0),
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                ToolTip = "Support the creator on Ko-fi (" + SupportMeUrlV1428 + ")"
            };
            b.Template = MakeRoundedButtonTemplateV1428(6);
            b.MouseEnter += (s, e) => { if (b.IsEnabled) b.Background = hoverBg; };
            b.MouseLeave += (s, e) => { if (b.IsEnabled) b.Background = normalBg; };
            b.Click += (s, e) => OnSupportMeClickV1428();
            supportMeBtnV1428 = b;
            return b;
        }

        static ControlTemplate MakeRoundedButtonTemplateV1428(double radius)
        {
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            return tpl;
        }

        public void OnSupportMeClickV1428()
        {
            if (BrowserLinks.Open(SupportMeUrlV1428))
                AppendLog("Opened Support Me page (" + SupportMeUrlV1428 + ") in the browser.");
            else
                AppendLog("Could not open " + SupportMeUrlV1428 + " in the browser.");
        }
    }
}
