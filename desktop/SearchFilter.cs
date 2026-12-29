// v1.3.12: in-memory search / status filter bar above the table + Compact Mode toggle.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class RowSearch
    {
        public const string All = "All";
        public const string Updates = "Updates available";
        public const string Unmatched = "Unmatched / Unknown";
        public const string UpToDate = "Installed / Up to date";
        public const string Disabled = "Disabled";   // v1.4.12
        public const string Linked = "Linked sources";   // v2.2.0
        public const string Unlinked = "Unlinked sources";
        public static readonly string[] StatusFilters = { All, Updates, Unmatched, UpToDate, Disabled, Linked, Unlinked };

        // v2.2.0: a row has a source when it is linked on GameBanana, or (homebrew / plugins) has a known repo or custom source.
        public static bool HasSource(ComponentRow r)
        {
            if (r == null || r.ShowLinkSource) return false;
            if (r.IsCosmeticMod) return true;
            return r.SourceLinked && (!string.IsNullOrEmpty(r.Repo) || r.SourceOverridden || r.ShowBrowserLink);
        }

        public static string[] Terms(string query)
        {
            return (query ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.ToLowerInvariant()).ToArray();
        }

        public static string Haystack(ComponentRow r)
        {
            var sb = new StringBuilder();
            foreach (var s in new[] { r.Component, r.Installed, r.Latest, r.Status, r.Compat, r.Section, r.Category, r.ModFolder, r.SwitchPath, r.GameBananaId })
                if (!string.IsNullOrEmpty(s)) sb.Append(s).Append('\n');
            return sb.ToString().ToLowerInvariant();
        }

        public static bool IsUpdate(ComponentRow r)
        {
            return r.StatusKind == "update" || (r.Status ?? "").StartsWith("Update available", StringComparison.OrdinalIgnoreCase)
                || (r.Status ?? "").StartsWith("Bundle update available", StringComparison.OrdinalIgnoreCase);   // v1.4.8
        }

        public static bool IsUnmatched(ComponentRow r)
        {
            return r.HasLikelyCandidates || r.IsUnlinkedCosmetic || (r.Latest ?? "").TrimStart().StartsWith("Unknown", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsUpToDate(ComponentRow r)
        {
            if (IsDisabledStatus(r)) return false;   // v1.4.12
            if (IsUpdate(r) || r.StatusKind == "checking" || r.StatusKind == "error") return false;
            string st = r.Status ?? "";
            return r.StatusKind == "ok" || r.StatusKind == "bundled" || st.StartsWith("Installed", StringComparison.OrdinalIgnoreCase) || st.IndexOf("Up to date", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsDisabledStatus(ComponentRow r)
        {
            return r != null && (r.IsDisabled || r.StatusKind == "disabled" || (r.Status ?? "").Trim().Equals("Disabled", StringComparison.OrdinalIgnoreCase));
        }

        public static bool MatchesStatus(ComponentRow r, string status)
        {
            if (status == Disabled) return IsDisabledStatus(r);
            if (string.IsNullOrEmpty(status) || status == All) return true;
            if (status == Updates) return IsUpdate(r);
            if (status == Unmatched) return IsUnmatched(r);
            if (status == UpToDate) return IsUpToDate(r);
            if (status == Linked) return HasSource(r);
            if (status == Unlinked) return !HasSource(r);
            return true;
        }

        public static bool Matches(ComponentRow r, string query, string status)
        {
            if (r == null) return false;
            if (!MatchesStatus(r, status)) return false;
            var terms = Terms(query);
            if (terms.Length == 0) return true;
            string hay = Haystack(r);
            foreach (var t in terms) if (hay.IndexOf(t, StringComparison.Ordinal) < 0) return false;
            return true;
        }
    }

    public partial class MainWindow
    {
        Border searchBar;
        TextBox searchBox;
        TextBlock searchPlaceholder, filterCountText;
        Border searchClear;   // v2.1.10: hosts a centered vector X
        ComboBox statusFilterBox;
        Border compactToggle;
        TextBlock compactToggleText;
        Border detailsToggleV1797;
        TextBlock detailsToggleTextV1797;
        TextBlock listViewLabelV1799;   // v1.7.99: "List View:" before Gallery
        bool listDetailsModeV1797 = true;   // v1.7.97
        bool viewModeSwitchingV1799;   // v1.7.99: Gallery/Details exclusivity guard
        DataGridColumn updateTypeColV1797;
        DataGridColumn compatColV1797;
        string searchQuery = "";
        string statusFilter = RowSearch.All;
        bool compactMode = false;
        bool resettingSearchUi = false;

        static string CompactPrefPath { get { return Path.Combine(Program.BaseDir, "ui_prefs.json"); } }

        static bool LoadCompactPref()
        {
            // v1.7.111: read through UiPrefs (same ui_prefs.json) so
            // the remembered Compact toggle restores consistently.
            try { return UiPrefsV166.CompactRowDensity; }
            catch { return false; }
        }

        // v1.7.111: persist BOTH List View keys on every toggle so
        // the last used view - Gallery, Details, or neither (plain
        // list) - is remembered exactly across launches. The inner
        // exclusivity call writes an intermediate state; the outer
        // call writes the final one.
        void PersistListViewV17111()
        {
            try
            {
                UiPrefsV166.GalleryViewV1780 = galleryModeV1780;
                UiPrefsV166.ListDetailsV1797 = listDetailsModeV1797;
            }
            catch { }
        }

        static void SaveCompactPref(bool on)
        {
            // v1.7.97: upsert only compact_mode so gallery/details/auto-update
            // and ARCropolis keys in ui_prefs.json are never clobbered.
            try { UiPrefsV166.CompactRowDensity = on; }
            catch { }
        }

        // v1.7.99 (Eric): search bar + filter dropdown opacity reduced
        // by 50% - background alpha halved (GlassPanel 145->72, Panel2 /
        // combo 255->128) so the page art shows through; text stays full
        // strength for readability.
        static readonly Brush SearchBarBgV1799 = FrozenBrush2(72, 13, 18, 28);
        static readonly Brush SearchBoxBgV1799 = FrozenBrush2(128, 0x25, 0x29, 0x33);

        Border BuildSearchBar()
        {
            var dp = new DockPanel { LastChildFill = true };

            // Right side: counter + compact toggle
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            filterCountText = new TextBlock { Text = "", Foreground = Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
            right.Children.Add(filterCountText);
            compactToggleText = new TextBlock { Text = "Compact", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center };
            compactToggle = new Border
            {
                Child = compactToggleText, CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 3, 11, 3),
                Background = Panel2, Cursor = Cursors.Hand, ToolTip = "Compact Mode: tighter rows in list view and smaller panels in gallery view, so more mods fit on screen."
            };
            compactToggle.MouseLeftButtonUp += (s, e) => SetCompactMode(!compactMode, true);
            right.Children.Add(compactToggle);
            // v1.7.99 (Eric): label before the view buttons; only one of
            // Gallery / Details can be toggled on at a time.
            listViewLabelV1799 = new TextBlock { Text = "List View:", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Tag = "ListViewLabelV1799" };
            right.Children.Add(listViewLabelV1799);
            right.Children.Add(BuildGalleryToggleV1780());   // v1.7.80: gallery view next to Compact
            right.Children.Add(BuildDetailsToggleV1797());   // v1.7.97: Details next to Gallery (regular list view)
            DockPanel.SetDock(right, Dock.Right);
            dp.Children.Add(right);

            // Status filter
            statusFilterBox = new ComboBox { Width = 226, MaxDropDownHeight = 420,   // v1.4.19: fits "Online Risk: High / Offline" / "Unknown Compatibility"
                Height = 26, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Filter by status" };
            foreach (var f in RowSearch.StatusFilters) statusFilterBox.Items.Add(f);
            statusFilterBox.SelectedIndex = 0;
            StyleComboDark(statusFilterBox);
            statusFilterBox.SelectionChanged += (s, e) =>
            {
                if (resettingSearchUi) return;
                statusFilter = statusFilterBox.SelectedItem as string ?? RowSearch.All;
                ApplyRowFilter();
            };
            DockPanel.SetDock(statusFilterBox, Dock.Right);
            dp.Children.Add(statusFilterBox);

            // Search box with placeholder + clear button
            var g = new Grid();
            searchBox = new TextBox
            {
                Height = 26, Background = SearchBoxBgV1799, Foreground = Fg, CaretBrush = Fg, BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x40, 0x50)),
                BorderThickness = new Thickness(1), Padding = new Thickness(8, 2, 24, 2), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            searchPlaceholder = new TextBlock { Text = "Search mods, status, compatibility…", Foreground = Muted, FontSize = 12.5, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            // v2.1.10 (Eric): the Segoe UI "×" glyph sits low in its line box, so draw a crisp vector X centered in the search box.
            var clearX = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0,0 L 8,8 M 8,0 L 0,8"), Stroke = Muted, StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Width = 9, Height = 9, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false, SnapsToDevicePixels = true
            };
            searchClear = new Border
            {
                Width = 20, Height = 22, Background = Brushes.Transparent, Margin = new Thickness(0, 0, 3, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand, Visibility = Visibility.Collapsed, ToolTip = "Clear search (Esc)", Child = clearX, Tag = "SearchClearV2110"
            };
            searchClear.MouseLeftButtonUp += (s, e) => { ClearSearchText(); searchBox.Focus(); };
            searchBox.TextChanged += (s, e) =>
            {
                searchPlaceholder.Visibility = searchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                searchClear.Visibility = searchBox.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                if (resettingSearchUi) return;
                searchQuery = searchBox.Text;
                ApplyRowFilter();
            };
            searchBox.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && searchBox.Text.Length > 0) { ClearSearchText(); e.Handled = true; } };
            g.Children.Add(searchBox);
            g.Children.Add(searchPlaceholder);
            g.Children.Add(searchClear);
            dp.Children.Add(g);

            searchBar = new Border { Background = SearchBarBgV1799, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 2), Child = dp };
            return searchBar;
        }

        // v1.4.7: fully dark ComboBox template (closed box + dropdown popup) and dark ComboBoxItem containers,
        // so the dropdown never shows light text on the default white popup background.
        static readonly Brush ComboBg = FrozenBrush2(0x80, 0x1C, 0x22, 0x30);   // v1.7.99: filter dropdown opacity -50%
        static readonly Brush ComboFg = FrozenBrush2(0xFF, 0xE8, 0xEE, 0xF8);
        static readonly Brush ComboHover = FrozenBrush2(0x80, 0x2B, 0x3A, 0x55);   // v1.7.99
        static readonly Brush ComboBorder = FrozenBrush2(0x80, 0x3A, 0x45, 0x5C);   // v1.7.99
        static Brush FrozenBrush2(byte a, byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromArgb(a, r, g, b)); br.Freeze(); return br; }

        internal static void StyleComboDark(ComboBox cb)
        {
            cb.Background = ComboBg;
            cb.Foreground = ComboFg;
            cb.BorderBrush = ComboBorder;
            var item = new Style(typeof(ComboBoxItem));
            item.Setters.Add(new Setter(Control.BackgroundProperty, ComboBg));
            item.Setters.Add(new Setter(Control.ForegroundProperty, ComboFg));
            item.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 3, 8, 3)));
            item.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            var tpl = new ControlTemplate(typeof(ComboBoxItem));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "Bd";
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var hi = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            hi.Setters.Add(new Setter(Control.BackgroundProperty, ComboHover));
            hi.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            item.Triggers.Add(hi);
            var sel = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            sel.Setters.Add(new Setter(Control.BackgroundProperty, ComboHover));
            item.Triggers.Add(sel);
            item.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            cb.ItemContainerStyle = item;

            var cs = new Style(typeof(ComboBox));
            var ct = new ControlTemplate(typeof(ComboBox));
            var grid = new FrameworkElementFactory(typeof(Grid));
            var toggle = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.ToggleButton));
            toggle.SetValue(System.Windows.Controls.Primitives.ToggleButton.FocusableProperty, false);
            toggle.SetValue(System.Windows.Controls.Primitives.ToggleButton.ClickModeProperty, ClickMode.Press);
            toggle.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding("IsDropDownOpen") { Mode = BindingMode.TwoWay, RelativeSource = RelativeSource.TemplatedParent });
            var tt = new ControlTemplate(typeof(System.Windows.Controls.Primitives.ToggleButton));
            var tb = new FrameworkElementFactory(typeof(Border));
            tb.SetValue(Border.BackgroundProperty, ComboBg);
            tb.SetValue(Border.BorderBrushProperty, ComboBorder);
            tb.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            tb.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            var arrow = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            arrow.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M0,0 L8,0 L4,5 Z"));
            arrow.SetValue(System.Windows.Shapes.Path.FillProperty, ComboFg);
            arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            tb.AppendChild(arrow);
            tt.VisualTree = tb;
            toggle.SetValue(Control.TemplateProperty, tt);
            grid.AppendChild(toggle);
            var sel2 = new FrameworkElementFactory(typeof(ContentPresenter));
            sel2.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemProperty));
            sel2.SetValue(ContentPresenter.ContentTemplateProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemTemplateProperty));
            sel2.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 22, 0));
            sel2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            sel2.SetValue(UIElement.IsHitTestVisibleProperty, false);
            sel2.SetValue(TextBlock.ForegroundProperty, ComboFg);
            grid.AppendChild(sel2);
            var popup = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(System.Windows.Controls.Primitives.Popup.PlacementProperty, System.Windows.Controls.Primitives.PlacementMode.Bottom);
            popup.SetValue(System.Windows.Controls.Primitives.Popup.AllowsTransparencyProperty, true);
            popup.SetBinding(System.Windows.Controls.Primitives.Popup.IsOpenProperty, new Binding("IsDropDownOpen") { RelativeSource = RelativeSource.TemplatedParent });
            var pbd = new FrameworkElementFactory(typeof(Border));
            pbd.SetValue(Border.BackgroundProperty, ComboBg);
            pbd.SetValue(Border.BorderBrushProperty, ComboBorder);
            pbd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            pbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            pbd.SetBinding(FrameworkElement.MinWidthProperty, new Binding("ActualWidth") { RelativeSource = RelativeSource.TemplatedParent });
            var sv = new FrameworkElementFactory(typeof(ScrollViewer));
            sv.SetValue(ScrollViewer.BackgroundProperty, Brushes.Transparent);
            var ip = new FrameworkElementFactory(typeof(ItemsPresenter));
            sv.AppendChild(ip);
            pbd.AppendChild(sv);
            popup.AppendChild(pbd);
            grid.AppendChild(popup);
            ct.VisualTree = grid;
            cs.Setters.Add(new Setter(Control.TemplateProperty, ct));
            cs.Setters.Add(new Setter(Control.ForegroundProperty, ComboFg));
            cb.Style = cs;
            cb.Foreground = ComboFg;
            TextBlock.SetForeground(cb, ComboFg);
        }

        void ClearSearchText()
        {
            if (searchBox != null && searchBox.Text.Length > 0) searchBox.Text = "";
            else { searchQuery = ""; ApplyRowFilter(); }
        }

        bool FilterActive { get { return RowSearch.Terms(searchQuery).Length > 0 || (statusFilter != RowSearch.All && !string.IsNullOrEmpty(statusFilter)); } }

        bool RowPassesFilter(object o)
        {
            var r = o as ComponentRow;
            if (r == null) return true;
            if (sectionFilter != "All" && r.Section != sectionFilter) return false;
            return RowFiltersV1419.Matches(r, searchQuery, statusFilter);   // v1.4.19: also handles compatibility / online risk / Wi-Fi / conflicts filters
        }

        // Applies the filter to whichever view is bound; never touches the underlying row lists or the network.
        void ApplyRowFilter()
        {
            var view = grid != null ? grid.ItemsSource as ICollectionView : null;
            if (view == null && liveView != null) view = liveView;
            if (view != null)
            {
                // v1.4.7: always keep the predicate installed and refresh it, so every keystroke re-filters immediately
                // (also covers grouped views and rows streamed in during progressive loading).
                try
                {
                    if (view.Filter != (Predicate<object>)RowPassesFilter) view.Filter = RowPassesFilter;
                    else view.Refresh();
                }
                catch (InvalidOperationException) { try { view.Refresh(); } catch { } }
                if (!ReferenceEquals(view, liveView) && liveView != null && ReferenceEquals(grid.ItemsSource, liveView) == false)
                {
                    // nothing: grid view handled above
                }
            }
            if (liveView != null && !ReferenceEquals(view, liveView))
            {
                try { if (liveView.Filter != (Predicate<object>)RowPassesFilter) liveView.Filter = RowPassesFilter; else liveView.Refresh(); } catch { }
            }
            UpdateFilterCount();
            RefreshGalleryV1780();   // v1.7.80: keep gallery panels in sync with filter/sort
            ReapplySortAfterFilterV1419();   // v1.4.19: keep the active column sort on rebuilt / refiltered views
        }

        void UpdateFilterCount()
        {
            if (filterCountText == null) return;
            var shownBase = allRows.Where(r => sectionFilter == "All" || r.Section == sectionFilter).ToList();
            if (!FilterActive) { filterCountText.Text = shownBase.Count + " item" + (shownBase.Count == 1 ? "" : "s"); filterCountText.Foreground = Muted; return; }
            int n = shownBase.Count(r => RowFiltersV1419.Matches(r, searchQuery, statusFilter));
            filterCountText.Text = "Showing " + n + " of " + shownBase.Count;
            filterCountText.Foreground = n == 0 ? Amber : Accent;
        }

        // Called when the page changes: reset search + status filter (Compact Mode stays).
        void ResetSearchForPageSwitch()
        {
            resettingSearchUi = true;
            try
            {
                searchQuery = "";
                statusFilter = RowSearch.All;
                if (searchBox != null) searchBox.Text = "";
                if (statusFilterBox != null) statusFilterBox.SelectedIndex = 0;
            }
            finally { resettingSearchUi = false; }
            ApplyRowFilter();
        }

        // ---------------- Details toggle (regular list view) ----------------
        Border BuildDetailsToggleV1797()
        {
            detailsToggleTextV1797 = new TextBlock { Text = "Details", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Tag = "DetailsToggleTextV1797" };
            detailsToggleV1797 = new Border
            {
                Child = detailsToggleTextV1797, CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 3, 11, 3),
                Margin = new Thickness(8, 0, 0, 0), Background = Panel2, Cursor = Cursors.Hand, Tag = "DetailsToggleV1797",
                ToolTip = "Details view: regular list with the extra detail columns (Update Type, Online Risk / Wi-Fi Safe, Conflicts, Compatibility). Only one List View (Gallery or Details) can be on at a time."
            };
            detailsToggleV1797.MouseLeftButtonUp += (s, e) => SetListDetailsModeV1797(!listDetailsModeV1797, true);
            return detailsToggleV1797;
        }

        void SetListDetailsModeV1797(bool on, bool save)
        {
            PageLoadBarV221.Pulse(this);   // v2.2.1: thin top loading bar
            // v1.7.99 (Eric): Gallery and Details are exclusive List
            // Views - turning Details on turns Gallery off (and vice
            // versa in SetGalleryModeV1780). Turning the active one off
            // leaves neither on: plain list without detail columns.
            if (on && galleryModeV1780 && !viewModeSwitchingV1799)
            {
                viewModeSwitchingV1799 = true;
                try { SetGalleryModeV1780(false, save); }
                finally { viewModeSwitchingV1799 = false; }
            }
            listDetailsModeV1797 = on;
            if (detailsToggleV1797 != null)
            {
                detailsToggleV1797.Background = on ? Accent : Panel2;
                detailsToggleTextV1797.Foreground = on ? Brushes.White : Fg;
                detailsToggleTextV1797.Text = on ? "Details \u2713" : "Details";
            }
            var vis = on ? Visibility.Visible : Visibility.Collapsed;
            if (updateTypeColV1797 != null) updateTypeColV1797.Visibility = vis;
            if (safetyCol != null) safetyCol.Visibility = vis;
            if (compatColV1797 != null) compatColV1797.Visibility = vis;
            // Conflicts is Smash-only even when Details is on.
            if (conflictsCol != null) conflictsCol.Visibility = on && activePage == AppPage.Smash ? Visibility.Visible : Visibility.Collapsed;
            if (save) PersistListViewV17111();
            ScheduleViewPreloadDeferredV17134();   // v1.7.134: after switch paints
            try { Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(FitColumnsToWidth)); } catch { }
        }

        // ---------------- Compact Mode ----------------
        Style compactRowStyleV181;
        Style normalRowStyleV181;
        void SetCompactMode(bool on, bool save)
        {
            compactMode = on;
            if (grid != null)
            {
                grid.RowHeight = on ? 25 : 30;
                grid.FontSize = on ? 11.5 : 12.5;
                if (grid.RowStyle != null)
                {
                    Style targetStyle = on ? compactRowStyleV181 : normalRowStyleV181;
                    if (targetStyle == null)
                    {
                        var rs = new Style(typeof(DataGridRow), grid.RowStyle.BasedOn ?? (grid.RowStyle.IsSealed ? null : grid.RowStyle));
                        foreach (var st in grid.RowStyle.Setters) rs.Setters.Add(st);
                        foreach (var tr in grid.RowStyle.Triggers) rs.Triggers.Add(tr);
                        rs.Setters.Add(new Setter(Control.FontSizeProperty, on ? 11.5 : 12.5));
                        rs.Seal();
                        if (on) compactRowStyleV181 = rs; else normalRowStyleV181 = rs;
                        targetStyle = rs;
                    }
                    if (!ReferenceEquals(grid.RowStyle, targetStyle)) grid.RowStyle = targetStyle;
                }
            }
            if (compactToggle != null)
            {
                compactToggle.Background = on ? Accent : Panel2;
                compactToggleText.Foreground = on ? Brushes.White : Fg;
                compactToggleText.Text = on ? "Compact ✓" : "Compact";
            }
            if (save) SaveCompactPref(on);
            // v1.7.97: Compact also shrinks gallery panels (see
            // BuildGalleryCardV1780); rebuild so it applies immediately.
            // Regular-list tightening above is unchanged.
            if (galleryModeV1780) RefreshGalleryV1780();
            ScheduleViewPreloadDeferredV17134();   // v1.7.134: after switch paints
        }

        // ---------------- test hooks ----------------
        public void SetSearchForTest(string q, string status)
        {
            resettingSearchUi = true;
            try
            {
                searchQuery = q ?? "";
                statusFilter = string.IsNullOrEmpty(status) ? RowSearch.All : status;
                if (searchBox != null) searchBox.Text = searchQuery;
                if (statusFilterBox != null) statusFilterBox.SelectedItem = statusFilter;
            }
            finally { resettingSearchUi = false; }
            ApplyRowFilter();
        }
        public void ClearSearchForTest() { resettingSearchUi = true; try { searchQuery = ""; statusFilter = RowSearch.All; if (searchBox != null) searchBox.Text = ""; if (statusFilterBox != null) statusFilterBox.SelectedIndex = 0; } finally { resettingSearchUi = false; } ApplyRowFilter(); }
        public int VisibleRowCountForTest
        {
            get
            {
                var v = grid.ItemsSource as ICollectionView;
                if (v == null) return -1;
                int n = 0; foreach (var o in v) if (o is ComponentRow) n++;
                return n;
            }
        }
        public string FilterCountTextForTest { get { return filterCountText != null ? filterCountText.Text : ""; } }
        public string SearchTextForTest { get { return searchBox != null ? searchBox.Text : ""; } }
        public string StatusFilterForTest { get { return statusFilter; } }
        public bool SearchBarPresentForTest { get { return searchBar != null && searchBar.Parent != null && DockPanel.GetDock(searchBar) == Dock.Top; } }
        public void SetCompactModeForTest(bool on) { SetCompactMode(on, false); }
        public void SetCompactModeForTestV17111(bool on, bool save) { SetCompactMode(on, save); }
        public bool ListDetailsModeForTestV1797 { get { return listDetailsModeV1797; } }
        public string DetailsToggleTextForTestV1797 { get { return detailsToggleTextV1797 != null ? detailsToggleTextV1797.Text : ""; } }
        public void SetListDetailsModeForTestV1797(bool on, bool save) { SetListDetailsModeV1797(on, save); }
        public bool DetailsColumnsVisibleForTestV1797
        {
            get
            {
                return updateTypeColV1797 != null && updateTypeColV1797.Visibility == Visibility.Visible
                    && safetyCol != null && safetyCol.Visibility == Visibility.Visible
                    && compatColV1797 != null && compatColV1797.Visibility == Visibility.Visible;
            }
        }
        public bool DetailsColumnsCollapsedForTestV1797
        {
            get
            {
                return updateTypeColV1797 != null && updateTypeColV1797.Visibility == Visibility.Collapsed
                    && safetyCol != null && safetyCol.Visibility == Visibility.Collapsed
                    && compatColV1797 != null && compatColV1797.Visibility == Visibility.Collapsed
                    && conflictsCol != null && conflictsCol.Visibility == Visibility.Collapsed;
            }
        }
        public bool CompactModeForTest { get { return compactMode; } }
        public string ListViewLabelTextForTestV1799 { get { return listViewLabelV1799 != null ? listViewLabelV1799.Text : ""; } }
        public double SearchBarBottomMarginForTestV17112 { get { return searchBar == null ? -1 : searchBar.Margin.Bottom; } }
        public int SearchBarBgAlphaForTestV1799 { get { var b = searchBar != null ? searchBar.Background as SolidColorBrush : null; return b == null ? -1 : b.Color.A; } }
        public int SearchBoxBgAlphaForTestV1799 { get { var b = searchBox != null ? searchBox.Background as SolidColorBrush : null; return b == null ? -1 : b.Color.A; } }
        public int FilterBgAlphaForTestV1799 { get { var b = statusFilterBox != null ? statusFilterBox.Background as SolidColorBrush : null; return b == null ? -1 : b.Color.A; } }
        public double RowHeightForTest { get { return grid.RowHeight; } }
        public int AllRowCountForTest { get { return allRows.Count; } }
        public void SetRowsForTest(List<ComponentRow> rows) { SetRows(rows); }
        public List<double> ColumnWidthsForTest { get { return grid.Columns.Select(c => c.Width.DisplayValue).ToList(); } }
    }
}
