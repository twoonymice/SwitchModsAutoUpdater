// v2.1.20 (Eric): per-mod sound view inside Sounds Mod Manager. Lists every sound file in one mod and every
// internal entry of each .nus3audio container, in Gallery or Details view, and plays any entry in full.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed partial class SoundSubmenuV2120
    {
        public static Action<SoundEntryV2120, string> PlayHookForTest;   // records instead of using an audio device
        public static readonly string[] Columns = { "Name / entry", "Source file", "Duration", "Format", "Index" };
        static readonly double[] Widths = { 0, 230, 80, 80, 55 };
        static bool galleryPref = true, autoNextPref = true;

        public readonly DockPanel Root;
        public readonly Button BackButton, GalleryButton, DetailsButton;
        public readonly TextBox Search;
        public readonly CheckBox AutoNext, HideEmpty;
        public readonly ListBox List;
        public readonly string ModName;
        public string ModPath;
        public readonly SoundDecodeCacheV2120 Cache = new SoundDecodeCacheV2120();
        public List<SoundFileGroupV2120> Groups = new List<SoundFileGroupV2120>();
        public List<SoundEntryV2120> Visible = new List<SoundEntryV2120>();
        public SoundEntryV2120 Selected, Current;
        public bool IsGallery, Loaded, Closed;
        public string Message { get { return status.Text; } }
        public int PlayCountForTest;

        readonly MusicPreviewPlayerV161 player;
        readonly Func<bool> ensureDecoder;
        readonly Action onClose;
        readonly bool syncMode;
        readonly TextBlock status, summary;
        readonly StackPanel galleryStack;
        readonly ScrollViewer galleryScroll;
        readonly DockPanel detailsHost;
        readonly Image art;
        string preferFile;
        readonly Dictionary<SoundEntryV2120, Border> cards = new Dictionary<SoundEntryV2120, Border>();
        readonly Dictionary<SoundEntryV2120, ListBoxItem> rows = new Dictionary<SoundEntryV2120, ListBoxItem>();
        int generation, skipBudget;
        bool syncing;
        const int MaxCards = 600;

        public SoundSubmenuV2120(string modName, string modPath, string preferFile, ImageSource image, MusicPreviewPlayerV161 player, Func<bool> ensureDecoder, Action onClose)
        {
            ModName = modName ?? ""; ModPath = modPath ?? ""; this.preferFile = preferFile ?? "";
            this.player = player; this.ensureDecoder = ensureDecoder; this.onClose = onClose;
            syncMode = Program.SelfTestRunV1422;

            Root = new DockPanel { Margin = new Thickness(4), Tag = "SoundSubmenuV2120", Background = Brushes.Transparent };

            var head = new DockPanel { Margin = new Thickness(0, 2, 0, 8) };
            BackButton = ToolRevampV216.ToggleButton("\u2190 Back", "SoundSubmenuBackV2120");
            MainListButtonStyleV2118.Apply(BackButton, "default");
            BackButton.VerticalAlignment = VerticalAlignment.Center; BackButton.Margin = new Thickness(0, 0, 10, 0);
            BackButton.ToolTip = "Back to the mod list (Esc)";
            BackButton.Click += delegate { if (onClose != null) onClose(); };
            DockPanel.SetDock(BackButton, Dock.Left); head.Children.Add(BackButton);
            art = new Image { Source = image, Stretch = Stretch.Uniform };
            var artGridV2121 = new Grid(); artGridV2121.Children.Add(art);
            var artBox = new Border { Width = 76, Height = 46, Background = ToolRevampV216.B(0x12, 0x15, 0x1D), CornerRadius = new CornerRadius(5), Child = artGridV2121, Margin = new Thickness(0, 0, 10, 0), Visibility = image != null ? Visibility.Visible : Visibility.Collapsed };
            DockPanel.SetDock(artBox, Dock.Left); head.Children.Add(artBox);
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock { Text = ModName, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = ToolRevampV216.Fg, TextTrimming = TextTrimming.CharacterEllipsis });
            summary = new TextBlock { Text = "Reading sounds\u2026", Foreground = ToolRevampV216.Muted, FontSize = 12 };
            titles.Children.Add(summary);
            summary.TextTrimming = TextTrimming.CharacterEllipsis;
            headV2121 = head;
            head.Children.Add(titles);
            DockPanel.SetDock(head, Dock.Top); Root.Children.Add(head);

            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            bar.Children.Add(new TextBlock { Text = "Search:", Foreground = ToolRevampV216.Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) });
            Search = new TextBox { Width = 220, Margin = new Thickness(0, 0, 10, 4), ToolTip = "Filter by sound name, source file or format", Tag = "SoundSubmenuSearchV2120" };
            bar.Children.Add(Search);
            AutoNext = Check("Autoplay next", autoNextPref, "When a sound ends, play the next playable one in the list.");
            HideEmpty = Check("Hide empty / silent", false, "Hide empty slots and placeholder blips shorter than 0.15 s.");
            bar.Children.Add(AutoNext); bar.Children.Add(HideEmpty);
            GalleryButton = ToolRevampV216.ToggleButton("Gallery", "SoundSubmenuGalleryToggleV2120");
            DetailsButton = ToolRevampV216.ToggleButton("Details", "SoundSubmenuDetailsToggleV2120");
            bar.Children.Add(new TextBlock { Text = "View:", Foreground = ToolRevampV216.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 4) });
            bar.Children.Add(GalleryButton); bar.Children.Add(DetailsButton);
            DockPanel.SetDock(bar, Dock.Top); Root.Children.Add(bar);
            BuildFileBarV2121();

            status = new TextBlock { Foreground = ToolRevampV216.Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Tag = "SoundSubmenuStatusV2120" };
            DockPanel.SetDock(status, Dock.Bottom); Root.Children.Add(status);

            var host = new Grid();
            galleryStack = new StackPanel { Margin = new Thickness(8) };
            galleryScroll = new ScrollViewer { Content = galleryStack, Background = ToolRevampV216.B(0x1A, 0x1F, 0x2B), BorderBrush = ToolRevampV216.Edge, BorderThickness = new Thickness(1), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false, Focusable = true, FocusVisualStyle = null };
            detailsHost = new DockPanel { Background = ToolRevampV216.B(0x1E, 0x22, 0x2C) };
            var hdr = Row(Columns[0], Columns[1], Columns[2], Columns[3], Columns[4], true);
            var hdrBox = new Border { Child = hdr, Padding = new Thickness(5, 4, 22, 4), Background = ToolRevampV216.PanelBg, BorderBrush = ToolRevampV216.Edge, BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(hdrBox, Dock.Top); detailsHost.Children.Add(hdrBox);
            List = new ListBox { Background = ToolRevampV216.B(0x1E, 0x22, 0x2C), Foreground = Brushes.White, BorderThickness = new Thickness(0), ItemContainerStyle = RowStyle() };
            ScrollViewer.SetHorizontalScrollBarVisibility(List, ScrollBarVisibility.Disabled);
            detailsHost.Children.Add(List);
            host.Children.Add(galleryScroll); host.Children.Add(detailsHost);
            Root.Children.Add(host);

            Search.TextChanged += delegate { Render(); };
            HideEmpty.Click += delegate { Render(); };
            AutoNext.Click += delegate { autoNextPref = AutoNext.IsChecked == true; };
            GalleryButton.Click += delegate { galleryPref = true; SetView(true); };
            DetailsButton.Click += delegate { galleryPref = false; SetView(false); };
            List.SelectionChanged += delegate
            {
                if (syncing) return;
                var li = List.SelectedItem as ListBoxItem;
                var e = li != null ? li.Tag as SoundEntryV2120 : null;
                if (e != null) Select(e);
            };
            List.MouseDoubleClick += (s, a) => { var e = EntryUnder(a.OriginalSource as DependencyObject); if (e != null) Play(e); };
            IsGallery = galleryPref;
            ApplyView();
        }

        static CheckBox Check(string text, bool on, string tip)
        {
            return new CheckBox { Content = text, IsChecked = on, ToolTip = tip, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 4) };
        }

        static Style rowStyle;
        static Style RowStyle()
        {
            if (rowStyle != null) return rowStyle;
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var st = new Style(typeof(ListBoxItem));
            st.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(ListBoxItem)) { VisualTree = bd }));
            st.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            st.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            st.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 3, 4, 3)));
            st.Setters.Add(new Setter(Control.ForegroundProperty, ToolRevampV216.Fg));
            var h = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            h.Setters.Add(new Setter(Control.BackgroundProperty, ToolRevampV216.B(0x26, 0x30, 0x46)));
            st.Triggers.Add(h);
            var s = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            s.Setters.Add(new Setter(Control.BackgroundProperty, ToolRevampV216.B(0x22, 0x3A, 0x66)));
            s.Setters.Add(new Setter(Control.BorderBrushProperty, ToolRevampV216.SelEdge));
            st.Triggers.Add(s);
            st.Seal();
            rowStyle = st;
            return st;
        }

        static Grid Row(string a, string b, string c, string d, string e, bool header)
        {
            var g = new Grid();
            var vals = new[] { a, b, c, d, e };
            for (int i = 0; i < vals.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = Widths[i] == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(Widths[i]) });
                var t = new TextBlock { Text = vals[i], TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, FontWeight = header ? FontWeights.SemiBold : FontWeights.Normal };
                if (header) t.Foreground = ToolRevampV216.Muted;
                else if (i > 0) t.Foreground = ToolRevampV216.Muted;
                else t.Foreground = ToolRevampV216.Fg;
                Grid.SetColumn(t, i); g.Children.Add(t);
            }
            return g;
        }

        static SoundEntryV2120 EntryUnder(DependencyObject d)
        {
            while (d != null && !(d is ListBox))
            {
                var li = d as ListBoxItem;
                if (li != null) return li.Tag as SoundEntryV2120;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        public void OnKey(object s, KeyEventArgs e)
        {
            if (Closed) return;
            if (e.Key == Key.Escape) { e.Handled = true; if (onClose != null) onClose(); return; }
            if (Keyboard.FocusedElement is TextBox) return;
            if (Keyboard.FocusedElement is MenuItem || (Keyboard.FocusedElement is Button && Convert.ToString(((Button)Keyboard.FocusedElement).Tag).EndsWith("V2121", StringComparison.Ordinal))) return;
            if ((e.Key == Key.Enter || e.Key == Key.Space) && Selected != null) { e.Handled = true; if (e.Key == Key.Space && ReferenceEquals(Selected, Current) && player != null && player.IsOpenForTest) player.TogglePlayPause(); else Play(Selected); }
        }

        void Work(Action bg, Action ui)
        {
            if (syncMode) { bg(); if (!Closed) ui(); return; }
            var d = Root.Dispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { bg(); } catch { }
                try { d.BeginInvoke(DispatcherPriority.Normal, new Action(() => { if (!Closed) { try { ui(); } catch (Exception ex) { Say("Something went wrong: " + ex.Message, true); } } })); } catch { }
            });
        }

        void Say(string text, bool warn) { status.Text = text ?? ""; status.Foreground = warn ? ToolRevampV216.WarnFg : ToolRevampV216.Fg; }

        public void Load(bool autoplay)
        {
            List<SoundFileGroupV2120> gs = null;
            Work(() =>
            {
                gs = SoundBankV2120.ForMod(ModPath);
                if (!syncMode)
                {
                    int probes = 0;
                    foreach (var g in gs)
                    {
                        string ext = SoundBankV2120.ExtOf(g.FilePath);
                        if (g.Entries.Count != 1 || g.Entries[0].Index > 0 || !g.Entries[0].Playable || SoundBankV2120.IsNative(g.FilePath) || probes >= 40 || Closed) continue;
                        if (ext == ".ogg") continue;
                        probes++;
                        var more = SoundDecodeCacheV2120.ProbeSubsongs(g.FilePath);
                        if (more.Count > 0) g.Entries = more;
                    }
                }
            }, () =>
            {
                Groups = gs ?? new List<SoundFileGroupV2120>();
                Loaded = true;
                                UpdateSummaryV2121();
                var first = SoundBankV2120.AutoplayCandidates(All, preferFile, 1).FirstOrDefault();
                Selected = first ?? All.FirstOrDefault();
                if (relandingV2121) { FinishReloadV2121(Selected); return; }
                Render();
                if (first == null) NoAudio();
                else if (autoplay) PlayBest();
            });
        }

        List<SoundEntryV2120> All { get { return Groups.SelectMany(g => g.Entries).ToList(); } }

        void NoAudio()
        {
            if (NoAudibleV2121()) return;
            string m = "No playable audio in this mod (" + ModName + ")";
            Say(m + (Groups.Any(g => g.Entries.Any(x => !x.Playable)) ? ". It only has .nus3bank metadata; the matching .nus3audio is missing." : "."), true);
            if (player != null) { player.StopAndClose(); player.NowPlayingText.Text = m; }
        }

        public void Attach()
        {
            if (player == null) return;
            player.StopAndClose();
            player.SetSourceV2120(art.Source);
            player.NowPlayingText.Text = ModName + " - pick a sound and press Play";
            player.EndedV2120 = OnEnded;
            player.StateChangedV2121 = SyncCardIconsV2121;
            player.PlayWhenIdleV2120 = () => { if (Selected != null) Play(Selected); else PlayBest(); };
        }

        public void Close()
        {
            if (Closed) return;
            Closed = true; generation++;
            if (player != null) { player.StateChangedV2121 = null; player.EndedV2120 = null; player.PlayWhenIdleV2120 = null; player.StopAndClose(); }
            Cache.Dispose();
        }

        public void SetView(bool gallery) { IsGallery = gallery; ApplyView(); Render(); }

        void ApplyView()
        {
            galleryScroll.Visibility = IsGallery ? Visibility.Visible : Visibility.Collapsed;
            detailsHost.Visibility = IsGallery ? Visibility.Collapsed : Visibility.Visible;
            GalleryButton.Background = IsGallery ? ToolRevampV216.Accent : ToolRevampV216.PanelBg;
            DetailsButton.Background = IsGallery ? ToolRevampV216.PanelBg : ToolRevampV216.Accent;
        }

        bool Matches(SoundEntryV2120 e, string q)
        {
            if (HideEmpty.IsChecked == true && (e.Empty || e.Silent || e.IsTiny)) return false;
            if (q.Length == 0) return true;
            return (e.Name + " " + e.SourceFile + " " + e.Format).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string GroupTitle(SoundFileGroupV2120 g)
        {
            int n = g.Entries.Count(e => e.Playable && !e.Empty);
            return (SoundFileActionsV2121.IsDisabled(g.FilePath) ? "[File disabled]  " : "") + g.RelPath + "   (" + n + (n == 1 ? " sound" : " sounds") + (g.Companion.Length > 0 ? ", with " + g.Companion : "") + ")" + (SoundMuteV2121.AllMuted(g.Entries) ? "  - muted by mod" : "");
        }

        public void Render()
        {
            if (!Loaded) return;
            string q = (Search.Text ?? "").Trim();
            syncing = true;
            galleryStack.Children.Clear(); List.Items.Clear(); cards.Clear(); rows.Clear(); cardPlayV2121.Clear();
            Visible = new List<SoundEntryV2120>();
            int shownCards = 0;
            foreach (var g in Groups)
            {
                var es = g.Entries.Where(e => Matches(e, q)).ToList();
                if (es.Count == 0) continue;
                Visible.AddRange(es);
                var title = new TextBlock { Text = GroupTitle(g), Foreground = ToolRevampV216.B(0x9C, 0xC0, 0xFF), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = g.FilePath };
                if (IsGallery)
                {
                    if (shownCards >= MaxCards) continue;
                    title.Margin = new Thickness(4, 8, 4, 4);
                    galleryStack.Children.Add(GroupHeaderV2121(g, title));
                    var wp = new WrapPanel();
                    foreach (var e in es) { if (shownCards >= MaxCards) break; wp.Children.Add(MakeCard(e)); shownCards++; }
                    galleryStack.Children.Add(wp);
                }
                else
                {
                    var gh = new ListBoxItem { Content = title, Tag = g, Focusable = false, IsHitTestVisible = false, Background = ToolRevampV216.B(0x17, 0x1B, 0x26) };
                    List.Items.Add(gh);
                    foreach (var e in es)
                    {
                        var li = new ListBoxItem { Content = MakeRow(e), Tag = e, Opacity = e.IsSkippable ? 0.6 : 1.0 };
                        AttachFileMenuV2121(li, e);
                        rows[e] = li; List.Items.Add(li);
                    }
                }
            }
            if (IsGallery && Visible.Count > shownCards)
                galleryStack.Children.Add(new TextBlock { Text = "Showing the first " + MaxCards + " of " + Visible.Count + " sounds. Search, or switch to Details to see them all.", Foreground = ToolRevampV216.Muted, Margin = new Thickness(4, 8, 4, 4), TextWrapping = TextWrapping.Wrap });
            if (Visible.Count == 0)
            {
                var none = new TextBlock { Text = Groups.Count == 0 ? "This mod has no sound files." : "No sounds match this filter.", Foreground = ToolRevampV216.Muted, Margin = new Thickness(8) };
                if (IsGallery) galleryStack.Children.Add(none); else List.Items.Add(new ListBoxItem { Content = none, IsHitTestVisible = false, Focusable = false });
            }
            syncing = false;
            if (SoundMuteV2121.AllMuted(All)) NoAudibleV2121();
            else if (SoundBankV2120.SoundCount(Groups) > 0) Say(Visible.Count + " of " + All.Count + " entries. Double-click a sound to play it." + (ActionsV2121 != null ? " Right-click for file actions." : ""), false);
            if (Selected != null) Highlight(Selected, true);
            UpdateFileBarV2121();
            SyncCardIconsV2121();
        }

        static string NameOf(SoundEntryV2120 e) { return e.Name + (e.Empty ? " (empty)" : (e.Silent ? " " + SoundMuteV2121.Tag : (!e.Playable ? " (no audio data)" : ""))); }
        Grid MakeRow(SoundEntryV2120 e) { return Row(NameOf(e), e.SourceFile, e.DurationText, e.Format, e.IndexText, false); }

        Border MakeCard(SoundEntryV2120 e)
        {
            var card = new Border { Width = 168, Margin = new Thickness(4), Padding = new Thickness(7), CornerRadius = new CornerRadius(7), Background = ToolRevampV216.CardBg, BorderBrush = ToolRevampV216.Edge, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Tag = e, ToolTip = e.Name + "\n" + e.SourceFile };
            var sp = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var play = SoundPlayerIconsV2117.MakeTransportButton(SoundPlayerIconsV2117.PlayIcon(12), "SoundEntryPlayV2120", "Play " + e.Name);
            play.IsEnabled = e.Playable && !e.Empty;
            play.Focusable = false;
            play.Width = 32; play.Height = 28; play.Padding = new Thickness(0);
            play.Click += delegate { CardPlayV2121(e); };
            cardPlayV2121[e] = play;
            DockPanel.SetDock(play, Dock.Left); top.Children.Add(play);
            top.Children.Add(new TextBlock { Text = e.IsMusic ? "\u266A Music" : (SoundFileActionsV2121.BaseName(e.SourceFile).StartsWith("vc_", StringComparison.OrdinalIgnoreCase) ? "\u266B Voice" : "\u266B SFX"), Foreground = ToolRevampV216.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
            sp.Children.Add(top);
            sp.Children.Add(new TextBlock { Text = NameOf(e), Foreground = ToolRevampV216.Fg, FontWeight = FontWeights.SemiBold, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = Meta(e), Foreground = ToolRevampV216.Muted, FontSize = 11 });
            if (e.IsSkippable) sp.Opacity = 0.6;
            card.Child = sp;
            if (e.Silent && !e.Empty) card.ToolTip = e.Name + "\n" + e.SourceFile + "\nMuted by mod: holds silence on purpose.";
            card.MouseLeftButtonDown += (s, a) => { Select(e); Keyboard.Focus(galleryScroll); if (a.ClickCount == 2) { Play(e); a.Handled = true; } };
            AttachFileMenuV2121(card, e);
            cards[e] = card;
            return card;
        }

        static string Meta(SoundEntryV2120 e)
        {
            if (e.Silent && !e.Empty) return (e.Index > 0 ? "#" + e.Index + "  ·  " : "") + "Muted by mod";
            return (SoundFileActionsV2121.IsDisabled(e.FilePath) ? "Off  ·  " : "") + (e.Index > 0 ? "#" + e.Index + "  \u00B7  " : "") + e.DurationText + "  \u00B7  " + e.Format; 
        }

        void RefreshEntry(SoundEntryV2120 e)
        {
            if (e.Silent) UpdateSummaryV2121();
            ListBoxItem li;
            if (rows.TryGetValue(e, out li)) { li.Content = MakeRow(e); li.Opacity = e.IsSkippable ? 0.6 : 1.0; }
            Border c;
            if (cards.TryGetValue(e, out c))
            {
                var sp = (StackPanel)c.Child;
                ((TextBlock)sp.Children[1]).Text = NameOf(e);
                ((TextBlock)sp.Children[2]).Text = Meta(e);
                sp.Opacity = e.IsSkippable ? 0.6 : 1.0;
            }
        }

        void UpdateSummaryV2121()
        {
            int empty = Groups.Sum(g => g.Entries.Count(x => x.Empty));
            int playableFiles = Groups.Count(g => g.Entries.Any(x => x.Playable));
            int muted = All.Count(x => x.Silent && !x.Empty);
            int off = Groups.Count(g => SoundFileActionsV2121.IsDisabled(g.FilePath));
            summary.Text = SoundBankV2120.CountLabel(playableFiles > 0 ? playableFiles : Groups.Count, SoundBankV2120.SoundCount(Groups))
                + (empty > 0 ? "  (" + empty + " empty slot" + (empty == 1 ? "" : "s") + ")" : "")
                + (muted > 0 ? "  ·  " + muted + " muted by mod" : "")
                + (off > 0 ? "  ·  " + off + " file" + (off == 1 ? "" : "s") + " disabled" : "");
        }

        void Highlight(SoundEntryV2120 e, bool on)
        {
            if (e == null) return;
            Border c;
            if (cards.TryGetValue(e, out c))
            {
                c.BorderBrush = on ? ToolRevampV216.SelEdge : ToolRevampV216.Edge;
                c.Background = on ? ToolRevampV216.B(0x22, 0x3A, 0x66) : ToolRevampV216.CardBg;
                if (on) c.BringIntoView();
            }
            ListBoxItem li;
            if (on && rows.TryGetValue(e, out li)) { syncing = true; List.SelectedItem = li; syncing = false; List.ScrollIntoView(li); }
        }

        public void Select(SoundEntryV2120 e)
        {
            if (!ReferenceEquals(Selected, e)) Highlight(Selected, false);
            Selected = e;
            Highlight(e, true);
            UpdateFileBarV2121();
        }

        public void Play(SoundEntryV2120 e) { skipBudget = 0; Start(e, false); }

        bool DecoderReady(SoundEntryV2120 e)
        {
            if (e == null || e.Empty || !e.Playable || SoundBankV2120.IsNative(e.FilePath) || SoundDecodeCacheV2120.Available) return true;
            if (!syncMode && ensureDecoder != null && ensureDecoder()) return true;
            Fail("Cannot play " + e.Name + ": vgmstream-cli is not installed (needed to decode " + SoundBankV2120.ExtOf(e.FilePath) + ")");
            return false;
        }

        void Fail(string m) { Say(m, true); if (player != null) player.NowPlayingText.Text = m; }

        void PlayBest()
        {
            var all = All;
            var first = SoundBankV2120.AutoplayCandidates(all, preferFile, 1).FirstOrDefault();
            if (first == null) { NoAudio(); return; }
            int gen = ++generation;
            if (player != null) player.StopAndClose();
            if (!DecoderReady(first)) return;
            Say("Decoding " + first.Name + "\u2026", false);
            SoundEntryV2120 pick = null; string wav = "", err = "";
            Work(() => { pick = Cache.Pick(all, preferFile, out wav, out err); }, () =>
            {
                if (gen != generation) return;
                if (pick == null) { Fail(err.Length > 0 ? err : first.Name + " could not be decoded."); return; }
                foreach (var x in all.Where(x => x.Silent)) RefreshEntry(x);
                Select(pick);
                skipBudget = 0;
                Output(pick, wav);
            });
        }

        void Start(SoundEntryV2120 e, bool chained)
        {
            if (e == null || Closed) return;
            Select(e);
            Current = e;
            int gen = ++generation;
            if (player != null) player.StopAndClose();
            if (FtpSoundEditV223.IsMirrorPath(e.FilePath))   // v2.2.4: fetch just this track over Wi-Fi FTP
            {
                string feV224 = FtpSoundEditV223.EnsureFile(e.FilePath);
                if (feV224.Length > 0) { Say(feV224, true); return; }
            }
            if (!DecoderReady(e)) return;
            Say("Decoding " + e.Name + "\u2026", false);
            string wav = "", err = "";
            Work(() => { wav = Cache.Get(e, out err); }, () =>
            {
                if (gen != generation) return;
                RefreshEntry(e);
                if (chained && (wav.Length == 0 || e.Silent) && skipBudget < 8) { skipBudget++; Advance(1, true); return; }
                if (wav.Length == 0) { Fail(err.Length > 0 ? err : e.Name + " could not be decoded."); return; }
                Output(e, wav);
            });
        }

        void Output(SoundEntryV2120 e, string wav)
        {
            Current = e;
            int pos = Visible.IndexOf(e);
            string label = e.Name + (pos >= 0 ? "  (" + (pos + 1) + "/" + Visible.Count + ")" : "");
            PlayCountForTest++;
            if (PlayHookForTest != null) { PlayHookForTest(e, wav); if (player != null) { player.NowPlayingText.Text = "Now Playing: " + label; player.SimulatePlayingForTestV2121(true); } }
            else if (player == null || !player.OpenKeptV2120(wav, label)) { Fail("Could not play " + e.Name + " (decoded audio could not be opened)."); return; }
            Say(e.Silent ? e.Name + " is muted by the mod: it contains only silence. The mod author did this on purpose so the game plays nothing here." : "Playing " + e.Name + " from " + e.SourceFile + ".", e.Silent);
        }

        public void OnEnded()
        {
            if (Closed || Current == null || AutoNext.IsChecked != true) return;
            skipBudget = 0;
            Advance(1, true);
        }

        public void Step(int delta) { skipBudget = 0; Advance(delta, false); }

        void Advance(int delta, bool chained)
        {
            var from = Current ?? Selected;
            int i = from != null ? Visible.IndexOf(from) : -1;
            for (int n = 0; n < Visible.Count; n++)
            {
                i += delta;
                if (i < 0 || i >= Visible.Count)
                {
                    if (chained) { Say("Reached the end of " + ModName + ".", false); return; }
                    i = i < 0 ? Visible.Count - 1 : 0;
                }
                var e = Visible[i];
                if (e.Empty || !e.Playable || e.Silent || (chained && e.IsTiny)) continue;
                Start(e, chained);
                return;
            }
        }
    }
}
