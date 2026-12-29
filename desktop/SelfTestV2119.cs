// v2.1.19 lean self-tests (headless, non-modal): Sounds Manager selection no longer throws
// "Specified element is already the logical child of another element", and repeated identical errors show one dialog.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2119
    {
        static void Pump(Dispatcher d, int rounds)
        {
            for (int i = 0; i < rounds; i++)
            {
                System.Threading.Thread.Sleep(60);
                d.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
                d.Invoke(DispatcherPriority.SystemIdle, new Action(delegate { }));
            }
        }

        static void WritePng(string path)
        {
            int w = 32, h = 18;
            var px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = 0xC0; px[i + 1] = 0x60; px[i + 2] = 0x30; px[i + 3] = 0xFF; }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(path)) enc.Save(fs);
        }

        static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            var t = root as T;
            if (t != null) yield return t;
            foreach (object c in LogicalTreeHelper.GetChildren(root))
            {
                var d = c as DependencyObject;
                if (d == null) continue;
                foreach (var x in FindAll<T>(d)) yield return x;
            }
            var cc = root as ContentControl;
            if (cc != null && cc.Content is DependencyObject)
                foreach (var x in FindAll<T>((DependencyObject)cc.Content)) yield return x;
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2119_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            MainWindow w = null;
            string prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            var errors = new List<string>();
            DispatcherUnhandledExceptionEventHandler handler = delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                errors.Add(e.Exception.GetType().Name + ": " + e.Exception.Message);
                e.Handled = true;
            };
            try
            {
                string sd = Path.Combine(tmp, "sd");
                string mods = Path.Combine(sd, "ultimate", "mods");
                // Stage mod that hits the placeholder music-card path: menu-only tracks, no stage folder, no preview.
                string menuPack = Path.Combine(mods, "zzqxv unlinked menu audio 9f3a");
                Directory.CreateDirectory(Path.Combine(menuPack, "stream;", "sound", "bgm"));
                File.WriteAllBytes(Path.Combine(menuPack, "stream;", "sound", "bgm", "bgm_crs2_01_menu.nus3audio"), new byte[] { 1, 2, 3 });
                File.WriteAllBytes(Path.Combine(menuPack, "stream;", "sound", "bgm", "bgm_z99_title.nus3audio"), new byte[] { 1, 2, 3 });
                // Stage mod with a real thumbnail (own preview).
                string cbb = Path.Combine(mods, "CBB Ring (Punchout)");
                Directory.CreateDirectory(Path.Combine(cbb, "stage", "punchoutsb"));
                File.WriteAllText(Path.Combine(cbb, "stage", "punchoutsb", "x.numdlb"), "1");
                WritePng(Path.Combine(cbb, "preview.png"));
                // Stage mod without preview (vanilla / placeholder stage art).
                string darkFd = Path.Combine(mods, "Dark Final Destination");
                Directory.CreateDirectory(Path.Combine(darkFd, "stage", "end"));
                File.WriteAllText(Path.Combine(darkFd, "stage", "end", "x.numdlb"), "1");
                // Results mod.
                string res = Path.Combine(mods, "Vaporwave Results 2");
                Directory.CreateDirectory(Path.Combine(res, "stage", "resultstage"));
                File.WriteAllText(Path.Combine(res, "stage", "resultstage", "x.numdlb"), "1");

                MainWindow.ToolRootOverrideForTestV1514 = sd;
                string errLog = Path.Combine(Program.BaseDir ?? tmp, "desktop_app_error.log");
                long errLogBefore = File.Exists(errLog) ? new FileInfo(errLog).Length : 0;
                w = new MainWindow(true);
                w.Show();
                w.Dispatcher.UnhandledException += handler;
                var dlg = w.BuildMusicDialogV1514();
                dlg.Show();
                var tabs = w.SoundsCategoryTabsForTestV2117;
                Pump(w.Dispatcher, 3);

                int selections = 0, placeholderCards = 0, imageCards = 0;
                int tabCount = tabs != null ? tabs.Items.Count : 0;
                for (int round = 0; round < 3; round++)
                {
                    for (int ti = 0; ti < tabCount; ti++)
                    {
                        tabs.SelectedIndex = ti;
                        Pump(w.Dispatcher, 1);
                        var tiItem = tabs.Items[ti] as TabItem;
                        var lists = FindAll<ListBox>(tiItem).ToList();
                        var hosts = new List<ToolRevampHostV216>();
                        if (ti == 0 && w.StagesTabRevampForTestV2117 != null) hosts.Add(w.StagesTabRevampForTestV2117);
                        if (ti == 1 && w.SfxRevampForTestV217 != null) hosts.Add(w.SfxRevampForTestV217);
                        foreach (var host in hosts)
                        {
                            if (host.StateBox != null) host.StateBox.SelectedIndex = 0;   // All
                            host.SetView(round % 2 == 0, false);
                            Pump(w.Dispatcher, 1);
                        }
                        foreach (var lb in lists)
                        {
                            int n = lb.Items.Count;
                            for (int rep = 0; rep < 2; rep++)
                                for (int k = 0; k < n; k++)
                                {
                                    lb.SelectedIndex = k;
                                    selections++;
                                    Pump(w.Dispatcher, 1);
                                }
                        }
                        foreach (var host in hosts)
                        {
                            host.SetView(round % 2 != 0, false);
                            Pump(w.Dispatcher, 1);
                            var lb = host.ListForTest;
                            if (lb != null)
                                for (int k = 0; k < lb.Items.Count; k++) { lb.SelectedIndex = k; selections++; }
                            Pump(w.Dispatcher, 2);
                        }
                    }
                }

                // Directly exercise the placeholder music-card path (per-track, no stage, no preview) and a real thumbnail.
                var direct = new List<Border>();
                direct.Add(SoundsThumbResolverV2118.MakeThumb(menuPack, "zzqxv unlinked menu audio 9f3a", "", true, 52, 34));
                direct.Add(SoundsThumbResolverV2118.MakeThumb(menuPack, "zzqxv unlinked menu audio 9f3a", "", true, 160, 90));
                direct.Add(SoundsThumbResolverV2118.MakeThumb(cbb, "CBB Ring (Punchout)", "punchoutsb", false, 160, 90));
                var holder = new StackPanel();
                foreach (var b in direct) holder.Children.Add(b);
                var hw = new Window { Width = 300, Height = 300, Content = holder, ShowInTaskbar = false, WindowStyle = WindowStyle.None, ShowActivated = false, Left = -10000, Top = -10000 };
                hw.Show();
                Pump(w.Dispatcher, 6);
                foreach (var b in direct)
                {
                    string kind = Convert.ToString(b.GetValue(SoundsThumbResolverV2118.KindProperty));
                    if (kind == "musiccard" || (Convert.ToString(b.Tag) ?? "").EndsWith(":stageplaceholder", StringComparison.Ordinal)) placeholderCards++;
                    if (FindAll<Image>(b).Any(im => im.Source != null)) imageCards++;
                }
                hw.Close();
                Pump(w.Dispatcher, 2);
                dlg.Close();

                // The app-level handler may swallow dispatcher exceptions before this test sees them; check its log too.
                string logged = "";
                try { if (File.Exists(errLog)) { using (var fs = new FileStream(errLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { fs.Seek(Math.Min(errLogBefore, fs.Length), SeekOrigin.Begin); logged = new StreamReader(fs).ReadToEnd(); } } } catch { }
                bool logClean = logged.IndexOf("logical child", StringComparison.OrdinalIgnoreCase) < 0;
                bool placeholderGrid = direct.Take(2).All(b => b.Child is Grid && ((Grid)b.Child).Children.Count > 0);
                bool noLogicalChild = !errors.Any(x => x.IndexOf("logical child", StringComparison.OrdinalIgnoreCase) >= 0);
                check("155. Sounds Mod Manager: selecting mods repeatedly (placeholder music card + real thumbnail), switching Gallery/Details and tabs throws no error",
                    errors.Count == 0 && selections > 0 && placeholderCards >= 1 && noLogicalChild && logClean && placeholderGrid,
                    "selections=" + selections + " placeholderCards=" + placeholderCards + " imageCards=" + imageCards + " tabs=" + tabCount + " errors=" + errors.Count + (errors.Count > 0 ? " first=" + errors[0] : "") + " logClean=" + logClean + " placeholderGrid=" + placeholderGrid);
            }
            catch (Exception ex) { check("155. Sounds Mod Manager selection crash fix", false, ex.ToString()); }
            finally
            {
                if (w != null) try { w.Dispatcher.UnhandledException -= handler; } catch { }
                if (w != null) try { w.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                try { Directory.Delete(tmp, true); } catch { }
            }

            try
            {
                var shown = new List<string>();
                var prevHook = ErrorDialogDedupeV2119.ShowHookForTest;
                ErrorDialogDedupeV2119.ResetForTest();
                string same = "Specified element is already the logical child of another element. Disconnect it first.";
                ErrorDialogDedupeV2119.ShowHookForTest = delegate(string text)
                {
                    shown.Add(text);
                    // Simulate the modal dialog pumping messages: the same error arrives again while it is open.
                    if (shown.Count < 3 && text.EndsWith(same, StringComparison.Ordinal)) ErrorDialogDedupeV2119.Show(same);
                };
                for (int i = 0; i < 10; i++) ErrorDialogDedupeV2119.Show(same);
                int afterRepeats = shown.Count;
                ErrorDialogDedupeV2119.Show("A different error");
                int afterDistinct = shown.Count;
                bool windowOk = !ErrorDialogDedupeV2119.ShouldShow(same, DateTime.UtcNow)
                    && ErrorDialogDedupeV2119.ShouldShow(same, DateTime.UtcNow + TimeSpan.FromSeconds(6))
                    && ErrorDialogDedupeV2119.ShouldShow("A different error", DateTime.UtcNow + TimeSpan.FromSeconds(6));
                ErrorDialogDedupeV2119.ShowHookForTest = prevHook;
                ErrorDialogDedupeV2119.ResetForTest();
                check("156. Repeated identical error dialogs are collapsed to one; a different error still shows; the same error may show again after a few seconds",
                    afterRepeats == 1 && afterDistinct == 2 && windowOk,
                    "afterRepeats=" + afterRepeats + " afterDistinct=" + afterDistinct + " window=" + windowOk);
            }
            catch (Exception ex) { check("156. Error dialog dedupe", false, ex.ToString()); }

            // 157: mods with no sound files are not listed anywhere in Sounds Mod Manager.
            string tmp2 = Path.Combine(Path.GetTempPath(), "sua_v2119_audio_" + Guid.NewGuid().ToString("N"));
            MainWindow w2 = null;
            string prevRoot2 = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                string sd = Path.Combine(tmp2, "sd");
                string mods = Path.Combine(sd, "ultimate", "mods");
                Action<string, string> wf = delegate(string rel, string text)
                {
                    string pth = Path.Combine(sd, rel.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(pth));
                    File.WriteAllText(pth, text);
                };
                wf("ultimate/mods/Texture Only Stage/stage/battlefield/normal/model/bg.nutexb", "x");
                wf("ultimate/mods/Texture Only Stage/ui/replace/stage/stage_2/stage_2_battlefield.bntx", "x");
                wf("ultimate/mods/Texture Only Stage/preview.png", "x");
                wf("ultimate/mods/Root Wav Stage/stage/end/model/a.numshb", "x");
                wf("ultimate/mods/Root Wav Stage/song.wav", "x");
                wf("ultimate/mods/Bank Stage/stage/poke_kalos/model/a.numshb", "x");
                wf("ultimate/mods/Bank Stage/sound/bank/stage/se_stage.nus3bank", "x");
                wf("ultimate/mods/Renamed Stream Stage/stage/battlefield/model/a.numshb", "x");
                wf("ultimate/mods/Renamed Stream Stage/stream;/sound/bgm/bgm_a01_battlefield.nus3audio", "x");
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                w2 = new MainWindow(true);
                w2.Show();
                var dlg = w2.BuildMusicDialogV1514();
                dlg.Show();
                var tabs = w2.SoundsCategoryTabsForTestV2117;
                bool textureExcluded = true, keptListed = false, noAudioText = true;
                int seen = 0;
                string detail = "";
                var names = new List<string>();
                for (int ti = 0; ti < (tabs != null ? tabs.Items.Count : 0); ti++)
                {
                    tabs.SelectedIndex = ti;
                    Pump(w2.Dispatcher, 1);
                    var tab = tabs.Items[ti] as TabItem;
                    foreach (var lb in FindAll<ListBox>(tab))
                    {
                        foreach (var li in lb.Items.OfType<ListBoxItem>())
                        {
                            seen++;
                            var st = li.Tag as StageModEntryV160;
                            var m = li.Tag as BgmTrackV1514;
                            var sx = li.Tag as SfxEntryV217;
                            string mod = st != null ? st.ModName : (m != null ? m.ModName : (sx != null ? sx.ModName : ""));
                            names.Add(ti + ":" + mod);
                            if (mod == "Texture Only Stage") textureExcluded = false;
                            if (mod == "Root Wav Stage" || mod == "Bank Stage" || mod == "Renamed Stream Stage") keptListed = true;
                            foreach (var tb in FindAll<TextBlock>(li.Content as DependencyObject))
                                if ((tb.Text ?? "").IndexOf("No audio", StringComparison.OrdinalIgnoreCase) >= 0) noAudioText = false;
                        }
                    }
                }
                bool helper = !SoundAudioDiscoveryV2118.ModHasAnyAudioV2119(Path.Combine(mods, "Texture Only Stage"))
                    && SoundAudioDiscoveryV2118.ModHasAnyAudioV2119(Path.Combine(mods, "Root Wav Stage"))
                    && SoundAudioDiscoveryV2118.ModHasAnyAudioV2119(Path.Combine(mods, "Bank Stage"))
                    && SoundAudioDiscoveryV2118.ModHasAnyAudioV2119(Path.Combine(mods, "Renamed Stream Stage"));
                detail = "seen=" + seen + " rows=" + string.Join(",", names.Distinct().ToArray()) + " helper=" + helper;
                dlg.Close();
                check("157. Sounds Mod Manager lists no mod without sound files in any tab (texture-only stage mod excluded, no 'No audio' rows); mods with root .wav, .nus3bank or renamed stream audio stay listed",
                    textureExcluded && keptListed && noAudioText && helper && tabs != null && tabs.Items.Count == 4, detail + " noAudioText=" + noAudioText);
            }
            catch (Exception ex) { check("157. Sounds Mod Manager hides mods without sound files", false, ex.ToString()); }
            finally
            {
                if (w2 != null) try { w2.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot2;
                try { Directory.Delete(tmp2, true); } catch { }
            }
        }
    }
}
