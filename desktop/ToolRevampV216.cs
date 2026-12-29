// v2.1.6 (Eric): Smash Stage Mod Manager + Smash Music Tracks revamp.
// Gallery / Details toggle (Gallery by default, persisted), search, All / Enabled / Disabled / Conflicts filter,
// crisp cards with unmistakable Enabled (green) / Disabled (muted, greyed card) pills, right-side Preview & Details pane,
// double-click preview, right-click context menu and action bar (Preview Image, Open File Location, Enable / Disable, Copy Path).
// Works identically in Hardware Mode and Emulator Mode (both use the same tool dialogs over ToolSdRootV1514).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class ToolRevampV216
    {
        public static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        public static readonly Brush PanelBg = B(0x1C, 0x22, 0x30);
        public static readonly Brush CardBg = B(0x1E, 0x24, 0x32);
        public static readonly Brush CardOffBg = B(0x17, 0x1A, 0x22);
        public static readonly Brush Edge = B(0x3A, 0x45, 0x5C);
        public static readonly Brush Fg = B(0xE8, 0xEE, 0xF8);
        public static readonly Brush Muted = B(0x8A, 0x93, 0xA6);
        public static readonly Brush Accent = B(0x2F, 0x6F, 0xDB);
        public static readonly Brush SelEdge = B(0x4F, 0x8C, 0xF0);
        public static readonly Brush GreenBg = B(0x14, 0x53, 0x2D);
        public static readonly Brush GreenEdge = B(0x22, 0xC5, 0x5E);
        public static readonly Brush GreenFg = B(0x86, 0xEF, 0xAC);
        public static readonly Brush OffBg = B(0x3A, 0x3F, 0x4B);
        public static readonly Brush OffEdge = B(0x6B, 0x72, 0x80);
        public static readonly Brush OffFg = B(0xD1, 0xD5, 0xDB);
        public static readonly Brush WarnFg = B(0xFB, 0xBF, 0x24);

        public static Border StatePill(bool enabled, string tag)
        {
            return new Border
            {
                Tag = tag + (enabled ? ":enabled" : ":disabled"),
                Background = enabled ? GreenBg : OffBg,
                BorderBrush = enabled ? GreenEdge : OffEdge,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 0, 7, 1),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = enabled ? "Enabled" : "Disabled", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = enabled ? GreenFg : OffFg }
            };
        }

        public static Button ToggleButton(string text, string tag)
        {
            return new Button
            {
                Content = text, Tag = tag, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(10, 3, 10, 3), Foreground = Fg,
                Background = PanelBg, BorderBrush = Edge, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
        }

        public static void OpenInExplorer(string path, TextBlock status)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) { Process.Start("explorer.exe", "/select,\"" + path + "\""); return; }
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) { Process.Start("explorer.exe", "\"" + path + "\""); return; }
                if (status != null) status.Text = "Folder not found: " + path;
            }
            catch (Exception ex) { if (status != null) status.Text = "Could not open Explorer: " + ex.Message; }
        }

        public static void CopyText(string text, TextBlock status)
        {
            try { Clipboard.SetDataObject(text ?? "", true); if (status != null) status.Text = "Copied: " + text; }
            catch (Exception ex) { if (status != null) status.Text = "Could not copy: " + ex.Message; }
        }

        public static IEnumerable<DependencyObject> Logical(DependencyObject root)
        {
            if (root == null) yield break;
            yield return root;
            foreach (var c in LogicalTreeHelper.GetChildren(root))
            {
                var d = c as DependencyObject;
                if (d != null) foreach (var x in Logical(d)) yield return x;
            }
        }
    }

    // One revamp instance per tool dialog (stage manager or music tracks).
    public sealed partial class ToolRevampHostV216
    {
        public readonly bool Music;
        readonly Window win;
        readonly DockPanel body;
        readonly ListBox list;
        readonly TextBlock status;
        readonly Action refresh;
        readonly Action toggle;
        readonly Action preview;
        readonly Func<ListBoxItem, string> pathOf;
        readonly Func<ListBoxItem, Border> thumbFactory;

        public ScrollViewer GalleryScroll;
        public WrapPanel Gallery;
        public Grid Host;
        public Border Pane;
        public Image PaneImage;
        public TextBlock PaneHint, PaneInfo;
        public Button GalleryBtn, DetailsBtn;
        public ComboBox StateBox;
        public bool GalleryView = true;
        public bool SfxModeV217;
        public ListBox ListForTest { get { return list; } }
        public Action DoubleClickActionV2117;
        public Action PlayActionV2120;                    // v2.1.20: play in place (prev/next, Play button)
        public Action<ListBoxItem> OpenSoundsV2120;       // v2.1.20: open the per-mod sound view
        readonly Dictionary<ListBoxItem, Border> cards = new Dictionary<ListBoxItem, Border>();
        bool applying;

        public ToolRevampHostV216(bool music, Window win, DockPanel body, ListBox list, TextBlock status, Action refresh,
            Action toggle, Action preview, Func<ListBoxItem, string> pathOf, Func<ListBoxItem, Border> thumbFactory)
        {
            Music = music;
            this.win = win; this.body = body; this.list = list; this.status = status; this.refresh = refresh;
            this.toggle = toggle; this.preview = preview; this.pathOf = pathOf; this.thumbFactory = thumbFactory;
        }

        public bool PassesState(bool enabled, bool conflict)
        {
            int i = StateBox == null ? 0 : StateBox.SelectedIndex;
            if (i == 1) return enabled;
            if (i == 2) return !enabled;
            if (i == 3) return conflict;
            return true;
        }

        public void Build(Panel top, Panel btns)
        {
            GalleryBtn = ToolRevampV216.ToggleButton("Gallery", Music ? "MusicGalleryToggleV216" : "StageGalleryToggleV216");
            DetailsBtn = ToolRevampV216.ToggleButton("Details", Music ? "MusicDetailsToggleV216" : "StageDetailsToggleV216");
            GalleryBtn.ToolTip = "Gallery view: cards with preview artwork and Enabled / Disabled badges.";
            DetailsBtn.ToolTip = "Details view: compact list with Enabled / Disabled badges.";
            GalleryBtn.Click += delegate { SetView(true, true); };
            DetailsBtn.Click += delegate { SetView(false, true); };
            top.Children.Add(new TextBlock { Text = "View:", Foreground = ToolRevampV216.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 4) });
            top.Children.Add(GalleryBtn);
            top.Children.Add(DetailsBtn);
            StateBox = new ComboBox { Width = 110, Margin = new Thickness(4, 0, 6, 4), Tag = Music ? "MusicStateFilterV216" : "StageStateFilterV216", ToolTip = "Show all, only enabled, only disabled, or only conflicting entries." };
            foreach (var s in new[] { "All", "Enabled", "Disabled", "Conflicts" }) StateBox.Items.Add(s);
            // v2.1.18 (Eric): Sounds Mod Manager opens showing only Enabled mods; the dropdown still offers All / Disabled / Conflicts.
            StateBox.SelectedIndex = 1;
            try { ComboThemeV1424.ApplyToCombo(StateBox); } catch { }
            StateBox.SelectionChanged += delegate { if (!applying && RefilterV2123 != null) RefilterV2123(); else if (!applying && refresh != null) refresh(); };
            top.Children.Add(new TextBlock { Text = "Show:", Foreground = ToolRevampV216.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 4) });
            top.Children.Add(StateBox);

            // Replace the list's slot in the body with a host holding Details list + Gallery + right pane.
            int idx = body.Children.IndexOf(list);
            body.Children.Remove(list);
            Host = new Grid { Tag = Music ? "MusicRevampHostV216" : "StageRevampHostV216" };
            Host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            Gallery = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4) };
            GalleryScroll = new ScrollViewer
            {
                Content = Gallery, Background = ToolRevampV216.B(0x1A, 0x1F, 0x2B), BorderBrush = ToolRevampV216.Edge, BorderThickness = new Thickness(1),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Tag = Music ? "MusicGalleryV216" : "StageGalleryV216"
            };
            Grid.SetColumn(list, 0);
            Grid.SetColumn(GalleryScroll, 0);
            Host.Children.Add(list);
            Host.Children.Add(GalleryScroll);

            Pane = new Border { Background = ToolRevampV216.PanelBg, BorderBrush = ToolRevampV216.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8), Tag = Music ? "MusicDetailsPaneV216" : "StageDetailsPaneV216" };
            var pd = new DockPanel();
            var pt = new TextBlock { Text = "Preview & Details", FontWeight = FontWeights.SemiBold, Foreground = ToolRevampV216.Fg, Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(pt, Dock.Top); pd.Children.Add(pt);
            var ih = new Border { Height = 132, Background = ToolRevampV216.B(0x16, 0x19, 0x22), BorderBrush = ToolRevampV216.Edge, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 6) };
            var ig = new Grid();
            PaneImage = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(2) };
            PaneHint = new TextBlock { Text = "Select an item", Foreground = ToolRevampV216.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            ig.Children.Add(PaneImage); ig.Children.Add(PaneHint);
            ih.Child = ig;
            DockPanel.SetDock(ih, Dock.Top); pd.Children.Add(ih);
            PaneInfo = new TextBlock { Text = "", FontSize = 11.5, Foreground = ToolRevampV216.Fg, TextWrapping = TextWrapping.Wrap };
            pd.Children.Add(new ScrollViewer { Content = PaneInfo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Pane.Child = pd;
            Grid.SetColumn(Pane, 1);
            Host.Children.Add(Pane);
            body.Children.Insert(Math.Max(0, idx), Host);

            // Action bar + context menu + selection gating + hover/selection parity (v2.1.7)
            BuildParityV217(btns, top);

            bool g = true;
            try { g = Music ? UiPrefsV166.MusicGalleryViewV216 : UiPrefsV166.StageGalleryViewV216; } catch { }
            SetView(g, false);
            try
            {
                var wa = SystemParameters.WorkArea;
                if (win.Height > wa.Height - 20) win.Height = Math.Max(420, wa.Height - 20);
                if (win.Width > wa.Width - 20) win.Width = Math.Max(760, wa.Width - 20);
            }
            catch { }
        }

        static void AddMenu(ContextMenu cm, string header, Action act)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += delegate { act(); };
            cm.Items.Add(mi);
        }

        public ListBoxItem SelectedItem() { return list.SelectedItem as ListBoxItem; }

        void OpenLocationSelected()
        {
            var li = SelectedItem();
            if (li == null) { status.Text = "Select an item first."; return; }
            ToolRevampV216.OpenInExplorer(pathOf(li), status);
        }

        public void SetView(bool gallery, bool persist)
        {
            GalleryView = gallery;
            GalleryScroll.Visibility = gallery ? Visibility.Visible : Visibility.Collapsed;
            list.Visibility = gallery ? Visibility.Collapsed : Visibility.Visible;
            GalleryBtn.Background = gallery ? ToolRevampV216.Accent : ToolRevampV216.PanelBg;
            DetailsBtn.Background = gallery ? ToolRevampV216.PanelBg : ToolRevampV216.Accent;
            if (persist)
            {
                try { if (Music) UiPrefsV166.MusicGalleryViewV216 = gallery; else UiPrefsV166.StageGalleryViewV216 = gallery; } catch { }
            }
            if (gallery) { RebuildGallery(); FillCountsV2120(); }
        }

        static bool EnabledOf(ListBoxItem li)
        {
            var s = li.Tag as StageModEntryV160;
            if (s != null) return s.Enabled;
            var x = li.Tag as SfxEntryV217;
            if (x != null) return x.Enabled;
            var m = li.Tag as BgmTrackV1514;
            return m == null || m.Enabled;
        }

        static bool ConflictOf(ListBoxItem li)
        {
            var s = li.Tag as StageModEntryV160;
            if (s != null) return s.InConflict;
            var x = li.Tag as SfxEntryV217;
            if (x != null) return x.InConflict;
            var m = li.Tag as BgmTrackV1514;
            return m != null && m.InConflict;
        }

        // Called by the dialog after each refresh. Applies the state filter, adds Enabled pills, rebuilds the gallery.
        public void AfterRefresh()
        {
            applying = true;
            labelTargetsV2120.Clear();
            if (!KeepCountsV2121) ManagerConflictCountsV2115.Clear();   // v2.1.21: rows must not read counts from before this refresh
            try
            {
                foreach (var li in list.Items.OfType<ListBoxItem>().ToList())
                {
                    bool en = EnabledOf(li);
                    if (!PassesState(en, ConflictOf(li))) { list.Items.Remove(li); continue; }
                    DecorateRow(li, en);
                    CountRowV2120(li);   // v2.1.20: "1 file · 42 sounds"
                    AddRowButtonsV2115(li);   // v2.1.15: color-matched Conflicts (N) + Details buttons
                }
            }
            finally { applying = false; }
            if (!KeepCountsV2121) ManagerConflictCountsV2115.Clear();   // v2.1.15: re-read conflict counts after each refresh
            if (GalleryView) RebuildGallery();
            FillCountsV2120();
            UpdatePane();
            UpdateActionsV217();   // v2.1.7
            UpdateWorkspaceLabelV217();
        }

        void DecorateRow(ListBoxItem li, bool en)
        {
            var row = li.Content as DockPanel;
            if (row == null) return;
            if (row.Children.OfType<Border>().Any(b => Convert.ToString(b.Tag).StartsWith("StatePillV216", StringComparison.Ordinal))) return;
            // Drop the older muted "Disabled" badge in music rows; the new pill shows both states.
            var pill = ToolRevampV216.StatePill(en, "StatePillV216");
            pill.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(pill, Dock.Right);
            row.Children.Insert(0, pill);
            if (!en) li.Opacity = 0.62;
        }

        void RebuildGallery()
        {
            if (FastV2123) { SyncGalleryV2123(); return; }   // v2.1.23
            Gallery.Children.Clear();
            cards.Clear();
            var items = list.Items.OfType<ListBoxItem>().ToList();
            foreach (var li in items) Gallery.Children.Add(MakeCard(li));
            if (items.Count == 0)
                Gallery.Children.Add(new TextBlock { Text = Music ? "No music tracks match the current filters." : (SfxModeV217 ? "No sound effects match the current filters." : "No stage mods match the current filters."), Foreground = ToolRevampV216.Muted, Margin = new Thickness(8) });
            SyncCards();
        }

        Border MakeCard(ListBoxItem li)
        {
            bool en = EnabledOf(li);
            var s = li.Tag as StageModEntryV160;
            var m = li.Tag as BgmTrackV1514;
            string title, sub, mod;
            if (s != null)
            {
                // v2.1.7 (Eric): big title = the mod title; subtitle = the Smash stage name (codename).
                title = s.ModName;
                sub = s.StageDisplayName + " (" + s.StageFolder + ")" + (s.TournamentLegal ? "  LEGAL" : "");
                mod = "";
            }
            else if (li.Tag is SfxEntryV217)
            {
                var sx = (SfxEntryV217)li.Tag;
                title = sx.ModName;
                sub = sx.Subtitle;
                mod = CountTextV2120(li, sx.FileCount + " sound file(s)");
            }
            else if (m != null)
            {
                // v2.1.7 (Eric): big title = the mod / track title; subtitle = the replaced Smash BGM / stage info.
                title = m.ModName;
                string stage = m.Stage ?? "";
                if (stage.Length == 0) { var ce = BgmCatalogV1514.Lookup(m.TrackId); if (ce != null && !string.IsNullOrEmpty(ce.Stage)) stage = ce.Stage; }
                string song = m.TitleOverride.Length > 0 ? m.TitleOverride : m.SongName;
                sub = (song.Length > 0 ? song + "  " : "") + "[" + m.TrackId + "]" + (stage.Length > 0 ? "  -  " + stage : "");
                mod = m.Series;
            }
            else { title = ""; sub = ""; mod = ""; }

            var card = new Border
            {
                Width = 176, Margin = new Thickness(5), CornerRadius = new CornerRadius(7), Padding = new Thickness(6),
                Background = en ? ToolRevampV216.CardBg : ToolRevampV216.CardOffBg, BorderBrush = ToolRevampV216.Edge, BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand, Tag = li, Opacity = en ? 1.0 : 0.62
            };
            var sp = new StackPanel();
            var imgHost = new Border { Height = 90, Background = ToolRevampV216.B(0x12, 0x15, 0x1D), CornerRadius = new CornerRadius(5), ClipToBounds = true };
            var ig = new Grid();
            Border thumb = null;
            try { thumb = thumbFactory(li); } catch { }
            if (thumb != null)
            {
                thumb.Width = double.NaN; thumb.Height = double.NaN; thumb.Margin = new Thickness(0); thumb.HorizontalAlignment = HorizontalAlignment.Stretch; thumb.VerticalAlignment = VerticalAlignment.Stretch;
                thumb.Clip = null;
                ig.Children.Add(thumb);
                AttachThumbPreviewV2110(thumb, li);   // v2.1.10 (Eric): click the gallery thumbnail to open the full-size preview
            }
            else if (Music)
            {
                ig.Children.Add(new TextBlock { Text = "\u266A", FontSize = 34, Foreground = ToolRevampV216.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Tag = "MusicBadgeV216" });
            }
            imgHost.Child = ig;
            sp.Children.Add(imgHost);
            sp.Children.Add(new TextBlock { Text = title, Foreground = en ? ToolRevampV216.Fg : ToolRevampV216.Muted, FontWeight = FontWeights.SemiBold, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0) });
            sp.Children.Add(new TextBlock { Text = sub, Foreground = ToolRevampV216.Muted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
            if (s != null && OpenSoundsV2120 != null) mod = CountTextV2120(li, "");
            var modLineV2120 = new TextBlock { Text = mod, Foreground = en ? ToolRevampV216.Fg : ToolRevampV216.Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 4) };
            TrackCountV2120(li, modLineV2120, null);
            sp.Children.Add(modLineV2120);
            sp.Children.Add(ToolRevampV216.StatePill(en, Music ? "MusicCardStateV216" : "StageCardStateV216"));
            card.Child = sp;
            AddGalleryButtonsV2115(card, li);   // v2.1.15: color-matched Conflicts (N) + Details buttons

            card.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                list.SelectedItem = li;
                SyncCards();
                UpdatePane();
                if (e.ClickCount == 2)
                {
                    if (DoubleClickActionV2117 != null) DoubleClickActionV2117();
                    else if (preview != null) preview();
                    e.Handled = true;
                }
            };
            card.MouseRightButtonDown += delegate { list.SelectedItem = li; SyncCards(); UpdatePane(); UpdateActionsV217(); };
            card.MouseEnter += delegate { PaintCardV217(card, li, true); };    // v2.1.7: main gallery hover blue
            card.MouseLeave += delegate { PaintCardV217(card, li, false); };
            cards[li] = card;
            return card;
        }

        void SyncCards()
        {
            foreach (var kv in cards) PaintCardV217(kv.Value, kv.Key, false);   // v2.1.7: main gallery selection blue
        }

        public void UpdatePane()
        {
            var li = SelectedItem();
            PaneImage.Source = null;
            if (paneMirroringV2121) { SoundsThumbV2120.FrameLikeMainList(PaneImage, null, 0); paneMirroringV2121 = false; }
            if (li == null)
            {
                PaneHint.Text = "Select an item";
                PaneHint.Visibility = Visibility.Visible;
                PaneInfo.Text = "";
                return;
            }
            Border card;
            ImageSource src = null;
            var sharedV2120 = RowThumbV2120(li);
            if (sharedV2120 != null)
            {
                // v2.1.20: same resolved image as the Gallery card and Details row.
                src = SoundsThumbV2120.SourceOf(sharedV2120);
                var watched = li;
                SoundsThumbV2120.OnShown(sharedV2120, b => { if (ReferenceEquals(SelectedItem(), watched)) UpdatePane(); });
            }
            else if (cards.TryGetValue(li, out card))
            {
                var img = FindImage(card);
                if (img != null) src = img.Source;
            }
            if (src == null && sharedV2120 == null)
            {
                var row = li.Content as DockPanel;
                if (row != null)
                {
                    var tb = row.Children.OfType<Border>().FirstOrDefault(b => { string t = Convert.ToString(b.Tag); return t.StartsWith("StageModThumbV161", StringComparison.Ordinal) || t.StartsWith("MusicTrackThumbV170", StringComparison.Ordinal); });
                    if (tb != null) src = ModThumbnailsV161.ExtractImageSource(tb);
                }
            }
            PaneImage.Source = src;
            if (src != null && SoundsThumbV2120.MirrorOf(sharedV2120) != null)
            {
                // v2.1.21: framed like the main mod list, scaled to the preview pane.
                paneMirroringV2121 = true;
                SoundsThumbV2120.FrameLikeMainList(PaneImage, src as System.Windows.Media.Imaging.BitmapSource, 124);
            }
            PaneHint.Visibility = src == null ? Visibility.Visible : Visibility.Collapsed;
            PaneHint.Text = "No preview image";
            var s = li.Tag as StageModEntryV160;
            var m = li.Tag as BgmTrackV1514;
            string info = "";
            if (s != null)
            {
                info = "Stage: " + s.StageDisplayName + "\nCodename: " + s.StageFolder + "\nMod: " + s.ModName
                    + "\nState: " + (s.Enabled ? "Enabled" : "Disabled")
                    + (s.TournamentLegal ? "\nTournament legal" : "")
                    + "\nPath: " + pathOf(li);
                if (s.InConflict) info += "\n\nConflict: multiple enabled mods touch this stage" + (s.Winner ? " (this one wins load order)." : " (this one is overridden).");
            }
            else if (m != null)
            {
                info = "Track: " + (m.TitleOverride.Length > 0 ? m.TitleOverride : (m.SongName.Length > 0 ? m.SongName : m.TrackId)) + "\nBGM ID: " + m.TrackId
                    + (m.Series.Length > 0 ? "\nSeries: " + m.Series : "") + "\nMod: " + m.ModName
                    + "\nState: " + (m.Enabled ? "Enabled" : "Disabled") + "\nPath: " + pathOf(li);
                if (m.InConflict) info += "\n\nConflict: multiple enabled mods replace this track" + (m.Winner ? " (this one wins load order)." : " (this one is overridden).");
            }
            var sx = li.Tag as SfxEntryV217;
            if (sx != null)
            {
                info = "Sound effect: " + sx.FighterDisplay + "\nCategory: " + sx.Category + (sx.Fighter.Length > 0 ? "\nFighter: " + SfxScannerV217.FighterName(sx.Fighter) + " (" + sx.Fighter + ")" + (sx.Slot.Length > 0 ? " " + sx.Slot : "") : "")
                    + "\nMod: " + sx.ModName + "\nBundled model mod: " + (sx.BundledModel ? "Yes" : "No") + "\nFiles: " + sx.FileCount
                    + "\nState: " + (sx.Enabled ? "Enabled" : "Disabled") + "\nPath: " + pathOf(li);
                if (sx.InConflict) info += "\n\nConflict: multiple enabled mods replace this sound" + (sx.Winner ? " (this one wins load order)." : " (this one is overridden).");
            }
            if (OpenSoundsV2120 != null)
            {
                string cntV2120 = CountTextV2120(li, "");
                if (cntV2120.Length > 0) info += "\nSounds in mod: " + cntV2120;
            }
            PaneInfo.Text = info;
        }

        static Image FindImage(DependencyObject root)
        {
            if (root == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                var im = c as Image;
                if (im != null && im.Source != null) return im;
                var d = FindImage(c);
                if (d != null) return d;
            }
            return null;
        }

        public int CardCountForTest { get { return cards.Count; } }
    }

    public partial class MainWindow
    {
        internal ToolRevampHostV216 MusicRevampForTestV216;
    }
}
