// v2.1.21 lean self-tests (headless, non-modal, synthetic fixtures, no audio device).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2121
    {
        static bool Pump(Func<bool> until)
        {
            var d = Dispatcher.CurrentDispatcher;
            var until0 = DateTime.UtcNow.AddSeconds(20);   // generous for slow CI runners; returns as soon as the condition holds
            while (DateTime.UtcNow < until0)
            {
                d.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
                if (until()) return true;
                System.Threading.Thread.Sleep(25);
            }
            return until();
        }

        static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        static bool IsVector(Button b) { return b != null && b.Content is System.Windows.Shapes.Path; }

        static byte[] Wav()
        {
            int n = 2400;
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(24000); w.Write(48000); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            for (int i = 0; i < n; i++) w.Write((short)((i % 40) < 20 ? 6000 : -6000));
            w.Flush();
            return ms.ToArray();
        }

        static string Put(string dir, string name, byte[] data) { Directory.CreateDirectory(dir); string p = Path.Combine(dir, name); File.WriteAllBytes(p, data); return p; }
        static ComponentRow Row(string n) { return new ComponentRow { Component = n, ModFolder = n, Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + n, OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" }; }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2121_test_" + Guid.NewGuid().ToString("N"));
            string prevRoot = MainWindow.ToolRootOverrideForTestV1514, prevBase = Program.BaseDir, prevPrefs = UiPrefsV166.OverridePathForTest;
            string prevSel = ArcPresetReader.SelectedChoiceKey, prevLast = ArcPresetReader.LastSelectedKey;
            var prevSrc = MainWindow.ToggleSourceHookForTest; var prevConfirm = MainWindow.ConfirmHookForTestV1514;
            bool prevArc = ArcPresetToggleV1422.Enabled;
            var prevHb = DisableToggle.HeartbeatHook;
            MainWindow w = null; Window dlg = null; ConflictDetectorDialog det = null; AlbumVideoPlayerV216 vid = null; AlbumBrowserWindowV211 album = null; MusicPreviewPlayerV161 other = null;
            try
            {
                string sd = Path.Combine(tmp, "sd"), app = Path.Combine(tmp, "app");
                Directory.CreateDirectory(app);
                string a = Path.Combine(sd, "ultimate", "mods", "Voice Alpha 2121"), b = Path.Combine(sd, "ultimate", "mods", "Voice Beta 2121");
                string adir = Path.Combine(a, "sound", "bank", "fighter_voice"), bdir = Path.Combine(b, "sound", "bank", "fighter_voice");
                var loud = SoundMuteV2121.SyntheticIdsp(false); var hush = SoundMuteV2121.SyntheticIdsp(true);
                Func<byte[]> bank = () => SoundBankV2120.SyntheticNus3(new[] { "vc_hush", "vc_one", "vc_two" }, new[] { 1.0, 1.0, 1.0 }, new[] { hush, loud, loud });
                string af = Put(adir, "vc_captain_c01.nus3audio", bank());
                string abank = Put(adir, "vc_captain_c01.nus3bank", Encoding.ASCII.GetBytes("meta"));
                string aextra = Put(Path.Combine(a, "sound", "bank", "fighter"), "se_captain_c01.nus3audio", SoundBankV2120.SyntheticNus3(new[] { "se_hit" }, new[] { 1.0 }));
                Put(bdir, "vc_captain_c01.nus3audio", bank());
                string aroot = Put(a, "bonus.wav", Wav());
                string quiet = Path.Combine(tmp, "quiet");
                Put(Path.Combine(quiet, "sound", "bank", "stage"), "se_stage_end.nus3audio", SoundBankV2120.SyntheticNus3(new[] { "amb01", "thunder" }, new[] { 1.0, 1.0 }, new[] { hush, hush }));

                Program.BaseDir = app;
                ArcPresetToggleV1422.Enabled = false;
                DisableToggle.HeartbeatHook = tg => 0;
                ArcPresetReader.SelectedChoiceKey = null; ArcPresetReader.LastSelectedKey = "";
                UiPrefsV166.OverridePathForTest = Path.Combine(app, "ui_prefs_2121.json");
                MediaVolumeV2121.ReloadForTest(-1, false);
                ModConflictDetector.Cache.Clear();
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                var fs = new LocalSdFs(sd);
                MainWindow.ToggleSourceHookForTest = () => fs;
                MainWindow.ModSyncInSelfTestV2121 = true;
                MainWindow.MirrorInSelfTestV2121 = true;
                SoundDecodeCacheV2120.DecodeHookForTest = (e, o) => { File.WriteAllBytes(o, Wav()); return true; };
                SoundSubmenuV2120.PlayHookForTest = (e, o) => { };

                // Seed the main list's thumbnail cache.
                var px = new byte[40 * 60 * 4];
                for (int i = 0; i < px.Length; i++) px[i] = (byte)((i % 4) == 3 ? 255 : 160);
                var art = BitmapSource.Create(40, 60, 96, 96, PixelFormats.Bgra32, null, px, 160); art.Freeze();
                ModThumbnailsV161.RememberThumbV17130(a, "Voice Alpha 2121", ModThumbnailsV161.ThumbKindUnsourcedV17129, art);
                ModThumbnailsV161.RememberThumbV17130(b, "Voice Beta 2121", ModThumbnailsV161.ThumbKindUnsourcedV17129, art);

                var scan = ModConflictDetector.ScanEnabledMods(fs, true, null, System.Threading.CancellationToken.None);
                w = new MainWindow(true);
                w.Show();
                var ra = Row("Voice Alpha 2121"); var rb = Row("Voice Beta 2121");
                var rows = new List<ComponentRow> { ra, rb };
                w.SetPageRowsForTestV1425(true, rows);
                ModConflictDetector.ApplyToRows(rows, scan);
                w.SetGalleryModeForTestV1780(true);
                w.RefreshGalleryForTestV17118();
                w.PumpGalleryForTestV1793(); w.UpdateLayout();

                dlg = w.BuildMusicDialogV1514();
                dlg.Show();
                w.SoundsCategoryTabsForTestV2117.SelectedIndex = 1;
                var host = w.SfxRevampForTestV217;
                host.StateBox.SelectedIndex = 0;
                w.SfxRefreshForTestV217();
                host.SetView(true, false);
                Func<string, ListBoxItem> rowOf = n => host.ListForTest.Items.OfType<ListBoxItem>().FirstOrDefault(it => host.ModNameOfV217(it) == n);
                Func<string, bool> mgrConf = n => ToolRevampHostV216.FindManagerButtonV2115(rowOf(n), "ManagerConflictV2115") != null;
                Func<string, bool> galConf = n => w.GalleryConflictShownForTestV2121(rb);

                var li = rowOf("Voice Alpha 2121");
                host.ListForTest.SelectedItem = li;
                var mainArt = w.MainThumbForTestV2121(ra);
                var rowThumb = ToolRevampHostV216.RowThumbV2120(li);
                bool thumbSame = mainArt != null && SoundsThumbV2120.MirrorOf(rowThumb) != null && ReferenceEquals(SoundsThumbV2120.SourceOf(rowThumb), mainArt) && ReferenceEquals(host.PaneImage.Source, mainArt);
                bool conf0 = ra.ConflictCount == 1 && rb.ConflictCount == 1 && mgrConf("Voice Beta 2121");

                // 161: vector play button across every play-state change + shared remembered volume.
                var mp = w.MediaPlayerBarV161;
                var idle = mp.PlayPauseButton.Content;
                bool vec0 = IsVector(mp.PlayPauseButton) && mp.PlayPauseButton.Width >= 40 && IsVector(w.SoundsPrevBtnForTestV2117) && IsVector(w.SoundsMuteBtnForTestV2117);
                host.DoubleClickActionV2117();   // opens the sound list and starts playback
                var v = w.SoundViewV2120;
                v.SetView(true);
                bool vecStart = mp.ShowsPlayingV2121 && IsVector(mp.PlayPauseButton) && !ReferenceEquals(idle, mp.PlayPauseButton.Content) && Convert.ToString(mp.PlayPauseButton.ToolTip) == "Pause";
                Click(w.SoundsNextBtnForTestV2117);
                bool vecNext = mp.ShowsPlayingV2121 && IsVector(mp.PlayPauseButton);
                Click(v.CardPlayButtonForTestV2121(v.Visible.First(e => e.Name == "vc_one")));
                bool vecCard = v.Current.Name == "vc_one" && IsVector(mp.PlayPauseButton) && IsVector(v.CardPlayButtonForTestV2121(v.Current));
                mp.StopAndClose();
                bool vecStop = !mp.ShowsPlayingV2121 && IsVector(mp.PlayPauseButton) && Convert.ToString(mp.PlayPauseButton.ToolTip) == "Play";
                mp.SimulatePlayingForTestV2121(true);
                vecStop = vecStop && mp.ShowsPlayingV2121 && IsVector(mp.PlayPauseButton);
                mp.StopAndClose();

                vid = new AlbumVideoPlayerV216(null, Put(tmp, "clip.mp4", new byte[4]), "clip.mp4");
                mp.VolumeSlider.Value = 0.35;
                Click(mp.MuteButtonV2121);
                var vs = vid.VolumeForTestV2121;
                vs.ApplyTemplate();
                bool sameSlider = vs.IsMoveToPointEnabled && mp.VolumeSlider.IsMoveToPointEnabled && vs.Template != null && ReferenceEquals(vs.Template, mp.VolumeSlider.Template)
                    && vs.Template.FindName("PART_Track", vs) != null && Math.Abs(MediaVolumeV2121.ValueAt(vs, 45, 90) - 0.5) < 0.01;
                bool synced = sameSlider && Math.Abs(vs.Value - 0.35) < 0.001 && vid.MediaForTest.IsMuted;
                MediaVolumeV2121.ReloadForTest(-1, false);   // as after an app restart
                other = new MusicPreviewPlayerV161();
                bool restored = Math.Abs(other.VolumeSlider.Value - 0.35) < 0.001 && other.IsMutedV2121 && IsVector(other.PlayPauseButton);
                check("161. Player Play button stays a vector icon through every play-state change; volume and mute are shared by all players and remembered",
                    vec0 && vecStart && vecNext && vecCard && vecStop && synced && restored,
                    "idle=" + vec0 + " start=" + vecStart + " next=" + vecNext + " card=" + vecCard + " stop=" + vecStop + " synced=" + synced + " restored=" + restored);

                // 162: file actions and muted labels.
                var hushE = v.Visible.First(e => e.Name == "vc_hush");
                string qerr, qwav;
                bool mutedOk = hushE.Silent && ToolRevampV216.Logical(v.Root).OfType<TextBlock>().Any(t => (t.Text ?? "").Contains("vc_hush " + SoundMuteV2121.Tag))
                    && SoundMuteV2121.AllMuted(SoundBankV2120.ForMod(quiet)[0].Entries)
                    && v.Cache.Pick(SoundBankV2120.ForMod(quiet)[0].Entries, null, out qwav, out qerr) == null && qerr.Contains("muted by the mod");
                string opened = "";
                SoundSubmenuV2120.OpenLocationHookForTestV2121 = p => opened = p;
                v.Select(hushE);
                Click(v.OpenFileButtonV2121);
                Click(v.ToggleFileButtonV2121);
                string offF = Path.Combine(adir, ".vc_captain_c01.nus3audio"), offB = Path.Combine(adir, ".vc_captain_c01.nus3bank");
                HashSet<string> indexed;
                ModConflictDetector.Cache.TryGetModFiles("Voice Alpha 2121", out indexed);
                bool offOk = opened == af && File.Exists(offF) && File.Exists(offB) && !File.Exists(af) && Convert.ToString(v.ToggleFileButtonV2121.Content) == "Enable File"
                    && indexed != null && !indexed.Contains("sound/bank/fighter_voice/vc_captain_c01.nus3audio");
                bool confGone = Pump(() => rb.ConflictCount == 0 && !mgrConf("Voice Beta 2121"));
                Click(v.ToggleFileButtonV2121);
                bool onOk = File.Exists(af) && File.Exists(abank) && Pump(() => rb.ConflictCount == 1 && mgrConf("Voice Beta 2121"));
                v.Select(v.Visible.First(e => e.FilePath == aroot));
                bool rootOnlyDelete = !v.ToggleFileButtonV2121.IsEnabled && v.DeleteFileButtonV2121.IsEnabled;
                v.Select(v.Visible.First(e => e.Name == "se_hit"));
                MainWindow.ConfirmHookForTestV1514 = () => false; Click(v.DeleteFileButtonV2121);
                bool kept = File.Exists(aextra);
                MainWindow.ConfirmHookForTestV1514 = () => true; Click(v.DeleteFileButtonV2121);
                bool delOk = kept && !File.Exists(aextra) && !v.Groups.Any(g => g.FilePath == aextra) && v.ModUninstallButtonV2121 != null;
                check("162. Sound list: Open File Location, Disable / Enable and Delete per file; silent entries are labeled muted by mod",
                    mutedOk && offOk && onOk && rootOnlyDelete && delOk, "muted=" + mutedOk + " off=" + offOk + " on=" + onOk + " root=" + rootOnlyDelete + " del=" + delOk);

                // 163: shared mod-state notifier and main-list thumbnails.
                w.OpenConflictDetectorForTestV2114("Voice Beta 2121");
                foreach (Window ow in w.OwnedWindows) if (ow is ConflictDetectorDialog) det = (ConflictDetectorDialog)ow;
                bool detOpen = det != null && Pump(() => det.ReadyForTestV2121 && det.ShownModFoldersForTestV2114.Count > 0);
                bool gal0 = galConf("Voice Beta 2121");
                Click(v.ModToggleButtonV2121);   // disable from the sound list header
                bool moved = v.ModPath.IndexOf("disabled_mods", StringComparison.OrdinalIgnoreCase) >= 0 && Convert.ToString(v.ModToggleButtonV2121.Content) == "Enable Mod";
                bool extSync = Pump(() => ra.IsDisabled && rb.ConflictCount == 0 && !mgrConf("Voice Beta 2121") && !galConf("Voice Beta 2121") && det != null && det.ShownModFoldersForTestV2114.Count == 0);
                // Bring it back, then change state from the detector side.
                WorkspaceStateV217.Toggle(sd, v.ModPath, "Voice Alpha 2121", false, null);
                bool back = Pump(() => !ra.IsDisabled && rb.ConflictCount == 1 && mgrConf("Voice Beta 2121") && galConf("Voice Beta 2121") && det != null && det.ShownModFoldersForTestV2114.Count > 0
                    && Convert.ToString(v.ModToggleButtonV2121.Content) == "Disable Mod");
                if (det != null) { Pump(() => det.ReadyForTestV2121); det.DisableForTestV2121("Voice Alpha 2121"); }
                bool detSync = Pump(() => rb.ConflictCount == 0 && !mgrConf("Voice Beta 2121") && !galConf("Voice Beta 2121") && Convert.ToString(v.ModToggleButtonV2121.Content) == "Enable Mod");
                check("163. One mod-state notifier refreshes conflicts in the main list, Gallery, detector and Sounds Manager; fighter thumbnails match the main list",
                    thumbSame && conf0 && confGone && detOpen && gal0 && moved && extSync && back && detSync,
                    "thumb=" + thumbSame + " conf0=" + conf0 + " confGone=" + confGone + " detOpen=" + detOpen + " gal0=" + gal0 + " moved=" + moved + " ext=" + extSync + " back=" + back + " det=" + detSync + (detSync ? "" : " [row=" + rb.ConflictCount + " mgr=" + mgrConf("Voice Beta 2121") + " gal=" + galConf("Voice Beta 2121") + " btn=" + v.ModToggleButtonV2121.Content + " closed=" + v.Closed + " stillOn=" + Directory.Exists(a) + " ready=" + (det != null && det.ReadyForTestV2121) + " index=" + ModConflictDetector.Cache.Snapshot().Count + "]") + (det != null ? " " + det.LastErrorForTestV2121 : ""));
                // 164: Album Preview pane for videos.
                Put(Path.Combine(sd, "Nintendo", "Album", "2026", "12", "26"), "2026122610000000-00112233445566778899AABBCCDDEEFF.mp4", new byte[] { 0, 0, 0, 0 });
                album = new AlbumBrowserWindowV211(null, delegate(out string k) { k = "sd"; return new LocalSdFs(sd); }, "Main", "", null);
                album.Show();
                Pump(() => album.ShownForTestV216.Any(x => x.IsVideo));
                var clip = album.ShownForTestV216.First(x => x.IsVideo);
                AlbumEntryV211 playedClip = null;
                AlbumBrowserWindowV211.VideoPreviewPlayHookForTest = x => playedClip = x;
                AlbumVideoThumbV2111.PreviewHookForTest = p => art;
                album.SelectForTestV2122(clip);
                bool frameOk = album.VideoPreviewShownForTestV2122 && ReferenceEquals(album.PreviewImageForTestV2122.Source, art) && album.PreviewImageForTestV2122.Stretch == Stretch.Uniform
                    && !album.VideoFallbackShownForTestV2122 && album.PreviewHintForTestV2122.Visibility == Visibility.Collapsed && album.VideoCaptionForTestV2122.Visibility == Visibility.Visible;
                album.PlayVideoPreviewV2122();
                AlbumVideoThumbV2111.PreviewHookForTest = p => null;
                album.SelectForTestV2122(clip);
                bool fallbackOk = album.PreviewImageForTestV2122.Source == null && album.VideoFallbackShownForTestV2122 && album.VideoPreviewShownForTestV2122;
                album.SelectForTestV2122(null);
                bool cleared = !album.VideoPreviewShownForTestV2122 && album.VideoCaptionForTestV2122.Visibility == Visibility.Collapsed;
                check("164. Album Preview pane shows the selected video's frame with a clickable play badge, a caption below and a styled fallback",
                    frameOk && playedClip == clip && fallbackOk && cleared, "frame=" + frameOk + " play=" + (playedClip == clip) + " fallback=" + fallbackOk + " cleared=" + cleared);
            }
            catch (Exception ex) { check("161-164. v2.1.21 / v2.1.22", false, ex.ToString()); }
            finally
            {
                MainWindow.ModSyncInSelfTestV2121 = false; MainWindow.MirrorInSelfTestV2121 = false;
                SoundDecodeCacheV2120.DecodeHookForTest = null; SoundSubmenuV2120.PlayHookForTest = null; SoundSubmenuV2120.OpenLocationHookForTestV2121 = null;
                AlbumVideoThumbV2111.PreviewHookForTest = null; AlbumBrowserWindowV211.VideoPreviewPlayHookForTest = null;
                if (other != null) other.Dispose();
                foreach (Window x in new Window[] { album, vid, det, dlg, w }) if (x != null) try { x.Close(); } catch { }
                UiPrefsV166.OverridePathForTest = prevPrefs;
                MediaVolumeV2121.ReloadForTest(-1, false);
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot; MainWindow.ToggleSourceHookForTest = prevSrc; MainWindow.ConfirmHookForTestV1514 = prevConfirm;
                DisableToggle.HeartbeatHook = prevHb;
                ArcPresetToggleV1422.Enabled = prevArc; ArcPresetReader.SelectedChoiceKey = prevSel; ArcPresetReader.LastSelectedKey = prevLast;
                Program.BaseDir = prevBase;
                ModConflictDetector.Cache.Clear(); ManagerConflictCountsV2115.Clear();
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
