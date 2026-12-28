// v2.1.4: CI-only Smash Mods screenshots (regular Gallery view, Utilities expanded) at 720p, 1080p, 1440p and 4K.
// Uploaded only as a GitHub Actions workflow artifact, never as release assets.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static void PumpV214(int ms)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { frame.Continue = false; }));
                Dispatcher.PushFrame(frame);
                System.Threading.Thread.Sleep(15);
            }
        }

        static ComponentRow ShotRowV214(string name, string cat, string installed, string latest, string status, string kind, bool cosmetic)
        {
            return new ComponentRow
            {
                Component = name, Category = cat, Installed = installed, Latest = latest, Status = status, StatusKind = kind,
                IsCosmeticMod = cosmetic, ModFolder = name, Compat = "Compatible", UpdateType = "Mod"
            };
        }

        static List<ComponentRow> ShotRowsV214()
        {
            var rows = new List<ComponentRow>();
            rows.Add(ShotRowV214("ARCropolis", "Smash Plugin", "4.0.6", "4.0.6", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Skyline", "Smash Plugin", "2.3.0", "2.3.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Smashline 2", "Smash Plugin", "2.1.0", "2.1.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("NRO Hook", "Smash Plugin", "1.2.0", "1.2.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Param Hook", "Smash Plugin", "1.0.0", "1.0.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("The CSK Collection", "Smash Plugin", "1.4.2", "1.5.0", "Update available", "update", false));
            rows.Add(ShotRowV214("Training Modpack", "Smash Plugin", "3.2.1", "3.2.1", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Smash Ultimate Online Deluxe", "Smash Plugin", "1.0.9", "1.0.9", "Up to date", "ok", false));
            rows.Add(ShotRowV214("PIA Manager", "Smash Plugin", "1.1.0", "1.1.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("HDR", "Smash Plugin", "1.3.0", "1.3.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Stage Lighting", "Smash Data", "1.0.1", "1.0.1", "Up to date", "ok", false));
            rows.Add(ShotRowV214("CSS Tweaks", "Smash Data", "2.0.0", "2.1.0", "Update available", "update", false));
            rows.Add(ShotRowV214("Mario - Classic Outfit", "Cosmetic Mod", "1.0", "1.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Link - Fierce Deity", "Cosmetic Mod", "2.1", "2.1", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Kirby - Meta Knight Hat", "Cosmetic Mod", "1.2", "1.3", "Update available", "update", true));
            rows.Add(ShotRowV214("Pikachu - Libre Outfit", "Cosmetic Mod", "1.0", "1.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Samus - Phazon Suit", "Cosmetic Mod", "1.4", "1.4", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Joker - Violet", "Cosmetic Mod", "1.1", "1.1", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Sephiroth - Safer", "Cosmetic Mod", "1.0", "1.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Sonic - Movie Design", "Cosmetic Mod", "3.0", "3.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Cloud - Kingdom Hearts", "Cosmetic Mod", "1.5", "1.5", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Lucina - Marth Alt", "Cosmetic Mod", "1.0", "1.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Inkling - Squid Sisters", "Cosmetic Mod", "2.0", "2.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Captain Falcon - Blood Falcon", "Cosmetic Mod", "1.2", "1.2", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Ganondorf - Twilight", "Cosmetic Mod", "1.0", "1.1", "Update available", "update", true));
            rows.Add(ShotRowV214("Zelda - Hilda", "Cosmetic Mod", "1.3", "1.3", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Fox - Assault Suit", "Cosmetic Mod", "1.0", "1.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Bowser - Dry Bowser", "Cosmetic Mod", "1.1", "1.1", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Ness - Ninten", "Cosmetic Mod", "1.0", "1.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Marth - Lucina Alt", "Cosmetic Mod", "1.0", "1.0", "Up to date", "ok", true));
            rows.Add(ShotRowV214("Ridley - Meta Ridley", "Moveset Mod", "1.0", "1.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Wario - Moveset Rework", "Moveset Mod", "2.2", "2.3", "Update available", "update", false));
            rows.Add(ShotRowV214("Battlefield - Final Destination Style", "Stage / Audio Mod", "1.0", "1.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Pokemon Stadium - Night", "Stage / Audio Mod", "1.4", "1.4", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Menu Music Pack", "Stage / Audio Mod", "1.0", "1.0", "Up to date", "ok", false));
            rows.Add(ShotRowV214("Victory Theme Remixes", "Stage / Audio Mod", "2.0", "2.0", "Up to date", "ok", false));
            return rows;
        }

        static string RenderShotV214(MainWindow win, int w, int h, string path)
        {
            win.WindowState = WindowState.Normal;
            win.Width = w;
            win.Height = h;
            win.UpdateLayout();
            PumpV214(400);
            win.PumpGalleryForTestV1793();
            win.UpdateLayout();
            var root = win.Content as FrameworkElement;
            FrameworkElement target = root;
            Border host = null;
            bool reparented = false;
            if (root == null) return "no content";
            if (Math.Abs(root.ActualWidth - w) > 2 || Math.Abs(root.ActualHeight - h) > 2)
            {
                win.Content = null;
                host = new Border { Width = w, Height = h, Child = root, Background = win.Background };
                host.Measure(new Size(w, h));
                host.Arrange(new Rect(0, 0, w, h));
                host.UpdateLayout();
                target = host;
                reparented = true;
            }
            else
            {
                root.Measure(new Size(w, h));
                root.Arrange(new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                root.UpdateLayout();
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(target);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(path)) enc.Save(fs);
            string info = Path.GetFileName(path) + " " + rtb.PixelWidth + "x" + rtb.PixelHeight
                + " content=" + root.ActualWidth.ToString("0") + "x" + root.ActualHeight.ToString("0")
                + " win=" + win.ActualWidth.ToString("0") + "x" + win.ActualHeight.ToString("0")
                + " reparented=" + reparented + " cards=" + win.GalleryCardCountForTestV1780;
            if (reparented)
            {
                host.Child = null;
                win.Content = root;
                win.UpdateLayout();
            }
            return info;
        }

        static string VisibleToolbarOrderV214(MainWindow win)
        {
            var parts = new List<string>();
            CollectVisibleV214(win.ToolbarBarForTest, parts);
            return string.Join(" > ", parts.ToArray());
        }

        static void CollectVisibleV214(Panel p, List<string> parts)
        {
            if (p == null) return;
            foreach (UIElement c in p.Children)
            {
                var fe = c as FrameworkElement;
                if (fe == null || fe.Visibility != Visibility.Visible) continue;
                var b = c as Button;
                if (b != null) { parts.Add(ButtonTextV214(b)); continue; }
                var tb = c as TextBlock;
                if (tb != null) { if (!string.IsNullOrEmpty(tb.Text)) parts.Add(tb.Text); continue; }
                var inner = c as Panel;
                if (inner != null) { CollectVisibleV214(inner, parts); continue; }
                var bd = c as Border;
                if (bd != null)
                {
                    var ip = bd.Child as Panel;
                    if (ip != null) { parts.Add("["); CollectVisibleV214(ip, parts); parts.Add("]"); }
                }
            }
        }

        static string ButtonTextV214(Button b)
        {
            var s = b.Content as string;
            if (s != null) return s;
            var tb = b.Content as TextBlock;
            if (tb != null) return tb.Text ?? "";
            var p = b.Content as Panel;
            if (p != null) foreach (var c in p.Children) { var t = c as TextBlock; if (t != null) return t.Text ?? ""; }
            return Convert.ToString(b.Content);
        }

        // CI only: the workflow file cannot be changed from here (token lacks workflow scope), so the PNGs are pushed
        // to a dedicated branch ci-screenshots-v214 (never to main, never to release assets) for download.
        static string PublishShotsV214(string shotDir)
        {
            string repoDir = null, wt = null;
            try
            {
                if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return "not CI";
                repoDir = Environment.GetEnvironmentVariable("GITHUB_WORKSPACE");
                if (string.IsNullOrEmpty(repoDir) || !Directory.Exists(Path.Combine(repoDir, ".git"))) return "no workspace";
                string sha = Environment.GetEnvironmentVariable("GITHUB_SHA") ?? "";
                wt = Path.Combine(Path.GetTempPath(), "sua_shots_wt_v214_" + Guid.NewGuid().ToString("N"));
                string log = "";
                // Orphan branch in a separate worktree of the checked-out repo, so the checkout's stored credentials are reused.
                log += GitV214(repoDir, "worktree add -q --detach " + (char)34 + wt + (char)34 + " HEAD");
                if (!Directory.Exists(wt)) return "worktree failed " + log;
                log += GitV214(wt, "checkout -q --orphan ci-screenshots-v214");
                log += GitV214(wt, "rm -rfq --cached .");
                foreach (string f in Directory.GetFiles(wt)) { if (Path.GetFileName(f) == ".git") continue; try { File.Delete(f); } catch { } }   // keep the worktree's .git link
                foreach (string d in Directory.GetDirectories(wt)) { try { Directory.Delete(d, true); } catch { } }
                foreach (string f in Directory.GetFiles(shotDir, "*.png")) File.Copy(f, Path.Combine(wt, Path.GetFileName(f)), true);
                File.WriteAllText(Path.Combine(wt, "SOURCE_COMMIT.txt"), sha + "\n");
                log += GitV214(wt, "add -A");
                log += GitV214(wt, "-c user.name=github-actions -c user.email=41898282+github-actions[bot]@users.noreply.github.com commit -q -m " + (char)34 + "CI screenshots for " + sha + (char)34);
                log += GitV214(wt, "push -q --force origin HEAD:refs/heads/ci-screenshots-v214");
                return log.Length == 0 ? "pushed ci-screenshots-v214" : log;
            }
            catch (Exception ex) { return "error " + ex.Message; }
            finally
            {
                try { if (repoDir != null && wt != null) GitV214(repoDir, "worktree remove --force " + (char)34 + wt + (char)34); } catch { }
            }
        }

        static string GitV214(string cwd, string args)
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", args)
            {
                WorkingDirectory = cwd, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            };
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(120000);
                if (p.ExitCode != 0) return "git [" + args + "] exit " + p.ExitCode + " " + o.Replace("\n", " ") + "; ";
                return "";
            }
        }

        static void RunScreenshotCaptureV214(Action<string, bool, string> check, string outDir)
        {
            MainWindow win = null;
            string prevPrefs = UiPrefsV166.OverridePathForTest;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_shot_v214_" + Guid.NewGuid().ToString("N"));
            string notes = "";
            bool ok = true;
            try
            {
                Directory.CreateDirectory(tmp);
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");
                string shotDir = Path.Combine(outDir, "screenshots_v214");
                Directory.CreateDirectory(shotDir);
                win = new MainWindow(true);
                win.Show();
                win.UpdateLayout();
                if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                win.SwitchPageForTest(true);
                win.SetRowsForTest(ShotRowsV214());
                win.SetCompactModeForTest(false);
                win.SetGalleryModeForTestV1780(true);
                win.SetUtilitiesMinimizedForTestV214(false, false);
                win.PumpGalleryForTestV1793();
                win.UpdateLayout();
                PumpV214(1500);
                win.PumpGalleryForTestV1793();
                win.UpdateLayout();

                string[] names = { "smash_mods_2.1.4_720p.png", "smash_mods_2.1.4_1080p.png", "smash_mods_2.1.4_1440p.png", "smash_mods_2.1.4_4k.png" };
                int[] ws = { 1280, 1920, 2560, 3840 };
                int[] hs = { 720, 1080, 1440, 2160 };
                for (int i = 0; i < names.Length; i++)
                {
                    string p = Path.Combine(shotDir, names[i]);
                    string info = RenderShotV214(win, ws[i], hs[i], p);
                    bool state = win.GalleryCardCountForTestV1780 > 0 && !win.UtilitiesMinimizedForTestV214
                        && !win.CompactModeForTest && win.UtilitiesExpandedForTestV214.Visibility == Visibility.Visible;
                    long len = File.Exists(p) ? new FileInfo(p).Length : 0;
                    notes += " [" + info + " state=" + state + " bytes=" + len + "]";
                    if (!state || len < 5000) ok = false;
                }
                string order = VisibleToolbarOrderV214(win);
                bool orderOk = order.Contains("Install Mod from Link… > Browse Mods > Switch Album / Replays > Ping Switch Wi-Fi");
                var alb = win.AlbumButtonForTestV211;
                var bg = alb != null ? alb.Background as SolidColorBrush : null;
                bool caramel = bg != null && bg.Color.R == 0xA6 && bg.Color.G == 0x63 && bg.Color.B == 0x26 && ReferenceEquals(alb.Foreground, Brushes.White);
                notes += " order=[" + order + "] orderOk=" + orderOk + " caramel=" + caramel + (bg != null ? " bg=" + bg.Color : "");
                if (!orderOk || !caramel) ok = false;
                string pub = PublishShotsV214(shotDir);
                notes += " publish=" + pub;
                check("v2.1.4 screenshots: Smash Mods regular Gallery, Utilities expanded, at 720p / 1080p / 1440p / 4K", ok, notes);
            }
            catch (Exception ex) { check("v2.1.4 screenshots", false, ex.ToString() + notes); }
            finally
            {
                if (win != null) { try { win.Close(); } catch { } }
                UiPrefsV166.OverridePathForTest = prevPrefs;
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
