// v1.5.14 round two UI: Music Tracks, Sysmodule RAM, Hekate Boot Menu, Wi-Fi Safe Mode, Album Import, Tray mode.
using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Net;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public MusicPreviewPlayerV161 MediaPlayerBarV161;   // v1.6.1: last built Smash Music player bar (self-test hook)
        public Action<BgmTrackV1514> MusicCueForTestV162, MusicPlayForTestV162;   // v1.6.2: self-test hooks for single-click cue / double-click play
        internal void AddRound2ToolsV1514(ContextMenu cm)
        {
            bool hasSd = ToolSdRootV1514().Length > 0;
            Action<string, Action, bool> add = (label, act, enabled) => { var mi = new MenuItem { Header = label, IsEnabled = enabled }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            cm.Items.Add(new Separator());
            add("Sysmodule RAM Budget & boot2.flag…", () => ShowToolWindowV1514(BuildSysmoduleDialogV1514()), hasSd);
            add("Hekate Boot Menu Editor…", () => ShowToolWindowV1514(BuildHekateDialogV1514()), hasSd);
            add("Import Screenshots & Clips (Album)…", () => ShowToolWindowV1514(BuildAlbumDialogV1514()), hasSd);
            cm.Items.Add(new Separator());
            var tray = new MenuItem { Header = "Minimize to System Tray & Check for Updates", IsCheckable = true, IsChecked = TraySettingV1514.Load(), IsEnabled = true };
            tray.Click += (s, e) => SetTrayModeV1514(tray.IsChecked);
            cm.Items.Add(tray);
        }

        string ToolRootOrWarnV1514(TextBlock status)
        {
            string root = ToolSdRootV1514();
            if (root.Length == 0 && status != null) status.Text = "Connect the Switch SD card (USB Tools) to use this tool. Wi-Fi FTP is read-only here.";
            return root;
        }

        // ---------- 7. Music ----------
        public Window BuildMusicDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Sounds Mod Manager", 980, 620, out body);
            var top = new WrapPanel();
            var filter = new TextBox { Width = 220, Margin = new Thickness(0, 0, 8, 4), ToolTip = "Filter by song, series, track ID or mod" };
            var series = new ComboBox { Width = 180, Margin = new Thickness(0, 0, 8, 4) };
            var onlyConf = new CheckBox { Content = "Conflicts only", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            var filterLabelV2110 = ToolTextV1514("Filter:"); filterLabelV2110.Margin = new Thickness(0, 2, 10, 2);   // v2.1.10 (Eric): clear gap between "Filter:" and the filter box
            top.Children.Add(filterLabelV2110); top.Children.Add(filter); top.Children.Add(series); top.Children.Add(onlyConf);
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var notes = ToolTextV1514("", 12, new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))); DockPanel.SetDock(notes, Dock.Bottom); body.Children.Add(notes);
            var btns = new WrapPanel();
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);
            string root = ToolRootOrWarnV1514(status);
            if (root.Length == 0 && !EmulatorModeV200.On && FtpSoundEditV223.FtpAvailable())   // v2.2.3: edit sounds over Wi-Fi FTP via a local mirror
            {
                root = FtpSoundEditV223.PrepareMirror();
                status.Text = root.Length > 0 ? "Connected over Wi-Fi FTP. Sound edits are uploaded to the Switch only after you confirm." : FtpSoundEditV223.LastError;
            }
            bool ftpThumbsV225 = root.Length > 0 && FtpSoundEditV223.IsMirrorPath(root);
            var tracks = new List<BgmTrackV1514>();
            ToolRevampHostV216 revampMusicV216 = null;   // v2.1.6
            // v1.6.1: built-in media player bar (WPF MediaPlayer over the vgmstream-decoded .wav).
            var mp = new MusicPreviewPlayerV161();
            MediaPlayerBarV161 = mp;
            Action stopPlay = () => mp.StopAndClose();
            win.Closed += (s, e) => mp.Dispose();
            object[] preTracksV162 = null;
            bool fillingSeriesV190 = false;
            bool fastV2123 = SoundsScanCacheV2123.Active;   // v2.1.23: the tabs replace this list, so do not fill it
            Action refresh = () =>
            {
                if (fastV2123) return;
                list.Items.Clear();
                if (root.Length == 0) return;
                var preM = preTracksV162; preTracksV162 = null;
                tracks = preM != null ? (List<BgmTrackV1514>)preM[0] : MusicManagerV1514.ScanAllV190(root);
                if (series.Items.Count == 0)
                {
                    // v1.9.0: filling the series box must not re-enter refresh and list every track twice.
                    fillingSeriesV190 = true;
                    try { series.Items.Add("All series"); foreach (var sname in tracks.Select(t => t.Series).Distinct().OrderBy(x => x)) series.Items.Add(sname); series.SelectedIndex = 0; }
                    finally { fillingSeriesV190 = false; }
                }
                string f = (filter.Text ?? "").Trim();
                string ser = series.SelectedIndex > 0 ? Convert.ToString(series.SelectedItem) : "";
                foreach (var t in tracks)
                {
                    if (onlyConf.IsChecked == true && !t.InConflict) continue;
                    if (ser.Length > 0 && !string.Equals(t.Series, ser, StringComparison.OrdinalIgnoreCase)) continue;
                    if (f.Length > 0 && (t.SongName + " " + t.Series + " " + t.TrackId + " " + t.ModName + " " + t.TitleOverride).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var catEntry = BgmCatalogV1514.Lookup(t.TrackId);
                    string stageHint = catEntry != null && !string.IsNullOrWhiteSpace(catEntry.Stage) ? catEntry.Stage : null;
                    var rowPanel = new DockPanel { Tag = "MusicTrackRowV170" };
                    var thumb = ThumbFallbackV217.MakeMusicBox(t.ModPath, t.ModName, t.ModName, "", 40, 28, ThumbFallbackV217.StageForTrackV217(t));   // v2.1.7 thumbnail chain   // v1.7.1: only this mod's own preview image
                    ModThumbnailsV161.AttachPreview(thumb, win, t.Display());
                    DockPanel.SetDock(thumb, Dock.Left);
                    rowPanel.Children.Add(thumb);
                    if (!t.Enabled)
                    {
                        // v1.9.0: disabled tracks stay listed, dimmed like disabled stage mods.
                        thumb.Opacity = 0.55;
                        var badge = MakeDisabledBadgeV190();
                        DockPanel.SetDock(badge, Dock.Left);
                        rowPanel.Children.Add(badge);
                    }
                    var txt = ToolTextV1514(t.Display() + "   " + t.Series, 12.5, t.Enabled ? Brushes.White : Brushes.Gray);
                    txt.VerticalAlignment = VerticalAlignment.Center;
                    rowPanel.Children.Add(txt);
                    list.Items.Add(new ListBoxItem { Content = rowPanel, Tag = t, Foreground = Brushes.White });
                }
                var c = preM != null ? (List<string>)preM[1] : MusicManagerV1514.Conflicts(tracks).Concat(MusicManagerV1514.BinaryCollisions(root)).ToList();
                notes.Text = c.Count > 0 ? string.Join("\n", c) : "No music conflicts detected.";
                int offV190 = tracks.Count(t => !t.Enabled);
                status.Text = tracks.Count + " music track file(s): " + (tracks.Count - offV190) + " enabled, " + offV190 + " disabled. Catalog: " + BgmCatalogV1514.All().Count + " vanilla tracks.";
                if (revampMusicV216 != null) revampMusicV216.AfterRefresh();   // v2.1.6
            };
            Func<BgmTrackV1514> sel = () => { var li = list.SelectedItem as ListBoxItem; return li != null ? li.Tag as BgmTrackV1514 : null; };
            ComboBox arcMusicComboV166;
            top.Children.Insert(0, BuildArcWorkspaceBarV166(win, root, key => { preTracksV162 = null; fillingSeriesV190 = true; try { series.Items.Clear(); } finally { fillingSeriesV190 = false; } refresh(); }, out arcMusicComboV166));
            filter.TextChanged += (s, e) => refresh(); series.SelectionChanged += (s, e) => { if (!fillingSeriesV190) refresh(); }; onlyConf.Click += (s, e) => refresh();
            MusicRefreshForTestV190 = refresh;
            btns.Children.Add(ToolBtnV1514("Refresh", refresh));
            btns.Children.Add(ToolBtnV1514("Swap Slot…", () =>
            {
                var t = sel(); if (t == null) { status.Text = "Select a track first."; return; }
                string target = PromptSlotV1514(win, t.TrackId);
                if (string.IsNullOrEmpty(target)) return;
                target = BgmCatalogV1514.Normalize(target);
                if (!ConfirmV1514(win, "Swap track " + t.TrackId + " <-> " + target + " inside mod " + t.ModName + "?")) return;
                SdWriteGuardV162("Swapping music slot", () => { status.Text = MusicManagerV1514.SwapSlot(t.ModPath, t.RelInMod, t.TrackId, target); }); refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Edit Title…", () =>
            {
                var t = sel(); if (t == null) { status.Text = "Select a track first."; return; }
                string cur = MusicManagerV1514.ReadTitle(t.ModPath, t.TrackId) ?? t.SongName;
                string title = PromptTextV1514(win, "Song title shown in Smash for bgm_title_" + t.TrackId + " (saved only in this mod's msg_bgm+us_en.xmsbt):", cur);
                if (title == null) return;
                SdWriteGuardV162("Editing music title", () => { status.Text = MusicManagerV1514.WriteTitle(t.ModPath, t.TrackId, title); }); refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Info", () => { var t = sel(); if (t != null) status.Text = t.TrackId + ": " + Nus3ParserV1514.ParseFile(t.FilePath).Summary() + (t.HasBank ? " (+ .nus3bank)" : ""); }));
            // v1.6.2: shared by the Play button and double-clicking a track row.
            Action<BgmTrackV1514> playTrack = t =>
            {
                if (t == null) { status.Text = "Select a track first."; return; }
                stopPlay();   // switching tracks: stop + close the previous MediaPlayer and timer first
                mp.SetThumbnail(t.ModPath, t.ModName);
                if (!VgmstreamV1514.Installed)
                {
                    if (Program.SelfTestRunV1422) { status.Text = "vgmstream-cli not installed (download offered on first Play)."; return; }
                    if (!ConfirmV1514(win, "Audio preview needs vgmstream-cli, which is not bundled. Download the official vgmstream-win64.zip from GitHub (vgmstream/vgmstream) into tools/vgmstream/?")) return;
                    status.Text = DownloadVgmstreamV1514();
                    if (!VgmstreamV1514.Installed) return;
                }
                string wav = Path.Combine(Path.GetTempPath(), "sua_preview_" + Guid.NewGuid().ToString("N") + ".wav");
                string err;
                if (VgmstreamV1514.DecodeToWav(t.FilePath, wav, out err).Length == 0) { status.Text = err; return; }
                string label = t.TrackId + (string.IsNullOrEmpty(t.SongName) ? "" : " — " + t.SongName) + (string.IsNullOrEmpty(t.ModName) ? "" : " (" + t.ModName + ")");
                if (mp.Open(wav, label)) status.Text = "Playing preview of " + t.TrackId + " (1 loop, 3 s fade-out).";
                else status.Text = "Could not open the decoded preview audio.";
            };
            btns.Children.Add(ToolBtnV1514("Play", () => playTrack(sel())));
            btns.Children.Add(ToolBtnV1514("Stop", () => { stopPlay(); status.Text = "Stopped."; }));
            DockPanel.SetDock(mp.Bar, Dock.Bottom); body.Children.Insert(0, mp.Bar);   // first child docked Bottom = very bottom of the dialog
            // v1.6.2: single-click / selecting a row switches the player bar to that track (thumbnail, title, mod name)
            // and cues it paused; double-clicking switches to it and starts playing right away.
            int cueGenV162 = 0;
            BgmTrackV1514 cuedTrackV162 = null;
            Action<BgmTrackV1514> cueTrack = t =>
            {
                if (t == null) return;
                cueGenV162++;
                int gen = cueGenV162;
                cuedTrackV162 = t;
                stopPlay();   // stop any previous track first
                mp.SetThumbnail(t.ModPath, t.ModName);
                string label = t.TrackId + (string.IsNullOrEmpty(t.SongName) ? "" : " — " + t.SongName) + (string.IsNullOrEmpty(t.ModName) ? "" : " (" + t.ModName + ")");
                mp.NowPlayingText.Text = "Selected: " + label + " — press Play or double-click to play";
                status.Text = "Selected " + t.TrackId + (string.IsNullOrEmpty(t.ModName) ? "" : " (" + t.ModName + ")") + ". Press ▶ Play or double-click the row to play.";
                if (!VgmstreamV1514.Installed) return;   // cue metadata only; Play offers the vgmstream download
                string fp = t.FilePath;
                Task.Factory.StartNew(() =>
                {
                    string wav = Path.Combine(Path.GetTempPath(), "sua_preview_" + Guid.NewGuid().ToString("N") + ".wav");
                    string err = "";
                    try { if (VgmstreamV1514.DecodeToWav(fp, wav, out err).Length == 0) wav = ""; } catch { wav = ""; }
                    try
                    {
                        win.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (!win.IsLoaded || gen != cueGenV162 || wav.Length == 0)
                            {
                                try { if (wav.Length > 0 && File.Exists(wav)) File.Delete(wav); } catch { }
                                return;
                            }
                            mp.Cue(wav, label);
                        }));
                    }
                    catch { }
                });
            };
            list.SelectionChanged += (s, e) => { var t = sel(); if (t != null) cueTrack(t); };
            System.Windows.Input.MouseButtonEventHandler dblV162 = (s, e) =>
            {
                var src = e.OriginalSource as DependencyObject;
                ListBoxItem lbi = null;
                while (src != null && !(src is ListBoxItem))
                    src = (src is Visual || src is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(src) : LogicalTreeHelper.GetParent(src);
                lbi = src as ListBoxItem;
                if (lbi == null) return;
                lbi.IsSelected = true;
                var t = lbi.Tag as BgmTrackV1514;
                if (t == null) return;
                cueGenV162++;   // cancel any pending cue decode
                playTrack(t);
                e.Handled = true;
            };
            var itemStyleV162 = new Style(typeof(ListBoxItem), list.ItemContainerStyle);
            itemStyleV162.Setters.Add(new EventSetter(Control.MouseDoubleClickEvent, dblV162));
            itemStyleV162.Setters.Add(new EventSetter(UIElement.MouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler((s, e) => { if (e.ClickCount == 2) dblV162(s, e); })));
            list.ItemContainerStyle = itemStyleV162;
            list.AddHandler(Control.MouseDoubleClickEvent, dblV162, true);
            list.AddHandler(UIElement.MouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler((s, e) => { if (e.ClickCount == 2) dblV162(s, e); }), true);
            list.ToolTip = "Click a track to select it in the player bar; double-click a track to play it.";
            MusicCueForTestV162 = cueTrack; MusicPlayForTestV162 = playTrack;
            // v1.6.2: open instantly; scan the music tracks on a background thread after the window is rendered.
            if (fastV2123) win.Tag = "ToolLoadV162:pending";
            else if (root.Length > 0)
            {
                LoadAfterRenderV162(win, status, "Loading…", () =>
                {
                    status.Text = "Loading…";
                    RunToolWorkAsyncV162(win, () =>
                    {
                        var tr = MusicManagerV1514.ScanAllV190(root);
                        var cf = MusicManagerV1514.Conflicts(tr).Concat(MusicManagerV1514.BinaryCollisions(root)).ToList();
                        return new object[] { tr, cf };
                    }, res =>
                    {
                        preTracksV162 = res;
                        refresh();
                        win.Tag = "ToolLoadV162:ready";
                    }, ex => { status.Text = "Could not load music tracks: " + ex.Message; win.Tag = "ToolLoadV162:ready"; });
                });
            }
            else win.Tag = "ToolLoadV162:ready";
            // v2.1.6 (Eric): Smash Music Tracks revamp - Gallery / Details, state filter, cards with Enabled / Disabled pills, details pane, context menu.
            Func<ListBoxItem, BgmTrackV1514> trackOfV216 = li => li == null ? null : li.Tag as BgmTrackV1514;
            revampMusicV216 = new ToolRevampHostV216(true, win, body, list, status, () => refresh(),
                () =>
                {
                    var t = trackOfV216(list.SelectedItem as ListBoxItem);
                    if (t == null) { status.Text = "Select a track first."; return; }
                    SdWriteGuardV162("Toggling music mod", () => { status.Text = WorkspaceStateV217.ToggleWithConflictWarningV2116(win, root, t.ModPath, t.ModName, t.Enabled, null); });
                    preTracksV162 = null;
                    refresh();
                },
                () =>
                {
                    var li = list.SelectedItem as ListBoxItem;
                    var t = trackOfV216(li);
                    if (t == null) { status.Text = "Select a track first."; return; }
                    Border tb = null;
                    var row = li.Content as DockPanel;
                    if (row != null) tb = row.Children.OfType<Border>().FirstOrDefault(x => Convert.ToString(x.Tag).StartsWith("MusicTrackThumbV170"));
                    ImageSource src = tb != null ? ModThumbnailsV161.ExtractImageSource(tb) : null;
                    if (src == null) { status.Text = "No preview artwork for " + t.TrackId + "."; return; }
                    ImageLightbox.Show(win, t.Display(), "", src);
                },
                li =>
                {
                    var t = trackOfV216(li);
                    if (t == null) return "";
                    return !string.IsNullOrEmpty(t.FilePath) && File.Exists(t.FilePath) ? t.FilePath : t.ModPath;
                },
                li =>
                {
                    var t = trackOfV216(li);
                    if (t == null) return null;
                    return ThumbFallbackV217.MakeMusicBox(t.ModPath, t.ModName, t.ModName, "", 160, 90, ThumbFallbackV217.StageForTrackV217(t));   // v2.1.7 thumbnail chain
                });
            revampMusicV216.Bridge = MakeToolBridgeV217(root, win, true);   // v2.1.7
            revampMusicV216.Bridge.IsPlaying = () => mp.IsOpenForTest && !mp.IsPausedForTest;
            revampMusicV216.Bridge.PlayStop = () =>
            {
                if (mp.IsOpenForTest && !mp.IsPausedForTest) { stopPlay(); status.Text = "Stopped."; return; }
                playTrack(sel());
            };
            ToolRevampHostV216.FastPendingV2123 = fastV2123;
            try { revampMusicV216.Build(top, btns); } finally { ToolRevampHostV216.FastPendingV2123 = false; }
            MusicRevampForTestV216 = revampMusicV216;
            refresh();
            AddSoundsTabsV217(win, body, root);   // v2.1.7: Music + Sound Effects tabs
            if (ftpThumbsV225) win.Loaded += (s225, e225) => FtpSoundEditV223.StartThumbsV225(win);   // v2.2.5: background thumbnails
            return win;
        }

        string DownloadVgmstreamV1514()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string json;
                json = GitHubApiCacheV169.GetString(VgmstreamV1514.ReleaseApi);   // v1.6.9
                string url = VgmstreamV1514.FindWin64Asset(json);
                if (url.Length == 0) return "Could not find vgmstream-win64.zip in the latest vgmstream release.";
                string dir = VgmstreamV1514.ToolsDir(); Directory.CreateDirectory(dir);
                string zip = Path.Combine(dir, "vgmstream-win64.zip");
                using (var wc = new WebClient()) { wc.Headers[HttpRequestHeader.UserAgent] = "SwitchModsAutoUpdater"; wc.DownloadFile(url, zip); }
                string extractErr;
                if (!ArchiveExtractV1761.TryExtract(zip, dir, out extractErr))
                    return "vgmstream download failed: " + extractErr;
                File.Delete(zip);
                return VgmstreamV1514.Installed ? "vgmstream-cli installed in tools/vgmstream/." : "vgmstream-cli.exe was not found in the downloaded archive.";
            }
            catch (Exception ex) { return "vgmstream download failed: " + ex.Message; }
        }

        internal string PromptTextV1514(Window owner, string msg, string initial)
        {
            if (TextPromptOverrideForTestV1514 != null) return TextPromptOverrideForTestV1514;
            var w = new Window { Title = "Edit", Width = 460, Height = 180, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)) };
            var sp = new StackPanel { Margin = new Thickness(14) };
            sp.Children.Add(ToolTextV1514(msg));
            var tb = new TextBox { Text = initial ?? "" }; sp.Children.Add(tb);
            string result = null;
            var ok = MakeButton("OK", true, (s, e) => { result = tb.Text; w.DialogResult = true; });
            ok.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(ok);
            w.Content = sp; w.ShowDialog();
            return result;
        }
        public static string TextPromptOverrideForTestV1514;

        // ---------- 8. Sysmodules ----------
        public Window BuildSysmoduleDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Sysmodule RAM Budget & boot2.flag", 760, 560, out body);
            var bar = new ProgressBar { Height = 18, Minimum = 0, Maximum = SysmoduleManagerV1514.SafeCeilingMb * 1.5, Margin = new Thickness(0, 4, 0, 4) };
            var head = ToolTextV1514("");
            var hp = new StackPanel(); hp.Children.Add(head); hp.Children.Add(bar);
            DockPanel.SetDock(hp, Dock.Top); body.Children.Add(hp);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var panel = new StackPanel(); body.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            string root = ToolRootOrWarnV1514(status);
            Action rebuild = null;
            rebuild = () =>
            {
                panel.Children.Clear();
                if (root.Length == 0) return;
                var mods = SysmoduleManagerV1514.List(root);
                double used = SysmoduleManagerV1514.UsedMb(mods);
                bar.Value = Math.Min(bar.Maximum, used);
                bar.Foreground = used > SysmoduleManagerV1514.SafeCeilingMb ? Brushes.OrangeRed : new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                head.Text = "Estimated sysmodule RAM in use: " + used.ToString("0.0") + " MB of ~" + SysmoduleManagerV1514.SafeCeilingMb.ToString("0") + " MB safe budget" + (used > SysmoduleManagerV1514.SafeCeilingMb ? "  — WARNING: too many background modules may cause boot or Smash crashes." : "");
                foreach (var m in mods)
                {
                    var mm = m;
                    var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    var tg = ToolBtnV1514(mm.Enabled ? "Disable" : "Enable", () =>
                    {
                        if (!mm.Enabled)
                        {
                            string warn = SysmoduleManagerV1514.BudgetWarning(SysmoduleManagerV1514.List(root), mm);
                            if (warn.Length > 0 && !ConfirmV1514(win, warn)) return;
                        }
                        if (!ConfirmV1514(win, (mm.Enabled ? "Disable " : "Enable ") + mm.Name + " (" + mm.Tid + ")?")) return;
                        SdWriteGuardV162("Toggling sysmodule", () => { status.Text = SysmoduleManagerV1514.SetEnabled(root, mm.Tid, !mm.Enabled); });
                        rebuild();
                    });
                    DockPanel.SetDock(tg, Dock.Right); row.Children.Add(tg);
                    row.Children.Add(ToolTextV1514((mm.Enabled ? "● " : "○ ") + mm.Name + "  [" + mm.Tid + "]  ~" + mm.EstRamMb.ToString("0.0") + " MB  " + (mm.Enabled ? "enabled" : "disabled") + (mm.Detail.Length > 0 ? "  " + mm.Detail : ""), 12.5, mm.Enabled ? Brushes.White : Brushes.Gray));
                    panel.Children.Add(row);
                }
                if (mods.Count == 0) panel.Children.Add(ToolTextV1514("No sysmodules found in atmosphere/contents."));
            };
            // v1.6.2: open instantly, then load after the window is rendered.
            if (root.Length > 0) LoadAfterRenderV162(win, status, "Loading…", () => { rebuild(); win.Tag = "ToolLoadV162:ready"; });
            else win.Tag = "ToolLoadV162:ready";
            return win;
        }

        // ---------- 9. Hekate editor ----------
        public Window BuildHekateDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Hekate Boot Menu Editor", 720, 560, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var cfg = new WrapPanel();
            var autoboot = new ComboBox { Width = 220, Margin = new Thickness(4, 0, 12, 4) };
            var bootwait = new TextBox { Width = 50, Margin = new Thickness(4, 0, 12, 4) };
            cfg.Children.Add(ToolTextV1514("Default (autoboot):")); cfg.Children.Add(autoboot);
            cfg.Children.Add(ToolTextV1514("bootwait (s):")); cfg.Children.Add(bootwait);
            DockPanel.SetDock(cfg, Dock.Top); body.Children.Add(cfg);
            var btns = new WrapPanel(); DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);
            string root = ToolRootOrWarnV1514(status);
            HekateIniV1514 ini = new HekateIniV1514();   // v1.6.2: loaded after the window is rendered
            Action fill = null;
            fill = () =>
            {
                int keep = list.SelectedIndex;
                list.Items.Clear(); autoboot.Items.Clear(); autoboot.Items.Add("0 — show boot menu");
                var boots = ini.BootEntries;
                for (int i = 0; i < boots.Count; i++) { list.Items.Add((i + 1) + ". " + boots[i].Label + "   [" + boots[i].Header + "]"); autoboot.Items.Add((i + 1) + " — " + boots[i].Label); }
                autoboot.SelectedIndex = Math.Max(0, Math.Min(boots.Count, ini.Autoboot));
                bootwait.Text = ini.Bootwait.ToString();
                if (keep >= 0 && keep < list.Items.Count) list.SelectedIndex = keep;
            };
            btns.Children.Add(ToolBtnV1514("Move Up", () => { if (list.SelectedIndex >= 0) { int i = list.SelectedIndex; ini.MoveEntry(i, -1); fill(); list.SelectedIndex = Math.Max(0, i - 1); } }));
            btns.Children.Add(ToolBtnV1514("Move Down", () => { if (list.SelectedIndex >= 0) { int i = list.SelectedIndex; ini.MoveEntry(i, 1); fill(); list.SelectedIndex = Math.Min(list.Items.Count - 1, i + 1); } }));
            btns.Children.Add(ToolBtnV1514("Rename…", () =>
            {
                int i = list.SelectedIndex; if (i < 0) return;
                string n = PromptTextV1514(win, "New label for this boot entry:", ini.BootEntries[i].Label);
                if (string.IsNullOrEmpty(n)) return;
                ini.RenameEntry(i, n); fill();
            }));
            btns.Children.Add(ToolBtnV1514("Save (backs up .bak)", () =>
            {
                if (root.Length == 0) return;
                if (!ConfirmV1514(win, "Save changes to bootloader/hekate_ipl.ini? The current file is backed up as hekate_ipl.ini.bak.")) return;
                ini.Autoboot = Math.Max(0, autoboot.SelectedIndex);
                int bw; if (int.TryParse(bootwait.Text.Trim(), out bw)) ini.Bootwait = bw;
                SdWriteGuardV162("Saving Hekate boot menu", () => { status.Text = HekateEditorV1514.Save(root, ini); });
            }));
            fill();
            if (root.Length > 0)
                LoadAfterRenderV162(win, status, "Loading…", () =>
                {
                    ini = HekateEditorV1514.Load(root);
                    fill();
                    status.Text = !File.Exists(HekateEditorV1514.IniPath(root)) ? "bootloader/hekate_ipl.ini not found." : "";
                    win.Tag = "ToolLoadV162:ready";
                });
            else win.Tag = "ToolLoadV162:ready";
            return win;
        }

        // ---------- 10. Wi-Fi Safe Mode ----------
        public Window BuildWifiSafeDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Wi-Fi Safe Mode", 680, 480, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var toggle = ToolBtnV1514("", () => { }); DockPanel.SetDock(toggle, Dock.Bottom); body.Children.Add(toggle);
            var list = ToolListV1514(); body.Children.Add(list);
            string root = ToolRootOrWarnV1514(status);
            Action fill = null;
            fill = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) return;
                bool active = WifiSafeModeV1514.IsActive(root);
                if (active)
                {
                    list.Items.Add("Wi-Fi Safe Mode is ON. The previous loadout snapshot is saved.");
                    toggle.Content = "Restore Previous Loadout";
                }
                else
                {
                    var items = WifiSafeModeV1514.FindUnsafe(root);
                    list.Items.Add(items.Count + " gameplay-altering / non-Wi-Fi-safe item(s) would be disabled:");
                    foreach (var it in items) list.Items.Add("  • " + it.Name + " — " + it.Reason);
                    toggle.Content = "Turn On Wi-Fi Safe Mode";
                }
            };
            toggle.Click += (s, e) =>
            {
                if (root.Length == 0) return;
                bool active = WifiSafeModeV1514.IsActive(root);
                if (!ConfirmV1514(win, active ? "Restore the exact loadout saved before Wi-Fi Safe Mode?" : "Disable gameplay-altering mods and non-Wi-Fi-safe plugins now? Cosmetics and music stay enabled.")) return;
                bool act0 = active;
                SdWriteGuardV162("Wi-Fi Safe Mode", () => { status.Text = act0 ? WifiSafeModeV1514.Restore(root) : WifiSafeModeV1514.Enable(root); });
                fill();
            };
            ComboBox arcWifiComboV166;
            var wifiTopV166 = BuildArcWorkspaceBarV166(win, root, key => fill(), out arcWifiComboV166);
            DockPanel.SetDock(wifiTopV166, Dock.Top); body.Children.Insert(0, wifiTopV166);
            if (root.Length > 0) LoadAfterRenderV162(win, status, "Loading…", () => { fill(); win.Tag = "ToolLoadV162:ready"; });
            else win.Tag = "ToolLoadV162:ready";
            return win;
        }

        // ---------- 11. Album ----------
        public Window BuildAlbumDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Import Screenshots & Clips", 760, 520, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel(); DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);
            string root = ToolRootOrWarnV1514(status);
            string dest = "";
            var items = new List<AlbumItemV1514>();
            Action fill = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) return;
                items = AlbumImporterV1514.Scan(root, dest);
                foreach (var g in items.GroupBy(i => i.GameName + " / " + i.Date))
                    list.Items.Add(g.Key + " — " + g.Count(i => i.Kind == "screenshot") + " screenshot(s), " + g.Count(i => i.Kind == "clip") + " clip(s), " + StorageReportV1514.Fmt(g.Sum(i => i.Size)) + (dest.Length > 0 ? ", " + g.Count(i => i.AlreadyImported) + " already imported" : ""));
                status.Text = items.Count + " album file(s) found." + (dest.Length > 0 ? " Destination: " + dest : " Choose a PC folder to import into.");
            };
            btns.Children.Add(ToolBtnV1514("Choose PC Folder…", () =>
            {
                using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose where to import screenshots and clips", ShowNewFolderButton = true })
                    if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK) { dest = fb.SelectedPath; fill(); }
            }));
            btns.Children.Add(ToolBtnV1514("Import New Files", () =>
            {
                if (dest.Length == 0) { status.Text = "Choose a PC folder first."; return; }
                SdWriteGuardV162("Importing album files", () => { status.Text = AlbumImporterV1514.Import(dest, items); }); fill();
            }));
            // v1.6.2: open instantly; scan only when the user clicks Run Scan.
            var runAlbum = ProminentRunButtonV162(ToolBtnV1514("Run Scan", () =>
            {
                if (root.Length == 0) { ToolRootOrWarnV1514(status); return; }
                status.Text = "Scanning…";
                string d0 = dest;
                RunToolWorkAsyncV162(win, () => AlbumImporterV1514.Scan(root, d0), its =>
                {
                    items = its;
                    list.Items.Clear();
                    foreach (var g in items.GroupBy(i => i.GameName + " / " + i.Date))
                        list.Items.Add(g.Key + " — " + g.Count(i => i.Kind == "screenshot") + " screenshot(s), " + g.Count(i => i.Kind == "clip") + " clip(s), " + StorageReportV1514.Fmt(g.Sum(i => i.Size)) + (dest.Length > 0 ? ", " + g.Count(i => i.AlreadyImported) + " already imported" : ""));
                    status.Text = items.Count + " album file(s) found." + (dest.Length > 0 ? " Destination: " + dest : " Choose a PC folder to import into.");
                    win.Tag = "ToolLoadV162:ready";
                }, ex => { status.Text = "Scan failed: " + ex.Message; });
            }), "AlbumRunScanV162");
            btns.Children.Insert(0, runAlbum);
            if (root.Length > 0) status.Text = "Click 'Run Scan' to scan the Album folder on your SD card.";
            win.Tag = "ToolLoadV162:idle";
            return win;
        }
    }

    // v1.6.1: built-in media player bar for Smash Music Track Manager previews.
    public sealed class MusicPreviewPlayerV161 : IDisposable
    {
        public const double DefaultVolume = 0.85;
        public readonly Border Bar;
        public readonly Button PlayPauseButton, StopButton, RewindButton, ForwardButton;
        public readonly Slider SeekSlider, VolumeSlider;
        public readonly TextBlock NowPlayingText, TimeText;
        MediaPlayer media;
        DispatcherTimer timer;
        // v2.1.20: hooks for the per-mod sound view.
        public Action EndedV2120;
        public Action PlayWhenIdleV2120;
        bool keepFileV2120;
        string wavPath = "";
        bool dragging, paused, ended;
        public bool IsOpenForTest { get { return media != null; } }
        public bool TimerRunningForTest { get { return timer != null && timer.IsEnabled; } }
        public string CurrentWavForTest { get { return wavPath; } }
        public bool IsPausedForTest { get { return paused; } }
        public TimeSpan PositionForTest { get { try { return media != null ? media.Position : TimeSpan.Zero; } catch { return TimeSpan.Zero; } } }

        static readonly Brush Fg = Brushes.White;
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));

        public MusicPreviewPlayerV161()
        {
            var root = new DockPanel { LastChildFill = true };
            BuildThumbV161(root);   // v1.6.1: square mod thumbnail on the left
            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(controls, Dock.Left);
            PlayPauseButton = Btn("", "MusicPlayerPlayPauseV161", "Play");
            SoundPlayerIconsV2117.StyleTransportV2121(PlayPauseButton, SoundPlayerIconsV2117.PlayIcon(18), true, false);
            RewindButton = Btn("", "MusicPlayerRewindV161", "Rewind 5 seconds");
            SoundPlayerIconsV2117.StyleTransportV2121(RewindButton, SoundPlayerIconsV2117.IconLabelV2121(SoundPlayerIconsV2117.RewindIcon(12), "-5s", false, null), false, true);
            ForwardButton = Btn("", "MusicPlayerForwardV161", "Skip forward 5 seconds");
            SoundPlayerIconsV2117.StyleTransportV2121(ForwardButton, SoundPlayerIconsV2117.IconLabelV2121(SoundPlayerIconsV2117.ForwardIcon(12), "+5s", true, null), false, true);
            StopButton = Btn("", "MusicPlayerStopV161", "Stop the preview and reset to the start");
            SoundPlayerIconsV2117.StyleTransportV2121(StopButton, SoundPlayerIconsV2117.IconLabelV2121(SoundPlayerIconsV2117.StopIcon(11), "Stop", false, null), false, true);
            controls.Children.Add(PlayPauseButton);
            controls.Children.Add(RewindButton);
            controls.Children.Add(ForwardButton);
            controls.Children.Add(StopButton);
            root.Children.Add(controls);

            var vol = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(vol, Dock.Right);
            // v2.1.21: one shared, remembered volume / mute state and a vector mute button on every player.
            MuteButtonV2121 = new Button { Tag = "SoundPlayerMuteV2117", ToolTip = "Mute / unmute", Cursor = System.Windows.Input.Cursors.Hand };
            SoundPlayerIconsV2117.StyleTransportV2121(MuteButtonV2121, SoundPlayerIconsV2117.VolumeIcon(15, MediaVolumeV2121.Muted), false, false);
            mutedV2121 = shownMuteV2121 = MediaVolumeV2121.Muted;
            MuteButtonV2121.Click += (s, e) => MediaVolumeV2121.Set(VolumeSlider.Value <= 0.01 && mutedV2121 ? DefaultVolume : VolumeSlider.Value, !mutedV2121);
            vol.Children.Add(MuteButtonV2121);
            VolumeSlider = MediaVolumeV2121.MakeSlider(DefaultVolume, 90, "Preview volume");
            VolumeSlider.Tag = "MusicPlayerVolumeV161";
            vol.Children.Add(VolumeSlider);
            root.Children.Add(vol);

            TimeText = new TextBlock { Text = "0:00 / 0:00", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), MinWidth = 78, Tag = "MusicPlayerTimeV161" };
            DockPanel.SetDock(TimeText, Dock.Right);
            root.Children.Add(TimeText);

            var mid = new DockPanel { Margin = new Thickness(10, 0, 0, 0) };
            NowPlayingText = new TextBlock { Text = "Now Playing: (nothing)", Foreground = Fg, TextTrimming = TextTrimming.CharacterEllipsis, Tag = "MusicPlayerNowPlayingV161" };
            DockPanel.SetDock(NowPlayingText, Dock.Top);
            mid.Children.Add(NowPlayingText);
            SeekSlider = new Slider { Minimum = 0, Maximum = 1, Value = 0, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true, ToolTip = "Drag or click to seek", Tag = "MusicPlayerSeekV161" };
            mid.Children.Add(SeekSlider);
            root.Children.Add(mid);

            Bar = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2C)), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 8, 0, 0), Child = root, Tag = "MusicPlayerBarV161" };

            PlayPauseButton.Click += (s, e) => TogglePlayPause();
            StopButton.Click += (s, e) => StopPlayback();
            RewindButton.Click += (s, e) => Skip(-5);
            ForwardButton.Click += (s, e) => Skip(5);
            VolumeSlider.ValueChanged += (s, e) =>
            {
                if (volSyncingV2121) return;
                MediaVolumeV2121.Set(VolumeSlider.Value, VolumeSlider.Value > 0 ? false : mutedV2121);
                ApplyVolumeV2121();
            };
            volSyncV2121 = ApplyVolumeV2121;
            MediaVolumeV2121.Subscribe(volSyncV2121);

            SeekSlider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent, new System.Windows.Controls.Primitives.DragStartedEventHandler((s, e) => { dragging = true; }));
            SeekSlider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent, new System.Windows.Controls.Primitives.DragCompletedEventHandler((s, e) => { dragging = false; SeekTo(SeekSlider.Value); }));
            SeekSlider.PreviewMouseLeftButtonUp += (s, e) => { if (!dragging) SeekTo(SeekSlider.Value); };   // click-to-seek
            SeekSlider.ValueChanged += (s, e) => { if (dragging) UpdateTimeText(TimeSpan.FromSeconds(SeekSlider.Value), Duration()); };
            UpdateButtons();
        }

        Button Btn(string text, string tag, string tip)
        {
            return new Button { Content = text, Tag = tag, ToolTip = tip, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 0), Foreground = Fg, Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38)), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand };
        }

        public static string Fmt(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return ((int)t.TotalMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + t.Seconds.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        TimeSpan Duration()
        {
            try { if (media != null && media.NaturalDuration.HasTimeSpan) return media.NaturalDuration.TimeSpan; } catch { }
            return TimeSpan.Zero;
        }

        // Opens a decoded wav and starts playing it. Any previous media/timer is stopped and closed first.
        // Plays a file owned by the caller (cached decode); StopAndClose leaves it on disk.
        public bool OpenKeptV2120(string wav, string label)
        {
            bool ok = Open(wav, label);
            keepFileV2120 = ok;
            return ok;
        }

        public bool IsPlayingV2120 { get { return media != null && !paused && !ended; } }

        public void SetSourceV2120(ImageSource src)
        {
            ThumbImage.Source = src;
            ThumbCenterCropV185.ApplyShift(ThumbImage);
            ThumbFallback.Visibility = src == null ? Visibility.Visible : Visibility.Collapsed;
            ThumbBox.ToolTip = src != null ? "Mod thumbnail" : "No mod thumbnail - showing music cover";
        }

        public bool Open(string wav, string label)
        {
            StopAndClose();
            keepFileV2120 = false;
            try
            {
                if (string.IsNullOrEmpty(wav) || !File.Exists(wav)) return false;
                wavPath = wav;
                media = new MediaPlayer { Volume = VolumeSlider.Value, IsMuted = mutedV2121 };
                media.MediaOpened += (s, e) =>
                {
                    var d = Duration();
                    SeekSlider.Maximum = Math.Max(0.1, d.TotalSeconds);
                    UpdateTimeText(media != null ? media.Position : TimeSpan.Zero, d);
                };
                var thisMediaV2120 = media;
                media.MediaEnded += (s, e) => { ended = true; paused = false; try { media.Pause(); media.Position = TimeSpan.Zero; } catch { } SeekSlider.Value = 0; UpdateTimeText(TimeSpan.Zero, Duration()); UpdateButtons();
                var nextV2120 = EndedV2120;
                if (nextV2120 != null) Bar.Dispatcher.BeginInvoke(new Action(() => { if (ReferenceEquals(thisMediaV2120, media) && ended && nextV2120 == EndedV2120) nextV2120(); }));
            };
                media.MediaFailed += (s, e) => { StopAndClose(); NowPlayingText.Text = "Now Playing: (could not play preview)"; };
                media.Open(new Uri(wav));
                media.Play();
                paused = false; ended = false;
                NowPlayingText.Text = "Now Playing: " + (label ?? Path.GetFileName(wav));
                timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
                timer.Tick += (s, e) => Tick();
                timer.Start();
                UpdateButtons();
                return true;
            }
            catch { StopAndClose(); return false; }
        }

        void Tick()
        {
            try
            {
                if (media == null || dragging) return;
                var d = Duration();
                if (d > TimeSpan.Zero && Math.Abs(SeekSlider.Maximum - d.TotalSeconds) > 0.05) SeekSlider.Maximum = d.TotalSeconds;
                SeekSlider.Value = Math.Min(SeekSlider.Maximum, media.Position.TotalSeconds);
                UpdateTimeText(media.Position, d);
            }
            catch { }
        }

        void UpdateTimeText(TimeSpan pos, TimeSpan dur) { TimeText.Text = Fmt(pos) + " / " + Fmt(dur); }

        // v2.1.21: every play-state change (open, play/pause, seek, cue, stop, end, failure) lands here and
        // swaps only the vector icon. Text used to be written back into the 34 px button and was clipped.
        void UpdateButtons()
        {
            ShowPlayStateV2121(ShowsPlayingV2121);
        }

        bool shownPlayingV2121, simulatedPlayingV2121;
        public Action StateChangedV2121;
        public bool ShowsPlayingV2121 { get { return simulatedPlayingV2121 || IsPlayingV2120; } }
        internal void SimulatePlayingForTestV2121(bool on) { simulatedPlayingV2121 = on; UpdateButtons(); }

        void ShowPlayStateV2121(bool playing)
        {
            if (playing != shownPlayingV2121 || !(PlayPauseButton.Content is System.Windows.Shapes.Path))
            {
                shownPlayingV2121 = playing;
                PlayPauseButton.Content = playing ? SoundPlayerIconsV2117.PauseIcon(18) : SoundPlayerIconsV2117.PlayIcon(18);
            }
            PlayPauseButton.ToolTip = playing ? "Pause" : "Play";
            System.Windows.Automation.AutomationProperties.SetName(PlayPauseButton, playing ? "Pause" : "Play");
            var h = StateChangedV2121;
            if (h != null) { try { h(); } catch { } }
        }

        public readonly Button MuteButtonV2121;
        bool mutedV2121, shownMuteV2121, volSyncingV2121;
        readonly Action volSyncV2121;
        public bool IsMutedV2121 { get { return mutedV2121; } }

        void ApplyVolumeV2121()
        {
            if (!Bar.Dispatcher.CheckAccess()) { Bar.Dispatcher.BeginInvoke(new Action(ApplyVolumeV2121)); return; }
            volSyncingV2121 = true;
            try
            {
                mutedV2121 = MediaVolumeV2121.Muted;
                VolumeSlider.Value = MediaVolumeV2121.Volume(VolumeSlider.Value);
                if (shownMuteV2121 != mutedV2121) { shownMuteV2121 = mutedV2121; MuteButtonV2121.Content = SoundPlayerIconsV2117.VolumeIcon(15, mutedV2121); }
                MuteButtonV2121.ToolTip = mutedV2121 ? "Unmute" : "Mute / unmute";
                if (media != null) { media.Volume = VolumeSlider.Value; media.IsMuted = mutedV2121; }
            }
            catch { }
            finally { volSyncingV2121 = false; }
        }

        public void TogglePlayPause()
        {
            if (media == null) { if (PlayWhenIdleV2120 != null) PlayWhenIdleV2120(); return; }
            try
            {
                if (!paused && !ended) { media.Pause(); paused = true; }
                else { if (ended) { media.Position = TimeSpan.Zero; ended = false; } media.Play(); paused = false; }
            }
            catch { }
            UpdateButtons();
        }

        public void SeekTo(double seconds)
        {
            if (media == null) return;
            try
            {
                var d = Duration();
                double max = d > TimeSpan.Zero ? d.TotalSeconds : Math.Max(0, seconds);
                seconds = Math.Max(0, Math.Min(max, seconds));
                media.Position = TimeSpan.FromSeconds(seconds);
                ended = false;
                SeekSlider.Value = seconds;
                if (shownPlayingV2121 != IsPlayingV2120) UpdateButtons();
                UpdateTimeText(media.Position, d);
            }
            catch { }
        }

        // Rewind / fast-forward by delta seconds, clamped to [0, NaturalDuration].
        public void Skip(double delta)
        {
            if (media == null) return;
            double cur;
            try { cur = media.Position.TotalSeconds; } catch { return; }
            SeekTo(cur + delta);
        }

        // v1.6.2: load a decoded wav paused at the start (cued) without playing it.
        public bool Cue(string wav, string label)
        {
            if (!Open(wav, label)) return false;
            try { media.Pause(); } catch { }
            paused = true; ended = false;
            NowPlayingText.Text = "Selected: " + (label ?? Path.GetFileName(wav)) + " — press Play or double-click to play";
            UpdateButtons();
            return true;
        }
        public bool IsCuedPausedForTestV162 { get { return media != null && paused; } }

        // Stop: pause and go back to the start, keeping the track loaded so Play restarts it.
        public void StopPlayback()
        {
            if (media == null) return;
            try { media.Pause(); media.Position = TimeSpan.Zero; } catch { }
            paused = true; ended = false;
            SeekSlider.Value = 0;
            UpdateTimeText(TimeSpan.Zero, Duration());
            UpdateButtons();
        }

        // Stop + close the MediaPlayer, stop the timer, and delete the temporary decoded wav.
        public void StopAndClose()
        {
            simulatedPlayingV2121 = false;
            try { if (timer != null) timer.Stop(); } catch { }
            timer = null;
            try { if (media != null) { media.Stop(); media.Close(); } } catch { }
            media = null;
            paused = false; ended = false;
            // v2.1.20: only ever delete our own temp files, never audio inside a mod folder.
            try { if (!keepFileV2120 && wavPath.Length > 0 && File.Exists(wavPath) && IsOwnTempV2120(wavPath)) File.Delete(wavPath); } catch { }
            keepFileV2120 = false;
            wavPath = "";
            try { SeekSlider.Value = 0; UpdateTimeText(TimeSpan.Zero, TimeSpan.Zero); NowPlayingText.Text = "Now Playing: (nothing)"; UpdateButtons(); } catch { }
        }


        static bool IsOwnTempV2120(string p)
        {
            string full = Path.GetFullPath(p);
            string low = full.Replace('/', '\\').ToLowerInvariant();
            if (low.Contains("\\ultimate\\mods\\") || low.Contains("\\ultimate\\disabled_mods\\")) return false;
            return full.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase);
        }

        // v1.6.1: square mod thumbnail / cover art on the left of the Now Playing bar.
        public Border ThumbBox;
        public Image ThumbImage;
        public TextBlock ThumbFallback;
        public string ThumbPathForTest = "";
        public bool ShowingFallbackForTest { get { return ThumbImage == null || ThumbImage.Source == null; } }

        void BuildThumbV161(DockPanel root)
        {
            ThumbImage = new Image { Stretch = Stretch.UniformToFill, Tag = "MusicPlayerThumbImageV161" };
            ThumbCenterCropV185.Center(ThumbImage);   // v1.8.5
            ThumbFallback = new TextBlock { Text = "♪", FontSize = 26, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Tag = "MusicPlayerThumbFallbackV161" };
            var g = new Grid();
            g.Children.Add(ThumbFallback);
            g.Children.Add(ThumbImage);
            var grad = new LinearGradientBrush(Color.FromRgb(0x1B, 0x2A, 0x4A), Color.FromRgb(0x3B, 0x5B, 0xDB), 45.0);
            ThumbBox = new Border
            {
                Width = 56, Height = 56, CornerRadius = new CornerRadius(8), Background = grad, ClipToBounds = true,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x41, 0x55)), BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0), Child = g, Tag = "MusicPlayerThumbV161", ToolTip = "Mod thumbnail"
            };
            ThumbBox.SizeChanged += (s, e) => { ThumbBox.Clip = new RectangleGeometry(new Rect(0, 0, ThumbBox.ActualWidth, ThumbBox.ActualHeight), 8, 8); };
            ModThumbnailsV161.AttachPreview(ThumbBox, null, "Music track preview", () => ThumbImage != null ? ThumbImage.Source : null, () => NowPlayingText != null ? NowPlayingText.Text : "Music track preview");
            DockPanel.SetDock(ThumbBox, Dock.Left);
            root.Children.Add(ThumbBox);
        }

        // Shows the mod's thumbnail (loaded fully into memory, never locking the file), or the ♪ fallback tile.
        public void SetThumbnail(string modDir, string modName)
        {
            string path = ModThumbnailsV161.ResolveMusicThumbV171(modDir, modName);   // v1.7.1: own preview only, same as the track rows
            BitmapSource bmp = path.Length > 0 ? ModThumbnailsV161.LoadNoLock(path) : null;
            ThumbImage.Source = bmp;
            ThumbCenterCropV185.ApplyShift(ThumbImage);   // v1.8.5: re-center after the cover art changes
            ThumbFallback.Visibility = bmp == null ? Visibility.Visible : Visibility.Collapsed;
            ThumbPathForTest = bmp != null ? path : "";
            ThumbBox.ToolTip = bmp != null ? "Mod thumbnail: " + Path.GetFileName(path) : "No mod thumbnail — showing music cover";
        }

        public void Dispose() { StateChangedV2121 = null; StopAndClose(); MediaVolumeV2121.Unsubscribe(volSyncV2121); }
    }

    // v1.6.1: shared mod thumbnail resolver for the Music player bar, Fighter Slot Grid and Stage Mod Manager.
    // Loads images fully into memory (BitmapCacheOption.OnLoad) so files on the SD card are never locked.
    public static partial class ModThumbnailsV161
    {
        static readonly Dictionary<string, BitmapSource> decodedCacheV17129 =
            new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        public static BitmapSource LoadNoLock(string path)
        {
            try
            {
                // v1.7.129: decoded-bitmap memory cache -- full/compact
                // gallery + menu share one decode per file version.
                string memKey = null;
                try
                {
                    var fi29 = new FileInfo(path);
                    if (fi29.Exists) memKey = path.ToLowerInvariant() + "|" + fi29.Length + "|" + fi29.LastWriteTimeUtc.Ticks;
                }
                catch { }
                if (memKey != null)
                    lock (decodedCacheV17129)
                    {
                        BitmapSource hit29;
                        if (decodedCacheV17129.TryGetValue(memKey, out hit29)) return hit29;
                    }
                byte[] bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                {
                    var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (dec.Frames.Count == 0) return null;
                    var f = dec.Frames[0];
                    f.Freeze();
                    if (memKey != null)
                        lock (decodedCacheV17129)
                        {
                            if (decodedCacheV17129.Count > 400) decodedCacheV17129.Clear();
                            decodedCacheV17129[memKey] = f;
                        }
                    return f;
                }
            }
            catch { return null; }
        }


        // ---------- v1.7.129 (Eric): persistent marked thumbnail cache ----------
        // Every finished gallery thumbnail is stored on disk marked by
        // where it came from -- offline (mod folder preview/.bntx/ui art
        // of a sourced mod), unsourced (same, but no source linked), or
        // online (fetched from the source page). Future sessions check
        // this cache FIRST, in the order that fits the mod's current
        // state, instead of walking the mod folder / hitting the
        // internet all over again. Local entries carry the source
        // file's length+mtime fingerprint and are dropped when it
        // changes; online entries expire after 30 days. When the SD
        // card is away the cached picture still shows.
        public const string ThumbKindOfflineV17129 = "offline";
        public const string ThumbKindUnsourcedV17129 = "unsourced";
        public const string ThumbKindOnlineV17129 = "online";
        public const string ThumbKindStageFallbackV2116 = "stage-fallback";   // v2.1.16: vanilla stage artwork fallback in the main mod list
        static readonly object thumbCacheGateV17129 = new object();
        // v1.7.136: tracks cache keys confirmed persisted on disk this session so
        // memory-cache hits during page/view switching never re-stat disk JSON/PNG.
        static readonly HashSet<string> persistedThumbKeysV17136 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Brush ThumbFallbackBgFrozenV17136 = MakeFrozenSolidV17136(0x2A, 0x2E, 0x36);
        static readonly Brush ThumbBorderFrozenV17136 = MakeFrozenSolidV17136(0x3A, 0x41, 0x55);
        static Brush MakeFrozenSolidV17136(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }
        public static int ThumbCacheDiskChecksForTestV17136;
        public static void ClearPersistedThumbKeysForTestV17136()
        {
            lock (thumbCacheGateV17129) persistedThumbKeysV17136.Clear();
        }
        public static int ThumbCacheHitsForTestV17129;
        public static int ThumbCacheStoresForTestV17129;
        public static string LastThumbCacheErrorV17133 = "";

        public static string ThumbCacheDirV17129()
        {
            string dir = Path.Combine(BntxDecoderV166.GetThumbCacheDir(), "gallery_v17129");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        static string HashV17129(string raw)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(raw ?? ""));
                var sb = new System.Text.StringBuilder(32);
                for (int i = 0; i < 16; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string ModThumbKeyV17129(string modDir, string modName)
        {
            // v1.7.130 (Eric: thumbnails reload on page switch):
            // normalize the key so the same mod hits the same cache
            // entry however its folder was resolved this time --
            // ultimate/mods/<folder> vs ultimate/disabled_mods/
            // <folder> (enable/disable toggle), a different SD
            // drive letter, or no local folder at all (FTP) all
            // used to produce different keys, so every page switch
            // / toggle missed the cache and refound the picture.
            string name = (modName ?? "").Trim().ToLowerInvariant();
            string folder = ModFolderLeafV17130(modDir);
            if (folder.Length > 0) return HashV17129("modfolder|" + folder + "|" + name);
            string dir = (modDir ?? "").Trim().TrimEnd('\\', '/').ToLowerInvariant();
            return HashV17129("mod|" + dir + "|" + name);
        }

        static string ModFolderLeafV17130(string modDir)
        {
            string dir = (modDir ?? "").Trim().TrimEnd('\\', '/').Replace('\\', '/').ToLowerInvariant();
            if (dir.Length == 0) return "";
            string[] parts = dir.Split('/');
            // .../ultimate/mods/<folder> or .../ultimate/disabled_mods/<folder>
            for (int i = 0; i + 2 < parts.Length; i++)
                if (parts[i] == "ultimate" && (parts[i + 1] == "mods" || parts[i + 1] == "disabled_mods"))
                    return parts[i + 2];
            return "";
        }

        static string ModThumbKeyLegacyV17130(string modDir, string modName)
        {
            string dir = (modDir ?? "").Trim().TrimEnd('\\', '/').ToLowerInvariant();
            string name = (modName ?? "").Trim().ToLowerInvariant();
            return HashV17129("mod|" + dir + "|" + name);
        }

        // ---------- v1.7.130: in-memory thumbnail cache ----------
        // Every finished thumbnail (offline / unsourced / online)
        // is remembered in memory keyed by mod and by source URL,
        // so a rebuilt panel -- page switch, view switch, row
        // resolving and changing its signature -- paints the same
        // bitmap synchronously instead of placeholder -> refind
        // folder -> refetch internet. The persistent marked disk
        // cache below covers future sessions; this covers the
        // current one even before the async disk store lands.
        static readonly Dictionary<string, BitmapSource> memThumbV17130 =
            new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        public static int MemThumbCountForTestV17130 { get { lock (memThumbV17130) return memThumbV17130.Count; } }
        public static void ClearMemThumbCacheForTestV17130() { lock (memThumbV17130) memThumbV17130.Clear(); }

        static string[] MemKindOrderV17130(string preferKind)
        {
            return preferKind == ThumbKindUnsourcedV17129
                ? new[] { ThumbKindUnsourcedV17129, ThumbKindOfflineV17129, ThumbKindOnlineV17129 }
                : preferKind == ThumbKindOnlineV17129 || preferKind == ThumbKindOfflineV17129
                ? new[] { ThumbKindOfflineV17129, ThumbKindOnlineV17129, ThumbKindUnsourcedV17129 }
                : new[] { ThumbKindOfflineV17129, ThumbKindUnsourcedV17129, ThumbKindOnlineV17129 };
        }

        public static void RememberThumbV17130(string modDir, string modName, string kind, BitmapSource bmp)
        {
            if (bmp == null || string.IsNullOrEmpty(kind)) return;
            try { if (!bmp.IsFrozen) bmp.Freeze(); } catch { }
            lock (memThumbV17130)
            {
                if (memThumbV17130.Count > 2400) memThumbV17130.Clear();   // v1.8.9
                memThumbV17130[kind + "|" + ModThumbKeyV17129(modDir, modName)] = bmp;
                string name = (modName ?? "").Trim().ToLowerInvariant();
                if (name.Length > 0) memThumbV17130[kind + "|name|" + name] = bmp;
            }
        }

        public static void RememberOnlineThumbV17130(string url, BitmapSource bmp)
        {
            if (bmp == null || string.IsNullOrEmpty(url)) return;
            try { if (!bmp.IsFrozen) bmp.Freeze(); } catch { }
            lock (memThumbV17130)
            {
                if (memThumbV17130.Count > 2400) memThumbV17130.Clear();   // v1.8.9
                memThumbV17130[ThumbKindOnlineV17129 + "|url|" + OnlineThumbKeyV17129(url)] = bmp;
            }
        }

        public static bool TryGetMemThumbV17130(string modDir, string modName, string preferKind, out BitmapSource bmp, out string kind)
        {
            bmp = null; kind = "";
            string name = (modName ?? "").Trim().ToLowerInvariant();
            lock (memThumbV17130)
            {
                foreach (string k in MemKindOrderV17130(preferKind))
                {
                    BitmapSource hit;
                    if (memThumbV17130.TryGetValue(k + "|" + ModThumbKeyV17129(modDir, modName), out hit) && hit != null)
                    { bmp = hit; kind = k; return true; }
                    if (name.Length > 0 && memThumbV17130.TryGetValue(k + "|name|" + name, out hit) && hit != null)
                    { bmp = hit; kind = k; return true; }
                }
            }
            return false;
        }

        public static bool TryGetMemOnlineThumbV17130(string url, out BitmapSource bmp)
        {
            bmp = null;
            if (string.IsNullOrEmpty(url)) return false;
            lock (memThumbV17130)
                return memThumbV17130.TryGetValue(ThumbKindOnlineV17129 + "|url|" + OnlineThumbKeyV17129(url), out bmp) && bmp != null;
        }

        public static string OnlineThumbKeyV17129(string url)
        {
            return HashV17129("url|" + (url ?? "").Trim().ToLowerInvariant());
        }

        public static string ThumbCachePathV17129(string kind, string key)
        {
            return Path.Combine(ThumbCacheDirV17129(), kind + "_" + key + ".png");
        }

        static string ThumbCachePathInDirV17132(string dir, string kind, string key)
        {
            return Path.Combine(dir, kind + "_" + key + ".png");
        }

        static string JsonEscV17129(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        static string SidecarFieldV17129(string json, string field)
        {
            var m = Regex.Match(json ?? "", "\"" + field + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"") : "";
        }

        static bool CachedThumbValidV17129(string png, string kind, string modDir)
        {
            try
            {
                if (!File.Exists(png) || new FileInfo(png).Length == 0) return false;
                string side = png + ".json";
                string json = File.Exists(side) ? File.ReadAllText(side) : "";
                if (kind == ThumbKindOnlineV17129)
                {
                    long ticks;
                    if (long.TryParse(SidecarFieldV17129(json, "storedUtcTicks"), out ticks)
                        && (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)).TotalDays > 30)
                        return false;
                    // v1.8.7: online thumbnails cached before v187 (e.g. 1.8.6 owner avatars without
                    // ownerPfp/ownerName metadata) are refetched once so avatar fallbacks get labeled.
                    if (SidecarFieldV17129(json, "scorerVer") != ThumbProminenceScorerV181.ScorerVersionMarkerV181)
                        return false;
                    return true;
                }
                // v1.8.1: re-score pre-v181 unsourced/offline thumbnails when the mod folder is present,
                // while preserving online GameBanana thumbnails untouched.
                if (!string.IsNullOrEmpty(modDir) && Directory.Exists(modDir)
                    && SidecarFieldV17129(json, "scorerVer") != ThumbProminenceScorerV181.ScorerVersionMarkerV181)
                    return false;
                string src = SidecarFieldV17129(json, "sourcePath");
                if (src.Length == 0) return true;
                if (File.Exists(src))
                {
                    var fi = new FileInfo(src);
                    long len, mt;
                    bool lenOk = !long.TryParse(SidecarFieldV17129(json, "sourceLength"), out len) || len == fi.Length;
                    bool mtOk = !long.TryParse(SidecarFieldV17129(json, "sourceMtimeUtcTicks"), out mt) || mt == fi.LastWriteTimeUtc.Ticks;
                    return lenOk && mtOk;
                }
                // Source file gone: if the mod folder itself is present
                // the mod changed -- refind. If the whole folder is away
                // (SD disconnected) keep serving the cached picture.
                return string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir);
            }
            catch { return false; }
        }

        static void DropCachedThumbV17129(string png)
        {
            try { if (File.Exists(png)) File.Delete(png); } catch { }
            try { if (File.Exists(png + ".json")) File.Delete(png + ".json"); } catch { }
        }

        // preferKind: unsourced -> unsourced,offline; online/offline
        // (sourced) -> offline,online; "" -> offline,unsourced,online.
        public static bool TryGetCachedThumbV17129(string modDir, string modName, string preferKind, out string path, out string kind)
        {
            path = ""; kind = "";
            try
            {
                string key = ModThumbKeyV17129(modDir, modName);
                string legacyKey = ModThumbKeyLegacyV17130(modDir, modName);   // v1.7.130: v1.7.129 entries still hit
                string[] order = preferKind == ThumbKindUnsourcedV17129
                    ? new[] { ThumbKindUnsourcedV17129, ThumbKindOfflineV17129 }
                    : preferKind == ThumbKindOnlineV17129 || preferKind == ThumbKindOfflineV17129
                    ? new[] { ThumbKindOfflineV17129, ThumbKindOnlineV17129 }
                    : new[] { ThumbKindOfflineV17129, ThumbKindUnsourcedV17129, ThumbKindOnlineV17129 };
                foreach (string k in order)
                {
                    string png = ThumbCachePathV17129(k, key);
                    if (!File.Exists(png) && legacyKey != key)
                    {
                        string legacyPng = ThumbCachePathV17129(k, legacyKey);
                        if (File.Exists(legacyPng)) png = legacyPng;
                    }
                    if (!File.Exists(png)) continue;
                    if (!CachedThumbValidV17129(png, k, modDir)) { DropCachedThumbV17129(png); continue; }
                    path = png; kind = k;
                    System.Threading.Interlocked.Increment(ref ThumbCacheHitsForTestV17129);
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool TryGetCachedOnlineThumbV17129(string url, out string path)
        {
            path = "";
            try
            {
                if (string.IsNullOrEmpty(url)) return false;
                string png = ThumbCachePathV17129(ThumbKindOnlineV17129, OnlineThumbKeyV17129(url));
                if (!File.Exists(png)) return false;
                if (!CachedThumbValidV17129(png, ThumbKindOnlineV17129, "")) { DropCachedThumbV17129(png); return false; }
                path = png;
                System.Threading.Interlocked.Increment(ref ThumbCacheHitsForTestV17129);
                return true;
            }
            catch { return false; }
        }

        public static void StoreCachedThumbV17129(string modDir, string modName, string kind, string sourcePath, BitmapSource bmp, string sourceUrl)
        {
            StoreCachedThumbV17132(modDir, modName, kind, sourcePath, bmp, sourceUrl, ThumbCacheDirV17129());
        }

        // v1.7.132: write BOTH the normalized key (modfolder|...)
        // and the legacy full-path key (mod|...). Readers check
        // normalized first then legacy; writing only normalized
        // meant any reader still resolving the legacy key (older
        // build, or a folder shape ModFolderLeaf does not
        // recognize on one side) missed an entry that was in
        // fact stored -- check 91 stored=False / kind empty.
        // The cache dir is captured by the caller at queue time
        // so an async store cannot land in a different cache
        // directory than the one readers are checking.
        static void StoreCachedThumbV17132(string modDir, string modName, string kind, string sourcePath, BitmapSource bmp, string sourceUrl, string cacheDir)
        {
            string key = ModThumbKeyV17129(modDir, modName);
            StoreCachedThumbByKeyV17129(key, kind, modDir, modName, sourcePath, bmp, sourceUrl, cacheDir);
            string legacyKey = ModThumbKeyLegacyV17130(modDir, modName);
            if (legacyKey != key)
                StoreCachedThumbByKeyV17129(legacyKey, kind, modDir, modName, sourcePath, bmp, sourceUrl, cacheDir);
        }

        public static void StoreCachedOnlineThumbV17129(string url, BitmapSource bmp)
        {
            if (string.IsNullOrEmpty(url) || bmp == null) return;
            RememberOnlineThumbV17130(url, bmp);   // v1.7.130
            StoreCachedThumbByKeyV17129(OnlineThumbKeyV17129(url), ThumbKindOnlineV17129, "", "", "", bmp, url, ThumbCacheDirV17129());
        }

        static void StoreCachedThumbByKeyV17129(string key, string kind, string modDir, string modName, string sourcePath, BitmapSource bmp, string sourceUrl, string cacheDir)
        {
            try
            {
                if (bmp == null || string.IsNullOrEmpty(kind)) return;
                if (string.IsNullOrEmpty(cacheDir)) cacheDir = ThumbCacheDirV17129();
                try { Directory.CreateDirectory(cacheDir); } catch { }
                string png = ThumbCachePathInDirV17132(cacheDir, kind, key);
                lock (thumbCacheGateV17129)
                {
                    if (File.Exists(png) && CachedThumbValidV17129(png, kind, modDir)) return;
                    BitmapSource img = bmp;
                    int maxDim = Math.Max(bmp.PixelWidth, bmp.PixelHeight);
                    if (maxDim > 512)
                    {
                        double scale = 512.0 / maxDim;
                        img = new TransformedBitmap(bmp, new ScaleTransform(scale, scale));
                    }
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(img));
                    string tmp = png + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using (var fs = File.Create(tmp)) enc.Save(fs);
                    long len = 0, mt = 0;
                    if (!string.IsNullOrEmpty(sourcePath) && File.Exists(sourcePath))
                    {
                        var fi = new FileInfo(sourcePath);
                        len = fi.Length; mt = fi.LastWriteTimeUtc.Ticks;
                    }
                    string json = "{\"kind\":\"" + JsonEscV17129(kind)
                        + "\",\"modName\":\"" + JsonEscV17129(modName)
                        + "\",\"modDir\":\"" + JsonEscV17129(modDir)
                        + "\",\"sourcePath\":\"" + JsonEscV17129(sourcePath)
                        + "\",\"sourceLength\":\"" + len
                        + "\",\"sourceMtimeUtcTicks\":\"" + mt
                        + "\",\"sourceUrl\":\"" + JsonEscV17129(sourceUrl)
                        + "\",\"scorerVer\":\"" + ThumbProminenceScorerV181.ScorerVersionMarkerV181 + "\",\"storedUtcTicks\":\"" + DateTime.UtcNow.Ticks + "\""
                        + OwnerPfpLabelV187.SidecarFragment(bmp)   // v1.8.7 owner PFP provenance
                        + ThumbSourceLabelV188.SidecarFragment(bmp, kind, sourcePath, sourceUrl) + "}";   // v1.8.8 viewer source label
                    // v1.7.131: sidecar BEFORE the png lands, so a
                    // cache hit always has its kind/fingerprint --
                    // previously the png appeared first and a reader
                    // (check 91) could hit before the kind was written.
                    File.WriteAllText(png + ".json", json, new System.Text.UTF8Encoding(false));
                    if (File.Exists(png)) File.Delete(png);
                    File.Move(tmp, png);
                    if (!File.Exists(png) || !File.Exists(png + ".json"))
                        throw new IOException("thumb cache store did not land: " + png);
                    persistedThumbKeysV17136.Add(cacheDir + "|" + key);
                    System.Threading.Interlocked.Increment(ref ThumbCacheStoresForTestV17129);
                }
            }
            catch (Exception ex) { LastThumbCacheErrorV17133 = ex.ToString(); }
        }

        // Store off the UI thread so panel building never waits on PNG
        // encoding; bitmaps handed here are frozen.
        public static void QueueStoreCachedThumbV17129(string modDir, string modName, string kind, string sourcePath, BitmapSource bmp, string sourceUrl)
        {
            if (bmp == null) return;
            RememberThumbV17130(modDir, modName, kind, bmp);   // v1.7.130: in memory now, disk async
            if (!string.IsNullOrEmpty(sourceUrl)) RememberOnlineThumbV17130(sourceUrl, bmp);
            // v1.7.133: store SYNCHRONOUSLY. The dedicated-thread
            // store still never landed in check 91 (stores=1 was
            // the later online store; path/kind empty after a 10s
            // poll) -- encoding a frozen bitmap on a bare thread
            // is the suspect, and its exception was swallowed.
            // Callers are panel builds (background preload or
            // one-by-one gallery chunk) on a cache miss only, and
            // the picture is capped at 512px, so the encode is a
            // few ms; a landed cache is worth more. Errors are
            // recorded in LastThumbCacheErrorV17133, not swallowed.
            string dir32 = ThumbCacheDirV17129();
            StoreCachedThumbV17132(modDir, modName, kind, sourcePath, bmp, sourceUrl, dir32);
            string landedPath33, landedKind33;
            if (!TryGetCachedThumbV17129(modDir, modName, kind, out landedPath33, out landedKind33)
                && string.IsNullOrEmpty(LastThumbCacheErrorV17133))
                LastThumbCacheErrorV17133 = "store returned but unreadable: dir=" + dir32
                    + " key=" + ModThumbKeyV17129(modDir, modName) + " kind=" + kind;
        }

        public static void QueueStoreCachedOnlineThumbV17129(string url, BitmapSource bmp)
        {
            if (bmp == null || string.IsNullOrEmpty(url)) return;
            RememberOnlineThumbV17130(url, bmp);   // v1.7.130
            // v1.7.133: synchronous, same reason as above.
            string dir32 = ThumbCacheDirV17129();
            StoreCachedThumbByKeyV17129(OnlineThumbKeyV17129(url), ThumbKindOnlineV17129, "", "", "", bmp, url, dir32);
        }

        static bool IsImageExt(string p)
        {
            string e = (Path.GetExtension(p) ?? "").ToLowerInvariant();
            return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".bmp" || e == ".gif" || e == ".webp";
        }

        static bool CanDecodeImage(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext != ".webp") return true;
            return LoadNoLock(path) != null;
        }

        // v1.6.6 local-first order:
        // 1. info.toml 'preview' field, 2. standard local image files (preview/thumbnail/icon), 3. first decodable image in mod root,
        // 4. Smash Ultimate .bntx renders inside the mod folder (ui/replace/chara/chara_1.. or stage/stage_2..),
        // 5. cached GameBanana/online thumbnail fallback.
        public static string Resolve(string modDir, string modName)
        {
            return Resolve(modDir, modName, false, null, null);
        }

        public static string Resolve(string modDir, string modName, bool preferStage, string hintName, string hintSlot)
        {
            try
            {
                if (!string.IsNullOrEmpty(modDir) && Directory.Exists(modDir))
                {
                    // v1.8.1: unified contextual prominence scoring (Tier 1 preview -> Tier 2 official UI -> Tier 3 stage diffuse, with hard rejections + quality floor).
                    string scored = ThumbProminenceScorerV181.ResolveBestThumb(modDir, modName, preferStage, hintName, hintSlot, CanDecodeImage);
                    if (scored.Length > 0) return scored;
                    // Switch homebrew .nro embedded ASET icon extraction
                    if (string.IsNullOrEmpty(hintName))
                    {
                        string nroPng = NroIconExtractorV17136.ResolveLocalNroIconAsPng(modDir, 256);
                        if (nroPng.Length > 0) return nroPng;
                    }
                    // v1.8.10: unsourced UI mods whose artwork lives inside ui/layout/.../layout.arc
                    // (arena / title / CSS / loading) or in obfuscated ui/font/*.bfotf fonts.
                    string arcPng1810 = LayoutArcThumbV1810.ResolveFallback(modDir, modName);
                    if (arcPng1810.Length > 0) return arcPng1810;
                }
                string name = !string.IsNullOrEmpty(modName) ? modName : (!string.IsNullOrEmpty(modDir) ? Path.GetFileName(modDir.TrimEnd('\\', '/')) : "");
                if (name.Length > 0 && !string.IsNullOrEmpty(Program.BaseDir))
                {
                    foreach (var sub in new[] { "thumbnails", "cache\\thumbnails", "cache", "thumbs" })
                    {
                        string dir = Path.Combine(Program.BaseDir, sub);
                        if (!Directory.Exists(dir)) continue;
                        foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".webp" })
                        {
                            string p = Path.Combine(dir, name + ext);
                            if (File.Exists(p) && CanDecodeImage(p)) return p;
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        // v1.7.1: music track rows show ONLY the mod's own preview image (info.toml preview or preview/thumbnail/icon files in
        // that mod's own folder). The generic resolver fell back to the first .bntx stage render inside the mod folder; for a
        // multi-stage pack such as SmashWaveV2 ModPack that is stage_2_75m (the Donkey Kong 75m stage picture), and the music
        // stage hint from the BGM catalog ("Battle stage track") never matches a stage file, so every music row showed the same
        // Donkey Kong picture. Music rows never use stage/character .bntx renders or arbitrary images; no preview -> ♪ placeholder.
        public static string ResolveMusicThumbV171(string modDir, string modName)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                string fullMod = Path.GetFullPath(modDir).TrimEnd('\\', '/') + "\\";
                string info = Path.Combine(modDir, "info.toml");
                if (File.Exists(info))
                {
                    var m = Regex.Match(File.ReadAllText(info), @"(?m)^\s*preview\s*=\s*[\u0022\u0027]([^\u0022\u0027]+)[\u0022\u0027]");
                    if (m.Success)
                    {
                        string rel = m.Groups[1].Value.Replace('/', '\\');
                        string p = "";
                        try { p = Path.GetFullPath(Path.Combine(modDir, rel.TrimStart('\\'))); } catch { p = ""; }
                        if (p.Length > 0 && p.StartsWith(fullMod, StringComparison.OrdinalIgnoreCase) && File.Exists(p) && IsImageExt(p) && CanDecodeImage(p) && LoadNoLock(p) != null) return p;
                    }
                }
                foreach (var n in new[] { "preview.png", "preview.jpg", "preview.jpeg", "preview.bmp", "Preview.png", "thumbnail.png", "thumbnail.jpg", "icon.png", "thumb.png", "thumb.jpg", "preview.webp", "Preview.webp", "thumb.webp" })
                {
                    string p = Path.Combine(modDir, n);
                    if (File.Exists(p) && CanDecodeImage(p) && LoadNoLock(p) != null) return p;
                }
            }
            catch { }
            return "";
        }

        public static Border MakeMusicBoxV171(string modDir, string modName, double w, double h, string glyph, string tag)
        {
            return MakeMusicBoxV171(modDir, modName, w, h, glyph, tag, true);   // Smash music tracks
        }

        // v1.7.85: smashPlaceholder picks the grey faded Smash ball; otherwise hammer-and-ruler.
        public static Border MakeMusicBoxV171(string modDir, string modName, double w, double h, string glyph, string tag, bool smashPlaceholder)
        {
            string path = ResolveMusicThumbV171(modDir, modName);
            return MakeBoxFromPathV171(path, w, h, glyph, tag, smashPlaceholder, "");   // music rows: no replacement label
        }

        static Border MakeBoxFromPathV171(string path, double w, double h, string glyph, string tag, bool smashPlaceholder, string replaces = "")
        {
            if (replaces == null) replaces = "";
            BitmapSource bmp = !string.IsNullOrEmpty(path) ? LoadNoLock(path) : null;
            var g = new Grid();
            if (bmp != null)
            {
                var imgNew185 = new Image { Source = bmp, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                ThumbCenterCropV185.Center(imgNew185);
                g.Children.Add(imgNew185);
            }
            else g.Children.Add(PlaceholderV1785(smashPlaceholder));
            var box = new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                Background = bmp != null ? Brushes.Transparent : ThumbFallbackBgFrozenV17136,   // v1.8.4: real image -> transparent slot; placeholder keeps its style
                BorderBrush = bmp != null ? Brushes.Transparent : ThumbBorderFrozenV17136, BorderThickness = new Thickness(1),
                Child = g, Tag = tag + (bmp != null ? ":image" : ":fallback"),
                ToolTip = bmp != null ? "Mod thumbnail: " + Path.GetFileName(path) : "No mod thumbnail",
                Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center
            };
            box.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
            return box;
        }


        public static Border MakeBox(string modDir, string modName, double w, double h, string glyph, string tag)
        {
            return MakeBox(modDir, modName, w, h, glyph, tag, false, null, null, false);
        }

        // v1.7.85: Smash mods get the Smash-ball placeholder, Switch/non-Smash keep hammer-and-ruler.
        public static Border MakeBox(string modDir, string modName, double w, double h, string glyph, string tag, bool smashPlaceholder)
        {
            return MakeBox(modDir, modName, w, h, glyph, tag, false, null, null, smashPlaceholder);
        }

        public static FrameworkElement PlaceholderV1785(bool smashPlaceholder)
        {
            return smashPlaceholder ? PlaceholderSmashBallV1785() : PlaceholderHammerRulerV1780();
        }

        // v1.7.94: REAL Smash ball image, grey faded. Cropped at runtime from the
        // embedded Smash-page background art (bg_smash_mods.jpg, ball measured at
        // x 521..757, y 83..306 on the 1280x720 art — same bounds the header glow
        // traces), converted to grayscale and faded. No new asset/workflow entry
        // needed; falls back to the drawn vector ball if the art cannot load.
        // v1.7.96 (Eric): the cross gaps (and dark background) are 100%
        // transparent — dark pixels are alpha-keyed out — and the rest of the
        // ball is 40% transparent (canvas Opacity 0.6). The art is cleanly
        // bimodal (dark ~25-40, ball ~250), so the key ramp is narrow.
        static BitmapSource smashBallGreyV1794;
        static volatile bool smashBallGreyTriedV1794;
        static readonly object smashBallGateV189 = new object();
        public static BitmapSource SmashBallGreyImageV1794()
        {
            if (smashBallGreyTriedV1794) return smashBallGreyV1794;
            lock (smashBallGateV189)
            {
                if (smashBallGreyTriedV1794) return smashBallGreyV1794;
                BuildSmashBallGreyV189();
                smashBallGreyTriedV1794 = true;
                return smashBallGreyV1794;
            }
        }
        static void BuildSmashBallGreyV189()
        {
            try
            {
                var bg = MainWindow.LoadEmbeddedImage("bg_smash_mods.jpg");
                if (bg == null || bg.PixelWidth < 757 || bg.PixelHeight < 306) return;
                var crop = new CroppedBitmap(bg, new Int32Rect(521, 83, 236, 223));
                var bgra = new FormatConvertedBitmap(crop, PixelFormats.Bgra32, null, 0);
                int w96 = bgra.PixelWidth, h96 = bgra.PixelHeight, stride96 = w96 * 4;
                var px96 = new byte[stride96 * h96];
                bgra.CopyPixels(px96, stride96, 0);
                for (int i96 = 0; i96 < px96.Length; i96 += 4)
                {
                    int lum96 = (px96[i96] + px96[i96 + 1] + px96[i96 + 2]) / 3;
                    byte g96 = (byte)lum96;
                    px96[i96] = g96; px96[i96 + 1] = g96; px96[i96 + 2] = g96;
                    // gaps/background (dark) -> alpha 0; ball -> alpha 255
                    px96[i96 + 3] = lum96 <= 80 ? (byte)0
                        : lum96 >= 120 ? (byte)255
                        : (byte)((lum96 - 80) * 255 / 40);
                }
                var keyed = BitmapSource.Create(w96, h96, 96, 96, PixelFormats.Bgra32, null, px96, stride96);
                keyed.Freeze();
                smashBallGreyV1794 = keyed;
            }
            catch { smashBallGreyV1794 = null; }
        }

        public static FrameworkElement PlaceholderSmashBallV1785()
        {
            var img = SmashBallGreyImageV1794();
            if (img != null)
            {
                var canvas = new Canvas { Width = 100, Height = 100, Tag = "PlaceholderSmashBallV1785", Opacity = 0.6 };
                var pic = new Image
                {
                    Source = img, Stretch = Stretch.Fill, Width = 88, Height = 83,
                    Tag = "PlaceholderSmashBallImageV1794",
                    Clip = ballClipV189
                };
                Canvas.SetLeft(pic, 6); Canvas.SetTop(pic, 8.5);
                canvas.Children.Add(pic);
                return new Viewbox
                {
                    Child = canvas, Stretch = Stretch.Uniform,
                    Margin = new Thickness(6), Tag = "PlaceholderSmashBallV1785",
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
            }
            return PlaceholderSmashBallVectorV1785();
        }

        // v1.7.85: drawn grey faded Smash ball (circle + cross lines, vector in code).
        // Fallback only, when the real art cannot load.
        static FrameworkElement PlaceholderSmashBallVectorV1785()
        {
            var grey = new SolidColorBrush(Color.FromArgb(0x8C, 0x9A, 0xA1, 0xB2));
            // v1.7.96: gaps 100% transparent (no cross drawn), ball 40% transparent.
            var canvas = new Canvas { Width = 100, Height = 100, Tag = "PlaceholderSmashBallV1785", Opacity = 0.6 };
            var ball = new System.Windows.Shapes.Ellipse
            {
                Width = 76, Height = 76,
                Fill = new SolidColorBrush(Color.FromArgb(0x40, 0x9A, 0xA1, 0xB2)),
                Stroke = grey, StrokeThickness = 7
            };
            Canvas.SetLeft(ball, 12); Canvas.SetTop(ball, 12);
            canvas.Children.Add(ball);
            return new Viewbox
            {
                Child = canvas, Stretch = Stretch.Uniform,
                Margin = new Thickness(6), Tag = "PlaceholderSmashBallV1785",
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
        }

        // v1.7.80: drawn grey faded hammer-and-ruler placeholder for mods without a thumbnail
        // (vector paths drawn in code — no external icon/licensing/embedding needed).
        static T FrozenV189<T>(T f) where T : Freezable { f.Freeze(); return f; }
        static readonly Brush hammerGreyV189 = FrozenV189(new SolidColorBrush(Color.FromArgb(0x8C, 0x9A, 0xA1, 0xB2)));
        static readonly Brush tickBrushV189 = FrozenV189(new SolidColorBrush(Color.FromArgb(0xB0, 0x2A, 0x2E, 0x36)));
        static readonly Geometry rulerGeoV189 = FrozenV189(Geometry.Parse("M18,78 L78,18 L88,28 L28,88 Z"));
        static readonly Geometry hammerGeoV189 = FrozenV189(Geometry.Parse("M14,26 L38,14 L46,24 L34,30 L72,72 L62,82 L24,40 L18,38 Z"));
        static readonly Geometry ballClipV189 = FrozenV189<Geometry>(new EllipseGeometry(new Point(44, 41.5), 44, 41.5));
        public static FrameworkElement PlaceholderHammerRulerV1780()
        {
            var grey = hammerGreyV189;
            var canvas = new Canvas { Width = 100, Height = 100, Tag = "PlaceholderHammerRulerV1780", Opacity = 0.75 };
            // Ruler: diagonal bar bottom-left to top-right with tick marks.
            var ruler = new System.Windows.Shapes.Path
            {
                Data = rulerGeoV189,
                Fill = grey, Stroke = grey, StrokeThickness = 1
            };
            canvas.Children.Add(ruler);
            foreach (double t in new[] { 0.25, 0.45, 0.65, 0.85 })
            {
                double x = 18 + 60 * t, y = 78 - 60 * t;
                canvas.Children.Add(new System.Windows.Shapes.Line
                {
                    X1 = x, Y1 = y, X2 = x + 5, Y2 = y + 5,
                    Stroke = tickBrushV189, StrokeThickness = 2
                });
            }
            // Hammer: head top-left, handle crossing the ruler.
            var hammer = new System.Windows.Shapes.Path
            {
                Data = hammerGeoV189,
                Fill = grey, Stroke = grey, StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round
            };
            canvas.Children.Add(hammer);
            return new Viewbox
            {
                Child = canvas, Stretch = Stretch.Uniform,
                Margin = new Thickness(6), Tag = "PlaceholderHammerRulerV1780",
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
        }


        // v1.7.122 (Eric): unlinked non-fighter / non-stage mods (arena
        // backgrounds, title wallpapers, menu/UI, spirits, items...) were
        // left on the labeled placeholder even though the mod itself ships
        // the real artwork -- usually the highest-resolution image in the
        // mod, under ui/ (ui/replace/..., ui/replace_patch/..., also under
        // packaging roots prebuilt;/, stream;/, ultimate/mods/<mod>/).
        // Walk the whole mod for images under any ui/ segment (.bntx
        // decoded via BntxDecoderV166, png/jpg/... used directly), score
        // by replacement-category keywords + real pixel dimensions, and
        // return the best. Tiny fighter/stage icons are penalized so an
        // incidental chara_2/stage_2 file never beats the arena art.
        // .nutexb is not decodable by the built-in decoder, so it is
        // skipped (placeholder remains for nutexb-only mods).
        static readonly Dictionary<string, KeyValuePair<DateTime, string>> uiImageCacheV17122 =
            new Dictionary<string, KeyValuePair<DateTime, string>>(StringComparer.OrdinalIgnoreCase);
        static readonly object uiImageCacheLockV17122 = new object();

        static string[] UiKeywordsV17122(string category)
        {
            switch (category ?? "")
            {
                case "Title Wallpaper": return new[] { "title", "wallpaper", "bg", "background" };
                case "Roster Icons": return new[] { "chara_2", "chara_1", "stock", "roster" };
                case "Character Select": return new[] { "chara_3", "chara_4", "select", "css", "bg", "background" };
                case "Stage Select": return new[] { "stage_2", "stage_1", "stage", "select", "sss", "bg", "background" };
                case "Stage": return new[] { "stage_2", "stage_1", "stage_0", "stage_3", "stage_4", "stage" };
                case "Result Screen": return new[] { "result", "stage_2", "stage_1", "bg", "background" };
                case "Arena Background": return new[] { "arena", "bg", "background" };
                case "UI / Menu": return new[] { "menu", "title", "bg", "background", "ui" };
                case "Spirits": return new[] { "spirit" };
                case "Items": return new[] { "item", "assist" };
                case "Mii": return new[] { "mii" };
                case "Movies": return new[] { "movie", "title", "bg" };
                case "Effects": return new[] { "effect", "bg" };
                case "Music": return new[] { "bgm", "music", "jacket", "cover" };
                default: return new[] { "bg", "background", "wallpaper", "title", "arena", "menu" };
            }
        }

        static bool TryRasterDimensionsV17122(string path, out int width, out int height)
        {
            width = 0; height = 0;
            try
            {
                using (var fs = File.OpenRead(path))
                {
                    var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
                    if (dec.Frames.Count == 0) return false;
                    width = dec.Frames[0].PixelWidth;
                    height = dec.Frames[0].PixelHeight;
                    return width > 0 && height > 0;
                }
            }
            catch { return false; }
        }

        public static string ResolveUiImageV17122(string modDir, string modName, string category)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                string cacheKey = modDir + "\u001f" + (category ?? "");
                lock (uiImageCacheLockV17122)
                {
                    KeyValuePair<DateTime, string> hit;
                    if (uiImageCacheV17122.TryGetValue(cacheKey, out hit)
                        && (DateTime.UtcNow - hit.Key).TotalMinutes < 240)   // v1.7.135: session cache, no re-walk
                        return hit.Value;
                }
                string result = ResolveUiImageUncachedV17122(modDir, category);
                lock (uiImageCacheLockV17122)
                    uiImageCacheV17122[cacheKey] = new KeyValuePair<DateTime, string>(DateTime.UtcNow, result);
                return result;
            }
            catch { return ""; }
        }

        static string ResolveUiImageUncachedV17122(string modDir, string category)
        {
            return ThumbProminenceScorerV181.ResolveBestThumb(modDir, "", false, null, null, CanDecodeImage);
        }

        // v1.7.109 (Eric): no-source, non-fighter Smash mods show the main
        // thing they replace (like stage thumbnails already show the stage),
        // instead of the generic Smash ball. Detection is from the mod's own
        // file paths first (what it actually replaces), then its name.
        // Returns "" for fighter mods / unknown, keeping the old placeholder.
        // v1.7.122: category detection walks the mod folder; gallery
        // builds full+compact variants, so cache it briefly per mod.
        static readonly Dictionary<string, KeyValuePair<DateTime, string>> categoryCacheV17122 =
            new Dictionary<string, KeyValuePair<DateTime, string>>(StringComparer.OrdinalIgnoreCase);
        static string ReplacementCategoryCachedV17122(string modDir, string modName)
        {
            if (string.IsNullOrEmpty(modDir)) return ReplacementCategoryV17109(modDir, modName);
            string key = modDir + "\u001f" + (modName ?? "");
            lock (uiImageCacheLockV17122)
            {
                KeyValuePair<DateTime, string> hit;
                if (categoryCacheV17122.TryGetValue(key, out hit)
                    && (DateTime.UtcNow - hit.Key).TotalMinutes < 240) return hit.Value;   // v1.7.135
            }
            string cat = ReplacementCategoryV17109(modDir, modName);
            lock (uiImageCacheLockV17122)
                categoryCacheV17122[key] = new KeyValuePair<DateTime, string>(DateTime.UtcNow, cat);
            return cat;
        }

        public static string ReplacementCategoryV17109(string modDir, string modName)
        {
            try
            {
                var scores = new Dictionary<string, double>();
                Action<string, double> add = (label, pts) =>
                {
                    double cur; scores.TryGetValue(label, out cur); scores[label] = cur + pts;
                };
                string name = " " + (modName ?? "").ToLowerInvariant().Replace('_', ' ').Replace('-', ' ') + " ";
                // v1.7.121 (Eric): HUD / auto-updater / overlay mods keep
                // the same Smash-ball placeholder as the others -- no
                // UI/Menu (or other) replacement label for those.
                if (name.Contains("auto updater") || name.Contains("autoupdater")
                    || name.Contains("switchupdater") || name.Contains(" hud ")
                    || name.Contains("overlay")) return "";
                // Name signals (specific phrases only, so "Arena Ferox stage"
                // etc. do not misfire on a single loose word).
                if (name.Contains("arena background") || name.Contains("arena bg") || name.Contains("online arena")) add("Arena Background", 40);
                if (name.Contains("title wallpaper") || name.Contains("title background") || name.Contains("title screen wallpaper")) add("Title Wallpaper", 40);
                if (name.Contains("full roster") || name.Contains("roster icon") || name.Contains("stock icon") || name.Contains("css icon")) add("Roster Icons", 40);
                if (name.Contains("character select") || name.Contains(" css ")) add("Character Select", 35);
                if (name.Contains("stage select") || name.Contains(" sss ")) add("Stage Select", 35);
                if (name.Contains("result screen") || name.Contains("results screen")) add("Result Screen", 45);
                if (name.Contains("music pack") || name.Contains(" bgm ") || name.Contains("soundtrack")) add("Music", 30);
                if (name.Contains("sound effect") || name.Contains(" sfx ")) add("Sound Effects", 30);
                if (name.Contains("announcer") || name.Contains("voice pack")) add("Voice", 30);
                if (name.Contains("effect pack") || name.Contains("effects pack")) add("Effects", 30);
                if (name.Contains("item pack") || name.Contains("assist trophy")) add("Items", 30);
                if (name.Contains("spirit") && (name.Contains("art") || name.Contains("icon") || name.Contains("pack"))) add("Spirits", 25);
                if (name.Contains("font") || name.Contains("text replacement")) add("Fonts / Text", 25);
                if (name.Contains(" hud ") || name.Contains(" ui ") || name.Contains("menu background") || name.Contains("menu theme")) add("UI / Menu", 25);
                if (name.Contains("movie") || name.Contains("cutscene")) add("Movies", 25);
                if (name.Contains("wallpaper") && scores.Count == 0) add("Title Wallpaper", 20);

                var rosterFighters = new HashSet<string>();
                var charaFighters = new HashSet<string>();
                int fighterModelFiles = 0, scanned = 0;
                if (!string.IsNullOrEmpty(modDir) && Directory.Exists(modDir))
                {
                    string full = Path.GetFullPath(modDir).TrimEnd('\\', '/');
                    var stack = new Stack<string>(); stack.Push(full);
                    while (stack.Count > 0 && scanned < 4000)
                    {
                        string dir = stack.Pop();
                        string[] files; string[] dirs;
                        try { files = Directory.GetFiles(dir); dirs = Directory.GetDirectories(dir); }
                        catch { continue; }
                        foreach (string d in dirs) stack.Push(d);
                        foreach (string f in files)
                        {
                            if (++scanned > 4000) break;
                            string rel = f.Substring(full.Length).TrimStart('\\', '/')
                                .Replace('\\', '/').ToLowerInvariant();
                            // Strip packaging roots so segment rules still hit.
                            int uiAt = rel.IndexOf("ui/replace", StringComparison.Ordinal);
                            string pth = "/" + rel + "/";
                            string file = Path.GetFileName(rel);
                            var seg = rel.Split('/');
                            int fi = Array.IndexOf(seg, "fighter");
                            if (fi >= 0 && fi + 2 < seg.Length && seg[fi + 1] != "common"
                                && (seg[fi + 2] == "model" || seg[fi + 2] == "motion"))
                                fighterModelFiles++;
                            var mChara = Regex.Match(rel, @"chara_(\d+)_([a-z0-9_]+)_\d+\.(bntx|nutexb)$");
                            if (mChara.Success)
                            {
                                charaFighters.Add(mChara.Groups[2].Value);
                                if (mChara.Groups[1].Value == "2") rosterFighters.Add(mChara.Groups[2].Value);
                            }
                            if (pth.Contains("/arena/") || file.Contains("arena_bg") || file.Contains("arena_background")
                                || (file.Contains("arena") && (file.Contains("bg") || file.Contains("background"))))
                                add("Arena Background", 12);
                            else if ((pth.Contains("/title/") || file.Contains("title"))
                                && (file.Contains("wallpaper") || file.Contains("background") || file.Contains("_bg") || pth.Contains("/title/")))
                                add("Title Wallpaper", 12);
                            else if (pth.Contains("/sound/bgm/") || rel.StartsWith("stream;/sound/bgm/"))
                                add("Music", 12);
                            else if (pth.Contains("/sound/se/") || file.StartsWith("se_"))
                                add("Sound Effects", 12);
                            else if (file.StartsWith("vc_") || pth.Contains("/voice/") || file.Contains("announcer"))
                                add("Voice", 12);
                            else if (pth.Contains("/effect/") || file.EndsWith(".eff"))
                                add("Effects", 10);
                            else if (pth.Contains("/item/") || pth.Contains("/assist/") || pth.Contains("/pokemon/"))
                                add("Items", 12);
                            else if (pth.Contains("/result/") || file.Contains("result_bg") || file.Contains("result_background"))
                                add("Result Screen", 20);
                            else if (pth.Contains("/stage/") || Regex.IsMatch(file, @"^stage_\d+_"))
                                add("Stage", 12);
                            else if (pth.Contains("/spirit/"))
                                add("Spirits", 12);
                            else if (pth.Contains("/mii/"))
                                add("Mii", 12);
                            else if (pth.Contains("/movie/") || file.EndsWith(".mp4") || file.EndsWith(".webm"))
                                add("Movies", 12);
                            else if (pth.Contains("/camera/"))
                                add("Camera", 12);
                            else if (file.EndsWith(".nro"))
                                add("Plugin / Code", 10);
                            else if (pth.Contains("/ui/message/") || file.StartsWith("msg_") || pth.Contains("/font/") || file.EndsWith(".bfotf") || file.EndsWith(".bfttf"))
                                add("Fonts / Text", 12);
                            else if (uiAt >= 0 && !pth.Contains("/chara/"))
                                add("UI / Menu", 4);
                            else if (pth.Contains("/param/") && (file.EndsWith(".prc") || file.EndsWith(".prcx") || file.EndsWith(".xml")))
                                add("Gameplay Params", 4);
                        }
                    }
                }
                // Full-roster icon sets: many distinct fighters' stock icons
                // (chara_2), or broad chara UI across the roster with no
                // fighter model of its own.
                if (rosterFighters.Count >= 8) add("Roster Icons", 30 + rosterFighters.Count);
                else if (charaFighters.Count >= 12 && fighterModelFiles == 0) add("Roster Icons", 25 + charaFighters.Count);
                // Fighter mods keep their render / generic placeholder.
                if (fighterModelFiles > 0 && scores.Count == 0) return "";
                if (fighterModelFiles >= 8) return "";
                string best = ""; double bestScore = 0;
                foreach (var kv in scores)
                    if (kv.Value > bestScore) { bestScore = kv.Value; best = kv.Key; }
                // A lone fighter's UI portraits are a fighter mod, not roster.
                if (best == "Roster Icons" && rosterFighters.Count < 8 && charaFighters.Count < 12
                    && !name.Contains("roster") && !name.Contains("stock icon") && !name.Contains("css icon"))
                    return "";
                return bestScore >= 10 ? best : "";
            }
            catch { return ""; }
        }

        public static Border MakeBox(string modDir, string modName, double w, double h, string glyph, string tag, bool preferStage, string hintName, string hintSlot)
        {
            var boxV2123 = MakeBox(modDir, modName, w, h, glyph, tag, preferStage, hintName, hintSlot, false);
            if (FullResExpandV2123.Active) FullResViewerV2117.TagThumb(boxV2123, modDir, "", "");
            return boxV2123;
        }

        // v1.7.109: gallery/menu entry — replacementPlaceholder is true only
        // for no-source Smash mods, so sourced mods keep loading their
        // source picture over the generic placeholder as before.
        public static Border MakeBoxV17109(string modDir, string modName, double w, double h, string glyph, string tag, bool smashPlaceholder, bool replacementPlaceholder)
        {
            return MakeBox(modDir, modName, w, h, glyph, tag, false, null, null, smashPlaceholder, replacementPlaceholder, "", "");
        }

        // v1.7.129: sourceKind = unsourced / offline(sourced) / "" unknown,
        // so the persistent cache is checked in the right order and new
        // thumbnails are stored marked with where they came from.
        public static Border MakeBoxV17129(string modDir, string modName, double w, double h, string glyph, string tag, bool smashPlaceholder, bool replacementPlaceholder, string sourceKind)
        {
            return MakeBox(modDir, modName, w, h, glyph, tag, false, null, null, smashPlaceholder, replacementPlaceholder, sourceKind ?? "", "");
        }

        // v1.7.130: with the source URL, so a previously fetched
        // online thumbnail (memory or persistent cache) is used
        // BEFORE walking the mod folder. Previously online thumbs
        // were only checked after MakeBox had already walked the
        // folder (ui/ scan included) on every panel rebuild --
        // page switches visibly reloaded thumbnails.
        public static Border MakeBoxV17130(string modDir, string modName, double w, double h, string glyph, string tag, bool smashPlaceholder, bool replacementPlaceholder, string sourceKind, string sourceUrl)
        {
            var box = MakeBox(modDir, modName, w, h, glyph, tag, false, null, null, smashPlaceholder, replacementPlaceholder, sourceKind ?? "", sourceUrl ?? "");
            FullResViewerV2117.TagThumb(box, modDir, "", sourceUrl);
            return box;
        }

        public static Border MakeBox(string modDir, string modName, double w, double h, string glyph, string tag, bool preferStage, string hintName, string hintSlot, bool smashPlaceholder)
        {
            return MakeBox(modDir, modName, w, h, glyph, tag, preferStage, hintName, hintSlot, smashPlaceholder, false);
        }

        static Border MakeBox(string modDir, string modName, double w, double h, string glyph, string tag, bool preferStage, string hintName, string hintSlot, bool smashPlaceholder, bool replacementPlaceholder)
        {
            return MakeBox(modDir, modName, w, h, glyph, tag, preferStage, hintName, hintSlot, smashPlaceholder, replacementPlaceholder, "", "");
        }

        static Border MakeBox(string modDir, string modName, double w, double h, string glyph, string tag, bool preferStage, string hintName, string hintSlot, bool smashPlaceholder, bool replacementPlaceholder, string sourceKind, string sourceUrl)
        {
            // v1.7.122 (Eric): for no-source non-fighter/non-stage mods,
            // the mod's own ui/ artwork (arena bg etc.) is the thumbnail,
            // ahead of any incidental chara/stage file Resolve() finds and
            // ahead of the labeled placeholder, which now only shows when
            // the mod ships no decodable ui/ image at all.
            // v1.8.5 (Eric): a Switch-page homebrew row that maps to its own .nro file
            // (switch/daybreak.nro, switch/haze.nro, switch/reboot_to_payload.nro, ...) shows that
            // .nro's embedded ASET icon, ahead of any cached/online shared parent-repo banner
            // (Daybreak/Haze/Reboot to Payload all link to Atmosphere-NX/Atmosphere).
            if (string.IsNullOrEmpty(hintName) && HomebrewNroThumbV185.IsNroFile(modDir))
            {
                string ownIcon185 = HomebrewNroThumbV185.OwnIconPng(modDir);
                BitmapSource ownBmp185 = ownIcon185.Length > 0 ? LoadNoLock(ownIcon185) : null;
                if (ownBmp185 != null)
                {
                    ThumbSourceLabelV188.Set(ownBmp185, ThumbSourceLabelV188.EmbeddedNroIcon);   // v1.8.8
                    RememberThumbV17130(modDir, modName, ThumbKindOfflineV17129, ownBmp185);
                    var ng185 = new Grid();
                    var nimg185 = new Image { Source = ownBmp185, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    ThumbCenterCropV185.Center(nimg185);
                    ng185.Children.Add(nimg185);
                    var nbox185 = new Border
                    {
                        Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                        Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1),
                        Child = ng185, Tag = tag + ":image", DataContext = ThumbKindOfflineV17129,
                        ToolTip = "Mod thumbnail: " + Path.GetFileName(modDir) + " icon",
                        Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center
                    };
                    nbox185.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
                    return nbox185;
                }
            }
            string path = "";
            string cachedKind29 = "";
            // v2.2.1 (Eric): modpacks show their own title-screen picture or the Modpack placeholder, unless the user linked a source.
            if (smashPlaceholder && string.IsNullOrEmpty(hintName) && !string.IsNullOrEmpty(modDir) && Directory.Exists(modDir)
                && UserLinkedSourceV2118.UrlForFolder(modDir).Length == 0 && ModpackThumbV221.IsModpackDir(modDir, modName))
            {
                string mpPath;
                BitmapSource mpBmp = ModpackThumbV221.PickLocal(modDir, modName, false, out mpPath);
                if (mpBmp != null)
                {
                    var mpg = new Grid();
                    mpg.Children.Add(new Image { Source = mpBmp, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                    var mpBox = new Border
                    {
                        Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true, Background = Brushes.Transparent,
                        BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1), Child = mpg,
                        Tag = tag + (ModpackThumbV221.IsPlaceholder(mpBmp) ? ":modpack" : ":image"),
                        ToolTip = ModpackThumbV221.IsPlaceholder(mpBmp) ? "Modpack (no title-screen picture)" : "Modpack title screen: " + Path.GetFileName(mpPath),
                        Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center
                    };
                    mpBox.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
                    return mpBox;
                }
            }
            // v1.7.130: in-memory cache first (page/view switch or
            // panel rebuild paints synchronously), then the
            // v1.7.129 persistent marked cache, then a previously
            // fetched online thumbnail -- all before any mod-folder
            // walk, category detection or internet fetch.
            BitmapSource memBmp30; string memKind30;
            if (string.IsNullOrEmpty(hintName)
                && TryGetMemThumbV17130(modDir, modName, sourceKind, out memBmp30, out memKind30))
            {
                // v1.7.136: skip synchronous disk JSON/PNG stat when this key was
                // already confirmed persisted in the current session (massive win on view/page switch).
                string pKey36 = ThumbCacheDirV17129() + "|" + ModThumbKeyV17129(modDir, modName);
                bool alreadyPersisted36;
                lock (thumbCacheGateV17129) alreadyPersisted36 = persistedThumbKeysV17136.Contains(pKey36);
                if (!alreadyPersisted36)
                {
                    System.Threading.Interlocked.Increment(ref ThumbCacheDiskChecksForTestV17136);
                    string memDiskPath32, memDiskKind32;
                    if (TryGetCachedThumbV17129(modDir, modName, memKind30, out memDiskPath32, out memDiskKind32))
                    {
                        lock (thumbCacheGateV17129) persistedThumbKeysV17136.Add(pKey36);
                    }
                    else
                    {
                        QueueStoreCachedThumbV17129(modDir, modName, memKind30, "", memBmp30, "");
                    }
                }
                var mg30 = new Grid();
                var im_mg30 = new Image { Source = memBmp30, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                ThumbCenterCropV185.Center(im_mg30);
                mg30.Children.Add(im_mg30);
                var mbox30 = new Border
                {
                    Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                    Background = Brushes.Transparent,   // v1.8.4: no blue letterbox bars around non-square images
                    BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1),
                    Child = mg30, Tag = tag + ":image", DataContext = memKind30,
                    ToolTip = "Mod thumbnail (" + memKind30 + " cache)",
                    Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center
                };
                mbox30.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
                return mbox30;
            }
            if (string.IsNullOrEmpty(hintName)
                && TryGetCachedThumbV17129(modDir, modName, sourceKind, out path, out cachedKind29))
            {
                BitmapSource cachedBmp29 = LoadNoLock(path);
                if (cachedBmp29 != null) { OwnerPfpLabelV187.RestoreFromSidecar(path, cachedBmp29); ThumbSourceLabelV188.RestoreFromSidecar(path, cachedBmp29, cachedKind29); }   // v1.8.7/v1.8.8
                if (cachedBmp29 != null)
                {
                    RememberThumbV17130(modDir, modName, cachedKind29, cachedBmp29);   // v1.7.130
                    var cg29 = new Grid();
                    var im_cg29 = new Image { Source = cachedBmp29, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                ThumbCenterCropV185.Center(im_cg29);
                cg29.Children.Add(im_cg29);
                    var cbox29 = new Border
                    {
                        Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                        Background = Brushes.Transparent,   // v1.8.4: no blue letterbox bars around non-square images
                        BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1),
                        Child = cg29, Tag = tag + ":image", DataContext = cachedKind29,
                        ToolTip = "Mod thumbnail (" + cachedKind29 + " cache)",
                        Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center
                    };
                    cbox29.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
                    return cbox29;
                }
                path = "";
            }
            // v1.7.130: online thumbnail already fetched in an
            // earlier session/view -- use it instead of walking
            // the mod folder again on every rebuild.
            if (string.IsNullOrEmpty(hintName) && !string.IsNullOrEmpty(sourceUrl))
            {
                BitmapSource onlineBmp30;
                string onlinePath30;
                bool onlineHit30 = TryGetMemOnlineThumbV17130(sourceUrl, out onlineBmp30);
                if (!onlineHit30 && TryGetCachedOnlineThumbV17129(sourceUrl, out onlinePath30))
                {
                    onlineBmp30 = LoadNoLock(onlinePath30);
                    if (onlineBmp30 != null) { OwnerPfpLabelV187.RestoreFromSidecar(onlinePath30, onlineBmp30); ThumbSourceLabelV188.RestoreFromSidecar(onlinePath30, onlineBmp30, ThumbKindOnlineV17129); }   // v1.8.7/v1.8.8
                    onlineHit30 = onlineBmp30 != null;
                    if (onlineHit30) RememberOnlineThumbV17130(sourceUrl, onlineBmp30);
                }
                if (onlineHit30 && onlineBmp30 != null)
                {
                    RememberThumbV17130(modDir, modName, ThumbKindOnlineV17129, onlineBmp30);
                    var og30 = new Grid();
                    var im_og30 = new Image { Source = onlineBmp30, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                ThumbCenterCropV185.Center(im_og30);
                og30.Children.Add(im_og30);
                    var obox30 = new Border
                    {
                        Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                        Background = Brushes.Transparent,   // v1.8.4: no blue letterbox bars around non-square images
                        BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1),
                        Child = og30, Tag = tag + ":image", DataContext = ThumbKindOnlineV17129,
                        ToolTip = "Mod thumbnail (online cache)",
                        Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center
                    };
                    obox30.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
                    return obox30;
                }
            }
            string replaces = replacementPlaceholder && smashPlaceholder
                && string.IsNullOrEmpty(hintName)
                ? ReplacementCategoryCachedV17122(modDir, modName) : "";
            // v1.7.127 (Eric): stage/result/arena etc. too -- their main
            // subject is the high-res ui/ picture (stage_2 etc.). Even
            // unknown unsourced mods try ui/ before placeholder.
            if (replacementPlaceholder && smashPlaceholder && string.IsNullOrEmpty(hintName))
                path = ResolveUiImageV17122(modDir, modName, replaces);
            if (path.Length == 0)
                path = Resolve(modDir, modName, preferStage, hintName, hintSlot);
            BitmapSource bmp = path.Length > 0 ? LoadNoLock(path) : null;
            if (bmp != null) ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.FromLocalPath(path));   // v1.8.8
            // v1.7.129: finished thumbnail -> persistent cache, marked
            // offline (sourced) or unsourced, for future sessions.
            if (bmp != null && string.IsNullOrEmpty(hintName))
                QueueStoreCachedThumbV17129(modDir, modName,
                    sourceKind == ThumbKindUnsourcedV17129 ? ThumbKindUnsourcedV17129 : ThumbKindOfflineV17129,
                    path, bmp, "");
            // v1.7.135 (Eric): no category placeholder tiles (stage/ui/
            // arena/etc.) -- only the Smash ball (Smash) or hammer-and-
            // ruler (non-Smash). Category detection above is kept solely
            // to score the mod's real ui/ artwork; replaces is not shown.
            var g = new Grid();
            if (bmp != null)
            {
                var imgNew185 = new Image { Source = bmp, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                ThumbCenterCropV185.Center(imgNew185);
                g.Children.Add(imgNew185);
            }
            else g.Children.Add(PlaceholderV1785(smashPlaceholder));
            var box = new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                Background = bmp != null ? Brushes.Transparent : ThumbFallbackBgFrozenV17136,   // v1.8.4: real image -> transparent slot; placeholder keeps its style
                BorderBrush = bmp != null ? Brushes.Transparent : ThumbBorderFrozenV17136, BorderThickness = new Thickness(1),
                Child = g, Tag = tag + (bmp != null ? ":image" : ":fallback"),
                ToolTip = bmp != null ? "Mod thumbnail: " + Path.GetFileName(path) : "No mod thumbnail",
                Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center
            };
            box.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
            return box;
        }

        // v1.7.0: Reusable click-to-preview + hover eye overlay for thumbnails across Music Tracks, Stage Mods,
        // the Music Player cover art, and the Smash Mod Details dialog. Opens ImageLightbox when an image is loaded.
        public static ImageSource ExtractImageSource(Border box)
        {
            if (box == null) return null;
            var g = box.Child as Grid;
            if (g != null)
            {
                foreach (var child in g.Children)
                {
                    var img = child as Image;
                    if (img != null && img.Source != null) return img.Source;
                }
            }
            var direct = box.Child as Image;
            return direct != null ? direct.Source : null;
        }

        // v1.7.121 (Eric): placeholder thumbnails opened a blank viewer
        // because the placeholder is a nested Viewbox/Canvas (Smash ball)
        // or drawn vector (replacement/hammer), not a direct Image child.
        // For the viewer, find the nested image if there is one, else
        // render the placeholder element itself -- viewer shows the
        // placeholder again, never blank.
        public static ImageSource ExtractPreviewImageSourceV17121(Border box)
        {
            if (box == null) return null;
            var direct = ExtractImageSource(box);
            if (direct != null) return direct;
            var nested = FindNestedImageV17121(box);
            if (nested != null) return nested;
            try
            {
                double w = box.ActualWidth > 0 ? box.ActualWidth : (box.Width > 0 ? box.Width : 104);
                double h = box.ActualHeight > 0 ? box.ActualHeight : (box.Height > 0 ? box.Height : 104);
                var child = box.Child as FrameworkElement;
                if (child != null && child.ActualWidth <= 0)
                {
                    child.Measure(new Size(w, h));
                    child.Arrange(new Rect(0, 0, w, h));
                }
                int pw = Math.Max(1, (int)Math.Round(w * 4));
                int ph = Math.Max(1, (int)Math.Round(h * 4));
                var rtb = new RenderTargetBitmap(pw, ph, 384, 384, PixelFormats.Pbgra32);
                rtb.Render(box);
                rtb.Freeze();
                return rtb;
            }
            catch { return null; }
        }

        static ImageSource FindNestedImageV17121(DependencyObject root)
        {
            if (root == null) return null;
            var img = root as Image;
            if (img != null && img.Source != null) return img.Source;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var hit = FindNestedImageV17121(VisualTreeHelper.GetChild(root, i));
                if (hit != null) return hit;
            }
            return null;
        }

        // v1.8.4 (Eric): image thumbnail slots keep their fixed square size but paint
        // no background/border, so 16:9 (or portrait) art never shows blue bars.
        // Placeholders keep their styled background/border.
        public static void ApplyImageSlotChromeV184(Border box)
        {
            if (box == null) return;
            box.Background = Brushes.Transparent;
            box.BorderBrush = Brushes.Transparent;
        }

        // v1.8.4: when the image inside the square slot is letterboxed (explicit
        // Width/Height set by AdaptThumbBoxV17107), size the hover eye overlay to
        // that image so it does not darken the transparent bars around it.
        static void FitHoverOverlayV184(Border box, Border overlay)
        {
            if (box == null || overlay == null) return;
            Image img = null;
            var g = box.Child as Grid;
            if (g != null)
            {
                foreach (var child in g.Children)
                {
                    var im = child as Image;
                    if (im != null && im.Source != null) { img = im; break; }
                }
            }
            if (img != null && !double.IsNaN(img.Width) && !double.IsNaN(img.Height) && img.Width > 0 && img.Height > 0)
            {
                overlay.Width = img.Width;
                overlay.Height = img.Height;
                overlay.HorizontalAlignment = HorizontalAlignment.Center;
                overlay.VerticalAlignment = VerticalAlignment.Center;
            }
            else
            {
                overlay.Width = double.NaN;
                overlay.Height = double.NaN;
                overlay.HorizontalAlignment = HorizontalAlignment.Stretch;
                overlay.VerticalAlignment = VerticalAlignment.Stretch;
            }
        }

        public static void AttachPreview(Border box, Window owner, string caption, Func<ImageSource> getSource = null, Func<string> getCaption = null, Action customOpen = null)
        {
            if (box == null) return;
            Func<ImageSource> resolveSrc = () => getSource != null ? getSource() : ExtractImageSource(box);
            bool hasInitial = resolveSrc() != null;
            if (hasInitial || getSource != null)
            {
                box.Cursor = System.Windows.Input.Cursors.Hand;
                string baseTip = box.ToolTip as string ?? "Mod thumbnail";
                if (baseTip.IndexOf("click to preview", StringComparison.OrdinalIgnoreCase) < 0)
                    box.ToolTip = baseTip + " — click to preview";
            }

            // Subtle hover eye icon overlay matching Fighter Slots preview affordance
            Border hoverOverlay = null;
            var g = box.Child as Grid;
            if (g != null)
            {
                var eye = new System.Windows.Shapes.Path
                {
                    Tag = "ModThumbPreviewEyeV170",
                    Data = Geometry.Parse("M1,8 C4,3 12,3 15,8 C12,13 4,13 1,8 Z M8,5.6 A2.4,2.4 0 1 0 8,10.4 A2.4,2.4 0 1 0 8,5.6 Z"),
                    Fill = Brushes.White,
                    Stroke = Brushes.White,
                    StrokeThickness = 0.5,
                    Width = 14, Height = 10, Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
                hoverOverlay = new Border
                {
                    Tag = "ModThumbPreviewHoverV170",
                    Background = new SolidColorBrush(Color.FromArgb(0x88, 0x00, 0x00, 0x00)),
                    Visibility = Visibility.Collapsed,
                    IsHitTestVisible = false,
                    Child = eye
                };
                g.Children.Add(hoverOverlay);
            }

            box.MouseEnter += (s, e) =>
            {
                if (hoverOverlay != null && resolveSrc() != null)
                {
                    FitHoverOverlayV184(box, hoverOverlay);   // v1.8.4: hug the letterboxed image, not the transparent square slot
                    hoverOverlay.Visibility = Visibility.Visible;
                }
            };
            box.MouseLeave += (s, e) =>
            {
                if (hoverOverlay != null) hoverOverlay.Visibility = Visibility.Collapsed;
            };
            box.MouseLeftButtonDown += (s, e) =>
            {
                if (resolveSrc() != null) e.Handled = true;
            };
            box.MouseLeftButtonUp += (s, e) =>
            {
                var src = resolveSrc();
                if (src == null) return;
                e.Handled = true;
                try
                {
                    string cap = getCaption != null ? (getCaption() ?? caption ?? "") : (caption ?? "");
                    Window w = owner ?? Window.GetWindow(box);
                    if (customOpen != null) { customOpen(); return; }   // v1.7.1: stage full-view loader
                    string dirV2123 = FullResExpandV2123.Active && getSource == null ? FullResViewerV2117.GetModDir(box) : "";
                    if (dirV2123.Length > 0) { FullResExpandV2123.Open(w, box, cap, src, new FullResRequestV2123 { ModDir = dirV2123, ModName = cap, Thumb = src as BitmapSource, StageFolder = FullResViewerV2117.GetStageFolder(box), KeepLocal = true, SameOnly = true, GalleryAllowed = false, PreferPath = "?:none" }); return; }
                    OwnerPfpLabelV187.ApplyLightbox(ImageLightbox.Show(w, cap, "", src), box);   // v1.8.7
                }
                catch { }
            };
        }
    }
}
