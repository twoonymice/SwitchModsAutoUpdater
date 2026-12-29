// v2.1.23 lean self-tests (headless, non-modal, synthetic fixtures).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2123
    {
        static readonly bool UiBenchmark = true;

        static void Idle() { Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { })); }
        static bool Pump(Func<bool> until)
        {
            var end = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < end)
            {
                Idle();
                if (until()) return true;
                System.Threading.Thread.Sleep(20);
            }
            return until();
        }

        static BitmapSource Art(int w, int h)
        {
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    bool alt = ((x * 8 / w) + (y * 6 / h)) % 2 == 0;
                    px[i] = (byte)(alt ? 60 : 200); px[i + 1] = (byte)(alt ? 180 : 90); px[i + 2] = (byte)(alt ? 230 : 120); px[i + 3] = 255;
                }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            b.Freeze();
            return b;
        }
        static byte[] Png(BitmapSource b)
        {
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
        static ComponentRow Row(string n) { return new ComponentRow { Component = n, ModFolder = n, Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + n, OnSwitch = "yes", Installed = "Installed", Status = "Installed", StatusKind = "ok" }; }
        static string Put(string dir, string name, byte[] data) { Directory.CreateDirectory(dir); string p = Path.Combine(dir, name); File.WriteAllBytes(p, data); return p; }
        static int W(ImageSource s) { var b = s as BitmapSource; return b != null ? b.PixelWidth : 0; }

        static long Ms(Action a) { var sw = Stopwatch.StartNew(); a(); return sw.ElapsedMilliseconds; }

        // What one 2.1.22 open did: three scans per tab, audio presence, counts and conflicts.
        static void LegacyScan(string sd, int tabs)
        {
            for (int i = 0; i < tabs; i++)
            {
                var st = StageModManagerV160.Scan(sd);
                MusicManagerV1514.ScanAllV190(sd, null);
                var sx = SfxScannerV217.Scan(sd);
                if (i == 0) foreach (var s in st) SoundAudioDiscoveryV2118.ModHasAnyAudioV2119(s.ModPath);
                WorkspaceStateV217.Read(sd, null);
                if (i == 0) foreach (var e in sx) SoundBankV2120.QuickLabel(e.ModPath);
            }
            ManagerConflictCountsV2115.Clear();
            ManagerConflictCountsV2115.CountFor(sd, "x", true);
            ManagerConflictCountsV2115.Clear();
            ManagerConflictCountsV2115.CountFor(sd, "x", true);
            ManagerConflictCountsV2115.Clear();
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2123_test_" + Guid.NewGuid().ToString("N"));
            string prevRoot = MainWindow.ToolRootOverrideForTestV1514, prevBase = Program.BaseDir, prevPrefs = UiPrefsV166.OverridePathForTest;
            string prevSel = ArcPresetReader.SelectedChoiceKey, prevLast = ArcPresetReader.LastSelectedKey;
            var prevSrc = MainWindow.ToggleSourceHookForTest;
            bool prevArc = ArcPresetToggleV1422.Enabled, prevModal = ImageLightbox.NonModalForTest;
            var prevDl = ImageLightbox.DownloadHook;
            MainWindow w = null; Window dlg = null; ImageLightboxDialog box = null;
            try
            {
                string sd = Path.Combine(tmp, "sd"), app = Path.Combine(tmp, "app");
                Directory.CreateDirectory(app);
                string mods = Path.Combine(sd, "ultimate", "mods");
                byte[] full = Png(Art(1280, 960));
                var small = Art(160, 120);
                string localDir = Path.Combine(mods, "Viewer Local 2123"), webDir = Path.Combine(mods, "Viewer Web 2123");
                Put(localDir, "preview.png", full);
                Directory.CreateDirectory(webDir);

                Program.BaseDir = app;
                ArcPresetToggleV1422.Enabled = false;
                ArcPresetReader.SelectedChoiceKey = null; ArcPresetReader.LastSelectedKey = "";
                UiPrefsV166.OverridePathForTest = Path.Combine(app, "ui_prefs_2123.json");
                UiPrefsV166.MusicGalleryViewV216 = true; UiPrefsV166.StageGalleryViewV216 = true;
                ModConflictDetector.Cache.Clear();
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                var fs = new LocalSdFs(sd);
                MainWindow.ToggleSourceHookForTest = () => fs;
                ImageLightbox.NonModalForTest = true;
                FullResExpandV2123.InSelfTest = true;
                FullResExpandV2123.ClearCache();
                ModThumbnailsV161.RememberThumbV17130(localDir, "Viewer Local 2123", ModThumbnailsV161.ThumbKindUnsourcedV17129, small);
                ModThumbnailsV161.RememberThumbV17130(webDir, "Viewer Web 2123", ModThumbnailsV161.ThumbKindUnsourcedV17129, small);

                // 165: expanding a main-list thumbnail loads the full-size original; the card keeps its small one.
                Dog.Step("win"); w = new MainWindow(true);
                w.Show();
                var r1 = Row("Viewer Local 2123"); var r2 = Row("Viewer Web 2123");
                w.SetPageRowsForTestV1425(true, new List<ComponentRow> { r1, r2 });
                w.SetGalleryModeForTestV1780(true);
                w.RefreshGalleryForTestV17118();
                w.PumpGalleryForTestV1793(); w.UpdateLayout();
                var card = w.GalleryThumbBoxForTestV2123(r1);
                int cardW = W(ModThumbnailsV161.ExtractImageSource(card));
                FullResExpandV2123.LastDialog = null;
                Dog.Step("click"); card.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = card });
                box = FullResExpandV2123.LastDialog;
                Dog.Step("pump1"); bool done1 = box != null && Pump(() => box.UpgradeDoneV2123);
                int fullW = box != null ? W(box.ImageForTest.Source) : 0;
                string src1 = box != null ? Path.GetFileName(box.UpgradeSourceV2123 ?? "") : "";
                Dog.Step("close1"); if (box != null) { box.Close(); box = null; }
                bool cardKept = W(ModThumbnailsV161.ExtractImageSource(card)) == cardW;

                Dog.Step("web"); var gate = new System.Threading.ManualResetEvent(false);
                var web = new Border { Child = new Image { Source = small }, DataContext = ModThumbnailsV161.ThumbKindOnlineV17129 };
                string id = Guid.NewGuid().ToString("N");
                FullResExpandV2123.GalleryHookForTest = u => { gate.WaitOne(15000); return new List<string> { "https://example.invalid/" + id + "a.png", "https://example.invalid/" + id + "b.png" }; };
                ImageLightbox.DownloadHook = u => full;
                w.OpenMainThumbForTestV2123(r2, web, "https://gamebanana.com/mods/2123");
                box = FullResExpandV2123.LastDialog;
                int firstW = W(box.ImageForTest.Source);
                gate.Set();
                Dog.Step("pump2"); bool done2 = Pump(() => box.UpgradeDoneV2123);
                int webW = W(box.ImageForTest.Source), galleryN = box.GalleryCountForTest;
                box.Close(); box = null;
                FullResExpandV2123.InSelfTest = false; FullResExpandV2123.GalleryHookForTest = null;
                check("165. Main-list thumbnails expand to the full-size original (shown after the small thumbnail loads first) while cards stay small",
                    done1 && cardW > 0 && cardW < 1280 && fullW == 1280 && cardKept && done2 && firstW == 160 && webW == 1280 && galleryN == 2,
                    "card=" + cardW + " expanded=" + fullW + " (" + src1 + ") kept=" + cardKept + " first=" + firstW + " web=" + webW + " gallery=" + galleryN);
                w.SetGalleryModeForTestV1780(false);
                Directory.Delete(localDir, true); Directory.Delete(webDir, true);

                // 166: cached, incremental Sounds Manager loading on a 200-mod fixture.
                Dog.Step("fixture"); var bank = SoundBankV2120.SyntheticNus3(new[] { "one", "two", "three" }, new[] { 1.0, 1.0, 1.0 });
                var tex = new byte[16];
                string[] stages = { "end", "battle_field", "dk_jungle", "mario_past64", "poke_stadium2" };
                for (int i = 0; i < 200; i++)
                {
                    string m = Path.Combine(mods, "Bench " + i.ToString("000"));
                    int k = i % 5;
                    string body = k == 0 ? Path.Combine(m, "stage", stages[i / 5 % 5], "normal", "model") : Path.Combine(m, "fighter", "mario", "model", "body", "c0" + (i % 8));
                    Directory.CreateDirectory(body);
                    for (int t = 0; t < 8; t++) File.WriteAllBytes(Path.Combine(body, "tex_" + i + "_" + t + ".bin"), tex);
                    if (k == 0 && i % 10 == 0) Put(Path.Combine(m, "stream;", "sound", "bgm"), "bgm_bench" + i + ".nus3audio", bank);
                    if (k == 0 && i % 20 == 5) Put(Path.Combine(m, "sound", "bank", "stage"), "se_stage_b" + i + ".nus3audio", bank);
                    if (k == 1) Put(Path.Combine(m, "sound", "bank", "fighter_voice"), "vc_mario_c0" + (i % 3) + ".nus3audio", bank);
                    if (k == 2 && i % 10 == 2) Put(Path.Combine(m, "sound", "bank", "common"), "se_common_b" + i + ".nus3audio", bank);
                }
                ModConflictDetector.Cache.Clear();
                SoundsThumbV2120.HookForTest = d => new StageThumbV190 { Image = small, SourcePath = "x.png" };
                Dog.Step("conf"); ModConflictDetector.ScanEnabledMods(fs, true, null, System.Threading.CancellationToken.None);

                string uiTimes = "";
                if (UiBenchmark)
                {
                    // warm up window construction once
                    SoundsScanCacheV2123.InSelfTest = true;
                    Dog.Step("warm"); dlg = w.BuildMusicDialogV1514(); dlg.Close(); dlg = null;
                    SoundsScanCacheV2123.InSelfTest = false; SoundsScanCacheV2123.Clear();
                    SoundsScanCacheV2123.Legacy = true;
                    Dog.Step("old"); long openOld = Ms(() => { dlg = w.BuildMusicDialogV1514(); dlg.Show(); dlg.UpdateLayout(); });
                    var oldHosts = new List<ToolRevampHostV216> { w.StagesTabRevampForTestV2117, w.SfxRevampForTestV217 };
                    Dog.Step("oldref"); long refOld = Ms(() => { ManagerConflictCountsV2115.Clear(); w.MusicRefreshForTestV190(); dlg.UpdateLayout(); });
                    int oldRows = oldHosts[0].ListForTest.Items.Count + oldHosts[1].ListForTest.Items.Count;
                    Dog.Step("oldclose"); dlg.Close(); dlg = null;
                    SoundsScanCacheV2123.Legacy = false;
                    uiTimes = " uiBefore=" + openOld + "/" + refOld + "ms oldRows=" + oldRows;
                }
                Dog.Step("lscan"); LegacyScan(sd, 1);
                long scanOld = Ms(() => LegacyScan(sd, 4));
                SoundsScanCacheV2123.Clear();
                Dog.Step("cold"); long scanCold = Ms(() => SoundsScanCacheV2123.Build(sd));
                long scanWarm = Ms(() => SoundsScanCacheV2123.Build(sd));
                var par = SoundsScanCacheV2123.Latest(sd);
                bool parity = string.Join(",", par.Stages.Select(s => s.ModName + s.StageFolder + s.Enabled + s.InConflict)) == string.Join(",", StageModManagerV160.Scan(sd).Select(s => s.ModName + s.StageFolder + s.Enabled + s.InConflict))
                    && string.Join(",", par.Tracks.Select(t => t.FilePath + t.Enabled + t.InConflict)) == string.Join(",", MusicManagerV1514.ScanAllV190(sd, null).Select(t => t.FilePath + t.Enabled + t.InConflict))
                    && string.Join(",", par.Sfx.Select(e => e.SampleFile + e.Enabled + e.InConflict)) == string.Join(",", SfxScannerV217.Scan(sd).Select(e => e.SampleFile + e.Enabled + e.InConflict));

                SoundsScanCacheV2123.Clear();
                SoundsScanCacheV2123.InSelfTest = true;
                int before = SoundsScanCacheV2123.ScanCount;
                Dog.Step("new"); long openNew = Ms(() => { dlg = w.BuildMusicDialogV1514(); dlg.Show(); dlg.UpdateLayout(); });
                var ses = w.SoundsSessionV2123Field;
                int cold = SoundsScanCacheV2123.ScanCount - before;
                bool lazy = ses != null && ses.Renders == 1 && w.SfxRevampForTestV217.ListForTest.Items.Count == 0;
                Dog.Step("tab"); w.SoundsCategoryTabsForTestV2117.SelectedIndex = 1;
                var host = w.SfxRevampForTestV217;
                host.SetView(true, false);
                int newRows = w.StagesTabRevampForTestV2117.ListForTest.Items.Count + host.ListForTest.Items.Count;
                Func<string, ListBoxItem> rowOf = n => host.ListForTest.Items.OfType<ListBoxItem>().FirstOrDefault(it => host.ModNameOfV217(it) == n);
                int built = host.RowsBuiltV2123;
                before = SoundsScanCacheV2123.ScanCount;
                var keepRow = rowOf("Bench 006");
                var keepCard = keepRow != null ? host.CardForTestV2120(keepRow) : null;
                Dog.Step("ref"); long refNew = Ms(() => { w.MusicRefreshForTestV190(); dlg.UpdateLayout(); });
                int again = SoundsScanCacheV2123.ScanCount - before;
                int rebuilt0 = host.RowsBuiltV2123 - built;
                Dog.Step("filt"); host.StateBox.SelectedIndex = 0; host.StateBox.SelectedIndex = 1;
                int filt = SoundsScanCacheV2123.ScanCount - before;
                keepRow = rowOf("Bench 006"); keepCard = keepRow != null ? host.CardForTestV2120(keepRow) : null;
                var changeRow = rowOf("Bench 001");
                built = host.RowsBuiltV2123;
                Dog.Step("chg"); string chg = Path.Combine(mods, "Bench 001");
                Put(Path.Combine(chg, "sound", "bank", "fighter_voice"), "vc_mario_c07.nus3audio", bank);
                Directory.SetLastWriteTimeUtc(Path.Combine(chg, "sound", "bank", "fighter_voice"), DateTime.UtcNow.AddMinutes(1));
                w.MusicRefreshForTestV190();
                int one = SoundsScanCacheV2123.ScanCount - before;
                int rebuilt1 = host.RowsBuiltV2123 - built;
                bool sameLast = string.Equals(SoundsScanCacheV2123.LastScanned, chg, StringComparison.OrdinalIgnoreCase);
                var newRow = rowOf("Bench 001");
                bool incremental = keepRow != null && keepCard != null && ReferenceEquals(rowOf("Bench 006"), keepRow) && ReferenceEquals(host.CardForTestV2120(keepRow), keepCard)
                    && newRow != null && !ReferenceEquals(newRow, changeRow) && ((SfxEntryV217)newRow.Tag).FileCount == 2;
                check("166. Sounds Manager caches per-mod scans: an unchanged refresh rescans nothing, a changed mod rescans only itself, hidden tabs load on demand",
                    cold == 200 && again == 0 && rebuilt0 == 0 && filt == 0 && one == 1 && sameLast && rebuilt1 == 1 && incremental && lazy && parity && par.Tracks.Count > 0 && par.Sfx.Count > 0,
                    "cold=" + cold + " again=" + again + " rebuilt=" + rebuilt0 + "/" + rebuilt1 + " filter=" + filt + " changed=" + one + " incr=" + incremental + " lazy=" + lazy + " parity=" + parity
                    + " scanBefore=" + scanOld + "ms scanCold=" + scanCold + "ms scanWarm=" + scanWarm + "ms" + uiTimes + " uiAfter=" + openNew + "/" + refNew + "ms rows=" + newRows);

                // 167: bursts of change events fold into one refresh, and the background loader fills the list.
                Dog.Step("bus"); int loads = ses.Loads;
                for (int i = 0; i < 5; i++) ModStateBusV2121.Publish(sd, "toggle", true);
                Pump(() => ses.Loads > loads);
                for (int i = 0; i < 5; i++) { Idle(); System.Threading.Thread.Sleep(25); }
                int folded = ses.Loads - loads;
                dlg.Close(); dlg = null;
                SoundsScanCacheV2123.Clear();
                Dog.Step("async"); MainWindow.SoundsAsyncInSelfTestV2123 = true;
                dlg = w.BuildMusicDialogV1514(); dlg.Show();
                var asy = w.SoundsSessionV2123Field;
                bool pending = Convert.ToString(dlg.Tag) == "ToolLoadV162:pending";
                Dog.Step("ready"); bool ready = Pump(() => Convert.ToString(dlg.Tag) == "ToolLoadV162:ready") && w.StagesTabRevampForTestV2117.ListForTest.Items.Count > 0;
                Dog.Step("async2"); int l2 = asy.Loads;
                for (int i = 0; i < 5; i++) ModStateBusV2121.Publish(sd, "toggle", true);
                asy.Request();
                Pump(() => asy.Loads > l2);
                var stop = DateTime.UtcNow.AddMilliseconds(300);
                Pump(() => DateTime.UtcNow > stop);
                int folded2 = asy.Loads - l2;
                check("167. Several mod-change events coalesce into one Sounds Manager refresh, loaded off the UI thread",
                    folded == 1 && folded2 == 1 && pending && ready, "folded=" + folded + "/" + folded2 + " pending=" + pending + " ready=" + ready);
            }
            catch (Exception ex) { check("165-167. v2.1.23", false, ex.ToString()); }
            finally
            {
                FullResExpandV2123.InSelfTest = false; FullResExpandV2123.GalleryHookForTest = null; FullResExpandV2123.ClearCache(); FullResExpandV2123.LastDialog = null;
                SoundsScanCacheV2123.InSelfTest = false; SoundsScanCacheV2123.Legacy = false; SoundsScanCacheV2123.Clear();
                MainWindow.SoundsAsyncInSelfTestV2123 = false;
                ImageLightbox.DownloadHook = prevDl; ImageLightbox.NonModalForTest = prevModal;
                SoundsThumbV2120.HookForTest = null; SoundsThumbV2120.ClearCache();
                Dog.Step("finally"); foreach (Window x in new Window[] { box, dlg, w }) if (x != null) try { x.Close(); } catch { }
                UiPrefsV166.OverridePathForTest = prevPrefs;
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot; MainWindow.ToggleSourceHookForTest = prevSrc;
                ArcPresetToggleV1422.Enabled = prevArc; ArcPresetReader.SelectedChoiceKey = prevSel; ArcPresetReader.LastSelectedKey = prevLast;
                Program.BaseDir = prevBase;
                ModConflictDetector.Cache.Clear(); ManagerConflictCountsV2115.Clear();
                Dog.Step("del"); try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
 public static class Dog {
  public static string Dir=""; public static List<string> Log; public static List<string> Steps=new List<string>(); static System.Threading.Thread ui; static Stopwatch sw=Stopwatch.StartNew();
  public static void Step(string s){ lock(Steps) Steps.Add(sw.ElapsedMilliseconds+" "+s); }
  public static void Start(string d, List<string> l){ Dir=d; Log=l; ui=System.Threading.Thread.CurrentThread;
   var t=new System.Threading.Thread(()=>{ System.Threading.Thread.Sleep(240000);
#pragma warning disable 618
     string st=""; try{ ui.Suspend(); st=new StackTrace(ui,false).ToString(); ui.Resume(); }catch(Exception e){st=e.ToString();}
#pragma warning restore 618
     var all=new List<string>(Log); all.AddRange(Steps); all.Add("HANG "+st);
     File.WriteAllLines(Path.Combine(Dir,"selftest_v172.log"),all.ToArray()); Environment.Exit(3); }); t.IsBackground=true; t.Start(); }
 }
}
