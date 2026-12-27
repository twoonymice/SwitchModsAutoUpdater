// v1.6.6: Single-line header status for linkText (connection status) and busyText.
// v1.6.7: true seamless continuous marquee loop.
// Root cause of the 1.6.6 right-side cutoff: ConnectionMonitorV1438.CapLinkTextWidthV1438 (and HeaderStatusV1437 for busyText)
// kept writing the available header width into linkText.MaxWidth / busyText.MaxWidth. Even inside the marquee Canvas a TextBlock
// honours its own MaxWidth, so the scrolling text was laid out (and clipped) at the viewport width: the tail of the message never
// existed visually, and the 1.6.6 pan only moved the already-clipped block left, then jumped back to the start.
// Fix: the available width is now stored as the VIEWPORT limit on the marquee slot (never on the inner TextBlocks). The inner
// TextBlocks always have MaxWidth = +Infinity, TextTrimming = None, TextWrapping = NoWrap, and are measured at their full width.
// Loop: a synced clone TextBlock follows the primary one, separated by a gap. offset runs 0 -> cycleWidth (textWidth + gap);
// at offset == cycleWidth the clone sits exactly at x = 0 (pixel-identical to the start), so resetting offset to 0 is invisible.
// Then the marquee pauses ~1 s at the beginning and scrolls on again.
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
        public readonly Canvas Canvas;
        public readonly TextBlock Target;
        public readonly TextBlock Clone;
        public readonly TranslateTransform Transform;
        public double Offset;
        public double Overflow;
        public double PauseSec;
        public bool AtEnd;
        public bool Active;
        public double ViewportLimit = double.NaN;   // v1.6.7: available width for the viewport (was wrongly stored on Target.MaxWidth)
        public double TextWidth;
        public double CycleWidth;
        public string LastText = "";

        public MarqueeSlotV166(Border viewport, Canvas canvas, TextBlock target, TextBlock clone)
        {
            Viewport = viewport;
            Canvas = canvas;
            Target = target;
            Clone = clone;
            Transform = new TranslateTransform(0, 0);
        }
    }

    public partial class MainWindow
    {
        internal const double MarqueeGapV167 = 56.0;
        internal const double MarqueeSpeedV167 = 80.0;      // px/s, brisk but readable
        internal const double MarqueePauseV167 = 1.0;       // seconds paused at the beginning of the message

        MarqueeSlotV166 linkMarqueeV166, busyMarqueeV166;
        DispatcherTimer headerMarqueeTimerV166;
        DateTime marqueeLastTickV167 = DateTime.MinValue;

        public bool LinkMarqueeActiveForTestV166 { get { return linkMarqueeV166 != null && linkMarqueeV166.Active; } }
        public bool BusyMarqueeActiveForTestV166 { get { return busyMarqueeV166 != null && busyMarqueeV166.Active; } }
        public double LinkMarqueeOffsetForTestV166 { get { return linkMarqueeV166 != null ? linkMarqueeV166.Offset : 0; } }
        public double BusyMarqueeOffsetForTestV166 { get { return busyMarqueeV166 != null ? busyMarqueeV166.Offset : 0; } }
        public MarqueeSlotV166 LinkMarqueeSlotForTestV167 { get { return linkMarqueeV166; } }
        public MarqueeSlotV166 BusyMarqueeSlotForTestV167 { get { return busyMarqueeV166; } }

        // v1.6.6: the element that occupies the text's original place in its header row (the marquee viewport once wrapped).
        internal FrameworkElement HeaderTextHostV166(FrameworkElement tb)
        {
            if (tb != null && tb == linkText && linkMarqueeV166 != null && linkMarqueeV166.Viewport != null) return linkMarqueeV166.Viewport;
            if (tb != null && tb == busyText && busyMarqueeV166 != null && busyMarqueeV166.Viewport != null) return busyMarqueeV166.Viewport;
            return tb;
        }

        // v1.6.7: header layout code reports the available width here instead of capping the TextBlock's own MaxWidth.
        internal void SetLinkViewportLimitV167(double w)
        {
            if (linkMarqueeV166 == null || linkMarqueeV166.Viewport == null) { if (linkText != null) linkText.MaxWidth = w; return; }
            if (double.IsNaN(linkMarqueeV166.ViewportLimit) || Math.Abs(linkMarqueeV166.ViewportLimit - w) > 0.5)
            {
                linkMarqueeV166.ViewportLimit = w;
                RefreshHeaderMarqueeV166();
            }
        }

        internal void SetBusyViewportLimitV167(double w)
        {
            if (busyMarqueeV166 == null || busyMarqueeV166.Viewport == null) { if (busyText != null) busyText.MaxWidth = w; return; }
            if (double.IsNaN(busyMarqueeV166.ViewportLimit) || Math.Abs(busyMarqueeV166.ViewportLimit - w) > 0.5)
            {
                busyMarqueeV166.ViewportLimit = w;
                RefreshHeaderMarqueeV166();
            }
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
                    headerMarqueeTimerV166 = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
                    headerMarqueeTimerV166.Tick += (s, e) =>
                    {
                        var now = DateTime.UtcNow;
                        double dt = marqueeLastTickV167 == DateTime.MinValue ? 0.016 : (now - marqueeLastTickV167).TotalSeconds;
                        marqueeLastTickV167 = now;
                        if (dt > 0.25) dt = 0.25;
                        if (ScrollActivityV189.IsScrolling()) return;   // v1.8.9: scrolling first
                        TickHeaderMarqueeV166(dt);
                    };
                    Closed += (s, e) => { try { headerMarqueeTimerV166.Stop(); } catch { } };
                }
                RefreshHeaderMarqueeV166();
            }
            catch { }
        }

        static void UnclipMarqueeTextV167(TextBlock tb)
        {
            if (tb == null) return;
            tb.TextWrapping = TextWrapping.NoWrap;
            tb.TextTrimming = TextTrimming.None;
            if (!double.IsPositiveInfinity(tb.MaxWidth)) tb.MaxWidth = double.PositiveInfinity;
            if (tb.TextAlignment != TextAlignment.Left) tb.TextAlignment = TextAlignment.Left;
        }

        static MarqueeSlotV166 WrapInMarqueeViewportV166(TextBlock tb, string tag)
        {
            if (tb == null) return null;
            var parent = tb.Parent as Panel;
            if (parent == null) return new MarqueeSlotV166(null, null, tb, null);
            int idx = parent.Children.IndexOf(tb);
            if (idx < 0) return new MarqueeSlotV166(null, null, tb, null);

            var margin = tb.Margin;
            var hAlign = tb.HorizontalAlignment;
            var vAlign = tb.VerticalAlignment;
            tb.Margin = new Thickness(0);
            tb.HorizontalAlignment = HorizontalAlignment.Left;
            tb.VerticalAlignment = VerticalAlignment.Center;
            UnclipMarqueeTextV167(tb);

            parent.Children.RemoveAt(idx);
            var canvas = new Canvas { ClipToBounds = true, Height = Math.Max(18, Math.Ceiling(tb.FontSize * 1.45)) };
            Canvas.SetLeft(tb, 0);
            Canvas.SetTop(tb, 0);
            canvas.Children.Add(tb);

            var clone = new TextBlock
            {
                Text = tb.Text,
                Foreground = tb.Foreground,
                FontFamily = tb.FontFamily,
                FontSize = tb.FontSize,
                FontWeight = tb.FontWeight,
                FontStyle = tb.FontStyle,
                FontStretch = tb.FontStretch,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.None,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Tag = tag + "CloneV167"
            };
            Canvas.SetLeft(clone, 0);
            Canvas.SetTop(clone, 0);
            canvas.Children.Add(clone);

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
            return new MarqueeSlotV166(viewport, canvas, tb, clone);
        }

        static void SyncCloneV167(MarqueeSlotV166 slot)
        {
            var c = slot.Clone; var t = slot.Target;
            if (c == null || t == null) return;
            if (!string.Equals(c.Text, t.Text, StringComparison.Ordinal)) c.Text = t.Text;
            if (!Equals(c.Foreground, t.Foreground)) c.Foreground = t.Foreground;
            if (!Equals(c.FontFamily, t.FontFamily)) c.FontFamily = t.FontFamily;
            if (Math.Abs(c.FontSize - t.FontSize) > 0.01) c.FontSize = t.FontSize;
            if (c.FontWeight != t.FontWeight) c.FontWeight = t.FontWeight;
            if (c.FontStyle != t.FontStyle) c.FontStyle = t.FontStyle;
            if (c.FontStretch != t.FontStretch) c.FontStretch = t.FontStretch;
            c.ToolTip = null;
        }

        static double MeasureSingleLineWidthV166(TextBlock tb)
        {
            string txt = tb != null ? (tb.Text ?? "") : "";
            if (txt.Length == 0) return 0;
            double ppd = 1.0;
            try { ppd = VisualTreeHelper.GetDpi(tb).PixelsPerDip; } catch { }
            if (ppd <= 0) ppd = 1.0;
#pragma warning disable 618
            var ft = new FormattedText(txt, CultureInfo.CurrentUICulture, tb.FlowDirection,
                new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.White, ppd);
#pragma warning restore 618
            double w = ft.WidthIncludingTrailingWhitespace;
            try
            {
                tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (tb.DesiredSize.Width > w) w = tb.DesiredSize.Width;
            }
            catch { }
            return Math.Ceiling(w) + 2;   // small right breathing margin so the last glyph is never clipped
        }

        internal void RefreshHeaderMarqueeV166()
        {
            bool anyActive = false;
            anyActive |= UpdateMarqueeSlotV166(linkMarqueeV166);
            anyActive |= UpdateMarqueeSlotV166(busyMarqueeV166);
            if (headerMarqueeTimerV166 != null)
            {
                if (anyActive && !headerMarqueeTimerV166.IsEnabled) { marqueeLastTickV167 = DateTime.UtcNow; headerMarqueeTimerV166.Start(); }
                else if (!anyActive && headerMarqueeTimerV166.IsEnabled) headerMarqueeTimerV166.Stop();
            }
        }

        static bool UpdateMarqueeSlotV166(MarqueeSlotV166 slot)
        {
            if (slot == null || slot.Target == null) return false;
            UnclipMarqueeTextV167(slot.Target);
            SyncCloneV167(slot);
            double fullW = MeasureSingleLineWidthV166(slot.Target);
            slot.TextWidth = fullW;

            double avail = 0;
            if (!double.IsNaN(slot.ViewportLimit) && !double.IsInfinity(slot.ViewportLimit) && slot.ViewportLimit > 20) avail = slot.ViewportLimit;
            if (avail <= 0 && slot.Viewport != null)
            {
                // No explicit limit yet: use the space the parent row gives the viewport.
                var p = slot.Viewport.Parent as FrameworkElement;
                if (slot.Viewport.ActualWidth > 20) avail = slot.Viewport.ActualWidth;
                else if (p != null && p.ActualWidth > 20) avail = p.ActualWidth;
            }

            if (slot.Viewport != null && avail > 20)
            {
                double vw = fullW > avail ? avail : Math.Min(fullW + 2, avail);
                if (vw < 20) vw = 20;
                if (Math.Abs(slot.Viewport.Width - vw) > 0.5) slot.Viewport.Width = vw;
                var c = slot.Canvas;
                if (c != null)
                {
                    c.Width = vw;
                    double h = Math.Max(18, Math.Ceiling(slot.Target.FontSize * 1.45));
                    if (Math.Abs(c.Height - h) > 0.5) c.Height = h;
                }
            }

            double vpW = slot.Viewport != null && !double.IsNaN(slot.Viewport.Width) ? slot.Viewport.Width : avail;
            bool overflow = avail > 20 && vpW > 0 && fullW > vpW + 1.0;
            string txt = slot.Target.Text ?? "";
            if (!overflow)
            {
                slot.Overflow = 0;
                slot.Offset = 0;
                slot.PauseSec = 0;
                slot.AtEnd = false;
                slot.Active = false;
                slot.CycleWidth = 0;
                slot.LastText = txt;
                Canvas.SetLeft(slot.Target, 0);
                if (slot.Clone != null) { slot.Clone.Visibility = Visibility.Collapsed; Canvas.SetLeft(slot.Clone, 0); }
                return false;
            }

            double cycle = fullW + MarqueeGapV167;
            bool textChanged = !string.Equals(slot.LastText, txt, StringComparison.Ordinal);
            if (!slot.Active || textChanged || Math.Abs(slot.CycleWidth - cycle) > 4)
            {
                slot.Offset = 0;
                slot.PauseSec = MarqueePauseV167;   // initial pause so the start of the message is readable
                slot.AtEnd = false;
            }
            slot.LastText = txt;
            slot.CycleWidth = cycle;
            slot.Overflow = cycle;
            slot.Active = true;
            if (slot.Clone != null) slot.Clone.Visibility = Visibility.Visible;
            ApplyMarqueePositionsV167(slot);
            return true;
        }

        static void ApplyMarqueePositionsV167(MarqueeSlotV166 slot)
        {
            Canvas.SetLeft(slot.Target, -slot.Offset);
            if (slot.Clone != null) Canvas.SetLeft(slot.Clone, slot.CycleWidth - slot.Offset);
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
            if (slot == null || !slot.Active || slot.CycleWidth <= 0) return;
            if (slot.PauseSec > 0)
            {
                slot.PauseSec -= dtSec;
                ApplyMarqueePositionsV167(slot);
                return;
            }
            slot.Offset += MarqueeSpeedV167 * dtSec;
            if (slot.Offset >= slot.CycleWidth)
            {
                // The clone is now exactly where the primary started: invisible reset, then pause at the beginning.
                slot.Offset = 0;
                slot.PauseSec = MarqueePauseV167;
                slot.AtEnd = false;
            }
            ApplyMarqueePositionsV167(slot);
        }
    }
}
