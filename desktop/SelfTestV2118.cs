// v2.1.18 lean self-tests (headless, non-modal, no audio device, no network).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2118
    {
        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2118_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            MainWindow w = null;
            string prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                string sd = Path.Combine(tmp, "sd");
                string pack = Path.Combine(sd, "ultimate", "mods", "SmashWaveV2 ModPack");
                foreach (string st in new[] { "75m", "battlefield", "poke_stadium", "kirby_pupupu64", "resultstage" })
                {
                    Directory.CreateDirectory(Path.Combine(pack, "stage", st));
                    File.WriteAllText(Path.Combine(pack, "stage", st, "x.numdlb"), "1");
                }
                Directory.CreateDirectory(Path.Combine(pack, "stream;", "sound", "bgm"));
                foreach (string id in new[] { "bgm_w09_pm_pokemonstadium", "bgm_t09_sdx_pupupuland", "bgm_crs2_01_menu", "bgm_crs2_02_senjyou" })
                    File.WriteAllBytes(Path.Combine(pack, "stream;", "sound", "bgm", id + ".nus3audio"), new byte[] { 1, 2, 3 });
                string silent = Path.Combine(sd, "ultimate", "mods", "SilentStage");
                Directory.CreateDirectory(Path.Combine(silent, "stage", "end"));
                // v2.1.19: mods with no sound files are no longer listed; a .nus3bank-only mod has audio files but nothing playable.
                Directory.CreateDirectory(Path.Combine(silent, "sound", "bank", "stage"));
                File.WriteAllBytes(Path.Combine(silent, "sound", "bank", "stage", "se_stage.nus3bank"), new byte[] { 1 });
                File.WriteAllText(Path.Combine(silent, "stage", "end", "x.numdlb"), "1");
                string results = Path.Combine(sd, "ultimate", "mods", "Vaporwave Results 2");
                Directory.CreateDirectory(Path.Combine(results, "stage", "resultstage"));
                File.WriteAllText(Path.Combine(results, "stage", "resultstage", "x.numdlb"), "1");

                MainWindow.ToolRootOverrideForTestV1514 = sd;
                w = new MainWindow(true);
                w.Show();
                var dlg = w.BuildMusicDialogV1514();
                dlg.Show();
                var host = w.StagesTabRevampForTestV2117;
                bool defaultEnabled = host != null && host.StateBox != null && Convert.ToString(host.StateBox.SelectedItem) == "Enabled";
                bool dropdownHasAll = host != null && host.StateBox != null && host.StateBox.Items.Cast<object>().Any(x => Convert.ToString(x) == "All");
                check("151. Sounds Mod Manager opens with the status filter set to Enabled, and the dropdown still offers All",
                    defaultEnabled && dropdownHasAll, "selected=" + (host != null && host.StateBox != null ? Convert.ToString(host.StateBox.SelectedItem) : "null") + " all=" + dropdownHasAll);

                // Per-track stage mapping for a multi-stage pack.
                var tracks = MusicManagerV1514.ScanAllV190(sd, null);
                Func<string, string> stageOf = id =>
                {
                    var t = tracks.FirstOrDefault(x => string.Equals(x.TrackId, id, StringComparison.OrdinalIgnoreCase) || (x.FilePath ?? "").IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0);
                    return t == null ? "(missing)" : TrackStageV2118.StageForTrack(t);
                };
                string sPoke = stageOf("w09_pm_pokemonstadium");
                string sPupu = stageOf("t09_sdx_pupupuland");
                string sMenu = stageOf("crs2_01_menu");
                string sSen = stageOf("crs2_02_senjyou");
                bool perTrack = sPoke == "poke_stadium" && sPupu == "kirby_pupupu64" && sMenu == "" && sSen == "battlefield";
                bool notAllDk = !(sPoke == "75m" && sPupu == "75m" && sSen == "75m");
                string k1;
                var r1 = SoundsThumbResolverV2118.Resolve(results, "Vaporwave Results 2", "resultstage", false, out k1);
                var tb = SoundsThumbResolverV2118.MakeThumb(pack, "SmashWaveV2 ModPack", sPoke, true, 44, 30);
                bool shared = tb != null && Convert.ToString(tb.GetValue(SoundsThumbResolverV2118.KindProperty)).Length > 0 || Convert.ToString(tb.Tag).StartsWith("StageModThumbV161", StringComparison.Ordinal);
                bool resultsNeutral = r1 != null && (k1 == "neutral-results" || k1 == "neutral" || k1 == "vanilla");
                check("152. Sounds Manager thumbnails use the shared resolver; multi-stage pack tracks map to their own stage (Pokemon Stadium, Dream Land, Battlefield) and menu tracks get no stage, never the first stage 75m",
                    perTrack && notAllDk && shared, "poke=" + sPoke + " pupu=" + sPupu + " menu=" + sMenu + " sen=" + sSen + " shared=" + shared + " results=" + k1 + "/" + resultsNeutral);

                // Badge placement: manager gallery buttons row is directly under the thumbnail.
                bool badgeUnder = false;
                string badgeDetail = "";
                if (host != null && host.Gallery != null)
                {
                    foreach (var card in host.Gallery.Children.OfType<Border>())
                    {
                        var sp = card.Child as StackPanel;
                        if (sp == null) continue;
                        int img = -1, btns = -1;
                        for (int i = 0; i < sp.Children.Count; i++)
                        {
                            var b = sp.Children[i] as Border;
                            if (img < 0 && b != null && b.Child is Grid) img = i;
                            var wp = sp.Children[i] as WrapPanel;
                            if (wp != null && Convert.ToString(wp.Tag) == "ManagerButtonsV2115") btns = i;
                        }
                        badgeDetail = "img=" + img + " btns=" + btns;
                        if (img >= 0 && btns == img + 1) { badgeUnder = true; break; }
                    }
                }
                bool styleOk = false;
                string styleDetail = "";
                if (host != null)
                {
                    Button un = null;
                    host.ActionButtonsV217.TryGetValue("Uninstall", out un);
                    Brush bg, bo, fg;
                    MainListButtonStyleV2118.Colors("uninstall", out bg, out bo, out fg);
                    if (un != null)
                    {
                        styleOk = Same(un.Background, bg) && Same(un.BorderBrush, bo) && Same(un.Foreground, fg) && un.Style == UiThemeV1423.CreateDarkButtonStyle()
                            && un.Padding == new Thickness(9, 3, 9, 3);
                        foreach (string key in new[] { "Revert", "Location", "Toggle" })
                        {
                            Button ab;
                            if (!host.ActionButtonsV217.TryGetValue(key, out ab) || ab == null) { styleOk = false; continue; }
                            string kind = MainListButtonStyleV2118.KindForLabel(Convert.ToString(ab.Content));
                            if (key == "Toggle" && kind == "default") kind = "default";
                            Brush kb, ko, kf;
                            MainListButtonStyleV2118.Colors(kind, out kb, out ko, out kf);
                            if (!(Same(ab.Background, kb) && Same(ab.BorderBrush, ko) && Same(ab.Foreground, kf) && ReferenceEquals(ab.Style, un.Style))) styleOk = false;
                        }
                        var galBtn = host.Gallery.Children.OfType<Border>().SelectMany(c => FindButtons(c)).FirstOrDefault(b => Convert.ToString(b.Content) == "Details");
                        if (galBtn != null)
                        {
                            Brush db, dbo, df;
                            MainListButtonStyleV2118.Colors("details", out db, out dbo, out df);
                            if (!(Same(galBtn.Background, db) && Same(galBtn.BorderBrush, dbo) && Same(galBtn.Foreground, df) && ReferenceEquals(galBtn.Style, UiThemeV1423.CreateDarkButtonStyle()))) styleOk = false;
                        }
                        else styleOk = false;
                        styleDetail = "bg=" + un.Background + " style=" + (un.Style == UiThemeV1423.CreateDarkButtonStyle());
                    }
                }
                check("153. Conflicts/Details buttons sit directly under the Sounds Manager thumbnail, and Uninstall uses the main-list button style",
                    badgeUnder && styleOk, badgeDetail + " " + styleDetail);

                // Player message for a mod with no audio.
                string note;
                string found = SoundAudioDiscoveryV2118.FindBestAudioInMod(silent, out note);
                var mp = w.MediaPlayerBarV161;
                bool msgOk = found.Length == 0 && note.StartsWith("Unsupported format: .nus3bank", StringComparison.Ordinal);   // v2.1.19: bank-only mod stays listed
                if (mp != null && host != null)
                {
                    foreach (var item in host.ListForTest.Items.OfType<ListBoxItem>())
                    {
                        var st = item.Tag as StageModEntryV160;
                        if (st != null && st.ModName == "SilentStage") { host.ListForTest.SelectedItem = item; break; }
                    }
                    // Enabled filter may hide nothing; SilentStage is enabled (no preset).
                    if (host.DoubleClickActionV2117 != null) host.DoubleClickActionV2117();
                    string txt = mp.NowPlayingText != null ? mp.NowPlayingText.Text : "";
                    msgOk = msgOk && txt.IndexOf("No playable audio in this mod", StringComparison.Ordinal) >= 0;
                    badgeDetail += " player=" + txt;
                }
                check("154. Media player shows 'No playable audio in this mod' instead of silence when the selected mod has no audio",
                    msgOk, "found=" + found + " note=" + note + " " + badgeDetail);
                dlg.Close();
            }
            catch (Exception ex) { check("151-154. v2.1.18 Sounds Manager fixes", false, ex.ToString()); }
            finally
            {
                if (w != null) try { w.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        static IEnumerable<Button> FindButtons(DependencyObject root)
        {
            if (root == null) yield break;
            var b = root as Button;
            if (b != null) yield return b;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
                foreach (var x in FindButtons(child as DependencyObject)) yield return x;
        }

        static bool Same(Brush a, Brush b)
        {
            var sa = a as SolidColorBrush; var sb = b as SolidColorBrush;
            return sa != null && sb != null && sa.Color == sb.Color;
        }
    }
}
