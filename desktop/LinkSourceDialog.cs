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
            GhCandidates = res != null ? res.Items : new List<GhRepoCandidate>();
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
            GhStatusText.Text = GhCandidates.Count + " candidate repo(s) for \"" + q + "\" — click Link to use one.";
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

        public LinkSourceDialog(Window owner, ComponentRow r, Action<string> log, Action onSaved)
        {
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

            // 2. Suggested sources
            root.Children.Add(new Border { Height = 8 });
            root.Children.Add(T("Suggested Sources — click Use on a standalone repo or a bundle", 13, Fg, true));
            SuggestionsPanel = new StackPanel();
            Suggestions = SourceLinks.Suggestions(r != null ? r.CatalogId : "", r != null ? r.Component : "");
            if (Suggestions.Count == 0) SuggestionsPanel.Children.Add(T("No known canonical source for this mod — paste a GitHub repo or release link below.", 12, Muted));
            foreach (var s in Suggestions)
            {
                var sg = s;
                var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var use = B("Use", false); use.Padding = new Thickness(10, 2, 10, 2); use.Margin = new Thickness(8, 0, 0, 0);
                use.Click += (a, b) => ApplySuggestion(sg);
                DockPanel.SetDock(use, Dock.Right);
                line.Children.Add(use);
                var txt = new StackPanel();
                txt.Children.Add(T((sg.Mode == "bundle" ? "[Bundle] " : "[Single repo] ") + sg.Label + "  (" + sg.Repo + ")", 12, ComboFg, true));
                if (sg.Note.Length > 0) txt.Children.Add(T(sg.Note, 11.5, Muted));
                line.Children.Add(txt);
                SuggestionsPanel.Children.Add(new Border { Background = Panel, BorderBrush = BorderCol, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 5, 8, 3), Child = line });
            }
            root.Children.Add(SuggestionsPanel);

            // v1.4.11: live GitHub matches (searched automatically when the dialog opens)
            root.Children.Add(new Border { Height = 8 });
            root.Children.Add(T("Live GitHub matches", 13, Fg, true));
            var searchRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            GhSearchBtn = B("Search GitHub", false);
            GhSearchBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(GhSearchBtn, Dock.Right);
            searchRow.Children.Add(GhSearchBtn);
            GhSearchBox = new TextBox { Background = ComboBg, Foreground = ComboFg, CaretBrush = ComboFg, BorderBrush = BorderCol, BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5), Text = GitHubRepoSearch.QueryForRow(r) };
            GhSearchBox.KeyDown += (a, b) => { if (b.Key == System.Windows.Input.Key.Enter) { b.Handled = true; RunGitHubSearch(); } };
            searchRow.Children.Add(GhSearchBox);
            root.Children.Add(searchRow);
            GhSearchBtn.Click += (a, b) => RunGitHubSearch();
            GhStatusText = T("Searching GitHub…", 11.5, Muted);
            root.Children.Add(GhStatusText);
            GhResultsPanel = new StackPanel();
            GhResultsScroll = new ScrollViewer { Content = GhResultsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 230, Background = new SolidColorBrush(Color.FromArgb(0x66, 0x0A, 0x0D, 0x14)), Padding = new Thickness(4) };
            root.Children.Add(new Border { BorderBrush = BorderCol, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Child = GhResultsScroll });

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
            Loaded += (a, b) => { if (!AutoSearchDone) { AutoSearchDone = true; if (AutoSearchEnabled) RunGitHubSearch(); else GhStatusText.Text = "Click Search GitHub to look for matching repos."; } };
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
        }
    }
}
