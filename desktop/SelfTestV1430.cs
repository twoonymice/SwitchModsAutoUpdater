// v1.4.30 self-test suite: ARCropolis Thumbnail & Description Sync (preview.webp + info.toml).
// Verifies TOML escaping/merging, pure-C# WebP encoding from PNG & JPEG, per-mod preview/edit dialog
// (Cancel = zero writes, Save = writes info.toml & preview.webp), batch sync dialog (Fill Missing Only
// default + Overwrite mode), right-click context menu, Sync Metadata… button 1366px fit, and hidden off-screen windows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1430
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(15); } }

        static Rect BoundsIn(FrameworkElement fe, Visual rel)
        {
            if (fe == null) return Rect.Empty;
            try { return fe.TransformToAncestor(rel).TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight)); }
            catch { return Rect.Empty; }
        }

        static byte[] MakeSyntheticImageBytes(int w, int h, bool jpeg, bool withAlpha)
        {
            int stride = w * 4;
            var pixels = new byte[stride * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int o = y * stride + x * 4;
                    pixels[o] = (byte)((x * 255) / Math.Max(1, w - 1));       // B
                    pixels[o + 1] = (byte)((y * 255) / Math.Max(1, h - 1));   // G
                    pixels[o + 2] = (byte)(((x + y) * 127) / Math.Max(1, w + h - 2)); // R
                    pixels[o + 3] = withAlpha ? (byte)(128 + ((x * 127) / Math.Max(1, w - 1))) : (byte)255; // A
                }
            }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            bmp.Freeze();
            BitmapEncoder enc = jpeg ? (BitmapEncoder)new JpegBitmapEncoder { QualityLevel = 85 } : new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var ms = new MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }

        static bool IsDarkBrush(Brush b)
        {
            var sb = b as SolidColorBrush;
            if (sb == null) return false;
            int lum = (sb.Color.R + sb.Color.G + sb.Color.B) / 3;
            return lum < 64;
        }

        static bool IsHiddenOffscreen(Window w)
        {
            return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar;
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string tmpRoot = Path.Combine(workDir, "tmp_v1430_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string sdDir = Path.Combine(tmpRoot, "sd");
            Directory.CreateDirectory(sdDir);

            int passed = 0, failed = 0;
            var log = new StringBuilder();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail;
                log.AppendLine(line);
                Console.WriteLine(line);
            };

            var prevImgHook = ArcMetadataV1430.ImageDownloadHookForTestV1430;
            var prevProfHook = ArcMetadataV1430.ProfileFetchHookForTestV1430;
            var prevToggleHook = MainWindow.ToggleSourceHookForTest;

            try
            {
                // 1. Version check
                check("1. App version is 1.4.31 (1.4.31.0)",
                    RemoteSources.AppVersion == "1.4.36" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.36.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                // 2. TOML generation, escaping, HTML stripping, category mapping, round-trip & unknown-key preservation
                string htmlDesc = "<p>Adds <b>Cyber Mario</b> &amp; friends!<br/>Includes &quot;HD&quot; textures &amp; C:\\mods\\path.</p><ul><li>Line 2: Café 日本語</li></ul>";
                string cleanedDesc = ArcMetadataV1430.CleanHtmlDescription(htmlDesc);
                bool htmlOk = !cleanedDesc.Contains("<p>") && !cleanedDesc.Contains("<b>") && cleanedDesc.Contains("Cyber Mario & friends!")
                    && cleanedDesc.Contains("\"HD\"") && cleanedDesc.Contains("Café 日本語") && cleanedDesc.Contains("\n");

                var meta1 = new ArcModMetadataV1430
                {
                    DisplayName = "Cyber \"Mario\" \\ Deluxe — Café",
                    Authors = "StarCreator & Co.",
                    Version = "2.1.0",
                    Category = ArcMetadataV1430.MapGameBananaCategory("Skins"),
                    Description = cleanedDesc,
                    Url = "https://gamebanana.com/mods/555111"
                };
                string existingToml = "# User comment\nwifi_safe = true\ndisplay_name = \"Old Name\"\ndescription = \"\"\"\nOld multiline\ndescription\n\"\"\"\ncustom_flag = \"keep_me\"\n\n[extra_section]\nfoo = \"bar\"\n";
                string mergedToml = ArcMetadataV1430.GenerateOrMergeInfoToml(existingToml, meta1);
                var parsedBack = GameBananaClient.ParseInfoToml(mergedToml);
                bool tomlOk = htmlOk
                    && meta1.Category == "Fighter"
                    && mergedToml.Contains("display_name = \"Cyber \\\"Mario\\\" \\\\ Deluxe — Café\"")
                    && mergedToml.Contains("authors = \"StarCreator & Co.\"")
                    && mergedToml.Contains("version = \"2.1.0\"")
                    && mergedToml.Contains("category = \"Fighter\"")
                    && mergedToml.Contains("description = \"\"\"")
                    && mergedToml.Contains("wifi_safe = true")
                    && mergedToml.Contains("custom_flag = \"keep_me\"")
                    && mergedToml.Contains("[extra_section]")
                    && mergedToml.Contains("foo = \"bar\"")
                    && !mergedToml.Contains("Old multiline")
                    && parsedBack.Version == "2.1.0"
                    && parsedBack.Category == "Fighter"
                    && parsedBack.GameBananaId == "555111";
                check("2. TOML generation/merging escapes quotes, backslashes, newlines, UTF-8, strips HTML, maps category & preserves unknown keys/sections",
                    tomlOk, "cat=" + meta1.Category + " parsedId=" + parsedBack.GameBananaId + " len=" + mergedToml.Length);

                // 3. Pure-C# WebP encoder from PNG (with alpha + resize) and JPEG (opaque)
                byte[] pngBytes = MakeSyntheticImageBytes(640, 360, false, true);
                byte[] jpgBytes = MakeSyntheticImageBytes(240, 135, true, false);
                byte[] webpFromPng = WebpEncoderV1430.ConvertImageBytesToWebp(pngBytes);
                byte[] webpFromJpg = WebpEncoderV1430.ConvertImageBytesToWebp(jpgBytes);
                File.WriteAllBytes(Path.Combine(tmpRoot, "test_from_png.webp"), webpFromPng);
                File.WriteAllBytes(Path.Combine(tmpRoot, "test_from_jpg.webp"), webpFromJpg);

                bool pngWebpOk = WebpEncoderV1430.IsValidWebp(webpFromPng)
                    && Encoding.ASCII.GetString(webpFromPng, 12, 4) == "VP8L"
                    && webpFromPng[20] == 0x2F;
                bool jpgWebpOk = WebpEncoderV1430.IsValidWebp(webpFromJpg)
                    && Encoding.ASCII.GetString(webpFromJpg, 12, 4) == "VP8L"
                    && webpFromJpg[20] == 0x2F;
                // Decode VP8L header width/height from webpFromPng to verify resize (640x360 -> 480x270)
                uint hdrBits = (uint)(webpFromPng[21] | (webpFromPng[22] << 8) | (webpFromPng[23] << 16) | (webpFromPng[24] << 24));
                int decW = (int)(hdrBits & 0x3FFF) + 1;
                int decH = (int)((hdrBits >> 14) & 0x3FFF) + 1;
                bool resizedOk = decW <= WebpEncoderV1430.DefaultMaxWidth && decH <= WebpEncoderV1430.DefaultMaxHeight && decW > 0 && decH > 0;
                check("3. Pure-C# WebP encoder produces valid RIFF....WEBP (VP8L) from PNG & JPEG and resizes oversized images",
                    pngWebpOk && jpgWebpOk && resizedOk,
                    "pngWebp=" + webpFromPng.Length + "B(" + decW + "x" + decH + ") jpgWebp=" + webpFromJpg.Length + "B");

                // Prepare mocked GameBanana profile JSON parser & image downloader
                string mockJson = "{\"_idRow\":555111,\"_sName\":\"Galaxy Cloud\",\"_sVersion\":\"1.3.0\",\"_sProfileUrl\":\"https://gamebanana.com/mods/555111\",\"_sText\":\"<p>Shiny <b>Galaxy Cloud</b> skin.<br/>Wi-Fi safe!</p>\",\"_aSubmitter\":{\"_sName\":\"CloudMaker\"},\"_aCategory\":{\"_sName\":\"Skins\"},\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https://images.gamebanana.com/img/ss/mods\",\"_sFile530\":\"mock_preview1.jpg\",\"_sFile220\":\"mock_220.jpg\"},{\"_sBaseUrl\":\"https://images.gamebanana.com/img/ss/mods\",\"_sFile530\":\"mock_preview2.png\"}]}}";
                var parsedProf = GameBananaClient.ParseProfilePageJson(mockJson, "555111");
                bool profOk = parsedProf != null && parsedProf.Description.Contains("Galaxy Cloud") && parsedProf.PreviewImageUrls.Count == 2
                    && parsedProf.PreviewImageUrls[0].EndsWith("mock_preview1.jpg");
                check("4. GameBananaClient.ParseProfilePageJson parses _sText description and all _aPreviewMedia._aImages URLs",
                    profOk, "descLen=" + (parsedProf != null ? parsedProf.Description.Length : 0) + " imgs=" + (parsedProf != null ? parsedProf.PreviewImageUrls.Count : 0));

                ArcMetadataV1430.ProfileFetchHookForTestV1430 = id =>
                {
                    var p = GameBananaClient.ParseProfilePageJson(mockJson, id);
                    p.ModId = id;
                    p.Name = "Galaxy Mod " + id;
                    p.ProfileUrl = "https://gamebanana.com/mods/" + id;
                    return p;
                };
                ArcMetadataV1430.ImageDownloadHookForTestV1430 = url => url.EndsWith(".png") ? pngBytes : jpgBytes;

                // Create mock SD mod folders
                string modA = Path.Combine(sdDir, "ultimate", "mods", "GalaxyCloud");
                string modB = Path.Combine(sdDir, "ultimate", "mods", "PartialMod");
                string modC = Path.Combine(sdDir, "ultimate", "mods", "CompleteMod");
                Directory.CreateDirectory(modA);
                Directory.CreateDirectory(modB);
                Directory.CreateDirectory(modC);
                File.WriteAllText(Path.Combine(modB, "info.toml"), "display_name = \"Keep Partial Info\"\nauthors = \"OrigAuthor\"\n", new UTF8Encoding(false));
                string origCompleteToml = "display_name = \"Keep Complete Info\"\nauthors = \"OrigComplete\"\n";
                byte[] origCompleteWebp = Encoding.ASCII.GetBytes("RIFF\x10\x00\x00\x00WEBPVP8L\x04\x00\x00\x00\x2f\x00\x00\x00");
                File.WriteAllText(Path.Combine(modC, "info.toml"), origCompleteToml, new UTF8Encoding(false));
                File.WriteAllBytes(Path.Combine(modC, "preview.webp"), origCompleteWebp);

                // Also add ARCropolis workspace files so + New Workspace & Sync Metadata… are both visible at 1366px
                string arcCfg = Path.Combine(sdDir, "ultimate", "arcropolis", "config", "1111111111111111", "2222222222222222");
                Directory.CreateDirectory(arcCfg);
                File.WriteAllText(Path.Combine(arcCfg, "workspace"), "Main", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(arcCfg, "workspace_list"), "{\"Default\":\"presets\",\"Main\":\"Main_preset\"}", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(arcCfg, "Main_preset"), "[]", new UTF8Encoding(false));

                var rowA = new ComponentRow { Component = "GalaxyCloud", Category = "Smash Mods", SwitchPath = "/ultimate/mods/GalaxyCloud", IsCosmeticMod = true, GameBananaId = "555111", GameBananaUrl = "https://gamebanana.com/mods/555111" };
                var rowB = new ComponentRow { Component = "PartialMod", Category = "Smash Mods", SwitchPath = "/ultimate/mods/PartialMod", IsCosmeticMod = true, GameBananaId = "555222", GameBananaUrl = "https://gamebanana.com/mods/555222" };
                var rowC = new ComponentRow { Component = "CompleteMod", Category = "Smash Mods", SwitchPath = "/ultimate/mods/CompleteMod", IsCosmeticMod = true, GameBananaId = "555333", GameBananaUrl = "https://gamebanana.com/mods/555333" };
                var rowUnlinked = new ComponentRow { Component = "UnlinkedSkin", Category = "Smash Mods", SwitchPath = "/ultimate/mods/UnlinkedSkin", IsCosmeticMod = true, GameBananaId = "" };
                var rowSwitch = new ComponentRow { Component = "Atmosphere", Category = "Switch CFW", SwitchPath = "/atmosphere/", IsCosmeticMod = false, GameBananaId = "" };

                var app = Application.Current ?? new Application();
                SelfTestWindowGuardV1423.InstallGlobal();

                var win = new MainWindow(true);
                win.Width = 1366;
                win.Height = 768;
                MainWindow.ToggleSourceHookForTest = () => new LocalSdFs(sdDir);
                win.Show();
                PumpMs(win, 80);

                check("5. MainWindow stays hidden off-screen in self-tests (Opacity=0, Left=-32000, ShowInTaskbar=false)",
                    IsHiddenOffscreen(win), "Opacity=" + win.Opacity + " Left=" + win.Left + " ShowInTaskbar=" + win.ShowInTaskbar);

                // 6. Per-mod metadata dialog: populates from mock GB, allows editing, Cancel writes nothing, Save writes both
                var fs = new LocalSdFs(sdDir);
                var target = PushEngine.Wrap(fs, null);
                var fetchedA = ArcMetadataV1430.FetchMetadataForRow(rowA, fs);
                var editDlg = new ArcMetadataEditDialogV1430(win, fetchedA);
                editDlg.Show();
                PumpMs(editDlg, 60);

                bool editDlgVisualOk = IsHiddenOffscreen(editDlg) && IsDarkBrush(editDlg.Background)
                    && editDlg.DisplayNameBoxForTestV1430.Text == "Galaxy Mod 555111"
                    && editDlg.AuthorsBoxForTestV1430.Text == "CloudMaker"
                    && editDlg.CategoryBoxForTestV1430.Text == "Fighter"
                    && editDlg.DescriptionBoxForTestV1430.Text.Contains("Wi-Fi safe!");

                // Edit fields then click Cancel -> zero writes
                editDlg.DisplayNameBoxForTestV1430.Text = "Edited Galaxy Cloud";
                editDlg.AuthorsBoxForTestV1430.Text = "Eric & CloudMaker";
                editDlg.DescriptionBoxForTestV1430.Text = "Line 1 with \"quotes\"\nLine 2 Café";
                editDlg.CancelButtonForTestV1430.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PumpMs(win, 30);
                bool cancelZeroWrites = !editDlg.Confirmed
                    && !File.Exists(Path.Combine(modA, "info.toml"))
                    && !File.Exists(Path.Combine(modA, "preview.webp"));

                // Re-open, edit, click Save, and execute WriteMetadataToMod
                var editDlg2 = new ArcMetadataEditDialogV1430(win, ArcMetadataV1430.FetchMetadataForRow(rowA, fs));
                editDlg2.Show();
                PumpMs(editDlg2, 50);
                editDlg2.DisplayNameBoxForTestV1430.Text = "Edited Galaxy Cloud";
                editDlg2.AuthorsBoxForTestV1430.Text = "Eric & CloudMaker";
                editDlg2.DescriptionBoxForTestV1430.Text = "Line 1 with \"quotes\"\nLine 2 Café";
                editDlg2.SaveButtonForTestV1430.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PumpMs(win, 30);

                var writeResA = editDlg2.Confirmed ? ArcMetadataV1430.WriteMetadataToMod(fs, target, editDlg2.Metadata) : null;
                byte[] writtenTomlBytes = File.Exists(Path.Combine(modA, "info.toml")) ? File.ReadAllBytes(Path.Combine(modA, "info.toml")) : new byte[0];
                bool noBom = writtenTomlBytes.Length >= 3 && !(writtenTomlBytes[0] == 0xEF && writtenTomlBytes[1] == 0xBB && writtenTomlBytes[2] == 0xBF);
                string writtenTomlStr = Encoding.UTF8.GetString(writtenTomlBytes);
                byte[] writtenWebpBytes = File.Exists(Path.Combine(modA, "preview.webp")) ? File.ReadAllBytes(Path.Combine(modA, "preview.webp")) : new byte[0];
                bool saveOk = editDlg2.Confirmed && writeResA != null && writeResA.Ok && writeResA.WroteInfoToml && writeResA.WrotePreviewWebp
                    && noBom && writtenTomlStr.Contains("Edited Galaxy Cloud") && writtenTomlStr.Contains("Eric & CloudMaker")
                    && WebpEncoderV1430.IsValidWebp(writtenWebpBytes);

                check("6. Per-mod metadata dialog populates from GameBanana, is dark & off-screen, Cancel writes nothing, Save writes UTF-8 info.toml & valid preview.webp",
                    editDlgVisualOk && cancelZeroWrites && saveOk,
                    "visual=" + editDlgVisualOk + " cancelZero=" + cancelZeroWrites + " saveOk=" + saveOk + " webpLen=" + writtenWebpBytes.Length);

                // 7. Batch sync dialog: defaults to Fill Missing Only (leaves existing untouched), Overwrite overwrites existing
                // Reset modA so modA is missing both, modB is missing preview.webp only, modC has both
                File.Delete(Path.Combine(modA, "info.toml"));
                File.Delete(Path.Combine(modA, "preview.webp"));

                var batchItems = new List<ArcBatchItemV1430>
                {
                    new ArcBatchItemV1430 { Row = rowA, ModName = "GalaxyCloud", ModFolder = "GalaxyCloud", ModRelPath = "ultimate/mods/GalaxyCloud", GameBananaId = "555111", HasInfoToml = false, HasPreviewWebp = false },
                    new ArcBatchItemV1430 { Row = rowB, ModName = "PartialMod", ModFolder = "PartialMod", ModRelPath = "ultimate/mods/PartialMod", GameBananaId = "555222", HasInfoToml = true, HasPreviewWebp = false },
                    new ArcBatchItemV1430 { Row = rowC, ModName = "CompleteMod", ModFolder = "CompleteMod", ModRelPath = "ultimate/mods/CompleteMod", GameBananaId = "555333", HasInfoToml = true, HasPreviewWebp = true }
                };
                var batchDlg = new ArcMetadataBatchDialogV1430(win, batchItems, () => new LocalSdFs(sdDir), null);
                batchDlg.Show();
                PumpMs(batchDlg, 50);

                bool batchDefaultsOk = IsHiddenOffscreen(batchDlg) && IsDarkBrush(batchDlg.Background)
                    && batchDlg.OverwriteCheckForTestV1430.IsChecked == false
                    && batchItems[0].ActionText == "Write both"
                    && batchItems[1].ActionText == "Write preview.webp"
                    && batchItems[2].ActionText == "Skip (already exists)";

                batchDlg.RunSyncSynchronousForTestV1430();
                PumpMs(batchDlg, 30);

                bool fillMissingOk = batchDlg.SyncedCountForTestV1430 == 2 && batchDlg.SkippedCountForTestV1430 == 1
                    && File.Exists(Path.Combine(modA, "info.toml")) && WebpEncoderV1430.IsValidWebp(File.ReadAllBytes(Path.Combine(modA, "preview.webp")))
                    && File.ReadAllText(Path.Combine(modB, "info.toml")).Contains("Keep Partial Info")
                    && WebpEncoderV1430.IsValidWebp(File.ReadAllBytes(Path.Combine(modB, "preview.webp")))
                    && File.ReadAllText(Path.Combine(modC, "info.toml")) == origCompleteToml
                    && File.ReadAllBytes(Path.Combine(modC, "preview.webp")).SequenceEqual(origCompleteWebp);

                // Now check Overwrite existing metadata and run again -> CompleteMod gets overwritten
                batchDlg.OverwriteCheckForTestV1430.IsChecked = true;
                PumpMs(batchDlg, 20);
                bool overwriteActionOk = batchItems[2].ActionText == "Overwrite both";
                batchDlg.RunSyncSynchronousForTestV1430();
                PumpMs(batchDlg, 30);
                bool overwriteAppliedOk = File.ReadAllText(Path.Combine(modC, "info.toml")).Contains("Galaxy Mod 555333")
                    && WebpEncoderV1430.IsValidWebp(File.ReadAllBytes(Path.Combine(modC, "preview.webp")))
                    && !File.ReadAllBytes(Path.Combine(modC, "preview.webp")).SequenceEqual(origCompleteWebp);
                batchDlg.Close();

                check("7. Batch sync dialog fills missing-only by default (preserving existing files) and overwrites when Overwrite is checked",
                    batchDefaultsOk && fillMissingOk && overwriteActionOk && overwriteAppliedOk,
                    "defaults=" + batchDefaultsOk + " fillMissing=" + fillMissingOk + " ovAct=" + overwriteActionOk + " ovApp=" + overwriteAppliedOk);

                // 8. Right-click context menu & Sync Metadata… toolbar button at 1366px
                bool linkedDetectOk = ArcMetadataV1430.IsLinkedArcMod(rowA)
                    && !ArcMetadataV1430.IsLinkedArcMod(rowUnlinked)
                    && !ArcMetadataV1430.IsLinkedArcMod(rowSwitch);

                win.SwitchPageForTest(false);
                PumpMs(win, 50);
                bool hiddenOnSwitch = win.SyncMetadataBtnForTestV1430 != null && win.SyncMetadataBtnForTestV1430.Visibility != Visibility.Visible;

                ArcPresetReader.RememberChoicesV1422(fs, ArcPresetReader.ListChoices(fs));
                win.SwitchPageForTest(true);
                win.RefreshArcProfileChoicesV1420();
                // SwitchPageForTest already calls UpdateArcProfilePickerVisibilityV1420
                PumpMs(win, 80);

                var btn = win.SyncMetadataBtnForTestV1430;
                Rect bb = BoundsIn(btn, win);
                Rect nb = BoundsIn(win.NewWorkspaceButtonForTestV1429, win);
                bool visOnSmash = btn != null && btn.Visibility == Visibility.Visible && bb.Width > 50 && bb.Height > 18;
                bool fits1366 = bb.Right <= win.ActualWidth - 4 && bb.Left >= 0;
                bool noOverlap = nb.IsEmpty || !bb.IntersectsWith(nb);

                bool allHidden = true;
                foreach (Window w in Application.Current.Windows)
                    if (!IsHiddenOffscreen(w)) allHidden = false;

                check("8. Linked-mod detection, Sync Metadata… button (Smash-only, 1366px fit, zero overlap), and all windows hidden off-screen",
                    linkedDetectOk && hiddenOnSwitch && visOnSmash && fits1366 && noOverlap && allHidden,
                    "linked=" + linkedDetectOk + " hidSw=" + hiddenOnSwitch + " visSm=" + visOnSmash + " right=" + bb.Right.ToString("0.0") + "/" + win.ActualWidth.ToString("0.0") + " noOverlap=" + noOverlap + " allHidden=" + allHidden);

                win.Close();
            }
            catch (Exception ex)
            {
                check("Unhandled exception in SelfTestV1430", false, ex.ToString());
            }
            finally
            {
                ArcMetadataV1430.ImageDownloadHookForTestV1430 = prevImgHook;
                ArcMetadataV1430.ProfileFetchHookForTestV1430 = prevProfHook;
                MainWindow.ToggleSourceHookForTest = prevToggleHook;
                try { File.WriteAllText(Path.Combine(workDir, "selftest_v1430.log"), log.ToString(), new UTF8Encoding(false)); } catch { }
            }

            Console.WriteLine("SelfTestV1430: " + passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
