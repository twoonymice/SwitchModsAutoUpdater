// v2.2.1 (Eric): notice at the top of the Push Updates dialog (Switch, Smash and Emulator Mode) when
// installed mods have no linked source, with a "Link sources..." button that opens the 2.2.0 Link Sources dialog.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class PushUnlinkedNoticeV221
    {
        public static int CountUnlinked(IEnumerable<ComponentRow> rows)
        {
            return (rows ?? new List<ComponentRow>()).Where(r => r != null).Distinct().Count(CategoryBulkLinkV1420.IsUnlinked);
        }

        public static string Text(int n)
        {
            if (n <= 0) return "All mods linked";
            return n + (n == 1 ? " mod has" : " mods have") + " no linked source and won't be checked for updates.";
        }
    }

    public partial class PushDialog
    {
        internal Border UnlinkedNoticeV221;
        internal TextBlock UnlinkedNoticeTextV221;
        internal Button UnlinkedLinkButtonV221;

        internal void AddUnlinkedNoticeV221(StackPanel head)
        {
            var owner = ownerV162;
            if (owner == null || head == null) return;
            var dp = new DockPanel();
            UnlinkedLinkButtonV221 = new Button { Content = "Link sources...", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Tag = "PushLinkSourcesV221" };
            MainListButtonStyleV2118.Apply(UnlinkedLinkButtonV221, "default");
            UnlinkedLinkButtonV221.ToolTip = "Open Link Sources for all mods on this page.";
            UnlinkedLinkButtonV221.Click += delegate
            {
                try
                {
                    string scope = owner.ActivePageIsSmashForTestV221 ? BulkScopePickerV2200.SmashScope : BulkScopePickerV2200.SwitchScope;
                    var dlg = owner.OpenBulkScopeV2200(scope, false);
                    dlg.Closed += (s, e) => RefreshUnlinkedNoticeV221();
                    owner.ShowModelessV1736(dlg);
                }
                catch (Exception ex) { if (appLog != null) appLog("Could not open Link Sources: " + ex.Message); }
            };
            DockPanel.SetDock(UnlinkedLinkButtonV221, Dock.Right);
            dp.Children.Add(UnlinkedLinkButtonV221);
            UnlinkedNoticeTextV221 = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
            dp.Children.Add(UnlinkedNoticeTextV221);
            UnlinkedNoticeV221 = new Border { Child = dp, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 0, 8), Tag = "PushUnlinkedNoticeV221" };
            head.Children.Insert(0, UnlinkedNoticeV221);
            RefreshUnlinkedNoticeV221();
        }

        internal void RefreshUnlinkedNoticeV221()
        {
            try
            {
                var owner = ownerV162;
                if (owner == null || UnlinkedNoticeV221 == null) return;
                bool smash = owner.ActivePageIsSmashForTestV221;
                int n = PushUnlinkedNoticeV221.CountUnlinked(owner.BulkRowsV2200(null, smash ? BulkScopePickerV2200.SmashScope : BulkScopePickerV2200.SwitchScope));
                UnlinkedNoticeTextV221.Text = PushUnlinkedNoticeV221.Text(n);
                if (n > 0)
                {
                    UnlinkedNoticeTextV221.Foreground = Amber;
                    UnlinkedNoticeV221.Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x2E, 0x16));
                    UnlinkedNoticeV221.BorderBrush = Amber;
                    UnlinkedNoticeV221.BorderThickness = new Thickness(1);
                    UnlinkedLinkButtonV221.Visibility = Visibility.Visible;
                }
                else
                {
                    UnlinkedNoticeTextV221.Foreground = Muted;
                    UnlinkedNoticeV221.Background = Brushes.Transparent;
                    UnlinkedNoticeV221.BorderThickness = new Thickness(0);
                    UnlinkedLinkButtonV221.Visibility = Visibility.Collapsed;
                }
            }
            catch { }
        }
    }
}

namespace SwitchAutoUpdater { public partial class MainWindow { internal bool ActivePageIsSmashForTestV221 { get { return activePage == AppPage.Smash; } } }
}
