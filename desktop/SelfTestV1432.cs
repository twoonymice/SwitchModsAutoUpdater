// v1.4.32 self-test suite: embedded MoonySB Discord avatar GIF, "Discord: MoonySB" badge directly under Support Me on both
// pages, static frame 0 at rest, hover animation with real frame delays, reset on mouse leave, Support Me -> moonytwice.
// Hidden off-screen windows (Opacity = 0, Left = -32000, ShowInTaskbar = false).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    public static class SelfTestV1432
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(10); } }

        static bool IsHiddenOffscreen(Window w) { return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar; }

        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }

        static Rect BoundsIn(FrameworkElement e, Visual root)
        {
            if (e == null) return Rect.Empty;
            return e.TransformToAncestor(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        }

        static void Hover(UIElement el, bool enter)
        {
            el.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = enter ? UIElement.MouseEnterEvent : UIElement.MouseLeaveEvent });
        }

        static byte[] Pixels(BitmapSource b)
        {
            if (b == null) return null;
            var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            var px = new byte[c.PixelWidth * c.PixelHeight * 4];
            c.CopyPixels(px, c.PixelWidth * 4, 0);
            return px;
        }

        class PageCheck { public bool ok; public string detail; }

        static PageCheck CheckPage(MainWindow win, bool smash)
        {
            var pc = new PageCheck();
            win.SwitchPageForTest(smash);
            for (int i = 0; i < 6; i++) PumpMs(win, 40);
            var support = win.SupportMeButtonForTestV1428;
            var badge = win.DiscordBadgeForTestV1432;
            var label = win.DiscordLabelForTestV1432;
            var img = win.DiscordAvatarImageForTestV1432;
            Rect sb = BoundsIn(support, win), bb = BoundsIn(badge, win), ib = BoundsIn(img, win), lb = BoundsIn(label, win);
            bool visible = support != null && badge != null && support.IsVisible && badge.IsVisible && img != null && img.IsVisible && label != null && label.IsVisible;
            // v1.4.33: the GitHub: MoonyTwice badge now sits between Support Me and the Discord badge, so Discord is directly under the GitHub badge.
            var ghV1433 = win.GitHubBadgeForTestV1433;
            Rect gbV1433 = BoundsIn(ghV1433, win);
            bool under = !sb.IsEmpty && !bb.IsEmpty && !gbV1433.IsEmpty && gbV1433.Top >= sb.Bottom - 0.5 && bb.Top >= gbV1433.Bottom - 0.5 && bb.Top - gbV1433.Bottom <= 10;
            bool rightAligned = Math.Abs(bb.Right - sb.Right) <= 1.0 || (bb.Right <= sb.Right + 0.5 && sb.Right - bb.Right <= 1.0);
            bool overlapX = bb.Right > sb.Left && bb.Left < sb.Right;
            string text = label != null ? label.Text : null;
            bool textOk = text == "Discord: MoonySB";
            bool beside = ib.Right <= lb.Left + 0.5 && Math.Abs((ib.Top + ib.Bottom) / 2 - (lb.Top + lb.Bottom) / 2) <= 3;
            bool circular = img != null && img.Clip is EllipseGeometry && Math.Abs(img.ActualWidth - img.ActualHeight) < 0.5 && img.ActualWidth >= 20;
            bool inWindow = bb.Right <= win.ActualWidth + 0.5 && bb.Left >= 0 && bb.Bottom <= win.ActualHeight + 0.5;
            // v1.4.36: Support Me now sits in the top row (Credits | Support Me) inside the same header column as the Discord badge.
            bool sameParent = support != null && badge != null && VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(support)) == VisualTreeHelper.GetParent(badge);
            pc.ok = visible && under && rightAligned && overlapX && textOk && beside && circular && inWindow && sameParent;
            pc.detail = string.Format("{0}: visible={1} under={2}(gap={3:0.#}) rightAligned={4} text='{5}' avatarLeftOfLabel={6} circular={7} inWindow={8} sameParent={9} support=[{10:0.#},{11:0.#}-{12:0.#},{13:0.#}] badge=[{14:0.#},{15:0.#}-{16:0.#},{17:0.#}] winW={18:0.#}",
                smash ? "smash" : "switch", visible, under, bb.Top - sb.Bottom, rightAligned, text, beside, circular, inWindow, sameParent,
                sb.Left, sb.Top, sb.Right, sb.Bottom, bb.Left, bb.Top, bb.Right, bb.Bottom, win.ActualWidth);
            return pc;
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string tmpRoot = Path.Combine(workDir, "tmp_v1432_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            int passed = 0, failed = 0;
            var log = new StringBuilder();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail;
                log.AppendLine(line);
                Console.WriteLine(line);
            };

            string prevBase = Program.BaseDir;
            string prevBk = BackupManager.RootOverride;
            bool prevThumb = GbThumbnails.DisableLoading;
            MainWindow win = null;
            try
            {
                Program.BaseDir = tmpRoot;
                BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
                GbThumbnails.DisableLoading = true;

                check("1. App version is 1.4.32 (1.4.32.0)",
                    RemoteSources.AppVersion == "1.5.11" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.11.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                // 2. embedded resource
                byte[] res = MainWindow.ReadDiscordAvatarResourceV1432();
                int[] delays;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                BitmapSource[] frames = MainWindow.DecodeDiscordAvatarV1432(out delays);
                sw.Stop();
                int distinct = 0;
                if (frames != null && frames.Length > 1)
                {
                    var f0 = Pixels(frames[0]);
                    for (int i = 1; i < frames.Length; i++) if (!Pixels(frames[i]).SequenceEqual(f0)) distinct++;
                }
                bool frozen = frames != null && frames.All(f => f.IsFrozen);
                bool gifMagic = res != null && res.Length > 6 && res[0] == 'G' && res[1] == 'I' && res[2] == 'F';
                check("2. Embedded moonysb_avatar.gif resource loads offline and decodes more than 1 animated frame (frozen BitmapSources)",
                    gifMagic && frames != null && frames.Length > 1 && distinct > 0 && frozen,
                    "bytes=" + (res == null ? -1 : res.Length) + " gif=" + gifMagic + " frames=" + (frames == null ? -1 : frames.Length) + " framesDifferingFromFrame0=" + distinct + " frozen=" + frozen + " size=" + (frames != null && frames.Length > 0 ? frames[0].PixelWidth + "x" + frames[0].PixelHeight : "-") + " decodeMs=" + sw.ElapsedMilliseconds);
                bool delaysOk = delays != null && delays.Length == (frames == null ? -1 : frames.Length) && delays.All(d => d == 30);
                check("3. Real GIF frame delays are preserved (30 ms per frame, 104 frames)",
                    delaysOk && frames != null && frames.Length == 104,
                    "delays=" + (delays == null ? "null" : string.Join(",", delays.Distinct().Select(d => d.ToString()).ToArray())) + " count=" + (delays == null ? -1 : delays.Length));

                win = new MainWindow(true);
                Hide(win);
                win.Show();
                Hide(win);
                win.Width = 1366; win.Height = 760;
                for (int i = 0; i < 15; i++) PumpMs(win, 40);
                var waitEnd = DateTime.Now.AddSeconds(8);
                while (win.DiscordStaticFrameForTestV1432 == null && DateTime.Now < waitEnd) PumpMs(win, 30);

                // 4/5. placement on both pages
                var p1 = CheckPage(win, true);
                check("4. Smash Mods page: Discord badge sits under the Support Me button (directly under the v1.4.33 GitHub badge) with exact text 'Discord: MoonySB' and a circular avatar left of the label", p1.ok, p1.detail);
                var p2 = CheckPage(win, false);
                check("5. Switch Mods page: Discord badge sits under the Support Me button (directly under the v1.4.33 GitHub badge) with exact text 'Discord: MoonySB' and a circular avatar left of the label", p2.ok, p2.detail);

                // 6. at rest
                var img = win.DiscordAvatarImageForTestV1432;
                bool bgThread = win.DiscordDecodeThreadIdForTestV1432 != 0 && win.DiscordDecodeThreadIdForTestV1432 != Thread.CurrentThread.ManagedThreadId;
                bool staticMatchesFrame0 = frames != null && frames.Length > 0 && win.DiscordStaticFrameForTestV1432 != null && Pixels(win.DiscordStaticFrameForTestV1432).SequenceEqual(Pixels(frames[0]));
                check("6. At rest: animation stopped, static frame 0 shown, static frame decoded on a background thread (animation frames decoded lazily on first hover)",
                    !win.DiscordAnimatingForTestV1432 && win.DiscordFrameIndexForTestV1432 == 0 && win.DiscordShowingStaticFrameForTestV1432 && staticMatchesFrame0 && bgThread,
                    "animating=" + win.DiscordAnimatingForTestV1432 + " index=" + win.DiscordFrameIndexForTestV1432 + " staticFrame0=" + win.DiscordShowingStaticFrameForTestV1432 + " staticMatchesFrame0=" + staticMatchesFrame0 + " animFramesLoadedBeforeHover=" + win.DiscordFrameCountForTestV1432 + " decodeThread=" + win.DiscordDecodeThreadIdForTestV1432 + " uiThread=" + Thread.CurrentThread.ManagedThreadId);

                // 7. hover
                var badge = win.DiscordBadgeForTestV1432;
                Hover(badge, true);
                var decEnd = DateTime.Now.AddSeconds(8);
                while (!win.DiscordAnimatingForTestV1432 && DateTime.Now < decEnd) PumpMs(win, 15);
                bool started = win.DiscordAnimatingForTestV1432;
                bool lazyLoaded = win.DiscordFrameCountForTestV1432 > 1;
                var seen = new HashSet<int>();
                var srcSeen = new HashSet<BitmapSource>();
                var end = DateTime.Now.AddMilliseconds(700);
                while (DateTime.Now < end) { PumpMs(win, 15); seen.Add(win.DiscordFrameIndexForTestV1432); if (img.Source is BitmapSource) srcSeen.Add((BitmapSource)img.Source); }
                bool advanced = seen.Count >= 3 && win.DiscordFrameIndexForTestV1432 > 0;
                bool framesAreDecoded = srcSeen.All(s => win.DiscordFramesForTestV1432.Contains(s));
                check("7. Simulated MouseEnter: animation starts and advances through frames",
                    started && advanced && framesAreDecoded && lazyLoaded && win.DiscordAnimatingForTestV1432,
                    "started=" + started + " animFramesLoadedAfterHover=" + win.DiscordFrameCountForTestV1432 + " distinctIndexes=" + seen.Count + " index=" + win.DiscordFrameIndexForTestV1432 + " distinctSources=" + srcSeen.Count + " sourcesFromDecodedFrames=" + framesAreDecoded);

                // 8. leave
                Hover(badge, false);
                PumpMs(win, 150);
                check("8. Simulated MouseLeave: animation stops and returns to static frame 0",
                    !win.DiscordAnimatingForTestV1432 && win.DiscordFrameIndexForTestV1432 == 0 && win.DiscordShowingStaticFrameForTestV1432,
                    "animating=" + win.DiscordAnimatingForTestV1432 + " index=" + win.DiscordFrameIndexForTestV1432 + " staticFrame0=" + win.DiscordShowingStaticFrameForTestV1432);

                // 9. re-hover / leave again on the Smash page
                win.SwitchPageForTest(true); PumpMs(win, 80);
                Hover(badge, true); PumpMs(win, 250);
                bool again = win.DiscordAnimatingForTestV1432 && win.DiscordFrameIndexForTestV1432 > 0;
                Hover(badge, false); PumpMs(win, 80);
                bool reset = !win.DiscordAnimatingForTestV1432 && win.DiscordFrameIndexForTestV1432 == 0 && win.DiscordShowingStaticFrameForTestV1432;
                check("9. Hover animation also works on the Smash Mods page and resets to frame 0 on leave", again && reset,
                    "animatedOnRehover=" + again + " resetAfterLeave=" + reset);

                // 10. click copies handle
                string clipBefore = null; try { if (Clipboard.ContainsText()) clipBefore = Clipboard.GetText(); } catch { }
                bool copied = win.CopyDiscordHandleV1432();
                string clip = null; try { clip = Clipboard.GetText(); } catch { }
                PumpMs(win, 50);
                check("10. Clicking the badge copies 'MoonySB' to the clipboard", copied && clip == "MoonySB", "copied=" + copied + " clipboard='" + clip + "'");
                try { if (clipBefore != null) Clipboard.SetDataObject(clipBefore, true); } catch { }

                // 11. layout at 1366 and minimum width: header contents stay inside the window
                var layout = new List<string>(); bool layoutOk = true;
                foreach (double wdt in new[] { 1366.0, 1040.0 })
                {
                    win.Width = wdt;
                    foreach (bool smash in new[] { true, false })
                    {
                        win.SwitchPageForTest(smash); PumpMs(win, 120);
                        var sp = win.SupportMeButtonForTestV1428;
                        Rect s = BoundsIn(sp, win), b = BoundsIn(badge, win);
                        var content = win.Content as FrameworkElement;
                        bool inside = s.Right <= win.ActualWidth - 5 && b.Right <= win.ActualWidth - 5 && b.Left > win.ActualWidth / 2;
                        if (!inside) layoutOk = false;
                        layout.Add(string.Format("w={0:0} {1}: supportRight={2:0.#} badgeLeft={3:0.#} badgeRight={4:0.#} inside={5}", win.ActualWidth, smash ? "smash" : "switch", s.Right, b.Left, b.Right, inside));
                    }
                }
                check("11. Header stays compact at 1366px and at minimum width (Support Me + Discord badge fully inside the window, right side)", layoutOk, string.Join(" | ", layout.ToArray()));

                // 12. Support Me URL + hidden windows
                bool hidden = true;
                if (Application.Current != null) foreach (Window w in Application.Current.Windows) if (!IsHiddenOffscreen(w)) hidden = false;
                check("12. Support Me (Ko-fi) button still links to https://ko-fi.com/moonytwice, and all self-test windows are hidden off-screen",
                    MainWindow.SupportMeUrlV1428 == "https://ko-fi.com/moonytwice" && hidden && IsHiddenOffscreen(win),
                    "url=" + MainWindow.SupportMeUrlV1428 + " hidden=" + hidden + " winLeft=" + win.Left + " opacity=" + win.Opacity + " taskbar=" + win.ShowInTaskbar);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
                GbThumbnails.DisableLoading = prevThumb;
                try { File.WriteAllText(Path.Combine(workDir, "selftest_v1432.log"), log.ToString(), new UTF8Encoding(false)); } catch { }
            }
            Console.WriteLine("SelfTestV1432: " + passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
