// v1.3.5: GameBanana candidates picker + shared candidates panel used by the "Update Cosmetic Mod" dialog.
// Linking only writes the local gamebanana_mods.json mapping on the PC; it never writes to the Switch.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class GbLinkHelper
    {
        public static string FolderOf(ComponentRow r)
        {
            if (r == null) return "";
            if (!string.IsNullOrEmpty(r.ModFolder)) return r.ModFolder;
            string p = (r.SwitchPath ?? "").Replace('\\', '/').Trim('/');
            if (p.StartsWith("ultimate/mods/", StringComparison.OrdinalIgnoreCase)) return p.Substring("ultimate/mods/".Length).Trim('/');
            if (p.StartsWith("ultimate/disabled_mods/", StringComparison.OrdinalIgnoreCase)) return p.Substring("ultimate/disabled_mods/".Length).Trim('/');
            // v1.4.14: Smash plugins linked to GameBanana use a "plugin:<file>" mapping key.
            if (p.Contains("/skyline/plugins/") && p.EndsWith(".nro", StringComparison.OrdinalIgnoreCase)) return "plugin:" + p.Substring(p.LastIndexOf('/') + 1).ToLowerInvariant();
            return (r.Component ?? "").Trim();
        }

        // Saves the mapping (PC-local gamebanana_mods.json) and fetches the profile. Call from a background thread.
        public static GbModProfile Link(string folder, GbSearchCandidate c)
        {
            if (c == null || string.IsNullOrEmpty(c.ModId)) return null;
            var prof = GameBananaClient.FetchProfile(c.ModId, false);
            var map = GameBananaClient.LoadMappings();
            GbModMapping existing;
            map.TryGetValue(folder, out existing);
            var entry = existing ?? new GbModMapping { Folder = folder };
            entry.ModId = prof != null ? prof.ModId : c.ModId;
            entry.Url = prof != null && !string.IsNullOrEmpty(prof.ProfileUrl) ? prof.ProfileUrl : c.ProfileUrl;
            entry.Name = prof != null ? prof.Name : c.Name;
            UploadMatchV2218.PrepareSave(entry, prof, true);
            GameBananaClient.SaveSingleMapping(entry);
            return prof;
        }

        public static void OpenPage(string url)
        {
            try { if (!string.IsNullOrEmpty(url)) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        public static List<string> TitlesOf(ComponentRow r)
        {
            var t = new List<string>();
            if (r == null) return t;
            if (!string.IsNullOrEmpty(r.Component)) t.Add(r.Component);
            string f = FolderOf(r);
            if (f.Length > 0 && !t.Contains(f)) t.Add(f);
            return t;
        }
    }

    // Reusable dark panel listing ranked candidates with per-row "Link" and "Open Page" buttons and a search box.
    public class GbCandidatesPanel : StackPanel
    {
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush RowBg = new SolidColorBrush(Color.FromRgb(0x1A, 0x1D, 0x24));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));

        readonly ComponentRow row;
        readonly string folder;
        readonly Action<string> log;
        readonly Action<GbSearchCandidate, GbModProfile> onLinked;
        readonly TextBox searchBox;
        readonly Button searchBtn;
        readonly StackPanel list;
        readonly TextBlock info;
        int searchSeq = 0;
        string initialQueryV2200 = "";
        public bool Linked { get; private set; }

        public GbCandidatesPanel(ComponentRow row, Action<string> log, Action<GbSearchCandidate, GbModProfile> onLinked)
        {
            this.row = row;
            this.folder = GbLinkHelper.FolderOf(row);
            this.log = log;
            this.onLinked = onLinked;

            var head = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
            searchBtn = MakeBtn("Search GameBanana", false);
            searchBtn.Margin = new Thickness(6, 0, 0, 0);
            searchBtn.Click += (s, e) => SearchAsync(searchBox.Text);
            DockPanel.SetDock(searchBtn, Dock.Right);
            head.Children.Add(searchBtn);
            string initial = row != null && row.CandidateQueries != null && row.CandidateQueries.Count > 0
                ? row.CandidateQueries[0]
                : GameBananaDiscovery.CleanModSearchQuery(row != null ? row.Component : "");
            searchBox = new TextBox
            {
                Text = initial, Background = Panel2, Foreground = Fg, CaretBrush = Fg, BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x42, 0x54)), Padding = new Thickness(6, 4, 6, 4),
                ToolTip = "Edit the search text and click Search GameBanana"
            };
            initialQueryV2200 = (initial ?? "").Trim();
            searchBox.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; SearchAsync(searchBox.Text); } };
            head.Children.Add(searchBox);
            Children.Add(head);

            info = new TextBlock { Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            Children.Add(info);
            list = new StackPanel();
            Children.Add(new ScrollViewer { Content = list, MaxHeight = 230, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });

            var cached = row != null ? row.LikelyCandidates : null;
            if (cached != null && cached.Count > 0)
            {
                Show(cached);
                // v2.2.0: replace the scanner's cached guesses with the Browse-aligned ranking.
                if (SourceRankerV2200.Enabled) Loaded += (s, e) => { if (searchSeq == 0 && !Linked) SearchAsync(searchBox.Text); };
                info.Text = "Top " + cached.Count + " likely GameBanana match" + (cached.Count == 1 ? "" : "es") + " for this mod. Use Link to connect one, or Open Page to verify first.";
            }
            else
            {
                info.Text = "No likely matches cached yet. Click Search GameBanana (you can edit the search text).";
                Loaded += (s, e) => { if (list.Children.Count == 0 && !Linked) SearchAsync(searchBox.Text); };
            }
        }

        public static Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(10, 3, 10, 3), Foreground = Fg,
                Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold, FontSize = 12
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(5)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        void Show(List<GbSearchCandidate> cands)
        {
            list.Children.Clear();
            int i = 1;
            foreach (var c in cands)
            {
                var cand = c;
                var dp = new DockPanel { LastChildFill = true };
                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var open = MakeBtn("Open Page", false);
                open.Margin = new Thickness(0, 0, 6, 0);
                open.ToolTip = cand.ProfileUrl;
                open.Click += (s, e) => GbLinkHelper.OpenPage(cand.ProfileUrl);
                var link = MakeBtn("This is it", true);   // v1.4.18 (was "Link")
                link.Click += (s, e) => LinkAsync(cand);
                btns.Children.Add(open);
                btns.Children.Add(GbThumbnails.MakeThumbnailBox(cand, this));   // v1.3.9: async preview thumbnail, next to Open Page
                btns.Children.Add(link);
                DockPanel.SetDock(btns, Dock.Right);
                dp.Children.Add(btns);

                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                txt.Children.Add(new TextBlock { Text = (i++) + ". " + cand.Name, Foreground = Fg, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = cand.Name + (string.IsNullOrEmpty(cand.HintsV2200) ? "" : "\n" + cand.HintsV2200) });
                string meta = (string.IsNullOrEmpty(cand.Author) ? "" : "by " + cand.Author + "  ·  ") + "#" + cand.ModId + "  ·  " + cand.Confidence + " confidence (" + Math.Round(cand.Score * 100) + "%)" + (cand.AuthorMatch ? "  ·  author matches" : "");
                txt.Children.Add(new TextBlock { Text = meta, Foreground = cand.Confidence == "high" ? Green : Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
                if (!string.IsNullOrEmpty(cand.HintsV2200)) txt.Children.Add(new TextBlock { Text = cand.HintsV2200, Foreground = Muted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = cand.HintsV2200 });
                dp.Children.Add(txt);
                list.Children.Add(new Border { Background = RowBg, CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 5, 6, 5), Margin = new Thickness(0, 0, 0, 4), Child = dp });
            }
        }

        public void SearchAsync(string query)
        {
            query = (query ?? "").Trim();
            if (query.Length == 0) { info.Text = "Enter something to search for."; info.Foreground = Amber; return; }
            int seq = ++searchSeq;
            searchBtn.IsEnabled = false;
            info.Text = "Searching GameBanana (SSBU) for \"" + query + "\"…";
            info.Foreground = Amber;
            var titles = GbLinkHelper.TitlesOf(row);
            string authors = row != null ? (row.ModAuthors ?? "") : "";
            var t = new Thread(() =>
            {
                var res = SourceRankerV2200.Enabled && row != null ? SourceRankerV2200.ForDialog(row, query == initialQueryV2200 ? "" : query) : GameBananaDiscovery.SearchManual(query, titles, authors);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (seq != searchSeq) return;
                    searchBtn.IsEnabled = true;
                    if (res.Offline)
                    {
                        info.Text = "Could not reach GameBanana. Check your internet connection and try again.";
                        info.Foreground = Red;
                        return;
                    }
                    // Manual search: keep GameBanana's ranking relevance but show up to 8.
                    var show = res.Candidates;
                    Show(show);
                    info.Text = show.Count == 0 ? "No GameBanana results for \"" + query + "\". Try different words." : show.Count + " result" + (show.Count == 1 ? "" : "s") + " for \"" + query + "\", ranked by similarity.";
                    info.Foreground = show.Count == 0 ? Amber : Muted;
                }));
            });
            t.IsBackground = true; t.Start();
        }

        void LinkAsync(GbSearchCandidate cand)
        {
            info.Text = "Linking to " + cand.Name + " (#" + cand.ModId + ")…";
            info.Foreground = Amber;
            IsEnabled = false;
            var t = new Thread(() =>
            {
                GbModProfile prof = null; string err = "";
                try { prof = GbLinkHelper.Link(folder, cand); } catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    IsEnabled = true;
                    if (err.Length > 0) { info.Text = "Could not save the link: " + err; info.Foreground = Red; return; }
                    Linked = true;
                    if (row != null)
                    {
                        row.GameBananaId = cand.ModId;
                        row.GameBananaUrl = prof != null ? prof.ProfileUrl : cand.ProfileUrl;
                    }
                    info.Text = "Linked /ultimate/mods/" + folder + " to " + (prof != null ? prof.Name : cand.Name) + " (#" + cand.ModId + ")" + (prof == null ? " (profile could not be loaded right now)" : "  ·  Latest: " + prof.LatestDisplay) + ".";
                    info.Foreground = Green;
                    if (log != null) log("Linked /ultimate/mods/" + folder + " to GameBanana #" + cand.ModId + " (" + cand.Name + ").");
                    if (onLinked != null) onLinked(cand, prof);
                }));
            });
            t.IsBackground = true; t.Start();
        }
    }

    public partial class GameBananaCandidatesDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush TabIdle = new SolidColorBrush(Color.FromRgb(0x22, 0x27, 0x33));
        static readonly Brush DeepRowBg = new SolidColorBrush(Color.FromRgb(0x1A, 0x1D, 0x24));
        static readonly Brush BadgeBg = new SolidColorBrush(Color.FromRgb(0x1E, 0x3A, 0x5F));

        public static Action<ComponentRow> DeepScanHookForTest = null;
        public Action<ComponentRow> OnDeepScanRequested;
        public readonly Button Page1BtnForTest;
        public readonly Button Page2BtnForTest;
        public readonly Button DeepScanBtnForTest;
        public int ActivePageIndexForTest { get; private set; }
        public DeepScanGbResult DeepResultForTest { get; private set; }

        readonly UIElement page1View;
        readonly UIElement page2View;

        public GameBananaCandidatesDialog(Window owner, ComponentRow row, Action<string> log, Action onDone)
            : this(owner, row, log, onDone, null, false) { }

        public GameBananaCandidatesDialog(Window owner, ComponentRow row, Action<string> log, Action onDone, DeepScanGbResult deepResult, bool openOnDeepPage)
        {
            DeepResultForTest = deepResult;
            Title = "GameBanana Candidates — " + row.Component;
            Width = 680; SizeToContent = SizeToContent.Height; MaxHeight = 760;
            if (owner != null && owner.IsVisible) Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "GameBanana Candidates: " + row.Component, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "/ultimate/mods/" + GbLinkHelper.FolderOf(row) + "/" + (string.IsNullOrEmpty(row.ModAuthors) ? "" : "   ·   authors: " + row.ModAuthors), Foreground = Muted, FontFamily = new FontFamily("Consolas"), FontSize = 12, Margin = new Thickness(0, 4, 0, 10) });

            // v1.4.23: 2-page switcher (Page 1: Quick Match | Page 2: Deep Scan Results) + opt-in Deep Scan button
            var tabBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DeepScanBtnForTest = GbCandidatesPanel.MakeBtn("Deep Scan", false);
            DeepScanBtnForTest.Background = new SolidColorBrush(Color.FromRgb(0x7C, 0x3A, 0xED));
            DeepScanBtnForTest.ToolTip = "Inspect mod files (info.toml, config.json, fighter/stage/sound/ui) in the background and search GameBanana Mod/Wip/Sound";
            DockPanel.SetDock(DeepScanBtnForTest, Dock.Right);
            tabBar.Children.Add(DeepScanBtnForTest);

            var tabs = new StackPanel { Orientation = Orientation.Horizontal };
            Page1BtnForTest = GbCandidatesPanel.MakeBtn("Quick Match", true);
            Page1BtnForTest.Margin = new Thickness(0, 0, 6, 0);
            Page2BtnForTest = GbCandidatesPanel.MakeBtn(deepResult != null ? ("Deep Scan Results (" + deepResult.Candidates.Count + ")") : "Deep Scan Results", false);
            tabs.Children.Add(Page1BtnForTest);
            tabs.Children.Add(Page2BtnForTest);
            tabBar.Children.Add(tabs);
            root.Children.Add(tabBar);

            bool linked = false;
            var panel = new GbCandidatesPanel(row, log, (c, p) => { linked = true; });
            page1View = panel;
            root.Children.Add(page1View);

            // Page 2: Deep Scan Results view
            var deepPanel = new StackPanel();
            if (deepResult == null)
            {
                deepPanel.Children.Add(new TextBlock
                {
                    Text = "No Deep Scan results yet. Click \"Deep Scan\" above to inspect this mod's files on the Switch in the background (non-blocking) and search GameBanana Mod, Wip, and Sound sections.",
                    Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8)
                });
            }
            else
            {
                deepPanel.Children.Add(new TextBlock
                {
                    Text = deepResult.Summary, Foreground = new SolidColorBrush(Color.FromRgb(0xA7, 0xF3, 0xD0)),
                    FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
                });
                var listStack = new StackPanel();
                if (deepResult.Candidates.Count == 0)
                {
                    listStack.Children.Add(new TextBlock { Text = "No deep scan matches found. Switch to Quick Match to search manually.", Foreground = Muted, Margin = new Thickness(4) });
                }
                else
                {
                    string folder = GbLinkHelper.FolderOf(row);
                    foreach (var dc in deepResult.Candidates)
                    {
                        var candRef = dc.Candidate;
                        var card = new Border { Background = DeepRowBg, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 6) };
                        var dp = new DockPanel();
                        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        var pick = GbCandidatesPanel.MakeBtn("This is it", true);
                        pick.Margin = new Thickness(6, 0, 4, 0);
                        pick.Click += (s, e) =>
                        {
                            pick.IsEnabled = false;
                            var t = new Thread(() =>
                            {
                                GbModProfile prof = null;
                                try { prof = GbLinkHelper.Link(folder, candRef); } catch { }
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    linked = true;
                                    if (row != null)
                                    {
                                        row.GameBananaId = candRef.ModId;
                                        row.GameBananaUrl = prof != null && !string.IsNullOrEmpty(prof.ProfileUrl) ? prof.ProfileUrl : candRef.ProfileUrl;
                                    }
                                    if (log != null) log("Deep Scan linked /ultimate/mods/" + folder + " to GameBanana #" + candRef.ModId + " (" + candRef.Name + ").");
                                    Close();
                                }));
                            });
                            t.IsBackground = true; t.Start();
                        };
                        var openBtn = GbCandidatesPanel.MakeBtn("Open Page", false);
                        openBtn.Click += (s, e) => GbLinkHelper.OpenPage(candRef.ProfileUrl);
                        actions.Children.Add(pick);
                        actions.Children.Add(openBtn);
                        DockPanel.SetDock(actions, Dock.Right);
                        dp.Children.Add(actions);
                        // v2.1.24 (Eric): every Deep Scan result row shows the GameBanana mod preview thumbnail.
                        var deepThumbV2124 = GbThumbnails.MakeThumbnailBox(candRef, this);
                        deepThumbV2124.Tag = "DeepScanThumbV2124";
                        DockPanel.SetDock(deepThumbV2124, Dock.Left);
                        dp.Children.Add(deepThumbV2124);

                        var infoCol = new StackPanel();
                        infoCol.Children.Add(new TextBlock { Text = candRef.Label + "   (" + ((int)dc.DeepScore) + "%)", Foreground = Fg, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                        var badges = new WrapPanel { Margin = new Thickness(0, 3, 0, 0) };
                        foreach (var reason in dc.MatchReasons)
                        {
                            badges.Children.Add(new Border
                            {
                                Background = BadgeBg, CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 0, 5, 2),
                                Child = new TextBlock { Text = reason, Foreground = Brushes.White, FontSize = 10.5 }
                            });
                        }
                        infoCol.Children.Add(badges);
                        dp.Children.Add(infoCol);
                        card.Child = dp;
                        listStack.Children.Add(card);
                    }
                }
                deepPanel.Children.Add(new ScrollViewer { Content = listStack, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            }
            AddWifiLimitV2212(deepPanel, row, log, onDone, deepResult);   // v2.2.12
            page2View = deepPanel;
            root.Children.Add(page2View);

            Page1BtnForTest.Click += (s, e) => SwitchPageForTest(0);
            Page2BtnForTest.Click += (s, e) => SwitchPageForTest(1);
            DeepScanBtnForTest.Click += (s, e) =>
            {
                if (DeepScanHookForTest != null) { DeepScanHookForTest(row); return; }
                var cb = OnDeepScanRequested;
                if (cb != null) { Close(); cb(row); return; }
                var mw = Owner as MainWindow;
                if (mw != null) { Close(); mw.StartBackgroundDeepScanV1423(row, true); }
            };

            SwitchPageForTest(openOnDeepPage && deepResult != null ? 1 : 0);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var close = GbCandidatesPanel.MakeBtn("Close", false);
            close.IsCancel = true;
            close.Click += (s, e) => Close();
            if (openOnDeepPage && deepResult != null)
            {
                // v2.2.6: review the background Deep Scan results in the universal Link Sources dialog, without rescanning.
                ReviewButtonForTestV226 = GbCandidatesPanel.MakeBtn("Review in Link Sources…", false);
                ReviewButtonForTestV226.ToolTip = "Open Link Sources with these Deep Scan results, so you can choose which to link and adjust the confidence threshold.";
                ReviewButtonForTestV226.Click += (s, e) =>
                {
                    var mw = Owner as MainWindow;
                    if (mw == null) return;
                    var list = new List<BulkCandV2200>();
                    foreach (var dc in deepResult.Candidates)
                        if (dc != null && dc.Candidate != null)
                            list.Add(BulkLinkEngineV2125.FromGb(row, dc.Candidate, (int)Math.Round(dc.DeepScore), BulkLinkEngineV2125.Deep, string.Join(" · ", (dc.MatchReasons ?? new List<string>()).ToArray())));
                    var pre = new Dictionary<ComponentRow, List<BulkCandV2200>>();
                    pre[row] = list;
                    string scope = BulkScopePickerV2200.AllScope;
                    var dlg = mw.OpenBulkScopeV2200(scope, false);
                    dlg.PreloadedV226 = pre;
                    mw.ShowModelessV1736(dlg);
                    Close();
                };
                bottom.Children.Insert(0, ReviewButtonForTestV226);
            }
            bottom.Children.Add(close);
            root.Children.Add(bottom);
            Content = root;
            Closed += (s, e) => { if (linked && onDone != null) onDone(); };
            UiThemeV1423.ApplyToWindow(this);
        }

        public Button ReviewButtonForTestV226;

        public void SwitchPageForTest(int pageIndex)
        {
            PageLoadBarV221.Pulse(this);   // v2.2.1
            ActivePageIndexForTest = pageIndex == 1 ? 1 : 0;
            page1View.Visibility = ActivePageIndexForTest == 0 ? Visibility.Visible : Visibility.Collapsed;
            page2View.Visibility = ActivePageIndexForTest == 1 ? Visibility.Visible : Visibility.Collapsed;
            Page1BtnForTest.Background = ActivePageIndexForTest == 0 ? Accent : TabIdle;
            Page2BtnForTest.Background = ActivePageIndexForTest == 1 ? Accent : TabIdle;
        }
    }
}
