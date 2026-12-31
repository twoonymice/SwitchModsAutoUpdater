// v1.6.5: symmetric background preload of the OTHER page's mod list.
// On the Switch Mods page, once the Switch Mods scan finishes, the Smash Mods list is quietly preloaded in the background
// (fast local detection first, then GameBanana / GitHub source lookups). On the Smash Mods page it works the other way round.
// A small "Smash Mods: 42%" / "Switch Mods: 42%" readout in the toolbar shows background progress.
// Strictly read-only: never sets busy / scanLoading, so the Safely Eject SD button stays green.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        TextBlock bgPreloadTextV165;
                CancellationTokenSource bgCtsV165;
        int bgGenV165;
        bool bgRunningV165;
        AppPage bgPageV165 = AppPage.Smash;
        int bgPctV165;
        bool bgPromotedV165;          // the user switched to the page that is being preloaded: show its live progress as the foreground progress
        bool bgPendingV165;           // preload requested while the active page scan was still running
        bool bgWaitingForActiveV165;
        int bgStartsV165, bgRestartsV165 = 0, bgPromotionsV165, bgCompletionsV165;
        readonly List<int> bgPctHistoryV165 = new List<int>();
        readonly List<string> bgTraceV165 = new List<string>();
        bool bgTestEnabledV165;
        internal Func<ISwitchFs> BgSourceHookForTestV165 = null;          // isolated test SD
        internal Action<ScanResult> BgAfterLocalScanHookForTestV165 = null; // lets tests slow the local phase
        internal Action<DetectedComponent> BgBeforeResolveHookForTestV165 = null; // lets tests slow remote lookups
        internal Func<bool> BgHoldFinishForTestV169 = null;   // v1.6.9 test-only: hold completion so the mid-preload page switch is deterministic
        bool bgClosedV169;
        // v1.7.126 (Eric): the background % includes gallery panels:
        // list scan/resolve, then compact gallery, then regular
        // gallery, then the details list last (skipped when already
        // on the details view).
        internal int bgPanelPhaseV17126;   // 0 none, 2 compact, 3 regular, 4 details
        int bgPanelTotalV17126, bgPanelGenV17126, bgFinishCountV17126;
        // v1.7.128 (Eric): the panel/details steps run in the same
        // priority order as the preload queue -- current view, then
        // compact gallery, regular gallery, details list -- for the
        // background page too (it is the "other page" in that order).
        List<int> bgPanelStepsV17128 = new List<int>();   // view kinds 0/1/2, in run order
        int bgPanelStepIdxV17128;
        public int[] BgPanelStepsForTestV17128 { get { return bgPanelStepsV17128.ToArray(); } }
        // % for step idx of count steps, within the 65-100 panel
        // range, split evenly by step position (not by view kind,
        // so the % follows whichever order the steps run in).
        public static int BgStepPercentV17128(int idx, int count, int done, int total)
        {
            if (count <= 0) return 100;
            double lo = 65.0 + 35.0 * idx / count;
            double hi = 65.0 + 35.0 * (idx + 1) / count;
            double fr = total <= 0 ? 1.0 : Math.Max(0.0, Math.Min(1.0, (double)done / total));
            return (int)Math.Round(lo + (hi - lo) * fr);
        }
        DateTime bgPanelDeadlineV17126;
        System.Windows.Threading.DispatcherTimer bgPanelTimerV17126;
        AppPage? bgPanelStalledPageV17126;
        public int BgPanelPhaseForTestV17126 { get { return bgPanelPhaseV17126; } }
        // Phase -> % range: 0 local rows 5-20, 1 resolved 20-65,
        // 2 compact panels 65-82, 3 regular panels 82-96,
        // 4 details 96-100.
        public static int BgPhasePercentV17126(int phase, int done, int total)
        {
            int lo = phase == 0 ? 5 : phase == 1 ? 20 : phase == 2 ? 65 : phase == 3 ? 82 : 96;
            int hi = phase == 0 ? 20 : phase == 1 ? 65 : phase == 2 ? 82 : phase == 3 ? 96 : 100;
            if (total <= 0) return hi;
            double f = Math.Max(0.0, Math.Min(1.0, (double)done / total));
            return lo + (int)Math.Round((hi - lo) * f);
        }

        bool BgAllowedV165 { get { return (!isTestMode && !Program.SelfTestRunV1422) || bgTestEnabledV165; } }
        static string PageNameV165(AppPage p) { return p == AppPage.Smash ? "Smash Mods" : (EmulatorModeV200.On ? "Emulator Mods" : "Switch Mods"); }
        static AppPage OtherPageV165(AppPage p) { return p == AppPage.Smash ? AppPage.Switch : AppPage.Smash; }
        bool PageScannedV165(AppPage p) { return p == AppPage.Smash ? smashScanned : switchScanned; }
        List<ComponentRow> PageRowsV165(AppPage p) { return p == AppPage.Smash ? smashRows : switchRows; }

        // ---- test accessors ----
        public TextBlock BgPreloadTextForTestV165 { get { return bgPreloadTextV165; } }
        public bool BgRunningForTestV165 { get { return bgRunningV165; } }
        public bool BgIsSmashForTestV165 { get { return bgPageV165 == AppPage.Smash; } }
        public int BgPercentForTestV165 { get { return bgPctV165; } }
        public bool BgPromotedForTestV165 { get { return bgPromotedV165; } }
        public int[] BgCountersForTestV165 { get { return new[] { bgStartsV165, bgRestartsV165, bgPromotionsV165, bgCompletionsV165 }; } }
        public List<int> BgPercentHistoryForTestV165 { get { lock (bgPctHistoryV165) return new List<int>(bgPctHistoryV165); } }
        public List<string> BgTraceForTestV165 { get { lock (bgTraceV165) return new List<string>(bgTraceV165); } }
        public bool ActivePageIsSmashForTestV165 { get { return activePage == AppPage.Smash; } }
        public bool PageScannedForTestV165(bool smash) { return PageScannedV165(smash ? AppPage.Smash : AppPage.Switch); }
        public void EnableBgPreloadForTestV165() { bgTestEnabledV165 = true; }
        public void SwitchPageUserForTestV165(bool smash) { SwitchPage(smash ? AppPage.Smash : AppPage.Switch, true); }
        public void StartLaunchScanForTestV165() { RunCheckWithRemoteSources("Launch: Check for Updates", "-Mode Check", false); }
        public void ManualRefreshForTestV165(bool scan) { if (scan) scanBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); else checkBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        public void SimulateDisconnectForTestV165() { EnterDisconnectedListStateV152(); }
        public void SimulateReconnectForTestV165() { ExitDisconnectedListStateV152(true); }
        public bool ProgressStripVisibleForTestV165 { get { return progressStrip != null && progressStrip.Visibility == Visibility.Visible; } }

        void TraceV165(string s) { lock (bgTraceV165) bgTraceV165.Add(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s); }

        // Small muted readout in the toolbar row (below the header, so the compact header height is never affected).
        internal void BuildBgPreloadIndicatorV165(Panel bar)
        {
            bgPreloadTextV165 = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 4, 0),
                Visibility = Visibility.Collapsed,
                Tag = "BgPreloadIndicatorV165",
                ToolTip = "The other page's mod list is loading quietly in the background. Switch to it any time — it continues without restarting."
            };
            bar.Children.Add(bgPreloadTextV165);
        }

        void UpdateBgIndicatorV165()
        {
            if (bgPreloadTextV165 == null) return;
            bool show = bgRunningV165 && !bgPromotedV165 && bgPageV165 != activePage && !isSwitchDisconnectedV152;
            if (show)
            {
                bgPreloadTextV165.Text = PageNameV165(bgPageV165) + ": " + bgPctV165 + "%";
                bgPreloadTextV165.Visibility = Visibility.Visible;
            }
            else bgPreloadTextV165.Visibility = Visibility.Collapsed;
        }

        void SetBgPercentV165(int pct)
        {
            pct = Math.Max(0, Math.Min(100, pct));
            if (pct < bgPctV165) pct = bgPctV165;   // never goes backwards
            bgPctV165 = pct;
            lock (bgPctHistoryV165) { if (bgPctHistoryV165.Count == 0 || bgPctHistoryV165[bgPctHistoryV165.Count - 1] != pct) bgPctHistoryV165.Add(pct); }
            UpdateBgIndicatorV165();
            BackgroundEtaV2217.Report("bgpreload", pct, 100, null);   // v2.2.17
            if (bgPromotedV165 && bgPageV165 == activePage && scanProgress != null && progressStrip != null && progressStrip.Visibility == Visibility.Visible)
            {
                scanProgress.IsIndeterminate = false; scanProgress.Maximum = 100; scanProgress.Value = pct;
                if (progressCounter != null) progressCounter.Text = "Loading " + PageNameV165(bgPageV165) + "… " + pct + "%";
                SyncProgressPillV213();   // v2.1.3
            }
        }

        // Called when the active page's foreground scan finished successfully.
        internal void OnForegroundScanFinishedV165(AppPage finishedPage, bool ok)
        {
            if (!BgAllowedV165) return;
            TraceV165("foreground finished " + PageNameV165(finishedPage) + " ok=" + ok);
            if (!ok) return;
            bgPendingV165 = true;
            ScheduleBgPreloadV165();
        }

        void ScheduleBgPreloadV165()
        {
            if (bgClosedV169) return;   // v1.6.9
            if (!bgPendingV165 || bgWaitingForActiveV165) return;
            bgWaitingForActiveV165 = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                bgWaitingForActiveV165 = false;
                if (!bgPendingV165) return;
                if (scanLoading || busy)
                {
                    // v1.8.9: active page still has priority; wait on a timer instead of spinning the dispatcher.
                    bgWaitingForActiveV165 = true;
                    var wait189 = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
                    wait189.Tick += (s189, e189) => { wait189.Stop(); bgWaitingForActiveV165 = false; ScheduleBgPreloadV165(); };
                    wait189.Start();
                    return;
                }
                bgPendingV165 = false;
                MaybeStartBgPreloadV165();
            }));
        }

        void MaybeStartBgPreloadV165()
        {
            if (!BgAllowedV165 || isSwitchDisconnectedV152) return;
            if (bgRunningV165 || scanLoading || busy || externalWriteV1435) return;
            AppPage other = OtherPageV165(activePage);
            if (PageScannedV165(other))
            {
                // v1.7.126: list already loaded but panels may not be
                // -- run a panel-only background phase so the % still
                // covers compact -> regular -> details.
                int total = PageRowsV165(other).Count;
                bool smash = other == AppPage.Smash;
                if (total == 0 || bgPanelStalledPageV17126 == other) return;
                if (GalleryBuiltCountV17126(smash, true) >= total
                    && GalleryBuiltCountV17126(smash, false) >= total) return;
                bgGenV165++;
                bgRunningV165 = true;
                bgPageV165 = other;
                bgPromotedV165 = false;
                bgPctV165 = 0;
                lock (bgPctHistoryV165) { bgPctHistoryV165.Clear(); bgPctHistoryV165.Add(0); }
                bgFinishCountV17126 = total;
                TraceV165("background panel-only phase " + PageNameV165(other));
                UpdateBgIndicatorV165();
                StartBgPanelPhaseV17126(other);
                return;
            }
            StartBgPreloadV165(other);
        }

        void StartBgPreloadV165(AppPage page)
        {
            var cts = new CancellationTokenSource();
            bgCtsV165 = cts;
            int gen = ++bgGenV165;
            var token = cts.Token;
            bgRunningV165 = true;
            bgPanelPhaseV17126 = 0;
            bgPanelStalledPageV17126 = null;
            bgPageV165 = page;
            bgPromotedV165 = false;
            bgPctV165 = 0;
            bgStartsV165++;
            lock (bgPctHistoryV165) { bgPctHistoryV165.Clear(); bgPctHistoryV165.Add(0); }
            var pageRows = PageRowsV165(page);
            if (pageRows.Count == 0)
            {
                try { var disk = ModListCacheV1423.Load(page == AppPage.Smash); if (disk.Count > 0) { ModListCacheV1423.MarkRowsLoading(disk); pageRows.AddRange(disk); } } catch { }
            }
            bool hadCachedRows = pageRows.Count > 0;
            TraceV165("background preload start " + PageNameV165(page));
            BackgroundEtaV2217.Start("bgpreload", "Background preload of " + PageNameV165(page), 100, "%", false, 0);   // v2.2.17
            UpdateBgIndicatorV165();
            string modeOv = scanModeOverride;
            var bgUi189 = NewScanUiQueueV189();   // v1.8.9
            LowPriorityWorkerV189.Start("SuaBgPreloadV189", () =>
            {
                var log = new List<string>();
                ScanResult scan = null; ConsoleVersions cv = null; string kind = "";
                try
                {
                    ISwitchFs fs;
                    if (BgSourceHookForTestV165 != null) { fs = BgSourceHookForTestV165(); kind = "sd"; }
                    else fs = SwitchScanner.OpenSource(AppSettings.Load(), modeOv, log, out kind);
                    if (token.IsCancellationRequested) return;
                    if (fs != null)
                    {
                        try { cv = ConsoleVersionDetector.Detect(fs); } catch { }
                        ProfileSync.SyncProfileFromSwitch(fs, null, log);   // reads SD, merges into the local PC mapping file only
                        scan = SwitchScanner.Scan(fs, page == AppPage.Smash ? ScanScope.SmashOnly : ScanScope.SwitchOnly);
                        if (BgAfterLocalScanHookForTestV165 != null) BgAfterLocalScanHookForTestV165(scan);
                    }
                }
                catch (Exception ex) { log.Add("Background preload failed: " + ex.Message); }
                if (token.IsCancellationRequested) return;
                if (scan == null || !scan.Ok)
                {
                    bgUi189.Post(new Action(() => { if (gen == bgGenV165) { TraceV165("background preload: nothing reachable"); FinishBgPreloadV165(false, null, log); } }));
                    return;
                }
                bgUi189.Post(new Action(() => { if (gen == bgGenV165) SetBgPercentV165(Math.Max(bgPctV165, 5)); }));
                var known = ReleaseChecker.LoadKnownVersions();
                var opt = new ProgressiveBuildOptions { Cancel = token, Parallelism = 2, QueryRemote = true };   // v1.7.126: headroom -- background lookups leave cores for foreground work
                if (BgBeforeResolveHookForTestV165 != null) opt.BeforeResolveForTest = BgBeforeResolveHookForTestV165;
                                var rowMap = new Dictionary<ComponentRow, ComponentRow>();
                int localTotal = 0; opt.OnTotal = total => { localTotal = total; };
                Dictionary<string, ComponentRow> bgIndex189 = null;
                opt.OnLocalRow = (row, idx, total) => bgUi189.Post(new Action(() =>
                {
                    if (gen != bgGenV165 || token.IsCancellationRequested) return;
                    string rkey = ModListCacheV1423.RowIdentityKey(row);
                    ComponentRow existing = null;
                    if (hadCachedRows && rkey.Length > 0)
                    {
                        if (bgIndex189 == null) bgIndex189 = RowIndexV189(pageRows);
                        bgIndex189.TryGetValue(rkey, out existing);
                        if (existing == null) bgIndex189[rkey] = row;
                    }
                    if (existing != null) { existing.CopyFrom(row); rowMap[row] = existing; }
                    else { pageRows.Add(row); rowMap[row] = row; if (page == activePage) { allRows.Add(row); AddToLiveView(row); } }
                    int t = Math.Max(1, Math.Max(total, localTotal));
                    SetBgPercentV165(BgPhasePercentV17126(0, idx, t));
                    if (row.StatusKind != "checking") ScheduleViewPreloadThrottledV17128();   // v1.7.128; v1.8.9: skip rows about to be resolved
                    if (page == activePage) { scanChromePillsV189 = true; scanChromeSummaryV189 = true; }
                }));
                opt.OnResolvedRow = (row, done, total) => bgUi189.Post(new Action(() =>
                {
                    if (gen != bgGenV165 || token.IsCancellationRequested) return;
                    ComponentRow bound;
                    if (rowMap.TryGetValue(row, out bound) && !ReferenceEquals(bound, row)) bound.CopyFrom(row);
                    int t = Math.Max(1, Math.Max(total, localTotal));
                    SetBgPercentV165(BgPhasePercentV17126(1, done, t));
                    ScheduleViewPreloadThrottledV17128();   // v1.7.128: re-prepare panels whose rows just resolved
                    if (page == activePage) { scanChromeSummaryV189 = true; scanChromePushV189 = true; }
                }));
                ProgressiveBuildResult pr;
                try { pr = ProgressiveRowBuilder.Build(scan, known, log, opt); }
                catch (Exception ex) { log.Add("Background progressive load failed: " + ex.Message); pr = new ProgressiveBuildResult { Rows = ReleaseChecker.BuildRows(scan, known, true, log) }; }
                if (token.IsCancellationRequested || pr.Cancelled) return;
                while (BgHoldFinishForTestV169 != null && BgHoldFinishForTestV169() && !token.IsCancellationRequested) Thread.Sleep(20);   // v1.6.9 test-only
                if (token.IsCancellationRequested) return;
                try { if (cv != null) CompatEvaluator.Apply(pr.Rows, scan, cv, true); } catch { }
                var finalRows = pr.Rows;
                bgUi189.Post(new Action(() =>
                {
                    if (gen != bgGenV165 || token.IsCancellationRequested) return;
                    FlushScanChromeV189();
                    FinishBgPreloadV165(true, finalRows, log);
                }));
            });
        }

        void FinishBgPreloadV165(bool ok, List<ComponentRow> finalRows, List<string> log)
        {
            AppPage page = bgPageV165;
            bool promoted = bgPromotedV165 && page == activePage;
            if (ok && finalRows != null)
            {
                var pageRows = PageRowsV165(page);
                var reconciled = ModListCacheV1423.ReconcileInPlace(pageRows, finalRows,
                    added => { if (page == activePage) { allRows.Add(added); AddToLiveView(added); } },
                    removed => { if (page == activePage) { allRows.Remove(removed); viewRows.Remove(removed); } });
                if (page == AppPage.Smash) smashScanned = true; else switchScanned = true;
                if (page == AppPage.Smash) StartQuickOnlyDeepScansV2219();   // v2.2.19
                ModListCacheV1423.Save(page == AppPage.Smash, reconciled);
                if (page == activePage)
                {
                    allRows.Clear(); allRows.AddRange(reconciled);
                    if (!liveViewInit || liveViewPage != activePage) SyncLiveView(); else RefreshRowFilterIfActive();
                    BuildFilterPills(); UpdateSummary(); UpdatePushButton();
                }
                bgCompletionsV165++;
                QueueProfileSyncV190();   // v1.9.0
                AppendLog("Background preload: " + PageNameV165(page) + " list ready (" + finalRows.Count + " item" + (finalRows.Count == 1 ? "" : "s") + "); loading gallery panels.");
            }
            AppendLogsV189(log.Select(l => "[background " + PageNameV165(page) + "] " + l).ToList());
            TraceV165("background preload end " + PageNameV165(page) + " ok=" + ok + " promoted=" + promoted);
            if (ok && finalRows != null)
            {
                // v1.7.126: not 100% yet -- compact panels, regular
                // panels, then details (see StartBgPanelPhaseV17126).
                bgFinishCountV17126 = finalRows.Count;
                StartBgPanelPhaseV17126(page);
                return;
            }
            CompleteBgPreloadV17126(ok, finalRows != null ? finalRows.Count : 0);
        }

        // v1.7.126: panel/details phases of the background loading %.
        void StartBgPanelPhaseV17126(AppPage page) { StartBgPanelPhaseV17126(page, -1); }
        public void StartBgPanelPhaseForTestV17126(bool smash, int total)
        {
            bgGenV165++;
            bgRunningV165 = true;
            bgPageV165 = smash ? AppPage.Smash : AppPage.Switch;
            bgPromotedV165 = false;
            bgPctV165 = 0;
            bgFinishCountV17126 = total;
            StartBgPanelPhaseV17126(bgPageV165, total);
        }
        void StartBgPanelPhaseV17126(AppPage page, int totalOverride)
        {
            // v1.7.128: steps in priority order (current view,
            // compact, regular, details). The details step is only
            // skipped when this page IS the current page and the
            // user is already on the list view (it is already
            // loaded); for the other page it runs in its place in
            // the order, like every other view.
            int curKind = CurrentViewKindV17128();
            bgPanelStepsV17128 = BackgroundViewOrderV17128(curKind).ToList();
            if (page == activePage && curKind == 2) bgPanelStepsV17128.Remove(2);
            bgPanelStepIdxV17128 = 0;
            bgPanelPhaseV17126 = bgPanelStepsV17128.Count > 0 ? bgPanelStepsV17128[0] + 2 : 0;
            bgPanelGenV17126 = bgGenV165;
            bgPanelTotalV17126 = totalOverride >= 0 ? totalOverride : PageRowsV165(page).Count;
            bgPanelDeadlineV17126 = DateTime.UtcNow.AddSeconds(180);
            ScheduleViewPreloadV17119();
            PrioritizeViewPreloadV17126(page == AppPage.Smash);
            if (bgPanelStepsV17128.Count > 0 && bgPanelStepsV17128[0] != 2)
                SetBgPercentV165(BgStepPercentV17128(0, bgPanelStepsV17128.Count,
                    GalleryBuiltCountV17126(page == AppPage.Smash, bgPanelStepsV17128[0] == 0),
                    bgPanelTotalV17126));
            if (bgPanelTimerV17126 == null)
            {
                bgPanelTimerV17126 = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
                    { Interval = TimeSpan.FromMilliseconds(400) };   // v1.8.9
                bgPanelTimerV17126.Tick += (s, e) => BgPanelTickV17126();
            }
            bgPanelTimerV17126.Start();
            BgPanelTickV17126();
        }
        public void BgPanelTickForTestV17126() { BgPanelTickV17126(); }
        void BgPanelTickV17126()
        {
            if (!bgRunningV165 || bgPanelPhaseV17126 == 0 || bgPanelGenV17126 != bgGenV165)
            {
                if (bgPanelTimerV17126 != null) bgPanelTimerV17126.Stop();
                return;
            }
            AppPage page = bgPageV165;
            bool smash = page == AppPage.Smash;
            if (ScrollActivityV189.IsScrolling()) return;   // v1.8.9
            if (DateTime.UtcNow > bgPanelDeadlineV17126)
            {
                TraceV165("background panel phase stalled; finishing anyway");
                bgPanelStalledPageV17126 = page;
                FinishBgPanelPhaseV17126();
                return;
            }
            if (bgPanelStepIdxV17128 >= bgPanelStepsV17128.Count)
            {
                FinishBgPanelPhaseV17126();
                return;
            }
            int kind = bgPanelStepsV17128[bgPanelStepIdxV17128];
            bgPanelPhaseV17126 = kind + 2;
            if (kind == 2)
            {
                // Details list step, in its place in the order:
                // prepare what it binds/groups (rows are virtualized,
                // so this data prep is its load step), then move on.
                var ordered = PageRowsV165(page).Where(r => r != null)
                    .OrderBy(r => SectionMap.OrderOf(r.Section)).ToList();
                TraceV165("background details prep " + PageNameV165(page) + " rows=" + ordered.Count);
                SetBgPercentV165(BgStepPercentV17128(bgPanelStepIdxV17128,
                    bgPanelStepsV17128.Count, 1, 1));
                bgPanelStepIdxV17128++;
                bgPanelDeadlineV17126 = DateTime.UtcNow.AddSeconds(180);
                ScheduleViewPreloadV17119();
                PrioritizeViewPreloadV17126(smash);
                BgPanelTickV17126();
                return;
            }
            bool compact = kind == 0;
            int built = GalleryBuiltCountV17126(smash, compact);
            SetBgPercentV165(BgStepPercentV17128(bgPanelStepIdxV17128,
                bgPanelStepsV17128.Count, built, bgPanelTotalV17126));
            if (built < bgPanelTotalV17126) return;
            bgPanelStepIdxV17128++;
            bgPanelDeadlineV17126 = DateTime.UtcNow.AddSeconds(180);
            ScheduleViewPreloadV17119();
            PrioritizeViewPreloadV17126(smash);
            BgPanelTickV17126();
        }
        void FinishBgPanelPhaseV17126()
        {
            bgPanelPhaseV17126 = 0;
            if (bgPanelTimerV17126 != null) bgPanelTimerV17126.Stop();
            SetBgPercentV165(100);
            CompleteBgPreloadV17126(true, bgFinishCountV17126);
        }
        void CompleteBgPreloadV17126(bool ok, int count)
        {
            AppPage page = bgPageV165;
            bool promoted = bgPromotedV165 && page == activePage;
            bgRunningV165 = false;
            bgPromotedV165 = false;
            BackgroundEtaV2217.End("bgpreload");   // v2.2.17
            UpdateBgIndicatorV165();
            if (promoted)
            {
                scanLoading = false;
                SetBusy(false, null);
                StopProgress(ok ? "Loaded " + count + " item" + (count == 1 ? "" : "s") + " (preloaded in background)" : null);
                if (ok && page == AppPage.Smash) StartBackgroundConflictScan();
            }
            // If the user switched pages meanwhile, the (new) other page may still need preloading.
            if (ok) { bgPendingV165 = true; ScheduleBgPreloadV165(); }
        }

        // v1.6.9: stop the background preload when the main window closes so no worker keeps scanning or posting to a closed dispatcher.
        internal void StopBgPreloadOnCloseV169()
        {
            bgClosedV169 = true;
            bgPanelPhaseV17126 = 0;
            if (bgPanelTimerV17126 != null) bgPanelTimerV17126.Stop();
            bgPendingV165 = false;
            if (bgCtsV165 != null) { try { bgCtsV165.Cancel(); } catch { } }
            bgGenV165++;
            bgRunningV165 = false;
            bgPromotedV165 = false;
        }

        internal void CancelBgPreloadV165(string why, bool clearRows)
        {
            bgPanelPhaseV17126 = 0;
            if (bgPanelTimerV17126 != null) bgPanelTimerV17126.Stop();
            bgPendingV165 = false;
            if (bgCtsV165 != null) { try { bgCtsV165.Cancel(); } catch { } }
            bgGenV165++;
            if (bgRunningV165) { TraceV165("background preload cancelled: " + why); AppendLog("Background preload of " + PageNameV165(bgPageV165) + " cancelled (" + why + ")."); }
            bool wasPromoted = bgPromotedV165;
            BackgroundEtaV2217.End("bgpreload");   // v2.2.17
            bgRunningV165 = false;
            bgPromotedV165 = false;
            bgPctV165 = 0;
            if (clearRows) { smashRows.Clear(); switchRows.Clear(); }
            UpdateBgIndicatorV165();
            if (wasPromoted && scanLoading) { scanLoading = false; SetBusy(false, null); StopProgress(null); }
        }

        // Manual Refresh (Check for Updates / Scan …) on the active page: reset the other page too so it is preloaded again afterwards.
        internal void OnManualRefreshV165()
        {
            if (!BgAllowedV165) return;
            CancelBgPreloadV165("manual refresh", false);
            bgPanelStalledPageV17126 = null;
            AppPage other = OtherPageV165(activePage);
            if (other == AppPage.Smash) smashScanned = false; else switchScanned = false;
            TraceV165("manual refresh on " + PageNameV165(activePage) + "; reset " + PageNameV165(other));
        }

        // Page switch hook (runs before rows are shown). Returns true when the target page must NOT start a new foreground scan.
        internal bool HandlePageSwitchV165(AppPage target)
        {
            if (!BgAllowedV165) return false;
            if (bgRunningV165 && bgPageV165 == target)
            {
                // Seamless handoff: reuse the running preload, never restart from 0%.
                bgPromotedV165 = true;
                bgPromotionsV165++;
                TraceV165("handoff: switched to " + PageNameV165(target) + " at " + bgPctV165 + "% (no restart)");
                return true;
            }
            if (scanLoading && scanPage != target)
            {
                // Switched away before the active page scan finished: the new page gets priority now; the old page is preloaded afterwards.
                TraceV165("early switch to " + PageNameV165(target) + " while " + PageNameV165(scanPage) + " scan running -> promote " + PageNameV165(target));
                bgPromotionsV165++;
                if (scanPage == AppPage.Smash) smashScanned = false; else switchScanned = false;
                return false;
            }
            return PageScannedV165(target);
        }

        // After SwitchPage showed the rows.
        internal void AfterPageSwitchV165(AppPage target, bool skipScan)
        {
            if (!BgAllowedV165) return;
            if (bgRunningV165 && bgPromotedV165 && bgPageV165 == target)
            {
                scanPage = target;
                scanLoading = true;           // read-only: eject button stays green (busy && !scanLoading == false)
                SetBusy(true, "Loading " + PageNameV165(target));
                StartProgress(target);
                SetBgPercentV165(bgPctV165);
                UpdateBgIndicatorV165();
                return;
            }
            UpdateBgIndicatorV165();
            if (!bgRunningV165 && !scanLoading)
            {
                AppPage other = OtherPageV165(target);
                if (!PageScannedV165(other) && PageScannedV165(target)) { bgPendingV165 = true; ScheduleBgPreloadV165(); }
            }
        }
    }
}
