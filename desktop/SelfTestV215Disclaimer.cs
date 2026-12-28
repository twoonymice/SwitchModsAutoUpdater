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
        // v2.1.5: white vector camera icon is the first child of the album button content, followed by the "Switch Album / Replays" label.
        static bool AlbumCameraIconOkV215(MainWindow win)
        {
            var b = win.AlbumButtonForTestV211;
            if (b == null || b.Visibility != Visibility.Visible) return false;
            var sp = b.Content as StackPanel;
            if (sp == null || sp.Children.Count != 2 || sp.Orientation != Orientation.Horizontal) return false;
            var vb = sp.Children[0] as Viewbox;
            var tb = sp.Children[1] as TextBlock;
            if (vb == null || tb == null || tb.Text != "Switch Album / Replays") return false;
            var path = vb.Child as System.Windows.Shapes.Path;
            var fill = path != null ? path.Fill as SolidColorBrush : null;
            return path != null && path.Data != null && fill != null && fill.Color == Colors.White && vb.Visibility == Visibility.Visible;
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
                notes += " cameraOk=" + camOk;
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
