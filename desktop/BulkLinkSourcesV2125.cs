// v2.1.25 (Eric): one shared "Link Sources" bulk dialog for ALL mods or a single category (scope parameter).
// Quick Match + Deep Scan, shared remembered confidence slider, review list (thumbnail, title, author,
// confidence %, match type, checkbox), filter / sort / summary, Open on GameBanana, progress with Cancel,
// Apply and Undo last bulk link. Links are written to PC-local metadata only; nothing is written to the Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class BulkLinkItemV2125
    {
        public ComponentRow Row;
        public BulkLinkCandidateV1420 Save;
        public string ModName = "";
        public string Category = "";
        public string Title = "";
        public string Author = "";
        public string Url = "";
        public int Confidence = 0;
        public string MatchType = "";     // "Quick Match" | "Deep Scan" | ""
        public bool IsGameBanana;
        public bool Checked;
        public bool UserToggled = false;
        public string Note = "";
        public GbSearchCandidate Gb;
        public bool HasMatch { get { return Save != null && !string.IsNullOrEmpty(Save.LinkTarget); } }
    }

    public static class BulkLinkEngineV2125
    {
        public const int DefaultThreshold = 85;
        public const int MinThreshold = 50;
        public const int MaxThreshold = 100;

        // Test hook: replaces the whole per-mod lookup (Quick Match + Deep Scan).
        public static Func<ComponentRow, BulkLinkItemV2125> LookupHookForTest = null;
        static readonly SemaphoreSlim Gate = new SemaphoreSlim(2, 2);   // about 2 GameBanana requests at a time

        public static int Threshold
        {
            get
            {
                int v = (int)Math.Round(UiPrefsV166.BulkLinkThresholdV2125);
                if (v < MinThreshold || v > MaxThreshold) v = DefaultThreshold;
                return v;
            }
            set { UiPrefsV166.BulkLinkThresholdV2125 = Math.Max(MinThreshold, Math.Min(MaxThreshold, value)); }
        }

        public static string Norm(string s)
        {
            s = (s ?? "").ToLowerInvariant();
            s = Regex.Replace(s, @"\[[^\]]*\]|\([^)]*\)", " ");
            s = Regex.Replace(s, @"\b(v|ver|version)?\s*\d+(\.\d+)+\b|\bv\d+\b", " ");
            s = Regex.Replace(s, @"[^a-z0-9]+", " ");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        static double WordOverlap(string a, string b)
        {
            var wa = Norm(a).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 2).Distinct().ToList();
            var wb = new HashSet<string>(Norm(b).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            if (wa.Count == 0) return 0;
            return (double)wa.Count(w => wb.Contains(w)) / wa.Count;
        }

        // Confidence 0..100 from title agreement, version-tag stripping, author agreement and the search score.
        public static int ScoreGameBanana(ComponentRow row, GbSearchCandidate c, int searchScore, string detectedAuthors)
        {
            if (c == null) return 0;
            string local = row != null ? (string.IsNullOrEmpty(row.Component) ? row.ModFolder : row.Component) : "";
            string folder = row != null ? (row.ModFolder ?? "") : "";
            string ln = Norm(local), fn = Norm(folder), cn = Norm(c.Name);
            int score;
            if (cn.Length > 0 && (cn == ln || (fn.Length > 0 && cn == fn))) score = 90;
            else
            {
                double ov = Math.Max(WordOverlap(local, c.Name), folder.Length > 0 ? WordOverlap(folder, c.Name) : 0);
                double rev = WordOverlap(c.Name, local + " " + folder);
                score = (int)Math.Round(35 + 45 * Math.Min(ov, 0.5 + 0.5 * rev));
                if (ov >= 0.999 && rev < 0.999) score = Math.Min(score, 80);   // candidate adds extra words
            }
            score = Math.Max(score, Math.Min(searchScore, 88));
            string authors = ((row != null ? row.ModAuthors : "") ?? "") + " " + (detectedAuthors ?? "");
            if (!string.IsNullOrEmpty(c.Author) && authors.Trim().Length > 0 && authors.IndexOf(c.Author, StringComparison.OrdinalIgnoreCase) >= 0) score += 8;
            else if (c.AuthorMatch) score += 6;
            if (c.ExactTitle && score < 90) score = Math.Max(score, 88);
            return Math.Max(0, Math.Min(100, score));
        }

        static T WithGate<T>(Func<T> f, CancellationToken ct)
        {
            Gate.Wait(ct);
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    try { return f(); }
                    catch (System.Net.WebException wex)
                    {
                        var resp = wex.Response as System.Net.HttpWebResponse;
                        if (resp != null && (int)resp.StatusCode == 429 && attempt < 3)
                        {
                            Thread.Sleep(1000 * (attempt + 1) * (attempt + 1));   // honor 429 with backoff
                            continue;
                        }
                        throw;
                    }
                }
            }
            finally { Gate.Release(); }
        }

        public static BulkLinkItemV2125 Lookup(ComponentRow row, CancellationToken ct)
        {
            if (LookupHookForTest != null) { var h = LookupHookForTest(row) ?? new BulkLinkItemV2125(); h.Row = row; FillNames(h, row); return h; }
            return CategoryBulkLinkV1420.UsesGameBanana(row) ? LookupGameBanana(row, ct) : LookupGitHub(row, ct);
        }

        static void FillNames(BulkLinkItemV2125 it, ComponentRow row)
        {
            if (row == null) return;
            if (it.ModName.Length == 0) it.ModName = row.Component ?? "";
            if (it.Category.Length == 0) it.Category = row.Section ?? "";
        }

        static BulkLinkItemV2125 LookupGameBanana(ComponentRow row, CancellationToken ct)
        {
            var it = new BulkLinkItemV2125 { Row = row, IsGameBanana = true };
            FillNames(it, row);
            string folder = GbLinkHelper.FolderOf(row);
            GbSearchCandidate best = null; int bestScore = -1; string bestType = "";
            try
            {
                var q = WithGate(() => GameBananaDiscovery.FindCandidates(folder, row.Component, row.ModAuthors ?? "", true), ct);
                foreach (var c in (q != null ? q.Candidates : null) ?? new List<GbSearchCandidate>())
                {
                    if (c == null || string.IsNullOrEmpty(c.ModId)) continue;
                    if ((c.ProfileUrl ?? "").IndexOf("/members/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    int s = ScoreGameBanana(row, c, (int)Math.Round(Math.Max(0, Math.Min(1, c.Score)) * 100), "");
                    if (s > bestScore) { bestScore = s; best = c; bestType = "Quick Match"; }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { it.Note = "Quick Match failed: " + ex.Message; }
            if (ct.IsCancellationRequested) throw new OperationCanceledException();

            // Deep Scan when Quick Match is not already a very strong match.
            if (bestScore < 95)
            {
                try
                {
                    var d = WithGate(() => DeepScanEngineV1423.ScanGameBananaMod(row, null, ct, null), ct);
                    foreach (var dc in (d != null ? d.Candidates : null) ?? new List<DeepScanGbCandidate>())
                    {
                        var c = dc != null ? dc.Candidate : null;
                        if (c == null || string.IsNullOrEmpty(c.ModId)) continue;
                        string u = c.ProfileUrl ?? "";
                        if (u.Length > 0 && u.IndexOf("/mods/", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        int s = ScoreGameBanana(row, c, (int)Math.Round(dc.DeepScore), d.DetectedAuthors);
                        if (d.DirectGbId.Length > 0 && d.DirectGbId == c.ModId) s = 100;
                        if (s > bestScore) { bestScore = s; best = c; bestType = "Deep Scan"; }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { if (it.Note.Length == 0) it.Note = "Deep Scan failed: " + ex.Message; }
            }
            if (best == null) { if (it.Note.Length == 0) it.Note = "No GameBanana match"; return it; }
            it.Gb = best;
            it.Title = best.Name ?? "";
            it.Author = best.Author ?? "";
            it.Url = !string.IsNullOrEmpty(best.ProfileUrl) ? best.ProfileUrl : "https://gamebanana.com/mods/" + best.ModId;
            it.Confidence = Math.Max(0, bestScore);
            it.MatchType = bestType;
            it.Save = new BulkLinkCandidateV1420 { Row = row, IsGameBanana = true, Gb = best, CandidateName = best.Name, LinkTarget = best.ModId, Url = it.Url, Confidence = it.Confidence };
            return it;
        }

        static BulkLinkItemV2125 LookupGitHub(ComponentRow row, CancellationToken ct)
        {
            var it = new BulkLinkItemV2125 { Row = row, IsGameBanana = false };
            FillNames(it, row);
            BulkLinkCandidateV1420 q = null;
            try { q = WithGate(() => CategoryBulkLinkV1420.Lookup(row, true), ct); } catch (OperationCanceledException) { throw; } catch { }
            if (ct.IsCancellationRequested) throw new OperationCanceledException();
            int bestScore = q != null && !string.IsNullOrEmpty(q.LinkTarget) ? q.Confidence : -1;
            string type = "Quick Match";
            BulkLinkCandidateV1420 best = bestScore >= 0 ? q : null;
            string author = best != null && best.LinkTarget.Contains("/") ? best.LinkTarget.Split('/')[0] : "";
            if (bestScore < 95)
            {
                try
                {
                    var d = WithGate(() => DeepScanEngineV1423.ScanGitHubMod(row, null, ct, null), ct);
                    foreach (var dc in (d != null ? d.Candidates : null) ?? new List<DeepScanGhCandidate>())
                    {
                        if (dc == null || dc.Repo == null || string.IsNullOrEmpty(dc.Repo.FullName)) continue;
                        if (dc.Confidence > bestScore)
                        {
                            bestScore = dc.Confidence; type = "Deep Scan";
                            best = new BulkLinkCandidateV1420 { Row = row, IsGameBanana = false, CandidateName = dc.Repo.FullName, LinkTarget = dc.Repo.FullName, Url = "https://github.com/" + dc.Repo.FullName, Confidence = dc.Confidence };
                            author = dc.Repo.FullName.Split('/')[0];
                        }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }
            if (best == null) { it.Note = q != null && q.Note.Length > 0 ? q.Note : "No GitHub source found"; return it; }
            best.Row = row;
            it.Save = best;
            it.Title = best.CandidateName;
            it.Author = author;
            it.Url = best.Url;
            it.Confidence = Math.Max(0, Math.Min(100, bestScore));
            it.MatchType = type;
            return it;
        }

        // Unlinked mods only, optionally limited to one category (section). Already user-linked mods are skipped.
        public static List<ComponentRow> Scope(IEnumerable<ComponentRow> all, string category)
        {
            return (all ?? new List<ComponentRow>()).Where(r => r != null && CategoryBulkLinkV1420.IsUnlinked(r)
                && (category == null || string.Equals(r.Section ?? "", category, StringComparison.Ordinal))).Distinct().ToList();
        }

        public static void ApplyThreshold(IEnumerable<BulkLinkItemV2125> items, int threshold, bool resetManual)
        {
            foreach (var it in items)
            {
                if (resetManual) it.UserToggled = false;
                if (!it.UserToggled) it.Checked = it.HasMatch && it.Confidence >= threshold;
                if (!it.HasMatch) it.Checked = false;
            }
        }

        public static string Summary(IEnumerable<BulkLinkItemV2125> items, int threshold)
        {
            var l = items.ToList();
            int above = l.Count(i => i.HasMatch && i.Confidence >= threshold);
            int below = l.Count(i => i.HasMatch && i.Confidence < threshold);
            int none = l.Count(i => !i.HasMatch);
            int sel = l.Count(i => i.Checked);
            return above + " matched · " + below + " below threshold · " + none + " no match · " + sel + " selected";
        }

        // ---- Undo last bulk link: snapshot of the PC-local link files taken right before Apply ----
        static readonly string[] LinkFiles = { "gamebanana_mods.json", "custom_sources.json", "sources_catalog.json" };
        static string UndoDir { get { return Path.Combine(Program.BaseDir ?? ".", "bulk_link_undo_v2125"); } }
        static string FilePath(string f) { return f == "custom_sources.json" ? SourceLinks.CustomPath : f == "gamebanana_mods.json" ? GameBananaClient.MappingPath : Path.Combine(Program.BaseDir ?? ".", f); }

        public static bool CanUndo { get { return File.Exists(Path.Combine(UndoDir, "undo.txt")); } }

        public static void SnapshotForUndo()
        {
            string dir = UndoDir;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var missing = new List<string>();
            foreach (var f in LinkFiles)
            {
                string src = FilePath(f);
                if (File.Exists(src)) File.Copy(src, Path.Combine(dir, f), true); else missing.Add(f);
            }
            File.WriteAllText(Path.Combine(dir, "undo.txt"), string.Join("\n", missing.ToArray()), new System.Text.UTF8Encoding(false));
        }

        public static bool UndoLast()
        {
            string dir = UndoDir;
            string marker = Path.Combine(dir, "undo.txt");
            if (!File.Exists(marker)) return false;
            var missing = new HashSet<string>(File.ReadAllText(marker).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0));
            foreach (var f in LinkFiles)
            {
                string dst = FilePath(f);
                string bak = Path.Combine(dir, f);
                if (missing.Contains(f)) { if (File.Exists(dst)) File.Delete(dst); }
                else if (File.Exists(bak)) File.Copy(bak, dst, true);
            }
            try { Directory.Delete(dir, true); } catch { }
            try { GameBananaDiscovery.ClearCaches(); } catch { }
            return true;
        }
    }

    // Shared dialog. category == null means "All mods"; otherwise the dialog is scoped to that category.
    public class BulkLinkSourcesDialogV2125 : Window
    {
        readonly MainWindow ownerWin;
        readonly string category;
        readonly List<ComponentRow> scopeRows;
        readonly List<BulkLinkItemV2125> items = new List<BulkLinkItemV2125>();
        readonly CancellationTokenSource cts = new CancellationTokenSource();
        readonly StackPanel list = new StackPanel();
        readonly TextBlock status = new TextBlock();
        readonly TextBlock summary = new TextBlock();
        readonly TextBlock thresholdLabel = new TextBlock();
        readonly ProgressBar bar = new ProgressBar();
        readonly Slider slider = new Slider();
        readonly ComboBox filter = new ComboBox();
        readonly CheckBox sortConf = new CheckBox();
        readonly Button apply = new Button();
        readonly Button undo = new Button();
        readonly Button cancel = new Button();
        int threshold;
        bool scanning = true;
        bool applied = false;
        public int AppliedCount { get; private set; }
        public bool Undone { get; private set; }
        public List<BulkLinkItemV2125> ItemsForTest { get { return items; } }
        public string SummaryForTest { get { return summary.Text; } }

        static SolidColorBrush B(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        static readonly SolidColorBrush Fg = B(0xEC, 0xEF, 0xF4), Dim = B(0x9A, 0xA1, 0xB2), Panel = B(0x25, 0x29, 0x33);

        public BulkLinkSourcesDialogV2125(MainWindow owner, string category, List<ComponentRow> rows)
        {
            ownerWin = owner;
            this.category = category;
            scopeRows = rows ?? new List<ComponentRow>();
            threshold = BulkLinkEngineV2125.Threshold;
            Title = category == null ? "Link Sources for All Mods" : "Link Sources — " + category;
            Width = 980; Height = 680; MinWidth = 760; MinHeight = 480;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            Background = B(0x14, 0x17, 0x1F); Foreground = Fg;

            var root = new DockPanel { Margin = new Thickness(16) };
            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = Title + "  ·  " + scopeRows.Count + " unlinked mod" + (scopeRows.Count == 1 ? "" : "s"), FontSize = 17, FontWeight = FontWeights.SemiBold });
            head.Children.Add(new TextBlock { Text = "Quick Match and Deep Scan look for a source for each unlinked mod. Only matches at or above the confidence threshold are checked. Review before applying. Links are saved on this PC only; nothing is written to the Switch.", Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });

            var controls = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            thresholdLabel.Text = "Confidence threshold: " + threshold + "%";
            thresholdLabel.VerticalAlignment = VerticalAlignment.Center; thresholdLabel.Margin = new Thickness(0, 0, 8, 0); thresholdLabel.MinWidth = 170;
            controls.Children.Add(thresholdLabel);
            slider.Minimum = BulkLinkEngineV2125.MinThreshold; slider.Maximum = BulkLinkEngineV2125.MaxThreshold; slider.Value = threshold;
            slider.TickFrequency = 5; slider.IsSnapToTickEnabled = true; slider.Width = 220; slider.VerticalAlignment = VerticalAlignment.Center;
            slider.ToolTip = "Matches at or above this confidence are checked automatically. Remembered for both the all-mods and category dialogs.";
            slider.ValueChanged += (s, e) => OnThresholdChanged();
            controls.Children.Add(slider);
            controls.Children.Add(new TextBlock { Text = "Show:", Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 6, 0) });
            foreach (var f in new[] { "All", "Above threshold", "Below threshold", "No match" }) filter.Items.Add(f);
            filter.SelectedIndex = 0; filter.Width = 130; filter.VerticalAlignment = VerticalAlignment.Center;
            filter.SelectionChanged += (s, e) => Render();
            controls.Children.Add(filter);
            sortConf.Content = "Sort by confidence"; sortConf.Foreground = Fg; sortConf.VerticalAlignment = VerticalAlignment.Center; sortConf.Margin = new Thickness(14, 0, 0, 0);
            sortConf.Checked += (s, e) => Render(); sortConf.Unchecked += (s, e) => Render();
            controls.Children.Add(sortConf);
            var checkAll = SmallButton("Check shown");
            checkAll.Click += (s, e) => { foreach (var it in Shown()) if (it.HasMatch) { it.Checked = true; it.UserToggled = true; } Render(); };
            var uncheckAll = SmallButton("Uncheck shown");
            uncheckAll.Click += (s, e) => { foreach (var it in Shown()) { it.Checked = false; it.UserToggled = true; } Render(); };
            controls.Children.Add(checkAll); controls.Children.Add(uncheckAll);
            head.Children.Add(controls);

            status.Foreground = Dim; status.Margin = new Thickness(0, 0, 0, 4);
            head.Children.Add(status);
            bar.Height = 6; bar.Minimum = 0; bar.Maximum = Math.Max(1, scopeRows.Count);
            bar.Foreground = B(0x4C, 0x8D, 0xFF); bar.Background = Panel; bar.BorderThickness = new Thickness(0); bar.Margin = new Thickness(0, 0, 0, 6);
            head.Children.Add(bar);
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            summary.VerticalAlignment = VerticalAlignment.Center; summary.FontWeight = FontWeights.SemiBold;
            foot.Children.Add(summary);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            undo.Content = "Undo last bulk link"; StyleBtn(undo); undo.IsEnabled = BulkLinkEngineV2125.CanUndo;
            undo.Click += (s, e) => DoUndo();
            apply.Content = "Apply"; StyleBtn(apply); apply.IsEnabled = false; apply.FontWeight = FontWeights.SemiBold;
            apply.Click += (s, e) => DoApply();
            cancel.Content = "Cancel"; StyleBtn(cancel);
            cancel.Click += (s, e) => { if (scanning) { cts.Cancel(); status.Text = "Cancelling…"; } else Close(); };
            buttons.Children.Add(undo); buttons.Children.Add(apply); buttons.Children.Add(cancel);
            DockPanel.SetDock(buttons, Dock.Right);
            foot.Children.Add(buttons);
            DockPanel.SetDock(foot, Dock.Bottom);
            root.Children.Add(foot);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Background = B(0x0F, 0x11, 0x17) };
            root.Children.Add(new Border { BorderBrush = Panel, BorderThickness = new Thickness(1), Child = scroll });
            Content = root;
            Closing += (s, e) => { try { cts.Cancel(); } catch { } };
            Loaded += (s, e) => StartScan();
        }

        static void StyleBtn(Button b)
        {
            b.MinWidth = 90; b.Height = 30; b.Margin = new Thickness(8, 0, 0, 0); b.Padding = new Thickness(12, 0, 12, 0);
            b.Background = Panel; b.Foreground = Fg; b.BorderThickness = new Thickness(0); b.Cursor = Cursors.Hand;
        }
        static Button SmallButton(string text)
        {
            var b = new Button { Content = text, Height = 24, Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(8, 0, 8, 0), Background = Panel, Foreground = Fg, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, FontSize = 11.5 };
            return b;
        }

        void OnThresholdChanged()
        {
            int v = (int)Math.Round(slider.Value);
            if (v == threshold) return;
            threshold = v;
            thresholdLabel.Text = "Confidence threshold: " + threshold + "%";
            BulkLinkEngineV2125.Threshold = threshold;
            BulkLinkEngineV2125.ApplyThreshold(items, threshold, true);
            Render();
        }

        void StartScan()
        {
            status.Text = "Starting…";
            var rows = scopeRows.ToList();
            var t = new Thread(() =>
            {
                int done = 0;
                var workers = new List<Thread>();
                int next = -1;
                object lk = new object();
                int nWorkers = Math.Min(2, Math.Max(1, rows.Count));
                for (int w = 0; w < nWorkers; w++)
                {
                    var th = new Thread(() =>
                    {
                        while (true)
                        {
                            int i; lock (lk) { i = ++next; }
                            if (i >= rows.Count || cts.IsCancellationRequested) return;
                            var r = rows[i];
                            BulkLinkItemV2125 it;
                            try { it = BulkLinkEngineV2125.Lookup(r, cts.Token); }
                            catch (OperationCanceledException) { return; }
                            catch (Exception ex) { it = new BulkLinkItemV2125 { Row = r, ModName = r.Component ?? "", Category = r.Section ?? "", Note = "Lookup failed: " + ex.Message }; }
                            int d;
                            lock (items) { items.Add(it); d = ++done; }
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                bar.Value = d;
                                status.Text = "Scanning " + d + " / " + rows.Count + "  ·  " + (r.Component ?? "");
                                BulkLinkEngineV2125.ApplyThreshold(items, threshold, false);
                                Render();
                            }));
                        }
                    });
                    th.IsBackground = true; workers.Add(th); th.Start();
                }
                foreach (var th in workers) th.Join();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    scanning = false;
                    bool cancelled = cts.IsCancellationRequested;
                    lock (items) items.Sort((a, b) => scopeRows.IndexOf(a.Row).CompareTo(scopeRows.IndexOf(b.Row)));
                    BulkLinkEngineV2125.ApplyThreshold(items, threshold, false);
                    bar.Visibility = Visibility.Collapsed;
                    status.Text = cancelled ? "Scan cancelled — showing the " + items.Count + " mod(s) scanned so far." : "Scan complete.";
                    cancel.Content = "Close";
                    Render();
                }));
            });
            t.IsBackground = true; t.Start();
        }

        List<BulkLinkItemV2125> Shown()
        {
            List<BulkLinkItemV2125> l; lock (items) l = items.ToList();
            string f = filter.SelectedItem as string ?? "All";
            if (f == "Above threshold") l = l.Where(i => i.HasMatch && i.Confidence >= threshold).ToList();
            else if (f == "Below threshold") l = l.Where(i => i.HasMatch && i.Confidence < threshold).ToList();
            else if (f == "No match") l = l.Where(i => !i.HasMatch).ToList();
            if (sortConf.IsChecked == true) l = l.OrderByDescending(i => i.HasMatch).ThenByDescending(i => i.Confidence).ToList();
            return l;
        }

        void Render()
        {
            list.Children.Clear();
            foreach (var it in Shown()) list.Children.Add(RowUi(it));
            List<BulkLinkItemV2125> all; lock (items) all = items.ToList();
            summary.Text = BulkLinkEngineV2125.Summary(all, threshold);
            apply.IsEnabled = !applied && all.Any(i => i.Checked && i.HasMatch);
            apply.Content = "Apply (" + all.Count(i => i.Checked && i.HasMatch) + ")";
        }

        FrameworkElement RowUi(BulkLinkItemV2125 it)
        {
            var g = new Grid { Margin = new Thickness(6, 4, 6, 4) };
            foreach (var w in new[] { 28.0, 76.0, 230.0 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foreach (var w in new[] { 120.0, 90.0, 130.0 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });

            var cb = new CheckBox { IsChecked = it.Checked, IsEnabled = it.HasMatch && !applied, VerticalAlignment = VerticalAlignment.Center };
            cb.Checked += (s, e) => { if (!it.Checked) { it.Checked = true; it.UserToggled = true; UpdateFooter(); } };
            cb.Unchecked += (s, e) => { if (it.Checked) { it.Checked = false; it.UserToggled = true; UpdateFooter(); } };
            Grid.SetColumn(cb, 0); g.Children.Add(cb);

            FrameworkElement thumb;
            try
            {
                if (it.IsGameBanana && it.Gb != null) thumb = GbThumbnails.MakeThumbnailBox(it.Gb, this);
                else thumb = new Border { Background = Panel };
            }
            catch { thumb = new Border { Background = Panel }; }
            thumb.Width = 68; thumb.Height = 40; thumb.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(thumb, 1); g.Children.Add(thumb);

            var mod = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            mod.Children.Add(new TextBlock { Text = it.ModName, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.ModName });
            mod.Children.Add(new TextBlock { Text = it.Category, Foreground = Dim, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(mod, 2); g.Children.Add(mod);

            var cand = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            if (it.HasMatch)
            {
                cand.Children.Add(new TextBlock { Text = it.Title, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.Url });
                cand.Children.Add(new TextBlock { Text = it.Author.Length > 0 ? "by " + it.Author : (it.IsGameBanana ? "GameBanana" : "GitHub"), Foreground = Dim, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
            }
            else cand.Children.Add(new TextBlock { Text = it.Note.Length > 0 ? it.Note : "No match", Foreground = Dim, FontStyle = FontStyles.Italic });
            Grid.SetColumn(cand, 3); g.Children.Add(cand);

            bool above = it.HasMatch && it.Confidence >= threshold;
            var conf = new TextBlock { Text = it.HasMatch ? it.Confidence + "%" : "—", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, Foreground = !it.HasMatch ? Dim : above ? B(0x3D, 0xD6, 0x8C) : B(0xFF, 0xB8, 0x4D) };
            Grid.SetColumn(conf, 4); g.Children.Add(conf);
            var type = new TextBlock { Text = it.HasMatch ? it.MatchType : "", VerticalAlignment = VerticalAlignment.Center, Foreground = Dim };
            Grid.SetColumn(type, 5); g.Children.Add(type);

            var open = SmallButton(it.IsGameBanana ? "Open on GameBanana" : "Open on GitHub");
            open.Margin = new Thickness(0); open.VerticalAlignment = VerticalAlignment.Center;
            open.Visibility = it.HasMatch && it.Url.Length > 0 ? Visibility.Visible : Visibility.Hidden;
            string url = it.Url;
            open.Click += (s, e) => { try { BrowserLinks.Open(url); } catch { } };
            Grid.SetColumn(open, 6); g.Children.Add(open);

            return new Border { BorderBrush = Panel, BorderThickness = new Thickness(0, 0, 0, 1), Child = g };
        }

        void UpdateFooter()
        {
            List<BulkLinkItemV2125> all; lock (items) all = items.ToList();
            summary.Text = BulkLinkEngineV2125.Summary(all, threshold);
            int n = all.Count(i => i.Checked && i.HasMatch);
            apply.IsEnabled = !applied && n > 0;
            apply.Content = "Apply (" + n + ")";
        }

        void DoApply()
        {
            if (scanning) { cts.Cancel(); }
            List<BulkLinkItemV2125> chosen; lock (items) chosen = items.Where(i => i.Checked && i.HasMatch && i.Row != null && CategoryBulkLinkV1420.IsUnlinked(i.Row)).ToList();
            if (chosen.Count == 0) return;
            try { BulkLinkEngineV2125.SnapshotForUndo(); } catch (Exception ex) { status.Text = "Could not prepare Undo (" + ex.Message + "). Nothing was linked."; return; }
            int saved = ownerWin != null ? ownerWin.ApplyBulkLinksV1420(chosen.Select(i => i.Save).ToList()) : 0;
            AppliedCount = saved;
            applied = true;
            status.Text = "Linked " + saved + " mod" + (saved == 1 ? "" : "s") + ". Use \"Undo last bulk link\" to restore the previous links.";
            undo.IsEnabled = BulkLinkEngineV2125.CanUndo;
            cancel.Content = "Close";
            Render();
        }

        void DoUndo()
        {
            if (!BulkLinkEngineV2125.UndoLast()) { undo.IsEnabled = false; return; }
            Undone = true;
            if (ownerWin != null) ownerWin.RefreshAllRowsAfterBulkUndoV2125();
            undo.IsEnabled = false;
            status.Text = "Last bulk link undone. Previous links restored.";
        }
    }

    public partial class MainWindow
    {
        Button linkAllBtnV2125;

        public List<ComponentRow> AllRowsForBulkLinkV2125()
        {
            var l = new List<ComponentRow>();
            l.AddRange(allRows); l.AddRange(smashRows);
            return l;
        }

        public void RefreshAllRowsAfterBulkUndoV2125()
        {
            try
            {
                var map = GameBananaClient.LoadMappings();
                foreach (var r in AllRowsForBulkLinkV2125())
                {
                    if (r == null) continue;
                    if (r.IsCosmeticMod)
                    {
                        GbModMapping m;
                        string folder = GbLinkHelper.FolderOf(r);
                        if (map.TryGetValue(folder, out m) && m != null) { r.GameBananaId = m.ModId; r.GameBananaUrl = m.Url; }
                        else { r.GameBananaId = ""; r.GameBananaUrl = ""; }
                    }
                    RefreshRowSourceInPlace(r);
                    try { ModStateBusV2121.PublishFiles(r, "bulk-link-undo"); } catch { }
                }
                UpdateSummary(); UpdatePushButton(); QueueCategoryRefreshV1420();
            }
            catch { }
        }

        public BulkLinkSourcesDialogV2125 OpenBulkLinkSourcesV2125(string category, bool show)
        {
            List<ComponentRow> rows = category == null
                ? BulkLinkEngineV2125.Scope(AllRowsForBulkLinkV2125(), null)
                : BulkLinkEngineV2125.Scope(AllRowsForBulkLinkV2125(), category);
            var dlg = new BulkLinkSourcesDialogV2125(this, category, rows);
            if (show) dlg.ShowDialog();
            return dlg;
        }

        public void InstallBulkLinkAllButtonV2125()
        {
            if (linkAllBtnV2125 != null) return;
            var shell = UtilitiesExpandedForTestV214 as DockPanel;
            if (shell == null) return;
            var bar = shell.Children.OfType<WrapPanel>().FirstOrDefault();
            if (bar == null) return;
            linkAllBtnV2125 = new Button
            {
                Content = "Link Sources for All Mods…", Tag = "LinkSourcesAllV2125", Height = 24,
                Margin = new Thickness(6, 2, 0, 2), Padding = new Thickness(10, 0, 10, 0), Cursor = Cursors.Hand,
                ToolTip = "Quick Match + Deep Scan for every unlinked mod in all categories, with a confidence threshold and a review list before linking. Works in Hardware Mode and Emulator Mode."
            };
            linkAllBtnV2125.Click += (s, e) => OpenBulkLinkSourcesV2125(null, true);
            bar.Children.Add(linkAllBtnV2125);
        }
        public Button LinkAllButtonForTestV2125 { get { return linkAllBtnV2125; } }
    }

}
