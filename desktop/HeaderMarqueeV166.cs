// v1.6.6: Single-line brisk marquee/panning header status for linkText (connection status) and busyText.
// Never wraps onto a second line (keeps header compact <= 112px at 1366px). Stays completely static when
// text fits; briskly pans horizontally with a brief start/end pause when text overflows available width.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed class MarqueeSlotV166
    {
        public readonly Border Viewport;
        public readonly TextBlock Target;
        public readonly TranslateTransform Transform;
        public double Offset;
        public double Overflow;
        public double PauseSec;
        public bool AtEnd;
        public bool Active;

        public MarqueeSlotV166(Border viewport, TextBlock target)
        {
            Viewport = viewport;
            Target = target;
            Transform = new TranslateTransform(0, 0);
            Target.RenderTransform = Transform;
        }
    }

    public partial class MainWindow
    {
        MarqueeSlotV166 linkMarqueeV166, busyMarqueeV166;
        DispatcherTimer headerMarqueeTimerV166;

        public bool LinkMarqueeActiveForTestV166 { get { return linkMarqueeV166 != null && linkMarqueeV166.Active; } }
        public bool BusyMarqueeActiveForTestV166 { get { return busyMarqueeV166 != null && busyMarqueeV166.Active; } }
        public double LinkMarqueeOffsetForTestV166 { get { return linkMarqueeV166 != null ? linkMarqueeV166.Offset : 0; } }
        public double BusyMarqueeOffsetForTestV166 { get { return busyMarqueeV166 != null ? busyMarqueeV166.Offset : 0; } }

        // v1.6.6: the element that occupies the text's original place in its header row (the marquee viewport once wrapped).
        internal FrameworkElement HeaderTextHostV166(FrameworkElement tb)
        {
            if (tb != null && tb == linkText && linkMarqueeV166 != null && linkMarqueeV166.Viewport != null) return linkMarqueeV166.Viewport;
            if (tb != null && tb == busyText && busyMarqueeV166 != null && busyMarqueeV166.Viewport != null) return busyMarqueeV166.Viewport;
            return tb;
        }

        internal void InitHeaderMarqueeV166()
        {
            try
            {
                if (linkText != null && linkMarqueeV166 == null)
                    linkMarqueeV166 = WrapInMarqueeViewportV166(linkText, "LinkMarqueeViewportV166");
                if (busyText != null && busyMarqueeV166 == null)
                    busyMarqueeV166 = WrapInMarqueeViewportV166(busyText, "BusyMarqueeViewportV166");

                if (headerMarqueeTimerV166 == null)
                {
                    headerMarqueeTimerV166 = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
                    headerMarqueeTimerV166.Tick += (s, e) => TickHeaderMarqueeV166(0.033);
                    Closed += (s, e) => { try { headerMarqueeTimerV166.Stop(); } catch { } };
                }
                RefreshHeaderMarqueeV166();
            }
            catch { }
        }

        static MarqueeSlotV166 WrapInMarqueeViewportV166(TextBlock tb, string tag)
        {
            if (tb == null) return null;
            tb.TextWrapping = TextWrapping.NoWrap;
            tb.TextTrimming = TextTrimming.None;

            var parent = tb.Parent as Panel;
            if (parent == null) return new MarqueeSlotV166(null, tb);
            int idx = parent.Children.IndexOf(tb);
            if (idx < 0) return new MarqueeSlotV166(null, tb);

            var margin = tb.Margin;
            var hAlign = tb.HorizontalAlignment;
            var vAlign = tb.VerticalAlignment;
            tb.Margin = new Thickness(0);
            tb.HorizontalAlignment = HorizontalAlignment.Left;
            tb.VerticalAlignment = VerticalAlignment.Center;

            parent.Children.RemoveAt(idx);
            var canvas = new Canvas { ClipToBounds = true, Height = Math.Max(18, Math.Ceiling(tb.FontSize * 1.45)) };
            Canvas.SetLeft(tb, 0);
            Canvas.SetTop(tb, 0);
            canvas.Children.Add(tb);

            var viewport = new Border
            {
                Tag = tag,
                ClipToBounds = true,
                Margin = margin,
                HorizontalAlignment = hAlign,
                VerticalAlignment = vAlign,
                Child = canvas
            };
            parent.Children.Insert(idx, viewport);
            return new MarqueeSlotV166(viewport, tb);
        }

        static double MeasureSingleLineWidthV166(TextBlock tb)
        {
            string txt = tb != null ? (tb.Text ?? "") : "";
            if (txt.Length == 0) return 0;
            var ft = new FormattedText(txt, CultureInfo.CurrentUICulture, tb.FlowDirection,
                new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.White);
            return Math.Ceiling(ft.WidthIncludingTrailingWhitespace);
        }

        internal void RefreshHeaderMarqueeV166()
        {
            bool anyActive = false;
            anyActive |= UpdateMarqueeSlotV166(linkMarqueeV166, linkText != null ? linkText.MaxWidth : double.PositiveInfinity);
            anyActive |= UpdateMarqueeSlotV166(busyMarqueeV166, busyText != null ? busyText.MaxWidth : double.PositiveInfinity);
            if (headerMarqueeTimerV166 != null)
            {
                if (anyActive && !headerMarqueeTimerV166.IsEnabled) headerMarqueeTimerV166.Start();
                else if (!anyActive && headerMarqueeTimerV166.IsEnabled) headerMarqueeTimerV166.Stop();
            }
        }

        static bool UpdateMarqueeSlotV166(MarqueeSlotV166 slot, double maxW)
        {
            if (slot == null || slot.Target == null) return false;
            slot.Target.TextWrapping = TextWrapping.NoWrap;
            slot.Target.TextTrimming = TextTrimming.None;
            double fullW = MeasureSingleLineWidthV166(slot.Target);
            double avail = (!double.IsNaN(maxW) && !double.IsInfinity(maxW) && maxW > 20) ? maxW : 0;
            if (avail <= 0 && slot.Viewport != null && slot.Viewport.ActualWidth > 20) avail = slot.Viewport.ActualWidth;

            if (slot.Viewport != null && avail > 20)
            {
                double vw = Math.Min(fullW + 2, avail);
                if (fullW > avail) vw = avail;
                if (vw < 20) vw = 20;
                if (Math.Abs(slot.Viewport.Width - vw) > 0.5) slot.Viewport.Width = vw;
                var c = slot.Viewport.Child as Canvas;
                if (c != null)
                {
                    c.Width = vw;
                    double h = Math.Max(18, Math.Ceiling(slot.Target.FontSize * 1.45));
                    if (Math.Abs(c.Height - h) > 0.5) c.Height = h;
                }
            }

            double overflow = (avail > 20 && fullW > avail + 1.5) ? (fullW - avail + 10) : 0;
            if (overflow <= 0)
            {
                slot.Overflow = 0;
                slot.Offset = 0;
                slot.PauseSec = 0;
                slot.AtEnd = false;
                slot.Active = false;
                slot.Transform.X = 0;
                return false;
            }

            if (Math.Abs(slot.Overflow - overflow) > 4)
            {
                slot.Overflow = overflow;
                slot.Offset = 0;
                slot.PauseSec = 0.85; // brief initial pause so start is readable immediately
                slot.AtEnd = false;
                slot.Transform.X = 0;
            }
            slot.Active = true;
            return true;
        }

        internal void TickHeaderMarqueeV166(double dtSec)
        {
            TickSlotV166(linkMarqueeV166, dtSec);
            TickSlotV166(busyMarqueeV166, dtSec);
        }

        public void TickMarqueeForTestV166(double dtSec = 0.25)
        {
            RefreshHeaderMarqueeV166();
            TickHeaderMarqueeV166(dtSec);
        }

        static void TickSlotV166(MarqueeSlotV166 slot, double dtSec)
        {
            if (slot == null || !slot.Active || slot.Overflow <= 0) return;
            const double SpeedPxPerSec = 95.0; // brisk pan so user doesn't wait long to read the start again
            if (slot.PauseSec > 0)
            {
                slot.PauseSec -= dtSec;
                if (slot.PauseSec <= 0 && slot.AtEnd)
                {
                    slot.Offset = 0;
                    slot.AtEnd = false;
                    slot.PauseSec = 0.85;
                    slot.Transform.X = 0;
                }
                return;
            }
            slot.Offset += SpeedPxPerSec * dtSec;
            if (slot.Offset >= slot.Overflow)
            {
                slot.Offset = slot.Overflow;
                slot.AtEnd = true;
                slot.PauseSec = 0.75;
            }
            slot.Transform.X = -slot.Offset;
        }
    }
}
