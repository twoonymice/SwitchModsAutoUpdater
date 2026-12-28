// v2.1.4 (Eric): the "Switch to Smash Mods" page-switcher button (shown on the Switch Mods page) is white with
// black text, a black Smash Ball icon and a black arrow, in Hardware Mode and Emulator Mode. The reverse
// "Switch to Switch Mods" / "Switch to Emulator Mods" button on the Smash Mods page keeps its existing look.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        static readonly Brush PageSwitchWhiteBgV214 = FrozenPageSwitchBrushV214(0xFF, 0xFF, 0xFF);
        static readonly Brush PageSwitchWhiteHoverV214 = FrozenPageSwitchBrushV214(0xEA, 0xEA, 0xEA);
        static readonly Brush PageSwitchWhiteBorderV214 = FrozenPageSwitchBrushV214(0xC8, 0xC8, 0xC8);
        static readonly Brush PageSwitchBlackV214 = FrozenPageSwitchBrushV214(0x11, 0x11, 0x11);
        bool pageSwitchHoverHookedV214;
        bool pageSwitchToSmashV214;

        static Brush FrozenPageSwitchBrushV214(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        void ApplyPageSwitchStyleV214(bool currentlySmash)
        {
            if (pageSwitchBtn == null) return;
            pageSwitchToSmashV214 = !currentlySmash;
            if (!pageSwitchHoverHookedV214)
            {
                pageSwitchHoverHookedV214 = true;
                pageSwitchBtn.MouseEnter += delegate { if (pageSwitchToSmashV214) pageSwitchBtn.Background = PageSwitchWhiteHoverV214; };
                pageSwitchBtn.MouseLeave += delegate { if (pageSwitchToSmashV214) pageSwitchBtn.Background = PageSwitchWhiteBgV214; };
            }
            var sp = pageSwitchBtn.Content as StackPanel;
            if (!currentlySmash)
            {
                pageSwitchBtn.Background = PageSwitchWhiteBgV214;
                pageSwitchBtn.Foreground = PageSwitchBlackV214;
                pageSwitchBtn.BorderBrush = PageSwitchWhiteBorderV214;
                pageSwitchBtn.BorderThickness = new Thickness(1);
                if (sp != null)
                    foreach (var ch in sp.Children)
                    {
                        var tb = ch as TextBlock;
                        if (tb != null) { tb.Foreground = PageSwitchBlackV214; continue; }
                        var arrow = ch as Path;
                        if (arrow != null) { arrow.Fill = PageSwitchBlackV214; continue; }
                        var vb = ch as Viewbox;
                        if (vb != null)
                        {
                            var ip = vb.Child as Path;
                            if (ip != null) ip.Fill = PageSwitchBlackV214;
                        }
                    }
            }
            else
            {
                pageSwitchBtn.Background = Panel2;
                pageSwitchBtn.Foreground = Fg;
                pageSwitchBtn.ClearValue(Control.BorderBrushProperty);
                pageSwitchBtn.BorderThickness = new Thickness(0);
            }
        }

        public Button PageSwitchButtonForTestV214 { get { return pageSwitchBtn; } }
    }
}
