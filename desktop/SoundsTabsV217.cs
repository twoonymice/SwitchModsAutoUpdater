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

            ResetSoundViewV2120(win, mp);
            var refreshers = new List<Action>();
            var hosts = new List<ToolRevampHostV216>();
            var tabLists = new List<ListBox>();

            Action<string, string, string> playAudioFile = (modName, display, audioPath) =>
            {
                if (mp == null) return;
                // v2.1.20: decode the first audible entry (not always entry 1) into a temp copy, off the UI thread.
                PlayBestSoundV2120(win, mp, modName, display, audioPath);
            };

            var tabs = new TabControl { Tag = "SoundsTabsV217", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 4, 0, 0) };

            var cats = new SoundCategoryV2117[] { SoundCategoryV2117.Stages, SoundCategoryV2117.Fighters, SoundCategoryV2117.MenusUi, SoundCategoryV2117.Other };
            var headers = new string[] { "Stages", "Fighters", "Menus / UI", "Other" };
            var tags = new string[] { "SoundsStagesTabV2117", "SoundsFightersTabV2117", "SoundsMenusTabV2117", "SoundsOtherTabV2117" };

            var fastV2123 = SoundsScanCacheV2123.Active ? new SoundsSessionV2123 { Win = win, Root = root ?? "", Tabs = tabs, Sync = Program.SelfTestRunV1422 && !SoundsAsyncInSelfTestV2123 } : null;
            SoundsSessionV2123Field = fastV2123;
            buildingSessionV2123 = fastV2123;
            try {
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
                    if (SoundViewV2120 != null) { SoundViewV2120.Step(delta); return; }
                    int idx = tabs.SelectedIndex;
                    if (idx < 0 || idx >= hosts.Count) return;
                    var h = hosts[idx];
                    var lb = tabLists[idx];
                    if (lb == null || lb.Items.Count == 0) return;
                    int next = lb.SelectedIndex + delta;
                    if (next < 0) next = lb.Items.Count - 1;
                    if (next >= lb.Items.Count) next = 0;
                    lb.SelectedIndex = next;
                    if (h != null && h.PlayActionV2120 != null) h.PlayActionV2120();
                    else if (h != null && h.DoubleClickActionV2117 != null) h.DoubleClickActionV2117();
                };
                Button prevB, nextB, muteB;
                SoundPlayerIconsV2117.ApplyVectorControlsV2117(mp, () => stepTrack(-1), () => stepTrack(1), out prevB, out nextB, out muteB);
                SoundsPrevBtnForTestV2117 = prevB;
                SoundsNextBtnForTestV2117 = nextB;
                SoundsMuteBtnForTestV2117 = muteB;
                DockPanel.SetDock(mp.Bar, Dock.Bottom);
                body.Children.Add(mp.Bar);
            }

            // v2.1.20: the per-mod sound view swaps in over the tabs; the player bar stays docked below.
            var svHost = new Grid { Tag = "SoundViewHostV2120" };
            svHost.Children.Add(tabs);
            SoundViewHostV2120 = svHost;
            SoundViewTabsV2120 = tabs;
            body.Children.Add(svHost);
            SoundsTabsForTestV217 = tabs;
            tabs.SelectionChanged += (ts, te) => { if (ReferenceEquals(te.OriginalSource, tabs)) PageLoadBarV221.Pulse(win); };   // v2.2.1
            SoundsCategoryTabsForTestV2117 = tabs;
            if (StagesTabRevampForTestV2117 != null) MusicRevampForTestV216 = StagesTabRevampForTestV2117;
            MusicRefreshForTestV190 = () => { foreach (var r in refreshers) if (r != null) r(); };

            } finally { buildingSessionV2123 = null; }
            if (fastV2123 != null)
            {
                ResetMainListMirrorsV2121();
                fastV2123.Prepare = RefreshMainListMirrorsV2123;
                fastV2123.AfterRender = () => { if (SoundViewV2120 != null && ReferenceEquals(soundWinV2120, win)) SoundViewV2120.SyncModStateV2121(""); };
                MusicRefreshForTestV190 = fastV2123.Request;
                tabs.SelectedIndex = 0;
                // Several change events (and the direct refresh after them) fold into one load.
                Action<ModStateChangeV2121> onBus = c => { var co = fastV2123.Coalescer; if (co != null) co.Request(); };
                ModStateBusV2121.Subscribe(onBus);
                win.Closed += (s, e) => { ModStateBusV2121.Unsubscribe(onBus); if (ReferenceEquals(SoundsSessionV2123Field, fastV2123)) { SoundsSessionV2123Field = null; } reuseMirrorsV2123 = false; };
                win.Tag = "ToolLoadV162:pending";
                fastV2123.Start();
                return;
            }
            // v2.1.21: every tab and the open sound view follow mod changes made anywhere.
            HookSoundsSyncV2121(win, hosts);
        }
    }
}
