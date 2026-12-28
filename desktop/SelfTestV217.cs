// v2.1.7: lean self-tests - selection-gated actions, blue hover/selection parity, gallery action parity,
// workspace-aware Enabled/Disabled + conflicts (poke_kalos), card title/subtitle swap, Sounds Mod Manager tabs + SFX detection.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static bool ParityOkV217(ToolRevampHostV216 h, ListBox list, out string note)
        {
            note = "";
            if (h == null) { note = "no host"; return false; }
            list.SelectedItem = null;
            h.UpdateActionsV217();
            bool noneSel = h.AllItemButtonsDisabledV217();
            var items = list.Items.OfType<ListBoxItem>().ToList();
            if (items.Count == 0) { note = "no items"; return false; }
            list.SelectedItem = items[0];
            h.UpdateActionsV217();
            bool selEnables = h.ActionButtonsV217["Location"].IsEnabled && h.ActionButtonsV217["Toggle"].IsEnabled && h.ActionButtonsV217["Preview"].IsEnabled;
            bool revertGated = !h.ActionButtonsV217["Revert"].IsEnabled;   // no backup for test mods
            bool sourceGated = !h.MenuItemsV217["OpenSource"].IsEnabled;   // no linked source
            string[] keys = { "Preview", "Location", "Toggle", "Uninstall", "Revert", "Update", "OpenSource", "LinkSource", "Conflicts", "CopyName", "CopyPath" };
            bool parity = keys.All(k => h.MenuItemsV217.ContainsKey(k)) && new[] { "Preview", "Location", "Toggle", "Uninstall", "Revert" }.All(k => h.ActionButtonsV217.ContainsKey(k)) && h.MoreButtonV217 != null;
            list.SelectedItem = null;
            h.UpdateActionsV217();
            bool cleared = h.AllItemButtonsDisabledV217();
            bool spacing = h.ActionButtonsV217["Location"].Parent is Panel && ((Panel)h.ActionButtonsV217["Location"].Parent).Margin.Top >= 14;
            bool blue = false;
            var card = h.Gallery.Children.OfType<Border>().FirstOrDefault(b => b.Tag is ListBoxItem);
            if (card != null)
            {
                h.PaintCardV217(card, (ListBoxItem)card.Tag, true);
                bool hov = ReferenceEquals(card.Background, MainWindow.GalleryCardHoverBgV17119) && ReferenceEquals(card.BorderBrush, MainWindow.RowHoverBorderV1431);
                list.SelectedItem = (ListBoxItem)card.Tag;
                h.PaintCardV217(card, (ListBoxItem)card.Tag, true);
                bool sel = ReferenceEquals(card.Background, MainWindow.GalleryCardSelectedBgV17127) && ReferenceEquals(card.BorderBrush, MainWindow.RowHoverBorderV1431);
                blue = hov && sel;
            }
            list.SelectedItem = null;
            h.UpdateActionsV217();
            bool details = list.ItemContainerStyle != null && list.ItemContainerStyle.Triggers.Count >= 2;
            note = "noneSel=" + noneSel + " selEnables=" + selEnables + " revertGated=" + revertGated + " sourceGated=" + sourceGated + " parity=" + parity
                + " cleared=" + cleared + " spacing=" + spacing + " blue=" + blue + " details=" + details;
            return noneSel && selEnables && revertGated && sourceGated && parity && cleared && spacing && blue && details;
        }

        static void RunV217Tests(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v217_" + Guid.NewGuid().ToString("N"));
            string prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            string prevSel = ArcPresetReader.SelectedChoiceKey;
            string prevPrefs = UiPrefsV166.OverridePathForTest;
            MainWindow w = null;
            try
            {
                Directory.CreateDirectory(tmp);
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");
                string sd = Path.Combine(tmp, "sd");
                string mods = Path.Combine(sd, "ultimate", "mods");
                Action<string, string> wf = (rel, text) => { string p = Path.Combine(sd, rel.Replace('/', '\\')); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); };
                foreach (string k in new[] { "Bowser Dark World Kalos", "Indigo Plateau" })
                    wf("ultimate/mods/" + k + "/stage/poke_kalos/normal/model/bg.nutexb", "x");
                wf("ultimate/mods/Music A/stream;/sound/bgm/bgm_z_01_menu.nus3audio", "x");
                wf("ultimate/mods/Music B/stream;/sound/bgm/bgm_z_01_menu.nus3audio", "x");
                // Sound effects: bundled with a Mario model mod (slot c03) and a sound-only Mario SFX mod.
                wf("ultimate/mods/Mario SFX Bundle/sound/bank/fighter/mario/se_mario.nus3bank", "x");
                wf("ultimate/mods/Mario SFX Bundle/fighter/mario/model/body/c03/model.numdlb", "x");
                wf("ultimate/mods/Mario Voice Pack/sound/bank/fighter_voice/vc_mario_c01.nus3audio", "x");
                wf("ultimate/mods/Stage Ambience/sound/bank/stage/se_stage.nus3bank", "x");
                string cfg = "ultimate/arcropolis/config/111/222";
                wf(cfg + "/workspace", "Default");
                wf(cfg + "/workspace_list", "{\"Default\":\"presets\"}");
                // Preset enables Bowser Dark World Kalos and Music A only.
                wf(cfg + "/presets", "[" + ArcPresetReader.Hash40("sd:/ultimate/mods/Bowser Dark World Kalos") + "," + ArcPresetReader.Hash40("sd:/ultimate/mods/Music A") + ","
                    + ArcPresetReader.Hash40("sd:/ultimate/mods/Mario SFX Bundle") + "]");
                ArcPresetCacheV1426.ClearForTest();
                ArcPresetReader.InvalidateFreshChoicesV1422();
                ArcPresetReader.SelectedChoiceKey = null;

                // ---- 1. Workspace-aware scan ----
                var stages = StageModManagerV160.Scan(sd);
                var kalos = stages.Where(s => s.StageFolder == "poke_kalos").ToList();
                bool stageWs = kalos.Count == 2 && kalos.Count(s => s.Enabled) == 1 && kalos.All(s => !s.InConflict)
                    && kalos.First(s => s.ModName == "Bowser Dark World Kalos").Enabled && !kalos.First(s => s.ModName == "Indigo Plateau").Enabled;
                var music = MusicManagerV1514.ScanAllV190(sd);
                bool musicWs = music.Count == 2 && music.All(m => !m.InConflict) && music.First(m => m.ModName == "Music A").Enabled && !music.First(m => m.ModName == "Music B").Enabled;
                var wsState = WorkspaceStateV217.Read(sd, null);
                bool label = wsState.HasPreset && wsState.Label == "Workspace: Default";

                // Toggle in workspace mode edits the preset, not the folder.
                string msg = WorkspaceStateV217.Toggle(sd, Path.Combine(mods, "Indigo Plateau"), "Indigo Plateau", false, null);
                ArcPresetReader.InvalidateFreshChoicesV1422();
                var after = StageModManagerV160.Scan(sd).Where(s => s.StageFolder == "poke_kalos").ToList();
                bool toggleWs = after.All(s => s.Enabled) && after.All(s => s.InConflict) && Directory.Exists(Path.Combine(mods, "Indigo Plateau"));
                WorkspaceStateV217.Toggle(sd, Path.Combine(mods, "Indigo Plateau"), "Indigo Plateau", true, null);
                ArcPresetReader.InvalidateFreshChoicesV1422();

                // ---- 2. SFX detection ----
                var sfx = SfxScannerV217.Scan(sd);
                var bundle = sfx.FirstOrDefault(x => x.ModName == "Mario SFX Bundle");
                var voice = sfx.FirstOrDefault(x => x.ModName == "Mario Voice Pack");
                var amb = sfx.FirstOrDefault(x => x.ModName == "Stage Ambience");
                bool sfxOk = bundle != null && bundle.Fighter == "mario" && bundle.Slot == "c03" && bundle.BundledModel && bundle.Category == "Fighter SFX" && bundle.Enabled
                    && voice != null && voice.Fighter == "mario" && voice.Slot == "c01" && !voice.BundledModel && voice.Category == "Fighter Voice" && !voice.Enabled
                    && amb != null && amb.Category == "Stage SFX"
                    && bundle.Subtitle.Contains("Mario c03") && bundle.Subtitle.Contains("bundled with Mario model mod")
                    && !bundle.InConflict && !voice.InConflict;
                check("v2.1.7 workspace: poke_kalos mods not conflicting when one is disabled in the active ARCropolis workspace; music same; workspace toggle edits preset; SFX fighter/slot/bundle detection",
                    stageWs && musicWs && label && toggleWs && sfxOk,
                    "stageWs=" + stageWs + " musicWs=" + musicWs + " label=" + label + " (" + wsState.Label + ") toggleWs=" + toggleWs + " msg=" + msg + " sfx=" + sfxOk
                    + " sfxList=" + string.Join(" | ", sfx.Select(x => x.ModName + ":" + x.Fighter + ":" + x.Slot + ":" + x.BundledModel + ":" + x.Enabled + ":" + x.Category).ToArray()));

                // ---- 3. UI: gating, parity, blue, titles, tabs ----
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                w = new MainWindow(true);
                w.Show();
                var sd1 = w.BuildStageManagerDialogV160();
                sd1.Show();
                PumpV216(500);
                w.StageRefreshForTestV190();
                PumpV216(200);
                var sr = w.StageRevampForTestV216;
                var slist = ToolRevampV216.Logical(sd1).OfType<ListBox>().First();
                string n1; bool stageParity = ParityOkV217(sr, slist, out n1);
                var stageCard = sr.Gallery.Children.OfType<Border>().FirstOrDefault(b => b.Tag is ListBoxItem && ((StageModEntryV160)((ListBoxItem)b.Tag).Tag).ModName == "Indigo Plateau");
                bool stageTitle = false;
                if (stageCard != null)
                {
                    var texts = ((StackPanel)stageCard.Child).Children.OfType<TextBlock>().Select(t => t.Text).ToList();
                    stageTitle = texts.Count >= 2 && texts[0] == "Indigo Plateau" && texts[1].Contains("poke_kalos") && texts[1].IndexOf("Kalos", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                bool stageLabel = sr.Bridge != null && sr.Bridge.WorkspaceLabel != null && sr.Bridge.WorkspaceLabel.Text == "Workspace: Default";
                sd1.Close();

                var md = w.BuildMusicDialogV1514();
                md.Show();
                PumpV216(500);
                w.MusicRefreshForTestV190();
                PumpV216(200);
                bool titleOk = md.Title == "Sounds Mod Manager";
                var tabs = w.SoundsTabsForTestV217;
                bool tabsOk = tabs != null && tabs.Items.Count == 2 && Convert.ToString(((TabItem)tabs.Items[0]).Header) == "Music" && Convert.ToString(((TabItem)tabs.Items[1]).Header) == "Sound Effects";
                var mr = w.MusicRevampForTestV216;
                var mlist = ToolRevampV216.Logical((DependencyObject)((TabItem)tabs.Items[0]).Content).OfType<ListBox>().First();
                string n2; bool musicParity = ParityOkV217(mr, mlist, out n2);
                var musicCard = mr.Gallery.Children.OfType<Border>().FirstOrDefault(b => b.Tag is ListBoxItem);
                bool musicTitle = musicCard != null && ((StackPanel)musicCard.Child).Children.OfType<TextBlock>().Select(t => t.Text).First() == ((BgmTrackV1514)((ListBoxItem)musicCard.Tag).Tag).ModName;

                tabs.SelectedIndex = 1;
                PumpV216(200);
                w.SfxRefreshForTestV217();
                PumpV216(200);
                var xr = w.SfxRevampForTestV217;
                var xlist = ToolRevampV216.Logical((DependencyObject)((TabItem)tabs.Items[1]).Content).OfType<ListBox>().First();
                string n3; bool sfxParity = ParityOkV217(xr, xlist, out n3);
                bool sfxGallery = xr != null && xr.GalleryView && xr.CardCountForTest == xlist.Items.Count && xlist.Items.Count == 3;
                var sfxCard = xr.Gallery.Children.OfType<Border>().FirstOrDefault(b => b.Tag is ListBoxItem && ((SfxEntryV217)((ListBoxItem)b.Tag).Tag).ModName == "Mario SFX Bundle");
                bool sfxCardText = sfxCard != null && ((StackPanel)sfxCard.Child).Children.OfType<TextBlock>().First().Text == "Mario SFX Bundle"
                    && ((StackPanel)sfxCard.Child).Children.OfType<TextBlock>().Skip(1).First().Text.Contains("Mario c03");
                bool noBall = xr.Gallery.Children.OfType<Border>().Where(b => b.Tag is ListBoxItem).All(b => !ToolRevampV216.Logical(b).OfType<Border>().Any(t => (Convert.ToString(t.Tag) ?? "").EndsWith(":fallback", StringComparison.Ordinal)));
                md.Close();

                check("v2.1.7 UI: Stage Mod Manager + Sounds Mod Manager (Music & Sound Effects tabs) selection-gated grayed buttons, gallery action parity, blue hover/selection, button spacing, mod title as card title, workspace label",
                    stageParity && stageTitle && stageLabel && titleOk && tabsOk && musicParity && musicTitle && sfxParity && sfxGallery && sfxCardText && noBall,
                    "stageParity=" + stageParity + " [" + n1 + "] stageTitle=" + stageTitle + " stageLabel=" + stageLabel + " title=" + titleOk + " tabs=" + tabsOk
                    + " musicParity=" + musicParity + " [" + n2 + "] musicTitle=" + musicTitle + " sfxParity=" + sfxParity + " [" + n3 + "] sfxGallery=" + sfxGallery + " sfxCard=" + sfxCardText + " noBall=" + noBall);
            }
            catch (Exception ex) { check("v2.1.7 tests", false, ex.ToString()); }
            finally
            {
                if (w != null) try { w.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                ArcPresetReader.SelectedChoiceKey = prevSel;
                UiPrefsV166.OverridePathForTest = prevPrefs;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
