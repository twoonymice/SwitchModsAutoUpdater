// v1.4.29: larger versions of the page-switcher vector icons placed directly to the left of the
// top-left page title: the flat white Smash cross-circle logo on the Smash Mods page and the
// handheld icon on the Switch Mods page.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const double TitleIconSizeV1429 = 28;
        Grid titleIconHostV1429;

        public Grid TitleIconHostForTestV1429 { get { return titleIconHostV1429; } }
        public TextBlock TitleTextForTestV1429 { get { return titleText; } }

        FrameworkElement BuildTitleIconV1429(bool smash)
        {
            titleIconHostV1429 = new Grid
            {
                Tag = "TitleIconHostV1429",
                Width = TitleIconSizeV1429,
                Height = TitleIconSizeV1429,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            UpdateTitleIconV1429(smash);
            return titleIconHostV1429;
        }

        void UpdateTitleIconV1429(bool smash)
        {
            if (titleIconHostV1429 == null) return;
            FrameworkElement icon = smash ? MakeImpactSparkIcon(TitleIconSizeV1429) : MakeHandheldIcon(TitleIconSizeV1429);
            icon.Tag = smash ? "TitleIconSmashV1429" : "TitleIconSwitchV1429";
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            titleIconHostV1429.Children.Clear();
            titleIconHostV1429.Children.Add(icon);
            titleIconHostV1429.ToolTip = smash ? "Smash Mods Auto-Updater" : "Switch Mods Auto-Updater";
        }
    }
}
