// v1.4.33: "GitHub: MoonyTwice" badge in the top-right header, directly between the Support Me (Ko-fi) button and the
// "Discord: MoonySB" badge (Smash + Switch pages). Per Eric's updated spec the GitHub badge uses a clean flat white GitHub
// (Octocat mark) vector icon drawn as a WPF Path - NOT the profile-picture GIF. The hover-animated MoonySB GIF avatar stays on
// the Discord badge below. Clicking the GitHub badge opens https://github.com/twoonymice in the default browser.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string GitHubBadgeTextV1433 = "GitHub: MoonyTwice";
        public const string GitHubProfileUrlV1433 = "https://github.com/twoonymice";
        public const double GitHubIconSizeV1433 = 22;

        // GitHub mark (Octocat silhouette), 16x16 viewbox.
        public const string GitHubOctocatGeometryV1433 =
            "M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82.64-.18 1.32-.27 2-.27.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.94.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.013 8.013 0 0016 8c0-4.42-3.58-8-8-8z";

        Border githubBadgeV1433;
        Path githubIconV1433;
        TextBlock githubLabelV1433;
        int githubOpenCountV1433;
        string githubLastOpenResultV1433 = "";

        public Border GitHubBadgeForTestV1433 { get { return githubBadgeV1433; } }
        public Path GitHubIconForTestV1433 { get { return githubIconV1433; } }
        public TextBlock GitHubLabelForTestV1433 { get { return githubLabelV1433; } }
        public int GitHubOpenCountForTestV1433 { get { return githubOpenCountV1433; } }

        Border BuildGitHubBadgeV1433()
        {
            double sz = GitHubIconSizeV1433;
            var geo = Geometry.Parse(GitHubOctocatGeometryV1433);
            geo.Freeze();
            var icon = new Path
            {
                Data = geo,
                Fill = Brushes.White,
                Stretch = Stretch.Uniform,
                Width = sz, Height = sz,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(3, 3, 3, 3),
                Tag = "GitHubOctocatV1433"
            };
            githubIconV1433 = icon;

            var label = new TextBlock
            {
                Text = GitHubBadgeTextV1433,
                Tag = "GitHubLabelV1433",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xEE, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            githubLabelV1433 = label;

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(icon);
            row.Children.Add(label);

            var normalBg = new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00));
            var hoverBg = new SolidColorBrush(Color.FromArgb(0x66, 0x3A, 0x46, 0x7A));
            var badge = new Border
            {
                Tag = "GitHubBadgeV1433",
                Child = row,
                Background = normalBg,
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(3, 2, 8, 2),
                Margin = new Thickness(10, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                Cursor = Cursors.Hand,
                ToolTip = "Open github.com/twoonymice"
            };
            badge.MouseEnter += (s, e) => { badge.Background = hoverBg; };
            badge.MouseLeave += (s, e) => { badge.Background = normalBg; };
            badge.MouseLeftButtonUp += (s, e) => { OpenGitHubProfileV1433(); e.Handled = true; };
            githubBadgeV1433 = badge;
            return badge;
        }

        public bool OpenGitHubProfileV1433()
        {
            githubOpenCountV1433++;
            bool ok = BrowserLinks.Open(GitHubProfileUrlV1433);
            githubLastOpenResultV1433 = ok ? "ok" : "failed";
            if (!isTestMode)
                AppendLog(ok ? "Opened GitHub profile (" + GitHubProfileUrlV1433 + ") in the browser." : "Could not open " + GitHubProfileUrlV1433 + " in the browser.");
            return ok;
        }
    }
}
