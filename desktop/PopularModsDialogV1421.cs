// v1.4.21: Popular Mods browser window (both pages).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public class PopularModsDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE9, 0xEF));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA3, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x23, 0x28, 0x34));
        static readonly Brush CardBg = new SolidColorBrush(Color.FromArgb(150, 20, 25, 36));
        static readonly Brush CardBorder = new SolidColorBrush(Color.FromRgb(0x35, 0x3B, 0x4B));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x38, 0xC1, 0x72));

        public readonly bool Smash;
        readonly Func<List<ComponentRow>> installedRows;
        readonly Action<PopularModEntry> installAction;
        readonly Action<string> log;

        WrapPanel modeBar;
        StackPanel listPanel;
        TextBlock statusText, sourceBadge;
        Button refreshBtn;
        ProgressBar loading;
        readonly Dictionary<string, Button> modeButtons = new Dictionary<string, Button>();
        public string CurrentMode { get; private set; }
        public PopularResult CurrentResult { get; private set; }
        public int RenderedCount { get; private set; }
        public readonly List<Button> InstallButtonsForTest = new List<Button>();
        public readonly List<string> InstallLabelsForTest = new List<string>();
        int loadSeq = 0;
        public bool LastLoadFinishedForTest = false;

        public IEnumerable<string> Modes { get { return Smash ? PopularModsV1421.SmashModes : PopularModsV1421.SwitchModes; } }
        public string SourceBadgeTextForTest { get { return sourceBadge != null ? sourceBadge.Text : ""; } }
        public string StatusTextForTest { get { return statusText != null ? statusText.Text : ""; } }

        public PopularModsDialog(Window owner, bool smash, Func<List<ComponentRow>> installedRows, Action<PopularModEntry> installAction, Action<string> log)
        {
            Owner = owner;
            Smash = smash;
            this.installedRows = installedRows;
            this.installAction = installAction;
            this.log = log ?? (s => { });
            Title = smash ? "Popular Smash Mods — live from GameBanana" : "Popular Switch Mods — live from GitHub";
            Width = 1040; Height = 720; MinWidth = 820; MinHeight = 480;
            Background = Bg; Foreground = Fg;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            BuildUi();
            CurrentMode = Modes.First();
            Loaded += (s, e) => Load(CurrentMode, false);
        }

        Button MakeBtn(string text, bool primary)
        {
            return new Button
            {
                Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 4),
                Background = primary ? Accent : Panel2, Foreground = Fg, BorderThickness = new Thickness(0), Cursor = Cursors.Hand
            };
        }

        void BuildUi()
        {
            var root = new DockPanel { Margin = new Thickness(14) };

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = true };
            var title = new TextBlock { Text = Smash ? "🔥 Popular Smash Mods" : "🔥 Popular Switch Mods", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center };
            var sub = new TextBlock { Text = Smash ? "Live Top 20 Super Smash Bros. Ultimate mods from GameBanana" : "Live Top 20 Switch homebrew, overlays, sysmodules & CFW from GitHub", Foreground = Muted, FontSize = 12 };
            var titleStack = new StackPanel();
            titleStack.Children.Add(title); titleStack.Children.Add(sub);
            head.Children.Add(titleStack);
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = true };
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            refreshBtn = MakeBtn("⟳ Refresh", false);
            refreshBtn.ToolTip = "Fetch the live list again (ignores the session cache).";
            refreshBtn.Click += (s, e) => Load(CurrentMode, true);
            var close = MakeBtn("Close", false);
            close.Click += (s, e) => Close();
            right.Children.Add(refreshBtn); right.Children.Add(close);
            DockPanel.SetDock(right, Dock.Right);
            bar.Children.Add(right);
            modeBar = new WrapPanel();
            foreach (var m in Modes)
            {
                string mode = m;
                var b = MakeBtn(mode, false);
                b.Click += (s, e) => Load(mode, false);
                modeButtons[mode] = b;
                modeBar.Children.Add(b);
            }
            bar.Children.Add(modeBar);
            DockPanel.SetDock(bar, Dock.Top);
            root.Children.Add(bar);

            var statusRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = true };
            sourceBadge = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(sourceBadge, Dock.Left);
            statusRow.Children.Add(sourceBadge);
            loading = new ProgressBar { Width = 120, Height = 6, IsIndeterminate = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(loading, Dock.Left);
            statusRow.Children.Add(loading);
            statusText = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            statusRow.Children.Add(statusText);
            DockPanel.SetDock(statusRow, Dock.Top);
            root.Children.Add(statusRow);

            listPanel = new StackPanel();
            var scroll = new ScrollViewer { Content = listPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            root.Children.Add(scroll);
            Content = root;
        }

        void HighlightModes()
        {
            foreach (var kv in modeButtons)
            {
                bool on = kv.Key == CurrentMode;
                kv.Value.Background = on ? Accent : Panel2;
                kv.Value.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        public void Load(string mode, bool forceRefresh)
        {
            CurrentMode = mode;
            HighlightModes();
            int seq = ++loadSeq;
            LastLoadFinishedForTest = false;
            var cached = forceRefresh ? null : PopularModsV1421.GetCached(Smash, mode);
            if (cached != null) { Apply(cached, true); LastLoadFinishedForTest = true; return; }
            loading.Visibility = Visibility.Visible;
            statusText.Text = "Loading live " + (Smash ? "GameBanana" : "GitHub") + " list (" + mode + ")…";
            sourceBadge.Text = "";
            refreshBtn.IsEnabled = false;
            bool smash = Smash;
            Task.Run(() =>
            {
                PopularResult res = smash ? PopularModsV1421.FetchSmash(mode, forceRefresh) : PopularModsV1421.FetchSwitch(mode, forceRefresh);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (seq != loadSeq) return;
                    loading.Visibility = Visibility.Collapsed;
                    refreshBtn.IsEnabled = true;
                    Apply(res, false);
                    LastLoadFinishedForTest = true;
                    if (res.Ok) EnrichAsync(res, seq);
                }));
            });
        }

        // Background enrichment: GameBanana ProfilePage (downloads + Wi-Fi Safe flag) / GitHub latest release tag.
        void EnrichAsync(PopularResult res, int seq)
        {
            var items = res.Items.ToList();
            bool smash = Smash;
            Task.Run(() =>
            {
                foreach (var e in items)
                {
                    try
                    {
                        if (smash)
                        {
                            string json = PopularModsV1421.HttpGet(PopularModsV1421.GbProfileUrl(e), false);
                            PopularModsV1421.ApplyGbProfile(e, json);
                        }
                        else if (e.LatestTag.Length == 0) e.LatestTag = PopularModsV1421.LatestReleaseTag(e.Repo);
                    }
                    catch { }
                    Dispatcher.BeginInvoke(new Action(() => { if (seq == loadSeq && CurrentResult == res) Render(res); }));
                }
            });
        }

        void Apply(PopularResult res, bool fromCache)
        {
            CurrentResult = res;
            if (res == null || !res.Ok)
            {
                listPanel.Children.Clear();
                RenderedCount = 0;
                sourceBadge.Text = "Unavailable";
                sourceBadge.Foreground = Muted;
                string msg = (res != null && res.Error.Length > 0 ? res.Error : "No popular mods available.") + "  Check your internet connection and click Refresh.";
                statusText.Text = msg;
                listPanel.Children.Add(new TextBlock { Text = msg, Foreground = Muted, Margin = new Thickness(8, 20, 8, 8), TextWrapping = TextWrapping.Wrap, FontSize = 14 });
                return;
            }
            if (res.Source == "live") { sourceBadge.Text = fromCache ? "● Live (cached this session)" : "● Live"; sourceBadge.Foreground = Green; }
            else if (res.Source == "cached") { sourceBadge.Text = "● Cached fallback"; sourceBadge.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23)); }
            else { sourceBadge.Text = "● Curated fallback"; sourceBadge.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23)); }
            statusText.Text = CurrentMode + " · " + res.Items.Count + " mods · " + res.Note + " · fetched " + res.FetchedAt.ToString("HH:mm");
            Render(res);
            log("Popular Mods (" + (Smash ? "Smash" : "Switch") + ", " + CurrentMode + "): " + res.Items.Count + " entries, source=" + res.Source + ".");
        }

        public void RefreshInstalledBadges() { if (CurrentResult != null && CurrentResult.Ok) Render(CurrentResult); }

        void Render(PopularResult res)
        {
            listPanel.Children.Clear();
            InstallButtonsForTest.Clear(); InstallLabelsForTest.Clear();
            var rows = installedRows != null ? (installedRows() ?? new List<ComponentRow>()) : new List<ComponentRow>();
            foreach (var e in res.Items)
            {
                e.Installed = Smash ? PopularModsV1421.IsInstalledSmash(e, rows) : PopularModsV1421.IsInstalledSwitch(e, rows);
                listPanel.Children.Add(MakeCard(e));
            }
            RenderedCount = res.Items.Count;
        }

        Border MakeCard(PopularModEntry e)
        {
            var card = new Border { Background = CardBg, BorderBrush = CardBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(8) };
            var row = new DockPanel { LastChildFill = true };

            var rank = new TextBlock { Text = "#" + e.Rank, Width = 34, Foreground = Muted, FontWeight = FontWeights.Bold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rank, Dock.Left);
            row.Children.Add(rank);

            if (Smash)
            {
                var img = new Image { Stretch = Stretch.UniformToFill };
                var thumb = new Border { Width = 96, Height = 54, CornerRadius = new CornerRadius(4), Background = Panel2, BorderBrush = CardBorder, BorderThickness = new Thickness(1), ClipToBounds = true, Margin = new Thickness(0, 0, 10, 0), Child = img, Cursor = Cursors.Hand, ToolTip = ImageLightbox.ExpandTooltip };
                thumb.Clip = new RectangleGeometry(new Rect(0, 0, 94, 52), 3, 3);
                var ee = e;
                ImageLightbox.AttachExpand(thumb, () => ee.Name, () => ee.ThumbnailUrl, () => img.Source);
                LoadThumbAsync(e.ThumbnailUrl, img);
                DockPanel.SetDock(thumb, Dock.Left);
                row.Children.Add(thumb);
            }
            else
            {
                var icon = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = Panel2, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = "★", Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xC5, 0x23)), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                DockPanel.SetDock(icon, Dock.Left);
                row.Children.Add(icon);
            }

            // Right side actions
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var open = MakeBtn("🌐", false);
            open.ToolTip = "Open in browser: " + e.PageUrl;
            open.Padding = new Thickness(8, 4, 8, 4);
            string url = e.PageUrl;
            open.Click += (s, ev) => BrowserLinks.Open(url);
            actions.Children.Add(open);
            var inst = MakeBtn(e.Installed ? "Installed" : "Install", !e.Installed);
            inst.MinWidth = 84;
            inst.FontWeight = FontWeights.SemiBold;
            inst.Margin = new Thickness(0, 0, 0, 4);
            var entry = e;
            if (e.Installed)
            {
                inst.Background = new SolidColorBrush(Color.FromArgb(90, 0x38, 0xC1, 0x72));
                inst.ToolTip = "Already on the Switch / SD card. Click to reinstall or update through the normal install pipeline.";
            }
            else inst.ToolTip = "Install using the existing " + (Smash ? "GameBanana install flow (Wi-Fi safety + conflict warnings)" : "GitHub install flow (Online Risk warning)") + ".";
            inst.Click += (s, ev) => { if (installAction != null) installAction(entry); RefreshInstalledBadges(); };
            actions.Children.Add(inst);
            InstallButtonsForTest.Add(inst);
            InstallLabelsForTest.Add(Convert.ToString(inst.Content));
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nameRow = new WrapPanel();
            nameRow.Children.Add(new TextBlock { Text = e.Name, Foreground = Fg, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 8, 0) });
            nameRow.Children.Add(Badge(e.SafetyLabel, SafetyClassifier.BrushForLevel(e.SafetyLevel), e.SafetyReason));
            if (e.Installed) nameRow.Children.Add(Badge("Installed", Green, "Already present on the Switch / SD card"));
            if (Smash && e.Period.Length > 0) nameRow.Children.Add(Badge("Top: " + e.Period, Muted, "GameBanana Top Subs period"));
            info.Children.Add(nameRow);

            var meta = new List<string>();
            if (Smash)
            {
                if (e.Author.Length > 0) meta.Add("by " + e.Author);
                if (e.Category.Length > 0) meta.Add(e.Category);
                meta.Add("♥ " + PopularModsV1421.FormatCount(e.Likes));
                meta.Add("👁 " + PopularModsV1421.FormatCount(e.Views));
                if (e.Downloads >= 0) meta.Add("⬇ " + PopularModsV1421.FormatCount(e.Downloads));
            }
            else
            {
                meta.Add(e.Repo);
                if (e.Category.Length > 0) meta.Add(e.Category);
                meta.Add("★ " + PopularModsV1421.FormatCount(e.Stars));
                if (e.LatestTag.Length > 0) meta.Add("Latest " + e.LatestTag);
            }
            if (e.Updated.HasValue) meta.Add("Updated " + e.Updated.Value.ToLocalTime().ToString("yyyy-MM-dd"));
            info.Children.Add(new TextBlock { Text = string.Join("  ·  ", meta.ToArray()), Foreground = Muted, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!Smash && e.Description.Length > 0)
                info.Children.Add(new TextBlock { Text = e.Description, Foreground = Fg, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0.85 });
            row.Children.Add(info);
            card.Child = row;
            return card;
        }

        static Border Badge(string text, Brush color, string tip)
        {
            var b = new Border { BorderBrush = color, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = string.IsNullOrEmpty(tip) ? null : tip };
            b.Child = new TextBlock { Text = text, Foreground = color, FontSize = 11, FontWeight = FontWeights.SemiBold };
            return b;
        }

        static readonly Dictionary<string, BitmapSource> ThumbCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        void LoadThumbAsync(string url, Image img)
        {
            if (string.IsNullOrEmpty(url) || GbThumbnails.DisableLoading) return;
            BitmapSource cached;
            lock (ThumbCache) ThumbCache.TryGetValue(url, out cached);
            if (cached != null) { img.Source = cached; return; }
            Task.Run(() =>
            {
                try
                {
                    byte[] bytes = GbThumbnails.DownloadHook != null ? GbThumbnails.DownloadHook(url) : Download(url);
                    if (bytes == null || bytes.Length == 0) return;
                    var bmp = GbThumbnails.Decode(bytes);
                    if (bmp == null) return;
                    lock (ThumbCache) ThumbCache[url] = bmp;
                    Dispatcher.BeginInvoke(new Action(() => img.Source = bmp));
                }
                catch { }
            });
        }

        static byte[] Download(string url)
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 12000;
            using (var resp = req.GetResponse())
            using (var ms = new System.IO.MemoryStream())
            {
                resp.GetResponseStream().CopyTo(ms);
                return ms.ToArray();
            }
        }
    }
}
