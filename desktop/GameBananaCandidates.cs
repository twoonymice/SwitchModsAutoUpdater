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
                txt.Children.Add(new TextBlock { Text = (i++) + ". " + cand.Name, Foreground = Fg, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = cand.Name });
                string meta = (string.IsNullOrEmpty(cand.Author) ? "" : "by " + cand.Author + "  ·  ") + "#" + cand.ModId + "  ·  " + cand.Confidence + " confidence (" + Math.Round(cand.Score * 100) + "%)" + (cand.AuthorMatch ? "  ·  author matches" : "");
                txt.Children.Add(new TextBlock { Text = meta, Foreground = cand.Confidence == "high" ? Green : Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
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
                var res = GameBananaDiscovery.SearchManual(query, titles, authors);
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

    public class GameBananaCandidatesDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));

        public GameBananaCandidatesDialog(Window owner, ComponentRow row, Action<string> log, Action onDone)
        {
            Title = "GameBanana Candidates — " + row.Component;
            Width = 640; SizeToContent = SizeToContent.Height;
            Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "GameBanana Candidates: " + row.Component, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "/ultimate/mods/" + GbLinkHelper.FolderOf(row) + "/" + (string.IsNullOrEmpty(row.ModAuthors) ? "" : "   ·   authors: " + row.ModAuthors), Foreground = Muted, FontFamily = new FontFamily("Consolas"), FontSize = 12, Margin = new Thickness(0, 4, 0, 12) });
            bool linked = false;
            var panel = new GbCandidatesPanel(row, log, (c, p) => { linked = true; });
            root.Children.Add(panel);
            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var close = GbCandidatesPanel.MakeBtn("Close", false);
            close.IsCancel = true;
            close.Click += (s, e) => Close();
            bottom.Children.Add(close);
            root.Children.Add(bottom);
            Content = root;
            Closed += (s, e) => { if (linked && onDone != null) onDone(); };
        }
    }
}
