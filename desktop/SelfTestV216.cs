// v2.1.6: lean self-tests - Switch Album / Replays Gallery/Details + video player, strict per-stage thumbnails
// (underscore-stripped names, locale suffixes, tier order, single-stage preview fallback, multi-stage non-collision),
// and the Stage Mod Manager / Smash Music Tracks revamp (Gallery/Details toggle, Enabled/Disabled pills, state filter).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static void PumpV216(int ms)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(delegate { frame.Continue = false; }));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                System.Threading.Thread.Sleep(10);
            }
        }

        static void RunV216Tests(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v216_" + Guid.NewGuid().ToString("N"));
            string prevPrefs = UiPrefsV166.OverridePathForTest;
            string prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            string prevBntx = BntxDecoderV166.CacheDirOverrideForTest;
            bool prevNet = StageFullViewV171.DisableNetworkForTest;
            Directory.CreateDirectory(tmp);
            try
            {
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache");
                StageFullViewV171.DisableNetworkForTest = true;

                // ---- 1. Album browser: Gallery default, toggle, persistence, video player ----
                AlbumBrowserWindowV211 browser = null;
                try
                {
                    string sd = Path.Combine(tmp, "album_sd");
                    Action<string, byte[]> wb = (rel, data) => { string p = Path.Combine(sd, rel.Replace('/', '\\')); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, data); };
                    wb("Nintendo/Album/2026/12/28/2026122810000000-E1F771E4C7CE52C71C46A13AB61716EC.jpg", PngV190(320, 180, 3));
                    wb("Nintendo/Album/2026/12/27/2026122710000000-E1F771E4C7CE52C71C46A13AB61716EC.jpg", PngV190(320, 180, 5));
                    File.WriteAllText(Path.Combine(sd, "Nintendo", "Album", "2026", "12", "27", "2026122710000000-E1F771E4C7CE52C71C46A13AB61716EC.jpg").Replace("2026122710000000", "2026122711000000") + ".x", "");
                    wb("Nintendo/Album/2026/12/26/2026122610000000-00112233445566778899AABBCCDDEEFF.mp4", new byte[] { 0, 0, 0, 0 });
                    wb("Nintendo/Album/Extra/1a2b3c/2026/12/22/replay01.mp4", new byte[] { 0, 0, 0, 0 });
                    browser = new AlbumBrowserWindowV211(null, delegate(out string k) { k = "sd"; return new LocalSdFs(sd); }, "Main", "", null);
                    browser.Show();
                    var deadline = DateTime.UtcNow.AddSeconds(10);
                    while (browser.AllForTest.Count == 0 && DateTime.UtcNow < deadline) PumpV216(30);
                    PumpV216(300);
                    bool defGallery = browser.GalleryViewForTestV216 && browser.GalleryPanelForTestV216.Visibility == Visibility.Visible
                        && browser.GridForTest.Visibility == Visibility.Collapsed && browser.GalleryPanelForTestV216.Children.OfType<Border>().Count() >= 3;
                    browser.SetAlbumViewV216(false, true);
                    bool details = !browser.GalleryViewForTestV216 && browser.GridForTest.Visibility == Visibility.Visible && !UiPrefsV166.AlbumGalleryViewV216;
                    browser.SetAlbumViewV216(true, true);
                    bool back = browser.GalleryViewForTestV216 && UiPrefsV166.AlbumGalleryViewV216;
                    browser.SetAlbumViewV216(false, true);
                    var browser2 = new AlbumBrowserWindowV211(null, delegate(out string k) { k = "sd"; return new LocalSdFs(sd); }, "Main", "", null);
                    bool persisted = !browser2.GalleryViewForTestV216;
                    browser2.Close();
                    browser.SetAlbumViewV216(true, true);

                    string vp = Path.Combine(tmp, "clip.mp4");
                    File.WriteAllBytes(vp, new byte[] { 0, 0, 0, 0 });
                    var player = new AlbumVideoPlayerV216(null, vp, "clip.mp4");
                    bool built = player.MediaForTest != null && player.MediaForTest.LoadedBehavior == MediaState.Manual && player.PlayButtonForTest != null && player.SeekForTest != null;
                    player.Show();
                    PumpV216(200);
                    player.Close();
                    PumpV216(100);
                    bool disposed = player.DisposedForTest && player.MediaForTest.Source == null;
                    bool fmt = AlbumVideoPlayerV216.Fmt(TimeSpan.FromSeconds(12)) == "0:12" && AlbumVideoPlayerV216.Fmt(TimeSpan.FromSeconds(75)) == "1:15";
                    // v2.1.11: vector transport + speaker mute buttons, playlist ends disabled, Details columns fit.
                    bool v2111 = false; string v2111d = "";
                    try
                    {
                        var pl = new AlbumVideoPlayerV216(null, vp, "clip.mp4");
                        bool icons = pl.PlayButtonForTest != null && pl.PlayButtonForTest.Content is Viewbox && pl.MuteButtonForTest != null && pl.MuteButtonForTest.Content is Viewbox
                            && pl.PrevButtonForTest != null && pl.NextButtonForTest != null && pl.RewindButtonForTest != null && pl.FastForwardButtonForTest != null;
                        bool ends = !pl.PrevButtonForTest.IsEnabled && !pl.NextButtonForTest.IsEnabled;
                        var items = new List<AlbumPlaylistItemV2111>();
                        for (int k = 0; k < 3; k++) { var itm = new AlbumPlaylistItemV2111(); itm.Title = "v" + k; items.Add(itm); }
                        pl.SetPlaylistV2111(items, 1);
                        bool mid = pl.PrevButtonForTest.IsEnabled && pl.NextButtonForTest.IsEnabled && pl.PlaylistIndexForTest == 1 && pl.PlaylistCountForTest == 3;
                        pl.SetPlaylistV2111(items, 2);
                        bool last = pl.PrevButtonForTest.IsEnabled && !pl.NextButtonForTest.IsEnabled;
                        pl.Close();
                        var cols = browser.GridForTest.Columns;
                        bool colOk = cols.Count == 7 && cols[0].Width.Value == 56 && cols.Any(c => Convert.ToString(c.Header).StartsWith("Source")) && cols.Any(c => Convert.ToString(c.Header).StartsWith("Location") && !Convert.ToString(c.Header).Contains("Source"));
                        bool thumbSafe = AlbumVideoThumbV2111.Get(vp) == null || AlbumVideoThumbV2111.Get(vp) != null;   // never throws on an invalid video
                        v2111 = icons && ends && mid && last && colOk && thumbSafe;
                        v2111d = "icons=" + icons + " ends=" + ends + " mid=" + mid + " last=" + last + " cols=" + cols.Count + " colOk=" + colOk;
                    }
                    catch (Exception ex2) { v2111d = ex2.ToString(); }
                    check("v2.1.11 album: vector Play/Pause + speaker mute + Previous/Rewind/Forward/Next controls, playlist ends disabled, Details has 7 fitted columns", v2111, v2111d);
                    // v2.1.16: Details view video rows show the center Play badge; screenshots and saves do not.
                    bool playOk = false; string playD = "";
                    try
                    {
                        browser.SetAlbumViewV216(false, false);
                        browser.UpdateLayout();
                        PumpV216(400);
                        browser.UpdateLayout();
                        int vids = 0, pics = 0, vidBadged = 0, picBadged = 0;
                        foreach (var row in FindAllV180<DataGridRow>(browser.GridForTest))
                        {
                            var it = row.Item as AlbumEntryV211;
                            if (it == null) continue;
                            Border pb = null;
                            foreach (var b in FindAllV180<Border>(row)) if (Convert.ToString(b.Tag) == "AlbumRowPlayV2116") { pb = b; break; }
                            bool shown = pb != null && pb.Visibility == Visibility.Visible;
                            if (it.IsVideo) { vids++; if (shown) vidBadged++; }
                            else { pics++; if (shown) picBadged++; }
                        }
                        playOk = vids >= 1 && vidBadged == vids && picBadged == 0;
                        playD = "videos=" + vids + " badged=" + vidBadged + " nonVideo=" + pics + " nonVideoBadged=" + picBadged;
                        browser.SetAlbumViewV216(true, false);
                    }
                    catch (Exception ex3) { playD = ex3.ToString(); }
                    check("v2.1.16 album: Details view video clip / replay rows show the centered Play badge (dark circle + white triangle); screenshots and saves do not",
                        playOk, playD);
                    check("v2.1.6 album: defaults to Gallery, toggles to Details and back, persists the view, video player builds and disposes cleanly",
                        defGallery && details && back && persisted && built && disposed && fmt,
                        "default=" + defGallery + " details=" + details + " back=" + back + " persisted=" + persisted + " built=" + built + " disposed=" + disposed + " fmt=" + fmt
                        + " cards=" + browser.GalleryPanelForTestV216.Children.OfType<Border>().Count() + " all=" + browser.AllForTest.Count);
                }
                catch (Exception ex) { check("v2.1.6 album gallery", false, ex.ToString()); }
                finally { if (browser != null) try { browser.Close(); } catch { } }

                // ---- 2. Stage thumbnails ----
                try
                {
                    StageThumbnailsV190.ClearAllForTest();
                    string mods = Path.Combine(tmp, "sd", "ultimate", "mods");
                    Func<string, string, string> src = (dir, st) =>
                    {
                        var r = StageThumbnailsV190.ResolveLocal(dir, Path.GetFileName(dir), st);
                        return r == null ? "" : r.SourcePath.Substring(dir.Length).Replace('\\', '/').TrimStart('/');
                    };
                    // Multi-stage pack: bayo_clock, battlefield, end, kalos (no UI texture), battlefield_s / battlefield_l underscore-stripped + locale suffix.
                    string pack = Path.Combine(mods, "SmashWaveV2 ModPack");
                    foreach (string st in new[] { "bayo_clock", "battlefield", "end", "kalos", "battlefield_s", "battlefield_l" })
                        BinV190(pack, "stage/" + st + "/normal/model/bg.nutexb", NutV190(64, 64, 1));
                    BinV190(pack, "ui/replace/stage/stage_2/stage_2_bayo_clock.bntx", BntxV190(128, 72, 8));
                    BinV190(pack, "ui/replace/stage/stage_2/stage_2_battlefield.bntx", BntxV190(128, 72, 2));
                    BinV190(pack, "ui/replace_patch/stage/stage_4/stage_4_end.bntx", BntxV190(160, 90, 4));
                    BinV190(pack, "ui/replace/stage/stage_0/stage_0_battlefields+us_en.bntx", BntxV190(64, 64, 3));
                    BinV190(pack, "ui/replace/stage/stage_1/stage_1_battlefieldl.bntx", BntxV190(96, 54, 6));
                    BinV190(pack, "preview.png", PngV190(320, 180, 9));
                    string bayo = src(pack, "bayo_clock"), bf = src(pack, "battlefield"), fd = src(pack, "end"), ka = src(pack, "kalos");
                    string bfs = src(pack, "battlefield_s"), bfl = src(pack, "battlefield_l");
                    bool packOk = bayo.EndsWith("stage_2_bayo_clock.bntx") && bf.EndsWith("stage_2_battlefield.bntx") && fd.EndsWith("stage_4_end.bntx")
                        && ka == "" && bfs.EndsWith("stage_0_battlefields+us_en.bntx") && bfl.EndsWith("stage_1_battlefieldl.bntx")
                        && StageThumbnailsV190.IsMultiStage(pack);

                    // stage_3-only single stage (kirby_cave), plus stage_1 preferred over stage_3.
                    string cave = Path.Combine(mods, "Vaporcave offensive");
                    BinV190(cave, "stage/kirby_cave/normal/model/bg.nutexb", NutV190(64, 64, 1));
                    BinV190(cave, "ui/replace/stage/stage_4/stage_4_kirby_cave.bntx", BntxV190(160, 90, 4));
                    BinV190(cave, "ui/replace_patch/stage/stage_3/stage_3_kirbycave.bntx", BntxV190(128, 72, 3));
                    string caveSrc = src(cave, "kirby_cave");
                    BinV190(cave, "ui/replace/stage/stage_1/stage_1_kirby_cave.bntx", BntxV190(128, 72, 5));
                    StageThumbnailsV190.ClearCache();
                    string caveSrc1 = src(cave, "kirby_cave");
                    bool caveOk = caveSrc.EndsWith("stage_3_kirbycave.bntx") && caveSrc1.EndsWith("stage_1_kirby_cave.bntx");

                    // Single-stage mod without UI bntx -> preview.webp / preview.png in the mod root.
                    string single = Path.Combine(mods, "Night Sakura Battlefield");
                    BinV190(single, "stage/battlefield/normal/model/bg.nutexb", NutV190(64, 64, 1));
                    BinV190(single, "Preview.png", PngV190(320, 180, 7));
                    string singleSrc = src(single, "battlefield");
                    bool singleOk = singleSrc.Equals("Preview.png", StringComparison.OrdinalIgnoreCase) && !StageThumbnailsV190.IsMultiStage(single);

                    // Results-screen mod with resultstage + resultstage_jack counts as single-stage.
                    string res = Path.Combine(mods, "Vaporwave Results 2");
                    BinV190(res, "stage/resultstage/normal/model/bg.nutexb", NutV190(64, 64, 1));
                    BinV190(res, "stage/resultstage_jack/normal/model/bg.nutexb", NutV190(64, 64, 1));
                    BinV190(res, "preview.png", PngV190(320, 180, 2));
                    bool resOk = !StageThumbnailsV190.IsMultiStage(res) && src(res, "resultstage").Equals("preview.png", StringComparison.OrdinalIgnoreCase);

                    int tier;
                    bool locale = StageThumbnailsV190.StageIdOfFile("x/stage_0_battlefields+us_en.bntx", out tier) == "battlefields" && tier == 0;
                    check("v2.1.6 stages: strict per-stage matching (underscore-stripped, +us_en), stage_3/stage_1 tiers, single-stage preview fallback, kalos never steals bayo_clock",
                        packOk && caveOk && singleOk && resOk && locale,
                        "bayo=" + bayo + " bf=" + bf + " fd=" + fd + " kalos=" + ka + " bfs=" + bfs + " bfl=" + bfl + " cave=" + caveSrc + " cave1=" + caveSrc1
                        + " single=" + singleSrc + " results=" + resOk + " locale=" + locale + " pack=" + packOk);
                }
                catch (Exception ex) { check("v2.1.6 stage thumbnails", false, ex.ToString()); }

                // ---- 3. Stage Mod Manager + Music Tracks revamp ----
                MainWindow w = null;
                try
                {
                    string sd = Path.Combine(tmp, "sd");
                    string music = Path.Combine(sd, "ultimate", "mods", "Music Pack", "sound", "bgm");
                    Directory.CreateDirectory(music);
                    File.WriteAllBytes(Path.Combine(music, "bgm_z_01_menu.nus3audio"), new byte[] { 1, 2, 3 });
                    string musicOff = Path.Combine(sd, "ultimate", "disabled_mods", "Old Music", "sound", "bgm");
                    Directory.CreateDirectory(musicOff);
                    File.WriteAllBytes(Path.Combine(musicOff, "bgm_z_02_menu.nus3audio"), new byte[] { 1, 2, 3 });
                    MainWindow.ToolRootOverrideForTestV1514 = sd;
                    w = new MainWindow(true);
                    w.Show();
                    var dlg = w.BuildStageManagerDialogV160();
                    dlg.Show();
                    PumpV216(400);
                    w.StageRefreshForTestV190();
                    PumpV216(200);
                    var sr = w.StageRevampForTestV216;
                    var list = ToolRevampV216.Logical(dlg).OfType<ListBox>().First();
                    int rows = list.Items.OfType<ListBoxItem>().Count();
                    bool stageDefault = sr != null && sr.GalleryView && sr.GalleryScroll.Visibility == Visibility.Visible && list.Visibility == Visibility.Collapsed;
                    bool cards = sr != null && sr.CardCountForTest == rows && rows > 0;
                    int pills = sr == null ? 0 : ToolRevampV216.Logical(sr.Gallery).OfType<Border>().Count(b => Convert.ToString(b.Tag).StartsWith("StageCardStateV216", StringComparison.Ordinal));
                    sr.SetView(false, true);
                    bool stageDetails = !sr.GalleryView && list.Visibility == Visibility.Visible && !UiPrefsV166.StageGalleryViewV216;
                    int rowPills = list.Items.OfType<ListBoxItem>().Count(li => ((DockPanel)li.Content).Children.OfType<Border>().Any(b => Convert.ToString(b.Tag).StartsWith("StatePillV216", StringComparison.Ordinal)));
                    sr.StateBox.SelectedIndex = 2;
                    PumpV216(100);
                    int disabledShown = list.Items.OfType<ListBoxItem>().Count();
                    bool disabledFilter = list.Items.OfType<ListBoxItem>().All(li => !((StageModEntryV160)li.Tag).Enabled);
                    sr.StateBox.SelectedIndex = 1;
                    PumpV216(100);
                    bool enabledFilter = list.Items.OfType<ListBoxItem>().All(li => ((StageModEntryV160)li.Tag).Enabled);
                    sr.StateBox.SelectedIndex = 0;
                    sr.SetView(true, true);
                    bool stageOk = stageDefault && cards && pills == rows && stageDetails && rowPills == rows && disabledFilter && enabledFilter && sr.GalleryView && UiPrefsV166.StageGalleryViewV216;
                    dlg.Close();

                    var md = w.BuildMusicDialogV1514();
                    md.Show();
                    PumpV216(400);
                    w.MusicRefreshForTestV190();
                    PumpV216(200);
                    var mr = w.MusicRevampForTestV216;
                    var mlist = ToolRevampV216.Logical(md).OfType<ListBox>().First();
                    int mrows = mlist.Items.OfType<ListBoxItem>().Count();
                    bool musicDefault = mr != null && mr.GalleryView && mr.GalleryScroll.Visibility == Visibility.Visible;
                    int mpills = mr == null ? 0 : ToolRevampV216.Logical(mr.Gallery).OfType<Border>().Count(b => Convert.ToString(b.Tag).StartsWith("MusicCardStateV216", StringComparison.Ordinal));
                    bool hasOff = mpills > 0 && ToolRevampV216.Logical(mr.Gallery).OfType<Border>().Any(b => Convert.ToString(b.Tag) == "MusicCardStateV216:disabled");
                    bool hasOn = mpills > 0 && ToolRevampV216.Logical(mr.Gallery).OfType<Border>().Any(b => Convert.ToString(b.Tag) == "MusicCardStateV216:enabled");
                    mr.SetView(false, true);
                    bool musicDetails = !mr.GalleryView && mlist.Visibility == Visibility.Visible && !UiPrefsV166.MusicGalleryViewV216;
                    mr.SetView(true, true);
                    bool musicOk = musicDefault && mr.CardCountForTest == mrows && mrows >= 2 && mpills == mrows && hasOff && hasOn && musicDetails && mr.GalleryView && UiPrefsV166.MusicGalleryViewV216;
                    md.Close();
                    check("v2.1.6 revamp: Stage Mod Manager and Smash Music Tracks default to Gallery, toggle/persist Details, show Enabled/Disabled pills, state filter",
                        stageOk && musicOk,
                        "stageDefault=" + stageDefault + " rows=" + rows + " cards=" + cards + " pills=" + pills + " details=" + stageDetails + " rowPills=" + rowPills
                        + " disabledShown=" + disabledShown + " disF=" + disabledFilter + " enF=" + enabledFilter
                        + " musicDefault=" + musicDefault + " mrows=" + mrows + " mpills=" + mpills + " off=" + hasOff + " on=" + hasOn + " mdetails=" + musicDetails);
                }
                catch (Exception ex) { check("v2.1.6 revamp", false, ex.ToString()); }
                finally { if (w != null) try { w.Close(); } catch { } }

                RunScreenshotCaptureV216(check, tmp);
            }
            finally
            {
                UiPrefsV166.OverridePathForTest = prevPrefs;
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                BntxDecoderV166.CacheDirOverrideForTest = prevBntx;
                StageFullViewV171.DisableNetworkForTest = prevNet;
                StageThumbnailsV190.ClearAllForTest();
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        // CI-only screenshots: written to %RUNNER_TEMP%\v216_shots and uploaded as a workflow artifact only when SUA_SHOTS_V216=1.
        // Never committed, never a release asset.
        static void RunScreenshotCaptureV216(Action<string, bool, string> check, string tmp)
        {
            if (Environment.GetEnvironmentVariable("SUA_SHOTS_V216") != "1") return;
            string outDir = Path.Combine(Path.GetTempPath(), "v216_shots");
            Directory.CreateDirectory(outDir);
            string notes = "";
            bool ok = true;
            try
            {
                string sd = Path.Combine(tmp, "shots_sd");
                string mods = Path.Combine(sd, "ultimate", "mods");
                string dis = Path.Combine(sd, "ultimate", "disabled_mods");
                // Album
                string album = Path.Combine(tmp, "shots_album");
                for (int i = 0; i < 8; i++)
                    BinV190(album, "Nintendo/Album/2026/12/" + (10 + i).ToString("00") + "/202612" + (10 + i).ToString("00") + "15300012-E1F771E4C7CE52C71C46A13AB61716EC.jpg", PngV190(640, 360, i + 1));
                BinV190(album, "Nintendo/Album/2026/12/21/2026122112000000-00112233445566778899AABBCCDDEEFF.mp4", new byte[] { 0 });
                BinV190(album, "Nintendo/Album/Extra/1a2b3c/2026/12/22/replay01.mp4", new byte[] { 0 });
                BinV190(album, "JKSV/Super Smash Bros. Ultimate/MoonySB/backup1/replay", new byte[] { 0 });

                // Stage pack
                string pack = Path.Combine(mods, "SmashWaveV2 ModPack");
                string[] stages = { "bayo_clock", "battlefield", "end", "kalos", "battlefield_s", "battlefield_l", "animal_village" };
                int seed = 2;
                foreach (string st in stages) BinV190(pack, "stage/" + st + "/normal/model/bg.nutexb", NutV190(64, 64, 1));
                BinV190(pack, "ui/replace/stage/stage_2/stage_2_bayo_clock.bntx", BntxV190(256, 144, seed++));
                BinV190(pack, "ui/replace/stage/stage_2/stage_2_battlefield.bntx", BntxV190(256, 144, seed++));
                BinV190(pack, "ui/replace_patch/stage/stage_2/stage_2_end.bntx", BntxV190(256, 144, seed++));
                BinV190(pack, "ui/replace/stage/stage_0/stage_0_battlefields+us_en.bntx", BntxV190(256, 144, seed++));
                BinV190(pack, "ui/replace/stage/stage_1/stage_1_battlefieldl.bntx", BntxV190(256, 144, seed++));
                BinV190(pack, "ui/replace/stage/stage_2/stage_2_animal_village.bntx", BntxV190(256, 144, seed++));
                string cave = Path.Combine(mods, "Vaporcave offensive");
                BinV190(cave, "stage/kirby_cave/normal/model/bg.nutexb", NutV190(64, 64, 1));
                BinV190(cave, "ui/replace/stage/stage_3/stage_3_kirbycave.bntx", BntxV190(256, 144, seed++));
                string sakura = Path.Combine(mods, "Night Sakura Battlefield");
                BinV190(sakura, "stage/poke_stadium2/normal/model/bg.nutexb", NutV190(64, 64, 1));
                BinV190(sakura, "preview.png", PngV190(320, 180, 11));
                string offStage = Path.Combine(dis, "Dark Final Destination");
                BinV190(offStage, "stage/final/normal/model/bg.nutexb", NutV190(64, 64, 1));
                BinV190(offStage, "ui/replace/stage/stage_2/stage_2_end.bntx", BntxV190(256, 144, 14));

                string mp = Path.Combine(mods, "Menu Music Pack", "sound", "bgm");
                Directory.CreateDirectory(mp);
                File.WriteAllBytes(Path.Combine(mp, "bgm_z_01_menu.nus3audio"), new byte[] { 1 });
                File.WriteAllBytes(Path.Combine(mp, "bgm_m_01_battle.nus3audio"), new byte[] { 1 });
                BinV190(Path.Combine(mods, "Menu Music Pack"), "preview.png", PngV190(320, 180, 4));
                string mo = Path.Combine(dis, "Victory Theme Remixes", "sound", "bgm");
                Directory.CreateDirectory(mo);
                File.WriteAllBytes(Path.Combine(mo, "bgm_z_02_result.nus3audio"), new byte[] { 1 });

                MainWindow.ToolRootOverrideForTestV1514 = sd;
                UiPrefsV166.AlbumGalleryViewV216 = true;
                UiPrefsV166.StageGalleryViewV216 = true;
                UiPrefsV166.MusicGalleryViewV216 = true;

                var browser = new AlbumBrowserWindowV211(null, delegate(out string k) { k = "sd"; return new LocalSdFs(album); }, "Main", "MoonySB", null);
                browser.Width = 1100; browser.Height = 640;
                browser.Show();
                var deadline = DateTime.UtcNow.AddSeconds(10);
                while (browser.AllForTest.Count == 0 && DateTime.UtcNow < deadline) PumpV216(30);
                PumpV216(1500);
                notes += ShotV216(browser, Path.Combine(outDir, "album_gallery_2.1.6.png"));
                browser.Close();

                var w = new MainWindow(true);
                w.Show();
                var stageDlgV216 = w.BuildStageManagerDialogV160();
                stageDlgV216.Width = 1000; stageDlgV216.Height = 600;
                stageDlgV216.Show();
                PumpV216(600);
                w.StageRefreshForTestV190();
                StageThumbnailsV190.WaitIdleForTest(15000);
                PumpV216(1500);
                notes += ShotV216(stageDlgV216, Path.Combine(outDir, "stage_manager_gallery_2.1.6.png"));
                stageDlgV216.Close();

                var mu = w.BuildMusicDialogV1514();
                mu.Width = 1040; mu.Height = 620;
                mu.Show();
                PumpV216(600);
                w.MusicRefreshForTestV190();
                PumpV216(1500);
                notes += ShotV216(mu, Path.Combine(outDir, "music_tracks_gallery_2.1.6.png"));
                mu.Close();

                if (EmulatorModeV200.On) w.EnterHardwareModeV200();
                w.SwitchPageForTest(true);
                w.SetCompactModeForTest(false);
                w.SetGalleryModeForTestV1780(true);
                w.UpdateLayout();
                PumpV216(1500);
                w.WindowState = WindowState.Normal;
                w.Width = 1920; w.Height = 1080;
                w.UpdateLayout();
                PumpV216(800);
                notes += ShotV216(w, Path.Combine(outDir, "smash_mods_2.1.6_1080p.png"));
                w.Close();
                foreach (string f in Directory.GetFiles(outDir, "*.png")) if (new FileInfo(f).Length < 3000) ok = false;
                check("v2.1.6 CI screenshots (artifact only)", ok && Directory.GetFiles(outDir, "*.png").Length == 4, notes);
            }
            catch (Exception ex) { check("v2.1.6 CI screenshots", false, ex.ToString() + notes); }
        }

        static string ShotV216(Window win, string path)
        {
            try
            {
                win.UpdateLayout();
                var root = win.Content as FrameworkElement;
                if (root == null) return " [no content]";
                int w = (int)Math.Ceiling(root.ActualWidth), h = (int)Math.Ceiling(root.ActualHeight);
                if (win == null || w < 10 || h < 10) return " [empty " + Path.GetFileName(path) + "]";
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(root);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                using (var fs = File.Create(path)) enc.Save(fs);
                return " [" + Path.GetFileName(path) + " " + w + "x" + h + "]";
            }
            catch (Exception ex) { return " [shot error " + ex.Message + "]"; }
        }
    }
}
