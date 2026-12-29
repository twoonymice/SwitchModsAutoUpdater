// v2.1.20 lean self-tests (headless, non-modal, synthetic fixtures, no audio device).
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
    public static class SelfTestV2120
    {
        static void Pump(Func<bool> until)
        {
            var d = Dispatcher.CurrentDispatcher;
            for (int i = 0; i < 200; i++)
            {
                d.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
                if (until()) return;
                System.Threading.Thread.Sleep(25);
            }
        }

        static BitmapSource Bmp(byte v)
        {
            int w = 40, h = 60;
            var px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = v; px[i + 1] = 0x80; px[i + 2] = 0x40; px[i + 3] = 0xFF; }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            b.Freeze();
            return b;
        }

        static StageThumbV190 T(BitmapSource b) { return new StageThumbV190 { Image = b, SourcePath = "x.png" }; }
        static Grid G(Border b) { return (Grid)b.Child; }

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

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2120_test_" + Guid.NewGuid().ToString("N"));
            string prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            MainWindow w = null; Window dlg = null;
            var art = Bmp(0x30);
            try
            {
                string sd = Path.Combine(tmp, "sd");
                string mod = Path.Combine(sd, "ultimate", "mods", "Synthetic Voice");
                string vdir = Path.Combine(mod, "sound", "bank", "fighter_voice");
                Directory.CreateDirectory(vdir);
                string file = Path.Combine(vdir, "vc_captain_c01.nus3audio");
                File.WriteAllBytes(file, SoundBankV2120.SyntheticNus3(new[] { "empty_slot", "vc_blip", "vc_one", "vc_two", "vc_broken" }, new[] { 0, 0.02, 1.0, 1.5, 2.0 }));
                File.WriteAllText(Path.Combine(vdir, "vc_captain_c01.nus3bank"), "meta");
                string sdir = Path.Combine(mod, "sound", "bank", "fighter");
                Directory.CreateDirectory(sdir);
                File.WriteAllBytes(Path.Combine(sdir, "se_captain_c01.nus3audio"), SoundBankV2120.SyntheticNus3(new[] { "se_hit" }, new[] { 1.0 }));
                SoundsThumbV2120.HookForTest = d => T(art);
                SoundsThumbV2120.ClearCache();

                // 158
                var box = SoundsThumbV2120.Make(mod, "Synthetic Voice", "", false, 160, 90);
                Pump(() => SoundsThumbV2120.SourceOf(box) != null);
                G(box).Children.Insert(0, new Border { Tag = ThumbCenterCropV185.BrushTagV185 });
                int t1 = SoundsThumbV2120.Begin(box), t2 = SoundsThumbV2120.Begin(box);
                var newer = Bmp(0xC0);
                bool applied = SoundsThumbV2120.Show(box, t2, T(newer), "preview", "");
                bool stale = !SoundsThumbV2120.Show(box, t1, T(Bmp(0x90)), "preview", "");
                bool one = G(box).Children.Count == 1 && G(box).Children[0] is Image && ReferenceEquals(((Image)G(box).Children[0]).Source, newer);
                var legacy = new Border { Child = new Grid(), Tag = "X:image" };
                ThumbFallbackV217.PutImage(legacy, art, ":image");
                G(legacy).Children.Insert(0, new Border { Tag = ThumbCenterCropV185.BrushTagV185 });
                ThumbFallbackV217.PutImage(legacy, newer, ":image");
                check("158. Sounds Manager thumbnails: several async loads leave exactly one image per card and stale loads are ignored",
                    applied && stale && one && G(legacy).Children.Count == 1, "applied=" + applied + " stale=" + stale + " children=" + G(box).Children.Count + " legacy=" + G(legacy).Children.Count);

                // 159
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                w = new MainWindow(true);
                w.Show();
                dlg = w.BuildMusicDialogV1514();
                dlg.Show();
                w.SoundsCategoryTabsForTestV2117.SelectedIndex = 1;
                var host = w.SfxRevampForTestV217;
                host.StateBox.SelectedIndex = 0;
                host.SetView(true, false);
                var rows = host.ListForTest.Items.OfType<ListBoxItem>().Where(li => li.Tag is SfxEntryV217).ToList();
                var row = rows.First();
                var rowThumb = ToolRevampHostV216.RowThumbV2120(row);
                host.ListForTest.SelectedItem = row;
                var card = host.CardForTestV2120(row);
                var cardThumb = ToolRevampV216.Logical(card).OfType<Border>().First(SoundsThumbV2120.IsManaged);
                Pump(() => host.PaneImage.Source != null && SoundsThumbV2120.SourceOf(cardThumb) != null);
                var ri = G(rowThumb).Children.OfType<Image>().FirstOrDefault();
                var ci = G(cardThumb).Children.OfType<Image>().FirstOrDefault();
                bool same = ri != null && ci != null && ReferenceEquals(ri.Source, ci.Source) && ReferenceEquals(host.PaneImage.Source, ci.Source);
                bool uniform = ri != null && ci != null && ri.Stretch == Stretch.Uniform && ci.Stretch == Stretch.Uniform && host.PaneImage.Stretch == Stretch.Uniform;
                check("159. Sounds Manager Details rows, Gallery cards and the details pane share one image, letterboxed (Uniform)",
                    same && uniform && G(rowThumb).Children.Count == 1 && G(cardThumb).Children.Count == 1, "same=" + same + " uniform=" + uniform);

                // 160
                string label = SoundBankV2120.CountLabel(2, 5);
                var es = SoundBankV2120.ForFile(file);
                bool parsed = es.Count == 5 && es[0].Empty && es[2].Name == "vc_one" && es[2].Index == 3 && Math.Abs(es[2].DurationSec - 1.0) < 0.001 && SoundBankV2120.DecodeArgs(es[2], "o.wav").Contains("-s 3");
                bool cardLabel = rows.Count == 1 && ToolRevampV216.Logical(card).OfType<TextBlock>().Any(t => t.Text == label) && label.EndsWith("5 sounds");
                var played = new List<string>();
                SoundDecodeCacheV2120.DecodeHookForTest = (e, o) => { if (e.Name == "vc_broken") return false; File.WriteAllBytes(o, Wav()); return true; };
                SoundSubmenuV2120.PlayHookForTest = (e, o) => played.Add(e.Name);
                host.DoubleClickActionV2117();
                var v = w.SoundViewV2120;
                bool listed = v != null && v.Groups.Count == 2 && v.Visible.Count == 6;
                string detail = "";
                bool flow = false;
                if (v != null)
                {
                    v.AutoNext.IsChecked = true;
                    v.SetView(false);
                    int gridRows = v.List.Items.OfType<ListBoxItem>().Count(li => li.Tag is SoundEntryV2120 && ((Grid)li.Content).ColumnDefinitions.Count == 5);
                    w.SoundsNextBtnForTestV2117.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // vc_two
                    v.OnEnded();      // skips the broken entry, lands on se_hit
                    v.Step(-1);       // vc_broken fails with a message
                    bool errShown = v.Message.Contains("could not be decoded");
                    v.Search.Text = "vc_one";
                    v.SetView(true);
                    int filtered = v.Visible.Count;
                    string dir = v.Cache.Dir;
                    bool cachedTmp = Directory.Exists(dir);
                    v.BackButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    detail = string.Join(",", played.ToArray()) + " rows=" + gridRows + " err=" + errShown + " filtered=" + filtered;
                    flow = detail.StartsWith("vc_one,vc_two,se_hit ") && gridRows == 6 && errShown && filtered == 1 && cachedTmp && !Directory.Exists(dir)
                        && w.SoundViewV2120 == null && w.SoundsCategoryTabsForTestV2117.Visibility == Visibility.Visible && File.Exists(file);
                }
                check("160. Multi-entry .nus3audio counts internal sounds; the per-mod sound view lists them, skips placeholders, plays and advances, reports decode errors and cleans up",
                    parsed && cardLabel && listed && flow, "parsed=" + parsed + " card=" + cardLabel + " cards=" + rows.Count + " listed=" + listed + " " + detail);
            }
            catch (Exception ex) { check("158-160. v2.1.20 Sounds Manager", false, ex.ToString()); }
            finally
            {
                SoundsThumbV2120.HookForTest = null; SoundsThumbV2120.ClearCache();
                SoundDecodeCacheV2120.DecodeHookForTest = null; SoundSubmenuV2120.PlayHookForTest = null;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (w != null) try { w.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
