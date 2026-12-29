// v1.4.8: "Link Source…" dialog — link or override the GitHub repo / bundle a mod is updated from.
// Saves to custom_sources.json (next to updater_config.json) and refreshes only that row in place.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class LinkSourceDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromArgb(0xF2, 0x0D, 0x12, 0x1C));       // dark glass
        static readonly Brush Panel = new SolidColorBrush(Color.FromArgb(0xE6, 0x14, 0x1A, 0x27));
        static readonly Brush ComboBg = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30));
        static readonly Brush ComboFg = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x2B, 0x5D, 0xB8));
        static readonly Brush BorderCol = new SolidColorBrush(Color.FromRgb(0x3A, 0x45, 0x5C));

        readonly ComponentRow row;
        readonly Action<string> log;
        readonly Action onSaved;
        public readonly TextBox LinkBox;
        public readonly RadioButton ScopeSingle, ScopeBundle;
        public readonly StackPanel SuggestionsPanel;
        public readonly TextBlock StatusText, FilesText, CurrentText;
        public readonly Button SaveBtn, ResetBtn;
        public TextBlock BundleHelp;
        public List<SourceSuggestion> Suggestions { get; private set; }
        public bool Changed { get; private set; }
        // v1.4.11: live GitHub candidate search
        public TextBox GhSearchBox;
        public Button GhSearchBtn;
        public TextBlock GhStatusText;
        public StackPanel GhResultsPanel;
        public ScrollViewer GhResultsScroll;
        public List<GhRepoCandidate> GhCandidates = new List<GhRepoCandidate>();
        public readonly List<Button> GhLinkButtons = new List<Button>();
        public int GhSearchRuns = 0;
        public bool AutoSearchEnabled = true;
        bool AutoSearchDone = false;
        int ghSearchSeq = 0;
        // v1.4.13: binary fingerprint + green Suggested Sources panel + confidence badges
        public Border SuggestionsBox;
        public TextBlock SuggestionsHeader;
        public TextBlock FingerprintText;
        public FingerprintResult Fingerprint { get; private set; }
        public List<FingerprintCandidate> DisplayedSuggestions = new List<FingerprintCandidate>();
        public readonly List<TextBlock> SuggestionBadges = new List<TextBlock>();
        public readonly List<TextBlock> GhBadges = new List<TextBlock>();
        public bool FingerprintEnabled = true;
        public bool FingerprintDone = false;
        public bool SuggestionsHighlighted { get; private set; }
        bool userEditedSearch = false;
        bool ghResultsShown = false;
        string lastGhQuery = "";
        GhSearchResult lastGhResult = null;

        public void RunGitHubSearch()
        {
            string q = (GhSearchBox.Text ?? "").Trim();
            int seq = ++ghSearchSeq;
            GhSearchRuns++;
            GhStatusText.Foreground = Muted;
            GhStatusText.Text = "Searching GitHub for \"" + q + "\"…";
            GhSearchBtn.IsEnabled = false;
            var t = new Thread(() =>
            {
                var res = GitHubRepoSearch.Search(q);
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (seq != ghSearchSeq) return;
                        GhSearchBtn.IsEnabled = true;
                        ShowGitHubResults(q, res);
                    }));
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public void ShowGitHubResults(string q, GhSearchResult res)
        {
            GhResultsPanel.Children.Clear();
            GhLinkButtons.Clear();
            GhBadges.Clear();
            ghResultsShown = res != null && res.Ok;
            lastGhResult = res; lastGhQuery = q;
            var files0 = SourceLinks.DetectedFiles(row);
            GhCandidates = res != null ? GitHubCandidateScore.Rank(res.Items, row != null ? row.Component : "", files0.Count > 0 ? files0[0] : "", Fingerprint) : new List<GhRepoCandidate>();
            if (res == null || !res.Ok)
            {
                GhStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                GhStatusText.Text = res != null ? res.Error : "GitHub search failed.";
                return;
            }
            GhStatusText.Foreground = Muted;
            if (GhCandidates.Count == 0)
            {
                GhStatusText.Text = "No GitHub repos found for \"" + q + "\". Try different words, or paste a repo link below.";
                return;
            }
            GhStatusText.Text = GhCandidates.Count + " candidate repo(s) for \"" + q + "\" — sorted by match confidence; click Link to use one.";
            foreach (var c in GhCandidates)
            {
                var cand = c;
                var line = new DockPanel();
                var link = B("Link", true);
                link.Padding = new Thickness(12, 2, 12, 2);
                link.Tag = cand.FullName;
                link.ToolTip = "Use " + cand.FullName + " as this mod's source";
                link.Click += (a, b) => SelectGitHubCandidate(cand);
                DockPanel.SetDock(link, Dock.Right);
                line.Children.Add(link);
                GhLinkButtons.Add(link);
                var gbadge = MakeBadge(cand.Confidence);
                DockPanel.SetDock(gbadge, Dock.Right);
                line.Children.Add(gbadge);
                GhBadges.Add((TextBlock)gbadge.Child);
                var txt = new StackPanel();
                var head = new TextBlock { TextWrapping = TextWrapping.Wrap };
                head.Inlines.Add(new System.Windows.Documents.Run(cand.FullName) { FontWeight = FontWeights.SemiBold, Foreground = ComboFg });
                head.Inlines.Add(new System.Windows.Documents.Run("   " + cand.StarsText + (cand.UpdatedText.Length > 0 ? "   " + cand.UpdatedText : "") + (cand.Fork ? "   fork" : "") + (cand.Archived ? "   archived" : "")) { Foreground = Muted, FontSize = 11.5 });
                txt.Children.Add(head);
                if (cand.Description.Length > 0)
                {
                    string d = cand.Description.Length > 120 ? cand.Description.Substring(0, 117) + "…" : cand.Description;
                    var desc = T(d, 11.5, Muted);
                    desc.TextWrapping = TextWrapping.NoWrap; desc.TextTrimming = TextTrimming.CharacterEllipsis;
                    txt.Children.Add(desc);
                }
                line.Children.Add(txt);
                GhResultsPanel.Children.Add(new Border { Background = Panel, BorderBrush = BorderCol, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 5, 8, 4), Margin = new Thickness(0, 0, 0, 4), Child = line });
            }
        }

        // One-click: put the candidate in the link box (single vs bundle choice stays as selected) and save + check it.
        public void SelectGitHubCandidate(GhRepoCandidate c)
        {
            if (c == null) return;
            LinkBox.Text = c.FullName;
            StatusText.Text = "Selected " + c.FullName + "…";
            SaveAndCheck();
        }

        // v1.4.13: confidence badge, same color coding as the GameBanana match confidence
        public static string BadgeText(int confidence) { return Math.Max(0, Math.Min(100, confidence)) + "% match"; }
        public static Color BadgeColor(int confidence)
        {
            if (confidence >= 80) return Color.FromRgb(0x4A, 0xDE, 0x80);
            if (confidence >= 60) return Color.FromRgb(0xFF, 0xB8, 0x4D);
            return Color.FromRgb(0x94, 0xA3, 0xB8);
        }
        public static Border MakeBadge(int confidence)
        {
            var col = BadgeColor(confidence);
            return new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x33, col.R, col.G, col.B)),
                BorderBrush = new SolidColorBrush(col), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = BadgeText(confidence), Foreground = new SolidColorBrush(col), FontSize = 11.5, FontWeight = FontWeights.SemiBold }
            };
        }

        static readonly Brush GreenPanelBg = new SolidColorBrush(Color.FromArgb(0xCC, 0x11, 0x35, 0x26));
        static readonly Brush GreenPanelBorder = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
        static readonly Brush GreenHeader = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
        static readonly Brush GreenItemBg = new SolidColorBrush(Color.FromArgb(0xB3, 0x0B, 0x2A, 0x1D));
        static readonly Brush GreenItemBorder = new SolidColorBrush(Color.FromArgb(0x99, 0x22, 0xC5, 0x5E));

        public void RenderSuggestions()
        {
            SuggestionsPanel.Children.Clear();
            SuggestionBadges.Clear();
            DisplayedSuggestions = BinaryFingerprint.MergeSuggestions(Suggestions, Fingerprint);
            bool green = DisplayedSuggestions.Count > 0;
            SuggestionsHighlighted = green;
            if (SuggestionsBox != null)
            {
                SuggestionsBox.Background = green ? GreenPanelBg : Panel;
                SuggestionsBox.BorderBrush = green ? GreenPanelBorder : BorderCol;
                SuggestionsBox.BorderThickness = new Thickness(green ? 1.5 : 1);
            }
            if (SuggestionsHeader != null)
            {
                SuggestionsHeader.Text = green ? "Suggested Sources — Most Likely" : "Suggested Sources";
                SuggestionsHeader.Foreground = green ? GreenHeader : Fg;
            }
            if (!green) SuggestionsPanel.Children.Add(T("No known canonical source for this mod — check the live GitHub matches or paste a GitHub repo or release link below.", 12, Muted));
            foreach (var s in DisplayedSuggestions)
            {
                var sg = s;
                var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var use = B("Use", false); use.Padding = new Thickness(10, 2, 10, 2); use.Margin = new Thickness(8, 0, 0, 0);
                use.Click += (a, b) => ApplyFingerprintSuggestion(sg);
                DockPanel.SetDock(use, Dock.Right);
                line.Children.Add(use);
                var badge = MakeBadge(sg.Confidence);
                DockPanel.SetDock(badge, Dock.Right);
                line.Children.Add(badge);
                SuggestionBadges.Add((TextBlock)badge.Child);
                var txt = new StackPanel();
                txt.Children.Add(T((sg.Mode == "bundle" ? "[Bundle] " : "[Single repo] ") + sg.Label + "  (" + sg.Repo + ")", 12, ComboFg, true));
                if (sg.Note.Length > 0) txt.Children.Add(T(sg.Note, 11.5, green ? new SolidColorBrush(Color.FromRgb(0xC9, 0xD6, 0xCF)) : Muted));
                if (sg.FromFingerprint && sg.Reason.Length > 0) txt.Children.Add(T(sg.Reason, 11, GreenHeader));
                line.Children.Add(txt);
                SuggestionsPanel.Children.Add(new Border { Background = green ? GreenItemBg : Panel, BorderBrush = green ? GreenItemBorder : BorderCol, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 5, 8, 3), Margin = new Thickness(0, 0, 0, 4), Child = line });
            }
        }

        public void ApplyFingerprintSuggestion(FingerprintCandidate s)
        {
            if (s == null) return;
            LinkBox.Text = s.Repo;
            if (s.Mode == "bundle") ScopeBundle.IsChecked = true; else ScopeSingle.IsChecked = true;
            StatusText.Text = "Selected " + s.Label + ". Click Save & Check.";
        }

        // v1.4.13: asynchronous binary fingerprint (read-only, SD or FTP)
        public void StartFingerprint()
        {
            if (!FingerprintEnabled) { FingerprintDone = true; FingerprintText.Text = ""; if (AutoSearchEnabled && !AutoSearchDone) { AutoSearchDone = true; RunGitHubSearch(); } return; }
            FingerprintText.Text = "Scanning binary fingerprint…";
            var t = new Thread(() =>
            {
                FingerprintResult fp;
                try { fp = BinaryFingerprint.InspectRow(row); } catch (Exception ex) { fp = new FingerprintResult { Error = ex.GetType().Name }; }
                try { Dispatcher.BeginInvoke(new Action(() => ApplyFingerprint(fp))); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public void ApplyFingerprint(FingerprintResult fp)
        {
            Fingerprint = fp;
            FingerprintDone = true;
            FingerprintText.Text = fp != null ? fp.StatusLine : "";
            FingerprintText.ToolTip = fp != null && fp.DetectedSignals.Count > 0 ? string.Join("\n", fp.DetectedSignals.ToArray()) : null;
            RenderSuggestions();
            if (fp != null && fp.Ok && fp.ImprovedSearchQuery.Length > 0 && !userEditedSearch && GhSearchRuns == 0)
                GhSearchBox.Text = fp.ImprovedSearchQuery;
            if (AutoSearchEnabled && !AutoSearchDone) { AutoSearchDone = true; RunGitHubSearch(); }
            else if (ghResultsShown && lastGhResult != null) ShowGitHubResults(lastGhQuery, lastGhResult);
        }

        public Button GbSearchBtn;   // v1.4.14: Smash Plugin rows only
        public bool GameBananaLinked = false;
        public static Func<LinkSourceDialog, ComponentRow, bool> GameBananaMatcherHookForTest = null;

        public static bool IsSmashPluginRow(ComponentRow r)
        {
            if (r == null || r.IsCosmeticMod) return false;
            if ((r.Category ?? "") == "Smash Plugin") return true;
            string p = (r.SwitchPath ?? "").Replace('\\', '/').ToLowerInvariant();
            return p.Contains("/skyline/plugins/") && p.EndsWith(".nro");
        }

        public void OpenGameBananaMatcher()
        {
            if (row == null) return;
            if (GameBananaMatcherHookForTest != null) { GameBananaMatcherHookForTest(this, row); return; }
            Action afterDone = () => { var mw = Owner as MainWindow; if (mw != null) mw.ReloadLinkedGameBananaRowForTest(row); };
            var dlg = new GameBananaCandidatesDialog(Owner, row, log, afterDone);
            string gbBefore = row.GameBananaId ?? "";
            dlg.ShowDialog();
            if (!string.IsNullOrEmpty(row.GameBananaId) && row.GameBananaId != gbBefore)
            {
                GameBananaLinked = true; Changed = true;
                StatusText.Text = "Linked to GameBanana #" + row.GameBananaId + ".";
                Close();
            }
        }

        public bool SkipValidationForTest = false;
        public NormalizedLink LastNormalized { get; private set; }

        static TextBlock T(string s, double size, Brush b, bool bold = false)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = b, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
        }

        static Button B(string text, bool primary)
        {
            return new Button { Content = text, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0), Foreground = Brushes.White, Background = primary ? Accent : new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3A)), BorderBrush = BorderCol, BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand };
        }

        // v1.4.23: opt-in Deep Scan + 2-page switcher (Page 1: Quick Match | Page 2: Deep Scan Results)
        public static Action<ComponentRow> DeepScanHookForTest = null;
        public Action<ComponentRow> OnDeepScanRequested;
        public Button DeepScanBtnForTest { get; private set; }
        public Button Page1BtnForTest { get; private set; }
        public Button Page2BtnForTest { get; private set; }
        public int ActivePageIndexForTest { get; private set; }
        public DeepScanGhResult DeepResultForTest { get; private set; }
        UIElement quickMatchContainer;
        UIElement deepScanContainer;

        public void SwitchPageForTest(int pageIndex)
        {
            PageLoadBarV221.Pulse(this);   // v2.2.1
            ActivePageIndexForTest = pageIndex == 1 ? 1 : 0;
            if (quickMatchContainer != null) quickMatchContainer.Visibility = ActivePageIndexForTest == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (deepScanContainer != null) deepScanContainer.Visibility = ActivePageIndexForTest == 1 ? Visibility.Visible : Visibility.Collapsed;
            var idle = new SolidColorBrush(Color.FromRgb(0x22, 0x27, 0x33));
            if (Page1BtnForTest != null) Page1BtnForTest.Background = ActivePageIndexForTest == 0 ? Accent : idle;
            if (Page2BtnForTest != null) Page2BtnForTest.Background = ActivePageIndexForTest == 1 ? Accent : idle;
        }

        public LinkSourceDialog(Window owner, ComponentRow r, Action<string> log, Action onSaved)
            : this(owner, r, log, onSaved, null, false) { }

        public LinkSourceDialog(Window owner, ComponentRow r, Action<string> log, Action onSaved, DeepScanGhResult deepResult, bool openOnDeepPage)
        {
            DeepResultForTest = deepResult;
            row = r; this.log = log; this.onSaved = onSaved;
            if (owner != null && owner.IsVisible) Owner = owner;
            Title = "Link Source — " + (r != null ? r.Component : "");
            Width = 680; SizeToContent = SizeToContent.Height; MaxHeight = 760;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            if (owner != null) { try { Icon = owner.Icon; } catch { } }

            var root = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            root.Children.Add(T("Link Source", 18, Fg, true));
            root.Children.Add(T("Mod: " + (r != null ? r.Component : ""), 13, ComboFg, true));
            var files = SourceLinks.DetectedFiles(r);
            FilesText = T("Detected file(s): " + (files.Count > 0 ? string.Join(", ", files.ToArray()) : "(none detected)"), 12, Muted);
            root.Children.Add(FilesText);
            var eff = SourceLinks.ResolveRow(r);
            string cur = eff.Unlinked ? "No source linked (Bundled / custom)." : ("Current source: " + eff.Repo + (eff.IsBundle ? "  ·  bundle " + (eff.BundleName.Length > 0 ? eff.BundleName : eff.BundleId) : "") + (eff.FromCustom ? "  ·  linked by you" : "  ·  catalog default"));
            CurrentText = T(cur, 12, Muted);
            root.Children.Add(CurrentText);
            string note = SourceLinks.SourceNote(r != null ? r.CatalogId : "");
            if (note.Length > 0) root.Children.Add(T(note, 12, new SolidColorBrush(Color.FromRgb(0x7E, 0xB6, 0xFF))));

            // v1.4.23: 2-page switcher (Page 1: Quick Match | Page 2: Deep Scan Results) + opt-in Deep Scan button
            var tabBar = new DockPanel { Margin = new Thickness(0, 8, 0, 2) };
            DeepScanBtnForTest = B("Deep Scan", false);
            DeepScanBtnForTest.Background = new SolidColorBrush(Color.FromRgb(0x7C, 0x3A, 0xED));
            DeepScanBtnForTest.ToolTip = "Extract deeper NRO/OVL strings, URLs & symbols and match GitHub release-asset filenames in the background";
            DockPanel.SetDock(DeepScanBtnForTest, Dock.Right);
            tabBar.Children.Add(DeepScanBtnForTest);
            var tabBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Page1BtnForTest = B("Quick Match", true);
            Page1BtnForTest.Margin = new Thickness(0, 0, 6, 0);
            Page2BtnForTest = B(deepResult != null ? ("Deep Scan Results (" + deepResult.Candidates.Count + ")") : "Deep Scan Results", false);
            Page2BtnForTest.Margin = new Thickness(0);
            tabBtns.Children.Add(Page1BtnForTest);
            tabBtns.Children.Add(Page2BtnForTest);
            tabBar.Children.Add(tabBtns);
            root.Children.Add(tabBar);

            var quickStack = new StackPanel();
            quickMatchContainer = quickStack;
            root.Children.Add(quickStack);

            // 2. Suggested sources (v1.4.13: whole panel highlighted green when there is at least one suggestion; confidence badges)
            quickStack.Children.Add(new Border { Height = 8 });
            SuggestionsPanel = new StackPanel();
            Suggestions = SourceLinks.Suggestions(r != null ? r.CatalogId : "", r != null ? r.Component : "");
            var sugInner = new StackPanel();
            SuggestionsHeader = T("Suggested Sources — click Use on a standalone repo or a bundle", 13, Fg, true);
            sugInner.Children.Add(SuggestionsHeader);
            FingerprintText = T(FingerprintEnabled ? "Scanning binary fingerprint…" : "", 11.5, new SolidColorBrush(Color.FromRgb(0xA7, 0xF3, 0xD0)));
            sugInner.Children.Add(FingerprintText);
            sugInner.Children.Add(SuggestionsPanel);
            SuggestionsBox = new Border { Background = Panel, BorderBrush = BorderCol, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 8, 10, 6), Child = sugInner };
            quickStack.Children.Add(SuggestionsBox);
            RenderSuggestions();

            // v1.4.11: live GitHub matches (searched automatically when the dialog opens)
            quickStack.Children.Add(new Border { Height = 8 });
            quickStack.Children.Add(T("Live GitHub matches", 13, Fg, true));
            var searchRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            GhSearchBtn = B("Search GitHub", false);
            GhSearchBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(GhSearchBtn, Dock.Right);
            searchRow.Children.Add(GhSearchBtn);
            GhSearchBox = new TextBox { Background = ComboBg, Foreground = ComboFg, CaretBrush = ComboFg, BorderBrush = BorderCol, BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5), Text = GitHubRepoSearch.QueryForRow(r) };
            GhSearchBox.KeyDown += (a, b) => { if (b.Key == System.Windows.Input.Key.Enter) { b.Handled = true; RunGitHubSearch(); } };
            GhSearchBox.TextChanged += (a, b) => { if (GhSearchBox.IsKeyboardFocusWithin) userEditedSearch = true; };
            searchRow.Children.Add(GhSearchBox);
            quickStack.Children.Add(searchRow);
            GhSearchBtn.Click += (a, b) => RunGitHubSearch();
            GhStatusText = T("Searching GitHub…", 11.5, Muted);
            quickStack.Children.Add(GhStatusText);
            GhResultsPanel = new StackPanel();
            GhResultsScroll = new ScrollViewer { Content = GhResultsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 230, Background = new SolidColorBrush(Color.FromArgb(0x66, 0x0A, 0x0D, 0x14)), Padding = new Thickness(4) };
            quickStack.Children.Add(new Border { BorderBrush = BorderCol, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Child = GhResultsScroll });

            // Page 2: Deep Scan Results view (v1.4.23)
            var deepStack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (deepResult == null)
            {
                deepStack.Children.Add(T("No Deep Scan results yet. Click \"Deep Scan\" above to inspect deeper NRO/OVL strings, URLs & symbols and match GitHub release-asset filenames in the background.", 12, Muted));
            }
            else
            {
                deepStack.Children.Add(T(deepResult.Summary, 12, new SolidColorBrush(Color.FromRgb(0xA7, 0xF3, 0xD0))));
                var listStack = new StackPanel();
                if (deepResult.Candidates.Count == 0)
                {
                    listStack.Children.Add(T("No deep scan matches found. Switch back to Quick Match to search manually.", 12, Muted));
                }
                else
                {
                    foreach (var dc in deepResult.Candidates)
                    {
                        var repoFull = dc.Repo.FullName;
                        var card = new Border { Background = Panel, BorderBrush = BorderCol, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 0, 6) };
                        var dp = new DockPanel();
                        var useBtn = B("Use", true);
                        useBtn.Margin = new Thickness(8, 0, 0, 0);
                        useBtn.VerticalAlignment = VerticalAlignment.Center;
                        useBtn.Click += (a, b) =>
                        {
                            LinkBox.Text = repoFull;
                            StatusText.Text = "Selected " + repoFull + " from Deep Scan. Click Save & Check.";
                        };
                        DockPanel.SetDock(useBtn, Dock.Right);
                        dp.Children.Add(useBtn);

                        var info = new StackPanel();
                        info.Children.Add(T(repoFull + "   (" + dc.Confidence + "%)" + (dc.Repo.Stars > 0 ? "  ·  " + dc.Repo.StarsText : ""), 12.5, Fg, true));
                        if (!string.IsNullOrEmpty(dc.Repo.Description))
                            info.Children.Add(T(dc.Repo.Description, 11.5, Muted));
                        var badges = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
                        foreach (var reason in dc.MatchReasons)
                        {
                            badges.Children.Add(new Border
                            {
                                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x3A, 0x5F)),
                                CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 0, 5, 2),
                                Child = new TextBlock { Text = reason, Foreground = Brushes.White, FontSize = 10.5 }
                            });
                        }
                        info.Children.Add(badges);
                        dp.Children.Add(info);
                        card.Child = dp;
                        listStack.Children.Add(card);
                    }
                }
                deepStack.Children.Add(new ScrollViewer { Content = listStack, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            }
            deepScanContainer = deepStack;
            root.Children.Add(deepStack);

            Page1BtnForTest.Click += (a, b) => SwitchPageForTest(0);
            Page2BtnForTest.Click += (a, b) => SwitchPageForTest(1);
            DeepScanBtnForTest.Click += (a, b) =>
            {
                if (DeepScanHookForTest != null) { DeepScanHookForTest(row); return; }
                var cb = OnDeepScanRequested;
                if (cb != null) { Close(); cb(row); return; }
                var mw = Owner as MainWindow;
                if (mw != null) { Close(); mw.StartBackgroundDeepScanV1423(row, false); }
            };
            SwitchPageForTest(openOnDeepPage && deepResult != null ? 1 : 0);

            // 3. Link text box
            root.Children.Add(new Border { Height = 8 });
            root.Children.Add(T("GitHub repo or release link", 13, Fg, true));
            LinkBox = new TextBox { Background = ComboBg, Foreground = ComboFg, CaretBrush = ComboFg, BorderBrush = BorderCol, BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5) };
            LinkBox.ToolTip = "owner/repo, https://github.com/owner/repo, a GitHub release/tag URL, or a direct https .zip/.nro/.ovl link";
            if (eff.FromCustom) LinkBox.Text = eff.Repo;
            root.Children.Add(LinkBox);
            root.Children.Add(T("Accepts owner/repo, https://github.com/owner/repo, a release/tag URL, or a direct https archive/file URL.", 11.5, Muted));

            // 4. Update scope
            root.Children.Add(new Border { Height = 6 });
            root.Children.Add(T("Link as", 13, Fg, true));
            var scopeRow = new StackPanel { Orientation = Orientation.Horizontal };
            ScopeSingle = new RadioButton { Content = "Single mod — this file updates on its own", Foreground = Fg, Margin = new Thickness(0, 0, 18, 0), GroupName = "scope" };
            ScopeBundle = new RadioButton { Content = "Bundle — part of a multi-mod release", Foreground = Fg, GroupName = "scope" };
            bool bundle = eff.IsBundle || (eff.Unlinked && Suggestions.Any(s => s.Mode == "bundle"));
            ScopeBundle.IsChecked = bundle; ScopeSingle.IsChecked = !bundle;
            scopeRow.Children.Add(ScopeSingle); scopeRow.Children.Add(ScopeBundle);
            root.Children.Add(scopeRow);
            BundleHelp = T("", 11.5, new SolidColorBrush(Color.FromRgb(0x7E, 0xB6, 0xFF)));
            root.Children.Add(BundleHelp);
            Action refreshHelp = () =>
            {
                BundleHelp.Text = ScopeBundle.IsChecked == true
                    ? "Bundle mode: pick a suggested bundle above or paste the bundle's GitHub repo / release URL. Every mod linked to the same repo / bundle is grouped automatically: Update offers \"Update whole bundle (recommended)\", and Push Updates to Switch updates the whole bundle together."
                    : "Single mode: this mod updates individually from the linked source, like any other mod (shared-ABI compatibility checks still apply).";
            };
            ScopeBundle.Checked += (a, b) => refreshHelp(); ScopeSingle.Checked += (a, b) => refreshHelp();
            refreshHelp();

            StatusText = T("", 12, Muted); StatusText.Margin = new Thickness(0, 8, 0, 4);
            root.Children.Add(StatusText);

            // v1.4.14: Smash plugins (many moveset mods ship as Skyline .nro plugins on GameBanana) can be matched on GameBanana too.
            if (IsSmashPluginRow(r))
            {
                GbSearchBtn = B("Search GameBanana (Thumbnails)…", false);
                GbSearchBtn.Margin = new Thickness(0, 8, 0, 0);
                GbSearchBtn.HorizontalAlignment = HorizontalAlignment.Left;
                GbSearchBtn.Background = new SolidColorBrush(Color.FromRgb(0xEA, 0x58, 0x0C));
                GbSearchBtn.ToolTip = "Search GameBanana (SSBU) for this Smash plugin, with thumbnails and the click-to-expand image viewer, and link it to its GameBanana page.";
                GbSearchBtn.Click += (a, b) => OpenGameBananaMatcher();
                root.Children.Add(GbSearchBtn);
            }

            // 5. Buttons
            var btns = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            ResetBtn = B(eff.FromCustom ? (CatalogDefaultRepo(r).Length > 0 ? "Reset to Default" : "Unlink") : "Reset to Default / Unlink", false);
            ResetBtn.Margin = new Thickness(0); ResetBtn.IsEnabled = eff.FromCustom;
            ResetBtn.Click += (a, b) => ResetToDefault();
            DockPanel.SetDock(ResetBtn, Dock.Left);
            btns.Children.Add(ResetBtn);
            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = B("Cancel", false); cancel.Click += (a, b) => Close();
            SaveBtn = B("Save & Check", true); SaveBtn.Click += (a, b) => SaveAndCheck();
            rightBtns.Children.Add(SaveBtn); rightBtns.Children.Add(cancel);
            btns.Children.Add(rightBtns);
            root.Children.Add(btns);
            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Loaded += (a, b) =>
            {
                if (FingerprintDone) return;
                if (!AutoSearchEnabled) GhStatusText.Text = "Click Search GitHub to look for matching repos.";
                StartFingerprint();   // v1.4.13: fingerprint first, then the live GitHub auto-search (possibly with an improved query)
            };
            UiThemeV1423.ApplyToWindow(this);
        }

        static string CatalogDefaultRepo(ComponentRow r)
        {
            try { var ce = Catalog.Load().FirstOrDefault(x => x.Id.Equals(r.CatalogId ?? "", StringComparison.OrdinalIgnoreCase)); return ce != null ? ce.Repo : ""; } catch { return ""; }
        }

        public void ApplySuggestion(SourceSuggestion s)
        {
            if (s == null) return;
            LinkBox.Text = s.Repo;
            if (s.Mode == "bundle") ScopeBundle.IsChecked = true; else ScopeSingle.IsChecked = true;
            StatusText.Text = "Selected " + s.Label + ". Click Save & Check.";
        }

        // Saves without the network validation (tests) or after validation. Returns error text, "" on success.
        public string SaveCore(NormalizedLink n)
        {
            if (n == null || !n.Ok) return n != null ? n.Error : "Invalid link.";
            string id = SourceLinks.RowKey(row);
            bool bundle = ScopeBundle.IsChecked == true;
            var eff = SourceLinks.Resolve(row.CatalogId ?? "", CatalogDefaultRepo(row));
            string member = SourceLinks.DefaultMember(row);
            var sug = Suggestions.FirstOrDefault(s => s.Repo.Equals(n.Repo, StringComparison.OrdinalIgnoreCase));
            if (sug == null)
            {
                var ds = DisplayedSuggestions.FirstOrDefault(s => s.Repo.Equals(n.Repo, StringComparison.OrdinalIgnoreCase));   // v1.4.13 fingerprint suggestion
                if (ds != null) sug = new SourceSuggestion { Repo = ds.Repo, Label = ds.Label, Note = ds.Note, Mode = ds.Mode, BundleId = ds.BundleId, MemberFile = ds.MemberFile };
            }
            if (sug != null && sug.MemberFile.Length > 0) member = sug.MemberFile;
            string bundleId = "";
            if (bundle)
            {
                if (sug != null && sug.BundleId.Length > 0) bundleId = sug.BundleId;
                else if (!eff.FromCustom && eff.BundleId.Length > 0 && eff.Repo.Equals(n.Repo, StringComparison.OrdinalIgnoreCase)) bundleId = eff.BundleId;
                else bundleId = "custom:" + n.Repo.ToLowerInvariant();
            }
            SourceLinks.SetCustom(id, new CustomSource { Id = id, Repo = n.Repo, Mode = bundle ? "bundle" : "single", BundleId = bundleId, MemberFile = member, Tag = n.Tag, Note = "linked " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
            Changed = true;
            return "";
        }

        public void SaveAndCheck()
        {
            var n = SourceLinks.Normalize(LinkBox.Text);
            LastNormalized = n;
            if (!n.Ok) { StatusText.Text = n.Error; StatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)); return; }
            if (SkipValidationForTest) { Finish(SaveCore(n), n); return; }
            SaveBtn.IsEnabled = false;
            StatusText.Foreground = Muted;
            StatusText.Text = "Checking " + n.Display + "…";
            string member = SourceLinks.DefaultMember(row);
            var t = new Thread(() =>
            {
                string tag, msg; List<string> files; bool ok;
                try { ok = SourceLinks.Validate(n, member, out tag, out files, out msg); }
                catch (Exception ex) { ok = false; msg = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SaveBtn.IsEnabled = true;
                    if (!ok) { StatusText.Text = "Could not validate " + n.Display + ": " + msg; StatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)); return; }
                    string err = SaveCore(n);
                    if (log != null) log("Linked " + row.Component + " to " + n.Display + ". " + msg);
                    Finish(err, n);
                }));
            });
            t.IsBackground = true; t.Start();
        }

        void Finish(string err, NormalizedLink n)
        {
            if (err.Length > 0) { StatusText.Text = err; return; }
            if (onSaved != null) onSaved();
            try { DialogResult = true; } catch { }
            Close();
        }

        public void ResetToDefault()
        {
            SourceLinks.ResetCustom(SourceLinks.RowKey(row));
            Changed = true;
            if (log != null) log("Reset source of " + row.Component + " to the catalog default.");
            if (onSaved != null) onSaved();
            try { DialogResult = true; } catch { }
            Close();
        }
    }

    // v1.4.8: quick choice when updating a mod that belongs to a bundle with several installed members.
    public class BundleScopeDialog : Window
    {
        public int Choice = 0;   // 1 = this mod only, 2 = whole bundle
        public readonly Button SingleBtn, BundleBtn;
        public TextBlock SingleWarn;
        public BundleScopeDialog(Window owner, string modName, string bundleName, List<string> members)
        {
            if (owner != null && owner.IsVisible) Owner = owner;
            Title = "Update " + modName;
            Width = 560; SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0D, 0x12, 0x1C)); Foreground = Brushes.White; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            var root = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            root.Children.Add(new TextBlock { Text = modName + " is part of the " + bundleName + " bundle.", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            root.Children.Add(new TextBlock { Text = "Installed mods from this bundle: " + string.Join(", ", members.ToArray()), Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD3, 0xE3)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12) });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            SingleBtn = new Button { Content = "Update this mod only", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0), Background = new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3A)), Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x45, 0x5C)) };
            BundleBtn = new Button { Content = "Update whole bundle (" + members.Count + " mods) (recommended)", IsDefault = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0), Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x5D, 0xB8)), Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x45, 0x5C)) };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 6, 14, 6), Background = new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3A)), Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x45, 0x5C)) };
            SingleBtn.Click += (s, e) => { Choice = 1; try { DialogResult = true; } catch { } Close(); };
            BundleBtn.Click += (s, e) => { Choice = 2; try { DialogResult = true; } catch { } Close(); };
            cancel.Click += (s, e) => { Choice = 0; Close(); };
            BundleBtn.Focus();
            row.Children.Add(BundleBtn); row.Children.Add(SingleBtn); row.Children.Add(cancel);
            root.Children.Add(row);
            // v1.4.8: warn that updating one piece of a bundle separately can desync the bundled mods.
            SingleWarn = new TextBlock { Text = "⚠ Update this mod only: updating one piece of a bundle separately can cause version or ABI mismatches with the other bundled mods (" + string.Join(", ", members.Where(m => m != modName).ToArray()) + ").",
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
            root.Children.Add(SingleWarn);
            Content = root;
            UiThemeV1423.ApplyToWindow(this);
        }
    }
}
