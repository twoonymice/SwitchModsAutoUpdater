// v2.1.17 self-tests (lean, headless, non-modal, 0 network calls, 0 audio device required):
// 147. Multi-signal source discovery + exact-name GameBanana SSBU search (mocked HTTP) + caching.
// 148. In-mod largest valid non-near-black image picker + full-resolution viewer source.
// 149. Bidirectional ARCropolis workspace toggle sync between Sounds Mod Manager and Main Mod List.
// 150. Stage Mod Manager removed; expanded Sounds Mod Manager (4 category tabs, Music/SFX sub-tabs,
//      vector media player bar, double-click autoplay, color-matched Conflicts/Details buttons without orange text).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2117
    {
        static byte[] MakeSolidPng(int w, int h, byte r, byte g, byte b)
        {
            byte[] px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255; }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2117_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                // ---- 147. Source discovery + exact-name GameBanana SSBU search (mocked HTTP) ----
                try
                {
                    ModSourceDiscoveryV2117.ClearCacheForTest();
                    ModSourceDiscoveryV2117.SearchHttpHookForTestV2117 = url =>
                    {
                        if (url.IndexOf("Dark%20Transparent%20Menu", StringComparison.OrdinalIgnoreCase) >= 0)
                            return "{\"_aRecords\":[{\"_idRow\":27762,\"_sModelName\":\"Mod\",\"_sName\":\"Dark Transparent Menu (Alpha Mode)\",\"_aSubmitter\":{\"_sName\":\"Omegah\"}},{\"_idRow\":27760,\"_sModelName\":\"Mod\",\"_sName\":\"Dark Transparent Menu (Omega Mode)\",\"_aSubmitter\":{\"_sName\":\"Omegah\"}}]}";
                        if (url.IndexOf("Dark%20Final%20Destination", StringComparison.OrdinalIgnoreCase) >= 0)
                            return "{\"_aRecords\":[{\"_idRow\":145515,\"_sModelName\":\"Mod\",\"_sName\":\"Dark Rainbow Final Destination\",\"_aSubmitter\":{\"_sName\":\"kalomaze\"}},{\"_idRow\":145514,\"_sModelName\":\"Mod\",\"_sName\":\"Dark Final Destination v0.91\",\"_aSubmitter\":{\"_sName\":\"BruhLookAtThis\"}}]}";
                        if (url.IndexOf("Vaporwave%20Results", StringComparison.OrdinalIgnoreCase) >= 0)
                            return "{\"_aRecords\":[{\"_idRow\":145569,\"_sModelName\":\"Mod\",\"_sName\":\"Synthwave Results 2\",\"_aSubmitter\":{\"_sName\":\"PK_\"}}]}";
                        return "{\"_aRecords\":[]}";
                    };

                    string dtmDir = Path.Combine(tmp, "Dark Transparent Menu Blue Wifi Glow");
                    Directory.CreateDirectory(dtmDir);
                    File.WriteAllText(Path.Combine(dtmDir, "info.toml"), "display_name = \"Dark Transparent Menu (Omega Mode)\"\nauthors = \"Omegah\"\n");

                    string dfdDir = Path.Combine(tmp, "Dark Final Destination");
                    Directory.CreateDirectory(dfdDir);

                    string vwDir = Path.Combine(tmp, "Vaporwave Results 2");
                    Directory.CreateDirectory(vwDir);

                    string readmeDir = Path.Combine(tmp, "Readme Linked Mod");
                    Directory.CreateDirectory(readmeDir);
                    File.WriteAllText(Path.Combine(readmeDir, "README.txt"), "Download updates at https://gamebanana.com/mods/555123 !");

                    string u1 = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(dtmDir, "Dark Transparent Menu Blue Wifi Glow");
                    int callsAfter1 = ModSourceDiscoveryV2117.SearchHttpCallsForTestV2117;
                    string u1Cached = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(dtmDir, "Dark Transparent Menu Blue Wifi Glow");
                    bool cacheWorked = ModSourceDiscoveryV2117.SearchHttpCallsForTestV2117 == callsAfter1;
                    string u2 = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(dfdDir, "Dark Final Destination");
                    string u3 = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(vwDir, "Vaporwave Results 2");
                    string u4 = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(readmeDir, "Readme Linked Mod");

                    bool ok147 = u1 == "https://gamebanana.com/mods/27760"
                        && u1Cached == u1
                        && cacheWorked
                        && u2 == "https://gamebanana.com/mods/145514"
                        && u3 == ""
                        && u4 == "https://gamebanana.com/mods/555123";
                    check("147. Multi-signal source discovery and exact-name GameBanana SSBU search (mocked HTTP) match exact titles, version suffixes, README links, and cache results without false positives",
                        ok147, "u1=" + u1 + " cache=" + cacheWorked + " u2=" + u2 + " u3=" + u3 + " u4=" + u4);
                }
                catch (Exception ex) { check("147. Source discovery", false, ex.ToString()); }
                finally { ModSourceDiscoveryV2117.SearchHttpHookForTestV2117 = null; }

                // ---- 148. In-mod largest valid non-near-black image picker + full-res viewer source ----
                try
                {
                    string modDir = Path.Combine(tmp, "HighResStageMod");
                    Directory.CreateDirectory(Path.Combine(modDir, "art"));
                    // Small bright icon + large near-black image + large bright subfolder preview
                    File.WriteAllBytes(Path.Combine(modDir, "icon.png"), MakeSolidPng(64, 36, 40, 140, 220));
                    File.WriteAllBytes(Path.Combine(modDir, "preview.png"), MakeSolidPng(512, 288, 5, 5, 5));   // near-black: must be skipped
                    File.WriteAllBytes(Path.Combine(modDir, "art", "preview.png"), MakeSolidPng(800, 450, 60, 180, 240));

                    string pickedPath;
                    var cardImg = ModImagePickerV2117.PickBestLocalImage(modDir, false, out pickedPath);
                    string fullLabel;
                    var fullImg = FullResViewerV2117.ResolveBestFullResLocal(modDir, "", cardImg, out fullLabel);

                    bool ok148 = cardImg != null
                        && pickedPath.EndsWith("art\\preview.png", StringComparison.OrdinalIgnoreCase)
                        && cardImg.PixelWidth <= 320
                        && fullImg != null
                        && fullImg.PixelWidth == 800
                        && fullImg.PixelHeight == 450
                        && fullLabel.EndsWith("art\\preview.png", StringComparison.OrdinalIgnoreCase);
                    check("148. In-mod image picker skips near-black images, finds subfolder previews, and full-res viewer loads full 800x450 resolution instead of downscaled card thumbnail",
                        ok148, "picked=" + pickedPath + " cardW=" + (cardImg != null ? cardImg.PixelWidth : 0) + " full=" + (fullImg != null ? fullImg.PixelWidth + "x" + fullImg.PixelHeight : "null"));
                }
                catch (Exception ex) { check("148. Image picker & full-res viewer", false, ex.ToString()); }

                // ---- 149. Bidirectional toggle sync across Sounds Mod Manager and Main Mod List ----
                MainWindow w149 = null;
                string prevRoot149 = MainWindow.ToolRootOverrideForTestV1514;
                string prevSel149 = ArcPresetReader.SelectedChoiceKey;
                try
                {
                    string sd = Path.Combine(tmp, "sd149");
                    string modA = Path.Combine(sd, "ultimate", "mods", "Dark Final Destination");
                    string modB = Path.Combine(sd, "ultimate", "mods", "Tabuu FD");
                    Directory.CreateDirectory(Path.Combine(modA, "stage", "end"));
                    Directory.CreateDirectory(Path.Combine(modB, "stage", "end"));
                    File.WriteAllText(Path.Combine(modA, "stage", "end", "model.numdlb"), "a");
                    File.WriteAllText(Path.Combine(modB, "stage", "end", "model.numdlb"), "b");

                    string cfgDir = Path.Combine(sd, "ultimate", "arcropolis", "config", "111", "222");
                    Directory.CreateDirectory(cfgDir);
                    File.WriteAllText(Path.Combine(cfgDir, "workspace"), "Default");
                    File.WriteAllText(Path.Combine(cfgDir, "workspace_list"), "{\"Default\":\"presets\"}");
                    ulong hashB = ArcPresetReader.Hash40("sd:/ultimate/mods/Tabuu FD");
                    File.WriteAllText(Path.Combine(cfgDir, "presets"), "[" + hashB + "]");

                    ArcPresetReader.SelectedChoiceKey = null;
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    MainWindow.ToolRootOverrideForTestV1514 = sd;

                    w149 = new MainWindow(true);
                    w149.Show();
                    var rowA = new ComponentRow { Component = "Dark Final Destination", ModFolder = "Dark Final Destination", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Dark Final Destination", IsDisabled = true };
                    var rowB = new ComponentRow { Component = "Tabuu FD", ModFolder = "Tabuu FD", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Tabuu FD", IsDisabled = false };
                    w149.SetPageRowsForTestV17128(true, new List<ComponentRow> { rowA, rowB });

                    // Initialize ArcState before toggling
                    WorkspaceStateV217.NotifyChangedV2117(sd, true);
                    w149.SyncMainListFromWorkspaceV2117();
                    bool initiallyDisabled = rowA.IsDisabled && !rowB.IsDisabled;

                    // Toggle Dark Final Destination ON via WorkspaceStateV217.Toggle (same path Sounds Manager uses)
                    string msg = WorkspaceStateV217.Toggle(sd, modA, "Dark Final Destination", false, null);
                    w149.SyncMainListFromWorkspaceV2117();

                    bool nowEnabledInMain = !rowA.IsDisabled;
                    bool nowEnabledInWs = WorkspaceStateV217.Read(sd, null).IsEnabled(modA);
                    bool ok149 = initiallyDisabled && nowEnabledInMain && nowEnabledInWs;
                    check("149. Toggling a mod in Sounds Mod Manager updates the active ARCropolis workspace preset and syncs the main mod list enabled state immediately",
                        ok149, "initDis=" + initiallyDisabled + " mainEn=" + nowEnabledInMain + " wsEn=" + nowEnabledInWs + " msg=" + msg);
                }
                catch (Exception ex) { check("149. Toggle sync", false, ex.ToString()); }
                finally
                {
                    if (w149 != null) try { w149.Close(); } catch { }
                    MainWindow.ToolRootOverrideForTestV1514 = prevRoot149;
                    ArcPresetReader.SelectedChoiceKey = prevSel149;
                }

                // ---- 150. Stage Manager removed; expanded Sounds Mod Manager tabs, vector player, double-click autoplay, clean buttons ----
                MainWindow w150 = null;
                string prevRoot150 = MainWindow.ToolRootOverrideForTestV1514;
                try
                {
                    string sd = Path.Combine(tmp, "sd150");
                    Directory.CreateDirectory(Path.Combine(sd, "ultimate", "mods", "StageOne", "stage", "end"));
                    Directory.CreateDirectory(Path.Combine(sd, "ultimate", "mods", "StageOne", "stream;", "sound", "bgm"));
                    File.WriteAllBytes(Path.Combine(sd, "ultimate", "mods", "StageOne", "stream;", "sound", "bgm", "bgm_a01_end.nus3audio"), new byte[] { 1, 2, 3 });
                    Directory.CreateDirectory(Path.Combine(sd, "ultimate", "mods", "StageTwo", "stage", "end"));
                    File.WriteAllText(Path.Combine(sd, "ultimate", "mods", "StageOne", "stage", "end", "x.numdlb"), "1");
                    File.WriteAllText(Path.Combine(sd, "ultimate", "mods", "StageTwo", "stage", "end", "x.numdlb"), "2");
                    Directory.CreateDirectory(Path.Combine(sd, "ultimate", "mods", "MarioVoice", "sound", "bank", "fighter_voice"));
                    File.WriteAllBytes(Path.Combine(sd, "ultimate", "mods", "MarioVoice", "sound", "bank", "fighter_voice", "vc_mario_c01.nus3audio"), new byte[] { 1, 2, 3 });
                    Directory.CreateDirectory(Path.Combine(sd, "ultimate", "mods", "MenuBgm", "stream;", "sound", "bgm"));
                    File.WriteAllBytes(Path.Combine(sd, "ultimate", "mods", "MenuBgm", "stream;", "sound", "bgm", "bgm_z_01_menu.nus3audio"), new byte[] { 1, 2, 3 });

                    MainWindow.ToolRootOverrideForTestV1514 = sd;
                    w150 = new MainWindow(true);
                    w150.Show();

                    // Verify Stage Mod Manager button is removed from Smash Tools bar
                    string toolLabels = string.Join("|", w150.SmashToolButtonsForTestV190.Select(b => Convert.ToString(b.Content)).ToArray());
                    bool stageRemoved = !toolLabels.Contains("Stage Mod Manager") && toolLabels.Contains("Sounds Mod Manager");

                    string playedMod = "", playedAudio = "";
                    w150.SoundsAutoplayHookForTestV2117 = (m, p) => { playedMod = m; playedAudio = p; };

                    var dlg = w150.BuildMusicDialogV1514();
                    dlg.Show();

                    var tabs = w150.SoundsCategoryTabsForTestV2117;
                    string tabNames = tabs == null ? "" : string.Join("|", tabs.Items.OfType<TabItem>().Select(t => Convert.ToString(t.Header)).ToArray());
                    bool tabsOk = tabNames == "Stages|Fighters|Menus / UI|Other";

                    bool vectorControlsOk = w150.SoundsPrevBtnForTestV2117 != null && w150.SoundsNextBtnForTestV2117 != null && w150.SoundsMuteBtnForTestV2117 != null;

                    var stagesHost = w150.StagesTabRevampForTestV2117;
                    bool autoplayOk = false;
                    bool noOrangeConflictText = true;
                    if (stagesHost != null && stagesHost.ListForTest != null && stagesHost.ListForTest.Items.Count > 0)
                    {
                        // Select StageOne and trigger double-click autoplay
                        foreach (var item in stagesHost.ListForTest.Items.OfType<ListBoxItem>())
                        {
                            var st = item.Tag as StageModEntryV160;
                            if (st != null && st.ModName == "StageOne") { stagesHost.ListForTest.SelectedItem = item; break; }
                        }
                        if (stagesHost.DoubleClickActionV2117 != null) stagesHost.DoubleClickActionV2117();
                        autoplayOk = playedMod == "StageOne" && playedAudio.EndsWith("bgm_a01_end.nus3audio", StringComparison.OrdinalIgnoreCase);

                        // Verify no card has inline "CONFLICT:" orange text
                        foreach (var tb in ToolRevampV216.Logical(stagesHost.Gallery).OfType<TextBlock>())
                            if ((tb.Text ?? "").Contains("CONFLICT:")) noOrangeConflictText = false;
                    }
                    dlg.Close();

                    bool ok150 = stageRemoved && tabsOk && vectorControlsOk && autoplayOk && noOrangeConflictText;
                    check("150. Stage Mod Manager removed; Sounds Mod Manager has Stages/Fighters/Menus/Other tabs, vector player controls, double-click autoplay, and clean conflict buttons without orange inline text",
                        ok150, "tools=" + toolLabels + " tabs=" + tabNames + " vec=" + vectorControlsOk + " autoplay=" + autoplayOk + " (" + playedMod + ":" + playedAudio + ") noOrange=" + noOrangeConflictText);
                }
                catch (Exception ex) { check("150. Expanded Sounds Mod Manager", false, ex.ToString()); }
                finally
                {
                    if (w150 != null) try { w150.Close(); } catch { }
                    MainWindow.ToolRootOverrideForTestV1514 = prevRoot150;
                }
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
    }
}
