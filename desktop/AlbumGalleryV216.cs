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
            grid.LoadingRow += delegate(object s, DataGridRowEventArgs e) { FillDetailsThumbV216(e.Row); };

            bool g = true;
            try { g = UiPrefsV166.AlbumGalleryViewV216; } catch { }
            SetAlbumViewV216(g, false);
        }

        public void SetAlbumViewV216(bool gallery, bool persist)
        {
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
            f.SetValue(FrameworkElement.WidthProperty, 46.0);
            f.SetValue(FrameworkElement.HeightProperty, 26.0);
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
            var tpl = new DataTemplate();
            tpl.VisualTree = f;
            var col = new DataGridTemplateColumn { Header = "", CellTemplate = tpl, Width = 54, IsReadOnly = true, CanUserSort = false };
            grid.Columns.Insert(0, col);
            grid.RowHeight = 30;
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
            if (it.IsPicture)
            {
                badge.Text = "";
                BitmapSource b;
                if (thumbCacheV216.TryGetValue(it.RelPath, out b)) img.Source = b;
                else { img.Source = null; QueueThumbV216(it); }
            }
            else
            {
                img.Source = null;
                badge.Text = it.IsVideo ? "\u25B6" : "\U0001F4BE";
                if (!it.IsVideo) badge.Text = "SAVE";
                badge.FontSize = it.IsVideo ? 13 : 8.5;
                badge.FontWeight = FontWeights.Bold;
                badge.Foreground = it.IsVideo ? Brushes.White : SmashFg;
            }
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
                host.Children.Add(new Border
                {
                    Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromArgb(0xC0, 0x10, 0x14, 0x20)),
                    BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Tag = "AlbumVideoBadgeV216",
                    Child = new TextBlock { Text = "\u25B6", Foreground = Brushes.White, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) }
                });
                host.Children.Add(new TextBlock
                {
                    Text = it.Kind == AlbumKindV211.SmashReplayVideo ? "REPLAY" : "CLIP", Foreground = SmashFg, FontSize = 9, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 4, 2)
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
                p.Show();
                statusText.Text = "Playing " + it.Name + " in the built-in video player.";
            }
            catch (Exception ex) { statusText.Text = "Could not open the video player: " + ex.Message; }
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
