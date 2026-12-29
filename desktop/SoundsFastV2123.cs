// v2.1.23 (Eric): Sounds Manager loads off the UI thread, renders only the visible tab, and on refresh keeps every
// row and card whose mod did not change.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    internal sealed class SoundsRowV2123
    {
        public string Key, Sig, Text;
        public object Item;
        public bool Enabled;
    }

    internal sealed class SoundsTabV2123
    {
        public ToolRevampHostV216 Host;
        public TextBlock Status;
        public Action<SoundsSnapshotV2123> Render;
        public bool Stale = true;
    }

    internal sealed class SoundsSessionV2123
    {
        public Window Win;
        public string Root = "";
        public TabControl Tabs;
        public readonly List<SoundsTabV2123> Items = new List<SoundsTabV2123>();
        public SoundsSnapshotV2123 Snapshot;
        public RefreshCoalescerV2123 Coalescer;
        public Action AfterRender;
        public Action Prepare;
        public bool Sync;
        bool loading, again, closed;
        readonly Stopwatch sinceOpen = Stopwatch.StartNew();
        public int Renders, Loads;

        public SoundsTabV2123 Current()
        {
            if (Items.Count == 0) return null;
            int i = Tabs != null ? Tabs.SelectedIndex : 0;
            return Items[i >= 0 && i < Items.Count ? i : 0];
        }

        public void Close() { closed = true; if (Coalescer != null) Coalescer.Stop(); }

        public void Start()
        {
            Win.Closed += (s, e) => Close();
            Tabs.SelectionChanged += (s, e) => { if (ReferenceEquals(e.OriginalSource, Tabs)) ShowCurrent(); };
            if (Snapshot == null) Snapshot = SoundsScanCacheV2123.Latest(Root);
            if (Snapshot != null && !Sync) ShowCurrent();   // reopening shows the last known list immediately
            Coalescer = new RefreshCoalescerV2123(Win.Dispatcher, Sync ? 0 : 60, () => Load("refresh"));
            Load("open");
        }

        public void Request() { if (Coalescer == null) return; if (Sync) { Load("refresh"); return; } Coalescer.Request(); }

        public void Load(string why)
        {
            if (closed) return;
            if (string.IsNullOrEmpty(Root)) { foreach (var t in Items) t.Render(null); Win.Tag = "ToolLoadV162:ready"; return; }
            if (Sync)
            {
                Loads++;
                Apply(Directory.Exists(Root) ? SoundsScanCacheV2123.Build(Root) : null);
                return;
            }
            if (loading) { again = true; return; }
            loading = true;
            Loads++;
            if (Snapshot == null) foreach (var t in Items) t.Host.SetLoadingV2123(true, "Loading sounds…");
            var sw = Stopwatch.StartNew();
            Task.Factory.StartNew(() =>
            {
                SoundsSnapshotV2123 snap = null; Exception err = null;
                try { if (Directory.Exists(Root)) snap = SoundsScanCacheV2123.Build(Root); } catch (Exception ex) { err = ex; }
                try
                {
                    Win.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                    {
                        loading = false;
                        if (closed) return;
                        foreach (var t in Items) t.Host.SetLoadingV2123(false, "");
                        if (snap != null) PerfLogV2123.Write("scan", why + ": " + snap.ScanMs + " ms scan + " + snap.ConflictMs + " ms conflicts, " + snap.Rescanned + "/" + snap.Mods.Count + " mods rescanned");
                        if (err != null)
                        {
                            var c = Current(); if (c != null) c.Status.Text = "Could not load sounds: " + err.Message;
                            PerfLogV2123.Write("scan", "failed: " + err.Message);
                            Win.Tag = "ToolLoadV162:ready";
                        }
                        else Apply(snap);
                        if (why == "open") PerfLogV2123.Time("open", sinceOpen, "until the list is shown");
                        else PerfLogV2123.Time("refresh", sw);
                        if (again) { again = false; Load("refresh"); }
                    }));
                }
                catch { }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        void Apply(SoundsSnapshotV2123 snap)
        {
            Snapshot = snap;
            if (snap == null) { foreach (var t in Items) t.Render(null); Win.Tag = "ToolLoadV162:ready"; return; }
            foreach (var t in Items) t.Stale = true;
            ShowCurrent();
            Win.Tag = "ToolLoadV162:ready";
            if (AfterRender != null) { try { AfterRender(); } catch { } }
        }

        public void ShowCurrent()
        {
            var c = Current();
            if (c == null) return;
            if (Snapshot == null) { if (loading) c.Host.SetLoadingV2123(true, "Loading sounds…"); return; }
            if (c.Stale) RenderTab(c);
        }

        // Filter / sub-tab / state changes reuse the loaded snapshot.
        public void Refilter(SoundsTabV2123 t)
        {
            if (Snapshot == null) { if (string.IsNullOrEmpty(Root)) t.Render(null); return; }
            RenderTab(t);
        }

        void RenderTab(SoundsTabV2123 t)
        {
            t.Stale = false;
            Renders++;
            SoundsScanCacheV2123.Rendering = true;
            try { if (Prepare != null) Prepare(); t.Render(Snapshot); }
            catch (Exception ex) { t.Status.Text = "Could not show sounds: " + ex.Message; PerfLogV2123.Write("build", "failed: " + ex); }
            finally { SoundsScanCacheV2123.Rendering = false; }
        }
    }

    public sealed partial class ToolRevampHostV216
    {
        internal bool FastV2123;
        internal static bool FastPendingV2123;
        internal WorkspaceStateV217 WorkspaceV2123;
        SoundsSnapshotV2123 snapV2123;
        internal Action RefilterV2123;
        internal readonly Dictionary<string, ListBoxItem> rowsV2123 = new Dictionary<string, ListBoxItem>(StringComparer.Ordinal);
        static readonly ConditionalWeakTable<ListBoxItem, SoundsRowV2123> metaV2123 = new ConditionalWeakTable<ListBoxItem, SoundsRowV2123>();
        internal int RowsBuiltV2123, CardsBuiltV2123;
        TextBlock loadingV2123;
        List<ListBoxItem> cardBacklogV2123;
        internal bool ChunkCardsV2123 = true;

        internal void EnableFastV2123(Action refilter)
        {
            FastV2123 = true;
            RefilterV2123 = refilter;
            KeepCountsV2121 = true;
            VirtualizingPanel.SetIsVirtualizing(list, true);
            VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Standard);
            VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
            ScrollViewer.SetCanContentScroll(list, true);
            loadingV2123 = new TextBlock { Foreground = ToolRevampV216.Muted, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, IsHitTestVisible = false, Tag = "SoundsLoadingV2123" };
            Host.Children.Insert(Host.Children.IndexOf(Pane), loadingV2123);
        }

        internal void SetLoadingV2123(bool on, string text)
        {
            if (loadingV2123 == null) return;
            loadingV2123.Text = text;
            loadingV2123.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on)
            {
                status.Text = text;
                foreach (var tb in Gallery.Children.OfType<TextBlock>().ToList()) Gallery.Children.Remove(tb);
            }
        }

        internal void ApplyRowsV2123(List<SoundsRowV2123> rows, SoundsSnapshotV2123 snap, Func<SoundsRowV2123, ListBoxItem> make, string statusText)
        {
            ManagerConflictCountsV2115.SeedV2123(snap.Root, snap.ConflictCounts);
            WorkspaceV2123 = snap.Workspace;
            var sel = list.SelectedItem as ListBoxItem;
            string selName = ModNameOfV217(sel), selKey = sel != null ? KeyOfV217(sel) : "";
            string held = status != null && statusHeldV2121.Length > 0 && status.Text == statusHeldV2121 ? statusHeldV2121 : "";

            var want = new List<ListBoxItem>();
            var keep = new Dictionary<string, ListBoxItem>(StringComparer.Ordinal);
            var fresh = new List<ListBoxItem>();
            foreach (var r in rows)
            {
                if (keep.ContainsKey(r.Key)) { string b = r.Key; int n = 1; while (keep.ContainsKey(b + "#" + n)) n++; r.Key = b + "#" + n; }
                ListBoxItem li; SoundsRowV2123 old;
                if (rowsV2123.TryGetValue(r.Key, out li) && metaV2123.TryGetValue(li, out old) && old.Sig == r.Sig) li.Tag = r.Item;
                else { li = make(r); metaV2123.Add(li, r); fresh.Add(li); RowsBuiltV2123++; }
                keep[r.Key] = li;
                want.Add(li);
            }
            rowsV2123.Clear();
            foreach (var kv in keep) rowsV2123[kv.Key] = kv.Value;

            applying = true;
            try
            {
                foreach (var li in fresh)
                {
                    DecorateRow(li, EnabledOf(li));
                    CountRowV2120(li);
                    AddRowButtonsV2115(li);
                }
                SpliceV2123(list.Items.Count, i => list.Items[i], o => list.Items.Remove(o), (i, o) => list.Items.Insert(i, o), () => list.Items.Clear(), want.Cast<object>().ToList());
                if (sel != null && !ReferenceEquals(list.SelectedItem, sel))
                {
                    var same = want.Where(li => string.Equals(ModNameOfV217(li), selName, StringComparison.OrdinalIgnoreCase)).ToList();
                    var pick = same.FirstOrDefault(li => KeyOfV217(li) == selKey) ?? same.FirstOrDefault();
                    if (pick != null) list.SelectedItem = pick;
                }
            }
            finally { applying = false; }
            status.Text = held.Length > 0 ? held : statusText;
            snapV2123 = snap;
            if (GalleryView) SyncGalleryV2123();
            else cardBacklogV2123 = null;
            FillCountsV2120();
            UpdatePane();
            UpdateActionsV217();
            UpdateWorkspaceLabelV217();
        }

        static void SpliceV2123(int count, Func<int, object> at, Action<object> remove, Action<int, object> insert, Action clear, List<object> want)
        {
            var wanted = new HashSet<object>(want);
            var have = new List<object>();
            for (int i = 0; i < count; i++) have.Add(at(i));
            int kept = 0;
            foreach (var h in have) if (wanted.Contains(h)) kept++;
            if (kept == 0)
            {
                if (count > 0) clear();
                for (int i = 0; i < want.Count; i++) insert(i, want[i]);
                return;
            }
            foreach (var h in have) if (!wanted.Contains(h)) remove(h);
            var cur = have.Where(wanted.Contains).ToList();
            var present = new HashSet<object>(cur);
            for (int i = 0; i < want.Count; i++)
            {
                if (i < cur.Count && ReferenceEquals(cur[i], want[i])) continue;
                if (present.Contains(want[i])) { remove(want[i]); cur.Remove(want[i]); }
                insert(i, want[i]); cur.Insert(i, want[i]); present.Add(want[i]);
            }
        }

        void SyncGalleryV2123()
        {
            ReseedV2123();
            var items = list.Items.OfType<ListBoxItem>().ToList();
            var set = new HashSet<ListBoxItem>(items);
            foreach (var gone in cards.Keys.Where(k => !set.Contains(k)).ToList()) cards.Remove(gone);
            foreach (var tb in Gallery.Children.OfType<TextBlock>().ToList()) Gallery.Children.Remove(tb);
            cardBacklogV2123 = null;
            var ready = new List<object>();
            int built = 0;
            List<ListBoxItem> backlog = null;
            foreach (var li in items)
            {
                Border c;
                if (!cards.TryGetValue(li, out c))
                {
                    if (ChunkCardsV2123 && !Program.SelfTestRunV1422 && built >= 40) { if (backlog == null) backlog = items; continue; }
                    c = MakeCard(li); built++; CardsBuiltV2123++;
                }
                if (backlog == null) ready.Add(c);
            }
            SpliceV2123(Gallery.Children.Count, i => Gallery.Children[i], o => Gallery.Children.Remove((UIElement)o), (i, o) => Gallery.Children.Insert(i, (UIElement)o), () => Gallery.Children.Clear(), ready);
            if (items.Count == 0)
                Gallery.Children.Add(new TextBlock { Text = Music ? "No music tracks match the current filters." : (SfxModeV217 ? "No sound effects match the current filters." : "No stage mods match the current filters."), Foreground = ToolRevampV216.Muted, Margin = new Thickness(8) });
            SyncCards();
            if (backlog != null) { cardBacklogV2123 = backlog; ContinueCardsV2123(backlog); }
        }

        void ReseedV2123() { if (snapV2123 != null) ManagerConflictCountsV2115.SeedV2123(snapV2123.Root, snapV2123.ConflictCounts); }

        void ContinueCardsV2123(List<ListBoxItem> items)
        {
            Gallery.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (!ReferenceEquals(cardBacklogV2123, items) || !GalleryView) return;
                var sw = Stopwatch.StartNew();
                ReseedV2123();
                int i = Gallery.Children.Count;
                while (i < items.Count && sw.ElapsedMilliseconds < 25)
                {
                    Border c;
                    if (!cards.TryGetValue(items[i], out c)) { c = MakeCard(items[i]); CardsBuiltV2123++; }
                    if (c.Parent == null) { Gallery.Children.Add(c); PaintCardV217(c, items[i], false); }
                    i++;
                }
                FillCountsV2120();
                if (i < items.Count) ContinueCardsV2123(items); else cardBacklogV2123 = null;
            }));
        }
    }

    public partial class MainWindow
    {
        static string PathOfRowV221(SoundsRowV2123 r)
        {
            var st = r.Item as StageModEntryV160; if (st != null) return st.ModPath ?? "";
            var t = r.Item as BgmTrackV1514; if (t != null) return t.ModPath ?? "";
            var e = r.Item as SfxEntryV217; return e != null ? (e.ModPath ?? "") : "";
        }

        internal SoundsSessionV2123 SoundsSessionV2123Field;
        SoundsSessionV2123 buildingSessionV2123;
        internal static bool SoundsAsyncInSelfTestV2123;

        static string ThumbSigV2123(SoundsSnapshotV2123 s, string path, string extra)
        {
            var m = s.Find(path);
            return (m != null ? m.Generation.ToString() : "") + "|" + s.Link(path) + "|" + extra;
        }

        void RenderSoundsTabV2123(Window win, ToolRevampHostV216 host, SoundCategoryV2117 category, SoundSubTabV2117 sub, string f, bool onlyConf, SoundsSnapshotV2123 s, TextBlock status)
        {
            var sw = Stopwatch.StartNew();
            var rows = new List<SoundsRowV2123>();
            Func<string, bool, bool, int, string> state = (mod, en, cf, n) => (en ? "1" : "0") + (cf ? "c" : "-") + n;
            Action<StageModEntryV160, string> addStage = (st, note) =>
            {
                if (!host.PassesState(st.Enabled, st.InConflict)) return;
                string text = st.ModName + "   " + st.StageDisplayName + " (" + st.StageFolder + ")" + note;
                int n = st.Enabled ? s.Conflicts(st.ModName) : 0;
                rows.Add(new SoundsRowV2123 { Key = "s|" + st.ModPath + "|" + st.StageFolder, Item = st, Enabled = st.Enabled, Text = text,
                    Sig = text + state("", st.Enabled, st.InConflict, n) + st.Winner + ThumbSigV2123(s, st.ModPath, "") });
            };
            Action<BgmTrackV1514> addTrack = t =>
            {
                if (!host.PassesState(t.Enabled, t.InConflict)) return;
                string text = t.ModName + "   " + t.SongName + " [" + t.TrackId + "]" + (string.IsNullOrEmpty(t.Stage) ? "" : " - " + t.Stage);
                int n = t.Enabled ? s.Conflicts(t.ModName) : 0;
                rows.Add(new SoundsRowV2123 { Key = "t|" + t.FilePath, Item = t, Enabled = t.Enabled, Text = text,
                    Sig = text + "|" + t.TitleOverride + state("", t.Enabled, t.InConflict, n) + t.Winner + ThumbSigV2123(s, t.ModPath, "") });
            };

            if (category == SoundCategoryV2117.Stages && sub == SoundSubTabV2117.All)
            {
                var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var st in s.Stages)
                {
                    if (onlyConf && !st.InConflict) continue;
                    var m = s.Mod(st.ModPath);
                    if (!SoundsFilterV221.Include(m)) continue;   // v2.2.1 toggle
                    int nt = s.TracksByMod[st.ModName ?? ""].Count(), ns = s.SfxByMod[st.ModName ?? ""].Count();
                    if (f.Length > 0)
                    {
                        string hay = st.ModName + " " + st.StageDisplayName + " " + st.StageFolder + " " + string.Join(" ", s.TracksByMod[st.ModName ?? ""].Select(t => t.SongName + " " + t.TrackId).ToArray());
                        if (hay.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    }
                    shown.Add(st.ModName);
                    string note = "";
                    if (nt > 0 || ns > 0)
                    {
                        var parts = new List<string>();
                        if (nt > 0) parts.Add(nt + " music");
                        if (ns > 0) parts.Add(ns + " SFX");
                        note = "  ·  " + string.Join(", ", parts.ToArray());
                    }
                    else if (m.BestAudio.Length == 0) note = "  ·  " + (m.BestNote.StartsWith("Unsupported", StringComparison.Ordinal) ? m.BestNote : "audio files found");
                    addStage(st, note);
                }
                foreach (var t in s.Tracks)
                {
                    if (shown.Contains(t.ModName) || s.TrackCats[t] != SoundCategoryV2117.Stages || (onlyConf && !t.InConflict)) continue;
                    if (f.Length > 0 && (t.ModName + " " + t.SongName + " " + t.TrackId + " " + t.Stage).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    addTrack(t);
                }
            }
            else
            {
                if (sub == SoundSubTabV2117.All || sub == SoundSubTabV2117.Music)
                    foreach (var t in s.Tracks)
                    {
                        if (s.TrackCats[t] != category || (onlyConf && !t.InConflict)) continue;
                        if (f.Length > 0 && (t.ModName + " " + t.SongName + " " + t.TrackId + " " + t.Stage + " " + t.Series).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        addTrack(t);
                    }
                if (sub == SoundSubTabV2117.All || sub == SoundSubTabV2117.SoundEffects)
                {
                    var cats = s.Sfx.Where(x => SoundClassifierV2117.ClassifySfx(x, s.StageModNames) == category
                        && (f.Length == 0 || (x.ModName + " " + x.Fighter + " " + x.FighterDisplay + " " + x.Category).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                    foreach (var e in MergeSfxPerModV2120(cats))
                    {
                        if (onlyConf && !e.InConflict) continue;
                        if (!host.PassesState(e.Enabled, e.InConflict)) continue;
                        string text = e.ModName + "   " + e.Subtitle;
                        int n = e.Enabled ? s.Conflicts(e.ModName) : 0;
                        rows.Add(new SoundsRowV2123 { Key = "x|" + e.ModPath, Item = e, Enabled = e.Enabled, Text = text,
                            Sig = text + "|" + e.FileCount + "|" + e.Key + "|" + e.SampleFile + state("", e.Enabled, e.InConflict, n) + e.Winner + ThumbSigV2123(s, e.ModPath, MirrorSigV2123(e.ModPath, e.ModName)) });
                    }
                }
            }

            foreach (var e in SoundsFilterV221.SoundlessRows(s, category, f))   // v2.2.1
            {
                if (onlyConf && !e.InConflict) continue;
                if (!host.PassesState(e.Enabled, e.InConflict)) continue;
                if (rows.Any(x => string.Equals(PathOfRowV221(x), e.ModPath, StringComparison.OrdinalIgnoreCase))) continue;
                string text = e.ModName + "   (no sounds yet - open it and use Add sound...)";
                rows.Add(new SoundsRowV2123 { Key = "n|" + e.ModPath, Item = e, Enabled = e.Enabled, Text = text, Sig = text + "|" + e.Enabled + ThumbSigV2123(s, e.ModPath, "") });
            }

            Func<SoundsRowV2123, ListBoxItem> make = r =>
            {
                Border thumb; DockPanel row;
                var st = r.Item as StageModEntryV160; var t = r.Item as BgmTrackV1514; var e = r.Item as SfxEntryV217;
                if (st != null)
                {
                    row = new DockPanel { Tag = "StageSoundRowV2117" };
                    thumb = SoundsThumbResolverV2118.MakeThumb(st.ModPath, st.ModName, st.StageFolder, true, 52, 34);
                    if (!st.Enabled) thumb.Opacity = 0.65;
                    StageFullViewV171.AttachStageFullView(thumb, win, st.Display(), st.ModPath, st.ModName, st.StageFolder);
                    FullResViewerV2117.TagThumb(thumb, st.ModPath, st.StageFolder, s.Link(st.ModPath));
                }
                else if (t != null) { row = new DockPanel { Tag = "MusicRowV2117" }; thumb = MakeMusicTrackThumbV2117(t, 44, 30); }
                else
                {
                    row = new DockPanel { Tag = "SfxRowV2117" };
                    thumb = MakeMainListSoundThumbV2121(e.ModPath, e.ModName, 44, 30, false);
                    TagSfxThumbV2121(thumb, e);
                    if (!e.Enabled) thumb.Opacity = 0.55;
                }
                DockPanel.SetDock(thumb, Dock.Left); row.Children.Add(thumb);
                var txt = ToolTextV1514(r.Text, 12.5, r.Enabled ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Gray);
                txt.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(txt);
                return new ListBoxItem { Content = row, Tag = r.Item, Foreground = System.Windows.Media.Brushes.White };
            };
            int before = host.RowsBuiltV2123;
            string said = rows.Count + " item" + (rows.Count == 1 ? "" : "s") + " in " + CategoryDisplayV2117(category) + " (" + SubTabDisplayV2117(sub) + "). Double-click to open a mod's sounds and play.";
            host.ApplyRowsV2123(rows, s, make, said);
            PerfLogV2123.Time("build", sw, category + ": " + rows.Count + " rows, " + (host.RowsBuiltV2123 - before) + " rebuilt");
        }

        // Changes when the main-list picture behind a fighter card changes, so only that card is rebuilt.
        string MirrorSigV2123(string modDir, string modName)
        {
            if (SoundsThumbV2120.HookForTest != null || (Program.SelfTestRunV1422 && !MirrorInSelfTestV2121)) return "";
            try
            {
                var t = MainListMirrorV2121(modDir ?? "", modName ?? "");
                return RuntimeHelpers.GetHashCode(t).ToString();
            }
            catch { return ""; }
        }
    }
}
