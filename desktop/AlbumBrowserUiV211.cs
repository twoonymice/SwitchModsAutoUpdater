// v2.1.1: "Switch Album / Replays" button (both Hardware Mode pages) and the Explorer-style browser window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Button albumBtnV211;

        internal Button BuildAlbumButtonV211()
        {
            albumBtnV211 = MakeButton(AlbumBrowserV211.ButtonLabel, false, (s, e) => OpenAlbumBrowserV211());
            albumBtnV211.Tag = "SwitchAlbumReplaysV211";
            StyleAlbumButtonCaramelV214(albumBtnV211);   // v2.1.4 (Eric): deep caramel Switch Album / Replays button
            AddAlbumCameraIconV215(albumBtnV211);   // v2.1.8 (Eric): white vector 3-card photo fan icon right before "Switch Album / Replays"
            albumBtnV211.ToolTip = "Browse your Switch Album screenshots and clips, converted Smash replay videos, and JKSV / Checkpoint Smash save backups. Works over SD Card, USB Bridge, MTP and Wi-Fi FTP, and in Emulator Mode (emulator screenshots, virtual SD album and local emulator Smash saves).";
            SyncAlbumButtonV211();
            return albumBtnV211;
        }

        internal void SyncAlbumButtonV211()
        {
            if (albumBtnV211 == null) return;
            albumBtnV211.Visibility = Visibility.Visible;   // v2.1.2: shown on both pages in Hardware Mode and Emulator Mode
            albumBtnV211.IsEnabled = true;
        }

        public Button AlbumButtonForTestV211 { get { return albumBtnV211; } }

        // v2.1.4 (Eric): rich deep caramel style for Switch Album / Replays on both pages and both modes.
        static readonly Brush AlbumCaramelBgV214 = FrozenAlbumBrushV214(0xA6, 0x63, 0x26);
        static readonly Brush AlbumCaramelHoverV214 = FrozenAlbumBrushV214(0xBD, 0x75, 0x34);
        static readonly Brush AlbumCaramelBorderV214 = FrozenAlbumBrushV214(0xD4, 0x93, 0x54);
        static Brush FrozenAlbumBrushV214(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        internal static Brush AlbumCaramelBgForTestV214 { get { return AlbumCaramelBgV214; } }

        static void StyleAlbumButtonCaramelV214(Button b)
        {
            if (b == null) return;
            b.Background = AlbumCaramelBgV214;
            b.Foreground = Brushes.White;
            b.BorderBrush = AlbumCaramelBorderV214;
            b.BorderThickness = new Thickness(1);
            b.FontWeight = FontWeights.SemiBold;
            b.MouseEnter += delegate { if (b.IsEnabled) b.Background = AlbumCaramelHoverV214; };
            b.MouseLeave += delegate { b.Background = AlbumCaramelBgV214; };
            b.IsEnabledChanged += delegate { b.Background = AlbumCaramelBgV214; };
        }

        // v2.1.8 (Eric): Option A "3-Card Classic Fan" replaces the white camera icon on Switch Album / Replays.
        // Left back card (-18 deg, white at 65% opacity), right back card (+16 deg, white at 75% opacity), and a crisp
        // upright front photo card (pure white frame with mountain peaks + sun dot). Pure WPF vector geometry, so it renders
        // identically at every Windows DPI and never depends on emoji fonts. The same single button instance is used on
        // Switch Mods and Smash Mods in Hardware Mode and Emulator Mode, so the icon appears everywhere the button does.
        FrameworkElement albumCameraIconV215;
        public FrameworkElement AlbumCameraIconForTestV215 { get { return albumCameraIconV215; } }

        static System.Windows.Shapes.Path MakeAlbumFanCardV218(Geometry g, double opacity, string tag)
        {
            // v2.1.9: path slot matches the wide 20x16 canvas so the larger fan is not clipped.
            return new System.Windows.Shapes.Path { Data = g, Fill = Brushes.White, Opacity = opacity, Width = 20, Height = 16, Stretch = Stretch.None, SnapsToDevicePixels = true, Tag = tag };
        }

        static FrameworkElement MakeAlbumCameraIconV215()
        {
            // v2.1.9 (Eric): the 2.1.8 fan only spanned y = 4.3..11.8 of a 16x16 canvas inside a 14x14 Viewbox,
            // so it drew about 6.5 px tall. The fan now fills a 20x16 canvas, shown in a 19x15 Viewbox.
            // Height 15 stays within the text line, so the Switch Album / Replays button keeps the Row 2 height.
            var canvas = new Canvas { Width = 20, Height = 16, SnapsToDevicePixels = true, Tag = "AlbumPhotoFanCanvasV218" };

            // Left tilted back card (-18 deg), bold rectangle peeking out on the left (x 1.4..5.4, y 2.2..13.8).
            var left = MakeAlbumFanCardV218(new RectangleGeometry(new Rect(1.4, 2.2, 4.0, 11.6), 0.45, 0.45), 0.65, "AlbumPhotoFanLeftV218");
            left.RenderTransform = new RotateTransform(-18, 3.4, 13.8);
            canvas.Children.Add(left);

            // Right tilted back card (+16 deg), bold rectangle peeking out on the right (x 14.6..18.6, y 2.2..13.8).
            var right = MakeAlbumFanCardV218(new RectangleGeometry(new Rect(14.6, 2.2, 4.0, 11.6), 0.45, 0.45), 0.75, "AlbumPhotoFanRightV218");
            right.RenderTransform = new RotateTransform(16, 16.6, 13.8);
            canvas.Children.Add(right);

            // Upright front photo card: pure-white frame x 4.4..15.6, y 1.8..14.2, about 1.4 units thick,
            // with bold mountain peaks and a sun dot inside the photo window.
            var outer = new RectangleGeometry(new Rect(4.4, 1.8, 11.2, 12.4), 0.55, 0.55);
            var inner = new RectangleGeometry(new Rect(5.8, 3.2, 8.4, 9.6));
            Geometry front = new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner);
            front = new CombinedGeometry(GeometryCombineMode.Union, front, Geometry.Parse("M5.8,12.8 L8.4,8.2 L9.7,10.0 L11.5,7.4 L14.2,12.8 Z"));
            front = new CombinedGeometry(GeometryCombineMode.Union, front, new EllipseGeometry(new Point(12.3, 5.3), 1.15, 1.15));
            front.Freeze();
            canvas.Children.Add(MakeAlbumFanCardV218(front, 1.0, "AlbumPhotoFanFrontV218"));

            return new Viewbox { Width = 19, Height = 15, Child = canvas, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true, Tag = "AlbumPhotoFanIconV218" };
        }

        void AddAlbumCameraIconV215(Button b)
        {
            if (b == null) return;
            string label = b.Content as string;
            if (label == null) label = AlbumBrowserV211.ButtonLabel;
            albumCameraIconV215 = MakeAlbumCameraIconV215();
            albumCameraIconV215.Margin = new Thickness(-3, 0, 8, 0);   // v2.1.7 (Eric): nudge icon left so it looks centered; v2.1.9 right gap 8 keeps spacing before the label crisp
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Tag = "AlbumButtonContentV215" };
            sp.Children.Add(albumCameraIconV215);
            sp.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Tag = "AlbumButtonLabelV215" });
            b.Content = sp;
        }

        // v2.1.5: label text of the album button, whether its content is a plain string or the icon + label panel.
        public static string AlbumButtonLabelTextV215(Button b)
        {
            if (b == null) return "";
            var s = b.Content as string;
            if (s != null) return s;
            var p = b.Content as Panel;
            if (p != null) foreach (var ch in p.Children) { var tb = ch as TextBlock; if (tb != null) return tb.Text ?? ""; }
            return Convert.ToString(b.Content);
        }

        internal void OpenAlbumBrowserV211()
        {
            try
            {
                string profile = "";
                try { if (profilesV190 != null && profilesV190.Active != null) profile = profilesV190.Active.Name ?? ""; } catch { }
                string user = "";
                try
                {
                    var pick = ArcPresetReader.PickChoice(ArcPresetReader.LastChoices, ArcPresetReader.SelectedChoiceKey);
                    if (pick != null) user = !string.IsNullOrEmpty(pick.NicknameV202) ? pick.NicknameV202 : (pick.UserLabelV202 ?? "");
                }
                catch { }
                string mode = scanModeOverride;
                AlbumSourceOpenerV211 opener;
                if (EmulatorModeV200.On)
                {
                    // v2.1.2: Emulator Mode reads the active emulator's folders directly from disk.
                    var target = EmulatorModeV200.Active;
                    opener = delegate(out string kind) { kind = "emulator"; return target == null ? null : new EmulatorAlbumFsV212(target); };
                }
                else
                {
                    opener = delegate(out string kind)
                    {
                        var log = new List<string>();
                        return SwitchScanner.OpenSource(AppSettings.Load(), mode, log, out kind);
                    };
                }
                var win = new AlbumBrowserWindowV211(this, opener, profile, user, AppendLog);
                win.Show();
            }
            catch (Exception ex) { AppendLog("Could not open Switch Album / Replays: " + ex.Message); }
        }
    }

    public delegate ISwitchFs AlbumSourceOpenerV211(out string kind);

    public sealed partial class AlbumBrowserWindowV211 : Window
    {
        static readonly Brush Bg = Frozen(0x16, 0x19, 0x22);
        static readonly Brush PanelBg = Frozen(0x1C, 0x22, 0x30);
        static readonly Brush RowBg = Frozen(0x1A, 0x1F, 0x2B);
        static readonly Brush AltBg = Frozen(0x1E, 0x24, 0x32);
        static readonly Brush Edge = Frozen(0x3A, 0x45, 0x5C);
        static readonly Brush Fg = Frozen(0xE8, 0xEE, 0xF8);
        static readonly Brush MutedFg = Frozen(0x9A, 0xA4, 0xB8);
        static readonly Brush AccentBg = Frozen(0x2F, 0x6F, 0xDB);
        static readonly Brush SelBg = Frozen(0x24, 0x32, 0x47);
        static readonly Brush SmashFg = Frozen(0xF6, 0xC4, 0x5A);

        static Brush Frozen(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }

        readonly AlbumSourceOpenerV211 opener;
        readonly Action<string> log;
        readonly string profileName, activeUser;
        ISwitchFs fs;
        string connLabel = "Not connected";
        List<AlbumEntryV211> all = new List<AlbumEntryV211>();
        bool replayTab;
        string sortKey = "Date";
        bool sortAsc;
        string lastDownloadDir = "";
        bool busy;
        int scanGeneration;

        readonly Button tabAlbum, tabReplays;
        readonly ComboBox mediaBox, dateBox, userBox;
        readonly TextBlock userLabel, headerText, noteText, statusText, previewInfo, previewHint;
        readonly TextBox searchBox;
        readonly DataGrid grid;
        readonly Image previewImage;
        readonly Button loadPreviewBtn, openBtn, saveBtn, explorerBtn, refreshBtn, selectAllBtn;
        readonly Dictionary<string, DataGridColumn> columns = new Dictionary<string, DataGridColumn>();
        readonly Dictionary<string, string> columnTitles = new Dictionary<string, string>();

        public DataGrid GridForTest { get { return grid; } }
        public string StatusForTest { get { return statusText.Text; } }
        public List<AlbumEntryV211> AllForTest { get { return all; } }

        public AlbumBrowserWindowV211(Window owner, AlbumSourceOpenerV211 opener_, string profileName_, string activeUser_, Action<string> log_)
        {
            opener = opener_;
            log = log_ ?? delegate(string s) { };
            profileName = profileName_ ?? "";
            activeUser = activeUser_ ?? "";
            Title = AlbumBrowserV211.WindowTitle;
            Background = Bg;
            Foreground = Fg;
            Width = 1060; Height = 590;
            MinWidth = 820; MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            if (owner != null && owner.IsVisible) { Owner = owner; try { Icon = owner.Icon; } catch { } }
            try { ComboThemeV1424.ApplyToWindow(this); } catch { }

            var root = new DockPanel { Margin = new Thickness(12) };

            // Header: title + connection + active user / profile
            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            head.Children.Add(new TextBlock { Text = AlbumBrowserV211.WindowTitle, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Fg });
            headerText = new TextBlock { Text = "Connection: checking…", FontSize = 12, Foreground = MutedFg, Margin = new Thickness(0, 2, 0, 0) };
            head.Children.Add(headerText);
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            // Tabs
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            tabAlbum = MakeBtn("Switch Album", true);
            tabReplays = MakeBtn("Smash Replays", false);
            tabAlbum.Click += (s, e) => SetTab(false);
            tabReplays.Click += (s, e) => SetTab(true);
            tabs.Children.Add(tabAlbum);
            tabs.Children.Add(tabReplays);
            DockPanel.SetDock(tabs, Dock.Top);
            root.Children.Add(tabs);

            // Filter row
            var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            filters.Children.Add(Lbl("Search:"));
            searchBox = new TextBox { Width = 190, Height = 24, Background = PanelBg, Foreground = Fg, BorderBrush = Edge, CaretBrush = Fg, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 2), ToolTip = "Filter by date, file name, folder or user profile." };
            searchBox.TextChanged += (s, e) => Refill();
            filters.Children.Add(searchBox);
            filters.Children.Add(Lbl("Show:"));
            mediaBox = Combo(new[] { "All", "Pictures Only (.jpg / .png)", "Videos Only (.mp4)" }, 160);
            mediaBox.SelectionChanged += (s, e) => Refill();
            filters.Children.Add(mediaBox);
            filters.Children.Add(Lbl("Date:"));
            dateBox = Combo(new[] { "All Dates", "Today", "Last 7 Days", "Last 30 Days", "This Year" }, 110);
            dateBox.SelectionChanged += (s, e) => Refill();
            filters.Children.Add(dateBox);
            userLabel = Lbl("User:");
            filters.Children.Add(userLabel);
            userBox = Combo(new[] { "All Users" }, 130);
            userBox.SelectionChanged += (s, e) => Refill();
            filters.Children.Add(userBox);
            DockPanel.SetDock(filters, Dock.Top);
            root.Children.Add(filters);

            // Info note
            noteText = new TextBlock { Text = AlbumBrowserV211.InfoNote, FontSize = 11, Foreground = MutedFg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(noteText, Dock.Top);
            root.Children.Add(noteText);

            // Bottom: buttons + status bar
            statusText = new TextBlock { Text = "", FontSize = 11.5, Foreground = MutedFg, Margin = new Thickness(2, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            DockPanel.SetDock(statusText, Dock.Bottom);
            root.Children.Add(statusText);
            var btns = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            openBtn = MakeBtn("Open / View", true);
            saveBtn = MakeBtn("Save to PC…", false);
            explorerBtn = MakeBtn("Open in Explorer", false);
            selectAllBtn = MakeBtn("Select All", false);
            refreshBtn = MakeBtn("Refresh", false);
            var closeBtn = MakeBtn("Close", false);
            openBtn.Click += (s, e) => OpenSelected();
            saveBtn.Click += (s, e) => SaveSelected();
            explorerBtn.Click += (s, e) => OpenInExplorer();
            selectAllBtn.Click += (s, e) => { grid.SelectAll(); SyncGallerySelectionV216(); };
            refreshBtn.Click += (s, e) => StartScan();
            closeBtn.Click += (s, e) => Close();
            foreach (var b in new[] { openBtn, saveBtn, explorerBtn, selectAllBtn, refreshBtn, closeBtn }) btns.Children.Add(b);
            DockPanel.SetDock(btns, Dock.Bottom);
            root.Children.Add(btns);

            // Right preview & details pane
            var pane = new Border { Width = 270, Background = PanelBg, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8) };
            var paneStack = new DockPanel();
            var paneTitle = new TextBlock { Text = "Preview & Details", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(paneTitle, Dock.Top);
            paneStack.Children.Add(paneTitle);
            var imgHost = new Border { Height = 170, Background = Bg, BorderBrush = Edge, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 6) };
            var imgGrid = new Grid();
            previewImage = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(2) };
            previewHint = new TextBlock { Text = "Select an item", Foreground = MutedFg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(6) };
            loadPreviewBtn = MakeBtn("Load Preview", false);
            loadPreviewBtn.HorizontalAlignment = HorizontalAlignment.Center;
            loadPreviewBtn.VerticalAlignment = VerticalAlignment.Bottom;
            loadPreviewBtn.Margin = new Thickness(0, 0, 0, 8);
            loadPreviewBtn.Visibility = Visibility.Collapsed;
            loadPreviewBtn.Click += (s, e) => LoadPreview(Selected().FirstOrDefault(), true);
            imgGrid.Children.Add(previewImage);
            imgGrid.Children.Add(previewHint);
            imgGrid.Children.Add(loadPreviewBtn);
            imgHost.Child = imgGrid;
            DockPanel.SetDock(imgHost, Dock.Top);
            paneStack.Children.Add(imgHost);
            BuildVideoPreviewV2122(imgGrid, paneStack);
            previewInfo = new TextBlock { Text = "", FontSize = 11.5, Foreground = Fg, TextWrapping = TextWrapping.Wrap };
            paneStack.Children.Add(new ScrollViewer { Content = previewInfo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            pane.Child = paneStack;
            DockPanel.SetDock(pane, Dock.Right);
            root.Children.Add(pane);

            // Grid
            grid = new DataGrid
            {
                AutoGenerateColumns = false, IsReadOnly = true, Background = RowBg, Foreground = Fg,
                BorderBrush = Edge, BorderThickness = new Thickness(1), RowBackground = RowBg, AlternatingRowBackground = AltBg,
                HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.None,
                CanUserAddRows = false, CanUserSortColumns = false, SelectionMode = DataGridSelectionMode.Extended,
                SelectionUnit = DataGridSelectionUnit.FullRow, RowHeight = 24, EnableRowVirtualization = true,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            grid.Resources.Add(SystemColors.HighlightBrushKey, SelBg);
            grid.Resources.Add(SystemColors.HighlightTextBrushKey, Fg);
            grid.Resources.Add(SystemColors.InactiveSelectionHighlightBrushKey, SelBg);
            grid.Resources.Add(SystemColors.InactiveSelectionHighlightTextBrushKey, Fg);
            var hs = new Style(typeof(DataGridColumnHeader));
            hs.Setters.Add(new Setter(Control.BackgroundProperty, PanelBg));
            hs.Setters.Add(new Setter(Control.ForegroundProperty, Fg));
            hs.Setters.Add(new Setter(Control.BorderBrushProperty, Edge));
            hs.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
            hs.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
            hs.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            hs.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
            hs.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            grid.ColumnHeaderStyle = hs;
            var cs = new Style(typeof(DataGridCell));
            cs.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            cs.Setters.Add(new Setter(Control.ForegroundProperty, Fg));
            grid.CellStyle = cs;
            AddCol("Name", "Name", "Name", 230);
            AddCol("Date", "Date Taken", "DateText", 120);
            AddCol("Type", "Type", "TypeLabel", 160);
            AddCol("Size", "Size", "SizeText", 70);
            AddCol("Location", "Location/Source", "LocationText", new DataGridLength(1, DataGridLengthUnitType.Star));
            grid.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnHeaderClick));
            grid.SelectionChanged += (s, e) => { UpdateStatus(); ShowDetails(); SyncGallerySelectionV216(); };
            grid.MouseDoubleClick += (s, e) => { if (ItemsControl.ContainerFromElement(grid, e.OriginalSource as DependencyObject) is DataGridRow) OpenSelected(); };
            grid.ContextMenu = BuildContextMenu();
            grid.LoadingRow += (s, e) =>
            {
                // Highlight dumped saves that belong to the active Switch user.
                var it = e.Row.Item as AlbumEntryV211;
                bool mine = it != null && it.Kind == AlbumKindV211.DumpedSave && activeUser.Length > 0 && string.Equals(it.User, activeUser, StringComparison.OrdinalIgnoreCase);
                e.Row.FontWeight = mine ? FontWeights.Bold : FontWeights.Normal;
                if (mine) e.Row.Foreground = SmashFg; else e.Row.ClearValue(Control.ForegroundProperty);
            };
            // v2.1.6: Gallery / Details host (Gallery by default, persisted).
            var listHostV216 = new Grid();
            listHostV216.Children.Add(grid);
            root.Children.Add(listHostV216);
            InitAlbumGalleryV216(filters, listHostV216);

            Content = root;
            UpdateHeaders();
            SetTab(false);
            Loaded += (s, e) => StartScan();
        }

        static TextBlock Lbl(string t)
        {
            return new TextBlock { Text = t, Foreground = MutedFg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 2) };
        }

        static ComboBox Combo(string[] items, double w)
        {
            var c = new ComboBox { Width = w, Height = 24, Margin = new Thickness(0, 0, 10, 2) };
            foreach (var i in items) c.Items.Add(i);
            c.SelectedIndex = 0;
            try { ComboThemeV1424.ApplyToCombo(c); } catch { }
            return c;
        }

        Button MakeBtn(string text, bool primary)
        {
            return new Button
            {
                Content = text, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(11, 4, 11, 4), Foreground = Fg,
                Background = primary ? AccentBg : PanelBg, BorderBrush = Edge, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
        }

        void AddCol(string key, string title, string path, DataGridLength width)
        {
            var c = new DataGridTextColumn { Header = title, Binding = new Binding(path), Width = width, IsReadOnly = true };
            columns[key] = c;
            columnTitles[key] = title;
            grid.Columns.Add(c);
        }

        ContextMenu BuildContextMenu()
        {
            var cm = new ContextMenu();
            var open = new MenuItem { Header = "Open" };
            open.Click += (s, e) => OpenSelected();
            var save = new MenuItem { Header = "Save Selected to PC…" };
            save.Click += (s, e) => SaveSelected();
            var copy = new MenuItem { Header = "Copy Switch Path" };
            copy.Click += (s, e) => CopyPaths();
            var expl = new MenuItem { Header = "Open in Windows Explorer" };
            expl.Click += (s, e) => OpenInExplorer();
            cm.Items.Add(open); cm.Items.Add(save); cm.Items.Add(copy); cm.Items.Add(expl);
            cm.Opened += (s, e) => { expl.Visibility = AlbumBrowserV211.IsLocalFs(fs) ? Visibility.Visible : Visibility.Collapsed; };
            return cm;
        }

        void OnHeaderClick(object sender, RoutedEventArgs e)
        {
            var h = e.OriginalSource as DataGridColumnHeader;
            if (h == null || h.Column == null) return;
            foreach (var kv in columns)
            {
                if (!ReferenceEquals(kv.Value, h.Column)) continue;
                if (sortKey == kv.Key) sortAsc = !sortAsc;
                else { sortKey = kv.Key; sortAsc = kv.Key != "Date"; }
                UpdateHeaders();
                Refill();
                return;
            }
        }

        void UpdateHeaders()
        {
            foreach (var kv in columns)
                kv.Value.Header = columnTitles[kv.Key] + (sortKey == kv.Key ? (sortAsc ? "  ▲" : "  ▼") : "");
        }

        void SetTab(bool replays)
        {
            replayTab = replays;
            tabAlbum.Background = replays ? PanelBg : AccentBg;
            tabReplays.Background = replays ? AccentBg : PanelBg;
            mediaBox.IsEnabled = !replays;
            UpdateUserBox();
            Refill();
        }

        void UpdateUserBox()
        {
            var users = AlbumBrowserV211.SaveUsers(all);
            bool show = replayTab && users.Count > 0;
            userLabel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            userBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            string prev = Convert.ToString(userBox.SelectedItem);
            userBox.Items.Clear();
            userBox.Items.Add("All Users");
            foreach (var u in users) userBox.Items.Add(u);
            int idx = 0;
            for (int i = 0; i < userBox.Items.Count; i++) if (string.Equals(Convert.ToString(userBox.Items[i]), prev, StringComparison.OrdinalIgnoreCase)) idx = i;
            userBox.SelectedIndex = idx;
        }

        string MediaKey()
        {
            int i = mediaBox.SelectedIndex;
            return i == 1 ? "Pictures" : i == 2 ? "Videos" : "All";
        }

        List<AlbumEntryV211> Selected()
        {
            return grid.SelectedItems.OfType<AlbumEntryV211>().ToList();
        }

        public void Refill()
        {
            var keep = Selected().Select(x => x.RelPath).ToList();
            string user = replayTab ? Convert.ToString(userBox.SelectedItem) : "";
            var list = AlbumBrowserV211.Filter(all, replayTab, MediaKey(), searchBox.Text, Convert.ToString(dateBox.SelectedItem), user, DateTime.Today);
            list = AlbumBrowserV211.Sort(list, sortKey, sortAsc);
            grid.ItemsSource = list;
            foreach (var it in list) if (keep.Contains(it.RelPath)) grid.SelectedItems.Add(it);
            UpdateStatus();
            ShowDetails();
            AfterRefillV216();   // v2.1.6
        }

        bool emulatorView;

        void UpdateHeaderText()
        {
            string s = "Connection: " + connLabel;
            if (activeUser.Length > 0) s += "    Switch user: " + activeUser;
            if (profileName.Length > 0) s += "    Mod Profile: " + profileName;
            headerText.Text = s;
        }

        void UpdateStatus()
        {
            var shown = (grid.ItemsSource as List<AlbumEntryV211>) ?? new List<AlbumEntryV211>();
            var sel = Selected();
            long bytes = sel.Sum(x => Math.Max(0, x.Size));
            string s = shown.Count + " item(s)";
            if (shown.Count != all.Count(x => replayTab ? x.IsReplayTab : x.IsAlbumTab)) s += " (filtered)";
            s += "    Selected: " + sel.Count + (sel.Count > 0 ? " (" + AlbumBrowserV211.FormatSize(bytes) + ")" : "");
            s += "    Connection: " + connLabel;
            if (!busy) statusText.Text = s;
        }

        void SetBusy(bool on, string text)
        {
            busy = on;
            refreshBtn.IsEnabled = !on;
            saveBtn.IsEnabled = !on;
            openBtn.IsEnabled = !on;
            if (text != null) statusText.Text = text;
            if (!on) UpdateStatus();
        }

        public void StartScan()
        {
            if (busy) return;
            int gen = ++scanGeneration;
            SetBusy(true, "Connecting…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string kind = "";
                ISwitchFs src = null;
                List<AlbumEntryV211> found = new List<AlbumEntryV211>();
                string err = "";
                try
                {
                    src = opener(out kind);
                    if (src != null)
                    {
                        try { UserNamesV202.LoadFromV202(src); } catch { }
                        found = AlbumBrowserV211.Scan(src, delegate(string p) { Dispatcher.BeginInvoke(new Action(delegate { if (gen == scanGeneration) statusText.Text = "Scanning… " + p; })); });
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (gen != scanGeneration) return;
                    fs = src;
                    connLabel = src == null ? "Not connected" : AlbumBrowserV211.ConnectionLabel(src, kind);
                    emulatorView = src is EmulatorAlbumFsV212;
                    noteText.Text = emulatorView ? AlbumBrowserV211.EmulatorInfoNote : AlbumBrowserV211.InfoNote;
                    all = found;
                    UpdateHeaderText();
                    UpdateUserBox();
                    SetBusy(false, null);
                    Refill();
                    if (src == null && kind == "emulator") statusText.Text = "No emulator is selected. Choose an emulator in Emulator Mode, then click Refresh." + (err.Length > 0 ? " (" + err + ")" : "");
                    else if (src == null) statusText.Text = "No Switch connection found. Connect the SD card, plug in USB (USB Bridge or MTP), or connect Wi-Fi FTP, then click Refresh." + (err.Length > 0 ? " (" + err + ")" : "");
                    else if (all.Count == 0 && emulatorView) statusText.Text = "No emulator screenshots, virtual SD Album files, Smash replay videos or emulator Smash saves found for " + connLabel + ".";
                    else if (all.Count == 0) statusText.Text = "No Album screenshots, clips, Smash replay videos or JKSV / Checkpoint Smash save backups found over " + connLabel + ".";
                }));
            });
        }

        void ShowDetails()
        {
            var sel = Selected();
            previewImage.Source = null;
            loadPreviewBtn.Visibility = Visibility.Collapsed;
            ResetVideoPreviewV2122();
            if (sel.Count == 0) { previewHint.Text = "Select an item"; previewHint.Visibility = Visibility.Visible; previewInfo.Text = ""; return; }
            var it = sel[0];
            string info = "Name: " + it.Name + "\nType: " + it.TypeLabel + "\nDate taken: " + (it.HasTaken ? it.DateText : "unknown")
                + "\nSize: " + it.SizeText + (it.SourceLabel.Length > 0 ? "\nSource: " + it.SourceLabel : "") + "\nSwitch path: " + it.SwitchPath;
            if (it.User.Length > 0)
            {
                info += "\nUser profile: " + it.User;
                if (activeUser.Length > 0 && string.Equals(it.User, activeUser, StringComparison.OrdinalIgnoreCase)) info += " (active Switch user)";
            }
            if (sel.Count > 1) info += "\n\n" + sel.Count + " items selected (" + AlbumBrowserV211.FormatSize(sel.Sum(x => Math.Max(0, x.Size))) + ")";
            previewInfo.Text = info;
            if (it.IsPicture) LoadPreview(it, false);
            else if (it.IsVideo) ShowVideoPreviewV2122(it);
            else { previewHint.Text = "Save data — no preview"; previewHint.Visibility = Visibility.Visible; }
        }

        void LoadPreview(AlbumEntryV211 it, bool force)
        {
            if (it == null || fs == null || !it.IsPicture) return;
            bool remote = !(fs is LocalSdFs);
            if (remote && !force && it.Size > 6 * 1024 * 1024)
            {
                previewHint.Text = "Large picture";
                previewHint.Visibility = Visibility.Visible;
                loadPreviewBtn.Visibility = Visibility.Visible;
                return;
            }
            previewHint.Text = "Loading preview…";
            previewHint.Visibility = Visibility.Visible;
            loadPreviewBtn.Visibility = Visibility.Collapsed;
            var src = fs;
            string rel = it.RelPath;
            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] data = AlbumBrowserV211.ReadAll(src, rel);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    var cur = Selected().FirstOrDefault();
                    if (cur == null || cur.RelPath != rel) return;
                    if (data == null || data.Length == 0)
                    {
                        previewHint.Text = "Preview unavailable";
                        if (remote) loadPreviewBtn.Visibility = Visibility.Visible;
                        return;
                    }
                    try
                    {
                        var bmp = new BitmapImage();
                        using (var ms = new MemoryStream(data))
                        {
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.DecodePixelWidth = 520;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                        }
                        bmp.Freeze();
                        previewImage.Source = bmp;
                        previewHint.Visibility = Visibility.Collapsed;
                        int w, h;
                        if (AlbumBrowserV211.ImageSize(data, out w, out h)) previewInfo.Text = previewInfo.Text + "\nDimensions: " + w + " × " + h;
                    }
                    catch { previewHint.Text = "Preview unavailable"; }
                }));
            });
        }

        string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "SwitchModsAutoUpdater_Album");
            Directory.CreateDirectory(d);
            return d;
        }

        void OpenSelected()
        {
            if (OpenSelectedV216()) return;   // v2.1.6: pictures -> ImageLightbox, videos -> built-in player
            var sel = Selected();
            if (sel.Count == 0 || fs == null) { statusText.Text = "Select an item to open."; return; }
            if (AlbumBrowserV211.IsLocalFs(fs))
            {
                foreach (var it in sel.Take(8))
                {
                    try { Process.Start(AlbumBrowserV211.LocalFilePath(fs, it.RelPath)); }
                    catch (Exception ex) { statusText.Text = "Could not open " + it.Name + ": " + ex.Message; }
                }
                return;
            }
            var items = sel.Take(8).ToList();
            var src = fs;
            SetBusy(true, "Downloading " + items.Count + " item(s) over " + connLabel + "…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                var paths = new List<string>();
                string err = "";
                string dir = "";
                try
                {
                    dir = TempDir();
                    foreach (var it in items)
                    {
                        string dst = AlbumBrowserV211.UniquePath(dir, AlbumBrowserV211.LocalNameFor(it));
                        string e;
                        if (AlbumBrowserV211.DownloadTo(src, it.RelPath, dst, out e)) paths.Add(dst);
                        else err = e;
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (dir.Length > 0) lastDownloadDir = dir;
                    SetBusy(false, null);
                    foreach (var p in paths) { try { Process.Start(p); } catch (Exception ex) { err = ex.Message; } }
                    if (err.Length > 0) statusText.Text = "Open failed: " + err;
                    else if (paths.Count > 0) statusText.Text = "Opened " + paths.Count + " item(s) downloaded over " + connLabel + " to " + dir + ".";
                }));
            });
        }

        void SaveSelected()
        {
            var sel = Selected();
            if (sel.Count == 0 || fs == null) { statusText.Text = "Select one or more items to save."; return; }
            string dest = "";
            using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose a PC folder to save the selected Switch Album / replay items", ShowNewFolderButton = true })
            {
                if (lastDownloadDir.Length > 0 && Directory.Exists(lastDownloadDir)) fb.SelectedPath = lastDownloadDir;
                if (fb.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                dest = fb.SelectedPath;
            }
            if (string.IsNullOrEmpty(dest)) return;
            var items = sel;
            var src = fs;
            string destDir = dest;
            SetBusy(true, "Saving 0 / " + items.Count + "…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                int ok = 0;
                var errors = new List<string>();
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    int n = i + 1;
                    Dispatcher.BeginInvoke(new Action(delegate { statusText.Text = "Saving " + n + " / " + items.Count + ": " + it.Name; }));
                    string dst = AlbumBrowserV211.UniquePath(destDir, AlbumBrowserV211.LocalNameFor(it));
                    string e;
                    if (AlbumBrowserV211.DownloadTo(src, it.RelPath, dst, out e)) ok++;
                    else errors.Add(it.Name + ": " + e);
                }
                int saved = ok;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    lastDownloadDir = destDir;
                    SetBusy(false, null);
                    statusText.Text = "Saved " + saved + " of " + items.Count + " item(s) to " + destDir + (errors.Count > 0 ? "    Failed: " + string.Join("; ", errors.Take(3).ToArray()) : "");
                    log("Switch Album / Replays: saved " + saved + " item(s) to " + destDir + " over " + connLabel + ".");
                }));
            });
        }

        void OpenInExplorer()
        {
            try
            {
                var emu = fs as EmulatorAlbumFsV212;
                if (emu != null)
                {
                    // v2.1.2: open the selected file's folder (screenshots, virtual SD album or NAND save), else the default folder.
                    var esel = Selected().FirstOrDefault();
                    if (esel != null)
                    {
                        string ef = emu.LocalPath(esel.RelPath);
                        if (ef != null && File.Exists(ef)) { Process.Start("explorer.exe", "/select,\"" + ef + "\""); return; }
                    }
                    string ed = emu.DefaultFolder(replayTab);
                    if (!string.IsNullOrEmpty(ed) && Directory.Exists(ed)) Process.Start("explorer.exe", "\"" + ed + "\"");
                    else statusText.Text = "No emulator screenshots or virtual SD Album folder found.";
                    return;
                }
                var local = fs as LocalSdFs;
                if (local != null)
                {
                    var sel = Selected().FirstOrDefault();
                    string album = Path.Combine(local.RootPath, "Nintendo\\Album");
                    if (sel != null)
                    {
                        string f = Path.Combine(local.RootPath, sel.RelPath.Replace('/', '\\'));
                        if (File.Exists(f)) { Process.Start("explorer.exe", "/select,\"" + f + "\""); return; }
                    }
                    if (Directory.Exists(album)) { Process.Start("explorer.exe", "\"" + album + "\""); return; }
                    Process.Start("explorer.exe", "\"" + local.RootPath + "\"");
                    return;
                }
                string d = lastDownloadDir;
                if (d.Length == 0 || !Directory.Exists(d)) d = TempDir();
                Process.Start("explorer.exe", "\"" + d + "\"");
            }
            catch (Exception ex) { statusText.Text = "Could not open Explorer: " + ex.Message; }
        }

        void CopyPaths()
        {
            var sel = Selected();
            if (sel.Count == 0) return;
            try { Clipboard.SetDataObject(string.Join("\r\n", sel.Select(x => x.SwitchPath).ToArray()), true); statusText.Text = "Copied " + sel.Count + " Switch path(s)."; }
            catch (Exception ex) { statusText.Text = "Could not copy: " + ex.Message; }
        }
    }
}
