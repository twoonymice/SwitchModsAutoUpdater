// v2.1.6 (Eric): Switch Album / Replays - Gallery / Details view toggle (Gallery by default, persisted),
// gallery cards with async thumbnails, Details rows with a small thumbnail, double-click / Open ->
// built-in ImageLightbox for pictures and a built-in WPF MediaElement video player for clips / replays.
// Works identically in Hardware Mode (SD Card, USB Bridge, MTP, Wi-Fi FTP) and Emulator Mode.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed partial class AlbumBrowserWindowV211 : Window
    {
        Button galleryToggleV216, detailsToggleV216;
        ScrollViewer galleryScrollV216;
        WrapPanel galleryPanelV216;
        bool galleryViewV216 = true;
        readonly Dictionary<string, Border> galleryCardsV216 = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Image> galleryImagesV216 = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, BitmapSource> thumbCacheV216 = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> thumbPendingV216 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // v2.1.11: video frame thumbnails keyed by RelPath (the extractor also caches by local path + mtime + size).
        readonly Dictionary<string, BitmapSource> videoThumbCacheV2111 = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> videoThumbPendingV2111 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<DataGridRow> detailsRowsHookedV2111 = new HashSet<DataGridRow>();
        readonly List<AlbumEntryV211> shownV216 = new List<AlbumEntryV211>();
        int anchorIndexV216 = -1;

        public bool GalleryViewForTestV216 { get { return galleryViewV216; } }
        public WrapPanel GalleryPanelForTestV216 { get { return galleryPanelV216; } }
        public Button GalleryToggleForTestV216 { get { return galleryToggleV216; } }
        public Button DetailsToggleForTestV216 { get { return detailsToggleV216; } }
        public List<AlbumEntryV211> ShownForTestV216 { get { return shownV216; } }
        public ISwitchFs FsForTestV216 { get { return fs; } }

        static readonly Brush CardBgV216 = FrozenV216(0x1E, 0x24, 0x32);
        static readonly Brush CardSelBgV216 = FrozenV216(0x24, 0x3A, 0x5E);
        static readonly Brush CardSelEdgeV216 = FrozenV216(0x4F, 0x8C, 0xF0);
        static Brush FrozenV216(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }

        void InitAlbumGalleryV216(Panel filters, Grid host)
        {
            galleryToggleV216 = MakeBtn("Gallery", false);
            detailsToggleV216 = MakeBtn("Details", false);
            galleryToggleV216.Tag = "AlbumGalleryToggleV216";
            detailsToggleV216.Tag = "AlbumDetailsToggleV216";
            galleryToggleV216.ToolTip = "Gallery view: thumbnail cards for screenshots, clips, replays and saves.";
            detailsToggleV216.ToolTip = "Details view: sortable table with a small thumbnail on each row.";
            galleryToggleV216.Click += delegate { SetAlbumViewV216(true, true); };
            detailsToggleV216.Click += delegate { SetAlbumViewV216(false, true); };
            filters.Children.Add(Lbl("View:"));
            filters.Children.Add(galleryToggleV216);
            filters.Children.Add(detailsToggleV216);

            galleryPanelV216 = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };
            galleryScrollV216 = new ScrollViewer
            {
                Content = galleryPanelV216, Background = RowBg, BorderBrush = Edge, BorderThickness = new Thickness(1),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = true
            };
            galleryScrollV216.Tag = "AlbumGalleryV216";
            galleryScrollV216.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                // Click on empty gallery space clears the selection.
                if (ReferenceEquals(e.OriginalSource, galleryPanelV216) || ReferenceEquals(e.OriginalSource, galleryScrollV216))
                {
                    grid.SelectedItems.Clear();
                    SyncGallerySelectionV216();
                }
            };
            galleryScrollV216.ContextMenu = BuildContextMenu();
            host.Children.Add(galleryScrollV216);

            AddDetailsThumbColumnV216();
            grid.LoadingRow += delegate(object s, DataGridRowEventArgs e) { HookDetailsRowLoadedV2111(e.Row); FillDetailsThumbV216(e.Row); };

            bool g = true;
            try { g = UiPrefsV166.AlbumGalleryViewV216; } catch { }
            SetAlbumViewV216(g, false);
        }

        public void SetAlbumViewV216(bool gallery, bool persist)
        {
            PageLoadBarV221.Pulse(PageLoadBarV221.WindowOf(this));   // v2.2.1
            galleryViewV216 = gallery;
            galleryScrollV216.Visibility = gallery ? Visibility.Visible : Visibility.Collapsed;
            grid.Visibility = gallery ? Visibility.Collapsed : Visibility.Visible;
            galleryToggleV216.Background = gallery ? AccentBg : PanelBg;
            detailsToggleV216.Background = gallery ? PanelBg : AccentBg;
            if (persist) { try { UiPrefsV166.AlbumGalleryViewV216 = gallery; } catch { } }
            if (gallery) RebuildGalleryV216();
            else foreach (var row in VisibleRowsV216()) FillDetailsThumbV216(row);
        }

        // ---------- Details view thumbnail column ----------
        void AddDetailsThumbColumnV216()
        {
            var f = new FrameworkElementFactory(typeof(Grid));
            f.SetValue(FrameworkElement.WidthProperty, 50.0);   // v2.1.11
            f.SetValue(FrameworkElement.HeightProperty, 28.0);
            f.SetValue(FrameworkElement.TagProperty, "AlbumRowThumbHostV216");
            var img = new FrameworkElementFactory(typeof(Image));
            img.SetValue(Image.StretchProperty, Stretch.UniformToFill);
            img.SetValue(FrameworkElement.TagProperty, "AlbumRowThumbV216");
            f.AppendChild(img);
            var badge = new FrameworkElementFactory(typeof(TextBlock));
            badge.SetValue(TextBlock.TextProperty, "");
            badge.SetValue(FrameworkElement.TagProperty, "AlbumRowBadgeV216");
            badge.SetValue(TextBlock.ForegroundProperty, Brushes.White);
            badge.SetValue(TextBlock.FontSizeProperty, 13.0);
            badge.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            badge.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            f.AppendChild(badge);
            // v2.1.16 (Eric): Details view video rows get the same center Play badge as the Gallery cards
            // (dark translucent circle, white outline, white triangle) so clips / replays are clearly not screenshots.
            var play = new FrameworkElementFactory(typeof(Border));
            play.SetValue(FrameworkElement.WidthProperty, 18.0);
            play.SetValue(FrameworkElement.HeightProperty, 18.0);
            play.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            var playBg = new SolidColorBrush(Color.FromArgb(0xC0, 0x10, 0x14, 0x20)); playBg.Freeze();
            play.SetValue(Border.BackgroundProperty, playBg);
            play.SetValue(Border.BorderBrushProperty, Brushes.White);
            play.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            play.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            play.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            play.SetValue(UIElement.IsHitTestVisibleProperty, false);
            play.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            play.SetValue(FrameworkElement.TagProperty, "AlbumRowPlayV2116");
            var tri = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            tri.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 2,1 L 12,7 L 2,13 Z"));
            tri.SetValue(System.Windows.Shapes.Shape.FillProperty, Brushes.White);
            tri.SetValue(FrameworkElement.WidthProperty, 7.0);
            tri.SetValue(FrameworkElement.HeightProperty, 7.0);
            tri.SetValue(System.Windows.Shapes.Shape.StretchProperty, Stretch.Uniform);
            tri.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tri.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            tri.SetValue(FrameworkElement.MarginProperty, new Thickness(1, 0, 0, 0));
            play.AppendChild(tri);
            f.AppendChild(play);
            var tpl = new DataTemplate();
            tpl.VisualTree = f;
            var col = new DataGridTemplateColumn { Header = "", CellTemplate = tpl, Width = 56, MinWidth = 56, MaxWidth = 56, IsReadOnly = true, CanUserSort = false };   // v2.1.11: Thumb ~56 px
            grid.Columns.Insert(0, col);
            grid.RowHeight = 34;   // v2.1.11: room for the 28 px thumbnail
            ConfigureDetailsColumnsV2111();
        }

        IEnumerable<DataGridRow> VisibleRowsV216()
        {
            var res = new List<DataGridRow>();
            foreach (var it in grid.Items)
            {
                var row = grid.ItemContainerGenerator.ContainerFromItem(it) as DataGridRow;
                if (row != null) res.Add(row);
            }
            return res;
        }

        static T FindTaggedV216<T>(DependencyObject root, string tag) where T : FrameworkElement
        {
            if (root == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                var fe = c as T;
                if (fe != null && Convert.ToString(fe.Tag) == tag) return fe;
                var deeper = FindTaggedV216<T>(c, tag);
                if (deeper != null) return deeper;
            }
            return null;
        }

        void FillDetailsThumbV216(DataGridRow row)
        {
            if (row == null) return;
            var it = row.Item as AlbumEntryV211;
            if (it == null) return;
            var img = FindTaggedV216<Image>(row, "AlbumRowThumbV216");
            var badge = FindTaggedV216<TextBlock>(row, "AlbumRowBadgeV216");
            if (img == null || badge == null) return;
            var playBadge = FindTaggedV216<Border>(row, "AlbumRowPlayV2116");   // v2.1.16
            if (playBadge != null) playBadge.Visibility = it.IsVideo ? Visibility.Visible : Visibility.Collapsed;
            if (it.IsPicture)
            {
                badge.Text = "";
                BitmapSource b;
                if (thumbCacheV216.TryGetValue(it.RelPath, out b)) img.Source = b;
                else { img.Source = null; QueueThumbV216(it); }
            }
            else if (it.IsVideo)
            {
                // v2.1.11 (Eric): real video frame thumbnail in the Details Thumb column.
                BitmapSource vb;
                if (videoThumbCacheV2111.TryGetValue(it.RelPath, out vb) && vb != null)
                {
                    img.Source = vb;
                    badge.Text = "";
                }
                else
                {
                    img.Source = null;
                    badge.Text = "\u25B6";
                    badge.FontSize = 13;
                    badge.FontWeight = FontWeights.Bold;
                    badge.Foreground = Brushes.White;
                    QueueVideoThumbV2111(it);
                }
            }
            else
            {
                img.Source = null;
                badge.Text = "SAVE";
                badge.FontSize = 8.5;
                badge.FontWeight = FontWeights.Bold;
                badge.Foreground = SmashFg;
            }
        }

        // v2.1.11: rows realized after LoadingRow (virtualization / template not applied yet) still get their thumbnail.
        void HookDetailsRowLoadedV2111(DataGridRow row)
        {
            if (row == null || detailsRowsHookedV2111.Contains(row)) return;
            detailsRowsHookedV2111.Add(row);
            row.Loaded += delegate(object s, RoutedEventArgs e) { FillDetailsThumbV216(s as DataGridRow); };
        }

        // ---------- Gallery ----------
        void RebuildGalleryV216()
        {
            if (galleryPanelV216 == null) return;
            var list = grid.ItemsSource as List<AlbumEntryV211>;
            shownV216.Clear();
            if (list != null) shownV216.AddRange(list);
            galleryPanelV216.Children.Clear();
            galleryCardsV216.Clear();
            galleryImagesV216.Clear();
            foreach (var it in shownV216) galleryPanelV216.Children.Add(MakeCardV216(it));
            if (shownV216.Count == 0)
                galleryPanelV216.Children.Add(new TextBlock { Text = busy ? "Loading\u2026" : "No items match the current tab and filters.", Foreground = MutedFg, Margin = new Thickness(8) });
            SyncGallerySelectionV216();
        }

        Border MakeCardV216(AlbumEntryV211 it)
        {
            var card = new Border
            {
                Width = 156, Height = 128, Margin = new Thickness(4), CornerRadius = new CornerRadius(6),
                Background = CardBgV216, BorderBrush = Edge, BorderThickness = new Thickness(1), Tag = it, Cursor = Cursors.Hand,
                ToolTip = it.Name + "\n" + it.TypeLabel + (it.HasTaken ? "\n" + it.DateText : "")
            };
            var dock = new DockPanel();
            var caption = new TextBlock
            {
                Text = it.Name, Foreground = Fg, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(6, 3, 6, 4), TextAlignment = TextAlignment.Center
            };
            DockPanel.SetDock(caption, Dock.Bottom);
            dock.Children.Add(caption);
            var host = new Grid { Background = Bg, ClipToBounds = true, Margin = new Thickness(3, 3, 3, 0) };
            var img = new Image { Stretch = Stretch.UniformToFill };
            host.Children.Add(img);
            if (it.IsPicture)
            {
                BitmapSource b;
                if (thumbCacheV216.TryGetValue(it.RelPath, out b)) img.Source = b;
                else QueueThumbV216(it);
                galleryImagesV216[it.RelPath] = img;
            }
            else if (it.IsVideo)
            {
                // v2.1.11 (Eric): real full-frame video thumbnail behind the center Play overlay and the corner badge.
                BitmapSource vb0;
                if (videoThumbCacheV2111.TryGetValue(it.RelPath, out vb0) && vb0 != null) img.Source = vb0;
                else QueueVideoThumbV2111(it);
                galleryImagesV216[it.RelPath] = img;
                var playOverlay = new Border
                {
                    Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromArgb(0xC0, 0x10, 0x14, 0x20)),
                    BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Tag = "AlbumVideoBadgeV216", Cursor = Cursors.Hand, ToolTip = "Play " + it.Name,
                    Child = new System.Windows.Shapes.Path
                    {
                        Data = Geometry.Parse("M 2,1 L 12,7 L 2,13 Z"), Fill = Brushes.White, Width = 14, Height = 14, Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), IsHitTestVisible = false
                    }
                };
                var overlayNormal = playOverlay.Background;
                var overlayHover = new SolidColorBrush(Color.FromArgb(0xE6, 0x2F, 0x6F, 0xDB));
                overlayHover.Freeze();
                playOverlay.MouseEnter += delegate { playOverlay.Background = overlayHover; playOverlay.BorderBrush = Brushes.White; };
                playOverlay.MouseLeave += delegate { playOverlay.Background = overlayNormal; };
                // v2.1.11 (Eric): a single click on the center Play overlay opens and plays the video right away.
                playOverlay.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (e.ClickCount > 1) return;   // the first click already opened it
                    galleryScrollV216.Focus();
                    SelectOnlyV216(it);
                    SyncGallerySelectionV216();
                    OpenEntryV216(it);
                };
                host.Children.Add(playOverlay);
                host.Children.Add(new TextBlock
                {
                    Text = it.Kind == AlbumKindV211.SmashReplayVideo ? "REPLAY" : "CLIP", Foreground = SmashFg, FontSize = 9, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 4, 2),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0, Opacity = 0.9 }
                });
            }
            else
            {
                var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Tag = "AlbumSaveBadgeV216" };
                sp.Children.Add(MakeSaveIconV216());
                sp.Children.Add(new TextBlock { Text = it.SaveTool.Length > 0 ? it.SaveTool : "Save", Foreground = SmashFg, FontSize = 10, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
                host.Children.Add(sp);
            }
            dock.Children.Add(host);
            card.Child = dock;

            card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                galleryScrollV216.Focus();
                int idx = shownV216.IndexOf(it);
                var mods = Keyboard.Modifiers;
                if (e.ClickCount == 2)
                {
                    SelectOnlyV216(it);
                    OpenEntryV216(it);
                    e.Handled = true;
                    return;
                }
                if ((mods & ModifierKeys.Shift) != 0 && anchorIndexV216 >= 0)
                {
                    int a = Math.Min(anchorIndexV216, idx), b = Math.Max(anchorIndexV216, idx);
                    
                    try
                    {
                        if ((mods & ModifierKeys.Control) == 0) grid.SelectedItems.Clear();
                        for (int i = a; i <= b && i < shownV216.Count; i++) if (!grid.SelectedItems.Contains(shownV216[i])) grid.SelectedItems.Add(shownV216[i]);
                    }
                    finally {  }
                }
                else if ((mods & ModifierKeys.Control) != 0)
                {
                    if (grid.SelectedItems.Contains(it)) grid.SelectedItems.Remove(it); else grid.SelectedItems.Add(it);
                    anchorIndexV216 = idx;
                }
                else
                {
                    SelectOnlyV216(it);
                    anchorIndexV216 = idx;
                }
                SyncGallerySelectionV216();
                e.Handled = true;
            };
            card.MouseRightButtonDown += delegate
            {
                if (!grid.SelectedItems.Contains(it)) SelectOnlyV216(it);
                SyncGallerySelectionV216();
            };
            galleryCardsV216[it.RelPath] = card;
            return card;
        }

        static FrameworkElement MakeSaveIconV216()
        {
            var g = new Grid { Width = 34, Height = 34 };
            var body = new System.Windows.Shapes.Rectangle { Fill = FrozenV216(0x3B, 0x4A, 0x66), Stroke = FrozenV216(0x9A, 0xA4, 0xB8), StrokeThickness = 1.2, RadiusX = 3, RadiusY = 3 };
            var label = new System.Windows.Shapes.Rectangle { Fill = FrozenV216(0xE8, 0xEE, 0xF8), Width = 20, Height = 13, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0), RadiusX = 1, RadiusY = 1 };
            var slot = new System.Windows.Shapes.Rectangle { Fill = FrozenV216(0x3B, 0x4A, 0x66), Width = 5, Height = 8, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 10, 0) };
            g.Children.Add(body); g.Children.Add(label); g.Children.Add(slot);
            return g;
        }

        void SelectOnlyV216(AlbumEntryV211 it)
        {
            
            try
            {
                grid.SelectedItems.Clear();
                if (it != null) grid.SelectedItems.Add(it);
            }
            finally {  }
            UpdateStatus();
            ShowDetails();
        }

        internal void SyncGallerySelectionV216()
        {
            if (galleryCardsV216.Count == 0) return;
            var sel = new HashSet<string>(Selected().Select(x => x.RelPath), StringComparer.OrdinalIgnoreCase);
            foreach (var kv in galleryCardsV216)
            {
                bool on = sel.Contains(kv.Key);
                kv.Value.Background = on ? CardSelBgV216 : CardBgV216;
                kv.Value.BorderBrush = on ? CardSelEdgeV216 : Edge;
                kv.Value.BorderThickness = new Thickness(on ? 2 : 1);
            }
        }

        // Called from Refill() after the grid is refilled.
        internal void AfterRefillV216()
        {
            var list = grid.ItemsSource as List<AlbumEntryV211>;
            shownV216.Clear();
            if (list != null) shownV216.AddRange(list);
            if (galleryViewV216) RebuildGalleryV216();
            else
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    foreach (var row in VisibleRowsV216()) FillDetailsThumbV216(row);
                }));
            }
        }

        // ---------- v2.1.11 Details view columns ----------
        // Eric: the Details view was cut off on the left and right (Name and Location/Source not fully visible).
        // Columns are now proportioned to fit the window: Thumb 56 | Name 2* | Type 110 | Date 120 | Size 70 | Source 110 | Location 2*,
        // with a horizontal scrollbar only as a last resort and tooltips carrying the full text.
        void ConfigureDetailsColumnsV2111()
        {
            try
            {
                DataGridColumn name, date, type, size, loc;
                columns.TryGetValue("Name", out name);
                columns.TryGetValue("Date", out date);
                columns.TryGetValue("Type", out type);
                columns.TryGetValue("Size", out size);
                columns.TryGetValue("Location", out loc);
                if (name != null) { name.Width = new DataGridLength(2, DataGridLengthUnitType.Star); name.MinWidth = 140; TipColumnV2111(name as DataGridTextColumn, "Name"); }
                if (type != null) { type.Width = 110; type.MinWidth = 70; TipColumnV2111(type as DataGridTextColumn, "TypeLabel"); }
                if (date != null) { date.Width = 120; date.MinWidth = 90; }
                if (size != null) { size.Width = 70; size.MinWidth = 56; }
                if (loc != null)
                {
                    loc.Header = "Location";
                    columnTitles["Location"] = "Location";
                    var lc = loc as DataGridTextColumn;
                    if (lc != null) lc.Binding = new System.Windows.Data.Binding("LocationOnlyText");
                    loc.Width = new DataGridLength(2, DataGridLengthUnitType.Star);
                    loc.MinWidth = 140;
                    TipColumnV2111(lc, "SwitchPath");
                    var srcCol = new DataGridTextColumn { Header = "Source", Binding = new System.Windows.Data.Binding("SourceText"), Width = 110, MinWidth = 70, IsReadOnly = true };
                    TipColumnV2111(srcCol, "SourceText");
                    columns["Source"] = srcCol;
                    columnTitles["Source"] = "Source";
                    grid.Columns.Insert(grid.Columns.IndexOf(loc), srcCol);
                }
                grid.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                grid.HorizontalAlignment = HorizontalAlignment.Stretch;
                grid.Margin = new Thickness(0);
                grid.ClipToBounds = true;
                for (int i = 0; i < grid.Columns.Count; i++) grid.Columns[i].DisplayIndex = i;
                UpdateHeaders();
            }
            catch { }
        }

        static void TipColumnV2111(DataGridTextColumn col, string path)
        {
            if (col == null) return;
            var st = new Style(typeof(TextBlock));
            st.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            st.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding(path)));
            st.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            col.ElementStyle = st;
        }

        // ---------- v2.1.11 video frame thumbnails ----------
        // Local path of the video if it is on a local SD / emulator folder or already cached from USB / MTP / FTP; otherwise null.
        string LocalVideoPathV2111(ISwitchFs src, AlbumEntryV211 it)
        {
            try
            {
                string local = AlbumBrowserV211.LocalFilePath(src, it.RelPath);
                if (local != null && File.Exists(local)) return local;
                string cached = AlbumMediaCacheV216.CachedPath(src, it);
                if (File.Exists(cached) && new FileInfo(cached).Length > 0) return cached;
            }
            catch { }
            return null;
        }

        void QueueVideoThumbV2111(AlbumEntryV211 it)
        {
            if (it == null || fs == null || !it.IsVideo) return;
            string rel = it.RelPath;
            if (videoThumbPendingV2111.Contains(rel) || videoThumbCacheV2111.ContainsKey(rel)) return;
            videoThumbPendingV2111.Add(rel);
            var src = fs;
            var entry = it;
            ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapSource bmp = null;
                try
                {
                    string p = LocalVideoPathV2111(src, entry);
                    if (p == null && !AlbumBrowserV211.IsLocalFs(src) && entry.Size > 0 && entry.Size <= 96L * 1024 * 1024)
                    {
                        // Remote (USB Bridge / MTP / FTP): fetch once into the same cache the video player uses.
                        string cached = AlbumMediaCacheV216.CachedPath(src, entry);
                        string err;
                        if (AlbumBrowserV211.DownloadTo(src, rel, cached, out err) && File.Exists(cached)) p = cached;
                    }
                    if (p != null) bmp = AlbumVideoThumbV2111.Get(p);
                }
                catch { bmp = null; }
                var b = bmp;
                try
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        videoThumbPendingV2111.Remove(rel);
                        VideoThumbDoneV2122(rel, b);
                        if (b == null) return;   // graceful fallback: styled dark card / play badge stays
                        if (videoThumbCacheV2111.Count > 400) videoThumbCacheV2111.Clear();
                        videoThumbCacheV2111[rel] = b;
                        Image gi;
                        if (galleryImagesV216.TryGetValue(rel, out gi)) gi.Source = b;
                        if (!galleryViewV216)
                            foreach (var row in VisibleRowsV216())
                            {
                                var e = row.Item as AlbumEntryV211;
                                if (e != null && string.Equals(e.RelPath, rel, StringComparison.OrdinalIgnoreCase)) FillDetailsThumbV216(row);
                            }
                    }));
                }
                catch { }
            });
        }

        // ---------- async thumbnails ----------
        void QueueThumbV216(AlbumEntryV211 it)
        {
            if (it == null || fs == null || !it.IsPicture) return;
            if (thumbPendingV216.Contains(it.RelPath) || thumbCacheV216.ContainsKey(it.RelPath)) return;
            if (it.Size > 24L * 1024 * 1024) return;
            thumbPendingV216.Add(it.RelPath);
            var src = fs;
            string rel = it.RelPath;
            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] data = null;
                try { data = AlbumBrowserV211.ReadAll(src, rel); } catch { }
                BitmapSource bmp = null;
                if (data != null && data.Length > 0)
                {
                    try
                    {
                        var bi = new BitmapImage();
                        using (var ms = new MemoryStream(data))
                        {
                            bi.BeginInit();
                            bi.CacheOption = BitmapCacheOption.OnLoad;
                            bi.DecodePixelWidth = 300;
                            bi.StreamSource = ms;
                            bi.EndInit();
                        }
                        bi.Freeze();
                        bmp = bi;
                    }
                    catch { bmp = null; }
                }
                var b = bmp;
                try
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        thumbPendingV216.Remove(rel);
                        if (b == null) return;
                        if (thumbCacheV216.Count > 600) thumbCacheV216.Clear();
                        thumbCacheV216[rel] = b;
                        Image gi;
                        if (galleryImagesV216.TryGetValue(rel, out gi)) gi.Source = b;
                        if (!galleryViewV216)
                            foreach (var row in VisibleRowsV216())
                            {
                                var e = row.Item as AlbumEntryV211;
                                if (e != null && string.Equals(e.RelPath, rel, StringComparison.OrdinalIgnoreCase)) FillDetailsThumbV216(row);
                            }
                    }));
                }
                catch { }
            });
        }

        // ---------- open routing ----------
        // Returns true when the selection was handled by the built-in picture viewer or video player.
        internal bool OpenSelectedV216()
        {
            var sel = Selected();
            if (sel.Count == 0 || fs == null) return false;
            var it = sel[0];
            if (!it.IsPicture && !it.IsVideo) return false;
            OpenEntryV216(it);
            return true;
        }

        internal void OpenEntryV216(AlbumEntryV211 it)
        {
            if (it == null || fs == null) return;
            if (it.IsPicture) OpenPictureLightboxV216(it);
            else if (it.IsVideo) OpenVideoPlayerV216(it);
        }

        void OpenPictureLightboxV216(AlbumEntryV211 it)
        {
            var pics = shownV216.Where(x => x.IsPicture).ToList();
            if (!pics.Contains(it)) pics.Insert(0, it);
            int start = pics.IndexOf(it);
            var src = fs;
            var urls = new List<string>();
            var map = new Dictionary<string, AlbumEntryV211>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pics.Count; i++)
            {
                string u = "https://album-cache.sua.local/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + Uri.EscapeDataString(pics[i].Name);
                urls.Add(u);
                map[u] = pics[i];
            }
            var prevHook = ImageLightbox.DownloadHook;
            ImageLightbox.DownloadHook = delegate(string u)
            {
                AlbumEntryV211 e;
                if (!map.TryGetValue(u ?? "", out e)) return prevHook != null ? prevHook(u) : null;
                try
                {
                    string local = AlbumBrowserV211.LocalFilePath(src, e.RelPath);
                    if (local != null && File.Exists(local)) return File.ReadAllBytes(local);
                    string cached = AlbumMediaCacheV216.CachedPath(src, e);
                    if (!File.Exists(cached))
                    {
                        string err;
                        if (!AlbumBrowserV211.DownloadTo(src, e.RelPath, cached, out err)) return null;
                    }
                    return File.ReadAllBytes(cached);
                }
                catch { return null; }
            };
            try
            {
                statusText.Text = "Viewing " + it.Name + " in the picture viewer (Left / Right arrows flip through pictures).";
                var dlg = ImageLightbox.ShowGallery(this, it.Name, urls, start, null, null);
                dlg.Closed += delegate { ImageLightbox.DownloadHook = prevHook; };
            }
            catch (Exception ex)
            {
                ImageLightbox.DownloadHook = prevHook;
                statusText.Text = "Could not open the picture viewer: " + ex.Message;
            }
        }

        void OpenVideoPlayerV216(AlbumEntryV211 it)
        {
            var src = fs;
            string local = AlbumBrowserV211.LocalFilePath(src, it.RelPath);
            if (local != null && File.Exists(local))
            {
                ShowPlayerV216(it, local);
                return;
            }
            string cached = AlbumMediaCacheV216.CachedPath(src, it);
            if (File.Exists(cached) && new FileInfo(cached).Length > 0) { ShowPlayerV216(it, cached); return; }
            SetBusy(true, "Downloading " + it.Name + " (" + it.SizeText + ") over " + connLabel + " for the video player\u2026");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = "";
                bool ok = false;
                try { ok = AlbumBrowserV211.DownloadTo(src, it.RelPath, cached, out err); } catch (Exception ex) { err = ex.Message; }
                bool ok2 = ok;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    SetBusy(false, null);
                    if (!ok2) { statusText.Text = "Could not download " + it.Name + ": " + err; return; }
                    lastDownloadDir = Path.GetDirectoryName(cached);
                    ShowPlayerV216(it, cached);
                }));
            });
        }

        internal AlbumVideoPlayerV216 LastPlayerForTestV216;

        void ShowPlayerV216(AlbumEntryV211 it, string path)
        {
            try
            {
                var p = new AlbumVideoPlayerV216(this, path, it.Name + "  \u2014  " + it.TypeLabel);
                LastPlayerForTestV216 = p;
                try { AttachPlaylistV2111(p, it); } catch { }
                p.Show();
                statusText.Text = "Playing " + it.Name + " in the built-in video player.";
            }
            catch (Exception ex) { statusText.Text = "Could not open the video player: " + ex.Message; }
        }

        // v2.1.11 (Eric): Previous / Next move through the videos of the current Album / Replays list, in list order.
        void AttachPlaylistV2111(AlbumVideoPlayerV216 p, AlbumEntryV211 current)
        {
            var src = fs;
            var vids = shownV216.Where(x => x.IsVideo).ToList();
            int idx = vids.FindIndex(x => string.Equals(x.RelPath, current.RelPath, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) { vids.Insert(0, current); idx = 0; }
            var items = new List<AlbumPlaylistItemV2111>();
            foreach (var v in vids)
            {
                var entry = v;
                var item = new AlbumPlaylistItemV2111();
                item.Entry = entry;
                item.Title = entry.Name + "  \u2014  " + entry.TypeLabel;
                item.Resolve = delegate
                {
                    string local = LocalVideoPathV2111(src, entry);
                    if (local != null) return local;
                    if (src == null || AlbumBrowserV211.IsLocalFs(src)) return null;
                    string cached = AlbumMediaCacheV216.CachedPath(src, entry);
                    string err;
                    try { if (AlbumBrowserV211.DownloadTo(src, entry.RelPath, cached, out err) && File.Exists(cached)) return cached; } catch { }
                    return null;
                };
                items.Add(item);
            }
            p.SetPlaylistV2111(items, idx);
        }
    }

    // v2.1.6: stable temp cache for remote (USB Bridge / MTP / FTP) album media.
    public static class AlbumMediaCacheV216
    {
        public static string Dir()
        {
            string d = Path.Combine(Path.GetTempPath(), "SwitchModsAutoUpdater_Album", "cache");
            Directory.CreateDirectory(d);
            return d;
        }

        public static string CachedPath(ISwitchFs src, AlbumEntryV211 it)
        {
            string key = (src != null ? src.Describe() : "") + "|" + it.RelPath + "|" + it.Size.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string h;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] b = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key.ToLowerInvariant()));
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(b[i].ToString("x2"));
                h = sb.ToString();
            }
            return Path.Combine(Dir(), h + "_" + AlbumBrowserV211.SafeName(it.Name));
        }
    }
}
