// v2.1.15 (Eric): color-matched Conflicts (N) and Details buttons on Stage Mod Manager and Sounds Mod Manager
// (Music + Sound Effects tabs), Gallery view and Details view, in Hardware Mode and Emulator Mode.
// - Conflicts (N): same amber styling as the main mod list (bg #3A2A14, border #92400E, fg #FBBF24, corner 8), shown only
//   when the mod has active ARCropolis file conflicts, with the same ModConflictDetector count (root-level .ini files ignored
//   since 2.1.14). Click opens the ARCropolis Mod Conflict Detector focused on that mod.
// - Details: same blue styling as the main mod list Details button (bg #1B2A4A, border #3B5BDB, fg #CFE0FF, hover bg #253B66 /
//   border #6E9BFF, corner 7). Click opens the same Mod Details view for that mod.
// - Clicking either button never triggers the card click / thumbnail preview.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class ManagerConflictCountsV2115
    {
        static readonly object gate = new object();
        static readonly Dictionary<string, Dictionary<string, int>> cache = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        public static Func<string, ConflictScanResult> ScanHookForTest;

        public static void Clear() { lock (gate) cache.Clear(); }

        static Dictionary<string, int> CountsFor(string root)
        {
            string key = root ?? "";
            lock (gate) { Dictionary<string, int> hit; if (cache.TryGetValue(key, out hit)) return hit; }
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                ConflictScanResult res = null;
                if (ScanHookForTest != null) res = ScanHookForTest(key);
                else if (key.Length > 0) res = ModConflictDetector.ScanEnabledMods(new LocalSdFs(key), false, null, CancellationToken.None);
                if (res != null && res.ByMod != null)
                    foreach (var kv in res.ByMod)
                        if (kv.Value != null && kv.Value.ConflictingMods != null) map[kv.Key] = kv.Value.ConflictingMods.Count;
            }
            catch { }
            lock (gate) cache[key] = map;
            return map;
        }

        // Same rule as the main mod list: only effectively enabled mods show a conflict count.
        public static int CountFor(string root, string modFolder, bool enabled)
        {
            if (!enabled || string.IsNullOrEmpty(modFolder)) return 0;
            int n;
            return CountsFor(root).TryGetValue(modFolder, out n) ? n : 0;
        }
    }

    public sealed partial class ToolRevampHostV216
    {
        public int ConflictOpensForTestV2115, DetailsOpensForTestV2115;
        public string LastConflictFocusForTestV2115 = "", LastDetailsModForTestV2115 = "";

        static Brush FrozenHexV2115(string hex)
        {
            var b = (Brush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        static Button PillButtonV2115(string text, string tag, string bg, string border, string fg, double radius, string hoverBg, string hoverBorder)
        {
            var b = new Button
            {
                Content = text, Tag = tag, Padding = new Thickness(7, 1, 7, 1), FontSize = 11, FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand, Focusable = false, BorderThickness = new Thickness(1),
                Background = FrozenHexV2115(bg), BorderBrush = FrozenHexV2115(border), Foreground = FrozenHexV2115(fg),
                Margin = new Thickness(0, 3, 5, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
            };
            var st = new Style(typeof(Button));
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            if (hoverBg != null)
            {
                var hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hov.Setters.Add(new Setter(Border.BackgroundProperty, FrozenHexV2115(hoverBg), "bd"));
                hov.Setters.Add(new Setter(Border.BorderBrushProperty, FrozenHexV2115(hoverBorder), "bd"));
                tpl.Triggers.Add(hov);
            }
            st.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            b.Style = st;
            // Keep card / row / thumbnail handlers from seeing the click.
            b.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseDoubleClick += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            return b;
        }

        public Button MakeConflictsButtonV2115(ListBoxItem li, int count)
        {
            var b = PillButtonV2115("Conflicts (" + count + ")", "ManagerConflictV2115", "#3A2A14", "#92400E", "#FBBF24", 8, null, null);
            MainListButtonStyleV2118.Apply(b, "conflict");   // v2.1.18: exact main-list button style
            string mod = ModNameOfV217(li);
            b.ToolTip = "Conflicts with " + count + " other enabled mod" + (count == 1 ? "" : "s") + ". Click to inspect.";
            var item = li;
            b.Click += delegate
            {
                try
                {
                    list.SelectedItem = item;
                    ConflictOpensForTestV2115++;
                    LastConflictFocusForTestV2115 = mod;
                    if (Bridge != null && Bridge.OpenConflicts != null) Bridge.OpenConflicts(mod);
                }
                catch (Exception ex) { status.Text = "Could not open the conflict detector: " + ex.Message; }
            };
            return b;
        }

        public Button MakeDetailsButtonV2115(ListBoxItem li)
        {
            var b = PillButtonV2115("Details", "ManagerDetailsV2115", "#1B2A4A", "#3B5BDB", "#CFE0FF", 7, "#253B66", "#6E9BFF");
            MainListButtonStyleV2118.Apply(b, "details");   // v2.1.18: exact main-list button style
            b.ToolTip = "View ARCropolis metadata, description, and mod sounds";
            var item = li;
            b.Click += delegate
            {
                try
                {
                    list.SelectedItem = item;
                    DetailsOpensForTestV2115++;
                    LastDetailsModForTestV2115 = ModNameOfV217(item);
                    var row = RowOfV217(item);
                    if (row != null && Bridge != null && Bridge.OpenDetails != null) Bridge.OpenDetails(row, win);
                }
                catch (Exception ex) { status.Text = "Could not open Details: " + ex.Message; }
            };
            return b;
        }

        int ConflictCountOfV2115(ListBoxItem li)
        {
            try
            {
                string root = Bridge != null ? Bridge.Root : "";
                return ManagerConflictCountsV2115.CountFor(root, ModNameOfV217(li), EnabledOfV217(li));
            }
            catch { return 0; }
        }

        WrapPanel MakeManagerButtonsV2115(ListBoxItem li)
        {
            var panel = new WrapPanel { Tag = "ManagerButtonsV2115", Margin = new Thickness(0, 1, 0, 0) };
            int n = ConflictCountOfV2115(li);
            if (n > 0) panel.Children.Add(MakeConflictsButtonV2115(li, n));
            panel.Children.Add(MakeDetailsButtonV2115(li));
            // v2.1.18: existing Link Source action on Sounds Manager cards / rows.
            var link = new Button { Content = "Link Source", Tag = "ManagerLinkSourceV2118", Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 3, 5, 0), Focusable = false };
            MainListButtonStyleV2118.Apply(link, "link");
            link.ToolTip = "Link or change this mod's source (GameBanana or GitHub). A linked source is used first for thumbnails, the full-res viewer and update checks.";
            var itemL = li;
            link.Click += delegate
            {
                try
                {
                    list.SelectedItem = itemL;
                    var row = RowOfV217(itemL);
                    if (row != null && Bridge != null && Bridge.LinkSource != null) Bridge.LinkSource(row);
                }
                catch (Exception ex) { status.Text = "Could not open Link Source: " + ex.Message; }
            };
            link.PreviewMouseLeftButtonDown += delegate(object s2, System.Windows.Input.MouseButtonEventArgs e2) { e2.Handled = true; };
            link.PreviewMouseLeftButtonUp += delegate(object s2, System.Windows.Input.MouseButtonEventArgs e2) { e2.Handled = true; link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            panel.Children.Add(link);
            if (OpenSoundsV2120 != null) panel.Children.Add(MakeSoundsButtonV2120(li));
            return panel;
        }

        // Gallery card: buttons under the state pill.
        internal void AddGalleryButtonsV2115(Border card, ListBoxItem li)
        {
            var sp = card != null ? card.Child as StackPanel : null;
            if (sp == null || li == null) return;
            if (sp.Children.OfType<WrapPanel>().Any(p => Convert.ToString(p.Tag) == "ManagerButtonsV2115")) return;
            // v2.1.18: dedicated row directly under the thumbnail so Conflicts (N) is never clipped.
            var btnsV2118 = MakeManagerButtonsV2115(li);
            int imgIdx = -1;
            for (int i = 0; i < sp.Children.Count; i++)
            {
                var bd = sp.Children[i] as Border;
                if (bd != null && bd.Child is Grid) { imgIdx = i; break; }
            }
            if (imgIdx >= 0) sp.Children.Insert(imgIdx + 1, btnsV2118);
            else sp.Children.Add(btnsV2118);
        }

        // Details view row: buttons at the right, before the Enabled / Disabled pill.
        internal void AddRowButtonsV2115(ListBoxItem li)
        {
            var row = li != null ? li.Content as DockPanel : null;
            if (row == null) return;
            if (row.Children.OfType<WrapPanel>().Any(p => Convert.ToString(p.Tag) == "ManagerButtonsV2115")) return;
            var panel = MakeManagerButtonsV2115(li);
            foreach (var rb in panel.Children.OfType<Button>())
            {
                string lab = Convert.ToString(rb.Content);
                MainListButtonStyleV2118.ApplyDetailsRow(rb, MainListButtonStyleV2118.KindForLabel(lab));
            }
            panel.Margin = new Thickness(6, 0, 6, 0);
            panel.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(panel, Dock.Right);
            int idx = 0;
            for (int i = 0; i < row.Children.Count; i++)
            {
                var fe = row.Children[i] as FrameworkElement;
                if (fe != null && Convert.ToString(fe.Tag).StartsWith("StatePillV216", StringComparison.Ordinal)) { idx = i + 1; break; }
            }
            row.Children.Insert(idx, panel);
        }

        public static Button FindManagerButtonV2115(DependencyObject root, string tag)
        {
            if (root == null) return null;
            var b = root as Button;
            if (b != null && Convert.ToString(b.Tag) == tag) return b;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                var f = FindManagerButtonV2115(child as DependencyObject, tag);
                if (f != null) return f;
            }
            var cc = root as ContentControl;
            if (cc != null && cc.Content is DependencyObject)
            {
                var f = FindManagerButtonV2115((DependencyObject)cc.Content, tag);
                if (f != null) return f;
            }
            return null;
        }

    }
}
