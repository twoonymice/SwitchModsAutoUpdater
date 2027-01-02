using System.Text.RegularExpressions;
// v2.2.0 (Eric): reworked bulk Link Sources dialog (shared by the universal and per-category buttons).
// Scope picker, per-mod Details, hover / selection, default-checked shown mods, link profiles, Unlink mode,
// original -> candidate thumbnails, per-mod and global Quick / Deep scans and expandable candidates.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    // Shared dialog. category == null means every category; page narrows it to one page (null = all).
    public partial class BulkLinkSourcesDialogV2125 : Window
    {
        public const string FilterAbove = "Above threshold", FilterBelow = "Below threshold", FilterAtOrBelow = "At or below threshold", FilterAll = "All", FilterNone = "No match";
        public const string ProfilesLabel = "Undo/Switch to Previous Links";

        readonly MainWindow ownerWin;
        readonly string category;
        readonly string page;
        List<ComponentRow> scopeRows;
        readonly List<ComponentRow> givenRows;
        readonly List<BulkLinkItemV2125> items = new List<BulkLinkItemV2125>();
        readonly Dictionary<BulkLinkItemV2125, Border> cards = new Dictionary<BulkLinkItemV2125, Border>();
        readonly Dictionary<ComponentRow, Border> ownThumbs = new Dictionary<ComponentRow, Border>();
        readonly Dictionary<string, FrameworkElement> candThumbs = new Dictionary<string, FrameworkElement>();
        CancellationTokenSource cts = new CancellationTokenSource();
        readonly CancellationTokenSource life = new CancellationTokenSource();
        int generation;
        readonly StackPanel list = new StackPanel { Margin = new Thickness(6) };
        readonly TextBlock heading = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock intro = new TextBlock();
        readonly TextBlock status = new TextBlock();
        readonly TextBlock summary = new TextBlock();
        readonly TextBlock thresholdLabel = new TextBlock();
        readonly TextBlock empty = new TextBlock();
        readonly ProgressBar bar = new ProgressBar();
        readonly Slider slider = new Slider();
        readonly ComboBox filter = new ComboBox();
        readonly CheckBox sortConf = new CheckBox();
        readonly Button apply, undo, cancel, modeBtn, quickAll, deepAll;
        Button deepSelV228;   // v2.2.8
        // v2.2.10: search + scan-type filter
        readonly TextBox searchV2210 = new TextBox();
        readonly ComboBox scanFilterV2210 = new ComboBox();
        string searchTextV2210 = "", scanFilterTextV2210 = "All";
        string searchTextSavedV2210 = "", scanFilterSavedV2210 = "All";
        Dictionary<BulkLinkItemV2125, List<string>> conflictsV2210 = new Dictionary<BulkLinkItemV2125, List<string>>();
        public Func<List<SourceConflictGroupV2210>, List<BulkLinkItemV2125>> ConflictResolverForTestV2210;
        int threshold, linkThreshold, unlinkThreshold = 100;
        bool scanning, unlinkMode, syncing, closed, renderQueued;
        BulkLinkItemV2125 selected;
        Action<ModStateChangeV2121> busHook;
        DispatcherTimer busTimer;

        public int AppliedCount { get; private set; }
        public bool Undone { get; private set; }
        public bool UnlinkMode { get { return unlinkMode; } }
        public List<BulkLinkItemV2125> ItemsForTest { get { return items; } }
        public string SummaryForTest { get { return summary.Text; } }
        public List<BulkLinkItemV2125> ShownForTest { get { return Shown(); } }
        // v2.2.10 test hooks
        public void SetShowAllForTestV2210() { filter.SelectedItem = FilterAll; Render(); }
        public void SetViewFilterForTestV2210(string search, string scanFilter) { searchTextV2210 = search ?? ""; scanFilterTextV2210 = scanFilter ?? "All"; Render(); }
        public List<string> OrderLabelsForTestV2210()
        {
            var res = new List<string>();
            foreach (var it in Shown()) res.Add(it.OrderLabelV2210 == null ? "" : it.OrderLabelV2210.Text);
            return res;
        }
        public void SetThresholdForTest(int v) { slider.Value = v; }
        public void SetFilterForTest(string f) { filter.SelectedItem = f; }

        static SolidColorBrush B(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        static readonly SolidColorBrush Fg = B(0xEC, 0xEF, 0xF4), Dim = B(0x9A, 0xA1, 0xB2), Panel = B(0x25, 0x29, 0x33),
            Good = B(0x3D, 0xD6, 0x8C), Warn = B(0xFF, 0xB8, 0x4D), HintFg = B(0x8F, 0xB8, 0xF0);

        public BulkLinkSourcesDialogV2125(MainWindow owner, string category, List<ComponentRow> rows) : this(owner, category, rows, null) { }

        public BulkLinkSourcesDialogV2125(MainWindow owner, string category, List<ComponentRow> rows, string page)
        {
            ownerWin = owner;
            this.category = category;
            this.page = page;
            givenRows = rows ?? new List<ComponentRow>();
            InitEtaV2217();   // v2.2.17
            scopeRows = givenRows;
            threshold = linkThreshold = BulkLinkEngineV2125.Threshold;
            Title = TitleFor(false);
            Width = 1180; Height = 760; MinWidth = 900; MinHeight = 520;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            Background = B(0x14, 0x17, 0x1F); Foreground = Fg;
            UiThemeV1423.ApplyToWindow(this);

            var root = new DockPanel { Margin = new Thickness(16) };
            var head = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            modeBtn = Btn("Unlink All Mode", "uninstall", () => SetUnlinkMode(!unlinkMode));
            modeBtn.Height = 40; modeBtn.FontSize = 15; modeBtn.FontWeight = FontWeights.Bold; modeBtn.Padding = new Thickness(18, 0, 18, 0); modeBtn.MinWidth = 190;
            modeBtn.ToolTip = "Switch between linking new sources and removing existing links.";
            DockPanel.SetDock(modeBtn, Dock.Right);
            top.Children.Add(modeBtn);
            top.Children.Add(heading);
            head.Children.Add(top);
            intro.Foreground = Dim; intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 0, 0, 8);
            head.Children.Add(intro);

            var scans = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            quickAll = Btn("Quick Scan All", "update", () => StartScan(BulkLinkEngineV2125.Quick));
            quickAll.ToolTip = "Fast scan of every mod in this list: a few name variants plus fighter / category hints.";
            deepAll = Btn("Deep Scan All", "update", () => StartScan(BulkLinkEngineV2125.Deep));
            deepAll.ToolTip = "Thorough scan of every mod in this list: more name variants, info.toml, readme, slots, version and candidate pages.";
            deepSelV228 = Btn("Deep Scan Selected (0)", "update", () => DeepScanSelectedV228());
            deepSelV228.ToolTip = "Deep Scan only the checked mods. Deep Scan runs only when you ask for it.";
            deepSelV228.Height = 30; deepSelV228.Margin = new Thickness(0, 0, 8, 0); deepSelV228.Padding = new Thickness(14, 0, 14, 0);
            scans.Children.Add(deepSelV228);
            var rescanAllV226 = Btn("Rescan all (ignore cache)", "update", () => StartScanV228(BulkLinkEngineV2125.Deep, null, true));
            rescanAllV226.ToolTip = "Deep Scan every mod again, ignoring saved scan results.";
            rescanAllV226.Height = 30; rescanAllV226.Margin = new Thickness(0, 0, 8, 0); rescanAllV226.Padding = new Thickness(14, 0, 14, 0);
            scans.Children.Add(rescanAllV226);
            foreach (var b in new[] { quickAll, deepAll }) { b.Height = 30; b.Margin = new Thickness(0, 0, 8, 0); b.Padding = new Thickness(14, 0, 14, 0); scans.Children.Add(b); }
            thresholdLabel.VerticalAlignment = VerticalAlignment.Center; thresholdLabel.Margin = new Thickness(10, 0, 8, 0); thresholdLabel.MinWidth = 190;
            scans.Children.Add(thresholdLabel);
            slider.Minimum = BulkLinkEngineV2125.MinThreshold; slider.Maximum = BulkLinkEngineV2125.MaxThreshold; slider.Value = threshold;
            slider.TickFrequency = 1; slider.IsSnapToTickEnabled = true; slider.Width = 220; slider.VerticalAlignment = VerticalAlignment.Center;
            slider.ValueChanged += (s, e) => OnThresholdChanged();
            scans.Children.Add(BuildThresholdSliderWithRecommendedV2214());   // v2.2.14: slider + "Recommended (85%)" marker
            InitWifiLimitV2212(head, scans);   // v2.2.12
            head.Children.Add(scans);

            var controls = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            controls.Children.Add(new TextBlock { Text = "Show:", Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            filter.Width = 170; filter.VerticalAlignment = VerticalAlignment.Center;
            filter.SelectionChanged += (s, e) => { if (syncing) return; foreach (var it in items) it.Pinned = false; Render(); };
            controls.Children.Add(filter);
            sortConf.Content = "Sort by confidence"; sortConf.Foreground = Fg; sortConf.VerticalAlignment = VerticalAlignment.Center; sortConf.Margin = new Thickness(14, 0, 4, 0);
            sortConf.Checked += (s, e) => Render(); sortConf.Unchecked += (s, e) => Render();
            controls.Children.Add(sortConf);
            // v2.2.10: live search and Deep/Quick scanned filter (view only; checks are kept).
            controls.Children.Add(new TextBlock { Text = "Search:", Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 6, 0) });
            searchV2210.Width = 200; searchV2210.VerticalAlignment = VerticalAlignment.Center;
            searchV2210.ToolTip = "Filter by installed mod name, folder name, matched source title or author.";
            searchV2210.TextChanged += (s, e) => { searchTextV2210 = (searchV2210.Text ?? "").Trim(); Render(); };
            controls.Children.Add(searchV2210);
            scanFilterV2210.Width = 190; scanFilterV2210.Margin = new Thickness(8, 0, 8, 0); scanFilterV2210.VerticalAlignment = VerticalAlignment.Center;
            foreach (var f in new[] { "All", "Show only Deep Scanned", "Show only Quick Scanned" }) scanFilterV2210.Items.Add(f);
            scanFilterV2210.SelectedIndex = 0;
            scanFilterV2210.SelectionChanged += (s, e) => { scanFilterTextV2210 = scanFilterV2210.SelectedItem as string ?? "All"; Render(); };
            controls.Children.Add(scanFilterV2210);
            controls.Children.Add(Btn("Check shown", "default", () => SetShownChecks(true)));
            controls.Children.Add(Btn("Uncheck shown", "default", () => SetShownChecks(false)));
            head.Children.Add(controls);

            status.Foreground = Dim; status.Margin = new Thickness(0, 0, 0, 4); status.TextWrapping = TextWrapping.Wrap;
            head.Children.Add(status);
            bar.Height = 6; bar.Minimum = 0; bar.Maximum = Math.Max(1, scopeRows.Count);
            bar.Foreground = B(0x4C, 0x8D, 0xFF); bar.Background = Panel; bar.BorderThickness = new Thickness(0); bar.Margin = new Thickness(0, 0, 0, 6);
            head.Children.Add(bar);
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            undo = Btn(ProfilesLabel, "revert", OpenProfiles);
            undo.ToolTip = "Switch to one of the last 10 saved link profiles, or back to the original links.";
            apply = Btn("Apply", "link", DoApply);
            apply.IsEnabled = false;
            cancel = Btn("Cancel", "default", () => { if (scanning) { cts.Cancel(); status.Text = "Cancelling…"; } else Close(); });
            foreach (var b in new[] { undo, apply, cancel }) { b.MinWidth = 100; b.Height = 32; b.Padding = new Thickness(14, 0, 14, 0); buttons.Children.Add(b); }
            DockPanel.SetDock(buttons, Dock.Right);
            foot.Children.Add(buttons);
            summary.VerticalAlignment = VerticalAlignment.Center; summary.FontWeight = FontWeights.SemiBold; summary.TextTrimming = TextTrimming.CharacterEllipsis;
            foot.Children.Add(summary);
            DockPanel.SetDock(foot, Dock.Bottom);
            root.Children.Add(foot);

            empty.Foreground = Dim; empty.Margin = new Thickness(12); empty.TextWrapping = TextWrapping.Wrap;
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Background = B(0x0F, 0x11, 0x17) };
            root.Children.Add(new Border { BorderBrush = Panel, BorderThickness = new Thickness(1), Child = scroll });
            Content = root;
            ApplyModeChrome();
            Activated += (s, e) => { try { if (!closed) SyncWithMain(); } catch { } };   // v2.2.29: pick up manual links saved in the individual link menu
            Closing += (s, e) => { closed = true; try { cts.Cancel(); life.Cancel(); } catch { } if (busHook != null) ModStateBusV2121.Unsubscribe(busHook); if (busTimer != null) busTimer.Stop(); };
            Loaded += (s, e) =>
            {
                try { LinkProfilesV2200.EnsureBaseline(); } catch { }
                HookBus();
                if (PreloadedV226 != null) LoadPreloadedV226(); else StartScan(BulkLinkEngineV2125.Auto);
            };
        }

        // v2.2.6: results from a background Deep Scan, shown without rescanning.
        public Dictionary<ComponentRow, List<BulkCandV2200>> PreloadedV226;
        public bool PreloadUsedV226;
        void LoadPreloadedV226()
        {
            PreloadUsedV226 = true;
            foreach (var r in scopeRows)
            {
                List<BulkCandV2200> list;
                if (!PreloadedV226.TryGetValue(r, out list) || list == null) continue;
                var it = new BulkLinkItemV2125 { Row = r, IsGameBanana = CategoryBulkLinkV1420.UsesGameBanana(r) };
                BulkLinkEngineV2125.FillNames(it, r);
                it.Candidates = list;
                it.WifiLimitV2212 = WifiLimitV2212.Of(list);
                it.WifiLimitKnownV2212 = it.WifiLimitV2212 != null;
                if (list.Count > 0) BulkLinkEngineV2125.ChooseTopV2218(it, list);
                Accept(it, false);
            }
            status.Text = "Showing the background Deep Scan results. Nothing was rescanned.";
            Render();
        }

        string TitleFor(bool unlink)
        {
            string scope = category ?? (page ?? "All Mods");
            if (unlink) return "Unlink Sources – " + scope;
            return category == null && page == null ? "Link Sources for All Mods" : "Link Sources — " + scope;
        }


        // v2.2.18 (Eric): warn when a related part (for example an effects folder) is assigned a different source than its main mod.
        void AddRelatedPartWarningV2218(Panel outer, BulkLinkItemV2125 it)
        {
            if (unlinkMode || it == null || it.Row == null) return;
            BulkLinkItemV2125 main = RelatedFilesV2218.FindMain(it, items);
            if (main == null || !main.HasMatch) return;
            string a = SourceConflictsV2210.KeyOf(it), b = SourceConflictsV2210.KeyOf(main);
            if (b.Length == 0 || a == b) return;
            var box = new StackPanel { Margin = new Thickness(0, 4, 0, 0), Tag = "BulkRelatedPartV2218" };
            var w = Line("⚠ Related to " + main.ModName + ", but linked to a different source (" + (it.HasMatch ? it.Title : "none") + ").", 11.5, Warn, true);
            w.TextWrapping = TextWrapping.Wrap;
            box.Children.Add(w);
            var target = main;
            var btn = Btn("Link this part to " + main.ModName + "'s source", "details", () =>
            {
                var c = target.Candidates.FirstOrDefault(x => x.Gb != null && target.Gb != null && x.Gb.ModId == target.Gb.ModId);
                if (c == null) c = new BulkCandV2200 { Save = target.Save, Gb = target.Gb, Title = target.Title, Author = target.Author, Url = target.Url, Confidence = target.Confidence, MatchType = target.MatchType, Hints = target.Hints };
                BulkLinkEngineV2125.Choose(it, c);
                it.Pinned = true; it.Checked = true;
                cards.Remove(it); Render();
            });
            btn.Tag = "BulkLinkPartV2218";
            box.Children.Add(btn);
            outer.Children.Add(box);
        }

        internal static Button Btn(string text, string kind, Action act)
        {
            var b = new Button { Content = text, Height = 24, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(9, 0, 9, 0), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            MainListButtonStyleV2118.Apply(b, kind);
            b.Click += (s, e) => act();
            return b;
        }

        void ApplyModeChrome()
        {
            Title = TitleFor(unlinkMode);
            heading.Text = Title + "  ·  " + scopeRows.Count + (unlinkMode ? " linked mod" : " unlinked mod") + (scopeRows.Count == 1 ? "" : "s");
            intro.Text = unlinkMode
                ? "Current links are re-scored against each mod. Links at or below the threshold are shown and checked (100% shows every link). Apply removes the checked links from this PC only."
                : "Every mod shown is checked. Lower the threshold or change the filter to see more. Review before applying; links are saved on this PC only.";
            modeBtn.Content = unlinkMode ? "Back to Link Mode" : "Unlink All Mode";
            MainListButtonStyleV2118.Apply(modeBtn, unlinkMode ? "link" : "uninstall");
            modeBtn.FontWeight = FontWeights.Bold;
            MainListButtonStyleV2118.Apply(apply, unlinkMode ? "uninstall" : "link");
            slider.ToolTip = unlinkMode ? "Shows links whose match confidence is at or below this value. 100% shows every link."
                : "Shows matches at or above this confidence. Remembered for both the all-mods and category dialogs.";
            syncing = true;
            try
            {
                slider.Value = threshold;
                filter.Items.Clear();
                foreach (var f in unlinkMode ? new[] { FilterAtOrBelow, FilterAbove, FilterAll } : new[] { FilterAbove, FilterBelow, FilterNone, FilterAll }) filter.Items.Add(f);
                filter.SelectedIndex = 0;
            }
            finally { syncing = false; }
            UpdateThresholdLabel();
        }

        void UpdateThresholdLabel() { thresholdLabel.Text = (unlinkMode ? "Show links at or below: " : "Confidence threshold: ") + threshold + "%"; }

        void OnThresholdChanged()
        {
            if (syncing) return;
            int v = (int)Math.Round(slider.Value);
            if (v == threshold) return;
            threshold = v;
            if (unlinkMode) unlinkThreshold = v; else { linkThreshold = v; BulkLinkEngineV2125.Threshold = v; }
            UpdateThresholdLabel();
            foreach (var it in items) it.Pinned = false;
            Render();
        }

        List<ComponentRow> CurrentScope()
        {
            if (ownerWin == null) return givenRows.Where(r => unlinkMode ? BulkLinkEngineV2125.IsUserLinked(r) : CategoryBulkLinkV1420.IsUnlinked(r)).ToList();
            var all = ownerWin.BulkRowsV2200(category, page);
            return unlinkMode ? all.Where(BulkLinkEngineV2125.IsUserLinked).ToList() : BulkLinkEngineV2125.Scope(all, null);
        }

        public void SetUnlinkMode(bool on)
        {
            if (on == unlinkMode) return;
            unlinkMode = on;
            threshold = on ? unlinkThreshold : linkThreshold;
            ResetList();
        }

        void ResetList()
        {
            SourceLinkSnapshotV189.Invalidate();
            dropped.Clear(); items.Clear(); cards.Clear(); ownThumbs.Clear(); candThumbs.Clear(); selected = null;
            scopeRows = CurrentScope();
            ApplyModeChrome();
            Render();
            StartScan(BulkLinkEngineV2125.Auto);
        }

        // ---------------- scanning ----------------
        void OnUi(Action a)
        {
            if (Dispatcher.CheckAccess()) { if (!closed) a(); return; }
            try { Dispatcher.BeginInvoke(new Action(() => { if (!closed) a(); })); } catch { }
        }

        static void Run(Action a)
        {
            if (Program.SelfTestRunV1422) { a(); return; }
            var t = new Thread(() => a()); t.IsBackground = true; t.Start();
        }

        BulkLinkItemV2125 ScanOne(ComponentRow r, string mode, bool unlink, CancellationToken ct)
        {
            try { return unlink ? BulkLinkEngineV2125.LinkedItem(r, mode, ct) : BulkLinkEngineV2125.ScanItem(r, mode, ct); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { return new BulkLinkItemV2125 { Row = r, ModName = r.Component ?? "", Category = r.Section ?? "", Note = "Scan failed: " + ex.Message }; }
        }

        public void StartScan(string mode) { StartScanV228(mode, null); }

        // v2.2.8: Deep Scan only the checked mods.
        public void DeepScanSelectedV228()
        {
            var rows = items.Where(i => i.Checked && i.Row != null).Select(i => i.Row).Distinct().ToList();
            if (rows.Count == 0) { status.Text = "Check the mods you want to Deep Scan first."; return; }
            StartScanV228(BulkLinkEngineV2125.Deep, rows);
        }

        void StartScanV228(string mode, List<ComponentRow> only, bool ignoreCache = false)
        {
            if (ScanResultCacheV226.BackgroundRefreshV226 == null)
                ScanResultCacheV226.BackgroundRefreshV226 = (r226, m226) =>
                {
                    ScanResultCacheV226.QueueRefreshV2217(r226, m226);   // v2.2.17: serialized refresh with a background ETA
                };

            try { cts.Cancel(); } catch { }
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            int gen = ++generation;
            bool unlink = unlinkMode;
            var rows = only ?? scopeRows.ToList();
            foreach (var it in items) it.Busy = false;
            bool deepBatchV2210 = mode == BulkLinkEngineV2125.Deep;
            if (deepBatchV2210)
                foreach (var it in items) if (it.Row != null && rows.Contains(it.Row)) SetDeepStateV2210(it, "queued");
            scanning = true; cancel.Content = "Cancel";
            batchEtaV2217 = new ScanEtaV2217(deepBatchV2210 ? "deepbatch" : "quickbatch", null, deepBatchV2210 ? DeepFileMatchV2211.MaxScanSeconds : 0, true);   // v2.2.17
            batchEtaV2217.SetMods(0, rows.Count);
            PageLoadBarV221.Begin(this, rows.Count);   // v2.2.1: determinate, mods scanned out of total
            bar.Maximum = Math.Max(1, rows.Count); bar.Value = 0; bar.Visibility = Visibility.Visible;
            string label = mode == BulkLinkEngineV2125.Auto ? (unlink ? "Checking links" : "Scanning") : mode;
            status.Text = label + " 0 / " + rows.Count + "…";
            int done = 0;
            Action<ComponentRow, BulkLinkItemV2125> deliver = (r, it) => OnUi(() =>
            {
                if (gen != generation) return;
                done++;
                bar.Value = done;
                if (batchEtaV2217 != null) { batchEtaV2217.ModFinished(); batchEtaV2217.SetMods(done, rows.Count); batchEtaV2217.Observe(done, rows.Count, null); }   // v2.2.17
                PageLoadBarV221.Report(this, done, rows.Count);
                status.Text = label + " " + done + " / " + rows.Count + "  ·  " + (r.Component ?? "") + EtaSuffixV2217(batchEtaV2217);
                Accept(it, false);
                QueueRender();
            });
            Action finish = () => OnUi(() =>
            {
                if (gen != generation) return;
                PageLoadBarV221.End(this);   // v2.2.1
                if (batchEtaV2217 != null) { batchEtaV2217.Finish(); batchEtaV2217 = null; }   // v2.2.17
                scanning = false;
                bar.Visibility = Visibility.Collapsed;
                status.Text = ct.IsCancellationRequested ? "Scan cancelled — " + done + " of " + rows.Count + " mod(s) scanned." : (unlink ? "Links checked." : "Scan complete.");
                cancel.Content = "Close";
                if (deepBatchV2210)
                    foreach (var it in items)
                        if (it.DeepStateV2210 == "queued" || it.DeepStateV2210 == "running")
                            SetDeepStateV2210(it, ct.IsCancellationRequested ? "cancelled" : (it.Note.StartsWith("Scan failed") ? "failed" : "done"));
                ScanResultCacheV226.IgnoreCacheV226 = false;   // v2.2.6
                Render();
                if (deepBatchV2210 && !ct.IsCancellationRequested) OfferBatchExtraChecksV2218();
            });
            if (Program.SelfTestRunV1422)
            {
                foreach (var r in rows) deliver(r, ScanOne(r, mode, unlink, ct));
                finish();
                return;
            }
            if (deepBatchV2210) ExtraCheckConsentV2218.TakeBatch();
            Run(() =>
            {
                bool prevBatchV2218 = ExtraCheckConsentV2218.BatchMode;
                if (deepBatchV2210) ExtraCheckConsentV2218.BatchMode = true;
                try {
                int next = -1;
                var workers = new List<Thread>();
                for (int w = 0; w < Math.Min(2, Math.Max(1, rows.Count)); w++)
                {
                    var th = new Thread(() =>
                    {
                        while (!ct.IsCancellationRequested)
                        {
                            int i = Interlocked.Increment(ref next);
                            if (i >= rows.Count) return;
                            bool prevBypass = ScanResultCacheV226.BypassThreadV226;
                            if (ignoreCache) ScanResultCacheV226.BypassThreadV226 = true;
                            try
                            {
                                if (deepBatchV2210) DeepBeginV2210(rows[i], gen);
                                deliver(rows[i], ScanOne(rows[i], mode, unlink, ct));
                            }
                            catch (OperationCanceledException) { return; }
                            finally { ScanResultCacheV226.BypassThreadV226 = prevBypass; }
                        }
                    });
                    th.IsBackground = true; workers.Add(th); th.Start();
                }
                foreach (var th in workers) th.Join();
                }
                finally { ExtraCheckConsentV2218.BatchMode = prevBatchV2218; }
                if (deepBatchV2210 && !ct.IsCancellationRequested)
                {
                    // v2.2.21: rescan mods whose Deep Scan was weakened by GameBanana rate limiting.
                    try
                    {
                        var affected = rows.Where(r => r != null && RateLimitRetryV2221.Affected(r, RateLimitRetryV2221.CachedDeep(r))).ToList();
                        if (affected.Count > 0)
                        {
                            RateLimitRetryV2221.RetryAffected(affected, ct, t => OnUi(() => { if (gen == generation) status.Text = t; }));
                            bool prevBypassR = ScanResultCacheV226.BypassThreadV226;
                            ScanResultCacheV226.BypassThreadV226 = false;
                            try { foreach (var r in affected) { var fresh = ScanOne(r, BulkLinkEngineV2125.Deep, unlink, ct); OnUi(() => { if (gen == generation) { Accept(fresh, false); QueueRender(); } }); } }
                            finally { ScanResultCacheV226.BypassThreadV226 = prevBypassR; }
                        }
                    }
                    catch { }
                }
                finish();
            });
        }


        // v2.2.18: single-mod Deep Scan asks inline when a worthwhile check was skipped for budget or size.
        void OfferSingleExtraCheckV2218(BulkLinkItemV2125 it)
        {
            try
            {
                if (it == null || it.Row == null) return;
                string folder = it.Row.ModFolder ?? it.Row.Component ?? "";
                var pending = ExtraCheckConsentV2218.TakeLast(folder);
                if (pending.Count == 0) return;
                foreach (var p in pending) p.Row = it.Row;
                if (!ExtraCheckConsentV2218.Ask(this, pending, false)) return;
                var row = it.Row;
                Run(() =>
                {
                    ExtraCheckConsentV2218.AllowExtraNow = true;
                    BulkLinkItemV2125 again;
                    ScanResultCacheV226.IgnoreCacheV226 = true;
                    try { again = ScanOne(row, BulkLinkEngineV2125.Deep, unlinkMode, life.Token); }
                    finally { ExtraCheckConsentV2218.AllowExtraNow = false; ScanResultCacheV226.IgnoreCacheV226 = false; }
                    OnUi(() => { Accept(again, true); Render(); });
                });
            }
            catch { }
        }

        // v2.2.18: Deep Scan All asks once at the end, then rechecks only the collected mods.
        void OfferBatchExtraChecksV2218()
        {
            try
            {
                var pending = ExtraCheckConsentV2218.TakeBatch();
                if (pending.Count == 0) return;
                if (!ExtraCheckConsentV2218.Ask(this, pending, true)) return;
                var rows = items.Where(x => x.Row != null && pending.Any(p => string.Equals(p.Folder, x.Row.ModFolder ?? x.Row.Component ?? "", StringComparison.OrdinalIgnoreCase))).Select(x => x.Row).ToList();
                if (rows.Count == 0) return;
                bool unlink = unlinkMode;
                Run(() =>
                {
                    ExtraCheckConsentV2218.AllowExtraNow = true;
                    try
                    {
                        ScanResultCacheV226.BypassThreadV226 = true;
                        int idx = 0;
                        foreach (var r in rows)
                        {
                            idx++;
                            int cur = idx;
                            OnUi(() => { status.Text = "Extra check " + cur + " / " + rows.Count + "  ·  " + (r.Component ?? ""); });
                            var again = ScanOne(r, BulkLinkEngineV2125.Deep, unlink, life.Token);
                            OnUi(() => { Accept(again, true); Render(); });
                        }
                        OnUi(() => { status.Text = "Scan complete."; });
                    }
                    finally { ExtraCheckConsentV2218.AllowExtraNow = false; ScanResultCacheV226.BypassThreadV226 = false; }
                });
            }
            catch { }
        }

        void Accept(BulkLinkItemV2125 fresh, bool manual)
        {
            if (dropped.Contains(fresh.Row)) return;
            var it = items.FirstOrDefault(x => x.Row == fresh.Row);
            if (it == null) { items.Add(fresh); return; }
            it.Busy = false;
            if (!fresh.Note.StartsWith("Scan failed") && (fresh.WifiLimitKnownV2212 || fresh.WifiLimitV2212 != null))
            {
                it.WifiLimitV2212 = fresh.WifiLimitV2212;
                it.WifiLimitKnownV2212 = true;
            }
            if (it.DeepStateV2210 == "running" || it.DeepStateV2210 == "queued")
                it.DeepStateV2210 = fresh.Note.StartsWith("Scan failed") ? "failed" : "done";
            bool had = it.HasMatch;
            if (fresh.HasMatch)
            {
                var keep = it.Candidates;
                BulkLinkEngineV2125.Choose(it, new BulkCandV2200 { Save = fresh.Save, Gb = fresh.Gb, Title = fresh.Title, Author = fresh.Author, Url = fresh.Url, Confidence = fresh.Confidence, MatchType = fresh.MatchType, Hints = fresh.Hints });
                it.Candidates = manual ? MergeCands(fresh.Candidates, keep) : fresh.Candidates;
                if (!manual) { it.QuickPage = 1; it.DeepPage = 1; it.MoreShown = 5; }
                if (!had && it.WasShown) it.Checked = true;
            }
            else if (!had) it.Note = fresh.Note;
            else if (!manual && fresh.Note == BulkLinkEngineV2125.NoReliableMatchNoteV2218 && !it.Pinned)
            {
                // v2.2.18: Deep Scan found nothing reliable, so drop the earlier weak pick but keep the candidates viewable.
                it.Save = null; it.Gb = null; it.Title = ""; it.Confidence = 0; it.Checked = false;
                it.Candidates = fresh.Candidates; it.Note = fresh.Note;
            }
            else if (!manual && !fresh.HasMatch && had && !it.Pinned && Regex.IsMatch(it.Hints ?? "", @"fighter:[^·]*✗", RegexOptions.IgnoreCase))
            {
                // v2.2.31: Deep Scan did not confirm the earlier Quick Scan pick, and that pick has a fighter mismatch.
                it.Save = null; it.Gb = null; it.Title = ""; it.Confidence = 0; it.Checked = false;
                it.Candidates = fresh.Candidates ?? it.Candidates;
                it.Note = BulkLinkEngineV2125.NoReliableMatchNoteV2218;
            }
            else if (manual) status.Text = it.ModName + ": " + fresh.Note + ". Kept the previous match.";
            if (manual) it.Pinned = true; else it.Pinned = false;
            if (RateLimitRetryV2221.IsBusy(it.Row)) it.Note = RateLimitRetryV2221.WithBusyNote(it.Row, it.Note);   // v2.2.21
            cards.Remove(it);
        }

        static List<BulkCandV2200> MergeCands(List<BulkCandV2200> first, List<BulkCandV2200> rest)
        {
            var res = new List<BulkCandV2200>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in first.Concat(rest)) if (c != null && seen.Add(c.Key ?? "")) res.Add(c);
            return res;
        }

        void DeepBeginV2210(ComponentRow row, int gen)
        {
            var target = items.FirstOrDefault(x => x.Row == row);
            if (target == null) return;
            OnUi(() => { if (gen != generation && gen != -1) return; SetDeepStateV2210(target, "running"); target.ProgStageV2210 = "Starting Deep Scan…"; Render(); });
            var prog = ScanProgressV2210.Current;
            ScanProgressV2210.Current = (d, t, m) =>
            {
                if (prog != null) prog(d, t, m);
                OnUi(() =>
                {
                    if (target.DeepStateV2210 != "running") return;
                    target.ProgDoneV2210 = d; target.ProgTotalV2210 = t; target.ProgStageV2210 = m; ObserveItemEtaV2217(target, d, t, m);
                    cards.Remove(target); QueueRender();
                });
            };
        }

        public void RescanItem(BulkLinkItemV2125 it, string mode)
        {
            if (it.Busy) return;
            it.Busy = true; it.Pinned = true;
            bool deepV2210 = mode == BulkLinkEngineV2125.Deep;
            if (deepV2210) SetDeepStateV2210(it, "running");
            cards.Remove(it); Render();

            int gen = generation; bool unlink = unlinkMode; var ct = life.Token;
            Run(() =>
            {
                BulkLinkItemV2125 fresh;
                if (deepV2210)
                {
                    var tt = it;
                    ScanProgressV2210.Current = (d, t, m) => OnUi(() =>
                    {
                        if (tt.DeepStateV2210 != "running") return;
                        tt.ProgDoneV2210 = d; tt.ProgTotalV2210 = t; tt.ProgStageV2210 = m; ObserveItemEtaV2217(tt, d, t, m);
                        cards.Remove(tt); QueueRender();
                    });
                }
                bool cancelledV2210 = false;
                try { fresh = ScanOne(it.Row, mode, unlink, ct); }
                catch (OperationCanceledException) { cancelledV2210 = true; fresh = null; }
                finally { ScanProgressV2210.Current = null; }
                if (cancelledV2210)
                {
                    OnUi(() => { it.Busy = false; if (deepV2210) SetDeepStateV2210(it, "cancelled"); Render(); });
                    return;
                }
                OnUi(() =>
                {
                    if (gen != generation) { it.Busy = false; if (deepV2210 && it.DeepStateV2210 == "running") SetDeepStateV2210(it, "cancelled"); Render(); return; }
                    status.Text = mode + " finished for " + it.ModName + ".";
                    // v2.2.31: a row Deep Scan is not a manual pick. Let the no-reliable-match rule replace or clear the earlier result.
                    if (deepV2210) it.Pinned = false;   // v2.2.31: row Deep Scan pins the row only while scanning
                    Accept(fresh, deepV2210 ? false : true);
                    if (deepV2210) OfferSingleExtraCheckV2218(it);
                    if (deepV2210 && (it.DeepStateV2210 == "running" || it.DeepStateV2210 == "queued")) SetDeepStateV2210(it, fresh.Note.StartsWith("Scan failed") ? "failed" : "done");
                    Render();
                });
            });
        }

        List<BulkCandV2200> Others(BulkLinkItemV2125 it)
        {
            string cur = it.Save != null ? it.Save.LinkTarget : "";
            return it.Candidates.Where(c => !string.Equals(c.Key, cur, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        public void LoadMore(BulkLinkItemV2125 it)
        {
            PageLoadBarV221.Pulse(this);   // v2.2.1
            if (!it.Expanded) { it.Expanded = true; it.MoreShown = 5; }
            else it.MoreShown += 5;
            cards.Remove(it);
            if (Others(it).Count <= it.MoreShown - 5) { FetchPage(it, BulkLinkEngineV2125.Quick); return; }
            Render();
        }

        public void FetchPage(BulkLinkItemV2125 it, string mode)
        {
            if (it.Busy) return;
            it.Busy = true; it.Expanded = true; it.Pinned = true; cards.Remove(it); Render();
            PageLoadBarV221.Begin(this, 0);   // v2.2.1
            int pg = mode == BulkLinkEngineV2125.Deep ? it.DeepPage + 1 : it.QuickPage + 1;
            int gen = generation; var ct = life.Token;
            Run(() =>
            {
                List<BulkCandV2200> more = null; string err = null;
                try { more = BulkLinkEngineV2125.Candidates(it.Row, mode, pg, ct); }
                catch (OperationCanceledException) { OnUi(() => PageLoadBarV221.End(this)); return; }
                catch (Exception ex) { err = ex.Message; }
                OnUi(() =>
                {
                    PageLoadBarV221.End(this);   // v2.2.1
                    if (gen != generation) return;
                    it.Busy = false;
                    if (err != null) status.Text = "Could not load more candidates: " + err;
                    else
                    {
                        if (mode == BulkLinkEngineV2125.Deep) it.DeepPage = pg; else it.QuickPage = pg;
                        int before = Others(it).Count;
                        it.Candidates = MergeCands(it.Candidates, more);
                        if (!it.HasMatch && it.Candidates.Count > 0) { BulkLinkEngineV2125.Choose(it, it.Candidates[0]); it.Checked = true; }
                        int added = Others(it).Count - before;
                        it.MoreShown = Math.Max(it.MoreShown, before + 5);
                        status.Text = added > 0 ? added + " more candidate(s) for " + it.ModName + "." : "No further candidates on that page for " + it.ModName + ".";
                    }
                    cards.Remove(it); Render();
                });
            });
        }

        public void SelectCandidate(BulkLinkItemV2125 it, BulkCandV2200 c)
        {
            BulkLinkEngineV2125.Choose(it, c);
            it.Pinned = true; it.Checked = true;
            cards.Remove(it); Render();
        }

        // ---------------- list ----------------
        bool ViewFilterActiveV2210 { get { return searchTextV2210.Length > 0 || (scanFilterTextV2210 != "All" && scanFilterTextV2210.Length > 0); } }

        static bool ContainsV2210(string hay, string needle)
        {
            return !string.IsNullOrEmpty(hay) && hay.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        bool PassesViewFilterV2210(BulkLinkItemV2125 it)
        {
            if (scanFilterTextV2210 == "Show only Deep Scanned" && !it.DeepDoneV2210) return false;
            if (scanFilterTextV2210 == "Show only Quick Scanned" && !it.QuickOnlyV2210) return false;
            if (searchTextV2210.Length == 0) return true;
            string q = searchTextV2210;
            string folder = "";
            try { folder = it.Row != null ? (GbLinkHelper.FolderOf(it.Row) ?? "") : ""; } catch { }
            string mf = it.Row != null ? (it.Row.ModFolder ?? "") : "";
            return ContainsV2210(it.ModName, q) || ContainsV2210(folder, q) || ContainsV2210(mf, q)
                || (it.HasMatch && (ContainsV2210(it.Title, q) || ContainsV2210(it.Author, q)));
        }

        List<BulkLinkItemV2125> Shown()
        {
            string f = filter.SelectedItem as string ?? FilterAll;
            IEnumerable<BulkLinkItemV2125> l = items.OrderBy(i => scopeRows.IndexOf(i.Row));
            if (f == FilterAbove) l = l.Where(i => i.Pinned || (i.HasMatch && (unlinkMode ? i.Confidence > threshold : i.Confidence >= threshold)));
            else if (f == FilterAtOrBelow) l = l.Where(i => i.Pinned || (i.HasMatch && i.Confidence <= threshold));
            else if (f == FilterBelow) l = l.Where(i => i.Pinned || (i.HasMatch && i.Confidence < threshold));
            else if (f == FilterNone) l = l.Where(i => i.Pinned || !i.HasMatch);
            if (sortConf.IsChecked == true) l = unlinkMode ? l.OrderBy(i => i.Confidence) : l.OrderByDescending(i => i.HasMatch).ThenByDescending(i => i.Confidence);
            if (ViewFilterActiveV2210) l = l.Where(PassesViewFilterV2210);   // v2.2.10
            return l.ToList();
        }

        void SetShownChecks(bool on)
        {
            foreach (var it in Shown()) { it.Checked = on && it.HasMatch; cards.Remove(it); }
            Render();
        }

        void QueueRender()
        {
            if (Program.SelfTestRunV1422 || renderQueued) return;
            renderQueued = true;
            var t = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(350) };
            t.Tick += (s, e) => { t.Stop(); renderQueued = false; if (!closed) Render(); };
            t.Start();
        }

        void Render()
        {
            var shown = Shown();
            // v2.2.10: search / scan-type filters only change the view, never which mods are checked.
            if (ViewFilterActiveV2210)
            {
                
                searchTextSavedV2210 = searchTextV2210; scanFilterSavedV2210 = scanFilterTextV2210;
                searchTextV2210 = ""; scanFilterTextV2210 = "All";
                var baseShown = Shown();
                searchTextV2210 = searchTextSavedV2210; scanFilterTextV2210 = scanFilterSavedV2210;
                BulkLinkEngineV2125.SyncChecks(items, baseShown);
            }
            else BulkLinkEngineV2125.SyncChecks(items, shown);
            SourceConflictsV2210.PartsV2218 = new Dictionary<BulkLinkItemV2125, List<string>>();   // v2.2.18
            conflictsV2210 = unlinkMode ? new Dictionary<BulkLinkItemV2125, List<string>>() : SourceConflictsV2210.PanelConflicts(items);
            int ordV2210 = 0;
            var want = new List<UIElement>();
            foreach (var it in shown)
            {
                Border c;
                ordV2210++;
                if (!cards.TryGetValue(it, out c)) { c = RowUi(it); cards[it] = c; }
                if (it.OrderLabelV2210 != null) it.OrderLabelV2210.Text = "#" + ordV2210 + " of " + shown.Count;
                var cb = c.DataContext as CheckBox;
                if (cb != null && (cb.IsChecked == true) != it.Checked) cb.IsChecked = it.Checked;
                want.Add(c);
            }
            if (want.Count == 0)
            {
                empty.Text = scanning ? "Looking for matches…" : items.Count == 0 ? (unlinkMode ? "No linked mods here." : "No unlinked mods here.")
                    : "Nothing matches this filter. Move the threshold slider or set Show to \"All\".";
                want.Add(empty);
            }
            // Only touch what changed, so hover and scroll position survive.
            for (int i = 0; i < want.Count; i++)
            {
                if (i < list.Children.Count && ReferenceEquals(list.Children[i], want[i])) continue;
                list.Children.Remove(want[i]);
                list.Children.Insert(i, want[i]);
            }
            while (list.Children.Count > want.Count) list.Children.RemoveAt(list.Children.Count - 1);
            UpdateFooter();
        }

        void UpdateFooter()
        {
            UpdateWifiLimitV2212();
            int n = items.Count(i => i.Checked && i.HasMatch);
            if (deepSelV228 != null) deepSelV228.Content = "Deep Scan Selected (" + items.Count(i => i.Checked) + ")";
            summary.Text = unlinkMode
                ? items.Count + " linked · " + items.Count(i => i.HasMatch && i.Confidence <= threshold) + " at or below " + threshold + "% · " + n + " selected"
                : BulkLinkEngineV2125.Summary(items, threshold);
            if (!unlinkMode)
            {
                int groups = SourceConflictsV2210.GroupCount(items);
                if (groups > 0) summary.Text += " · ⚠ " + groups + " duplicate-source conflict" + (groups == 1 ? "" : "s");
            }
            if (ViewFilterActiveV2210)
            {
                var shownNow = Shown();
                var vis = new HashSet<BulkLinkItemV2125>(shownNow);
                int hiddenChecked = items.Count(i => i.Checked && !vis.Contains(i));
                summary.Text = "Showing " + shownNow.Count + " of " + items.Count + " · " + summary.Text;
                if (hiddenChecked > 0) summary.Text += " · " + hiddenChecked + " checked mod" + (hiddenChecked == 1 ? " is" : "s are") + " hidden by the filter (still selected)";
            }
            apply.IsEnabled = n > 0;
            apply.Content = (unlinkMode ? "Unlink (" : "Apply (") + n + ")";
        }

        bool IsSmash(ComponentRow r) { return ownerWin != null ? ownerWin.IsSmashRowV2200(r) : r != null && r.IsCosmeticMod; }

        static T Detach<T>(T e) where T : FrameworkElement
        {
            var p = e.Parent as Panel;
            if (p != null) p.Children.Remove(e);
            return e;
        }

        static Border PlainThumb(bool smash, double size)
        {
            var g = new Grid();
            g.Children.Add(ModThumbnailsV161.PlaceholderV1785(smash));
            return new Border { Width = size, Height = size, MinHeight = size, CornerRadius = new CornerRadius(6), Background = Panel, BorderBrush = MainWindow.GalleryCardBorderV17119,
                BorderThickness = new Thickness(1), Child = g, Tag = "BulkThumbV2200:fallback", VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
        }

        FrameworkElement OwnThumb(BulkLinkItemV2125 it)
        {
            Border b;
            if (ownThumbs.TryGetValue(it.Row, out b)) return Detach(b);
            bool smash = IsSmash(it.Row);
            try { b = ownerWin != null ? ownerWin.BulkOwnThumbV2200(this, it.Row, smash, unlinkMode) : null; } catch { b = null; }
            if (b == null) b = PlainThumb(smash, 72);
            b.Margin = new Thickness(0); b.VerticalAlignment = VerticalAlignment.Center;
            ownThumbs[it.Row] = b;
            return b;
        }

        FrameworkElement CandThumb(BulkLinkItemV2125 it, GbSearchCandidate gb, string url, bool big)
        {
            string key = (big ? "b|" : "s|") + (it.Row != null ? it.Row.GetHashCode() : 0) + "|" + url;
            FrameworkElement e;
            if (candThumbs.TryGetValue(key, out e)) return Detach(e);
            bool smash = IsSmash(it.Row);
            double w = big ? 112 : 64, h = big ? 72 : 40;
            if (gb != null)
            {
                var host = new Grid { Width = w, Height = h, VerticalAlignment = VerticalAlignment.Center };
                host.Children.Add(PlainThumb(smash, Math.Min(w, h)));
                Border box = null;
                try { box = GbThumbnails.MakeThumbnailBox(gb, this) as Border; } catch { }
                if (box != null)
                {
                    box.Width = w; box.Height = h; box.Margin = new Thickness(0); box.Clip = null; box.Background = Brushes.Transparent; box.BorderThickness = new Thickness(0);
                    var img = box.Child as Image;
                    if (img != null)
                    {
                        img.Stretch = Stretch.Uniform;
                        var under = host.Children[0];
                        if (img.Source != null) under.Visibility = Visibility.Hidden;
                        else
                        {
                            var dpd = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Image.SourceProperty, typeof(Image));
                            EventHandler hnd = null;
                            hnd = (s, a) => { if (img.Source != null) { under.Visibility = Visibility.Hidden; dpd.RemoveValueChanged(img, hnd); } };
                            dpd.AddValueChanged(img, hnd);
                            Closed += (s, a) => dpd.RemoveValueChanged(img, hnd);
                        }
                    }
                    host.Children.Add(box);
                }
                e = host;
            }
            else
            {
                var b = PlainThumb(smash, h);
                if (big && !string.IsNullOrEmpty(url) && !Program.SelfTestRunV1422)
                {
                    try { MainWindow.EnsureRemoteThumbV1784(b, url); } catch { }
                    ImageLightbox.AttachExpand(b, () => url, () => "", () => ModThumbnailsV161.ExtractImageSource(b));
                }
                e = b;
            }
            candThumbs[key] = e;
            return e;
        }

        static TextBlock Line(string text, double size, Brush fg, bool bold)
        {
            return new TextBlock { Text = text ?? "", FontSize = size, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = string.IsNullOrEmpty(text) ? null : text };
        }

        Brush ConfBrush(int c) { return unlinkMode ? (c >= 85 ? Good : Warn) : (c >= threshold ? Good : Warn); }

        static void Open(string url) { try { BrowserLinks.Open(url); } catch { } }

        Border RowUi(BulkLinkItemV2125 it)
        {
            var card = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 6), Tag = "BulkLinkCardV2200" };
            Paint(card, it, false);
            card.MouseEnter += (s, e) => Paint(card, it, true);
            card.MouseLeave += (s, e) => Paint(card, it, false);
            card.PreviewMouseLeftButtonDown += (s, e) =>
            {
                var prev = selected; selected = it;
                Border pc; if (prev != null && prev != it && cards.TryGetValue(prev, out pc)) Paint(pc, prev, false);
                Paint(card, it, true);
            };

            var outer = new StackPanel();
            // v2.2.10: list order number, top left.
            it.OrderLabelV2210 = new TextBlock { Text = "#", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Dim, Margin = new Thickness(0, 0, 0, 2), Tag = "BulkOrderV2210" };
            outer.Children.Add(it.OrderLabelV2210);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Action<UIElement, int> put = (u, col) => { Grid.SetColumn(u, col); g.Children.Add(u); };

            var cb = new CheckBox { IsChecked = it.Checked, IsEnabled = true, VerticalAlignment = VerticalAlignment.Center };   // v2.2.8: mods without a match can be checked for Deep Scan Selected
            cb.Checked += (s, e) => { if (!it.Checked) { it.Checked = true; UpdateFooter(); } };
            cb.Unchecked += (s, e) => { if (it.Checked) { it.Checked = false; UpdateFooter(); } };
            card.DataContext = cb;
            put(cb, 0);

            var mod = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var name = Line(it.ModName, 13, Fg, true); name.TextWrapping = TextWrapping.Wrap; name.MaxHeight = 54;
            mod.Children.Add(name);
            mod.Children.Add(Line(it.Category, 11, Dim, false));
            put(mod, 1);

            var pair = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            pair.Children.Add(OwnThumb(it));
            pair.Children.Add(new TextBlock { Text = "→", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0), Tag = "BulkArrowV2200" });
            if (it.HasMatch) pair.Children.Add(CandThumb(it, it.Gb, it.Url, true));
            else pair.Children.Add(new Grid { Width = 112, Height = 72, Children = { PlainThumb(IsSmash(it.Row), 72) } });
            put(pair, 2);

            var cand = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            if (it.HasMatch)
            {
                cand.Children.Add(Line(it.Title, 13, Fg, true));
                if (!unlinkMode && it.IsGameBanana && it.Gb != null && it.Row != null)
                    cand.Children.Add(UploadMatchV2218.CreatePanel(Window.GetWindow(this) ?? (this as Window), GbLinkHelper.FolderOf(it.Row), it.Gb.ModId, it.Gb.Name, true));
                cand.Children.Add(Line(it.Author.Length > 0 ? "by " + it.Author : (it.IsGameBanana ? "GameBanana" : "GitHub"), 11.5, Dim, false));
                var conf = new TextBlock { Margin = new Thickness(0, 3, 0, 0) };
                conf.Inlines.Add(new System.Windows.Documents.Run(it.Confidence + "%") { Foreground = ConfBrush(it.Confidence), FontWeight = FontWeights.Bold, FontSize = 13 });
                conf.Inlines.Add(new System.Windows.Documents.Run("   " + it.MatchType) { Foreground = Dim, FontSize = 11.5 });
                cand.Children.Add(conf);
                if (it.Hints.Length > 0) { var hn = Line(it.Hints, 11, HintFg, false); hn.TextWrapping = TextWrapping.Wrap; hn.MaxHeight = 32; cand.Children.Add(hn); }
            }
            else cand.Children.Add(new TextBlock { Text = it.Note.Length > 0 ? it.Note : "No match", Foreground = Dim, FontStyle = FontStyles.Italic, TextWrapping = TextWrapping.Wrap });
            if (it.Busy && it.DeepStateV2210 != "running") cand.Children.Add(Line("Scanning…", 11.5, Warn, true));
            AddWifiLimitV2212(cand, it);
            AddDeepStatusV2210(outer, cand, it);
            List<string> othersV2210;
            if (conflictsV2210.TryGetValue(it, out othersV2210) && othersV2210.Count > 0)
            {
                var w = Line("⚠ Same source as: " + string.Join(", ", othersV2210.Take(4).ToArray()) + (othersV2210.Count > 4 ? " +" + (othersV2210.Count - 4) + " more" : ""), 11.5, Warn, true);
                w.TextWrapping = TextWrapping.Wrap; w.Tag = "BulkConflictV2210";
                outer.Children.Add(w);
            }
            List<string> partsV2218;
            if (SourceConflictsV2210.PartsV2218.TryGetValue(it, out partsV2218) && partsV2218.Count > 0)
            {
                var pw = Line("Parts of the same mod: " + string.Join(", ", partsV2218.Take(4).ToArray()), 11.5, Dim, false);
                pw.TextWrapping = TextWrapping.Wrap; pw.Tag = "BulkPartsV2218";
                outer.Children.Add(pw);
            }
            AddRelatedPartWarningV2218(outer, it);
            put(cand, 3);

            var acts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Func<Button[], WrapPanel> row = bs =>
            {
                var wp = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 2) };
                foreach (var b in bs) { b.Margin = new Thickness(5, 0, 0, 0); wp.Children.Add(b); }
                acts.Children.Add(wp); return wp;
            };
            var det = Btn("Details", "details", () => OpenDetails(it));
            det.Tag = "BulkDetailsV2200";
            string url = it.Url;
            var open = Btn(it.IsGameBanana ? "Open on GameBanana" : "Open on GitHub", "default", () => Open(url));
            // v2.2.29: every mod row, including rows with no match, can open the individual manual link menu.
            if (!unlinkMode)
            {
                var manual = Btn("Link Source…", "link", () => OpenManualLinkV2229(it));
                manual.Tag = "BulkManualLinkV2229";
                if (it.HasMatch && url.Length > 0) row(new[] { open, det, manual }); else row(new[] { det, manual });
            }
            else if (it.HasMatch && url.Length > 0) row(new[] { open, det }); else row(new[] { det });
            var q = Btn("Quick Scan", "update", () => RescanItem(it, BulkLinkEngineV2125.Quick));
            var d = Btn("Deep Scan", "update", () => RescanItem(it, BulkLinkEngineV2125.Deep));
            q.IsEnabled = d.IsEnabled = !it.Busy;
            row(new[] { q, d });
            if (!unlinkMode)
            {
                if (it.Expanded) row(new[] { Btn("Hide candidates", "default", () => { it.Expanded = false; cards.Remove(it); Render(); }) });
                else row(new[] { Btn("Load more candidates", "default", () => LoadMore(it)) });
            }
            put(acts, 4);
            outer.Children.Add(g);
            if (it.Expanded && !unlinkMode) outer.Children.Add(MoreUi(it));
            card.Child = outer;
            return card;
        }

        // v2.2.10: Deep Scan status badge and per-mod progress bar.
        void AddDeepStatusV2210(StackPanel outer, StackPanel cand, BulkLinkItemV2125 it)
        {
            string st = it.DeepStateV2210;
            if (st.Length == 0 && it.MatchType == "Deep Scan") st = "done";
            if (st.Length == 0) return;
            string text; Brush fg = Dim;
            if (st == "queued") { text = "⏳ Deep Scan queued"; fg = Warn; }
            else if (st == "running") { text = "⟳ Deep Scan in progress…"; fg = Warn; }
            else if (st == "done") { text = "✔ Deep Scan done" + (it.MatchType == "Deep Scan" ? "" : " (kept previous match)"); fg = Good; }
            else if (st == "cancelled") { text = "✖ Deep Scan cancelled"; fg = Warn; }
            else { text = "✖ Deep Scan failed"; fg = Warn; }
            var badge = new Border { Background = Panel, BorderBrush = fg, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Tag = "BulkDeepStateV2210:" + st };
            badge.Child = new TextBlock { Text = text, Foreground = fg, FontWeight = FontWeights.Bold, FontSize = 11.5 };
            cand.Children.Add(badge);
            if (st == "running")
            {
                var pb = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 4, 0, 0), Tag = "BulkDeepProgressV2210" };
                if (it.ProgTotalV2210 > 0) { pb.Value = Math.Max(0, Math.Min(100, 100.0 * it.ProgDoneV2210 / it.ProgTotalV2210)); }
                else pb.IsIndeterminate = true;
                outer.Children.Add(pb);
                outer.Children.Add(Line(it.ProgStageV2210.Length > 0 ? it.ProgStageV2210 : "Starting Deep Scan…", 11, Dim, false));
                AttachItemEtaV2217(pb, it);   // v2.2.17
            }
        }

        void SetDeepStateV2210(BulkLinkItemV2125 it, string st)
        {
            it.DeepStateV2210 = st;
            if (st != "running") { it.ProgDoneV2210 = 0; it.ProgTotalV2210 = 0; it.ProgStageV2210 = ""; if (it.EtaV2217 != null) { if (st == "done") it.EtaV2217.Finish(); it.EtaV2217 = null; } }   // v2.2.17
            cards.Remove(it);
        }

        void Paint(Border c, BulkLinkItemV2125 it, bool hover)
        {
            bool sel = selected == it;
            c.Background = hover ? MainWindow.GalleryCardHoverBgV17119 : sel ? MainWindow.GalleryCardSelectedBgV17127 : MainWindow.GalleryCardBgV17119;
            c.BorderBrush = hover || sel ? MainWindow.RowHoverBorderV1431 : MainWindow.GalleryCardBorderV17119;
        }

        FrameworkElement MoreUi(BulkLinkItemV2125 it)
        {
            var sp = new StackPanel { Margin = new Thickness(28, 8, 0, 0), Tag = "BulkMoreV2200" };
            var others = Others(it);
            foreach (var c in others.Take(it.MoreShown))
            {
                var cc = c;
                var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                var th = CandThumb(it, cc.Gb, cc.Url, false);
                DockPanel.SetDock(th, Dock.Left); dp.Children.Add(th);
                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                right.Children.Add(new TextBlock { Text = cc.Confidence + "%", Foreground = ConfBrush(cc.Confidence), FontWeight = FontWeights.Bold, Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center });
                right.Children.Add(Btn("Open", "default", () => Open(cc.Url)));
                right.Children.Add(Btn("Select", "link", () => SelectCandidate(it, cc)));
                DockPanel.SetDock(right, Dock.Right); dp.Children.Add(right);
                var tx = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                tx.Children.Add(Line(cc.Title, 12.5, Fg, true));
                tx.Children.Add(Line((cc.Author.Length > 0 ? "by " + cc.Author + " · " : "") + cc.MatchType + (cc.Hints.Length > 0 ? " · " + cc.Hints : "") + (cc.ProvisionalV2217 ? " · provisional, refreshing" : cc.CachedV226 ? " · cached" : " · fresh"), 11, Dim, false));
                dp.Children.Add(tx);
                sp.Children.Add(dp);
            }
            if (others.Count == 0 && !it.Busy) sp.Children.Add(Line("No other candidates yet.", 11.5, Dim, false));
            var foot = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (others.Count > it.MoreShown) { var m = Btn("Load more candidates (" + (others.Count - it.MoreShown) + " left)", "default", () => LoadMore(it)); m.Margin = new Thickness(0, 0, 8, 0); foot.Children.Add(m); }
            foot.Children.Add(new TextBlock { Text = it.Busy ? "Fetching…" : "Fetch next page:", Foreground = Dim, VerticalAlignment = VerticalAlignment.Center });
            var q = Btn("Quick Scan", "update", () => FetchPage(it, BulkLinkEngineV2125.Quick));
            var d = Btn("Deep Scan", "update", () => FetchPage(it, BulkLinkEngineV2125.Deep));
            q.IsEnabled = d.IsEnabled = !it.Busy;
            foot.Children.Add(q); foot.Children.Add(d);
            sp.Children.Add(foot);
            return sp;
        }

        // ---------------- details / notifier ----------------

        // v2.2.29: open the same individual link menu used by the main list, in front of this dialog.
        internal void OpenManualLinkV2229(BulkLinkItemV2125 it)
        {
            if (it == null || it.Row == null || ownerWin == null || unlinkMode) return;
            var before = new HashSet<Window>();
            if (Application.Current != null)
                foreach (Window w in Application.Current.Windows) before.Add(w);
            ownerWin.OpenLinkSourceFor(it.Row);
            Window opened = null;
            if (Application.Current != null)
            {
                foreach (Window w in Application.Current.Windows)
                {
                    if (w == this || w == ownerWin || before.Contains(w)) continue;
                    if (w is LinkSourceDialog || w is GameBananaCandidatesDialog) { opened = w; break; }
                }
            }
            if (opened != null)
            {
                try { if (IsVisible && opened.Owner != this) opened.Owner = this; } catch { }
                opened.ShowInTaskbar = false;
                if (!opened.IsVisible) opened.Show();
                if (opened.WindowState == WindowState.Minimized) opened.WindowState = WindowState.Normal;
                opened.Activate();
                try { opened.Topmost = true; opened.Topmost = false; } catch { }
                opened.Closed += (s, e) => { try { if (!closed) SyncWithMain(); } catch { } };
            }
            else SyncWithMain();
        }

        void OpenDetails(BulkLinkItemV2125 it)
        {
            if (ownerWin == null) return;
            SourceCandidatesTabV226.RegisterBulk(it.Row, it, () => OnUi(() => { Render(); SyncWithMain(); }));   // v2.2.6
            ownerWin.OpenBulkDetailsV2200(this, it.Row, () => OnUi(SyncWithMain));
        }

        void HookBus()
        {
            if (busHook != null) return;
            busHook = c => OnUi(() =>
            {
                if (busTimer == null)
                {
                    busTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(800) };
                    busTimer.Tick += (s, e) => { busTimer.Stop(); if (!closed) SyncWithMain(); };
                }
                busTimer.Stop(); busTimer.Start();
            });
            ModStateBusV2121.Subscribe(busHook);
        }

        // Drops mods that were linked / unlinked / removed elsewhere (for example from Details).
        void SyncWithMain()
        {
            if (ownerWin == null) return;
            SourceLinkSnapshotV189.Invalidate();
            var live = new HashSet<ComponentRow>(ownerWin.AllRowsForBulkLinkV2125());
            Func<ComponentRow, bool> gone = r => !live.Contains(r) || (unlinkMode ? !BulkLinkEngineV2125.IsUserLinked(r) : BulkLinkEngineV2125.IsUserLinked(r));
            var drop = new HashSet<ComponentRow>(scopeRows.Where(gone));
            if (drop.Count == 0) return;
            foreach (var it in items.Where(i => drop.Contains(i.Row)).ToList()) { items.Remove(it); cards.Remove(it); }
            scopeRows = scopeRows.Where(r => !drop.Contains(r)).ToList();
            dropped.UnionWith(drop);
            heading.Text = Title + "  ·  " + scopeRows.Count + (unlinkMode ? " linked mod" : " unlinked mod") + (scopeRows.Count == 1 ? "" : "s");
            Render();
        }
        readonly HashSet<ComponentRow> dropped = new HashSet<ComponentRow>();

        // ---------------- apply / profiles ----------------
        public void DoApply()
        {
            if (!unlinkMode) SyncWithMain();   // v2.2.29: a manual link saved from this dialog must not be overwritten by Apply
            var chosen = items.Where(i => i.Checked && i.HasMatch && i.Row != null).ToList();
            if (!unlinkMode) chosen = chosen.Where(i => CategoryBulkLinkV1420.IsUnlinked(i.Row)).ToList();
            if (chosen.Count == 0) return;
            // v2.2.10: resolve duplicate sources before linking.
            if (!unlinkMode)
            {
                var groupsV2210 = SourceConflictsV2210.ApplyGroups(chosen);
                if (groupsV2210.Count > 0)
                {
                    var resolved = ConflictResolverForTestV2210 != null ? ConflictResolverForTestV2210(groupsV2210) : Program.SelfTestRunV1422 ? chosen : ShowConflictDialogV2210(groupsV2210, chosen);
                    if (resolved == null) { status.Text = "Apply cancelled. Nothing was changed."; return; }
                    chosen = resolved;
                    if (chosen.Count == 0) { status.Text = "Nothing left to link after resolving duplicate sources."; return; }
                }
            }
            if (scanning) { cts.Cancel(); generation++; scanning = false; bar.Visibility = Visibility.Collapsed; cancel.Content = "Close"; foreach (var it in items) if (it.Busy) { it.Busy = false; cards.Remove(it); } foreach (var it in items) if (it.DeepStateV2210 == "queued" || it.DeepStateV2210 == "running") SetDeepStateV2210(it, "cancelled"); }
            try { LinkProfilesV2200.Take((unlinkMode ? "Before unlinking " : "Before linking ") + chosen.Count + " mod" + (chosen.Count == 1 ? "" : "s")); }
            catch (Exception ex) { status.Text = "Could not save a link profile first (" + ex.Message + "). Nothing was changed."; Render(); return; }
            var doneRows = new List<ComponentRow>();
            int n;
            if (unlinkMode)
            {
                foreach (var it in chosen) if (BulkLinkEngineV2125.Unlink(it.Row)) doneRows.Add(it.Row);
                n = doneRows.Count;
                SourceLinkSnapshotV189.Invalidate();
                if (ownerWin != null) ownerWin.RefreshBulkRowsV2200(doneRows, "bulk-unlink");
            }
            else
            {
                n = ownerWin != null ? ownerWin.ApplyBulkLinksV1420(chosen.Select(i => i.Save).ToList()) : 0;
                SourceLinkSnapshotV189.Invalidate();
                if (n > 0) doneRows.AddRange(chosen.Select(i => i.Row).Where(r => n == chosen.Count || BulkLinkEngineV2125.IsUserLinked(r)));
                if (ownerWin != null && n > 0) ownerWin.AfterBulkApplyV2200();
            }
            AppliedCount += n;
            var set = new HashSet<ComponentRow>(doneRows);
            foreach (var it in items.Where(i => set.Contains(i.Row)).ToList()) { items.Remove(it); cards.Remove(it); }
            scopeRows = scopeRows.Where(r => !set.Contains(r)).ToList();
            dropped.UnionWith(set);
            status.Text = (unlinkMode ? "Unlinked " : "Linked ") + n + " mod" + (n == 1 ? "" : "s") + ". Use \"" + ProfilesLabel + "\" to go back.";
            Render();
        }

        // v2.2.10: one resolution per conflict group. Returns null on Cancel.
        List<BulkLinkItemV2125> ShowConflictDialogV2210(List<SourceConflictGroupV2210> groups, List<BulkLinkItemV2125> chosen)
        {
            var decisions = new Dictionary<int, string>();
            var picks = new Dictionary<int, int>();
            var w = new Window { Title = "Duplicate sources", Width = 680, Height = 560, Background = Background, Foreground = Fg, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            if (IsVisible) w.Owner = this;
            UiThemeV1423.ApplyToWindow(w);
            var dock = new DockPanel { Margin = new Thickness(14) };
            var info = new TextBlock { Text = groups.Count + " source" + (groups.Count == 1 ? " is" : "s are") + " shared by more than one mod, or already linked to another installed mod. Choose what to do for each.", Foreground = Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(info, Dock.Top); dock.Children.Add(info);
            bool ok = false;
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var go = Btn("Continue", "link", () => { ok = true; w.Close(); });
            var back = Btn("Cancel", "default", () => w.Close());
            foreach (var b in new[] { go, back }) { b.MinWidth = 100; b.Height = 30; b.Margin = new Thickness(8, 0, 0, 0); btns.Children.Add(b); }
            DockPanel.SetDock(btns, Dock.Bottom); dock.Children.Add(btns);
            var sp = new StackPanel();
            for (int gi = 0; gi < groups.Count; gi++)
            {
                int g = gi;
                var grp = groups[gi];
                decisions[g] = SourceConflictsV2210.Pick; picks[g] = 0;
                var box = new StackPanel { Margin = new Thickness(8) };
                box.Children.Add(new TextBlock { Text = "Source: " + (grp.Title.Length > 0 ? grp.Title : grp.Key), FontWeight = FontWeights.Bold, Foreground = Fg, TextWrapping = TextWrapping.Wrap });
                if (grp.OutsideMods.Count > 0)
                    box.Children.Add(new TextBlock { Text = "⚠ Already linked to installed mod" + (grp.OutsideMods.Count == 1 ? " " : "s ") + string.Join(", ", grp.OutsideMods.ToArray()) + ". That link is kept.", Foreground = Warn, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) });
                if (grp.Mods.Count >= 2)
                {
                    string gn = "conflict" + g;
                    for (int mi = 0; mi < grp.Mods.Count; mi++)
                    {
                        int m = mi;
                        var rb = new RadioButton { GroupName = gn, IsChecked = mi == 0, Foreground = Fg, Margin = new Thickness(0, 2, 0, 2),
                            Content = "Link only " + grp.Mods[mi].ModName + " (" + grp.Mods[mi].Confidence + "%" + (mi == 0 ? ", highest confidence" : "") + ")" };
                        rb.Checked += (s, e) => { decisions[g] = SourceConflictsV2210.Pick; picks[g] = m; };
                        box.Children.Add(rb);
                    }
                    var skip = new RadioButton { GroupName = gn, Foreground = Fg, Margin = new Thickness(0, 2, 0, 2), Content = "Skip this group (link none of these mods)" };
                    skip.Checked += (s, e) => { decisions[g] = SourceConflictsV2210.Skip; };
                    box.Children.Add(skip);
                    var keep = new RadioButton { GroupName = gn, Foreground = Fg, Margin = new Thickness(0, 2, 0, 2), Content = "Keep all (one page can bundle several variants)" };
                    keep.Checked += (s, e) => { decisions[g] = SourceConflictsV2210.KeepAll; };
                    box.Children.Add(keep);
                }
                else
                {
                    box.Children.Add(new TextBlock { Text = grp.Mods[0].ModName + " will still be linked to this source.", Foreground = Dim, TextWrapping = TextWrapping.Wrap });
                }
                sp.Children.Add(new Border { BorderBrush = Warn, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 8), Child = box });
            }
            dock.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            w.Content = dock;
            w.ShowDialog();
            if (!ok) return null;
            return SourceConflictsV2210.Resolve(chosen, groups, decisions, picks);
        }

        public bool RestoreProfile(LinkProfileV2200 p)
        {
            bool ok;
            try { ok = LinkProfilesV2200.Restore(p); }
            catch (Exception ex) { status.Text = "Could not restore that profile: " + ex.Message; return false; }
            if (!ok) { status.Text = "That profile is no longer available."; return false; }
            Undone = true;
            if (ownerWin != null) ownerWin.RefreshAllRowsAfterBulkUndoV2125();
            dropped.Clear();
            ResetList();
            return true;
        }

        void OpenProfiles()
        {
            try { LinkProfilesV2200.EnsureBaseline(); } catch { }
            var w = new Window { Title = ProfilesLabel, Width = 640, Height = 520, Background = Background, Foreground = Fg, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            if (IsVisible) w.Owner = this;
            UiThemeV1423.ApplyToWindow(w);
            var dock = new DockPanel { Margin = new Thickness(14) };
            var info = new TextBlock { Text = "Pick a saved set of links. Your current links are saved as a profile first, so you can switch back.", Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(info, Dock.Top); dock.Children.Add(info);
            var close = Btn("Close", "default", () => w.Close()); close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 10, 0, 0); close.MinWidth = 90; close.Height = 28;
            DockPanel.SetDock(close, Dock.Bottom); dock.Children.Add(close);
            var sp = new StackPanel();
            foreach (var p in LinkProfilesV2200.List())
            {
                var pp = p;
                var dp = new DockPanel();
                var use = Btn("Switch to this", "revert", () => { w.Close(); RestoreProfile(pp); });
                DockPanel.SetDock(use, Dock.Right); dp.Children.Add(use);
                var t = Line(pp.Title, 12.5, pp.Baseline ? Warn : Fg, pp.Baseline); t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.Wrap;
                dp.Children.Add(t);
                sp.Children.Add(new Border { Child = dp, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Background = MainWindow.GalleryCardBgV17119, BorderBrush = MainWindow.GalleryCardBorderV17119 });
            }
            dock.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            w.Content = dock;
            w.Show();
        }
    }

    public class BulkScopePickerV2200 : Window
    {
        public const string SwitchScope = "Switch Mods", SmashScope = "Smash Mods", AllScope = "All Mods";
        public readonly Dictionary<string, Button> Buttons = new Dictionary<string, Button>();

        public BulkScopePickerV2200(Window owner, Action<string> chosen)
        {
            Title = "Link Sources";
            SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1F)); Foreground = Brushes.White;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            if (owner != null && owner.IsVisible) Owner = owner;
            UiThemeV1423.ApplyToWindow(this);
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 14) };
            sp.Children.Add(new TextBlock { Text = "Which mods do you want to link?", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Center });
            foreach (var s in new[] { SwitchScope, SmashScope, AllScope })
            {
                string scope = s;
                var b = MainWindow.MakeScopeButtonV2200(scope);
                b.Click += (o, e) => { Close(); chosen(scope == AllScope ? null : scope); };
                Buttons[scope] = b;
                sp.Children.Add(b);
            }
            Content = sp;
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }
    }

    public partial class MainWindow
    {
        static FrameworkElement BlackBallV2200(double size)
        {
            var icon = MakeImpactSparkIcon(size);
            var vb = icon as Viewbox;
            var p = vb != null ? vb.Child as System.Windows.Shapes.Path : null;
            if (p != null) p.Fill = PageSwitchBlackV214;
            return icon;
        }

        static void StyleLikePageSwitchV2200(Button b, bool white)
        {
            b.Style = UiThemeV1423.CreateDarkButtonStyle();
            b.Cursor = Cursors.Hand; b.FontWeight = FontWeights.Black;
            if (white)
            {
                b.Background = PageSwitchWhiteBgV214; b.Foreground = PageSwitchBlackV214;
                b.BorderBrush = PageSwitchWhiteBorderV214; b.BorderThickness = new Thickness(1);
                b.MouseEnter += delegate { b.Background = PageSwitchWhiteHoverV214; };
                b.MouseLeave += delegate { b.Background = PageSwitchWhiteBgV214; };
            }
            else { b.Background = Panel2; b.Foreground = Fg; b.BorderThickness = new Thickness(0); }
        }

        internal static Button MakeScopeButtonV2200(string scope)
        {
            bool smash = scope == BulkScopePickerV2200.SmashScope, all = scope == BulkScopePickerV2200.AllScope;
            var b = new Button { Width = 280, Height = 56, Margin = new Thickness(0, 0, 0, 10), FontSize = 18, Tag = "BulkScopeV2200:" + scope };
            StyleLikePageSwitchV2200(b, smash);
            if (all)
            {
                b.Background = ModePurpleV201; b.Foreground = Brushes.White; b.BorderBrush = ModePurpleEdgeV201; b.BorderThickness = new Thickness(1);
                b.MouseEnter += delegate { b.Background = ModePurpleHoverV201; };
                b.MouseLeave += delegate { b.Background = ModePurpleV201; };
            }
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            if (!all) { var icon = smash ? BlackBallV2200(26) : MakeHandheldIcon(26); icon.Margin = new Thickness(0, 0, 12, 0); sp.Children.Add(icon); }
            sp.Children.Add(new TextBlock { Text = scope, FontWeight = FontWeights.Black, Foreground = b.Foreground, VerticalAlignment = VerticalAlignment.Center });
            b.Content = sp;
            return b;
        }

        internal static Button MakeBrowseSwitchV2200(bool currentlySmash)
        {
            var b = new Button { Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(14, 2, 0, 2), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Tag = "BrowseSwitchV2200" };
            StyleLikePageSwitchV2200(b, !currentlySmash);
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var arrow = MakePageSwitchArrowV1799(!currentlySmash);
            var icon = currentlySmash ? MakeHandheldIcon(20) : BlackBallV2200(20);
            icon.Margin = new Thickness(0, 0, 8, 0);
            if (currentlySmash) { arrow.Margin = new Thickness(0, 0, 8, 0); sp.Children.Add(arrow); }
            else { ((System.Windows.Shapes.Path)arrow).Fill = PageSwitchBlackV214; arrow.Margin = new Thickness(8, 0, 0, 0); }
            sp.Children.Add(icon);
            sp.Children.Add(new TextBlock { Text = currentlySmash ? "Browse Switch Mods" : "Browse Smash Mods", FontWeight = FontWeights.Black, Foreground = b.Foreground, VerticalAlignment = VerticalAlignment.Center });
            if (!currentlySmash) sp.Children.Add(arrow);
            b.Content = sp;
            b.ToolTip = currentlySmash ? "Browse Switch mods in this window" : "Browse Smash mods in this window";
            return b;
        }

        internal bool IsSmashRowV2200(ComponentRow r)
        {
            if (r == null) return false;
            if (smashRows.Contains(r)) return true;
            if (switchRows.Contains(r)) return false;
            return r.IsCosmeticMod || (activePage == AppPage.Smash && allRows.Contains(r));
        }

        List<ComponentRow> PageRowsV2200(bool smash)
        {
            var rows = smash ? smashRows : switchRows;
            if ((activePage == AppPage.Smash) == smash && allRows.Count > 0) return allRows.Concat(rows).Where(r => r != null).Distinct().ToList();
            if (rows.Count == 0 && !isTestMode && !Program.SelfTestRunV1422) { try { HydrateCachedRowsV1423(smash ? AppPage.Smash : AppPage.Switch, false); } catch { } }
            return rows.Where(r => r != null).ToList();
        }

        internal List<ComponentRow> BulkRowsV2200(string category, string page)
        {
            if (category != null) return PageRowsV2200(activePage == AppPage.Smash).Where(r => string.Equals(r.Section ?? "", category, StringComparison.Ordinal)).ToList();
            if (page == BulkScopePickerV2200.SwitchScope) return PageRowsV2200(false);
            if (page == BulkScopePickerV2200.SmashScope) return PageRowsV2200(true);
            return PageRowsV2200(false).Concat(PageRowsV2200(true)).Distinct().ToList();
        }

        public BulkScopePickerV2200 OpenBulkScopePickerV2200(bool show)
        {
            var p = new BulkScopePickerV2200(this, scope => OpenBulkScopeV2200(scope, true));
            if (show) ShowModelessV1736(p);
            return p;
        }

        public BulkLinkSourcesDialogV2125 OpenBulkScopeV2200(string page, bool show)
        {
            var dlg = new BulkLinkSourcesDialogV2125(this, null, BulkLinkEngineV2125.Scope(BulkRowsV2200(null, page), null), page);
            if (show) ShowModelessV1736(dlg);
            return dlg;
        }

        // The mod's own picture. In Unlink mode the linked source image is skipped, since it is shown on the right.
        internal Border BulkOwnThumbV2200(Window owner, ComponentRow r, bool smash, bool localOnly)
        {
            string dir = "";
            Border thumb;
            string url = localOnly ? "" : SourceUrlV1780(r);
            if (!localOnly)
            {
                thumb = BuildGalleryThumbV189(r, null, url, true, smash, out dir);
                thumb.MinHeight = 72;
                AdaptThumbBoxV17107(thumb, ModThumbnailsV161.ExtractImageSource(thumb) as BitmapSource);
                if (url.Length > 0 && !Program.SelfTestRunV1422) EnsureRemoteThumbV1784(thumb, url);
                string known = dir;
                thumb.Cursor = Cursors.Hand; thumb.ToolTip = "This mod's thumbnail — click to expand";
                thumb.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenMainThumbV2123(owner, r, r.Component, thumb, url, smash, known, "", ""); };
                return thumb;
            }
            bool needs;
            thumb = ModThumbnailsV161.MakeGalleryBoxV189("bulk-local|" + Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), 72, "BulkOwnThumbV2200", smash, ModThumbnailsV161.ThumbKindUnsourcedV17129, "", false, out needs);
            thumb.MinHeight = 72;
            ImageLightbox.AttachExpand(thumb, () => r.Component, () => "", () => ModThumbnailsV161.ExtractImageSource(thumb));
            string root = ToolSdRootV1514();
            if (string.IsNullOrEmpty(root)) return thumb;
            EnqueueGalleryFetchV1793(() =>
            {
                string d = SourceRankerV2200.ResolveDir(r);
                if (d.Length == 0) d = ResolveLocalModDirV189(root, r) ?? "";
                if (d.Length == 0) return;
                BitmapSource bmp = null;
                if (HomebrewNroThumbV185.IsNroFile(d)) { string own = HomebrewNroThumbV185.OwnIconPng(d); if (own.Length > 0) bmp = ModThumbnailsV161.LoadNoLock(own); }
                else if (smash) { string p; bmp = ModImagePickerV2117.PickBestLocalImage(d, false, out p); }
                if (bmp == null) return;
                Dispatcher.BeginInvoke(new Action(() => { if (owner.IsVisible) SetThumbImageV1784(thumb, bmp); }));
            }, () => true);
            return thumb;
        }

        // The regular Details window for this kind of mod, with the full set of row actions docked below it.
        internal Window OpenBulkDetailsV2200(Window origin, ComponentRow r, Action after)
        {
            try
            {
                Window dlg;
                bool hasOwnLocation = false;
                if (SwitchModDetailsV171.ShowDetails(r)) { dlg = new SwitchModDetailsDialogV171(origin ?? this, r, s => AppendLog(s)); hasOwnLocation = true; }
                else if (!r.IsCosmeticMod && PluginDetailsLoaderV171.IsSkylinePluginRow(r))
                {
                    string root = ""; try { root = ToolSdRootV1514(); } catch { }
                    dlg = new PluginDetailsDialogV171(origin ?? this, PluginDetailsLoaderV171.Load(r, root));
                }
                else dlg = new SmashModDetailsDialogV170(origin ?? this, ResolveLocalModDirForDetailsV170(r), r, DownloadVgmstreamV1514);

                var host = new Border { Margin = new Thickness(14, 4, 14, 8) };
                Action fill = null;
                Action changed = () =>
                {
                    PublishFromMainV2121("details");
                    if (after != null) after();
                    // Toggles finish asynchronously; refresh the buttons once the row settles.
                    var t = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(1200) };
                    t.Tick += (s, e) => { t.Stop(); fill(); if (after != null) after(); };
                    t.Start();
                };
                fill = () =>
                {
                    var panel = BuildRowActionsV1780(dlg, r, null, changed);
                    if (hasOwnLocation)
                        foreach (var b in panel.Children.OfType<Button>().Where(x => Equals(x.Content, "Open File Location") || Equals(x.Content, "Open Source Page")).ToList()) panel.Children.Remove(b);
                    host.Child = panel;
                };
                fill();
                var old = dlg.Content as UIElement;
                dlg.Content = null;
                var dock = new DockPanel();
                DockPanel.SetDock(host, Dock.Bottom);
                dock.Children.Add(host);
                if (old != null) dock.Children.Add(old);
                dlg.Content = dock;
                Action<ModStateChangeV2121> hook = c => { try { Dispatcher.BeginInvoke(new Action(() => { if (dlg.IsVisible) fill(); })); } catch { } };
                ModStateBusV2121.Subscribe(hook);
                dlg.Closed += (s, e) => { ModStateBusV2121.Unsubscribe(hook); if (after != null) after(); };
                ShowDetailsWindowV1777(origin ?? this, dlg);
                return dlg;
            }
            catch (Exception ex) { AppendLog("Could not open Details for " + r.Component + ": " + ex.Message); NotifyDetailsErrorV1777(origin ?? this, r.Component, ex); return null; }
        }

        internal void RefreshBulkRowsV2200(IEnumerable<ComponentRow> rows, string reason)
        {
            foreach (var r in rows)
            {
                try
                {
                    if (!r.IsCosmeticMod) { SourceLinks.ApplyToRow(r, null, false); }
                    r.RaiseBrowserLinkChanged();
                    RefreshRowSourceInPlace(r);
                    ModStateBusV2121.PublishFiles(r, reason);
                }
                catch { }
            }
            UpdateSummary(); UpdatePushButton(); QueueCategoryRefreshV1420();
            AfterBulkApplyV2200();
        }

        internal int PassingRowsForTestV2200() { return allRows.Count(r => RowPassesFilter(r)); }

        internal void AfterBulkApplyV2200()
        {
            try { RefreshRowFilterIfActive(); } catch { }
            PublishFromMainV2121("links");
        }
    }

    public partial class PopularModsDialog
    {
        public Button BrowseSwitchForTestV2200;

        // Same-window switch between the Switch and Smash views; installs keep following the list kind.
        public void SwitchBrowsePageV2200()
        {
            bool toSmash = !(HomebrewModeV17113 ? false : Smash);
            HomebrewModeV17113 = false;
            Smash = toSmash; returnSmashV17129 = toSmash;
            installedRows = popularRowsV17129; installAction = popularInstallV17129;
            if (!EmulatorModeV200.On) Title = Smash ? "Browse Mods — Smash, live from GameBanana" : "Browse Mods — Switch, live from GitHub";
            SearchActiveV1427 = false; SearchResultV1427 = null; searchSeqV1427++; loadSeq++;
            CurrentResult = null; RenderedCount = 0;
            CurrentMode = DefaultModeV17130();
            RouteKindV17130(PopularModsV1421.ModeKindV17130(CurrentMode, OriginSmashV17130));
            BuildUi();
            HighlightModes();
            if (IsLoaded) Load(CurrentMode, false);
        }
    }
}
