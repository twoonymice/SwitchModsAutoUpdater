// v2.1.4: Utilities layout polish.
//  - The section filter pills (the bottom line of the old Utilities block, which belongs to the mod list) now sit
//    directly below the search bar, right above the mod list, and stay visible when Utilities is minimized.
//  - A compact "▲ Hide Utilities" button minimizes the Utilities section into a slim full-width "▼ Show Utilities" bar.
//    Expanded by default on first launch; the choice is remembered in ui_prefs.json (utilities_minimized).
//  - Slightly tighter Utilities buttons / row gaps give the mod list more room.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Border utilitiesShellV214;
        DockPanel utilitiesExpandedV214;
        Button hideUtilitiesBtnV214;
        Button showUtilitiesBtnV214;
        Border listControlsRowV214;
        bool utilitiesMinimizedV214;

        // v2.1.5 (Eric): primary actions come first on Row 1, then the tool groups, then Ping Switch Wi-Fi:
        // Check -> Install from File/Folder -> Install (Mod) from Link -> Browse Mods -> Switch Album / Replays
        // -> ARCropolis group -> Smash Tools -> Emulator Tools -> Ping Switch Wi-Fi. Collapsed buttons of the other page
        // keep their slots, so the visible order holds on Switch Mods and Smash Mods in Hardware Mode and Emulator Mode.
        void ReorderToolbarGroupsV214(WrapPanel bar)
        {
            if (bar == null || albumBtnV211 == null) return;
            var groups = new FrameworkElement[] { arcGroupPanelV189, smashToolsPanelV190, emuToolsPanelV200 };
            int at = bar.Children.IndexOf(albumBtnV211) + 1;
            foreach (FrameworkElement g in groups)
            {
                if (g == null || !bar.Children.Contains(g)) continue;
                bar.Children.Remove(g);
                at = bar.Children.IndexOf(albumBtnV211) + 1;
                // keep groups in order: insert after the album button and after any group already placed
                foreach (FrameworkElement prev in groups)
                {
                    if (prev == g) break;
                    if (prev != null && bar.Children.Contains(prev) && bar.Children.IndexOf(prev) + 1 > at) at = bar.Children.IndexOf(prev) + 1;
                }
                if (at > bar.Children.Count) at = bar.Children.Count;
                bar.Children.Insert(at, g);
            }
            KeepVerifyFilesLastV2232();   // v2.2.32
        }

        Button MakeUtilitiesToggleV214(string text, string tip)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(10, 1, 10, 1), Margin = new Thickness(0),
                Foreground = Muted, Background = FrozenBrush(235, 0x12, 0x15, 0x1C), BorderThickness = new Thickness(0),   // v2.1.10 (Eric): darker gray backing for contrast over the Smash Ball
                Cursor = System.Windows.Input.Cursors.Hand, FontSize = 11.5, FontWeight = FontWeights.SemiBold,
                ToolTip = tip, Focusable = false
            };
            b.Resources.Add(typeof(Border), buttonCornerStyleV189);
            return b;
        }

        FrameworkElement BuildUtilitiesShellV214(WrapPanel bar)
        {
            hideUtilitiesBtnV214 = MakeUtilitiesToggleV214("▲ Hide Utilities", "Minimize the Utilities section to give the mod list more room. The section filter pills stay below the search bar.");
            hideUtilitiesBtnV214.Tag = "HideUtilitiesV214";
            hideUtilitiesBtnV214.VerticalAlignment = VerticalAlignment.Top;
            hideUtilitiesBtnV214.Margin = new Thickness(6, 0, 0, 0);
            hideUtilitiesBtnV214.Click += delegate(object s, RoutedEventArgs e) { SetUtilitiesMinimizedV214(true, true); };

            utilitiesExpandedV214 = new DockPanel { LastChildFill = true, Tag = "UtilitiesExpandedV214" };
            DockPanel.SetDock(hideUtilitiesBtnV214, Dock.Right);
            utilitiesExpandedV214.Children.Add(hideUtilitiesBtnV214);
            utilitiesExpandedV214.Children.Add(bar);

            showUtilitiesBtnV214 = MakeUtilitiesToggleV214("▼ Show Utilities", "Show the Utilities section again.");
            showUtilitiesBtnV214.Tag = "ShowUtilitiesV214";
            showUtilitiesBtnV214.HorizontalAlignment = HorizontalAlignment.Stretch;
            // v2.1.10 (Eric): the full-width collapsed bar stays transparent; a dark-gray rounded pill sits directly behind the "Show Utilities" label.
            showUtilitiesBtnV214.Background = Brushes.Transparent;
            showUtilitiesBtnV214.Content = new Border
            {
                Tag = "ShowUtilitiesPillV2110", Background = FrozenBrush(235, 0x12, 0x15, 0x1C), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 1, 10, 1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "▼ Show Utilities", Foreground = Fg, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }
            };
            showUtilitiesBtnV214.HorizontalContentAlignment = HorizontalAlignment.Center;
            showUtilitiesBtnV214.Height = 20;
            showUtilitiesBtnV214.Margin = new Thickness(0, 0, 0, 3);
            showUtilitiesBtnV214.Click += delegate(object s, RoutedEventArgs e) { SetUtilitiesMinimizedV214(false, true); };

            var stack = new StackPanel();
            stack.Children.Add(utilitiesExpandedV214);
            stack.Children.Add(showUtilitiesBtnV214);
            utilitiesShellV214 = new Border { Child = stack, Tag = "UtilitiesShellV214" };
            DockPanel.SetDock(utilitiesShellV214, Dock.Top);

            bool saved = false;
            try { saved = UiPrefsV166.UtilitiesMinimizedV214; } catch { }
            SetUtilitiesMinimizedV214(saved, false);
            return utilitiesShellV214;
        }

        FrameworkElement BuildListControlsRowV214()
        {
            var dp = new DockPanel { LastChildFill = true };
            var label = new TextBlock
            {
                Text = "Sections:", Foreground = Muted, FontSize = 12, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0)
            };
            DockPanel.SetDock(label, Dock.Left);
            dp.Children.Add(label);
            dp.Children.Add(filterBar);
            listControlsRowV214 = new Border
            {
                Background = SearchBarBgV1799, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 2, 4, 2),
                Margin = new Thickness(0, 1, 0, 3), Child = dp, Tag = "ListControlsRowV214"
            };
            DockPanel.SetDock(listControlsRowV214, Dock.Top);
            return listControlsRowV214;
        }

        void SetUtilitiesMinimizedV214(bool minimized, bool save)
        {
            utilitiesMinimizedV214 = minimized;
            if (utilitiesExpandedV214 != null) utilitiesExpandedV214.Visibility = minimized ? Visibility.Collapsed : Visibility.Visible;
            if (showUtilitiesBtnV214 != null) showUtilitiesBtnV214.Visibility = minimized ? Visibility.Visible : Visibility.Collapsed;
            if (save)
            {
                try { UiPrefsV166.UtilitiesMinimizedV214 = minimized; } catch { }
            }
        }

        public Button PingSwitchButtonForTestV214 { get { return pingSwitchBtnV200; } }
        public Border UtilitiesShellForTestV214 { get { return utilitiesShellV214; } }
        public FrameworkElement UtilitiesExpandedForTestV214 { get { return utilitiesExpandedV214; } }
        public Button HideUtilitiesButtonForTestV214 { get { return hideUtilitiesBtnV214; } }
        public Button ShowUtilitiesButtonForTestV214 { get { return showUtilitiesBtnV214; } }
        public Border ListControlsRowForTestV214 { get { return listControlsRowV214; } }
        public WrapPanel FilterBarForTestV214 { get { return filterBar; } }
        public bool UtilitiesMinimizedForTestV214 { get { return utilitiesMinimizedV214; } }
        public void SetUtilitiesMinimizedForTestV214(bool minimized, bool save) { SetUtilitiesMinimizedV214(minimized, save); }
    }
}
