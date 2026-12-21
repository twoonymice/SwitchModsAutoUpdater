// v1.4.10: Self-tests (--test-v1410): GameBanana thumbnail -> full-resolution URL helper, reusable browser-style
// ImageLightbox (size ~90% of the app window, top-right ✕, click-backdrop close, Escape close, thumbnail shown first
// and kept if full-res fails), and click-to-expand wiring on GameBanana candidate thumbnails and the
// Install Mod from Link preview thumbnail. Strictly local: hooked downloads only (never contacts the Switch).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1410
    {
        static object F(object o, string n) { return o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o); }
        static void Pump(DispatcherObject d) { d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); d.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { })); }

        static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject d)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
            {
                yield return c;
                foreach (var x in LogicalDescendants(c)) yield return x;
            }
        }

        // Makes a small PNG in memory (solid color) to act as a downloaded image.
        static byte[] Png(int w, int h, Color c)
        {
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { px[i * 4] = c.B; px[i * 4 + 1] = c.G; px[i * 4 + 2] = c.R; px[i * 4 + 3] = 255; }
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        static void Click(UIElement el)
        {
            el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = el });
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            Program.BaseDir = Path.GetFullPath(workDir);
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            check("1. App version is 1.4.10", RemoteSources.AppVersion == "1.4.33" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.33.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2. Full-resolution URL helper
            try
            {
                string b = "https://images.gamebanana.com/img/ss/mods/";
                var cases = new Dictionary<string, string>
                {
                    { b + "100-90_63bdbf132cf3d.jpg", b + "63bdbf132cf3d.jpg" },
                    { b + "220-90_63bdbf132cf3d.jpg", b + "63bdbf132cf3d.jpg" },
                    { b + "530-90_63bdbf132cf3d.png", b + "63bdbf132cf3d.png" },
                    { b + "63bdbf132cf3d.jpg", b + "63bdbf132cf3d.jpg" },                       // already full
                    { "https://example.com/img/220-90_abc.jpg", "https://example.com/img/220-90_abc.jpg" },   // non-GameBanana untouched
                    { "https://notgamebanana.com.evil.io/220-90_abc.jpg", "https://notgamebanana.com.evil.io/220-90_abc.jpg" },
                    { "", "" },
                    { "not a url", "not a url" },
                    { "https://images.gamebanana.com/img/ss/mods/220-90_a.jpg?v=2", "https://images.gamebanana.com/img/ss/mods/a.jpg?v=2" },
                    { "https://gamebanana.com/220-90_x.jpg", "https://gamebanana.com/x.jpg" },
                };
                var bad = new List<string>();
                foreach (var kv in cases) { string got = ImageLightbox.FullResolutionUrl(kv.Key); if (got != kv.Value) bad.Add(kv.Key + " -> " + got); }
                bool nullSafe = ImageLightbox.FullResolutionUrl(null) == "";
                check("2. Full-resolution URL helper strips 100-90_/220-90_/530-90_, keeps full + non-GameBanana URLs, null/garbage safe", bad.Count == 0 && nullSafe, bad.Count == 0 ? "all " + cases.Count + " cases ok" : string.Join(" | ", bad.ToArray()));
            }
            catch (Exception ex) { check("2. URL helper", false, ex.ToString()); }

            MainWindow win = null;
            try
            {
                ImageLightbox.NonModalForTest = true;
                win = new MainWindow(true);
                win.Show(); Pump(win);
                byte[] thumbPng = Png(64, 40, Colors.SteelBlue);
                byte[] fullPng = Png(800, 450, Colors.Orange);
                var thumbBmp = GbThumbnails.Decode(thumbPng);

                // 3. Lightbox instantiation + sizing
                ImageLightbox.ClearCache();
                var requested = new List<string>();
                ImageLightbox.DownloadHook = u => { lock (requested) requested.Add(u); return fullPng; };
                string turl = "https://images.gamebanana.com/img/ss/mods/220-90_abc.jpg";
                var lb = new ImageLightboxDialog(win, "Right Back at Ya! Kirby", turl, thumbBmp);
                bool instantThumb = lb.ImageForTest.Source == thumbBmp;
                lb.Show(); Pump(lb);
                if (lb.LoadTask != null) lb.LoadTask.Wait(5000);
                Pump(lb);
                double wr = lb.ActualWidth / win.ActualWidth, hr = lb.ActualHeight / win.ActualHeight;
                bool sized = wr >= 0.85 && wr <= 0.95 && hr >= 0.85 && hr <= 0.95;
                double cxL = lb.Left + lb.ActualWidth / 2, cxW = win.Left + win.ActualWidth / 2;
                bool centered = Math.Abs(cxL - cxW) < 3 && lb.Owner == win;
                bool style = lb.WindowStyle == WindowStyle.None && lb.AllowsTransparency && lb.ImageForTest.Stretch == Stretch.Uniform && lb.CaptionForTest == "Right Back at Ya! Kirby";
                var bd = (lb.BackdropForTest.Background as SolidColorBrush);
                bool backdropCol = bd != null && bd.Color == Color.FromArgb(0xCC, 0x09, 0x0D, 0x16);
                check("3. ImageLightbox opens ~90% of the app window, centered over it, borderless translucent #CC090D16 backdrop, Uniform image, caption = mod name, thumbnail shown instantly",
                    sized && centered && style && backdropCol && instantThumb,
                    "w=" + lb.ActualWidth + "/" + win.ActualWidth + " h=" + lb.ActualHeight + "/" + win.ActualHeight + " centered=" + centered + " style=" + style + " backdrop=" + backdropCol + " instantThumb=" + instantThumb);

                // 4. Full-res upgrade
                var src = lb.ImageForTest.Source as BitmapSource;
                bool upgraded = lb.FullResLoaded && src != null && src.PixelWidth == 800 && requested.Count == 1 && requested[0] == "https://images.gamebanana.com/img/ss/mods/abc.jpg";
                check("4. Full-resolution image loaded asynchronously from the derived full URL and swapped in", upgraded,
                    "loaded=" + lb.FullResLoaded + " px=" + (src != null ? src.PixelWidth : -1) + " requested=" + string.Join(",", requested.ToArray()));

                // 5. ✕ button visible top-right
                var xb = lb.CloseButtonForTest;
                var xt = xb.Child as TextBlock;
                var xp = xb.TranslatePoint(new Point(0, 0), lb);
                bool xVisible = xb.IsVisible && xb.ActualWidth >= 30 && xt != null && xt.Text == "✕" && (xt.Foreground as SolidColorBrush).Color == Colors.White;
                bool xTopRight = xp.X > lb.ActualWidth * 0.8 && xp.Y < lb.ActualHeight * 0.2;
                check("5. Prominent white ✕ close button visible in the top-right corner, Hand cursor", xVisible && xTopRight && xb.Cursor == Cursors.Hand,
                    "visible=" + xVisible + " pos=" + xp + " size=" + lb.ActualWidth + "x" + lb.ActualHeight);

                // 6. Clicking the image itself does NOT close; ✕ closes
                lb.ClickImageForTest(); Pump(lb);
                bool imageClickKept = lb.IsVisible;
                lb.ClickCloseButtonForTest(); Pump(lb);
                check("6. Clicking the image keeps it open; top-right ✕ closes the lightbox", imageClickKept && !lb.IsVisible && lb.CloseReason == "x",
                    "imageClickKept=" + imageClickKept + " visible=" + lb.IsVisible + " reason=" + lb.CloseReason);

                // 7. Backdrop click closes
                var lb2 = new ImageLightboxDialog(win, "Backdrop", turl, thumbBmp);
                lb2.Show(); Pump(lb2);
                lb2.ClickBackdropForTest(); Pump(lb2);
                check("7. Clicking outside the image (dimmed backdrop) closes the lightbox", !lb2.IsVisible && lb2.CloseReason == "backdrop", "visible=" + lb2.IsVisible + " reason=" + lb2.CloseReason);

                // 8. Escape closes
                var lb3 = new ImageLightboxDialog(win, "Escape", turl, thumbBmp);
                lb3.Show(); Pump(lb3);
                lb3.PressEscapeForTest(); Pump(lb3);
                check("8. Pressing Escape closes the lightbox", !lb3.IsVisible && lb3.CloseReason == "escape", "visible=" + lb3.IsVisible + " reason=" + lb3.CloseReason);

                // 9. Full-res failure keeps thumbnail
                ImageLightbox.ClearCache();
                ImageLightbox.DownloadHook = u => { throw new WebExceptionLike(); };
                var lb4 = new ImageLightboxDialog(win, "Offline", turl, thumbBmp);
                lb4.Show();
                if (lb4.LoadTask != null) lb4.LoadTask.Wait(5000);
                Pump(lb4);
                bool kept = lb4.ImageForTest.Source == thumbBmp && !lb4.FullResLoaded && lb4.FullResFailed;
                lb4.Close();
                ImageLightbox.DownloadHook = u => null;
                var lb5 = new ImageLightboxDialog(win, "404", turl, thumbBmp);
                lb5.Show();
                if (lb5.LoadTask != null) lb5.LoadTask.Wait(5000);
                Pump(lb5);
                kept = kept && lb5.ImageForTest.Source == thumbBmp;
                lb5.Close();
                check("9. If the full-resolution image fails (offline / 404), the thumbnail stays shown (never a broken image)", kept, "kept=" + kept);
                ImageLightbox.DownloadHook = null;

                // 10. GameBanana candidate thumbnails wiring (candidates picker + Update Cosmetic Mod share GbCandidatesPanel)
                var cand = new GbSearchCandidate { ModId = "421687", Name = "Right Back at Ya! Kirby", ProfileUrl = "https://gamebanana.com/mods/421687", ThumbnailUrl = turl };
                GbThumbnails.DisableLoading = true;
                var panel = new GbCandidatesPanel(new ComponentRow { Component = "Thumb", IsCosmeticMod = true, LikelyCandidates = new List<GbSearchCandidate> { cand } }, l => { }, (c, p) => { });
                var box = GbThumbnails.MakeThumbnailBox(cand, panel) as Border;
                GbThumbnails.DisableLoading = false;
                bool wired = box != null && box.Cursor == Cursors.Hand && (box.ToolTip as string) == "Click to expand";
                ((Border)box).Child.SetValue(Image.SourceProperty, thumbBmp);
                ImageLightbox.LastOpened = null;
                Click(box); Pump(win);
                var opened = ImageLightbox.LastOpened;
                bool clickOpened = opened != null && opened.IsVisible && opened.ThumbUrl == turl && opened.FullUrl == "https://images.gamebanana.com/img/ss/mods/abc.jpg" && opened.CaptionForTest == cand.Name;
                if (opened != null) { opened.PressEscapeForTest(); Pump(opened); }
                bool escClosed = opened != null && !opened.IsVisible;
                check("10. GameBanana candidate thumbnail: Hand cursor, 'Click to expand' tooltip, click opens the lightbox for that mod (Escape closes)", wired && clickOpened && escClosed,
                    "wired=" + wired + " tooltip=" + (box != null ? box.ToolTip : null) + " opened=" + clickOpened + " escClosed=" + escClosed);

                // 11. Candidate rows inside the real panel are wired too
                var boxes = LogicalDescendants(panel).OfType<Border>().Where(x => (x.ToolTip as string) == "Click to expand").ToList();
                check("11. Candidate list rows (GameBanana Candidates / Update Cosmetic Mod 'Likely GameBanana matches') render click-to-expand thumbnails", boxes.Count >= 1 && boxes.All(x => x.Cursor == Cursors.Hand), "boxes=" + boxes.Count);

                // 12. Install Mod from Link preview thumbnail wiring
                var install = new InstallModFromLinkDialog(win, null, l => { });
                install.Show(); Pump(install);
                var thumb = F(install, "thumbImg") as Image;
                var wrap = thumb != null ? thumb.Parent as Border : null;
                bool iwired = wrap != null && wrap.Cursor == Cursors.Hand && (wrap.ToolTip as string) == "Click to expand";
                typeof(InstallModFromLinkDialog).GetField("currentThumbUrl", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(install, turl);
                thumb.Source = thumbBmp;
                ImageLightbox.LastOpened = null;
                if (wrap != null) Click(wrap);
                Pump(install);
                var opened2 = ImageLightbox.LastOpened;
                bool iopened = opened2 != null && opened2.IsVisible && opened2.ThumbUrl == turl;
                if (opened2 != null) { opened2.ClickCloseButtonForTest(); Pump(opened2); }
                bool xClosed = opened2 != null && !opened2.IsVisible;
                install.Close();
                check("12. Install Mod from Link preview thumbnail: Hand cursor, 'Click to expand' tooltip, click opens the lightbox (✕ closes)", iwired && iopened && xClosed,
                    "wired=" + iwired + " opened=" + iopened + " xClosed=" + xClosed);

                win.Close();
            }
            catch (Exception ex) { check("UI tests", false, ex.ToString()); try { if (win != null) win.Close(); } catch { } }
            ImageLightbox.NonModalForTest = false;
            ImageLightbox.DownloadHook = null;

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v1410_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            foreach (var l in log) Console.WriteLine(l);
            return failed == 0 ? 0 : 1;
        }

        class WebExceptionLike : Exception { }
    }
}
