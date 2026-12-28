// v2.1.5 (Eric): Row 1 of Utilities stayed noticeably taller than Row 2 after the 2.1.4 tightening.
// Causes: the ARCropolis group, Smash Tools and Emulator Tools containers hold buttons / a combo box with a fixed
// Height of 26 plus 2px vertical margins, and "Install from File/Folder..." kept its old 5px vertical padding and 1px border.
// WrapPanel stretches every button in a row to the tallest item, so all of Row 1 grew. This pass makes every Row 1 item
// size itself like the Row 2 buttons (vertical padding 3, no fixed height), with slim group containers, so Row 1 matches
// Row 2's compact height on Switch Mods and Smash Mods in Hardware Mode and Emulator Mode. Borders are unchanged between
// enabled and disabled states, so the 0px disabled-button layout shift from 2.1.4 is preserved.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const double UtilitiesButtonVPadV215 = 3;   // same vertical padding as MakeButton (Row 2)

        static void SlimPaddingV215(Control c)
        {
            if (c == null) return;
            c.Padding = new Thickness(c.Padding.Left, UtilitiesButtonVPadV215, c.Padding.Right, UtilitiesButtonVPadV215);
        }

        static void SlimGroupChildV215(FrameworkElement e)
        {
            if (e == null) return;
            e.Margin = new Thickness(e.Margin.Left, 0, e.Margin.Right, 0);
            var b = e as Button;
            if (b != null)
            {
                b.Height = double.NaN;   // size to content like the Row 2 buttons instead of a fixed 26
                // 2px vertical padding + the group's 1px outer border above and below = the Row 2 button height.
                b.Padding = new Thickness(b.Padding.Left, 2, b.Padding.Right, 2);
                return;
            }
            var cb = e as ComboBox;
            if (cb != null)
            {
                cb.Height = double.NaN;
                cb.MinHeight = 0;
                SlimPaddingV215(cb);
            }
        }

        void SlimGroupPanelV215(Border panel)
        {
            if (panel == null) return;
            panel.Padding = new Thickness(panel.Padding.Left, 0, panel.Padding.Right, 0);
            var row = panel.Child as Panel;
            if (row == null) return;
            foreach (UIElement c in row.Children) SlimGroupChildV215(c as FrameworkElement);
        }

        internal void CompactUtilitiesRow1V215()
        {
            foreach (Button b in new Button[] { installFromFileSmashBtnV1428, installFromFileSwitchBtnV1428 })
                SlimPaddingV215(b);
            // Row 1 buttons with a 1px border (Install from File/Folder, Browse Mods, Switch Album / Replays) use 2px vertical
            // padding so their outer height equals the borderless Row 2 buttons (3px padding).
            foreach (Button b in new Button[] { installFromFileSmashBtnV1428, installFromFileSwitchBtnV1428, popularSmashBtn, popularSwitchBtn, albumBtnV211 })
                if (b != null && b.BorderThickness.Top >= 1)
                    b.Padding = new Thickness(b.Padding.Left, 2, b.Padding.Right, 2);
            SlimGroupPanelV215(arcGroupPanelV189);
            SlimGroupPanelV215(smashToolsPanelV190);
            SlimGroupPanelV215(emuToolsPanelV200);
        }
    }
}
