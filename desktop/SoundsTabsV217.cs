// v2.1.17 (Eric): Expanded Sounds Mod Manager (replaces Stage Mod Manager).
// Top-level category tabs: Stages, Fighters, Menus / UI, Other — each with All / Music / Sound Effects sub-tabs,
// Gallery / Details views, color-matched Conflicts (N) + Details buttons, vector media player bar, double-click autoplay,
// and bidirectional WorkspaceStateV217 toggle sync with the main mod list. Works in Hardware Mode and Emulator Mode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        internal ToolRevampHostV216 SfxRevampForTestV217;
        internal TabControl SoundsTabsForTestV217;
        internal Action SfxRefreshForTestV217;

        internal void AddSoundsTabsV217(Window win, DockPanel body, string root)
        {
            var mp = MediaPlayerBarV161;
            body.Children.Clear();

            var refreshers = new List<Action>();
            var hosts = new List<ToolRevampHostV216>();
            var tabLists = new List<ListBox>();

            Action<string, string, string> playAudioFile = (modName, display, audioPath) =>
            {
                if (mp == null) return;
                mp.StopAndClose();
                if (!string.IsNullOrEmpty(modName) && !string.IsNullOrEmpty(root))
                    mp.SetThumbnail(Path.Combine(root, "ultimate", "mods", modName), modName);

                if (string.IsNullOrEmpty(audioPath) || !File.Exists(audioPath))
                {
                    mp.NowPlayingText.Text = "No playable audio in this mod" + (string.IsNullOrEmpty(display) ? "" : " (" + display + ")");
                    return;
                }
                if (!SoundAudioDiscoveryV2118.IsPlayableAudioFile(audioPath) && !(Path.GetExtension(audioPath) ?? "").Equals(".nus3bank", StringComparison.OrdinalIgnoreCase))
                {
                    mp.NowPlayingText.Text = "Unsupported format: " + (Path.GetExtension(audioPath) ?? "");
                    return;
                }
                string ext = (Path.GetExtension(audioPath) ?? "").ToLowerInvariant();
                if (ext == ".wav" || ext == ".mp3")
                {
                    mp.Open(audioPath, display);
                    return;
                }
                if (!VgmstreamV1514.Installed)
                {
                    mp.NowPlayingText.Text = "Cannot play " + display + ": vgmstream-cli is not installed (needed to decode " + ext + ")";
                    if (Program.SelfTestRunV1422) return;
                    if (!ConfirmV1514(win, "Audio preview needs vgmstream-cli, which is not bundled. Download the official vgmstream-win64.zip from GitHub (vgmstream/vgmstream) into tools/vgmstream/?")) return;
                    DownloadVgmstreamV1514();
                    if (!VgmstreamV1514.Installed) return;
                }
                string wav = Path.Combine(Path.GetTempPath(), "sua_preview_" + Guid.NewGuid().ToString("N") + ".wav");
                string err;
                if (VgmstreamV1514.DecodeToWav(audioPath, wav, out err).Length == 0)
                {
                    mp.NowPlayingText.Text = "Unsupported format: " + ext + " (" + Path.GetFileName(audioPath) + ")" + (string.IsNullOrEmpty(err) ? "" : " - " + err);
                    return;
                }
                if (!mp.Open(wav, display))
                    mp.NowPlayingText.Text = "Could not play " + display + " (decoded audio could not be opened)";
            };

            var tabs = new TabControl { Tag = "SoundsTabsV217", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 4, 0, 0) };

            var cats = new SoundCategoryV2117[] { SoundCategoryV2117.Stages, SoundCategoryV2117.Fighters, SoundCategoryV2117.MenusUi, SoundCategoryV2117.Other };
            var headers = new string[] { "Stages", "Fighters", "Menus / UI", "Other" };
            var tags = new string[] { "SoundsStagesTabV2117", "SoundsFightersTabV2117", "SoundsMenusTabV2117", "SoundsOtherTabV2117" };

            for (int i = 0; i < cats.Length; i++)
            {
                Action refTab;
                ToolRevampHostV216 hostTab;
                var tabBody = BuildExpandedSoundsCategoryTabV2117(win, root, cats[i], mp, playAudioFile, out refTab, out hostTab);
                refreshers.Add(refTab);
                hosts.Add(hostTab);
                tabLists.Add(hostTab != null ? hostTab.ListForTest : null);
                tabs.Items.Add(new TabItem { Header = headers[i], Content = tabBody, Tag = tags[i] });
                if (cats[i] == SoundCategoryV2117.Fighters)
                {
                    SfxRevampForTestV217 = hostTab;
                    SfxRefreshForTestV217 = refTab;
                }
            }

            // Vector media player bar docked at bottom across all tabs.
            if (mp != null)
            {
                Action<int> stepTrack = delta =>
                {
                    int idx = tabs.SelectedIndex;
                    if (idx < 0 || idx >= hosts.Count) return;
                    var h = hosts[idx];
                    var lb = tabLists[idx];
                    if (lb == null || lb.Items.Count == 0) return;
                    int next = lb.SelectedIndex + delta;
                    if (next < 0) next = lb.Items.Count - 1;
                    if (next >= lb.Items.Count) next = 0;
                    lb.SelectedIndex = next;
                    if (h != null && h.DoubleClickActionV2117 != null) h.DoubleClickActionV2117();
                };
                Button prevB, nextB, muteB;
                SoundPlayerIconsV2117.ApplyVectorControlsV2117(mp, () => stepTrack(-1), () => stepTrack(1), out prevB, out nextB, out muteB);
                SoundsPrevBtnForTestV2117 = prevB;
                SoundsNextBtnForTestV2117 = nextB;
                SoundsMuteBtnForTestV2117 = muteB;
                DockPanel.SetDock(mp.Bar, Dock.Bottom);
                body.Children.Add(mp.Bar);
            }

            body.Children.Add(tabs);
            SoundsTabsForTestV217 = tabs;
            SoundsCategoryTabsForTestV2117 = tabs;
            if (StagesTabRevampForTestV2117 != null) MusicRevampForTestV216 = StagesTabRevampForTestV2117;
            MusicRefreshForTestV190 = () => { foreach (var r in refreshers) if (r != null) r(); };

            // Keep open Sounds Mod Manager synced when the main mod list toggles a mod.
            Action<string> syncHandler = changedRoot =>
            {
                try
                {
                    if (win.Dispatcher.HasShutdownStarted) return;
                    win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            int idx = tabs.SelectedIndex;
                            if (idx >= 0 && idx < refreshers.Count && refreshers[idx] != null) refreshers[idx]();
                        }
                        catch { }
                    }));
                }
                catch { }
            };
            WorkspaceStateV217.WorkspaceToggledV2117 += syncHandler;
            win.Closed += (s, e) => { WorkspaceStateV217.WorkspaceToggledV2117 -= syncHandler; };
        }
    }
}
