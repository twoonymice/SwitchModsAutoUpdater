// v2.1.5: lean self-test that the non-affiliation disclaimer is present at the bottom of the Credits dialog.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        // v2.1.8: white vector 3-card photo fan icon (Option A) is the first child of the album button content, followed by the
        // "Switch Album / Replays" label. Checks the left back card (-18 deg, 65% white), right back card (+16 deg, 75% white),
        // upright pure-white front photo card, and the retained 3 px left nudge.
        static bool AlbumCameraIconOkV215(MainWindow win)
        {
            var b = win.AlbumButtonForTestV211;
            if (b == null || b.Visibility != Visibility.Visible) return false;
            var sp = b.Content as StackPanel;
            if (sp == null || sp.Children.Count != 2 || sp.Orientation != Orientation.Horizontal) return false;
            var vb = sp.Children[0] as Viewbox;
            var tb = sp.Children[1] as TextBlock;
            if (vb == null || tb == null || tb.Text != "Switch Album / Replays") return false;
            if (!"AlbumPhotoFanIconV218".Equals(vb.Tag) || vb.Visibility != Visibility.Visible) return false;
            if (Math.Abs(vb.Margin.Left + 3) > 0.01) return false;
            var canvas = vb.Child as Canvas;
            if (canvas == null || canvas.Children.Count != 3) return false;
            var left = canvas.Children[0] as System.Windows.Shapes.Path;
            var right = canvas.Children[1] as System.Windows.Shapes.Path;
            var front = canvas.Children[2] as System.Windows.Shapes.Path;
            if (left == null || right == null || front == null) return false;
            if (!"AlbumPhotoFanLeftV218".Equals(left.Tag) || !"AlbumPhotoFanRightV218".Equals(right.Tag) || !"AlbumPhotoFanFrontV218".Equals(front.Tag)) return false;
            foreach (var p in new[] { left, right, front })
            {
                var fill = p.Fill as SolidColorBrush;
                if (p.Data == null || fill == null || fill.Color != Colors.White) return false;
            }
            var lr = left.RenderTransform as RotateTransform;
            var rr = right.RenderTransform as RotateTransform;
            if (lr == null || Math.Abs(lr.Angle + 18) > 0.01 || rr == null || Math.Abs(rr.Angle - 16) > 0.01) return false;
            if (Math.Abs(left.Opacity - 0.65) > 0.01 || Math.Abs(right.Opacity - 0.75) > 0.01 || Math.Abs(front.Opacity - 1.0) > 0.01) return false;
            // v2.1.9: wide 20x16 canvas in a 19x15 Viewbox, and the front photo card fills most of that height.
            if (Math.Abs(canvas.Width - 20) > 0.01 || Math.Abs(canvas.Height - 16) > 0.01) return false;
            if (Math.Abs(vb.Width - 19) > 0.01 || Math.Abs(vb.Height - 15) > 0.01) return false;
            if (front.Data.Bounds.Height < 11.5 || front.Data.Bounds.Width < 10.5) return false;
            return front.RenderTransform == null || front.RenderTransform.Value.IsIdentity;
        }

        static void RunDisclaimerTestsV215(Action<string, bool, string> check)
        {
            MainWindow win = null;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_disc_v215_" + Guid.NewGuid().ToString("N"));
            try
            {
                win = new MainWindow(true);
                win.Show();
                win.UpdateLayout();
                int okCount = 0;
                bool camOk = true;
                string notes = "";
                for (int mode = 0; mode < 2; mode++)
                {
                    if (mode == 1)
                    {
                        string sd = Path.Combine(tmp, "sdmc");
                        string mods = Path.Combine(sd, "ultimate", "mods");
                        Directory.CreateDirectory(mods);
                        win.EnterEmulatorModeV200(new EmulatorTargetV200 { Name = "Eden", Family = "yuzu", SdRoot = sd, ModsRoot = mods, DataRoot = tmp });
                    }
                    else if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                    win.UpdateLayout();
                    var dlg = win.OpenCreditsDialogV1436();
                    dlg.UpdateLayout();
                    var tb = dlg.DisclaimerForTestV215;
                    var content = dlg.ScrollForTest != null ? dlg.ScrollForTest.Content as Panel : null;
                    bool last = false;
                    if (content != null && content.Children.Count > 0 && tb != null)
                    {
                        var lb = content.Children[content.Children.Count - 1] as Border;
                        last = lb != null && ReferenceEquals(lb.Child, tb);
                    }
                    var fg = tb != null ? tb.Foreground as SolidColorBrush : null;
                    bool muted = fg != null && fg.Color.R < 0xA3 && fg.Color.G < 0xAB && tb.FontSize <= 11.5;
                    bool textOk = tb != null && tb.Text == CreditsDialogV1436.DisclaimerTextV215
                        && tb.Text.Contains("not affiliated with, endorsed by, or sponsored by Nintendo, Bandai Namco, Sora Ltd.")
                        && tb.Text.Contains("distributes no copyrighted game files, console keys, or Nintendo firmware");
                    bool visible = tb != null && tb.Visibility == Visibility.Visible && dlg.IsVisible;
                    if (textOk && last && muted && visible) okCount++;
                    notes += " [" + (mode == 1 ? "emu" : "hw") + " emuOn=" + EmulatorModeV200.On + " text=" + textOk + " bottom=" + last + " muted=" + muted + " visible=" + visible + "]";
                    dlg.Close();
                    win.UpdateLayout();
                    for (int pg = 0; pg < 2; pg++)
                    {
                        win.SwitchPageForTest(pg == 1);
                        win.SyncAlbumButtonV211();
                        win.UpdateLayout();
                        bool cam = AlbumCameraIconOkV215(win);
                        if (!cam) camOk = false;
                        notes += " cam-" + (mode == 1 ? "emu" : "hw") + (pg == 1 ? "-smash" : "-switch") + "=" + cam;
                    }
                    win.SwitchPageForTest(false);
                }
                if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                notes += " photoFanOk=" + camOk;
                // v2.1.8: tiny assertion - the fanned-photo icon is on the Switch Album / Replays button in both Hardware and Emulator Mode.
                bool fanHw = false, fanEmu = false;
                win.EnterHardwareModeV200(); win.UpdateLayout();
                fanHw = AlbumCameraIconOkV215(win) && ReferenceEquals(win.AlbumCameraIconForTestV215, ((StackPanel)win.AlbumButtonForTestV211.Content).Children[0]);
                string sd218 = Path.Combine(tmp, "sdmc218");
                string mods218 = Path.Combine(sd218, "ultimate", "mods");
                Directory.CreateDirectory(mods218);
                win.EnterEmulatorModeV200(new EmulatorTargetV200 { Name = "Eden", Family = "yuzu", SdRoot = sd218, ModsRoot = mods218, DataRoot = tmp });
                win.UpdateLayout();
                fanEmu = EmulatorModeV200.On && AlbumCameraIconOkV215(win);
                win.EnterHardwareModeV200(); win.UpdateLayout();
                check("v2.1.8 icon: Switch Album / Replays shows the white 3-card photo fan icon (Hardware + Emulator)",
                    fanHw && fanEmu, "hw=" + fanHw + " emu=" + fanEmu);
                check("v2.1.5 disclaimer: non-affiliation disclaimer shown softly at the bottom of the Credits dialog (Hardware/Emulator)",
                    okCount == 2 && camOk, "ok=" + okCount + notes);
            }
            catch (Exception ex) { check("v2.1.5 disclaimer", false, ex.ToString()); }
            finally
            {
                if (win != null)
                {
                    try { if (win.CreditsDialogForTestV1436 != null) win.CreditsDialogForTestV1436.Close(); } catch { }
                    try { win.Close(); } catch { }
                }
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
