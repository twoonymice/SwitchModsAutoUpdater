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
    public partial class PopularModsDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE9, 0xEF));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA3, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x23, 0x28, 0x34));
        static readonly Brush CardBg = new SolidColorBrush(Color.FromArgb(150, 20, 25, 36));
        static readonly Brush CardBorder = new SolidColorBrush(Color.FromRgb(0x35, 0x3B, 0x4B));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x38, 0xC1, 0x72));

        public bool Smash;
        public bool HomebrewModeV17113;   // v1.7.113; v1.7.129 toggles in same window
        readonly Action<PopularModEntry> homebrewInstallActionV17113;
        readonly Func<List<ComponentRow>> homebrewRowsV17113;
        public Button HomebrewButtonForTestV17113;
        public Button PopularButtonForTestV17129;   // v1.7.129: in Homebrew menu instead of Homebrew button
        bool returnSmashV17129;
        Func<List<ComponentRow>> installedRows;
        Action<PopularModEntry> installAction;
        Func<List<ComponentRow>> popularRowsV17129; Action<PopularModEntry> popularInstallV17129; bool closedHookedV17129;
        // v1.7.130: merged button groups -- content/install/rows
        // follow the button's kind (0 GitHub Switch, 1 GameBanana
        // Smash, 2 curated homebrew), not the menu it was opened
        // from, so a Smash ranking opened from the Switch menu
        // still installs through the Smash pipeline (and vice
        // versa). smashInstall/smashRows are the Smash pipeline
        // when the menu was opened from the Switch page.
        readonly Action<PopularModEntry> smashInstallV17130;
        readonly Func<List<ComponentRow>> smashRowsV17130;
        public int ListKindForTestV17130 { get { return listKindV17130; } }
        int listKindV17130;
        bool OriginSmashV17130 { get { return HomebrewModeV17113 ? returnSmashV17129 : Smash; } }
        string DefaultModeV17130()
        {
            if (EmulatorModeV200.On) return Smash ? PopularModsV1421.GbHot : EmulatorBrowseV200.Mode;   // v2.0.0
            return HomebrewModeV17113 ? HomebrewPopularV17113.Modes[0]
                : Smash ? PopularModsV1421.GbHot : PopularModsV1421.GhStars;
        }
        Action<PopularModEntry> InstallForKindV17130(int kind)
        {
            var inner = InstallForKindCoreV17130(kind);
            if (inner == null) return null;
            return e => { if (e != null && e.OpenPageOnlyV200) BrowserLinks.Open(e.PageUrl); else inner(e); };   // v2.0.0
        }
        Action<PopularModEntry> InstallForKindCoreV17130(int kind)
        {
            if (kind == 1) return smashInstallV17130 ?? (OriginSmashV17130 ? popularInstallV17129 : installAction);
            if (kind == 2) return homebrewInstallActionV17113 ?? popularInstallV17129;
            return homebrewInstallActionV17113 ?? (!OriginSmashV17130 ? popularInstallV17129 : installAction);
        }
        Func<List<ComponentRow>> RowsForKindV17130(int kind)
        {
            if (kind == 1) return smashRowsV17130 ?? (OriginSmashV17130 ? popularRowsV17129 : installedRows);
            if (kind == 2) return homebrewRowsV17113 ?? popularRowsV17129;
            return homebrewRowsV17113 ?? (!OriginSmashV17130 ? popularRowsV17129 : installedRows);
        }
        void RouteKindV17130(int kind)
        {
            listKindV17130 = kind;
            installedRows = RowsForKindV17130(kind);
            installAction = InstallForKindV17130(kind);
            if (globalPlaceholder != null)
                globalPlaceholder.Text = kind == 1 ? "🔎 Search all Smash mods on GameBanana…"
                    : kind == 2 ? (EmulatorModeV200.On ? "🔎 Search emulator-friendly mods…" : "🔎 Search homebrew apps…")
                    : "🔎 Search Switch homebrew & plugins on GitHub…";
        }
        readonly Action<string> log;

        WrapPanel modeBar;
        ListBox listBoxV1433;   // v1.4.33: virtualized list replaces StackPanel inside an outer ScrollViewer
        readonly System.Collections.ObjectModel.ObservableCollection<UIElement> listItemsV1433 = new System.Collections.ObjectModel.ObservableCollection<UIElement>();
        TextBlock statusText, sourceBadge;
        Button refreshBtn;
        ProgressBar loading;
        readonly Dictionary<string, Button> modeButtons = new Dictionary<string, Button>();
        public string CurrentMode { get; private set; }
        public PopularResult CurrentResult { get; private set; }
        public int RenderedCount { get; private set; }
        public readonly List<Button> InstallButtonsForTest = new List<Button>();
        public readonly List<Button> DetailsButtonsForTestV1762 = new List<Button>();   // v1.7.62
        public readonly List<string> InstallLabelsForTest = new List<string>();
        int loadSeq = 0;
        public bool LastLoadFinishedForTest = false;

        // v1.7.130 (Eric): full merge -- every menu shows the same
        // buttons (homebrew categories + GitHub rankings +
        // GameBanana rankings), Smash page version included.
        public IEnumerable<string> Modes
        {
            get
            {
                if (EmulatorModeV200.On) return EmulatorBrowseV200.Modes;   // v2.0.0: no homebrew page in Emulator Mode
                // v2.2.6 (Eric): each page shows only its own categories.
                if (HomebrewModeV17113) return HomebrewPopularV17113.Modes;
                return Smash ? PopularModsV1421.SmashModes : PopularModsV1421.SwitchModes;
            }
        }
        public string SourceBadgeTextForTest { get { return sourceBadge != null ? sourceBadge.Text : ""; } }
        public string StatusTextForTest { get { return statusText != null ? statusText.Text : ""; } }

        // v1.4.27: two-bar search. Global online search (top-right of the header) + inline filter under the category tabs.
        TextBox globalSearchBox, inlineFilterBox;
        Button globalSearchBtn, globalClearBtn, inlineClearBtn;
        TextBlock globalPlaceholder, inlinePlaceholder;
        Grid globalSearchWrap, inlineFilterWrap;
        public bool SearchActiveV1427 { get; private set; }
        public string ActiveSearchQueryV1427 { get; private set; }
        public PopularResult SearchResultV1427 { get; private set; }
        public bool SearchFinishedForTestV1427 = true;
        public string ModeBeforeSearchV1427 = null;
        PopularResult popularBeforeSearchV1427 = null;
        int searchSeqV1427 = 0;
        public string InlineFilterTextV1427 { get { return inlineFilterBox != null ? inlineFilterBox.Text : ""; } }
        public TextBox GlobalSearchBoxForTestV1427 { get { return globalSearchBox; } }
        public TextBox InlineFilterBoxForTestV1427 { get { return inlineFilterBox; } }
        public Button GlobalSearchButtonForTestV1427 { get { return globalSearchBtn; } }
        public Button GlobalClearButtonForTestV1427 { get { return globalClearBtn; } }
        public Button InlineClearButtonForTestV1427 { get { return inlineClearBtn; } }
        public Grid GlobalSearchWrapForTestV1427 { get { return globalSearchWrap; } }
        public Grid InlineFilterWrapForTestV1427 { get { return inlineFilterWrap; } }
        public WrapPanel ModeBarForTestV1427 { get { return modeBar; } }
        public List<string> RenderedNamesForTestV1427 = new List<string>();

        public PopularModsDialog(Window owner, bool smash, Func<List<ComponentRow>> installedRows, Action<PopularModEntry> installAction, Action<string> log)
            : this(owner, smash, installedRows, installAction, log, false, null, null) { }

        // v1.7.113: homebrew version of the Popular Mods menu.
        public PopularModsDialog(Window owner, bool smash, Func<List<ComponentRow>> installedRows, Action<PopularModEntry> installAction, Action<string> log,
            bool homebrew, Action<PopularModEntry> homebrewInstallAction, Func<List<ComponentRow>> homebrewRows)
            : this(owner, smash, installedRows, installAction, log, homebrew, homebrewInstallAction, homebrewRows, null, null) { }

        // v1.7.130: smashInstall/smashRows = Smash install pipeline
        // + Smash rows, for GameBanana rankings opened from the
        // Switch menu / Homebrew menu.
        public PopularModsDialog(Window owner, bool smash, Func<List<ComponentRow>> installedRows, Action<PopularModEntry> installAction, Action<string> log,
            bool homebrew, Action<PopularModEntry> homebrewInstallAction, Func<List<ComponentRow>> homebrewRows,
            Action<PopularModEntry> smashInstall, Func<List<ComponentRow>> smashRows)
        {
            smashInstallV17130 = smashInstall;
            smashRowsV17130 = smashRows;
            Owner = owner;
            ShowInTaskbar = false;   // v1.7.68: see PopularDetailsDialogV1762
            HomebrewModeV17113 = homebrew;
            homebrewInstallActionV17113 = homebrewInstallAction;
            homebrewRowsV17113 = homebrewRows;
            returnSmashV17129 = smash;
            Smash = homebrew ? false : smash;
            popularRowsV17129 = installedRows;
            popularInstallV17129 = installAction;
            this.installedRows = homebrew ? (homebrewRows ?? installedRows) : installedRows;
            this.installAction = homebrew ? (homebrewInstallAction ?? installAction) : installAction;
            this.log = log ?? (s => { });
            Title = HomebrewModeV17113 ? "Popular Homebrew — GitHub / hb-appstore" : smash ? "Browse Mods — Smash, live from GameBanana" : "Browse Mods — Switch, live from GitHub";
            if (EmulatorModeV200.On) Title = "Browse Mods — Emulator";   // v2.0.0
            Width = 1040; Height = 720; MinWidth = 820; MinHeight = 480;
            Background = Bg; Foreground = Fg;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            CurrentMode = DefaultModeV17130();
            RouteKindV17130(PopularModsV1421.ModeKindV17130(CurrentMode, OriginSmashV17130));
            BuildUi();
            HighlightModes();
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
            modeButtons.Clear(); listItemsV1433.Clear();
            InstallButtonsForTest.Clear(); DetailsButtonsForTestV1762.Clear(); InstallLabelsForTest.Clear(); RenderedNamesForTestV1427.Clear();
            var root = new DockPanel { Margin = new Thickness(14) };

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = true };
            var title = new TextBlock { Text = HomebrewModeV17113 ? "🏠 Popular Homebrew" : Smash ? "🔥 Browse Mods · Smash" : "🔥 Browse Mods · Switch", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center };
            var sub = new TextBlock { Text = (HomebrewModeV17113 ? "Curated popular homebrew apps from GitHub / hb-appstore · installs to switch/ on the SD card" : Smash ? "Live Top 20 Super Smash Bros. Ultimate mods from GameBanana" : "Live Top 20 Switch homebrew, overlays, sysmodules & CFW from GitHub") + " · all categories & rankings in every menu", Foreground = Muted, FontSize = 12 };
            if (EmulatorModeV200.On) { title.Text = "🔥 Browse Mods · Emulator"; sub.Text = "Emulator-friendly GitHub Smash mods and live GameBanana Smash mods"; }   // v2.0.0
            var titleStack = new StackPanel();
            var titleRowV2200 = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };   // v2.2.0: Switch / Smash toggle beside the title
            BrowseSwitchForTestV2200 = MainWindow.MakeBrowseSwitchV2200(Smash);
            BrowseSwitchForTestV2200.Click += (s, e) => SwitchBrowsePageV2200();
            titleRowV2200.Children.Add(title); titleRowV2200.Children.Add(BrowseSwitchForTestV2200);
            titleStack.Children.Add(titleRowV2200); titleStack.Children.Add(sub);
            var gsearch = BuildGlobalSearchV1427();
            DockPanel.SetDock(gsearch, Dock.Right);
            head.Children.Add(gsearch);   // v1.4.27: prominent global search, top-right of the header
            head.Children.Add(titleStack);
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = true };
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            refreshBtn = MakeBtn("⟳ Refresh", false);
            refreshBtn.ToolTip = "Fetch the live list again (ignores the session cache).";
            refreshBtn.Click += (s, e) => { if (SearchActiveV1427) RunGlobalSearchV1427(ActiveSearchQueryV1427); else Load(CurrentMode, true); };
            var close = MakeBtn("Close", false);
            close.Click += (s, e) => Close();
            if (HomebrewModeV17113)
            {
                // v1.7.129 (Eric): no Homebrew button inside the Homebrew
                // menu -- a Popular Mods button instead, same design as
                // the utilities section, which swaps back (closing this).
                PopularButtonForTestV17129 = MakeBtn(PopularModsV1421.ButtonLabel, false);
                PopularButtonStyleV17129.Apply(PopularButtonForTestV17129);
                PopularButtonForTestV17129.ToolTip = Smash ? PopularModsV1421.SmashButtonTip : PopularModsV1421.SwitchButtonTip;
                PopularButtonForTestV17129.Click += (s, e) => OpenPopularV17129();
                right.Children.Add(PopularButtonForTestV17129);
            }
            else
            {
                // v1.7.113: standalone royal-blue Homebrew button along the top.
                HomebrewButtonForTestV17113 = MakeBtn("🏠 Homebrew", false);
                HomebrewButtonForTestV17113.Tag = "PopularHomebrewBtnV17113";
                HomebrewButtonForTestV17113.Background = new SolidColorBrush(Color.FromRgb(0x41, 0x69, 0xE1));   // royal blue
                HomebrewButtonForTestV17113.Foreground = Brushes.White;
                HomebrewButtonForTestV17113.FontWeight = FontWeights.Bold;
                HomebrewButtonForTestV17113.ToolTip = "Popular Homebrew: curated homebrew apps from GitHub / hb-appstore, installed to switch/ on the SD card.";
                HomebrewButtonForTestV17113.Click += (s, e) => OpenHomebrewV17113();
                if (EmulatorModeV200.On) HomebrewButtonForTestV17113.Visibility = Visibility.Collapsed;   // v2.0.0
                right.Children.Add(HomebrewButtonForTestV17113);
            }
            right.Children.Add(refreshBtn); right.Children.Add(close);
            DockPanel.SetDock(right, Dock.Right);
            bar.Children.Add(right);
            modeBar = new WrapPanel();
            foreach (var m in Modes)
            {
                string mode = m;
                var b = MakeBtn(mode, false);
                b.Click += (s, e) => { if (SearchActiveV1427) { SearchActiveV1427 = false; SearchResultV1427 = null; searchSeqV1427++; globalSearchBox.Text = ""; } Load(mode, false); };   // v1.4.27
                modeButtons[mode] = b;
                modeBar.Children.Add(b);
            }
            bar.Children.Add(modeBar);
            DockPanel.SetDock(bar, Dock.Top);
            root.Children.Add(bar);

            var inline = BuildInlineFilterV1427();   // v1.4.27: live filter right underneath the category/sort tabs
            DockPanel.SetDock(inline, Dock.Top);
            root.Children.Add(inline);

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

            listBoxV1433 = BuildVirtualListV1433(listItemsV1433);   // v1.4.33
            listBoxV1433.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => { if (e.VerticalChange != 0) lastScrollV1431 = DateTime.UtcNow; }));
            if (!closedHookedV17129) { closedHookedV17129 = true;
            Closed += (s, e) => { PopularDetailsDialogV1762.RestoreOwnerChainV1768(Owner); closedV1431 = true; loadSeq++; searchSeqV1427++; thumbCancelV1431.Cancel(); }; }   // v1.4.31
            root.Children.Add(listBoxV1433);
            Content = root;
        }

        static TextBox DarkBoxV1427(string tag, double fontSize)
        {
            return new TextBox
            {
                Tag = tag, Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1F, 0x29)), Foreground = Fg,
                CaretBrush = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF)), BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 3, 26, 3), VerticalContentAlignment = VerticalAlignment.Center, FontSize = fontSize,
                SelectionBrush = Accent
            };
        }

        FrameworkElement BuildGlobalSearchV1427()
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            globalSearchWrap = new Grid { Width = 330, Height = 34, Margin = new Thickness(0, 0, 6, 0) };
            globalSearchBox = DarkBoxV1427("PopularGlobalSearchV1427", 14);
            globalSearchBox.ToolTip = listKindV17130 == 1 ? "Search ALL Super Smash Bros. Ultimate mods on GameBanana (not limited to any category). Press Enter or click Search."
                                            : "Search Switch homebrew, plugins, sysmodules, overlays and CFW on GitHub. Press Enter or click Search.";
            globalPlaceholder = new TextBlock { Text = listKindV17130 == 1 ? "🔎 Search all Smash mods on GameBanana…" : "🔎 Search Switch homebrew & plugins on GitHub…",
                Foreground = Muted, FontSize = 13, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            if (EmulatorModeV200.On && listKindV17130 == 2) { globalPlaceholder.Text = "🔎 Search emulator-friendly mods…"; globalSearchBox.ToolTip = "Search emulator-friendly Smash mods. Press Enter or click Search."; }   // v2.0.0
            globalSearchWrap.Children.Add(globalSearchBox);
            globalSearchWrap.Children.Add(globalPlaceholder);
            globalSearchBox.TextChanged += (s, e) => { globalPlaceholder.Visibility = globalSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            globalSearchBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; RunGlobalSearchV1427(globalSearchBox.Text); } };
            panel.Children.Add(globalSearchWrap);
            globalSearchBtn = MakeBtn("Search", true);
            globalSearchBtn.Tag = "PopularGlobalSearchBtnV1427";
            globalSearchBtn.FontWeight = FontWeights.SemiBold;
            globalSearchBtn.Height = 34; globalSearchBtn.Margin = new Thickness(0, 0, 6, 0);
            globalSearchBtn.Click += (s, e) => RunGlobalSearchV1427(globalSearchBox.Text);
            globalClearBtn = MakeBtn("Clear", false);
            globalClearBtn.Tag = "PopularGlobalClearBtnV1427";
            globalClearBtn.Height = 34; globalClearBtn.Margin = new Thickness(0, 0, 0, 0);
            globalClearBtn.ToolTip = "Clear the search and go back to the Browse Mods list.";
            globalClearBtn.Click += (s, e) => ClearGlobalSearchV1427();
            panel.Children.Add(globalSearchBtn);
            panel.Children.Add(globalClearBtn);
            return panel;
        }

        FrameworkElement BuildInlineFilterV1427()
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = false };
            inlineFilterWrap = new Grid { Width = 360, Height = 28, HorizontalAlignment = HorizontalAlignment.Left };
            inlineFilterBox = DarkBoxV1427("PopularInlineFilterV1427", 12.5);
            inlineFilterBox.BorderBrush = CardBorder;
            inlineFilterBox.ToolTip = "Filter the mods currently shown below as you type (no internet needed).";
            inlinePlaceholder = new TextBlock { Text = "Filter this list…", Foreground = Muted, FontSize = 12, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            inlineClearBtn = new Button { Tag = "PopularInlineClearV1427", Content = "✕", Width = 22, Height = 22, Padding = new Thickness(0), Margin = new Thickness(0, 0, 3, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, Foreground = Muted,
                BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Visibility = Visibility.Collapsed, ToolTip = "Clear this filter" };
            inlineClearBtn.Click += (s, e) => { inlineFilterBox.Text = ""; inlineFilterBox.Focus(); };
            inlineFilterWrap.Children.Add(inlineFilterBox);
            inlineFilterWrap.Children.Add(inlinePlaceholder);
            inlineFilterWrap.Children.Add(inlineClearBtn);
            inlineFilterBox.TextChanged += (s, e) =>
            {
                bool any = inlineFilterBox.Text.Length > 0;
                inlinePlaceholder.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
                inlineClearBtn.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                ApplyInlineFilterOnlyV1427();
            };
            row.Children.Add(inlineFilterWrap);
            return row;
        }

        PopularResult DisplayedBaseV1427() { return SearchActiveV1427 ? SearchResultV1427 : CurrentResult; }

        void ApplyInlineFilterOnlyV1427()
        {
            var res = DisplayedBaseV1427();
            if (res != null && res.Ok) Render(res);
            else if (res != null && inlineFilterBox != null && inlineFilterBox.Text.Length > 0) { }
        }

        public void RunGlobalSearchV1427(string query)
        {
            query = (query ?? "").Trim();
            // v1.7.130: search follows the current list kind -- a
            // homebrew category filters the curated catalog, a
            // GameBanana ranking searches GameBanana, a GitHub
            // ranking searches GitHub, in whichever menu.
            if (listKindV17130 == 2) { if (globalSearchBox.Text != query) globalSearchBox.Text = query; LoadHomebrewV17113(CurrentMode, query.Length == 0 ? null : query); return; }
            if (query.Length == 0) { ClearGlobalSearchV1427(); return; }
            if (globalSearchBox.Text != query) globalSearchBox.Text = query;
            if (!SearchActiveV1427)
            {
                ModeBeforeSearchV1427 = CurrentMode;
                popularBeforeSearchV1427 = CurrentResult;
            }
            SearchActiveV1427 = true;
            ActiveSearchQueryV1427 = query;
            int seq = ++searchSeqV1427;
            loadSeq++;   // ignore any in-flight popular load
            SearchFinishedForTestV1427 = false;
            loading.Visibility = Visibility.Visible;
            sourceBadge.Text = "";
            statusText.Text = "Searching " + (listKindV17130 == 1 ? "all Smash Ultimate mods on GameBanana" : "Switch homebrew & plugins on GitHub") + " for \"" + query + "\"…";
            HighlightModes();
            bool smash = listKindV17130 == 1;
            Task.Run(() =>
            {
                PopularResult res = smash ? PopularSearchV1427.SearchSmash(query) : PopularSearchV1427.SearchSwitch(query);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (seq != searchSeqV1427 || !SearchActiveV1427) return;
                    loading.Visibility = Visibility.Collapsed;
                    SearchResultV1427 = res;
                    ApplySearchResultV1427(res, query);
                    SearchFinishedForTestV1427 = true;
                    MarkSearchAppliedV1433();   // v1.4.33: wait for streamed cards
                    if (res.Ok) EnrichAsync(res, loadSeq);
                }));
            });
        }

        void ApplySearchResultV1427(PopularResult res, string query)
        {
            if (res == null || !res.Ok)
            {
                ClearListV1433();
                RenderedCount = 0; RenderedNamesForTestV1427.Clear();
                InstallButtonsForTest.Clear(); DetailsButtonsForTestV1762.Clear(); InstallLabelsForTest.Clear();
                sourceBadge.Text = "Search";
                sourceBadge.Foreground = Muted;
                string msg = (res != null && res.Error.Length > 0 ? res.Error : "No results.") + "  Click Clear to go back to the Browse Mods list.";
                statusText.Text = msg;
                AddListItemV1433(new TextBlock { Text = msg, Foreground = Muted, Margin = new Thickness(8, 20, 8, 8), TextWrapping = TextWrapping.Wrap, FontSize = 14 });
                return;
            }
            sourceBadge.Text = "🔎 Search results";
            sourceBadge.Foreground = Accent;
            statusText.Text = "\"" + query + "\" · " + res.Items.Count + " result" + (res.Items.Count == 1 ? "" : "s") + " · " + res.Note + " · Clear returns to Browse Mods";
            Render(res);
            log("Browse Mods search (" + (listKindV17130 == 1 ? "Smash" : "Switch") + ", \"" + query + "\"): " + res.Items.Count + " result(s).");
        }

        public void ClearGlobalSearchV1427()
        {
            searchSeqV1427++;
            globalSearchBox.Text = "";
            bool wasActive = SearchActiveV1427;
            SearchActiveV1427 = false;
            ActiveSearchQueryV1427 = null;
            SearchResultV1427 = null;
            SearchFinishedForTestV1427 = true;
            loading.Visibility = Visibility.Collapsed;
            refreshBtn.IsEnabled = true;
            if (!wasActive) return;
            string mode = ModeBeforeSearchV1427 ?? DefaultModeV17130();   // v1.7.130
            if (popularBeforeSearchV1427 != null)
            {
                CurrentMode = mode;
                HighlightModes();
                Apply(popularBeforeSearchV1427, true);
            }
            else Load(mode, false);
        }

        // v1.7.113
        public PopularModsDialog LastHomebrewDialogForTestV17113;
        public PopularModsDialog LastPopularDialogForTestV17129;
        // v1.7.129 (Eric, corrected): Popular Mods <-> Homebrew is a
        // same-window toggle -- no window closes or opens.
        public void OpenHomebrewV17113() { if (!HomebrewModeV17113) TogglePopularHomebrewV17129(true); else Load(HomebrewPopularV17113.Modes[0], false); }
        public void OpenPopularV17129() { if (HomebrewModeV17113) TogglePopularHomebrewV17129(false); }
        void TogglePopularHomebrewV17129(bool toHomebrew)
        {
            if (EmulatorModeV200.On) return;   // v2.0.0
            if (toHomebrew) returnSmashV17129 = Smash;
            HomebrewModeV17113 = toHomebrew;
            Smash = toHomebrew ? false : returnSmashV17129;
            installedRows = toHomebrew ? (homebrewRowsV17113 ?? popularRowsV17129) : popularRowsV17129;
            installAction = toHomebrew ? (homebrewInstallActionV17113 ?? popularInstallV17129) : popularInstallV17129;
            Title = HomebrewModeV17113 ? "Popular Homebrew — GitHub / hb-appstore" : Smash ? "Browse Mods — Smash, live from GameBanana" : "Browse Mods — Switch, live from GitHub";
            SearchActiveV1427 = false; SearchResultV1427 = null; searchSeqV1427++; loadSeq++;
            CurrentResult = null; RenderedCount = 0;
            CurrentMode = DefaultModeV17130();
            RouteKindV17130(PopularModsV1421.ModeKindV17130(CurrentMode, OriginSmashV17130));
            BuildUi();
            HighlightModes();
            if (toHomebrew) LastHomebrewDialogForTestV17113 = this; else LastPopularDialogForTestV17129 = this;
            Load(CurrentMode, false);
        }

        void LoadHomebrewV17113(string mode, string query)
        {
            RouteKindV17130(2);   // v1.7.130: homebrew category in any menu
            CurrentMode = string.IsNullOrEmpty(mode) || PopularModsV1421.ModeKindV17130(mode, OriginSmashV17130) != 2
                ? HomebrewPopularV17113.Modes[0] : mode;
            HighlightModes();
            loadSeq++;
            loading.Visibility = Visibility.Collapsed;
            refreshBtn.IsEnabled = true;
            if (EmulatorModeV200.On)   // v2.0.0
            {
                CurrentMode = EmulatorBrowseV200.Mode;
                HighlightModes();
                var er = EmulatorBrowseV200.Result(query);
                CurrentResult = er;
                sourceBadge.Text = "● Emulator favorites";
                sourceBadge.Foreground = Green;
                statusText.Text = CurrentMode + " · " + er.Items.Count + " mods · " + er.Note;
                Render(er);
                LastLoadFinishedForTest = true;
                log("Browse Mods (Emulator Favorites): " + er.Items.Count + " entries.");
                return;
            }
            var res = HomebrewPopularV17113.Result(CurrentMode, query);
            CurrentResult = res;
            sourceBadge.Text = "● Curated homebrew";
            sourceBadge.Foreground = new SolidColorBrush(Color.FromRgb(0x41, 0x69, 0xE1));
            statusText.Text = CurrentMode + " · " + res.Items.Count + " apps · " + res.Note;
            Render(res);
            LastLoadFinishedForTest = true;
            log("Popular Homebrew (" + CurrentMode + "): " + res.Items.Count + " entries.");
        }

        void HighlightModes()
        {
            foreach (var kv in modeButtons)
            {
                bool on = kv.Key == CurrentMode;
                kv.Value.Background = on && !SearchActiveV1427 ? Accent : Panel2;
                kv.Value.FontWeight = on && !SearchActiveV1427 ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        // v1.7.130 (Eric): merged buttons -- content follows the
        // button kind in every menu (homebrew category -> curated
        // catalog, GitHub ranking -> live GitHub, GameBanana
        // ranking -> live GameBanana), Smash menu included.
        public void Load(string mode, bool forceRefresh)
        {
            int kind = PopularModsV1421.ModeKindV17130(mode, OriginSmashV17130);
            RouteKindV17130(kind);
            if (kind == 2) { SearchActiveV1427 = false; SearchResultV1427 = null; LoadHomebrewV17113(mode, null); return; }
            LoadV1433(mode, forceRefresh);
        }

        // Background enrichment: GameBanana ProfilePage (downloads + Wi-Fi Safe flag) / GitHub latest release tag.
        // v1.4.31: enrichment no longer rebuilds the whole card list after EVERY item (up to 20 full UI rebuilds that reset
        // scrolling and stalled the UI thread). Results are applied in place, and the list is rebuilt at most about once
        // every 400 ms, only when the user is not scrolling. Work stops when the dialog closes or a newer load starts.
        public int RenderPassesForTestV1431 = 0;
        public int EnrichUiUpdatesForTestV1431 = 0;
        volatile bool closedV1431 = false;
        DateTime lastScrollV1431 = DateTime.MinValue;

        void EnrichAsync(PopularResult res, int seq)
        {
            var items = res.Items.ToList();
            bool smash = listKindV17130 == 1;   // v1.7.130: enrich by list kind, not menu
            string modeAtStartV1434 = CurrentMode;   // v1.4.34
            bool searchAtStartV1434 = SearchActiveV1427 && SearchResultV1427 == res;
            Task.Run(() =>
            {
                bool pending = false;
                bool anyChangedV1434 = false;
                DateTime lastUi = DateTime.MinValue;
                for (int i = 0; i < items.Count; i++)
                {
                    var e = items[i];
                    if (closedV1431 || seq != loadSeq)
                    {
                        SaveEnrichedDiskCacheV1434(res, smash, modeAtStartV1434, searchAtStartV1434, anyChangedV1434);   // v1.4.34
                        return;
                    }
                    bool changed = false;
                    try
                    {
                        if (smash)
                        {
                            string before = (e.SafetyLabel ?? "") + "|" + e.Downloads;
                            string json = PopularModsV1421.HttpGet(PopularModsV1421.GbProfileUrl(e), false);
                            PopularModsV1421.ApplyGbProfile(e, json);
                            changed = before != (e.SafetyLabel ?? "") + "|" + e.Downloads;
                        }
                        else if (e.LatestTag.Length == 0)
                        {
                            e.LatestTag = PopularModsV1421.LatestReleaseTag(e.Repo);
                            changed = e.LatestTag.Length > 0;
                        }
                    }
                    catch { }
                    if (changed) pending = true;
                    if (changed) anyChangedV1434 = true;
                    bool last = i == items.Count - 1;
                    if (pending && (last || (DateTime.UtcNow - lastUi).TotalMilliseconds >= 400))
                    {
                        pending = false;
                        lastUi = DateTime.UtcNow;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (closedV1431 || seq != loadSeq || !(CurrentResult == res || (SearchActiveV1427 && SearchResultV1427 == res))) return;
                            EnrichUiUpdatesForTestV1431++;
                            if ((DateTime.UtcNow - lastScrollV1431).TotalMilliseconds < 600 && !last) { pendingLaterV1431(res, seq); return; }
                            UpdateCardsInPlaceV1433(res);   // v1.4.33: no rebuild, scroll offset untouched
                        }));
                    }
                }
                // v1.4.34: persist the enriched list (Wi-Fi Safe labels, downloads, latest tags) so reopening shows it straight from disk.
                SaveEnrichedDiskCacheV1434(res, smash, modeAtStartV1434, searchAtStartV1434, anyChangedV1434);
            });
        }

        // v1.4.34
        public int EnrichedDiskSavesForTestV1434 = 0;
        void SaveEnrichedDiskCacheV1434(PopularResult res, bool smash, string mode, bool search, bool changed)
        {
            if (!changed || search || res == null || !res.Ok || string.IsNullOrEmpty(mode)) return;
            try { PopularDiskCacheV1433.Save(smash, mode, res); EnrichedDiskSavesForTestV1434++; } catch { }
        }

        void pendingLaterV1431(PopularResult res, int seq)
        {
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                if (closedV1431 || seq != loadSeq || !(CurrentResult == res || (SearchActiveV1427 && SearchResultV1427 == res))) return;
                UpdateCardsInPlaceV1433(res);   // v1.4.33: no rebuild, scroll offset untouched
            };
            t.Start();
        }

        void Apply(PopularResult res, bool fromCache)
        {
            CurrentResult = res;
            if (res == null || !res.Ok)
            {
                ClearListV1433();
                RenderedCount = 0;
                sourceBadge.Text = "Unavailable";
                sourceBadge.Foreground = Muted;
                string msg = (res != null && res.Error.Length > 0 ? res.Error : "No mods available to browse.") + "  Check your internet connection and click Refresh.";
                statusText.Text = msg;
                AddListItemV1433(new TextBlock { Text = msg, Foreground = Muted, Margin = new Thickness(8, 20, 8, 8), TextWrapping = TextWrapping.Wrap, FontSize = 14 });
                return;
            }
            if (res.Source == "live") { sourceBadge.Text = fromCache ? "● Live (cached this session)" : "● Live"; sourceBadge.Foreground = Green; }
            else if (res.Source == "cached") { sourceBadge.Text = "● Cached fallback"; sourceBadge.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23)); }
            else { sourceBadge.Text = "● Curated fallback"; sourceBadge.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23)); }
            statusText.Text = CurrentMode + " · " + res.Items.Count + " mods · " + res.Note + " · fetched " + res.FetchedAt.ToString("HH:mm");
            Render(res);
            log("Browse Mods (" + (listKindV17130 == 1 ? "Smash" : listKindV17130 == 2 ? "Homebrew" : "Switch") + ", " + CurrentMode + "): " + res.Items.Count + " entries, source=" + res.Source + ".");
        }

        public void RefreshInstalledBadges() { var d = DisplayedBaseV1427(); if (d != null && d.Ok) Render(d); }

        void Render(PopularResult res)
        {
            RenderStreamingV1433(res);   // v1.4.33: stream cards in tiny background-priority chunks into the virtualized list
        }

        Border MakeCard(PopularModEntry e)
        {
            bool smashCard = listKindV17130 == 1;   // v1.7.130: card follows list kind, not menu
            var card = new Border { Background = CardBg, BorderBrush = CardBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(8) };
            var row = new DockPanel { LastChildFill = true };

            var rank = new TextBlock { Text = "#" + e.Rank, Width = 34, Foreground = Muted, FontWeight = FontWeights.Bold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rank, Dock.Left);
            row.Children.Add(rank);

            if (smashCard)
            {
                var img = new Image { Stretch = Stretch.UniformToFill };
                var thumb = new Border { Width = 96, Height = 54, CornerRadius = new CornerRadius(4), Background = Panel2, BorderBrush = CardBorder, BorderThickness = new Thickness(1), ClipToBounds = true, Margin = new Thickness(0, 0, 10, 0), Child = img, Cursor = Cursors.Hand, ToolTip = ImageLightbox.ExpandTooltip };
                thumb.Clip = new RectangleGeometry(new Rect(0, 0, 94, 52), 3, 3);
                var ee = e;
                // v1.7.63: gallery lightbox — full image list fetched lazily (session-cached details)
                ImageLightbox.AttachExpandGallery(thumb, () => ee.Name, () => ee.ThumbnailUrl, () => img.Source,
                    () => { var d = EssentialsDetailsFetcherV171.Fetch(ee.PageUrl ?? ""); return d != null ? d.ImageUrls : null; });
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
            var details = MakeBtn("Details", false);   // v1.7.62
            details.ToolTip = "Thumbnail, stats and full description from " + (smashCard ? "GameBanana" : "GitHub") + ".";
            details.Padding = new Thickness(10, 4, 10, 4);
            var detailsEntry = e;
            details.Click += (s, ev) =>
            {
                try { MainWindow.ShowDetailsWindowV1777(this, new PopularDetailsDialogV1762(this, detailsEntry, smashCard, InstallForKindV17130(listKindV17130))); }
                catch (Exception ex) { MainWindow.NotifyDetailsErrorV1777(this, detailsEntry.Name, ex); }
            };
            actions.Children.Add(details);
            DetailsButtonsForTestV1762.Add(details);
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
            else inst.ToolTip = listKindV17130 == 2 ? "Install to " + (e.TargetPathV17113.Length > 0 ? e.TargetPathV17113 : "switch/") + " on the SD card using the existing GitHub install flow." : "Install using the existing " + (smashCard ? "GameBanana install flow (Wi-Fi safety + conflict warnings)" : "GitHub install flow (Online Risk warning)") + ".";
            if (e.OpenPageOnlyV200) { inst.Content = "Open Page"; inst.ToolTip = "Open the official page: " + e.PageUrl; }   // v2.0.0
            else if (EmulatorModeV200.On && listKindV17130 == 2) inst.ToolTip = "Install to " + e.TargetPathV17113 + ".";
            var routedInstall = InstallForKindV17130(listKindV17130);
            inst.Click += (s, ev) => { if (routedInstall != null) routedInstall(entry); RefreshInstalledBadges(); };
            actions.Children.Add(inst);
            InstallButtonsForTest.Add(inst);
            InstallLabelsForTest.Add(Convert.ToString(inst.Content));
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nameRow = new WrapPanel();
            nameRow.Children.Add(new TextBlock { Text = e.Name, Foreground = Fg, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 8, 0) });
            Border safetyBadgeV1434 = null; TextBlock riskLabelV1434 = null; Panel riskWrapV1434 = null;
            if (smashCard) { safetyBadgeV1434 = Badge(e.SafetyLabel, SafetyClassifier.BrushForLevel(e.SafetyLevel), e.SafetyReason); nameRow.Children.Add(safetyBadgeV1434); }
            else
            {
                // v1.4.31: self-explanatory Popular Switch Mods risk badge: "Online Risk:" label + [Low] / [Caution] / [High / Offline]
                var riskWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Tag = "PopularRiskV1431" };
                string riskTip = OnlineRiskTooltipV1431(e);
                riskWrap.Children.Add(new TextBlock { Text = "Online Risk:", Tag = "PopularRiskLabelV1431", Foreground = Muted, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), ToolTip = riskTip });
                var rb = Badge("[" + e.SafetyLabel + "]", SafetyClassifier.BrushForLevel(e.SafetyLevel), riskTip);
                rb.Tag = "PopularRiskBadgeV1431";
                riskWrap.Children.Add(rb);
                riskWrap.ToolTip = riskTip;
                nameRow.Children.Add(riskWrap);
                safetyBadgeV1434 = rb; riskLabelV1434 = (TextBlock)riskWrap.Children[0]; riskWrapV1434 = riskWrap;   // v1.4.34
            }
            if (e.Installed) nameRow.Children.Add(Badge("Installed", Green, "Already present on the Switch / SD card"));
            if (smashCard && e.Period.Length > 0) nameRow.Children.Add(Badge("Top: " + e.Period, Muted, "GameBanana Top Subs period"));
            info.Children.Add(nameRow);

            var meta = new List<string>();
            if (smashCard)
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
                if (e.SourceLabelV17113.Length > 0) meta.Add(e.SourceLabelV17113);
                if (e.TargetPathV17113.Length > 0) meta.Add(e.TargetPathV17113);
            }
            if (e.Updated.HasValue) meta.Add("Updated " + e.Updated.Value.ToLocalTime().ToString("yyyy-MM-dd"));
            var metaText = new TextBlock { Text = string.Join("  ·  ", meta.ToArray()), Foreground = Muted, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Tag = "PopularMetaV1433" };
            info.Children.Add(metaText);
            if (!smashCard && e.Description.Length > 0)
                info.Children.Add(new TextBlock { Text = e.Description, Foreground = Fg, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0.85 });
            row.Children.Add(info);
            card.Child = row;
            card.Tag = new CardStateV1433 { Entry = e, Meta = metaText, SafetyBadge = safetyBadgeV1434, SafetyText = safetyBadgeV1434 != null ? safetyBadgeV1434.Child as TextBlock : null, RiskLabel = riskLabelV1434, RiskWrap = riskWrapV1434 };   // v1.4.33 + v1.4.34 badge refs
            return card;
        }

        // v1.4.31
        public static string OnlineRiskTooltipV1431(PopularModEntry e)
        {
            string lvl = e != null ? (e.SafetyLabel ?? "") : "";
            string meaning;
            switch (lvl)
            {
                case "Low": meaning = "Low online risk: generally safe to use online."; break;
                case "Caution": meaning = "Caution: may affect online play or connect to Nintendo servers; review before using online."; break;
                case "High / Offline": meaning = "High online risk: use offline only (risk of detection / ban if used online)."; break;
                default: meaning = "Online risk unknown: review this item before using it online."; break;
            }
            string reason = e != null ? (e.SafetyReason ?? "") : "";
            return "Online Risk: " + lvl + " — " + meaning + (reason.Length > 0 ? "\n" + reason : "");
        }

        static Border Badge(string text, Brush color, string tip)
        {
            var b = new Border { BorderBrush = color, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = string.IsNullOrEmpty(tip) ? null : tip };
            b.Child = new TextBlock { Text = text, Foreground = color, FontSize = 11, FontWeight = FontWeights.SemiBold };
            return b;
        }

        static readonly Dictionary<string, BitmapSource> ThumbCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        // v1.4.31: bounded thumbnail pipeline — at most 3 concurrent downloads/decodes, cancelled when the dialog closes.
        readonly System.Threading.CancellationTokenSource thumbCancelV1431 = new System.Threading.CancellationTokenSource();
        static readonly System.Threading.SemaphoreSlim ThumbGateV1431 = new System.Threading.SemaphoreSlim(3, 3);
        public static int ThumbConcurrencyPeakForTestV1431 = 0;
        static int thumbActiveV1431 = 0;

        async void LoadThumbAsync(string url, Image img)
        {
            if (string.IsNullOrEmpty(url) || GbThumbnails.DisableLoading) return;
            BitmapSource cached;
            lock (ThumbCache) ThumbCache.TryGetValue(url, out cached);
            if (cached != null) { img.Source = cached; return; }
            var token = thumbCancelV1431.Token;
            try
            {
                await Task.Run(async () =>
                {
                    await ThumbGateV1431.WaitAsync(token).ConfigureAwait(false);
                    try
                    {
                        if (token.IsCancellationRequested) return;
                        lock (ThumbCache) ThumbCache.TryGetValue(url, out cached);
                        if (cached == null)
                        {
                            int now = System.Threading.Interlocked.Increment(ref thumbActiveV1431);
                            if (now > ThumbConcurrencyPeakForTestV1431) ThumbConcurrencyPeakForTestV1431 = now;
                            try
                            {
                                byte[] bytes = GbThumbnails.DownloadHook != null ? GbThumbnails.DownloadHook(url) : Download(url);
                                if (bytes == null || bytes.Length == 0) return;
                                cached = GbThumbnails.Decode(bytes);   // DecodePixelWidth bounded + frozen, off the UI thread
                                if (cached == null) return;
                                lock (ThumbCache) ThumbCache[url] = cached;
                            }
                            finally { System.Threading.Interlocked.Decrement(ref thumbActiveV1431); }
                        }
                    }
                    finally { ThumbGateV1431.Release(); }
                    var bmp = cached;
                    if (bmp != null && !token.IsCancellationRequested)
                        await Dispatcher.InvokeAsync(new Action(() => { if (!closedV1431) img.Source = bmp; }));
                }, token).ConfigureAwait(true);
            }
            catch { }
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
