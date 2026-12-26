// v1.4.33: Popular Mods responsiveness.
//  - The card list is a truly virtualized ListBox (recycling, pixel scrolling, no outer ScrollViewer) instead of a StackPanel
//    inside a ScrollViewer, which disabled UI virtualization.
//  - Opening / switching tabs shows the session cache or the persistent per-mode disk cache immediately, then refreshes
//    silently in the background when the cache is older than its TTL (manual Refresh always pulls fresh).
//  - Cards are streamed into the list in tiny chunks at DispatcherPriority.Background so the window opens and scrolls
//    immediately while the rest of the list is still being built.
//  - Enrichment updates existing cards in place (meta line only) instead of rebuilding the list.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    class CardStateV1433
    {
        public PopularModEntry Entry;
        public TextBlock Meta;
        // v1.4.34: safety badge references so enrichment can refresh the badge in place
        public Border SafetyBadge;
        public TextBlock SafetyText;
        public TextBlock RiskLabel;   // Popular Switch Mods "Online Risk:" label
        public Panel RiskWrap;
    }

    public partial class PopularModsDialog
    {
        public ListBox ListBoxForTestV1433 { get { return listBoxV1433; } }
        public int StreamChunksForTestV1433 = 0;
        public int InPlaceUpdatesForTestV1433 = 0;
        public bool BackgroundRefreshStartedForTestV1433 = false;
        public bool ShownFromDiskCacheForTestV1433 = false;
        public bool StreamFinishedForTestV1433 = true;
        int streamSeqV1433 = 0;
        const int StreamChunkV1433 = 3;

        internal static ListBox BuildVirtualListV1433(System.Collections.IEnumerable source)
        {
            var lb = new ListBox
            {
                ItemsSource = source,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Tag = "PopularVirtualListV1433"
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(lb, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(lb, ScrollBarVisibility.Auto);
            ScrollViewer.SetCanContentScroll(lb, true);
            VirtualizingPanel.SetIsVirtualizing(lb, true);
            VirtualizingPanel.SetVirtualizationMode(lb, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(lb, ScrollUnit.Pixel);
            VirtualizingPanel.SetCacheLengthUnit(lb, VirtualizationCacheLengthUnit.Page);
            VirtualizingPanel.SetCacheLength(lb, new VirtualizationCacheLength(0.5, 0.5));
            var panel = new FrameworkElementFactory(typeof(VirtualizingStackPanel));
            lb.ItemsPanel = new ItemsPanelTemplate(panel);
            var style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(UIElement.FocusableProperty, false));
            var tpl = new ControlTemplate(typeof(ListBoxItem));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            tpl.VisualTree = cp;
            style.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            lb.ItemContainerStyle = style;
            return lb;
        }

        void ClearListV1433() { streamSeqV1433++; listItemsV1433.Clear(); }

        void AddListItemV1433(UIElement el) { listItemsV1433.Add(el); }

        ScrollViewer InnerScrollV1433()
        {
            if (listBoxV1433 == null) return null;
            return FindScrollV1433(listBoxV1433);
        }

        static ScrollViewer FindScrollV1433(DependencyObject d)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                var sv = c as ScrollViewer;
                if (sv != null) return sv;
                var r = FindScrollV1433(c);
                if (r != null) return r;
            }
            return null;
        }

        public double ScrollOffsetForTestV1433 { get { var sv = InnerScrollV1433(); return sv != null ? sv.VerticalOffset : 0; } }

        // ---------------- loading with disk cache ----------------
        void LoadV1433(string mode, bool forceRefresh)
        {
            CurrentMode = mode;
            HighlightModes();
            int seq = ++loadSeq;
            LastLoadFinishedForTest = false;
            BackgroundRefreshStartedForTestV1433 = false;
            ShownFromDiskCacheForTestV1433 = false;
            bool smash = listKindV17130 == 1;   // v1.7.130: fetch/cache by list kind, not menu

            if (!forceRefresh)
            {
                var cached = PopularModsV1421.GetCached(smash, mode);
                if (cached != null)
                {
                    Apply(cached, true);
                    MarkLoadAppliedV1433();
                    return;
                }
                TimeSpan age;
                PopularResult disk = null;
                try { disk = PopularDiskCacheV1433.Load(smash, mode, out age); } catch { age = TimeSpan.MaxValue; }
                if (disk != null)
                {
                    ShownFromDiskCacheForTestV1433 = true;
                    bool fresh = PopularDiskCacheV1433.IsFresh(smash, mode, age);
                    Apply(disk, true);
                    if (fresh)
                    {
                        statusText.Text = statusText.Text + " · saved list (fresh)";
                        MarkLoadAppliedV1433();
                        return;
                    }
                    // stale: shown instantly, refreshed silently in the background
                    BackgroundRefreshStartedForTestV1433 = true;
                    statusText.Text = statusText.Text + " · saved list, refreshing in background…";
                    loading.Visibility = Visibility.Visible;
                    StartFetchV1433(mode, true, seq, true);
                    return;
                }
            }

            loading.Visibility = Visibility.Visible;
            statusText.Text = (forceRefresh ? "Refreshing live " : "Loading live ") + (smash ? "GameBanana" : "GitHub") + " list (" + mode + ")…";
            sourceBadge.Text = "";
            refreshBtn.IsEnabled = false;
            StartFetchV1433(mode, forceRefresh, seq, false);
        }

        void StartFetchV1433(string mode, bool forceRefresh, int seq, bool silent)
        {
            bool smash = listKindV17130 == 1;   // v1.7.130
            Task.Run(() =>
            {
                PopularResult res = smash ? PopularModsV1421.FetchSmash(mode, forceRefresh) : PopularModsV1421.FetchSwitch(mode, forceRefresh);
                try { PopularDiskCacheV1433.Save(smash, mode, res); } catch { }
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (seq != loadSeq || closedV1431) return;
                    loading.Visibility = Visibility.Collapsed;
                    refreshBtn.IsEnabled = true;
                    if (silent && (res == null || !res.Ok) && CurrentResult != null && CurrentResult.Ok)
                    {
                        // keep the cached list that is already on screen
                        statusText.Text = CurrentMode + " · " + CurrentResult.Items.Count + " mods · saved list (background refresh failed: " + (res != null ? res.Error : "no result") + ")";
                        LastLoadFinishedForTest = true;
                        return;
                    }
                    if (silent && CurrentResult != null && CurrentResult.Ok && res != null && res.Ok && SameListV1433(CurrentResult, res))
                    {
                        // identical list: update data in place without touching the rendered cards' order
                        CurrentResult = res;
                        UpdateCardsInPlaceV1433(res);
                        sourceBadge.Text = "● Live"; sourceBadge.Foreground = Green;
                        statusText.Text = CurrentMode + " · " + res.Items.Count + " mods · " + res.Note + " · fetched " + res.FetchedAt.ToString("HH:mm");
                        LastLoadFinishedForTest = true;
                        EnrichAsync(res, seq);
                        return;
                    }
                    Apply(res, false);
                    MarkLoadAppliedV1433();
                    if (res != null && res.Ok) EnrichAsync(res, seq);
                }));
            });
        }

        static bool SameListV1433(PopularResult a, PopularResult b)
        {
            if (a.Items.Count != b.Items.Count) return false;
            for (int i = 0; i < a.Items.Count; i++)
                if (!string.Equals(a.Items[i].Id ?? "", b.Items[i].Id ?? "", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        // ---------------- streaming render ----------------
        void RenderStreamingV1433(PopularResult res)
        {
            RenderPassesForTestV1431++;
            ClearListV1433();
            int seq = streamSeqV1433;
            InstallButtonsForTest.Clear(); DetailsButtonsForTestV1762.Clear(); InstallLabelsForTest.Clear(); RenderedNamesForTestV1427.Clear();
            var rows = installedRows != null ? (installedRows() ?? new List<ComponentRow>()) : new List<ComponentRow>();
            string filter = inlineFilterBox != null ? inlineFilterBox.Text : "";
            var toShow = new List<PopularModEntry>();
            foreach (var e in res.Items)
            {
                if (!PopularSearchV1427.MatchesFilter(e, filter)) continue;
                e.Installed = listKindV17130 == 1 ? PopularModsV1421.IsInstalledSmash(e, rows) : PopularModsV1421.IsInstalledSwitch(e, rows);   // v1.7.130
                toShow.Add(e);
                RenderedNamesForTestV1427.Add(e.Name);
            }
            RenderedCount = toShow.Count;
            if (toShow.Count == 0 && !string.IsNullOrEmpty(filter))
                AddListItemV1433(new TextBlock { Text = "No mods in this list match \"" + filter + "\".", Foreground = Muted, Margin = new Thickness(8, 20, 8, 8), FontSize = 14 });
            StreamFinishedForTestV1433 = toShow.Count == 0;
            StreamNextV1433(toShow, 0, seq);
        }

        void StreamNextV1433(List<PopularModEntry> items, int index, int seq)
        {
            if (seq != streamSeqV1433 || closedV1431) return;
            if (index >= items.Count) { StreamDoneV1433(); return; }
            StreamChunksForTestV1433++;
            int end = Math.Min(items.Count, index + StreamChunkV1433);
            for (int i = index; i < end; i++) listItemsV1433.Add(MakeCard(items[i]));
            if (end >= items.Count) { StreamDoneV1433(); return; }
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => StreamNextV1433(items, end, seq)));
        }

        bool loadApplyPendingV1433 = false;

        void StreamDoneV1433()
        {
            StreamFinishedForTestV1433 = true;
            if (loadApplyPendingV1433) { loadApplyPendingV1433 = false; LastLoadFinishedForTest = true; }
            if (searchPendingV1433) { searchPendingV1433 = false; SearchFinishedForTestV1427 = true; }
        }

        bool searchPendingV1433 = false;

        // Search results: report "search finished" only once every result card has been streamed in.
        public void MarkSearchAppliedV1433()
        {
            if (StreamFinishedForTestV1433) SearchFinishedForTestV1427 = true;
            else { searchPendingV1433 = true; SearchFinishedForTestV1427 = false; }
        }

        // Called by Load after Apply: "load finished" is reported only once every card has been streamed in.
        void MarkLoadAppliedV1433()
        {
            if (StreamFinishedForTestV1433) LastLoadFinishedForTest = true;
            else loadApplyPendingV1433 = true;
        }

        // ---------------- in-place enrichment ----------------
        void UpdateCardsInPlaceV1433(PopularResult res)
        {
            InPlaceUpdatesForTestV1433++;
            var byId = new Dictionary<string, PopularModEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in res.Items) if (!string.IsNullOrEmpty(e.Id) && !byId.ContainsKey(e.Id)) byId[e.Id] = e;
            foreach (var el in listItemsV1433)
            {
                var card = el as Border;
                var st = card != null ? card.Tag as CardStateV1433 : null;
                if (st == null || st.Entry == null || st.Meta == null) continue;
                PopularModEntry src;
                if (!byId.TryGetValue(st.Entry.Id ?? "", out src)) src = st.Entry;
                if (!ReferenceEquals(src, st.Entry))
                {
                    // copy enriched fields onto the displayed entry
                    st.Entry.LatestTag = src.LatestTag; st.Entry.Downloads = src.Downloads;
                    st.Entry.SafetyLabel = src.SafetyLabel; st.Entry.SafetyLevel = src.SafetyLevel; st.Entry.SafetyReason = src.SafetyReason;
                    st.Entry.WifiSafe = src.WifiSafe;
                }
                string txt = MetaTextV1433(st.Entry);
                if (st.Meta.Text != txt) st.Meta.Text = txt;
                UpdateSafetyBadgeV1434(st);   // v1.4.34: refresh the Wi-Fi Safe / Online Risk badge itself, not just the meta line
            }
        }

        // v1.4.34: apply the same badge styling MakeCard uses (text, border/foreground brush by level, tooltip).
        void UpdateSafetyBadgeV1434(CardStateV1433 st)
        {
            var e = st.Entry;
            if (st.SafetyBadge == null || st.SafetyText == null || e == null) return;
            string label = e.SafetyLabel ?? "";
            string want = listKindV17130 == 1 ? label : "[" + label + "]";   // v1.7.130
            Brush brush = SafetyClassifier.BrushForLevel(e.SafetyLevel);
            if (st.SafetyText.Text != want) st.SafetyText.Text = want;
            if (!ReferenceEquals(st.SafetyBadge.BorderBrush, brush)) st.SafetyBadge.BorderBrush = brush;
            if (!ReferenceEquals(st.SafetyText.Foreground, brush)) st.SafetyText.Foreground = brush;
            if (listKindV17130 == 1)
            {
                object tip = string.IsNullOrEmpty(e.SafetyReason) ? null : e.SafetyReason;
                if (!Equals(st.SafetyBadge.ToolTip, tip)) st.SafetyBadge.ToolTip = tip;
            }
            else
            {
                string tip = OnlineRiskTooltipV1431(e);
                if (!Equals(st.SafetyBadge.ToolTip, tip)) st.SafetyBadge.ToolTip = tip;
                if (st.RiskLabel != null && !Equals(st.RiskLabel.ToolTip, tip)) st.RiskLabel.ToolTip = tip;
                if (st.RiskWrap != null && !Equals(st.RiskWrap.ToolTip, tip)) st.RiskWrap.ToolTip = tip;
            }
        }

        // v1.4.34: badge text of a rendered card (for tests / diagnostics), found via the card state.
        public List<string> SafetyBadgeTextsForTestV1434()
        {
            var outp = new List<string>();
            foreach (var el in listItemsV1433)
            {
                var card = el as Border;
                var st = card != null ? card.Tag as CardStateV1433 : null;
                if (st != null && st.SafetyText != null) outp.Add(st.SafetyText.Text);
            }
            return outp;
        }

        string MetaTextV1433(PopularModEntry e)
        {
            var meta = new List<string>();
            if (listKindV17130 == 1)   // v1.7.130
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
            return string.Join("  ·  ", meta.ToArray());
        }
    }
}
