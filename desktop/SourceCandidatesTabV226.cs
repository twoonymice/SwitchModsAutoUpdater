
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    // v2.2.6: "Source Candidates (N)" tab in the Details windows.
    public static class SourceCandidatesTabV226
    {
        public class Context
        {
            public List<BulkCandV2200> Candidates = new List<BulkCandV2200>();
            public BulkLinkItemV2125 Item;             // bulk dialog row, if opened from Link Sources
            public Action Changed;
            public int Page = 1;
        }

        static readonly Dictionary<ComponentRow, Context> bulk = new Dictionary<ComponentRow, Context>();
        public static Button LastTabForTest;
        public static int LastCountForTest;

        public static void RegisterBulk(ComponentRow row, BulkLinkItemV2125 item, Action changed)
        {
            if (row == null) return;
            bulk[row] = new Context { Item = item, Candidates = item != null && item.Candidates != null ? item.Candidates.ToList() : new List<BulkCandV2200>(), Changed = changed };
        }

        public static Context For(ComponentRow row)
        {
            if (row == null) return null;
            Context c;
            if (bulk.TryGetValue(row, out c) && c.Candidates.Count > 0) return c;
            var list = new List<BulkCandV2200>();
            try
            {
                foreach (var mode in new[] { BulkLinkEngineV2125.Deep, BulkLinkEngineV2125.Quick })
                {
                    bool stale;
                    var hit = ScanResultCacheV226.TryGet(row, mode, 1, out stale);
                    if (hit != null) foreach (var x in hit) { x.CachedV226 = true; if (!list.Any(y => y.Key == x.Key)) list.Add(x); }
                }
            }
            catch { }
            try
            {
                if (row.LikelyCandidates != null)
                    foreach (var g in row.LikelyCandidates)
                        if (g != null && !list.Any(y => y.Gb != null && y.Gb.ModId == g.ModId))
                            list.Add(BulkLinkEngineV2125.FromGb(row, g, (int)Math.Round(g.Score * 100), "Quick Match", g.HintsV2200 ?? ""));
            }
            catch { }
            if (list.Count == 0) return null;
            return new Context { Candidates = list };
        }

        static TextBlock T(string s, double size, Brush b, bool bold)
        {
            return new TextBlock { Text = s ?? "", FontSize = size, Foreground = b, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
        }

        static Button Btn(string text)
        {
            return new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0), Cursor = System.Windows.Input.Cursors.Hand };
        }

        public static FrameworkElement Build(ComponentRow row, string modDir, Context ctx)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            left.Children.Add(T("Installed mod", 14, Brushes.White, true));
            string folder = row != null ? (row.ModFolder ?? "") : "";
            left.Children.Add(T("Folder: " + folder, 12, Brushes.LightGray, false));
            try
            {
                if (!string.IsNullOrEmpty(modDir) && Directory.Exists(modDir))
                {
                    string toml = Path.Combine(modDir, "info.toml");
                    if (File.Exists(toml))
                    {
                        var info = GameBananaClient.ParseInfoToml(File.ReadAllText(toml));
                        left.Children.Add(T("Name: " + info.DisplayName, 12, Brushes.LightGray, false));
                        left.Children.Add(T("Author: " + info.Authors, 12, Brushes.LightGray, false));
                        left.Children.Add(T("Version: " + info.Version, 12, Brushes.LightGray, false));
                    }
                    var files = Directory.GetFiles(modDir, "*", SearchOption.AllDirectories);
                    left.Children.Add(T("Files: " + files.Length + " · " + (files.Sum(f => new FileInfo(f).Length) / 1024.0 / 1024.0).ToString("0.00") + " MB", 12, Brushes.LightGray, false));
                }
            }
            catch { }
            if (row != null) left.Children.Add(T("Installed: " + (row.Component ?? ""), 12, Brushes.LightGray, false));
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var right = new StackPanel();
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = right };
            Grid.SetColumn(scroll, 1);
            grid.Children.Add(scroll);
            Action render = null;
            render = () =>
            {
                right.Children.Clear();
                foreach (var c in ctx.Candidates.OrderByDescending(x => x.Confidence))
                {
                    var cc = c;
                    var card = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
                    card.Children.Add(T(cc.Title + (cc.Author.Length > 0 ? "  by " + cc.Author : ""), 13, Brushes.White, true));
                    string ver = "";
                    try { if (cc.Gb != null && cc.Gb.ModId != null) ver = ""; } catch { }
                    card.Children.Add(T(cc.Confidence + "%  ·  " + cc.MatchType + "  ·  " + (cc.ProvisionalV2217 ? "provisional, refreshing" : cc.CachedV226 ? "cached" : "fresh") + ver, 12, Brushes.LightGray, false));
                    if (!string.IsNullOrEmpty(cc.Hints)) card.Children.Add(T(cc.Hints, 11, Brushes.LightGray, false));
                    var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
                    var link = Btn("Select / Link");
                    link.Tag = "SourceCandidateLinkV226";
                    link.Click += (s, e) =>
                    {
                        if (ctx.Item != null)
                        {
                            BulkLinkEngineV2125.Choose(ctx.Item, cc);
                            ctx.Item.Checked = true;
                            if (ctx.Changed != null) ctx.Changed();
                        }
                    };
                    actions.Children.Add(link);
                    var open = Btn("Open on GameBanana");
                    open.IsEnabled = !string.IsNullOrEmpty(cc.Url);
                    open.Click += (s, e) => { try { GbLinkHelper.OpenPage(cc.Url); } catch { } };
                    actions.Children.Add(open);
                    card.Children.Add(actions);
                    right.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x17, 0x1C, 0x2A)), CornerRadius = new CornerRadius(6), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 6), Child = card });
                }
                var more = Btn("Load more candidates");
                more.Click += (s, e) =>
                {
                    try
                    {
                        ctx.Page++;
                        var add = BulkLinkEngineV2125.Candidates(row, BulkLinkEngineV2125.Deep, ctx.Page, CancellationToken.None);
                        foreach (var a in add) if (!ctx.Candidates.Any(x => x.Key == a.Key)) ctx.Candidates.Add(a);
                        render();
                    }
                    catch { }
                };
                right.Children.Add(more);
            };
            render();
            return grid;
        }

        // Switch Details has no tab strip; add the same tab button above the content when there are candidates.
        public static void AttachSwitch(Window dlg, ComponentRow row, DockPanel root)
        {
            var ctx = For(row);
            if (ctx == null || root == null) return;
            string dir = SourceRankerV2200.ResolveDir(row);
            var panel = Build(row, dir, ctx);
            panel.Visibility = Visibility.Collapsed;
            ((FrameworkElement)panel).Tag = "SourceCandidatesPanelV226";
            var tab = new Button { Content = "Source Candidates (" + ctx.Candidates.Count + ")", Tag = "SourceCandidatesTabV226", Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand };
            tab.Click += (s, e) => { panel.Visibility = panel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; };
            DockPanel.SetDock(tab, Dock.Top);
            DockPanel.SetDock(panel, Dock.Top);
            root.Children.Insert(0, panel);
            root.Children.Insert(0, tab);
            LastTabForTest = tab; LastCountForTest = ctx.Candidates.Count;
        }

        public static void HideIn(Panel host)
        {
            if (host == null) return;
            foreach (var fe in host.Children.OfType<FrameworkElement>())
                if (Equals(fe.Tag, "SourceCandidatesPanelV226")) fe.Visibility = Visibility.Collapsed;
        }

        // Adds the tab to a Smash details dialog.
        public static void AttachSmash(SmashModDetailsDialogV170 dlg, ComponentRow row, string modDir, Panel tabRow, Panel contentHost, Func<string, bool, Button> makeTab, Action<Button, bool> styleTab, Action showOther)
        {
            var ctx = For(row);
            if (ctx == null || tabRow == null) return;
            var tab = makeTab("Source Candidates (" + ctx.Candidates.Count + ")", false);
            tab.Content = "Source Candidates (" + ctx.Candidates.Count + ")";
            tab.Tag = "SourceCandidatesTabV226";
            var panel = Build(row, modDir, ctx);
            panel.Visibility = Visibility.Collapsed;
            ((FrameworkElement)panel).Tag = "SourceCandidatesPanelV226";
            contentHost.Children.Add(panel);
            tabRow.Children.Add(tab);
            LastTabForTest = tab; LastCountForTest = ctx.Candidates.Count;
            tab.Click += (s, e) =>
            {
                foreach (UIElement ch in contentHost.Children) ch.Visibility = Visibility.Collapsed;
                panel.Visibility = Visibility.Visible;
                foreach (var b in tabRow.Children.OfType<Button>()) styleTab(b, false);
                styleTab(tab, true);
            };
        }
    }
}
