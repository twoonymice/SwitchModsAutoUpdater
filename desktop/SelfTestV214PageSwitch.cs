// v2.1.4: lean self-test for the white "Switch to Smash Mods" page-switcher button.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static string PageSwitchColorsV214(MainWindow win, out bool whiteBlack, out bool reverseUntouched)
        {
            var b = win.PageSwitchButtonForTestV214;
            whiteBlack = false; reverseUntouched = false;
            if (b == null) return "no button";
            var bg = b.Background as SolidColorBrush;
            var sp = b.Content as StackPanel;
            string label = "", labelFg = "", iconFill = "", arrowFill = "";
            if (sp != null)
                foreach (var ch in sp.Children)
                {
                    var tb = ch as TextBlock;
                    if (tb != null) { label = tb.Text; var f = tb.Foreground as SolidColorBrush; labelFg = f != null ? f.Color.ToString() : tb.Foreground.ToString(); continue; }
                    var ar = ch as Path;
                    if (ar != null) { var f = ar.Fill as SolidColorBrush; arrowFill = f != null ? f.Color.ToString() : ""; continue; }
                    var vb = ch as Viewbox;
                    if (vb != null) { var ip = vb.Child as Path; var f = ip != null ? ip.Fill as SolidColorBrush : null; if (f != null) iconFill = f.Color.ToString(); }
                }
            string bgs = bg != null ? bg.Color.ToString() : Convert.ToString(b.Background);
            if (label == "Switch to Smash Mods")
                whiteBlack = bgs == "#FFFFFFFF" && labelFg == "#FF111111" && arrowFill == "#FF111111" && iconFill == "#FF111111" && b.BorderThickness.Left == 1;
            else
                reverseUntouched = bgs != "#FFFFFFFF" && labelFg != "#FF111111" && b.BorderThickness.Left == 0;
            return label + " bg=" + bgs + " text=" + labelFg + " icon=" + iconFill + " arrow=" + arrowFill + " border=" + b.BorderThickness.Left;
        }

        static void RunPageSwitchStyleTestsV214(Action<string, bool, string> check)
        {
            MainWindow win = null;
            bool wasEmu = EmulatorModeV200.On;
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sua_ps_v214_" + Guid.NewGuid().ToString("N"));
            try
            {
                win = new MainWindow(true);
                win.Show();
                win.UpdateLayout();
                int okCount = 0;
                string notes = "";
                for (int mode = 0; mode < 2; mode++)
                {
                    if (mode == 1)
                    {
                        string sd = System.IO.Path.Combine(tmp, "sdmc");
                        string mods = System.IO.Path.Combine(sd, "ultimate", "mods");
                        System.IO.Directory.CreateDirectory(mods);
                        win.EnterEmulatorModeV200(new EmulatorTargetV200 { Name = "Eden", Family = "yuzu", SdRoot = sd, ModsRoot = mods, DataRoot = tmp });
                    }
                    else if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                    win.SwitchPageForTest(false);
                    win.UpdateLayout();
                    bool wb, ru;
                    string d1 = PageSwitchColorsV214(win, out wb, out ru);
                    win.SwitchPageForTest(true);
                    win.UpdateLayout();
                    bool wb2, ru2;
                    string d2 = PageSwitchColorsV214(win, out wb2, out ru2);
                    win.SwitchPageForTest(false);
                    win.UpdateLayout();
                    bool wb3, ru3;
                    string d3 = PageSwitchColorsV214(win, out wb3, out ru3);
                    if (wb && ru2 && wb3) okCount++;
                    notes += " [" + (mode == 1 ? "emu" : "hw") + " switch: " + d1 + " | smash: " + d2 + " | back: " + d3 + "]";
                }
                if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                check("v2.1.4 page switcher: Switch to Smash Mods is white with black text, Smash Ball and arrow; reverse button unchanged (Hardware/Emulator)",
                    okCount == 2, "ok=" + okCount + notes);
            }
            catch (Exception ex) { check("v2.1.4 page switcher style", false, ex.ToString()); }
            finally
            {
                if (win != null)
                {
                    try { if (!wasEmu && EmulatorModeV200.On) win.EnterHardwareModeV200(); } catch { }
                    try { win.Close(); } catch { }
                }
                try { if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
