// v1.7.62: Popular Mods Details — thumbnail left, details right (like listed-mod Details).
// Description fetched live from GameBanana ProfilePage (_sText) / GitHub via EssentialsDetailsFetcherV171 (session-cached).
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed class PopularDetailsModelV1762
    {
        public string Title = "", Meta = "", Stats = "", Description = "", SourceSite = "";
        public bool HasThumbnail;

        public static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string s = Regex.Replace(html, @"(?is)<(script|style)[^>]*>.*?</\1>", " ");
            return EssentialsDetailsFetcherV171.StripHtml(s);
        }

        public static PopularDetailsModelV1762 FromEntry(PopularModEntry e, bool smash)
        {
            var m = new PopularDetailsModelV1762();
            if (e == null) return m;
            m.Title = e.Name ?? "";
            m.HasThumbnail = !string.IsNullOrEmpty(e.ThumbnailUrl);
            m.SourceSite = smash ? "GameBanana" : "GitHub";
            var meta = new List<string>();
            if (!string.IsNullOrEmpty(e.Author)) meta.Add("by " + e.Author);
            if (!string.IsNullOrEmpty(e.Category)) meta.Add(e.Category);
            if (!smash && !string.IsNullOrEmpty(e.Repo)) meta.Add(e.Repo);
            if (!string.IsNullOrEmpty(e.SafetyLabel)) meta.Add(e.SafetyLabel);
            if (e.Installed) meta.Add("Installed");
            m.Meta = string.Join("  ·  ", meta.ToArray());
            var stats = new List<string>();
            if (smash)
            {
                if (e.Likes >= 0) stats.Add("♥ " + PopularModsV1421.FormatCount(e.Likes) + " likes");
                if (e.Views >= 0) stats.Add("👁 " + PopularModsV1421.FormatCount(e.Views) + " views");
                if (e.Downloads >= 0) stats.Add("⬇ " + PopularModsV1421.FormatCount(e.Downloads) + " downloads");
            }
            else
            {
                if (e.Stars >= 0) stats.Add("★ " + PopularModsV1421.FormatCount(e.Stars) + " stars");
                if (!string.IsNullOrEmpty(e.LatestTag)) stats.Add("Latest " + e.LatestTag);
            }
            if (e.Updated.HasValue) stats.Add("Updated " + e.Updated.Value.ToLocalTime().ToString("yyyy-MM-dd"));
            m.Stats = string.Join("  ·  ", stats.ToArray());
            m.Description = StripHtml(e.Description);
            return m;
        }

        // Merge live-fetched details over the entry snapshot. Pure; unit-tested.
        public void ApplyLive(EssentialsLiveDetailsV171 d)
        {
            if (d == null) { if (Description.Length == 0) Description = "Description unavailable."; return; }
            string live = StripHtml(d.Description);
            if (live.Length > 0) Description = live;
            string notes = StripHtml(d.ReleaseNotes);
            if (notes.Length > 0 && notes != Description)
                Description = (Description.Length > 0 ? Description + "\n\n" : "") + notes;
            if (Description.Length == 0) Description = "Description unavailable." + (d.Note.Length > 0 ? " " + d.Note : "");
            else if (!d.Ok && d.Note.Length > 0) Description += "\n\n(" + d.Note + ")";
            if (!string.IsNullOrEmpty(d.PreviewUrl)) HasThumbnail = true;
        }
    }

    public sealed class PopularDetailsDialogV1762 : Window
    {
        static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        static readonly Brush Fg = B(0xE6, 0xE9, 0xEF), Muted = B(0x9A, 0xA3, 0xB2), Accent = B(0x4C, 0x8D, 0xFF), Panel2 = B(0x23, 0x28, 0x34);
        public static PopularDetailsDialogV1762 LastOpenedForTest;
        readonly PopularModEntry entry;
        readonly PopularDetailsModelV1762 model;
        readonly TextBlock descText, statusText;
        readonly Image thumbImg;
        readonly TextBlock thumbPlaceholder;
        bool closed;
        // v1.7.63 gallery
        readonly List<string> galleryUrls = new List<string>();
        int galleryIndex;
        Button prevBtn, nextBtn;
        TextBlock counterText;
        WrapPanel stripPanel;
        public int GalleryCountForTest { get { return galleryUrls.Count; } }
        public int GalleryIndexForTest { get { return galleryIndex; } }

        // v1.7.68: closing an owned modeless dialog can leave the owner group minimized/inactive;
        // walk the owner chain restoring + activating each visible window.
        public static void RestoreOwnerChainV1768(Window owner)
        {
            try
            {
                for (Window w = owner; w != null; w = w.Owner)
                {
                    if (!w.IsVisible) continue;
                    if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                    w.Activate();
                }
            }
            catch { }
        }

        public PopularDetailsDialogV1762(Window owner, PopularModEntry e, bool smash, Action<PopularModEntry> installAction)
        {
            entry = e;
            model = PopularDetailsModelV1762.FromEntry(e, smash);
            Title = "Details — " + model.Title;
            Width = 860; Height = 560; MinWidth = 640; MinHeight = 400;
            Background = B(0x14, 0x16, 0x1B); Foreground = Fg;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            ShowInTaskbar = false;   // v1.7.68: owned dialog must not own the taskbar slot (closing it minimized the app)
            try { UiThemeV1423.ApplyToWindow(this); } catch { }
            Closed += (s, ev) => { closed = true; RestoreOwnerChainV1768(owner); };
            LastOpenedForTest = this;

            var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var install = MakeBtn(e.Installed ? "Reinstall / Update" : "Install", true);
            install.Click += (s, ev) => { Close(); if (installAction != null) installAction(entry); };
            var open = MakeBtn("Open " + model.SourceSite + " page", false);
            open.IsEnabled = !string.IsNullOrEmpty(e.PageUrl);
            string url = e.PageUrl;
            open.Click += (s, ev) => BrowserLinks.Open(url);
            var close = MakeBtn("Close", false);
            close.IsCancel = true;
            close.Click += (s, ev) => Close();
            buttons.Children.Add(install); buttons.Children.Add(open); buttons.Children.Add(close);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: thumbnail + stats
            var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            thumbImg = new Image { Stretch = Stretch.Uniform, MaxHeight = 300 };
            thumbPlaceholder = new TextBlock { Text = smash ? "No thumbnail" : "★", Foreground = Muted, FontSize = smash ? 13 : 48, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var thumbGrid = new Grid();
            thumbGrid.Children.Add(thumbPlaceholder);
            thumbGrid.Children.Add(thumbImg);
            // v1.7.63: gallery arrows + counter (hidden until >1 image known)
            prevBtn = MakeNavBtn("‹", HorizontalAlignment.Left, -1);
            nextBtn = MakeNavBtn("›", HorizontalAlignment.Right, 1);
            counterText = new TextBlock { Text = "", Foreground = Fg, FontSize = 11, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6),
                Background = B(0x10, 0x15, 0x22), Padding = new Thickness(7, 1, 7, 1), Visibility = Visibility.Collapsed };
            thumbGrid.Children.Add(prevBtn);
            thumbGrid.Children.Add(nextBtn);
            thumbGrid.Children.Add(counterText);
            var thumbBorder = new Border { Background = Panel2, BorderBrush = B(0x35, 0x3B, 0x4B), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Height = 300, ClipToBounds = true, Child = thumbGrid, Cursor = Cursors.Hand, ToolTip = ImageLightbox.ExpandTooltip };
            // v1.7.63: click opens the gallery lightbox at the current image
            thumbBorder.MouseLeftButtonUp += (s, ev) =>
            {
                ev.Handled = true;
                var urls = galleryUrls.Count > 0 ? new List<string>(galleryUrls) : new List<string>();
                if (urls.Count == 0 && !string.IsNullOrEmpty(entry.ThumbnailUrl)) urls.Add(entry.ThumbnailUrl);
                if (urls.Count == 0 && thumbImg.Source == null) return;
                ImageLightbox.ShowGallery(this, entry.Name, urls, galleryIndex, thumbImg.Source,
                    galleryUrls.Count > 1 ? (Func<List<string>>)null : () => { var d = EssentialsDetailsFetcherV171.Fetch(entry.PageUrl ?? ""); return d != null ? d.ImageUrls : null; });
            };
            thumbBorder.MouseLeftButtonDown += (s, ev) => { ev.Handled = true; };
            left.Children.Add(thumbBorder);
            stripPanel = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            left.Children.Add(stripPanel);
            if (!string.IsNullOrEmpty(e.ThumbnailUrl)) galleryUrls.Add(e.ThumbnailUrl);
            if (model.Stats.Length > 0)
                left.Children.Add(new TextBlock { Text = model.Stats, Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            // Right: title/meta/description (scrolls)
            var right = new StackPanel();
            right.Children.Add(new TextBlock { Text = model.Title, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Fg, TextWrapping = TextWrapping.Wrap, Tag = "PopularDetailsTitleV1762" });
            if (model.Meta.Length > 0)
                right.Children.Add(new TextBlock { Text = model.Meta, Foreground = Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            statusText = new TextBlock { Text = "Loading description from " + model.SourceSite + "…", Foreground = Accent, FontSize = 12, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
            right.Children.Add(statusText);
            descText = new TextBlock { Text = model.Description, Foreground = Fg, TextWrapping = TextWrapping.Wrap, LineHeight = 19, Tag = "PopularDetailsDescV1762" };
            right.Children.Add(descText);
            var scroll = new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetColumn(scroll, 1);
            grid.Children.Add(scroll);
            root.Children.Add(grid);
            Content = root;

            LoadThumbAsync(e.ThumbnailUrl);
            FetchDescriptionAsync();
        }

        Button MakeNavBtn(string glyph, HorizontalAlignment align, int delta)
        {
            var b = new Button { Content = glyph, Width = 30, Height = 44, FontSize = 20, FontWeight = FontWeights.Bold,
                Background = B(0x1A, 0x20, 0x30), Foreground = Fg, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
                HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center,
                Margin = align == HorizontalAlignment.Left ? new Thickness(6, 0, 0, 0) : new Thickness(0, 0, 6, 0),
                ToolTip = delta < 0 ? "Previous image" : "Next image", Visibility = Visibility.Collapsed };
            b.Click += (s, ev) => { ev.Handled = true; NavigateGallery(delta); };
            return b;
        }

        void SetGallery(List<string> fetched)
        {
            var merged = PopularGalleryV1763.Merge(entry.ThumbnailUrl, fetched);
            if (merged.Count == 0) return;
            galleryUrls.Clear(); galleryUrls.AddRange(merged);
            galleryIndex = 0;
            bool multi = galleryUrls.Count > 1;
            prevBtn.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            nextBtn.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            counterText.Text = PopularGalleryV1763.Counter(galleryIndex, galleryUrls.Count);
            counterText.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            BuildStrip();
        }

        void BuildStrip()
        {
            stripPanel.Children.Clear();
            stripPanel.Visibility = galleryUrls.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < galleryUrls.Count; i++)
            {
                int idx = i;
                var img = new Image { Stretch = Stretch.UniformToFill, Width = 52, Height = 34 };
                var cell = new Border { Width = 54, Height = 36, Margin = new Thickness(0, 0, 4, 4), CornerRadius = new CornerRadius(4),
                    Background = Panel2, BorderBrush = i == galleryIndex ? Accent : B(0x35, 0x3B, 0x4B), BorderThickness = new Thickness(i == galleryIndex ? 2 : 1),
                    ClipToBounds = true, Child = img, Cursor = Cursors.Hand, ToolTip = "Image " + (i + 1) + " of " + galleryUrls.Count };
                cell.MouseLeftButtonUp += (s, ev) => { ev.Handled = true; ShowGalleryImage(idx); };
                stripPanel.Children.Add(cell);
                LoadStripThumbAsync(galleryUrls[i], img);
            }
        }

        void LoadStripThumbAsync(string url, Image img)
        {
            if (string.IsNullOrEmpty(url) || GbThumbnails.DisableLoading) return;
            var th = new Thread(() =>
            {
                try
                {
                    byte[] bytes = GbThumbnails.DownloadHook != null ? GbThumbnails.DownloadHook(url) : Download(url);
                    if (bytes == null || bytes.Length == 0) return;
                    var bmp = GbThumbnails.Decode(bytes);
                    if (bmp == null) return;
                    Dispatcher.BeginInvoke(new Action(() => { if (!closed) img.Source = bmp; }));
                }
                catch { }
            });
            th.IsBackground = true; th.Start();
        }

        public void NavigateGallery(int delta)
        {
            if (galleryUrls.Count <= 1) return;
            ShowGalleryImage(PopularGalleryV1763.WrapIndex(galleryIndex, delta, galleryUrls.Count));
        }

        void ShowGalleryImage(int idx)
        {
            if (idx < 0 || idx >= galleryUrls.Count) return;
            galleryIndex = idx;
            counterText.Text = PopularGalleryV1763.Counter(galleryIndex, galleryUrls.Count);
            BuildStrip();
            LoadThumbAsync(galleryUrls[idx]);
        }

        Button MakeBtn(string text, bool primary)
        {
            return new Button { Content = text, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0),
                Background = primary ? Accent : Panel2, Foreground = Fg, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold };
        }

        void FetchDescriptionAsync()
        {
            string url = entry.PageUrl ?? "";
            if (url.Length == 0) { model.ApplyLive(null); descText.Text = model.Description; statusText.Text = ""; return; }
            var cached = EssentialsDetailsFetcherV171.Cached(url);
            if (cached != null) { Apply(cached); return; }
            var th = new Thread(() =>
            {
                EssentialsLiveDetailsV171 d;
                try { d = EssentialsDetailsFetcherV171.Fetch(url); }
                catch { d = new EssentialsLiveDetailsV171 { Note = "Could not load the description." }; }
                try { Dispatcher.BeginInvoke(new Action(() => { if (!closed) Apply(d); })); } catch { }
            });
            th.IsBackground = true; th.Start();
        }

        void Apply(EssentialsLiveDetailsV171 d)
        {
            model.ApplyLive(d);
            descText.Text = model.Description;
            statusText.Text = d != null && d.Ok ? "Description from " + model.SourceSite : "";
            if (d != null && d.ImageUrls != null && d.ImageUrls.Count > 0) SetGallery(d.ImageUrls);   // v1.7.63
            if (thumbImg.Source == null && d != null && d.PreviewBytes != null)
            {
                var bmp = GbThumbnails.DecodeFull(d.PreviewBytes);   // v1.7.66 full-res
                if (bmp != null) { thumbImg.Source = bmp; thumbPlaceholder.Visibility = Visibility.Collapsed; }
            }
            else if (thumbImg.Source == null && d != null && !string.IsNullOrEmpty(d.PreviewUrl))
                LoadThumbAsync(d.PreviewUrl);
        }

        // v1.7.66: main details image loads full resolution by default (gallery switches too).
        // Progressive: thumbnail variant shows first, full-res original swaps in when downloaded.
        void LoadThumbAsync(string url)
        {
            if (string.IsNullOrEmpty(url) || GbThumbnails.DisableLoading) return;
            string fullUrl = PopularGalleryV1763.FullResUrl(url);
            var th = new Thread(() =>
            {
                try
                {
                    // Fast path: thumbnail variant (skipped when it is already the original).
                    if (!string.Equals(fullUrl, url, StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] tb = GbThumbnails.DownloadHook != null ? GbThumbnails.DownloadHook(url) : Download(url);
                        if (tb != null && tb.Length > 0)
                        {
                            var tbmp = GbThumbnails.DecodeFull(tb);
                            if (tbmp != null) ShowMainImage(tbmp, url);
                        }
                    }
                    byte[] bytes = GbThumbnails.DownloadHook != null ? GbThumbnails.DownloadHook(fullUrl) : Download(fullUrl);
                    if (bytes == null || bytes.Length == 0) return;
                    var bmp = GbThumbnails.DecodeFull(bytes);
                    if (bmp == null) return;
                    ShowMainImage(bmp, url);
                }
                catch { }
            });
            th.IsBackground = true; th.Start();
        }

        void ShowMainImage(System.Windows.Media.Imaging.BitmapSource bmp, string forUrl)
        {
            Dispatcher.BeginInvoke(new Action(() =>   // ignore stale loads after navigation
            {
                if (closed) return;
                if (galleryUrls.Count > 0 && !string.Equals(galleryUrls[galleryIndex], forUrl, StringComparison.OrdinalIgnoreCase)) return;
                thumbImg.Source = bmp; thumbPlaceholder.Visibility = Visibility.Collapsed;
            }));
        }

        static byte[] Download(string url)
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 12000;
            using (var resp = req.GetResponse())
            using (var ms = new System.IO.MemoryStream()) { resp.GetResponseStream().CopyTo(ms); return ms.ToArray(); }
        }
    }
}
