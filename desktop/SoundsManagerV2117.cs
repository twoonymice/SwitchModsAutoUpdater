// v2.1.17 (Eric): Expanded Sounds Mod Manager (replaces the removed Stage Mod Manager).
// - Top-level category tabs: Stages, Fighters, Menus / UI, Other.
// - Each tab separates Music and Sound Effects (All / Music / Sound Effects sub-tabs).
// - Stages tab shows stage mods with their stage thumbnails and which music/SFX tracks belong to each stage mod.
// - Built-in vector media player bar (2.1.11 vector Path icon style: Prev, Play/Pause, Next, Seek, Mute, Volume)
//   for the selected mod/track, plus double-click autoplay on any card or row.
// - Uses color-matched Conflicts (N) and Details buttons, Gallery/Details toggle, and shared WorkspaceStateV217 sync.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public enum SoundCategoryV2117 { Stages, Fighters, MenusUi, Other }
    public enum SoundSubTabV2117 { All, Music, SoundEffects }

    // Unified item model for the expanded Sounds Mod Manager (can represent a Stage Mod with its tracks, a Music track, or an SFX entry).
    public sealed class SoundStageGroupV2117
    {
        public StageModEntryV160 Stage;
        public List<BgmTrackV1514> MusicTracks = new List<BgmTrackV1514>();
        public List<SfxEntryV217> SfxEntries = new List<SfxEntryV217>();

        public string PrimaryAudioPath()
        {
            if (MusicTracks.Count > 0 && !string.IsNullOrEmpty(MusicTracks[0].FilePath)) return MusicTracks[0].FilePath;
            if (SfxEntries.Count > 0 && !string.IsNullOrEmpty(SfxEntries[0].SampleFile)) return SfxEntries[0].SampleFile;
            return "";
        }

        public string TrackSummary()
        {
            var parts = new List<string>();
            if (MusicTracks.Count > 0) parts.Add(MusicTracks.Count + " music track" + (MusicTracks.Count == 1 ? "" : "s"));
            if (SfxEntries.Count > 0) parts.Add(SfxEntries.Count + " SFX");
            return parts.Count > 0 ? string.Join(" · ", parts.ToArray()) : "Stage mod (no audio files)";
        }
    }

    public static class SoundClassifierV2117
    {
        public static SoundCategoryV2117 ClassifyTrack(BgmTrackV1514 t, HashSet<string> stageModNames) { return ClassifyTrackV2123(t, stageModNames, null); }

        internal static SoundCategoryV2117 ClassifyTrackV2123(BgmTrackV1514 t, HashSet<string> stageModNames, bool? hasStageDir)
        {
            if (t == null) return SoundCategoryV2117.Other;
            string id = (t.TrackId ?? "").ToLowerInvariant();
            string song = (t.SongName ?? "").ToLowerInvariant();
            string stage = (t.Stage ?? "").ToLowerInvariant();
            if (stage.Length == 0 && !string.IsNullOrEmpty(t.TrackId))
            {
                try { var ce = BgmCatalogV1514.Lookup(t.TrackId); if (ce != null && !string.IsNullOrEmpty(ce.Stage)) stage = ce.Stage.ToLowerInvariant(); } catch { }
            }
            string mod = (t.ModName ?? "").Trim();
            string series = (t.Series ?? "").ToLowerInvariant();

            if (id.StartsWith("z_", StringComparison.Ordinal) || id.StartsWith("crs", StringComparison.Ordinal)
                || song.Contains("menu") || song.Contains("result") || song.Contains("victory") || song.Contains("main theme")
                || stage.Contains("menu") || stage.Contains("result"))
                return SoundCategoryV2117.MenusUi;

            if (stageModNames != null && stageModNames.Contains(mod))
                return SoundCategoryV2117.Stages;
            if (!string.IsNullOrEmpty(t.ModPath) && (hasStageDir.HasValue ? hasStageDir.Value : Directory.Exists(Path.Combine(t.ModPath, "stage"))))
                return SoundCategoryV2117.Stages;
            if (stage.Length > 0 || id.Contains("battlefield") || id.Contains("stage") || song.Contains("battlefield"))
                return SoundCategoryV2117.Stages;

            if (series.Contains("fighter") || song.Contains("victory"))
                return SoundCategoryV2117.Fighters;

            return SoundCategoryV2117.Other;
        }

        public static SoundCategoryV2117 ClassifySfx(SfxEntryV217 e, HashSet<string> stageModNames)
        {
            if (e == null) return SoundCategoryV2117.Other;
            string cat = (e.Category ?? "").ToLowerInvariant();
            if (cat.Contains("stage") || (stageModNames != null && stageModNames.Contains((e.ModName ?? "").Trim())))
                return SoundCategoryV2117.Stages;
            if (cat.Contains("fighter") || !string.IsNullOrEmpty(e.Fighter))
                return SoundCategoryV2117.Fighters;
            if (cat.Contains("common") || cat.Contains("narration") || cat.Contains("menu") || cat.Contains("ui") || cat.Contains("sound effects"))
                return SoundCategoryV2117.MenusUi;
            return SoundCategoryV2117.Other;
        }
    }

    // 2.1.11-style crisp vector transport icons for the Sounds Mod Manager media player bar.
    public static partial class SoundPlayerIconsV2117
    {
        static System.Windows.Shapes.Path MakeIcon(string data, double size, Brush fill)
        {
            var p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(data),
                Fill = fill ?? Brushes.White,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false
            };
            return p;
        }

        public static UIElement PlayIcon(double size) { return MakeIcon("M 2,1 L 13,7 L 2,13 Z", size, Brushes.White); }
        public static UIElement PauseIcon(double size) { return MakeIcon("M 2,1 H 5.5 V 13 H 2 Z M 8.5,1 H 12 V 13 H 8.5 Z", size, Brushes.White); }
        public static UIElement PrevIcon(double size) { return MakeIcon("M 2,2 H 4 V 12 H 2 Z M 13,2 L 5,7 L 13,12 Z", size, Brushes.White); }
        public static UIElement NextIcon(double size) { return MakeIcon("M 1,2 L 9,7 L 1,12 Z M 10,2 H 12 V 12 H 10 Z", size, Brushes.White); }
        public static UIElement VolumeIcon(double size, bool muted)
        {
            var spk = MakeIcon("F1 M 1,5 H 4 L 8,1 V 13 L 4,9 H 1 Z " + (muted ? AlbumVideoPlayerV216.MuteXGeometryV2111 : AlbumVideoPlayerV216.WavesGeometryV2111), size, muted ? (Brush)ToolRevampV216.B(0xF8, 0x71, 0x71) : Brushes.White);
            spk.Stroke = spk.Fill; spk.StrokeThickness = 1.3;   // v2.1.21: waves and the mute X are strokes
            return spk;
        }

        public static Button MakeTransportButton(UIElement icon, string tag, string tooltip)
        {
            var tb = new Button
            {
                Style = TransportStyle(false),
                Content = icon,
                Tag = tag,
                ToolTip = tooltip,
                Width = 30,
                Height = 26,
                Padding = new Thickness(4),
                Margin = new Thickness(0, 0, 4, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x29, 0x38)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x45, 0x5C)),
                BorderThickness = new Thickness(1),
                Foreground = Brushes.White,
                Cursor = Cursors.Hand
            };
            return tb;
        }

        // Upgrades an existing MusicPreviewPlayerV161 bar with Prev, Next, Mute, and crisp vector icons.
        public static void ApplyVectorControlsV2117(MusicPreviewPlayerV161 mp, Action onPrev, Action onNext, out Button prevBtn, out Button nextBtn, out Button muteBtn)
        {
            // v2.1.21: the player owns the play/pause icon and the shared mute button.
            prevBtn = new Button { Tag = "SoundPlayerPrevV2117", ToolTip = "Previous track / mod", Cursor = Cursors.Hand };
            nextBtn = new Button { Tag = "SoundPlayerNextV2117", ToolTip = "Next track / mod", Cursor = Cursors.Hand };
            StyleTransportV2121(prevBtn, PrevIcon(14), false, false);
            StyleTransportV2121(nextBtn, NextIcon(14), false, false);
            muteBtn = mp.MuteButtonV2121;
            prevBtn.Click += (s, e) => { if (onPrev != null) onPrev(); };
            nextBtn.Click += (s, e) => { if (onNext != null) onNext(); };
            try
            {
                var ctrlPanel = mp.PlayPauseButton.Parent as StackPanel;
                if (ctrlPanel != null)
                {
                    ctrlPanel.Children.Insert(0, prevBtn);
                    int playIdx = ctrlPanel.Children.IndexOf(mp.PlayPauseButton);
                    ctrlPanel.Children.Insert(playIdx + 1, nextBtn);
                }
            }
            catch { }
        }
    }

    public partial class MainWindow
    {
        // v2.1.17 self-test hooks for the expanded Sounds Mod Manager.
        public TabControl SoundsCategoryTabsForTestV2117;
        public SoundSubTabV2117 SoundsSubTabForTestV2117 = SoundSubTabV2117.All;
        public Action<string, string> SoundsAutoplayHookForTestV2117;   // (modName, audioPath)
        public Button SoundsPrevBtnForTestV2117, SoundsNextBtnForTestV2117, SoundsMuteBtnForTestV2117;
        public ToolRevampHostV216 StagesTabRevampForTestV2117;

        // Builds a category tab body (Stages, Fighters, Menus / UI, Other) with Music / Sound Effects sub-tabs,
        // Gallery / Details view, double-click autoplay, and color-matched Conflicts (N) + Details buttons.
        internal DockPanel BuildExpandedSoundsCategoryTabV2117(
            Window win,
            string root,
            SoundCategoryV2117 category,
            MusicPreviewPlayerV161 sharedPlayer,
            Action<string, string, string> playAudioFile,
            out Action refreshTab,
            out ToolRevampHostV216 hostOut)
        {
            var body = new DockPanel { Margin = new Thickness(4), Tag = "SoundsCatBodyV2117:" + category };
            var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };

            // Sub-tab pills: All | Music | Sound Effects
            SoundSubTabV2117 activeSub = SoundSubTabV2117.All;
            var subBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 4), Tag = "SoundsSubTabBarV2117:" + category };
            Button btnAll = ToolRevampV216.ToggleButton("All", "SoundsSubAllV2117:" + category);
            Button btnMusic = ToolRevampV216.ToggleButton("Music", "SoundsSubMusicV2117:" + category);
            Button btnSfx = ToolRevampV216.ToggleButton("Sound Effects", "SoundsSubSfxV2117:" + category);
            subBar.Children.Add(btnAll);
            subBar.Children.Add(btnMusic);
            subBar.Children.Add(btnSfx);
            top.Children.Add(subBar);

            var filterLabel = ToolTextV1514("Filter:"); filterLabel.Margin = new Thickness(0, 2, 8, 2);
            var filter = new TextBox { Width = 200, Margin = new Thickness(0, 0, 8, 4), ToolTip = "Filter by mod, stage, song, or fighter" };
            var onlyConf = new CheckBox { Content = "Conflicts only", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            top.Children.Add(filterLabel); top.Children.Add(filter); top.Children.Add(onlyConf);
            var showNoSndV221 = new CheckBox { Content = "Show mods without sounds", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4), IsChecked = SoundsFilterV221.ShowWithoutSounds, Tag = "ShowModsWithoutSoundsV221", ToolTip = "Also list mods that have no sound files, so you can open one and use Add sound..." };   // v2.2.1
            SoundsFilterV221.ToggleForTest = showNoSndV221;
            top.Children.Add(showNoSndV221);
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);

            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel(); DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);

            Action syncSubButtons = () =>
            {
                btnAll.Background = activeSub == SoundSubTabV2117.All ? ToolRevampV216.Accent : ToolRevampV216.PanelBg;
                btnMusic.Background = activeSub == SoundSubTabV2117.Music ? ToolRevampV216.Accent : ToolRevampV216.PanelBg;
                btnSfx.Background = activeSub == SoundSubTabV2117.SoundEffects ? ToolRevampV216.Accent : ToolRevampV216.PanelBg;
                SoundsSubTabForTestV2117 = activeSub;
            };

            ToolRevampHostV216 revamp = null;
            var sessionV2123 = buildingSessionV2123;   // v2.1.23
            var tabV2123 = sessionV2123 != null ? new SoundsTabV2123 { Status = status } : null;
            Action refresh = () =>
            {
                if (sessionV2123 != null) { sessionV2123.Request(); return; }
                list.Items.Clear();
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    status.Text = "Connect the Switch SD card to use this tool.";
                    if (revamp != null) revamp.AfterRefresh();
                    return;
                }
                string f = (filter.Text ?? "").Trim();
                ResetMainListMirrorsV2121();
                var allStages = StageModManagerV160.Scan(root) ?? new List<StageModEntryV160>();
                var stageModNames = new HashSet<string>(allStages.Select(x => (x.ModName ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
                var allTracks = MusicManagerV1514.ScanAllV190(root, null) ?? new List<BgmTrackV1514>();
                var allSfx = SfxScannerV217.Scan(root) ?? new List<SfxEntryV217>();

                int added = 0;

                // Stages tab in "All" mode: show stage mods grouped with their tracks/SFX (and any standalone stage music/SFX).
                if (category == SoundCategoryV2117.Stages && activeSub == SoundSubTabV2117.All)
                {
                    var shownTrackMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var st in allStages)
                    {
                        if (onlyConf.IsChecked == true && !st.InConflict) continue;
                        // v2.1.19 (Eric): mods with no sound files are not listed in Sounds Mod Manager (no "No audio" rows).
                        if (!SoundsFilterV221.ShowWithoutSounds && !SoundAudioDiscoveryV2118.ModHasAnyAudioV2119(st.ModPath)) continue;   // v2.2.1 toggle
                        var modTracks = allTracks.Where(t => string.Equals(t.ModName, st.ModName, StringComparison.OrdinalIgnoreCase)).ToList();
                        var modSfx = allSfx.Where(x => string.Equals(x.ModName, st.ModName, StringComparison.OrdinalIgnoreCase)).ToList();
                        string searchHay = st.ModName + " " + st.StageDisplayName + " " + st.StageFolder + " " + string.Join(" ", modTracks.Select(t => t.SongName + " " + t.TrackId).ToArray());
                        if (f.Length > 0 && searchHay.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;

                        shownTrackMods.Add(st.ModName);
                        var row = new DockPanel { Tag = "StageSoundRowV2117" };
                        var thumb = SoundsThumbResolverV2118.MakeThumb(st.ModPath, st.ModName, st.StageFolder, true, 52, 34);
                        if (!st.Enabled) thumb.Opacity = 0.65;
                        StageFullViewV171.AttachStageFullView(thumb, win, st.Display(), st.ModPath, st.ModName, st.StageFolder);
                        FullResViewerV2117.TagThumb(thumb, st.ModPath, st.StageFolder, UserLinkedSourceV2118.MemoV2123(st.ModPath));
                        DockPanel.SetDock(thumb, Dock.Left); row.Children.Add(thumb);

                        string trackNote = "";
                        if (modTracks.Count > 0 || modSfx.Count > 0)
                        {
                            var parts = new List<string>();
                            if (modTracks.Count > 0) parts.Add(modTracks.Count + " music");
                            if (modSfx.Count > 0) parts.Add(modSfx.Count + " SFX");
                            trackNote = "  ·  " + string.Join(", ", parts.ToArray());
                        }
                        else
                        {
                            string noNote;
                            if (SoundAudioDiscoveryV2118.FindBestAudioInMod(st.ModPath, out noNote).Length == 0)
                                trackNote = "  ·  " + (noNote.StartsWith("Unsupported", StringComparison.Ordinal) ? noNote : "audio files found");
                        }
                        var txt = ToolTextV1514(st.ModName + "   " + st.StageDisplayName + " (" + st.StageFolder + ")" + trackNote, 12.5, st.Enabled ? Brushes.White : Brushes.Gray);
                        txt.VerticalAlignment = VerticalAlignment.Center;
                        row.Children.Add(txt);
                        list.Items.Add(new ListBoxItem { Content = row, Tag = st, Foreground = Brushes.White });
                        added++;
                    }
                    // Also include stage-classified music tracks whose mod is a music-only mod (not already listed as a stage mod).
                    foreach (var t in allTracks)
                    {
                        if (shownTrackMods.Contains(t.ModName)) continue;
                        if (SoundClassifierV2117.ClassifyTrack(t, stageModNames) != SoundCategoryV2117.Stages) continue;
                        if (onlyConf.IsChecked == true && !t.InConflict) continue;
                        if (f.Length > 0 && (t.ModName + " " + t.SongName + " " + t.TrackId + " " + t.Stage).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var row = new DockPanel { Tag = "MusicRowV2117" };
                        var thumb = MakeMusicTrackThumbV2117(t, 44, 30);
                        DockPanel.SetDock(thumb, Dock.Left); row.Children.Add(thumb);
                        var txt = ToolTextV1514(t.ModName + "   " + t.SongName + " [" + t.TrackId + "]" + (string.IsNullOrEmpty(t.Stage) ? "" : " - " + t.Stage), 12.5, t.Enabled ? Brushes.White : Brushes.Gray);
                        txt.VerticalAlignment = VerticalAlignment.Center;
                        row.Children.Add(txt);
                        list.Items.Add(new ListBoxItem { Content = row, Tag = t, Foreground = Brushes.White });
                        added++;
                    }
                }
                else
                {
                    if (activeSub == SoundSubTabV2117.All || activeSub == SoundSubTabV2117.Music)
                    {
                        foreach (var t in allTracks)
                        {
                            if (SoundClassifierV2117.ClassifyTrack(t, stageModNames) != category) continue;
                            if (onlyConf.IsChecked == true && !t.InConflict) continue;
                            if (f.Length > 0 && (t.ModName + " " + t.SongName + " " + t.TrackId + " " + t.Stage + " " + t.Series).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            var row = new DockPanel { Tag = "MusicRowV2117" };
                            var thumb = MakeMusicTrackThumbV2117(t, 44, 30);
                            DockPanel.SetDock(thumb, Dock.Left); row.Children.Add(thumb);
                            var txt = ToolTextV1514(t.ModName + "   " + t.SongName + " [" + t.TrackId + "]" + (string.IsNullOrEmpty(t.Stage) ? "" : " - " + t.Stage), 12.5, t.Enabled ? Brushes.White : Brushes.Gray);
                            txt.VerticalAlignment = VerticalAlignment.Center;
                            row.Children.Add(txt);
                            list.Items.Add(new ListBoxItem { Content = row, Tag = t, Foreground = Brushes.White });
                            added++;
                        }
                    }
                    if (activeSub == SoundSubTabV2117.All || activeSub == SoundSubTabV2117.SoundEffects)
                    {
                        var catSfxV2120 = allSfx.Where(x => SoundClassifierV2117.ClassifySfx(x, stageModNames) == category
                        && (f.Length == 0 || (x.ModName + " " + x.Fighter + " " + x.FighterDisplay + " " + x.Category).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                    foreach (var e in MergeSfxPerModV2120(catSfxV2120))   // v2.1.20: one card per mod
                    {
                        if (onlyConf.IsChecked == true && !e.InConflict) continue;
                            var row = new DockPanel { Tag = "SfxRowV2117" };
                            var thumb = MakeMainListSoundThumbV2121(e.ModPath, e.ModName, 44, 30, false);
                            TagSfxThumbV2121(thumb, e);
                            if (!e.Enabled) thumb.Opacity = 0.55;
                            DockPanel.SetDock(thumb, Dock.Left); row.Children.Add(thumb);
                            var txt = ToolTextV1514(e.ModName + "   " + e.Subtitle, 12.5, e.Enabled ? Brushes.White : Brushes.Gray);
                            txt.VerticalAlignment = VerticalAlignment.Center;
                            row.Children.Add(txt);
                            list.Items.Add(new ListBoxItem { Content = row, Tag = e, Foreground = Brushes.White });
                            added++;
                        }
                    }
                }

                status.Text = added + " item" + (added == 1 ? "" : "s") + " in " + CategoryDisplayV2117(category) + " (" + SubTabDisplayV2117(activeSub) + "). Double-click to open a mod's sounds and play.";
                if (revamp != null) revamp.AfterRefresh();
            };

            bool playInViewV2120 = false;
            Action<ListBoxItem> triggerPlay = li =>
            {
                if (li == null) return;
                FtpSoundEditV223.EnsureTrackForPlayV224(li);   // v2.2.4
                string modName = "";
                string audioPath = "";
                string display = "";
                var m = li.Tag as BgmTrackV1514;
                var sx = li.Tag as SfxEntryV217;
                var st = li.Tag as StageModEntryV160;
                if (m != null) { modName = m.ModName; audioPath = m.FilePath; display = m.ModName + " - " + m.SongName; }
                else if (sx != null) { modName = sx.ModName; audioPath = sx.SampleFile; display = sx.ModName + " - " + sx.Subtitle; }
                else if (st != null)
                {
                    modName = st.ModName;
                    display = st.ModName + " (" + st.StageDisplayName + ")";
                    // Find first audio track belonging to this stage mod.
                    try
                    {
                        // v2.1.18: include disabled mods too (Scan only returned enabled mods), and fall back to any audio file in the mod.
                        var snapV2123 = sessionV2123 != null ? sessionV2123.Snapshot : null;
                        var cachedV2123 = snapV2123 != null ? snapV2123.Find(st.ModPath) : null;
                        var stTracks = (cachedV2123 != null ? snapV2123.TracksByMod[st.ModName ?? ""].ToList() : MusicManagerV1514.ScanAllV190(root, null)).Where(t => string.Equals(t.ModName, st.ModName, StringComparison.OrdinalIgnoreCase)).ToList();
                        if (stTracks.Count > 0) { audioPath = stTracks[0].FilePath; display = st.ModName + " - " + stTracks[0].SongName; }
                        else
                        {
                            var stSfx = (cachedV2123 != null ? snapV2123.SfxByMod[st.ModName ?? ""].ToList() : SfxScannerV217.Scan(root)).Where(x => string.Equals(x.ModName, st.ModName, StringComparison.OrdinalIgnoreCase)).ToList();
                            var playable = stSfx.FirstOrDefault(x => SoundAudioDiscoveryV2118.IsPlayableAudioFile(x.SampleFile));
                            if (playable != null) { audioPath = playable.SampleFile; display = st.ModName + " - " + playable.Subtitle; }
                        }
                        if (string.IsNullOrEmpty(audioPath) || !File.Exists(audioPath) || !SoundAudioDiscoveryV2118.IsPlayableAudioFile(audioPath))
                        {
                            string note;
                            string found = cachedV2123 != null ? cachedV2123.BestAudio : SoundAudioDiscoveryV2118.FindBestAudioInMod(st.ModPath, out note);
                            if (found.Length > 0) audioPath = found;
                        }
                    }
                    catch { }
                }

                if (string.IsNullOrEmpty(audioPath) || !File.Exists(audioPath))
                {
                    string modPath2 = m != null ? m.ModPath : (sx != null ? sx.ModPath : (st != null ? st.ModPath : ""));
                    string note2;
                    string found2 = SoundAudioDiscoveryV2118.FindBestAudioInMod(modPath2, out note2);
                    if (found2.Length > 0) audioPath = found2;
                }
                if (SoundsAutoplayHookForTestV2117 != null) SoundsAutoplayHookForTestV2117(modName, audioPath);
                if (playInViewV2120) { playInViewV2120 = false; OpenSoundViewV2120(revamp, li, audioPath, true); return; }
                if (revamp != null) SoundViewThumbV2120 = SoundsThumbV2120.SourceOf(ToolRevampHostV216.RowThumbV2120(li));
                if (!string.IsNullOrEmpty(audioPath) && File.Exists(audioPath) && playAudioFile != null)
                    playAudioFile(modName, display, audioPath);
                else if (sharedPlayer != null)
                    sharedPlayer.NowPlayingText.Text = "No playable audio in this mod" + (display.Length > 0 ? " (" + display + ")" : "");
            };

            // Double-click in Details view starts autoplay immediately.
            Action openAndPlayV2120 = () =>
            {
                var li = list.SelectedItem as ListBoxItem;
                if (li == null) return;
                playInViewV2120 = SoundViewHostV2120 != null;
                triggerPlay(li);
                playInViewV2120 = false;
            };
            list.MouseDoubleClick += (s, e) => openAndPlayV2120();

            // Toggle button (goes through shared conflict warning + WorkspaceStateV217 sync!)
            Action toggleSelected = () =>
            {
                var li = list.SelectedItem as ListBoxItem;
                if (li == null) { status.Text = "Select an item first."; return; }
                var st = li.Tag as StageModEntryV160;
                var m = li.Tag as BgmTrackV1514;
                var sx = li.Tag as SfxEntryV217;
                string modPath = st != null ? st.ModPath : (m != null ? m.ModPath : (sx != null ? sx.ModPath : ""));
                string modName = st != null ? st.ModName : (m != null ? m.ModName : (sx != null ? sx.ModName : ""));
                bool enabled = st != null ? st.Enabled : (m != null ? m.Enabled : (sx != null && sx.Enabled));
                SdWriteGuardV162("Toggling mod", () =>
                {
                    status.Text = WorkspaceStateV217.ToggleWithConflictWarningV2116(win, root, modPath, modName, enabled, null);
                });
                string said = status.Text;
                refresh();
                if (!string.IsNullOrEmpty(said) && revamp != null) revamp.HoldStatusV2121(said);
            };

            revamp = new ToolRevampHostV216(
                category != SoundCategoryV2117.Stages, win, body, list, status, () => refresh(),
                toggleSelected,
                () =>
                {
                    var li = list.SelectedItem as ListBoxItem;
                    if (li == null) { status.Text = "Select an item first."; return; }
                    revamp.OpenThumbPreviewV2110(li, null);
                },
                li =>
                {
                    if (li == null) return "";
                    var m = li.Tag as BgmTrackV1514; if (m != null) return File.Exists(m.FilePath) ? m.FilePath : m.ModPath;
                    var sx = li.Tag as SfxEntryV217; if (sx != null) return !string.IsNullOrEmpty(sx.SampleFile) && File.Exists(sx.SampleFile) ? sx.SampleFile : sx.ModPath;
                    var st = li.Tag as StageModEntryV160; if (st != null) return st.ModPath;
                    return "";
                },
                li =>
                {
                    if (li == null) return null;
                    var st = li.Tag as StageModEntryV160;
                    if (st != null)
                    {
                        var tb = SoundsThumbResolverV2118.MakeThumb(st.ModPath, st.ModName, st.StageFolder, true, 160, 90);
                        if (!st.Enabled) tb.Opacity = 0.8;
                        FullResViewerV2117.TagThumb(tb, st.ModPath, st.StageFolder, UserLinkedSourceV2118.MemoV2123(st.ModPath));
                        return tb;
                    }
                    var sx = li.Tag as SfxEntryV217;
                    if (sx != null)
                    {
                        var tb = MakeMainListSoundThumbV2121(sx.ModPath, sx.ModName, 160, 90, true);
                        TagSfxThumbV2121(tb, sx);
                        return tb;
                    }
                    var m = li.Tag as BgmTrackV1514;
                    if (m != null) return MakeMusicTrackThumbV2117(m, 160, 90);
                    return null;
                });

            revamp.Bridge = MakeToolBridgeV217(root, win, category == SoundCategoryV2117.Stages);
            revamp.DoubleClickActionV2117 = openAndPlayV2120;
            revamp.PlayActionV2120 = () => triggerPlay(list.SelectedItem as ListBoxItem);
            revamp.OpenSoundsV2120 = li => { if (li != null) { list.SelectedItem = li; OpenSoundViewV2120(revamp, li, "", false); } };
            // v2.1.20: the Play / Stop button on these tabs had no handler and opened the artwork instead.
            if (sharedPlayer != null)
            {
                revamp.Bridge.IsPlaying = () => sharedPlayer.IsPlayingV2120;
                revamp.Bridge.PlayStop = () =>
                {
                    if (sharedPlayer.IsPlayingV2120) { sharedPlayer.StopAndClose(); status.Text = "Stopped."; return; }
                    triggerPlay(list.SelectedItem as ListBoxItem);
                };
            }
            if (sessionV2123 != null)
            {
                tabV2123.Host = revamp;
                tabV2123.Render = snap =>
                {
                    if (snap == null) { list.Items.Clear(); status.Text = "Connect the Switch SD card to use this tool."; revamp.AfterRefresh(); return; }
                    RenderSoundsTabV2123(win, revamp, category, activeSub, (filter.Text ?? "").Trim(), onlyConf.IsChecked == true, snap, status);
                };
                sessionV2123.Items.Add(tabV2123);
                ToolRevampHostV216.FastPendingV2123 = !string.IsNullOrEmpty(root);
                try { revamp.Build(top, btns); } finally { ToolRevampHostV216.FastPendingV2123 = false; }
                Action refilter = () => sessionV2123.Refilter(tabV2123);
                var typing = new RefreshCoalescerV2123(list.Dispatcher, sessionV2123.Sync ? 0 : 150, refilter);
                revamp.EnableFastV2123(refilter);
                btnAll.Click += (s, e) => { activeSub = SoundSubTabV2117.All; syncSubButtons(); refilter(); };
                btnMusic.Click += (s, e) => { activeSub = SoundSubTabV2117.Music; syncSubButtons(); refilter(); };
                btnSfx.Click += (s, e) => { activeSub = SoundSubTabV2117.SoundEffects; syncSubButtons(); refilter(); };
                filter.TextChanged += (s, e) => { if (sessionV2123.Sync) refilter(); else typing.Request(); };
                showNoSndV221.Checked += (s, e) => { SoundsFilterV221.ShowWithoutSounds = true; refilter(); };
                showNoSndV221.Unchecked += (s, e) => { SoundsFilterV221.ShowWithoutSounds = false; refilter(); };
                onlyConf.Checked += (s, e) => refilter();
                onlyConf.Unchecked += (s, e) => refilter();
                syncSubButtons();
                refreshTab = refresh;
                hostOut = revamp;
                if (category == SoundCategoryV2117.Stages) StagesTabRevampForTestV2117 = revamp;
                return body;
            }
            revamp.Build(top, btns);

            btnAll.Click += (s, e) => { activeSub = SoundSubTabV2117.All; syncSubButtons(); refresh(); };
            btnMusic.Click += (s, e) => { activeSub = SoundSubTabV2117.Music; syncSubButtons(); refresh(); };
            btnSfx.Click += (s, e) => { activeSub = SoundSubTabV2117.SoundEffects; syncSubButtons(); refresh(); };
            filter.TextChanged += (s, e) => refresh();
            showNoSndV221.Checked += (s, e) => { SoundsFilterV221.ShowWithoutSounds = true; refresh(); };
            showNoSndV221.Unchecked += (s, e) => { SoundsFilterV221.ShowWithoutSounds = false; refresh(); };
            onlyConf.Checked += (s, e) => refresh();
            onlyConf.Unchecked += (s, e) => refresh();

            syncSubButtons();
            refresh();

            refreshTab = refresh;
            hostOut = revamp;
            if (category == SoundCategoryV2117.Stages) StagesTabRevampForTestV2117 = revamp;
            return body;
        }

        Border MakeMusicTrackThumbV2117(BgmTrackV1514 t, double w, double h)
        {
            // v2.1.18: per-track stage (never the pack's first alphabetical stage) + shared main-list resolver chain.
            string stFolder;
            var cachedModV2123 = SoundsScanCacheV2123.Lookup(t.ModPath);
            if (cachedModV2123 == null || !cachedModV2123.TrackStages.TryGetValue(t.FilePath ?? "", out stFolder)) stFolder = TrackStageV2118.StageForTrack(t);
            Border tb = SoundsThumbResolverV2118.MakeThumb(t.ModPath, t.ModName, stFolder, true, w, h);
            if (!t.Enabled) tb.Opacity = 0.7;
            FullResViewerV2117.TagThumb(tb, t.ModPath, stFolder, UserLinkedSourceV2118.MemoV2123(t.ModPath));
            return tb;
        }

        static string CategoryDisplayV2117(SoundCategoryV2117 c)
        {
            if (c == SoundCategoryV2117.Stages) return "Stages";
            if (c == SoundCategoryV2117.Fighters) return "Fighters";
            if (c == SoundCategoryV2117.MenusUi) return "Menus / UI";
            return "Other";
        }

        static string SubTabDisplayV2117(SoundSubTabV2117 s)
        {
            if (s == SoundSubTabV2117.Music) return "Music";
            if (s == SoundSubTabV2117.SoundEffects) return "Sound Effects";
            return "All";
        }
    }
}
