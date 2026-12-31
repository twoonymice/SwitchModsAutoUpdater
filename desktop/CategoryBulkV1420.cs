// v1.4.20: collapsible category/section header rows (both pages) + "Link Unlinked (N)…" bulk auto-link per category
// with background lookup, Cancel, and a dark Review & Confirm Bulk Link dialog (amber warning banner, only
// high-confidence matches pre-checked, per-row open-in-browser button). Linking only writes PC-local files
// (gamebanana_mods.json / custom_sources.json); it never writes to the Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class BulkLinkCandidateV1420
    {
        public ComponentRow Row;
        public bool IsGameBanana;
        public string CandidateName = "";
        public string Url = "";
        public int Confidence = 0;          // 0..100
        public string ConfidenceLabel = ""; // high | medium | low | none
        public bool HighConfidence { get { return Confidence >= CategoryBulkLinkV1420.HighConfidenceMin && !string.IsNullOrEmpty(LinkTarget); } }
        public bool Checked;                // review dialog checkbox state (pre-checked only for high confidence)
        public string LinkTarget = "";      // GB mod id, or GitHub repo / direct URL
        public string Note = "";
        public GbSearchCandidate Gb;
        public string Mode = "single", BundleId = "", MemberFile = "";
        public bool BundleFlagged = false;      // v1.4.23: individual member of an existing/shared bundle (unchecked by default)
        public string BundleBadge = "";         // v1.4.23: badge shown in review dialog
        public string BundleWarning = "";       // v1.4.23: mismatch/grouping explanation
    }

    public static class CategoryBulkLinkV1420
    {
        public const int HighConfidenceMin = 75;
        public const string WarningText = "Auto-matched sources can occasionally pick the wrong mod—review the matches below before linking (only high-confidence matches are pre-checked).";

        // Test hooks (null = real network / SD lookups).
        public static Func<ComponentRow, BulkLinkCandidateV1420> LookupHookForTest = null;
        public static Func<string, GbSearchCandidate, GbModProfile> GbLinkHookForTest = null;

        public static bool IsUnlinked(ComponentRow r) { return r != null && r.ShowLinkSource; }

        public static List<ComponentRow> UnlinkedIn(IEnumerable<ComponentRow> rows, string section)
        {
            return rows.Where(r => IsUnlinked(r) && (section == null || r.Section == section)).ToList();
        }

        public static bool UsesGameBanana(ComponentRow r) { return r != null && r.IsCosmeticMod; }

        public static BulkLinkCandidateV1420 Lookup(ComponentRow r, bool allowNetwork)
        {
            BulkLinkCandidateV1420 c;
            if (LookupHookForTest != null) c = LookupHookForTest(r) ?? new BulkLinkCandidateV1420();
            else c = UsesGameBanana(r) ? LookupGameBanana(r, allowNetwork) : LookupGitHub(r, allowNetwork);
            c.Row = r;
            if (c.ConfidenceLabel.Length == 0) c.ConfidenceLabel = c.Confidence >= HighConfidenceMin ? "high" : c.Confidence >= 50 ? "medium" : c.Confidence > 0 ? "low" : "none";
            c.Checked = c.HighConfidence;
            return c;
        }

        static BulkLinkCandidateV1420 LookupGameBanana(ComponentRow r, bool allowNetwork)
        {
            var c = new BulkLinkCandidateV1420 { IsGameBanana = true };
            try
            {
                string folder = GbLinkHelper.FolderOf(r);
                var res = GameBananaDiscovery.FindCandidates(folder, r.Component, "", allowNetwork);
                var top = res != null ? res.Candidates.OrderByDescending(x => x.Score).FirstOrDefault() : null;
                if (top == null) { c.Note = res != null && res.Offline ? "GameBanana unreachable" : "No likely GameBanana match"; return c; }
                c.Gb = top;
                c.CandidateName = top.Name;
                c.LinkTarget = top.ModId;
                c.Url = !string.IsNullOrEmpty(top.ProfileUrl) ? top.ProfileUrl : "https://gamebanana.com/mods/" + top.ModId;
                c.Confidence = (int)Math.Round(Math.Max(0, Math.Min(1, top.Score)) * 100);
                if (top.Confidence == "high") c.Confidence = Math.Max(c.Confidence, HighConfidenceMin);
                else if (top.Confidence != "high" && c.Confidence >= HighConfidenceMin) c.Confidence = HighConfidenceMin - 1;   // only GameBanana "high" counts as high
                c.ConfidenceLabel = top.Confidence;
                c.Note = "GameBanana · " + top.Confidence + " confidence";
            }
            catch (Exception ex) { c.Note = "Lookup failed: " + ex.Message; }
            return c;
        }

        static BulkLinkCandidateV1420 LookupGitHub(ComponentRow r, bool allowNetwork)
        {
            var c = new BulkLinkCandidateV1420 { IsGameBanana = false };
            try
            {
                FingerprintResult fp = null;
                try { fp = BinaryFingerprint.InspectRow(r); } catch { fp = null; }
                var merged = BinaryFingerprint.MergeSuggestions(SourceLinks.Suggestions(SourceLinks.RowKey(r), r.Component), fp);
                string bestRepo = "", bestLabel = ""; int best = 0; string bestMode = "single", bestBundle = "", bestMember = "";
                foreach (var m in merged)
                {
                    if (string.IsNullOrEmpty(m.Repo) || BinaryFingerprint.IsIgnoredRepo(m.Repo)) continue;
                    if (m.Confidence > best) { best = m.Confidence; bestRepo = m.Repo; bestLabel = string.IsNullOrEmpty(m.Label) ? m.Repo : m.Label; bestMode = m.Mode; bestBundle = m.BundleId; bestMember = m.MemberFile; }
                }
                if (allowNetwork)
                {
                    try
                    {
                        string q = GitHubRepoSearch.QueryForRow(r);
                        if (fp != null && fp.Ok && !string.IsNullOrEmpty(fp.ImprovedSearchQuery)) q = fp.ImprovedSearchQuery;
                        var sr = GitHubRepoSearch.Search(q);
                        if (sr != null && sr.Ok)
                        {
                            var ranked = GitHubCandidateScore.Rank(sr.Items, r.Component, Path.GetFileName((r.SwitchPath ?? "").Replace('\\', '/')), fp);
                            var top = ranked.FirstOrDefault();
                            if (top != null && top.Confidence > best)
                            {
                                bool sameAsKnownBundle = bestMode == "bundle" && !string.IsNullOrEmpty(bestRepo) && top.FullName.Equals(bestRepo, StringComparison.OrdinalIgnoreCase);
                                best = top.Confidence; bestRepo = top.FullName; bestLabel = top.FullName;
                                if (!sameAsKnownBundle) { bestMode = "single"; bestBundle = ""; bestMember = ""; }
                            }
                        }
                    }
                    catch { }
                }
                if (bestRepo.Length == 0) { c.Note = "No likely GitHub source found"; return c; }
                c.CandidateName = bestLabel;
                c.LinkTarget = bestRepo;
                c.Url = bestRepo.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? bestRepo : "https://github.com/" + bestRepo;
                c.Confidence = best;
                c.Mode = bestMode; c.BundleId = bestBundle; c.MemberFile = bestMember;
                c.Note = fp != null && fp.Ok ? "GitHub / binary fingerprint" : "GitHub search";
            }
            catch (Exception ex) { c.Note = "Lookup failed: " + ex.Message; }
            return c;
        }

        // Saves one checked candidate to the PC-local mapping. Returns true on success.
        public static bool Save(BulkLinkCandidateV1420 c)
        {
            if (c == null || c.Row == null || string.IsNullOrEmpty(c.LinkTarget)) return false;
            try
            {
                if (c.IsGameBanana)
                {
                    string folder = GbLinkHelper.FolderOf(c.Row);
                    GbModProfile prof = null;
                    if (GbLinkHookForTest != null) prof = GbLinkHookForTest(folder, c.Gb);
                    else if (c.Gb != null) prof = GbLinkHelper.Link(folder, c.Gb);
                    else
                    {
                        var map = GameBananaClient.LoadMappings();
                        GbModMapping ex; map.TryGetValue(folder, out ex);
                        var entry = ex ?? new GbModMapping { Folder = folder };
                        entry.ModId = c.LinkTarget; entry.Url = c.Url; entry.Name = c.CandidateName;
                        if (c.Mode == "bundle" && !string.IsNullOrEmpty(c.BundleId)) entry.BundleId = c.BundleId;
                        GameBananaClient.SaveSingleMapping(entry);
                    }
                    if (c.Mode == "bundle" && !string.IsNullOrEmpty(c.BundleId) && GbLinkHookForTest == null)
                    {
                        try
                        {
                            var map2 = GameBananaClient.LoadMappings();
                            GbModMapping ex2;
                            if (map2.TryGetValue(folder, out ex2)) { ex2.BundleId = c.BundleId; GameBananaClient.SaveSingleMapping(ex2); }
                        }
                        catch { }
                    }
                    c.Row.GameBananaId = prof != null && !string.IsNullOrEmpty(prof.ModId) ? prof.ModId : c.LinkTarget;
                    c.Row.GameBananaUrl = prof != null && !string.IsNullOrEmpty(prof.ProfileUrl) ? prof.ProfileUrl : c.Url;
                    return true;
                }
                var n = SourceLinks.Normalize(c.LinkTarget);
                if (!n.Ok) return false;
                string id = SourceLinks.RowKey(c.Row);
                bool bundle = c.Mode == "bundle" && !string.IsNullOrEmpty(c.BundleId);
                SourceLinks.SetCustom(id, new CustomSource { Id = id, Repo = n.DirectUrl.Length > 0 ? n.DirectUrl : n.Repo, Mode = bundle ? "bundle" : "single", BundleId = bundle ? c.BundleId : "", MemberFile = bundle ? c.MemberFile : "", Tag = n.Tag, Note = "bulk linked " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
                return true;
            }
            catch { return false; }
        }
    }

    // Non-blocking dark progress window with Cancel for the category lookup.
    public class BulkLinkProgressV1420 : Window
    {
        readonly ProgressBar bar;
        readonly TextBlock status;
        readonly ScanEtaV2217 etaV2217 = new ScanEtaV2217("category", null, 0, true);   // v2.2.17
        int etaDoneV2217 = -1;
        public bool Cancelled { get; private set; }
        public event Action CancelRequested;

        public BulkLinkProgressV1420(Window owner, string category)
        {
            Title = "Link Sources for Category — " + category;
            Width = 480; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null) Owner = owner;
            ShowInTaskbar = false;
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1F));
            Foreground = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4));
            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "Finding the most likely source for each unlinked mod in " + category + "…", FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            status = new TextBlock { Text = "Starting…", Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2)), Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
            root.Children.Add(status);
            bar = new ProgressBar { Height = 8, Minimum = 0, Maximum = 1, Foreground = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF)), Background = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33)), BorderThickness = new Thickness(0) };
            root.Children.Add(bar);
            ScanEtaUiV2217.Attach(bar, etaV2217);   // v2.2.17
            var cancel = new Button { Content = "Cancel", Width = 90, Height = 28, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, Background = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33)), Foreground = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4)), BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            cancel.Click += (s, e) => RequestCancel();
            root.Children.Add(cancel);
            Content = root;
            Closing += (s, e) => { if (!finished) RequestCancel(); };
        }
        bool finished = false;
        public void MarkFinished() { finished = true; }
        void RequestCancel() { if (Cancelled) return; Cancelled = true; status.Text = "Cancelling…"; if (CancelRequested != null) CancelRequested(); }
        public void Report(int done, int total, string name)
        {
            bar.Maximum = Math.Max(1, total); bar.Value = done;
            etaV2217.SetMods(done, total);   // v2.2.17
            if (done > etaDoneV2217 && etaDoneV2217 >= 0) etaV2217.ModFinished();
            etaDoneV2217 = done;
            status.Text = done + " / " + total + (string.IsNullOrEmpty(name) ? "" : "  ·  " + name);
        }
    }

    // Dark Review & Confirm Bulk Link dialog.
    public class BulkLinkReviewDialogV1420 : Window
    {
        public List<BulkLinkCandidateV1420> Candidates;
        public bool Confirmed { get; private set; }
        readonly TextBlock banner;
        readonly Button linkBtn;
        readonly StackPanel list;
        readonly List<CheckBox> boxes = new List<CheckBox>();

        public BulkLinkReviewDialogV1420(Window owner, string category, List<BulkLinkCandidateV1420> cands)
        {
            Candidates = cands;
            Title = "Review & Confirm Bulk Link — " + category;
            Width = 900; Height = 600; MinWidth = 640; MinHeight = 400;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null) Owner = owner;
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1F));
            Foreground = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4));
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;

            var root = new DockPanel { Margin = new Thickness(16) };
            var top = new StackPanel();
            banner = new TextBlock
            {
                Text = "⚠  " + CategoryBulkLinkV1420.WarningText,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD8, 0xA8)),
                FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap
            };
            var bannerBox = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x2E, 0x0C)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 10), Child = banner
            };
            top.Children.Add(bannerBox);
            top.Children.Add(new TextBlock { Text = cands.Count + " unlinked mod" + (cands.Count == 1 ? "" : "s") + " in " + category + ". Tick the matches you want to link; use ↗ to open a candidate in your browser first.", Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2)), Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            linkBtn = MakeBtn("", true);
            linkBtn.Click += (s, e) => { SyncChecks(); Confirmed = true; Close(); };
            var cancel = MakeBtn("Cancel", false);
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.IsCancel = true;
            cancel.Click += (s, e) => { Confirmed = false; Close(); };
            bottom.Children.Add(linkBtn); bottom.Children.Add(cancel);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            list = new StackPanel();
            foreach (var c in cands) list.Children.Add(MakeRow(c));
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            Content = root;
            UpdateLinkButton();
            UiThemeV1423.ApplyToWindow(this);
        }

        static Button MakeBtn(string text, bool primary)
        {
            return new Button { Content = text, MinWidth = 120, Height = 30, Padding = new Thickness(12, 0, 12, 0), Background = new SolidColorBrush(primary ? Color.FromRgb(0x4C, 0x8D, 0xFF) : Color.FromRgb(0x25, 0x29, 0x33)), Foreground = Brushes.White, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
        }

        Border MakeRow(BulkLinkCandidateV1420 c)
        {
            var g = new Grid { Margin = new Thickness(4, 3, 4, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            bool has = !string.IsNullOrEmpty(c.LinkTarget);
            var cb = new CheckBox { IsChecked = c.Checked && has, IsEnabled = has, VerticalAlignment = VerticalAlignment.Center, Tag = c };
            cb.Checked += (s, e) => { c.Checked = true; UpdateLinkButton(); };
            cb.Unchecked += (s, e) => { c.Checked = false; UpdateLinkButton(); };
            boxes.Add(cb);
            Grid.SetColumn(cb, 0); g.Children.Add(cb);
            var name = new TextBlock { Text = c.Row != null ? c.Row.Component : "", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(name, 1); g.Children.Add(name);
            var cand = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            cand.Children.Add(new TextBlock { Text = has ? c.CandidateName : "No match found", Foreground = has ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2)), TextTrimming = TextTrimming.CharacterEllipsis });
            if (has) cand.Children.Add(new TextBlock { Text = c.Url, Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xB0, 0xFF)), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = c.Url });
            else if (!string.IsNullOrEmpty(c.Note)) cand.Children.Add(new TextBlock { Text = c.Note, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2)), FontSize = 11 });
            if (!string.IsNullOrEmpty(c.BundleBadge) || !string.IsNullOrEmpty(c.BundleWarning))
            {
                var bw = new WrapPanel { Margin = new Thickness(0, 3, 0, 0) };
                if (!string.IsNullOrEmpty(c.BundleBadge))
                {
                    bw.Children.Add(new Border
                    {
                        Background = new SolidColorBrush(c.BundleFlagged ? Color.FromRgb(0x7C, 0x2D, 0x12) : Color.FromRgb(0x1E, 0x3A, 0x5F)),
                        CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 0, 6, 2),
                        Child = new TextBlock { Text = c.BundleBadge, Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.SemiBold }
                    });
                }
                if (!string.IsNullOrEmpty(c.BundleWarning))
                    bw.Children.Add(new TextBlock { Text = c.BundleWarning, Foreground = new SolidColorBrush(c.BundleFlagged ? Color.FromRgb(0xFD, 0xBA, 0x74) : Color.FromRgb(0x93, 0xC5, 0xFD)), FontSize = 10.5, TextWrapping = TextWrapping.Wrap });
                cand.Children.Add(bw);
            }
            Grid.SetColumn(cand, 2); g.Children.Add(cand);
            bool high = c.HighConfidence;
            var conf = new TextBlock
            {
                Text = has ? c.Confidence + "% · " + (high ? "high" : c.ConfidenceLabel) : "—",
                Foreground = high ? new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C)) : new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(conf, 3); g.Children.Add(conf);
            var open = new Button { Content = "↗", Width = 30, Height = 24, ToolTip = has ? "Open this candidate in your browser" : "No candidate to open", IsEnabled = has && BrowserLinks.IsWebUrl(c.Url), Background = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33)), Foreground = Brushes.White, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            string url = c.Url;
            open.Click += (s, e) => { BrowserLinks.Open(url); };
            Grid.SetColumn(open, 4); g.Children.Add(open);
            return new Border { Child = g, Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(4) };
        }

        void SyncChecks() { foreach (var cb in boxes) { var c = cb.Tag as BulkLinkCandidateV1420; if (c != null) c.Checked = cb.IsChecked == true && cb.IsEnabled; } }
        void UpdateLinkButton()
        {
            int n = boxes.Count(b => b.IsChecked == true && b.IsEnabled);
            linkBtn.Content = "Link Checked (" + n + ")";
            linkBtn.IsEnabled = n > 0;
        }

        // test hooks
        public string BannerTextForTest { get { return banner.Text; } }
        public Brush BannerBorderForTest { get { return ((Border)banner.Parent).BorderBrush; } }
        public List<bool> CheckedStatesForTest { get { return boxes.Select(b => b.IsChecked == true).ToList(); } }
        public string LinkButtonTextForTest { get { SyncChecks(); UpdateLinkButton(); return Convert.ToString(linkBtn.Content); } }
        public int OpenButtonsForTest { get { return FindAll<Button>(list).Count(b => Equals(b.Content, "↗") && b.IsEnabled); } }
        public void SetCheckedForTest(int i, bool on) { boxes[i].IsChecked = on; }
        static IEnumerable<T> FindAll<T>(DependencyObject d) where T : DependencyObject
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T) yield return (T)c;
                foreach (var x in FindAll<T>(c)) yield return x;
            }
        }
    }


    public static class BulkLinkBackupV1420
    {
        public static string LastBackupDir = "";

        static string Esc(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in s ?? "")
            {
                if (ch == '"') sb.Append("\\\"");
                else if (ch == '\\') sb.Append("\\\\");
                else if (ch < 0x20) sb.Append("\\u" + ((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        // Timestamped backup of the PC-local source-link config files + manifest of the batch about to be linked.
        // Created BEFORE any link is written. Returns the backup folder, or throws on failure.
        public static string Create(List<BulkLinkCandidateV1420> chosen)
        {
            string baseDir = Program.BaseDir ?? ".";
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            string dir = Path.Combine(BackupManager.Root, stamp + "_bulk_link_sources");
            int n = 2;
            while (Directory.Exists(dir)) dir = Path.Combine(BackupManager.Root, stamp + "_bulk_link_sources_" + (n++));
            Directory.CreateDirectory(dir);
            var files = new List<string> { "gamebanana_mods.json", "sources_catalog.json", "custom_sources.json" };
            var saved = new List<string>(); var missing = new List<string>();
            foreach (var f in files)
            {
                string src = f == "custom_sources.json" ? SourceLinks.CustomPath : Path.Combine(baseDir, f);
                if (File.Exists(src)) { File.Copy(src, Path.Combine(dir, f), true); saved.Add(f); }
                else missing.Add(f);
            }
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"action\": \"category_bulk_link\",");
            sb.AppendLine("  \"created\": \"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\",");
            sb.AppendLine("  \"app_version\": \"" + RemoteSources.AppVersion + "\",");
            sb.AppendLine("  \"backed_up\": [" + string.Join(", ", saved.Select(x => "\"" + x + "\"").ToArray()) + "],");
            sb.AppendLine("  \"not_present\": [" + string.Join(", ", missing.Select(x => "\"" + x + "\"").ToArray()) + "],");
            sb.AppendLine("  \"linked\": [");
            for (int i = 0; i < chosen.Count; i++)
            {
                var c = chosen[i];
                sb.Append("    { \"mod\": \"" + Esc(c.Row != null ? c.Row.Component : "") + "\", \"type\": \"" + (c.IsGameBanana ? "gamebanana" : "github") + "\", \"target\": \"" + Esc(c.LinkTarget) + "\", \"url\": \"" + Esc(c.Url) + "\", \"candidate\": \"" + Esc(c.CandidateName) + "\", \"confidence\": " + c.Confidence + " }");
                sb.AppendLine(i < chosen.Count - 1 ? "," : "");
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            File.WriteAllText(Path.Combine(dir, "bulk_link_manifest.json"), sb.ToString(), new System.Text.UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "manifest.txt"), "Switch Mods Auto-Updater backup\r\naction=category_bulk_link\r\n" + string.Join("\r\n", saved.Select(x => "backup " + x).ToArray()) + "\r\n",
                new System.Text.UTF8Encoding(false));
            try
            {
                var st = AppSettings.Load();
                long freed;
                BackupManager.PruneOldBackups(st.MaxBackupCount, st.MaxBackupSizeMb, dir, out freed);
            }
            catch { }
            LastBackupDir = dir;
            return dir;
        }
    }

    public partial class MainWindow
    {
        public string LastBulkLinkBackupForTest = "";
        readonly HashSet<string> collapsedCategoriesV1420 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool categoryHooksV1420 = false;
        bool categoryRefreshQueuedV1420 = false;
        public int BulkLinksSavedForTest = 0;

        string CategoryKeyV1420(string section) { return (activePage == AppPage.Smash ? "smash|" : "switch|") + (section ?? ""); }

        void SetupCategoryHeadersV1420()
        {
            if (grid == null || categoryHooksV1420) return;
            categoryHooksV1420 = true;
            var groupHeader = (DataTemplate)System.Windows.Markup.XamlReader.Parse(
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<Border Background='#2E7DC3FF' BorderBrush='#5F91D2FF' BorderThickness='1' CornerRadius='6' Padding='8,4,6,4' Margin='0,2,0,4' Cursor='Hand' Tag='CategoryHeaderV1420' ToolTip='Click to collapse / expand this category'>" +   // v1.4.24: soft light-blue translucent glass tint
                "<StackPanel Orientation='Horizontal' VerticalAlignment='Center' HorizontalAlignment='Left'>" +
                "<TextBlock Tag='CategoryChevronV1420' Text='▾' Foreground='#4C8DFF' FontWeight='Bold' FontSize='13' Width='16'/>" +
                "<TextBlock Text='{Binding Name}' Foreground='#EEF7FF' FontWeight='Bold' FontSize='13'/>" +   // v1.4.24: ice-white title for contrast on the light-blue tint
                "<TextBlock Text='{Binding ItemCount, StringFormat={} ({0})}' Foreground='#D6EAFF' FontSize='13'/>" +
                "<Button Tag='CategoryEnableAllV1426' Content='Enable All' Height='20' Padding='8,0,8,0' Margin='12,0,0,0' FontSize='10.5' FontWeight='SemiBold' Cursor='Hand' VerticalAlignment='Center' " +
                "Background='#17332B' Foreground='#7FE0B8' BorderBrush='#2F6B57' BorderThickness='1' Visibility='Collapsed' ToolTip='Enable every toggleable mod in this category'/>" +   // v1.4.26
                "<Button Tag='CategoryDisableAllV1426' Content='Disable All' Height='20' Padding='8,0,8,0' Margin='6,0,0,0' FontSize='10.5' FontWeight='SemiBold' Cursor='Hand' VerticalAlignment='Center' " +
                "Background='#2A2230' Foreground='#E3A3AE' BorderBrush='#5A3A44' BorderThickness='1' Visibility='Collapsed' ToolTip='Disable every toggleable mod in this category'/>" +   // v1.4.26
                "<Button Tag='CategoryBulkLinkV1420' Content='Link Unlinked' Height='20' Padding='8,0,8,0' Margin='6,0,0,0' FontSize='11' Cursor='Hand' VerticalAlignment='Center' " +
                "Background='#EA580C' Foreground='White' BorderThickness='0' Visibility='Collapsed' ToolTip='Find the most likely source for every unlinked mod in this category, then review and confirm before linking'/>" +
                "<Button Tag='CategoryUninstallAllV1427' Content='Uninstall All' Height='20' Padding='8,0,8,0' Margin='6,0,0,0' FontSize='10.5' FontWeight='Bold' Cursor='Hand' VerticalAlignment='Center' " +
                "Background='#7F1D1D' Foreground='#FFE4E6' BorderBrush='#EF4444' BorderThickness='1' Visibility='Collapsed' ToolTip='Uninstall every uninstallable mod in this category from the Switch SD card (asks for confirmation first; protected core CFW items are kept)'/>" +   // v1.4.27
                "</StackPanel></Border></DataTemplate>");
            if (grid.GroupStyle.Count > 0) grid.GroupStyle[0].HeaderTemplate = groupHeader;
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnCategoryBulkLinkClickV1420));
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnCategoryToggleAllClickV1426));   // v1.4.26
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnCategoryUninstallAllClickV1427));   // v1.4.27
            grid.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnCategoryHeaderMouseUpV1420));
            grid.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => QueueCategoryRefreshV1420()));
            grid.LayoutUpdated += (s, e) => { if (tableHostV1780 != null && tableHostV1780.Visibility == Visibility.Collapsed) return; QueueCategoryRefreshV1420(); };   // v1.8.9: not while the gallery hides the table
        }

        // LayoutUpdated fires often; coalesce into one deferred refresh.
        void QueueCategoryRefreshV1420()
        {
            if (categoryRefreshQueuedV1420) return;
            categoryRefreshQueuedV1420 = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                categoryRefreshQueuedV1420 = false;
                try { RefreshCategoryHeadersV1420(); } catch { }
            }));
        }

        static T FindParentV1420<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null)
            {
                if (d is T) return (T)d;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        static IEnumerable<T> FindChildrenV1420<T>(DependencyObject d) where T : DependencyObject
        {
            if (d == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T) yield return (T)c;
                foreach (var x in FindChildrenV1420<T>(c)) yield return x;
            }
        }

        static bool IsInsideBulkButtonV1420(DependencyObject d)
        {
            while (d != null)
            {
                var b = d as Button;
                if (b != null && (Equals(b.Tag, "CategoryBulkLinkV1420") || Equals(b.Tag, "CategoryEnableAllV1426") || Equals(b.Tag, "CategoryDisableAllV1426") || Equals(b.Tag, "CategoryUninstallAllV1427"))) return true;
                if (d is GroupItem) return false;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        static string GroupNameOfV1420(GroupItem gi)
        {
            var g = gi != null ? gi.DataContext as CollectionViewGroup : null;
            return g != null ? Convert.ToString(g.Name) : null;
        }

        static List<ComponentRow> GroupRowsV1420(CollectionViewGroup g)
        {
            var res = new List<ComponentRow>();
            if (g == null) return res;
            foreach (var o in g.Items)
            {
                var r = o as ComponentRow; if (r != null) { res.Add(r); continue; }
                var sub = o as CollectionViewGroup; if (sub != null) res.AddRange(GroupRowsV1420(sub));
            }
            return res;
        }

        void OnCategoryHeaderMouseUpV1420(object sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (src == null || IsInsideBulkButtonV1420(src)) return;
            var gi = FindParentV1420<GroupItem>(src);
            if (gi == null) return;
            // Only clicks on the header itself (not on child rows).
            var row = FindParentV1420<DataGridRow>(src);
            if (row != null) return;
            var hdr = FindChildrenV1420<Border>(gi).FirstOrDefault(b => Equals(b.Tag, "CategoryHeaderV1420"));
            if (hdr == null || !hdr.IsVisible) return;
            Point p = e.GetPosition(hdr);
            if (p.X < 0 || p.Y < 0 || p.X > hdr.ActualWidth || p.Y > hdr.ActualHeight) return;
            string name = GroupNameOfV1420(gi);
            if (name == null) return;
            ToggleCategoryV1420(name);
            e.Handled = true;
        }

        public void ToggleCategoryV1420(string section)
        {
            string k = CategoryKeyV1420(section);
            if (!collapsedCategoriesV1420.Remove(k)) collapsedCategoriesV1420.Add(k);
            RefreshCategoryHeadersV1420();
            if (galleryModeV1780) RefreshGalleryV1780();   // v1.7.118: gallery collapses with details
        }

        public bool IsCategoryCollapsedV1420(string section) { return collapsedCategoriesV1420.Contains(CategoryKeyV1420(section)); }

        void RefreshCategoryHeadersV1420()
        {
            if (grid == null) return;
            foreach (var gi in FindChildrenV1420<GroupItem>(grid))
            {
                string name = GroupNameOfV1420(gi);
                if (name == null) continue;
                bool collapsed = collapsedCategoriesV1420.Contains(CategoryKeyV1420(name));
                var presenter = FindChildrenV1420<ItemsPresenter>(gi).FirstOrDefault();
                if (presenter != null)
                {
                    var want = collapsed ? Visibility.Collapsed : Visibility.Visible;
                    if (presenter.Visibility != want) presenter.Visibility = want;
                }
                var chev = FindChildrenV1420<TextBlock>(gi).FirstOrDefault(t => Equals(t.Tag, "CategoryChevronV1420"));
                if (chev != null) { string want = collapsed ? "▸" : "▾"; if (chev.Text != want) chev.Text = want; }
                var btn = FindChildrenV1420<Button>(gi).FirstOrDefault(b => Equals(b.Tag, "CategoryBulkLinkV1420"));
                if (btn != null)
                {
                    int n = GroupRowsV1420(gi.DataContext as CollectionViewGroup).Count(CategoryBulkLinkV1420.IsUnlinked);
                    var vis = n > 0 ? Visibility.Visible : Visibility.Collapsed;
                    if (btn.Visibility != vis) btn.Visibility = vis;
                    string txt = "Link Unlinked (" + n + ")";
                    if (!Equals(btn.Content, txt)) btn.Content = txt;
                    if (!Equals(btn.Tag, "CategoryBulkLinkV1420")) btn.Tag = "CategoryBulkLinkV1420";
                    btn.CommandParameter = name;
                }
                AlignCategoryHeaderButtonsV1426(gi, null, btn);
            }
        }

        // v1.4.26: positions the category header buttons under the Update / Toggle columns, tracking column widths,
        // display order, visibility and horizontal scrolling.
        double ColumnLeftInV1426(DataGridColumn col, Visual relativeTo)
        {
            if (col == null || col.Visibility != Visibility.Visible) return double.NaN;
            var h = FindChildrenV1420<System.Windows.Controls.Primitives.DataGridColumnHeader>(grid).FirstOrDefault(x => x.Column == col && x.IsVisible);
            if (h == null) return double.NaN;
            try { return h.TransformToVisual(relativeTo).Transform(new Point(0, 0)).X; } catch { return double.NaN; }
        }

        DataGridColumn ColumnByHeaderV1426(string header)
        {
            return grid.Columns.FirstOrDefault(c => Equals(c.Header as string, header));
        }

        void PlaceHeaderButtonV1426(Button b, DataGridColumn col, Border hdr)
        {
            if (b == null) return;
            double left = ColumnLeftInV1426(col, hdr);
            // The header Border lays out its child inside Padding + BorderThickness; margins are relative to that content box.
            if (!double.IsNaN(left)) left -= hdr.Padding.Left + hdr.BorderThickness.Left;
            if (double.IsNaN(left) || col == null) { b.Margin = new Thickness(2, 0, 2, 0); b.Width = double.NaN; return; }
            double w = Math.Max(20, col.ActualWidth - 4);
            var m = new Thickness(Math.Max(0, left + 2), 0, 0, 0);
            if (b.Margin != m) b.Margin = m;
            if (Math.Abs(b.Width - w) > 0.5) b.Width = w;
        }

        // v1.4.26: Enable All / Disable All sit beside the category name. Each is disabled when it would change nothing,
        // or while ARCropolis preset state is still Loading….
        void AlignCategoryHeaderButtonsV1426(GroupItem gi, Border hdr, Button linkBtn)
        {
            var rows = GroupRowsV1420(gi.DataContext as CollectionViewGroup).Where(r => r != null && r.ShowDisableToggle).ToList();
            bool loading = rows.Any(r => ArcPresetStateV1426.ToggleBlocked(r));
            bool anyEnabled = rows.Any(r => !DisableToggle.IsDisabledRow(r));
            bool anyDisabled = rows.Any(r => DisableToggle.IsDisabledRow(r));
            var vis = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var en = FindChildrenV1420<Button>(gi).FirstOrDefault(b => Equals(b.Tag, "CategoryEnableAllV1426"));
            var dis = FindChildrenV1420<Button>(gi).FirstOrDefault(b => Equals(b.Tag, "CategoryDisableAllV1426"));
            if (en != null) { if (en.Visibility != vis) en.Visibility = vis; bool want = !loading && anyDisabled; if (en.IsEnabled != want) en.IsEnabled = want; }
            if (dis != null) { if (dis.Visibility != vis) dis.Visibility = vis; bool want = !loading && anyEnabled; if (dis.IsEnabled != want) dis.IsEnabled = want; }
            // v1.4.27: Uninstall All shown when the category has uninstallable mods.
            var un = FindChildrenV1420<Button>(gi).FirstOrDefault(b => Equals(b.Tag, "CategoryUninstallAllV1427"));
            if (un != null)
            {
                var cat = SourceLinkSnapshotV189.CatalogEntries();   // v1.8.9: no per-layout disk read
                bool anyUn = GroupRowsV1420(gi.DataContext as CollectionViewGroup).Any(r => IsUninstallableRowV1427(r, cat));
                var uvis = anyUn ? Visibility.Visible : Visibility.Collapsed;
                if (un.Visibility != uvis) un.Visibility = uvis;
            }
        }

        void OnCategoryBulkLinkClickV1420(object sender, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button;
            if (b == null || !Equals(b.Tag, "CategoryBulkLinkV1420")) return;
            e.Handled = true;
            var gi = FindParentV1420<GroupItem>(b);
            string name = GroupNameOfV1420(gi);
            if (name == null) return;
            var rows = GroupRowsV1420(gi.DataContext as CollectionViewGroup).Where(CategoryBulkLinkV1420.IsUnlinked).ToList();
            if (rows.Count == 0) return;
            StartCategoryBulkLinkV1420(name, rows, true);
        }

        public BulkLinkProgressV1420 StartCategoryBulkLinkV1420(string category, List<ComponentRow> rows, bool showUi)
        {
            // v2.1.25 (Eric): the per-category bulk link uses the same shared dialog as "Link Sources for All Mods…", scoped to this category.
            if (showUi) { OpenBulkLinkSourcesV2125(category, true); return null; }
            var prog = new BulkLinkProgressV1420(this, category);
            var results = new List<BulkLinkCandidateV1420>();
            bool allowNetwork = true;
            var t = new Thread(() =>
            {
                int done = 0;
                foreach (var r in rows)
                {
                    if (prog.Cancelled) break;
                    BulkLinkCandidateV1420 c;
                    try { c = CategoryBulkLinkV1420.Lookup(r, allowNetwork); } catch { c = new BulkLinkCandidateV1420 { Row = r, Note = "Lookup failed" }; }
                    lock (results) results.Add(c);
                    done++;
                    int d = done;
                    Dispatcher.BeginInvoke(new Action(() => prog.Report(d, rows.Count, r.Component)));
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    bool cancelled = prog.Cancelled;
                    prog.MarkFinished();
                    try { prog.Close(); } catch { }
                    if (cancelled) { AppendLog("Category link lookup for " + category + " cancelled."); return; }
                    List<BulkLinkCandidateV1420> cands; lock (results) cands = results.ToList();
                    if (!showUi) { LastBulkCandidatesForTest = cands; return; }
                    var dlg = new BulkLinkReviewDialogV1420(this, category, cands);
                    dlg.ShowDialog();
                    if (dlg.Confirmed) ApplyBulkLinksV1420(cands.Where(x => x.Checked).ToList());
                }));
            });
            t.IsBackground = true;
            prog.Report(0, rows.Count, "");
            t.Start();
            if (showUi) prog.Show();
            return prog;
        }
        public List<BulkLinkCandidateV1420> LastBulkCandidatesForTest = null;

        // Saves checked links (PC-local only) and updates each linked row in place: browser icon immediately, status refreshed in background.
        public int ApplyBulkLinksV1420(List<BulkLinkCandidateV1420> chosen)
        {
            int saved = 0;
            chosen = chosen.Where(c => c != null && c.Row != null && !string.IsNullOrEmpty(c.LinkTarget)).ToList();
            if (chosen.Count == 0) return 0;
            // v1.4.20: timestamped backup of source-link configs + batch manifest BEFORE writing any bulk link.
            try
            {
                LastBulkLinkBackupForTest = BulkLinkBackupV1420.Create(chosen);
                AppendLog("Backed up source-link configs before bulk linking to " + LastBulkLinkBackupForTest);
            }
            catch (Exception ex)
            {
                AppendLog("Bulk link cancelled: could not back up source-link configs first (" + ex.Message + ").");
                return 0;
            }
            foreach (var c in chosen)
            {
                if (!CategoryBulkLinkV1420.Save(c)) continue;
                saved++;
                var r = c.Row;
                if (!c.IsGameBanana)
                {
                    try { SourceLinks.ApplyToRow(r, null, false); r.ActionLabel = "Update"; r.SourceLinked = true; } catch { }
                }
                r.RaiseBrowserLinkChanged();
                AppendLog("  Bulk link: " + r.Component + " → " + c.Url);
                RefreshRowSourceInPlace(r);   // per-row in-place refresh (no full rescan)
                try { ModStateBusV2121.PublishFiles(r, "bulk-link"); } catch { }   // v2.1.25: thumbnails and viewer follow the new link
            }
            BulkLinksSavedForTest += saved;
            UpdateSummary();
            UpdatePushButton();
            QueueCategoryRefreshV1420();
            return saved;
        }

        // test hooks
        public List<GroupItem> GroupItemsForTest() { SetupCategoryHeadersV1420(); UpdateLayout(); return FindChildrenV1420<GroupItem>(grid).ToList(); }
        public bool GroupRowsVisibleForTest(string section)
        {
            foreach (var gi in GroupItemsForTest()) if (GroupNameOfV1420(gi) == section)
                {
                    var p = FindChildrenV1420<ItemsPresenter>(gi).FirstOrDefault();
                    return p == null || p.Visibility == Visibility.Visible;
                }
            return false;
        }
        public string GroupChevronForTest(string section)
        {
            foreach (var gi in GroupItemsForTest()) if (GroupNameOfV1420(gi) == section)
                {
                    var c = FindChildrenV1420<TextBlock>(gi).FirstOrDefault(t => Equals(t.Tag, "CategoryChevronV1420"));
                    return c != null ? c.Text : "";
                }
            return "";
        }
        public Button GroupBulkButtonForTest(string section)
        {
            foreach (var gi in GroupItemsForTest()) if (GroupNameOfV1420(gi) == section)
                    return FindChildrenV1420<Button>(gi).FirstOrDefault(b => Equals(b.Tag, "CategoryBulkLinkV1420"));
            return null;
        }
        public List<string> GroupNamesForTest() { return GroupItemsForTest().Select(GroupNameOfV1420).ToList(); }
    }
}
