// v2.2.15: lean self-tests for image matching (dHash tile collage + capped boost),
// blurred static dialog backgrounds, and auto-hide taskbar room clamp + Settings toggle.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2215
    {
        static Bitmap MakePatternBitmap(int w, int h, int seed)
        {
            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    double fx = (double)x / w;
                    double fy = (double)y / h;
                    int r, g, b;
                    if (seed == 1)
                    {
                        double v = Math.Sin(fx * 9.0 + fy * 3.0) * 0.5 + 0.5;
                        double u = Math.Cos(fy * 11.0 - fx * 4.0) * 0.5 + 0.5;
                        r = (int)(v * 220 + 20);
                        g = (int)(u * 200 + 25);
                        b = (int)((fx * 0.6 + (1.0 - fy) * 0.4) * 210 + 20);
                        if (x > w / 4 && x < w * 3 / 4 && y > h / 3 && y < h * 2 / 3) { r = 240; g = 60; b = 40; }
                    }
                    else
                    {
                        double v = Math.Cos(fx * 13.0 + seed * 2.1) * Math.Sin(fy * 7.0 + seed) * 0.5 + 0.5;
                        r = (int)(v * 210 + 20);
                        g = (int)(((x / 10 + y / 10 + seed) % 2 == 0 ? 0.8 : 0.2) * 220);
                        b = (int)((1.0 - v) * 220 + 20);
                    }
                    bmp.SetPixel(x, y, System.Drawing.Color.FromArgb(255, Math.Min(255, Math.Max(0, r)), Math.Min(255, Math.Max(0, g)), Math.Min(255, Math.Max(0, b))));
                }
            }
            return bmp;
        }

        static byte[] ToPngBytes(Bitmap bmp)
        {
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        public static void Run(Action<string, bool, string> check)
        {
            // 206. dHash tile match finds a sub-image inside a 2x2 collage, 3x3 collage, and mirror-flipped.
            const string n1 = "206. v2.2.15: dHash tile match finds a sub-image in a collage (2x2, 3x3, and mirror-flipped)";
            try
            {
                using (var sub = MakePatternBitmap(120, 120, 1))
                using (var other = MakePatternBitmap(120, 120, 7))
                using (var col2 = new Bitmap(240, 240, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (var col3 = new Bitmap(360, 360, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (var g2 = Graphics.FromImage(col2))
                    {
                        g2.Clear(System.Drawing.Color.FromArgb(30, 35, 45));
                        g2.DrawImage(other, 0, 0, 120, 120);
                        g2.DrawImage(sub, 120, 0, 120, 120);   // top-right tile
                        g2.DrawImage(other, 0, 120, 120, 120);
                        g2.DrawImage(other, 120, 120, 120, 120);
                    }
                    using (var subFlip = (Bitmap)sub.Clone())
                    {
                        subFlip.RotateFlip(RotateFlipType.RotateNoneFlipX);
                        using (var g3 = Graphics.FromImage(col3))
                        {
                            g3.Clear(System.Drawing.Color.FromArgb(20, 25, 35));
                            for (int gy = 0; gy < 3; gy++)
                                for (int gx = 0; gx < 3; gx++)
                                    g3.DrawImage(gx == 2 && gy == 1 ? subFlip : other, gx * 120, gy * 120, 120, 120);
                        }
                    }
                    var locH = ImageMatchV2215.ComputeLocalHashes(sub);
                    var h2 = ImageMatchV2215.BuildCandidateTileHashes(col2);
                    var h3 = ImageMatchV2215.BuildCandidateTileHashes(col3);
                    var hOther = ImageMatchV2215.BuildCandidateTileHashes(other);
                    int d2 = ImageMatchV2215.BestHammingDistance(locH, h2);
                    int d3 = ImageMatchV2215.BestHammingDistance(locH, h3);
                    int dOther = ImageMatchV2215.BestHammingDistance(locH, hOther);
                    bool ok = locH.Length >= 2 && d2 <= 4 && d3 <= 4 && dOther > ImageMatchV2215.StrongMaxDist;
                    check(n1, ok, "d2=" + d2 + " d3=" + d3 + " dOther=" + dOther + " loc=" + locH.Length);
                }
            }
            catch (Exception ex) { check(n1, false, ex.ToString()); }

            // 207. Confidence boost is capped (never decisive alone, never subtracts, shows evidence, caches on disk).
            const string n2 = "207. v2.2.15: image match confidence boost is capped, never subtracts, and records evidence";
            string tmpDir = Path.Combine(Path.GetTempPath(), "sua_v2215_img_" + Guid.NewGuid().ToString("N"));
            var prevImgHook = ImageMatchV2215.ImageBytesHookForTest;
            var prevCacheDir = ImageMatchV2215.CacheDirOverrideForTest;
            var prevEnabled = ImageMatchV2215.EnabledOverrideForTest;
            try
            {
                int b1, b2, b3, b4, b5;
                int r1 = ImageMatchV2215.ApplyCappedBoost(50, 0, out b1);     // 62 (boost +12, < 84)
                int r2 = ImageMatchV2215.ApplyCappedBoost(69, 0, out b2);     // 81 (capped <= 84 for weak title)
                int r3 = ImageMatchV2215.ApplyCappedBoost(88, 0, out b3);     // 94 (capped at 94)
                int r4 = ImageMatchV2215.ApplyCappedBoost(100, 0, out b4);    // 100 (settled unchanged)
                int r5 = ImageMatchV2215.ApplyCappedBoost(60, 24, out b5);    // 60 (miss never subtracts)
                bool mathOk = r1 == 62 && b1 == 12 && r2 <= ImageMatchV2215.WeakTitleCap && r3 == 94 && r4 == 100 && r5 == 60 && b5 == 0;

                string modDir = Path.Combine(tmpDir, "mod");
                string cacheDir = Path.Combine(tmpDir, "cache");
                Directory.CreateDirectory(modDir);
                Directory.CreateDirectory(cacheDir);
                byte[] collagePng, otherPng;
                using (var sub = MakePatternBitmap(120, 120, 1))
                using (var other = MakePatternBitmap(120, 120, 9))
                using (var col = new Bitmap(240, 240, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    sub.Save(Path.Combine(modDir, "preview.png"), ImageFormat.Png);
                    using (var g = Graphics.FromImage(col))
                    {
                        g.DrawImage(other, 0, 0, 120, 120);
                        g.DrawImage(other, 120, 0, 120, 120);
                        g.DrawImage(sub, 0, 120, 120, 120);
                        g.DrawImage(other, 120, 120, 120, 120);
                    }
                    collagePng = ToPngBytes(col);
                    otherPng = ToPngBytes(other);
                }

                ImageMatchV2215.ClearMemCache();
                ImageMatchV2215.CacheDirOverrideForTest = cacheDir;
                ImageMatchV2215.EnabledOverrideForTest = true;
                ImageMatchV2215.ImageBytesHookForTest = u => u.Contains("good") ? collagePng : otherPng;

                var h = new ScanHintsV2200 { Dir = modDir, Kind = "skin", Folder = "TestSkin" };
                var cGood = new RankedCandidateV2200
                {
                    Gb = new GbSearchCandidate { ModId = "101", Name = "Good Cand", ThumbnailUrl = "https://img.invalid/good_thumb.png" },
                    Profile = new GbModProfile { ModId = "101", PreviewImageUrls = new List<string> { "https://img.invalid/good_gallery.png" } },
                    Confidence = 72,
                    Order = 72
                };
                var cBad = new RankedCandidateV2200
                {
                    Gb = new GbSearchCandidate { ModId = "102", Name = "Other Cand", ThumbnailUrl = "https://img.invalid/bad_thumb.png" },
                    Confidence = 72,
                    Order = 72
                };
                var list = new List<RankedCandidateV2200> { cBad, cGood };
                ImageMatchV2215.BoostCandidates(h, list, true, CancellationToken.None);
                bool hasEvidence = cGood.Hints.Any(x => x.StartsWith("image match", StringComparison.OrdinalIgnoreCase));
                bool diskCached = Directory.GetFiles(cacheDir, "*.txt").Length >= 2;
                bool flowOk = cGood.Confidence > 72 && cGood.Confidence <= 94 && cBad.Confidence == 72 && cGood.Order > cBad.Order && hasEvidence && diskCached;
                check(n2, mathOk && flowOk, "math=" + mathOk + " goodConf=" + cGood.Confidence + " badConf=" + cBad.Confidence + " hints=" + cGood.HintText + " cached=" + diskCached);
            }
            catch (Exception ex) { check(n2, false, ex.ToString()); }
            finally
            {
                ImageMatchV2215.ImageBytesHookForTest = prevImgHook;
                ImageMatchV2215.CacheDirOverrideForTest = prevCacheDir;
                ImageMatchV2215.EnabledOverrideForTest = prevEnabled;
                ImageMatchV2215.ClearMemCache();
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }

            // 208. Blurred static dialog background picks owner page, uses BgArtworkOpacity, leaves button opacity unchanged.
            const string n3 = "208. v2.2.15: dialog blurred background picks owner page, is static with Gaussian blur, and preserves button opacity";
            string prevPrefPath = UiPrefsV166.OverridePathForTest;
            string prefTmp = Path.Combine(Path.GetTempPath(), "sua_v2215_prefs_" + Guid.NewGuid().ToString("N") + ".json");
            MainWindow mw = null;
            Window dlgSwitch = null, dlgSmash = null;
            try
            {
                UiPrefsV166.OverridePathForTest = prefTmp;
                UiPrefsV166.BgArtworkOpacity = 0.42;

                mw = new MainWindow(true);
                mw.Left = -20000; mw.Top = -20000; mw.ShowInTaskbar = false;
                mw.Show();
                // Switch page -> bg_switch_mods.jpg
                dlgSwitch = new Window { Width = 360, Height = 240, Left = -20000, Top = -20000, ShowInTaskbar = false, Owner = mw, Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x18, 0x21)) };
                var btn = new Button { Content = "OK", Opacity = 1.0, Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2D, 0x7A, 0xF5)) };
                var sp = new StackPanel { Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x18, 0x21)) };
                sp.Children.Add(btn);
                dlgSwitch.Content = sp;
                DialogBlurBackgroundV2215.Apply(dlgSwitch);

                var imgSw = DialogBlurBackgroundV2215.FindBlurImageForTest(dlgSwitch);
                var fxSw = imgSw != null ? imgSw.Effect as BlurEffect : null;
                bool swOk = DialogBlurBackgroundV2215.GetPageBgName(dlgSwitch) == "bg_switch_mods.jpg"
                    && imgSw != null && imgSw.Source != null
                    && Math.Abs(imgSw.Opacity - 0.42) < 0.001
                    && fxSw != null && fxSw.KernelType == KernelType.Gaussian && fxSw.Radius >= 24.0
                    && imgSw.CacheMode is BitmapCache
                    && Math.Abs(btn.Opacity - 1.0) < 0.001;

                // Smash page -> bg_smash_mods.jpg
                mw.SwitchPageForTest(true);
                dlgSmash = new Window { Width = 360, Height = 240, Left = -20000, Top = -20000, ShowInTaskbar = false, Owner = mw, Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x18, 0x21)) };
                dlgSmash.Content = new Grid();
                DialogBlurBackgroundV2215.Apply(dlgSmash);
                var imgSm = DialogBlurBackgroundV2215.FindBlurImageForTest(dlgSmash);
                bool smOk = DialogBlurBackgroundV2215.GetPageBgName(dlgSmash) == "bg_smash_mods.jpg"
                    && imgSm != null && imgSm.Source != null && !ReferenceEquals(imgSw != null ? imgSw.Source : null, imgSm.Source);

                // MainWindow itself is never wrapped
                DialogBlurBackgroundV2215.Apply(mw);
                bool mainUntouched = DialogBlurBackgroundV2215.FindBlurImageForTest(mw) == null;

                check(n3, swOk && smOk && mainUntouched, "sw=" + swOk + " sm=" + smOk + " mainUntouched=" + mainUntouched);
            }
            catch (Exception ex) { check(n3, false, ex.ToString()); }
            finally
            {
                try { if (dlgSmash != null) dlgSmash.Close(); } catch { }
                try { if (dlgSwitch != null) dlgSwitch.Close(); } catch { }
                try { if (mw != null) mw.Close(); } catch { }
                UiPrefsV166.OverridePathForTest = prevPrefPath;
                try { if (File.Exists(prefTmp)) File.Delete(prefTmp); } catch { }
            }

            // 209. Auto-hide taskbar clamp math + Settings toggle default ON.
            const string n4 = "209. v2.2.15: auto-hide taskbar clamp shrinks when popped up, restores when hidden, and Settings toggle defaults ON";
            string prevPref2 = UiPrefsV166.OverridePathForTest;
            string prefTmp2 = Path.Combine(Path.GetTempPath(), "sua_v2215_prefs2_" + Guid.NewGuid().ToString("N") + ".json");
            SettingsWindow swin = null;
            try
            {
                var mon = new Rect(0, 0, 1366, 768);
                // Bottom popped up (40 px)
                var botPop = WindowWorkAreaV2214.ApplyAutoHideTaskbarInset(mon, mon, 3, new Rect(0, 728, 1366, 40), true);
                // Bottom hidden (2 px strip)
                var botHid = WindowWorkAreaV2214.ApplyAutoHideTaskbarInset(mon, mon, 3, new Rect(0, 766, 1366, 40), true);
                // Top popped up (40 px)
                var topPop = WindowWorkAreaV2214.ApplyAutoHideTaskbarInset(mon, mon, 1, new Rect(0, 0, 1366, 40), true);
                // Left popped up (62 px)
                var leftPop = WindowWorkAreaV2214.ApplyAutoHideTaskbarInset(mon, mon, 0, new Rect(0, 0, 62, 768), true);
                // Right popped up (62 px)
                var rightPop = WindowWorkAreaV2214.ApplyAutoHideTaskbarInset(mon, mon, 2, new Rect(1304, 0, 62, 768), true);

                bool mathOk = botPop.Bottom == 728 && botPop.Height == 728
                    && botHid.Bottom == 768 && botHid.Height == 768
                    && topPop.Top == 40 && topPop.Height == 728
                    && leftPop.Left == 62 && leftPop.Width == 1304
                    && rightPop.Right == 1304 && rightPop.Width == 1304;

                UiPrefsV166.OverridePathForTest = prefTmp2;
                bool defOn = UiPrefsV166.AutoHideTaskbarRoomV2215;
                swin = new SettingsWindow();
                bool chkOk = swin.AutoHideTaskbarRoomCheckForTestV2215 != null && swin.AutoHideTaskbarRoomCheckForTestV2215.IsChecked == true;
                UiPrefsV166.AutoHideTaskbarRoomV2215 = false;
                bool savedOff = !UiPrefsV166.AutoHideTaskbarRoomV2215;
                UiPrefsV166.AutoHideTaskbarRoomV2215 = true;
                bool savedOn = UiPrefsV166.AutoHideTaskbarRoomV2215;

                check(n4, mathOk && defOn && chkOk && savedOff && savedOn,
                    "math=" + mathOk + " defOn=" + defOn + " chk=" + chkOk + " rt=" + (savedOff && savedOn));
            }
            catch (Exception ex) { check(n4, false, ex.ToString()); }
            finally
            {
                try { if (swin != null) swin.Close(); } catch { }
                UiPrefsV166.OverridePathForTest = prevPref2;
                try { if (File.Exists(prefTmp2)) File.Delete(prefTmp2); } catch { }
            }
        }
    }
}
