// v1.6.7: Drag-and-drop re-slotting in Fighter Slots (c00-c07).
//  - Each mod in a slot is a card Border (Cursor = Hand). Grabbing anywhere on the card except its buttons and thumbnail starts a drag.
//  - A dedicated grip handle on the right of the card (next to Swap / Disable / Uninstall) also starts the drag.
//  - Clicking the thumbnail opens the existing Discord-style ImageLightbox preview (never starts a drag).
//  - Every slot cell is a drop target; dropping moves ONLY that mod to the target slot through ModLinkEngine.ApplySlotRemaps
//    (two-phase safe rename of cXX folders, UI .bntx portrait suffixes, per-slot audio and config.json), inside the SD write guard.
//  - If the target slot then has 2+ enabled mods, a conflict dialog offers one-click Disable for the other mod(s) or the moved mod.
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    // v1.7.0: Reusable grabbing/dragging hand cursor for all drag-and-drop interactions (Fighter Slots, file drops, etc.).
    // Builds a crisp 32x32 Windows .cur bitmap in memory (white curled hand with dark outline, hotspot 16,16),
    // with safe fallback to Cursors.SizeAll if cursor construction is unavailable.
    public static class DragCursorHelperV170
    {
        static readonly object Gate = new object();
        static Cursor cached;
        public static bool CustomCursorCreatedForTest { get; private set; }

        public static Cursor GetDraggingCursor()
        {
            lock (Gate)
            {
                if (cached != null) return cached;
                try
                {
                    byte[] cur = BuildGrabbingHandCur();
                    cached = new Cursor(new MemoryStream(cur));
                    CustomCursorCreatedForTest = true;
                    return cached;
                }
                catch
                {
                    CustomCursorCreatedForTest = false;
                    cached = Cursors.SizeAll;
                    return cached;
                }
            }
        }

        // Pure C# 32x32 32-bpp BGRA .cur builder (closed grabbing hand, dark border + bright white fill).
        internal static byte[] BuildGrabbingHandCur()
        {
            const int W = 32, H = 32;
            // 16x16 closed-hand pattern scaled 2x into 32x32 ('.' transparent, '#' dark outline, 'O' white fill)
            string[] pat = new string[]
            {
                "................",
                "....##.##.##....",
                "...#OO#OO#OO##..",
                "...#OO#OO#OO#O#.",
                "..##OOOOOOOO#O#.",
                ".#O#OOOOOOOOOO#.",
                ".#OO#OOOOOOOOO#.",
                ".#OOOOOOOOOOOO#.",
                "..#OOOOOOOOOOO#.",
                "..#OOOOOOOOOO#..",
                "...#OOOOOOOOO#..",
                "...#OOOOOOOO#...",
                "....#OOOOOOO#...",
                "....#OOOOOO#....",
                ".....######.....",
                "................"
            };

            byte[] xorBuf = new byte[W * H * 4];
            byte[] andBuf = new byte[(W / 8) * H];
            for (int y = 0; y < H; y++)
            {
                int srcY = y / 2;
                int bmpRow = (H - 1 - y);   // DIB is bottom-up
                for (int x = 0; x < W; x++)
                {
                    char c = pat[srcY][x / 2];
                    int off = (bmpRow * W + x) * 4;
                    if (c == '#')
                    {
                        xorBuf[off + 0] = 0x16; xorBuf[off + 1] = 0x12; xorBuf[off + 2] = 0x10; xorBuf[off + 3] = 0xFF;
                    }
                    else if (c == 'O')
                    {
                        xorBuf[off + 0] = 0xFF; xorBuf[off + 1] = 0xFF; xorBuf[off + 2] = 0xFF; xorBuf[off + 3] = 0xFF;
                    }
                    else
                    {
                        // transparent: alpha=0 and AND mask bit=1
                        andBuf[bmpRow * (W / 8) + (x / 8)] |= (byte)(0x80 >> (x % 8));
                    }
                }
            }

            int dibSize = 40 + xorBuf.Length + andBuf.Length;
            using (var ms = new MemoryStream(22 + dibSize))
            using (var bw = new BinaryWriter(ms))
            {
                // ICONDIR (6 bytes)
                bw.Write((ushort)0);   // reserved
                bw.Write((ushort)2);   // type = 2 (.cur)
                bw.Write((ushort)1);   // count = 1
                // ICONDIRENTRY (16 bytes)
                bw.Write((byte)W);
                bw.Write((byte)H);
                bw.Write((byte)0);     // colors
                bw.Write((byte)0);     // reserved
                bw.Write((ushort)16);  // hotspot X
                bw.Write((ushort)16);  // hotspot Y
                bw.Write((uint)dibSize);
                bw.Write((uint)22);    // offset to DIB
                // BITMAPINFOHEADER (40 bytes)
                bw.Write((uint)40);
                bw.Write((int)W);
                bw.Write((int)(H * 2));   // height * 2 (XOR + AND)
                bw.Write((ushort)1);      // planes
                bw.Write((ushort)32);     // 32-bpp BGRA
                bw.Write((uint)0);        // BI_RGB
                bw.Write((uint)(xorBuf.Length + andBuf.Length));
                bw.Write((int)0);
                bw.Write((int)0);
                bw.Write((uint)0);
                bw.Write((uint)0);
                bw.Write(xorBuf);
                bw.Write(andBuf);
                return ms.ToArray();
            }
        }
    }

    // v1.7.0: Semi-transparent floating ghost preview of a dragged UI panel (e.g. Fighter Slot mod card).
    // Lifts visually out of the slot by dimming the source card while following the cursor in a click-through,
    // non-activating layered WPF window that never steals focus or blocks DragOver/Drop hit-testing.
    public sealed class DragGhostPreviewV170 : IDisposable
    {
        public const double GhostOpacity = 0.58;
        public const double SourceDimOpacity = 0.35;

        public static bool SkipShowForTest;
        public static DragGhostPreviewV170 LastCreatedForTest { get; private set; }
        internal static DragGhostPreviewV170 ActiveDragGhostV170;

        [StructLayout(LayoutKind.Sequential)]
        struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        const int GWL_EXSTYLE = -20;
        const int WS_EX_TRANSPARENT = 0x00000020;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_EX_NOACTIVATE = 0x08000000;

        readonly Window ownerRef;
        public Window GhostWindow { get; private set; }
        public FrameworkElement SourceElement { get; private set; }
        public double OriginalSourceOpacity { get; private set; }
        public Point GrabOffset { get; private set; }
        public bool IsDisposed { get; private set; }
        public bool UsedBitmapSnapshot { get; private set; }
        public double GhostWidth { get; private set; }
        public double GhostHeight { get; private set; }

        public DragGhostPreviewV170(FrameworkElement source, Window owner, Point grabOffset, string fallbackTitle)
        {
            SourceElement = source;
            ownerRef = owner;
            OriginalSourceOpacity = source != null ? source.Opacity : 1.0;

            double w = 0;
            double h = 0;
            if (source != null)
            {
                w = source.ActualWidth;
                h = source.ActualHeight;
                if (w <= 1 || h <= 1)
                {
                    w = source.RenderSize.Width;
                    h = source.RenderSize.Height;
                }
                if (w <= 1 || h <= 1)
                {
                    w = source.DesiredSize.Width;
                    h = source.DesiredSize.Height;
                }
            }
            if (w <= 1 || double.IsNaN(w) || double.IsInfinity(w)) w = 180;
            if (h <= 1 || double.IsNaN(h) || double.IsInfinity(h)) h = 92;
            w = Math.Max(60, Math.Min(480, w));
            h = Math.Max(36, Math.Min(360, h));
            GhostWidth = w;
            GhostHeight = h;

            double ox = (double.IsNaN(grabOffset.X) || double.IsInfinity(grabOffset.X)) ? w * 0.5 : Math.Max(0, Math.Min(w, grabOffset.X));
            double oy = (double.IsNaN(grabOffset.Y) || double.IsInfinity(grabOffset.Y)) ? h * 0.5 : Math.Max(0, Math.Min(h, grabOffset.Y));
            GrabOffset = new Point(ox, oy);

            UIElement previewContent = BuildPreviewContent(source, w, h, fallbackTitle);

            var frame = new Border
            {
                Width = w + 4,
                Height = h + 4,
                CornerRadius = new CornerRadius(7),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x6E, 0xC6, 0xFF)),
                BorderThickness = new Thickness(1.5),
                Background = new SolidColorBrush(Color.FromArgb(0x28, 0x16, 0x1B, 0x24)),
                Padding = new Thickness(1),
                IsHitTestVisible = false,
                Child = previewContent
            };

            var gw = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                IsHitTestVisible = false,
                Focusable = false,
                Opacity = GhostOpacity,
                Tag = "DragGhostPreviewWindowV170",
                Content = frame
            };

            gw.SourceInitialized += (s, ev) =>
            {
                try
                {
                    var helper = new WindowInteropHelper(gw);
                    if (helper.Handle != IntPtr.Zero)
                    {
                        int ex = GetWindowLong(helper.Handle, GWL_EXSTYLE);
                        SetWindowLong(helper.Handle, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
                    }
                }
                catch { }
            };

            GhostWindow = gw;
            LastCreatedForTest = this;

            if (source != null)
            {
                try { source.Opacity = SourceDimOpacity; } catch { }
            }

            UpdatePositionFromCursor();

            bool ownerOffscreen = owner != null && (owner.Left <= -10000 || owner.Top <= -10000);
            if (!SkipShowForTest && !ownerOffscreen)
            {
                try { gw.Show(); } catch { }
            }
        }

        UIElement BuildPreviewContent(FrameworkElement source, double w, double h, string fallbackTitle)
        {
            if (source != null && source.ActualWidth >= 2 && source.ActualHeight >= 2)
            {
                try
                {
                    double dpiX = 1.0;
                    double dpiY = 1.0;
                    var ps = PresentationSource.FromVisual(source);
                    if (ps != null && ps.CompositionTarget != null)
                    {
                        dpiX = ps.CompositionTarget.TransformToDevice.M11;
                        dpiY = ps.CompositionTarget.TransformToDevice.M22;
                    }
                    if (dpiX <= 0 || double.IsNaN(dpiX)) dpiX = 1.0;
                    if (dpiY <= 0 || double.IsNaN(dpiY)) dpiY = 1.0;

                    int pxW = Math.Max(1, (int)Math.Ceiling(w * dpiX));
                    int pxH = Math.Max(1, (int)Math.Ceiling(h * dpiY));
                    var rtb = new RenderTargetBitmap(pxW, pxH, 96.0 * dpiX, 96.0 * dpiY, PixelFormats.Pbgra32);
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        var vb = new VisualBrush(source);
                        vb.Stretch = Stretch.None;
                        vb.AlignmentX = AlignmentX.Left;
                        vb.AlignmentY = AlignmentY.Top;
                        dc.DrawRectangle(vb, null, new Rect(0, 0, w, h));
                    }
                    rtb.Render(dv);
                    rtb.Freeze();
                    UsedBitmapSnapshot = true;
                    return new Image
                    {
                        Source = rtb,
                        Width = w,
                        Height = h,
                        Stretch = Stretch.Fill,
                        IsHitTestVisible = false
                    };
                }
                catch { }
            }

            UsedBitmapSnapshot = false;
            var fallback = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromRgb(0x20, 0x26, 0x34)),
                Padding = new Thickness(8, 6, 8, 6),
                IsHitTestVisible = false
            };
            fallback.Child = new TextBlock
            {
                Text = string.IsNullOrEmpty(fallbackTitle) ? "Moving mod…" : fallbackTitle,
                Foreground = Brushes.White,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false
            };
            return fallback;
        }

        public void UpdatePosition(double dipX, double dipY)
        {
            if (IsDisposed || GhostWindow == null) return;
            try
            {
                GhostWindow.Left = dipX - GrabOffset.X;
                GhostWindow.Top = dipY - GrabOffset.Y;
            }
            catch { }
        }

        public void UpdatePositionFromCursor()
        {
            if (IsDisposed || GhostWindow == null) return;
            POINT pt;
            if (!GetCursorPos(out pt)) return;
            double dipX = pt.X;
            double dipY = pt.Y;
            try
            {
                PresentationSource ps = null;
                if (SourceElement != null) ps = PresentationSource.FromVisual(SourceElement);
                if (ps == null && ownerRef != null) ps = PresentationSource.FromVisual(ownerRef);
                if (ps == null && GhostWindow != null) ps = PresentationSource.FromVisual(GhostWindow);
                if (ps != null && ps.CompositionTarget != null)
                {
                    Matrix m = ps.CompositionTarget.TransformFromDevice;
                    Point dip = m.Transform(new Point(pt.X, pt.Y));
                    dipX = dip.X;
                    dipY = dip.Y;
                }
            }
            catch { }
            UpdatePosition(dipX, dipY);
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            if (SourceElement != null)
            {
                try { SourceElement.Opacity = OriginalSourceOpacity; } catch { }
            }
            if (GhostWindow != null)
            {
                try { GhostWindow.Close(); } catch { }
            }
        }
    }

    public sealed class FighterSlotDragDataV167
    {
        public string Root = "", Fighter = "", Slot = "", ModName = "", ModPath = "";
        public bool Enabled;
    }

    public static class FighterSlotsV167
    {
        public const string DragFormat = "SwitchAutoUpdater.FighterSlotDragV167";

        // Moves ONE mod of one fighter from its slot to another slot (other mods in either slot are untouched).
        public static string MoveModToSlot(string root, FighterSlotEntryV1514 e, string toSlot, Action<string> progress = null)
        {
            if (e == null) return "No mod selected.";
            string from = (e.Slot ?? "").ToLowerInvariant();
            string to = (toSlot ?? "").ToLowerInvariant();
            if (!System.Text.RegularExpressions.Regex.IsMatch(to, @"^c\d{2,3}$")) return "Invalid slot.";
            if (from == to) return "Same slot; nothing to do.";
            var mine = FighterSlotsV1514.ScanAll(root)
                .Where(x => string.Equals(x.ModPath, e.ModPath, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Fighter, e.Fighter, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Slot.ToLowerInvariant()).ToList();
            if (mine.Contains(to)) return e.ModName + " already uses " + to + " for " + FighterSlotsV1514.DisplayName(e.Fighter) + "; not moved.";
            var r = ModLinkEngine.ApplySlotRemaps(e.ModPath, new List<SlotRemapRequest> { new SlotRemapRequest { Fighter = e.Fighter, FromSlot = from, ToSlot = to } }, progress);
            if (r != null && r.Ok)
            {
                e.Slot = to;
                SoundChangeManifestV221.Record(e.ModPath, "slot", e.Fighter + ":" + from + ">" + to);   // v2.2.1
                string msg = "Moved " + e.ModName + " (" + FighterSlotsV1514.DisplayName(e.Fighter) + ") from " + from + " to " + to + ".";
                // v1.7.2: surface raw-binary slot warnings (the move itself still succeeded).
                if (r.Warnings.Count > 0) msg += " WARNING: " + string.Join(" ", r.Warnings.ToArray());
                return msg;
            }
            return "Could not move " + e.ModName + " to " + to + ": " + (r != null ? r.Error : "failed");
        }

        // Enabled mods of the fighter in the slot, re-scanned from the SD card (respects the active ARCropolis workspace).
        public static List<FighterSlotEntryV1514> EnabledInSlot(string root, string fighter, string slot)
        {
            return FighterSlotsV1514.SummarizeSlot(FighterSlotsV1514.ScanAll(root), fighter, slot).Entries.Where(x => x.Enabled).ToList();
        }
    }

    public partial class MainWindow
    {
        public const string FighterDragTooltipV167 = "Drag to move this mod to another slot (c00–c07+)";
        public const string FighterThumbTooltipV167 = "Click to preview image";
        // Self-test hooks: bypass modal dialogs.
        public static string SlotConflictChoiceForTestV167;    // "others" | "moved" | "keep" | null (show dialog)
        public static Window LastSlotConflictDialogForTestV167;
        public static int SlotConflictDialogsShownV167;
        public static int FighterDragFeedbackCountV168;
        public static int FighterCardsBuiltV168, FighterDropTargetsWiredV168;   // v1.6.8: number of drags that installed the hand-cursor GiveFeedback handler

        static List<System.Windows.Controls.Primitives.ButtonBase> FindButtonsV169(DependencyObject root)
        {
            var list = new List<System.Windows.Controls.Primitives.ButtonBase>();
            if (root == null) return list;
            var bb = root as System.Windows.Controls.Primitives.ButtonBase;
            if (bb != null) list.Add(bb);
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) list.AddRange(FindButtonsV169(VisualTreeHelper.GetChild(root, i)));
            if (n == 0 && root is ContentControl && ((ContentControl)root).Content is DependencyObject && !(((ContentControl)root).Content is string))
                list.AddRange(FindButtonsV169((DependencyObject)((ContentControl)root).Content));
            return list;
        }

        static bool IsInsideV167(DependencyObject d, Func<DependencyObject, bool> match, DependencyObject stopAt)
        {
            while (d != null)
            {
                if (match(d)) return true;
                if (d == stopAt) return false;
                DependencyObject p = null;
                try { p = VisualTreeHelper.GetParent(d); } catch { }
                if (p == null && d is FrameworkElement) p = ((FrameworkElement)d).Parent;
                d = p;
            }
            return false;
        }

        static ImageSource ThumbImageV167(Border thumb)
        {
            var g = thumb != null ? thumb.Child as Panel : null;
            if (g == null) return null;
            foreach (var c in g.Children) { var im = c as Image; if (im != null) return im.Source; }
            return null;
        }

        // Builds the draggable card for one mod entry inside a slot cell.
        internal Border BuildFighterSlotCardV167(Window win, string root, string fighter, string slot, FighterSlotEntryV1514 e,
            Border thumb, FrameworkElement labels, FrameworkElement buttonsRow, Action<string> setStatus, Action rebuild)
        {
            return BuildFighterSlotCardV167(win, root, fighter, slot, e, thumb, labels, buttonsRow, setStatus, rebuild, null);
        }

        // v1.7.80: menuButton (☰) pinned top-right of the card; disabled mods grey out except buttons.
        internal Border BuildFighterSlotCardV167(Window win, string root, string fighter, string slot, FighterSlotEntryV1514 e,
            Border thumb, FrameworkElement labels, FrameworkElement buttonsRow, Action<string> setStatus, Action rebuild, Button menuButton)
        {
            var card = new Border
            {
                Tag = "FighterSlotCardV167",
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromArgb(0x60, 0x2A, 0x30, 0x40)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x41, 0x55)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 4, 0, 0),
                ToolTip = FighterDragTooltipV167
            };
            // v1.6.9 layout: status badge on top (full width), the middle section is filled entirely by the large
            // thumbnail preview, mod name underneath (full width, wraps), then a bottom row of readable action buttons
            // (Swap... / Disable|Enable / Uninstall). v1.6.8 put the buttons + grip beside the thumbnail, where the
            // narrow slot column squeezed them into three blank squares.
            var outer = new DockPanel { LastChildFill = true };
            var stack = new StackPanel { Tag = "FighterSlotCardStackV168" };
            foreach (var el in new FrameworkElement[] { labels, buttonsRow })
            {
                var lp = el != null ? el.Parent as Panel : null;
                if (lp != null) lp.Children.Remove(el);
                var ld = el != null ? el.Parent as Decorator : null;
                if (ld != null) ld.Child = null;
                var lc = el != null ? el.Parent as ContentControl : null;
                if (lc != null) lc.Content = null;
            }
            var labelsPanel = labels as Panel;
            FrameworkElement badgeEl = null, nameEl = null;
            if (labelsPanel != null)
            {
                var kids = labelsPanel.Children.Cast<UIElement>().OfType<FrameworkElement>().ToList();
                badgeEl = kids.FirstOrDefault(k => Convert.ToString(k.Tag).StartsWith("FighterSlotBadge", StringComparison.Ordinal));
                nameEl = kids.FirstOrDefault(k => !ReferenceEquals(k, badgeEl) && k is TextBlock);
                if (badgeEl != null) labelsPanel.Children.Remove(badgeEl);
                if (nameEl != null) labelsPanel.Children.Remove(nameEl);
            }
            if (badgeEl != null)
            {
                badgeEl.Tag = Convert.ToString(badgeEl.Tag);   // keep enabled/disabled badge tag
                var bt = badgeEl as TextBlock;
                if (bt != null) { bt.TextWrapping = TextWrapping.Wrap; bt.TextAlignment = TextAlignment.Center; }
                badgeEl.HorizontalAlignment = HorizontalAlignment.Stretch;
                badgeEl.Margin = new Thickness(0, 0, 0, 3);
                System.Windows.Automation.AutomationProperties.SetItemStatus(badgeEl, "FighterSlotCardStatusV168");
                stack.Children.Add(badgeEl);
            }

            // middle: only the large thumbnail (with hover preview overlay); whole card stays draggable
            var mid = new Grid { Tag = "FighterSlotCardMiddleV168" };

            thumb.Cursor = Cursors.Hand;
            thumb.ToolTip = FighterThumbTooltipV167;
            ImageSource preview = ThumbImageV167(thumb);
            thumb.MouseLeftButtonDown += (s, ev) => { ev.Handled = true; };   // thumbnail never starts a drag
            thumb.MouseLeftButtonUp += (s, ev) =>
            {
                ev.Handled = true;
                try
                {
                    ImageSource src = ThumbImageV167(thumb) ?? preview;
                    if (src == null) { if (setStatus != null) setStatus(e.ModName + " has no preview image."); return; }
                    if (FullResExpandV2123.Active && !string.IsNullOrEmpty(e.ModPath)) { FullResExpandV2123.Open(win, thumb, e.ModName + " — " + FighterSlotsV1514.DisplayName(fighter) + " " + slot, src, new FullResRequestV2123 { ModDir = e.ModPath, ModName = e.ModName ?? "", Thumb = src as System.Windows.Media.Imaging.BitmapSource, HintName = fighter ?? "", HintSlot = slot ?? "", KeepLocal = true, SameOnly = true, GalleryAllowed = false, PreferPath = "?:none" }); return; }
                    ImageLightbox.Show(win, e.ModName + " — " + FighterSlotsV1514.DisplayName(fighter) + " " + slot, "", src);
                }
                catch { }
            };
            var oldParent = thumb.Parent as Panel;
            if (oldParent != null) oldParent.Children.Remove(thumb);
            var oldDc = thumb.Parent as Decorator;
            if (oldDc != null) oldDc.Child = null;
            // v1.6.8: hover darken + centered vector eye icon signals "click to preview".
            // v1.6.9: enlarge the thumbnail so it fills the middle section of the card (square, proportional)
            const double bigThumbV169 = 96;
            thumb.Width = bigThumbV169; thumb.Height = bigThumbV169;
            thumb.Margin = new Thickness(0);
            thumb.HorizontalAlignment = HorizontalAlignment.Center;
            thumb.Clip = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, bigThumbV169, bigThumbV169), 6, 6);
            var thumbHost = new Grid { Tag = "FighterSlotThumbHostV168", Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Width = bigThumbV169, Height = bigThumbV169 };
            thumbHost.Children.Add(thumb);
            var eye = new System.Windows.Shapes.Path
            {
                Tag = "FighterSlotThumbEyeV168",
                Data = Geometry.Parse("M1,8 C4,3 12,3 15,8 C12,13 4,13 1,8 Z M8,5.6 A2.4,2.4 0 1 0 8,10.4 A2.4,2.4 0 1 0 8,5.6 Z"),
                Fill = Brushes.White,
                Stroke = Brushes.White,
                StrokeThickness = 0.6,
                Width = 20, Height = 14, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var hover = new Border
            {
                Tag = "FighterSlotThumbHoverV168",
                Background = new SolidColorBrush(Color.FromArgb(0x88, 0x00, 0x00, 0x00)),
                CornerRadius = new CornerRadius(4),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Child = eye
            };
            thumbHost.Children.Add(hover);
            thumbHost.MouseEnter += (s, ev) => { hover.Visibility = Visibility.Visible; };
            thumbHost.MouseLeave += (s, ev) => { hover.Visibility = Visibility.Collapsed; };
            mid.Children.Add(thumbHost);
            stack.Children.Add(mid);

            if (nameEl != null)
            {
                var nt = nameEl as TextBlock;
                if (nt != null) { nt.TextWrapping = TextWrapping.Wrap; nt.TextTrimming = TextTrimming.None; nt.TextAlignment = TextAlignment.Center; }
                nameEl.HorizontalAlignment = HorizontalAlignment.Stretch;
                nameEl.Margin = new Thickness(0, 3, 0, 0);
                System.Windows.Automation.AutomationProperties.SetItemStatus(nameEl, "FighterSlotCardNameV168");
                stack.Children.Add(nameEl);
            }
            if (labelsPanel != null && labelsPanel.Children.Count > 0) stack.Children.Add(labels);
            // v1.6.9: action buttons in a clean bottom row below the mod name, wrapping when the column is narrow
            if (buttonsRow != null)
            {
                var wp = buttonsRow as WrapPanel;
                if (wp != null) { wp.Orientation = Orientation.Horizontal; wp.HorizontalAlignment = HorizontalAlignment.Center; }
                buttonsRow.HorizontalAlignment = HorizontalAlignment.Stretch;
                buttonsRow.Margin = new Thickness(0, 4, 0, 0);
                System.Windows.Automation.AutomationProperties.SetItemStatus(buttonsRow, "FighterSlotCardActionsV169");
                foreach (var b in FindButtonsV169(buttonsRow))
                {
                    b.Margin = new Thickness(1, 1, 1, 1);
                    b.Padding = new Thickness(5, 1, 5, 1);
                    b.MinWidth = 0;
                    b.FontSize = 10.5;
                }
                stack.Children.Add(buttonsRow);
            }
            outer.Children.Add(stack);
            if (!e.Enabled)
            {
                // v1.7.80: grey the card content; buttons/menu stay opaque and clickable.
                if (badgeEl != null) badgeEl.Opacity = 0.55;
                mid.Opacity = 0.55;
                if (nameEl != null) nameEl.Opacity = 0.55;
            }
            if (menuButton != null)
            {
                menuButton.HorizontalAlignment = HorizontalAlignment.Right;
                menuButton.VerticalAlignment = VerticalAlignment.Top;
                menuButton.Margin = new Thickness(0);
                menuButton.Padding = new Thickness(5, 0, 5, 0);
                menuButton.FontSize = 12;
                menuButton.MinWidth = 0;
                var overlay = new Grid();
                overlay.Children.Add(outer);
                overlay.Children.Add(menuButton);
                card.Child = overlay;
            }
            else card.Child = outer;
            FighterCardsBuiltV168++;

            var data = new FighterSlotDragDataV167 { Root = root, Fighter = fighter, Slot = slot, ModName = e.ModName, ModPath = e.ModPath, Enabled = e.Enabled };
            Point start = new Point();
            bool armed = false;
            card.PreviewMouseLeftButtonDown += (s, ev) =>
            {
                var src = ev.OriginalSource as DependencyObject;
                bool onButton = IsInsideV167(src, d => d is System.Windows.Controls.Primitives.ButtonBase, card);
                bool onThumb = IsInsideV167(src, d => ReferenceEquals(d, thumb), card);
                armed = !onButton && !onThumb;
                start = ev.GetPosition(card);
            };
            card.PreviewMouseLeftButtonUp += (s, ev) => { armed = false; };
            card.PreviewMouseMove += (s, ev) =>
            {
                if (!armed || ev.LeftButton != MouseButtonState.Pressed) return;
                var p = ev.GetPosition(card);
                if (Math.Abs(p.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                armed = false;
                Cursor dragCur = DragCursorHelperV170.GetDraggingCursor();
                DragGhostPreviewV170 ghost = null;
                try { ghost = new DragGhostPreviewV170(card, win, start, e.ModName); } catch { ghost = null; }
                DragGhostPreviewV170.ActiveDragGhostV170 = ghost;
                GiveFeedbackEventHandler fb = (fs, fe) =>
                {
                    // v1.7.0: always show the grabbing/dragging cursor icon and move the translucent ghost card with the cursor.
                    fe.UseDefaultCursors = false;
                    Mouse.SetCursor(dragCur);
                    if (ghost != null) ghost.UpdatePositionFromCursor();
                    fe.Handled = true;
                };
                QueryContinueDragEventHandler qcd = (qs, qe) =>
                {
                    if (ghost != null) ghost.UpdatePositionFromCursor();
                };
                card.GiveFeedback += fb;
                card.QueryContinueDrag += qcd;
                if (win != null)
                {
                    win.GiveFeedback += fb;
                    win.QueryContinueDrag += qcd;
                }
                FighterDragFeedbackCountV168++;
                try
                {
                    Mouse.OverrideCursor = dragCur;
                    DragDrop.DoDragDrop(card, new DataObject(FighterSlotsV167.DragFormat, data), DragDropEffects.Move);
                }
                catch { }
                finally
                {
                    try { DragGhostPreviewV170.ActiveDragGhostV170 = null; } catch { }
                    try { if (ghost != null) ghost.Dispose(); } catch { }
                    try { Mouse.OverrideCursor = null; } catch { }
                    try
                    {
                        card.GiveFeedback -= fb;
                        card.QueryContinueDrag -= qcd;
                        if (win != null)
                        {
                            win.GiveFeedback -= fb;
                            win.QueryContinueDrag -= qcd;
                        }
                        Mouse.SetCursor(null);
                    }
                    catch { }
                }
                try { HideAllDropOverlaysV167(win); } catch { }   // drag ended (dropped or cancelled)
            };
            return card;
        }

        // v1.7.0: Colored enable/disable toggle for Fighter Slots so enabled (emerald green) vs disabled (muted crimson)
        // state is immediately scannable at a glance while matching the dark-theme visual language.
        internal static Button StyleFighterSlotToggleV170(Button btn, bool enabled)
        {
            if (btn == null) return null;
            var bg = new SolidColorBrush(enabled ? Color.FromRgb(0x15, 0x5E, 0x3A) : Color.FromRgb(0x3A, 0x22, 0x29));
            var border = new SolidColorBrush(enabled ? Color.FromRgb(0x3D, 0xD6, 0x8C) : Color.FromRgb(0x8C, 0x4A, 0x58));
            var fg = new SolidColorBrush(enabled ? Color.FromRgb(0xE6, 0xFF, 0xF2) : Color.FromRgb(0xE8, 0xB4, 0xBE));
            var hoverBg = new SolidColorBrush(enabled ? Color.FromRgb(0x1D, 0x7A, 0x4C) : Color.FromRgb(0x4D, 0x2B, 0x35));
            var hoverBorder = new SolidColorBrush(enabled ? Color.FromRgb(0x6E, 0xEE, 0xB0) : Color.FromRgb(0xB8, 0x6A, 0x7A));
            bg.Freeze(); border.Freeze(); fg.Freeze(); hoverBg.Freeze(); hoverBorder.Freeze();

            btn.Tag = enabled ? "FighterSlotToggleEnabledV170" : "FighterSlotToggleDisabledV170";
            btn.ToolTip = enabled ? "Slot mod is enabled — click to disable" : "Slot mod is disabled — click to enable";
            btn.Background = bg;
            btn.BorderBrush = border;
            btn.Foreground = fg;
            btn.BorderThickness = new Thickness(1);
            btn.FontWeight = FontWeights.SemiBold;
            btn.Cursor = Cursors.Hand;

            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "slotToggleBd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var ht = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            ht.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "slotToggleBd"));
            ht.Setters.Add(new Setter(Border.BorderBrushProperty, hoverBorder, "slotToggleBd"));
            tpl.Triggers.Add(ht);
            btn.Template = tpl;
            return btn;
        }

        internal static void HideAllDropOverlaysV167(DependencyObject root)
        {
            if (root == null) return;
            var fe = root as FrameworkElement;
            string tag = fe != null ? fe.Tag as string : null;
            if (tag != null && tag.StartsWith("FighterSlotDropOverlayV167:", StringComparison.Ordinal)) fe.Visibility = Visibility.Collapsed;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) HideAllDropOverlaysV167(VisualTreeHelper.GetChild(root, i));
        }

        // Makes a slot cell a drop target.
        internal void AttachFighterSlotDropTargetV167(Window win, Border cell, string root, string fighter, string slot, TextBlock stateText, Action<string> setStatus, Action rebuild)
        {
            cell.AllowDrop = true;
            // v1.6.7: translucent blue "Drop here (cXX)" overlay, matching the app's blue drag-and-drop overlay style.
            var overlayText = new TextBlock
            {
                Text = "Drop here (" + slot + ")", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
            };
            var ovBg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            ovBg.GradientStops.Add(new GradientStop(Color.FromArgb(0x9A, 0x0A, 0x26, 0x52), 0.0));
            ovBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xA8, 0x10, 0x3D, 0x7A), 0.5));
            ovBg.GradientStops.Add(new GradientStop(Color.FromArgb(0x9A, 0x0A, 0x26, 0x52), 1.0));
            var overlay = new Border
            {
                Tag = "FighterSlotDropOverlayV167:" + slot,
                Background = ovBg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x52, 0xC4, 0xFF)),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(6),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,   // never becomes the drag target itself -> no DragLeave flicker
                Child = overlayText
            };
            var existing = cell.Child;
            if (!(existing is Grid && Equals(((FrameworkElement)existing).Tag, "FighterSlotCellHostV167")))
            {
                var hostGrid = new Grid { Tag = "FighterSlotCellHostV167" };
                cell.Child = null;
                if (existing != null) hostGrid.Children.Add(existing);
                hostGrid.Children.Add(overlay);
                cell.Child = hostGrid;
            }
            Brush origBorder = cell.BorderBrush;
            Thickness origThick = cell.BorderThickness;
            var hi = new SolidColorBrush(Color.FromRgb(0x5B, 0x8C, 0xFF));
            Func<DragEventArgs, FighterSlotDragDataV167> get = ev =>
            {
                try { return ev.Data != null && ev.Data.GetDataPresent(FighterSlotsV167.DragFormat) ? ev.Data.GetData(FighterSlotsV167.DragFormat) as FighterSlotDragDataV167 : null; }
                catch { return null; }
            };
            DragEventHandler over = (s, ev) =>
            {
                var d = get(ev);
                bool ok = d != null && string.Equals(d.Fighter, fighter, StringComparison.OrdinalIgnoreCase) && !string.Equals(d.Slot, slot, StringComparison.OrdinalIgnoreCase);
                ev.Effects = ok ? DragDropEffects.Move : DragDropEffects.None;
                if (ok) { cell.BorderBrush = hi; cell.BorderThickness = new Thickness(2); overlay.Visibility = Visibility.Visible; }
                else overlay.Visibility = Visibility.Collapsed;
                ev.Handled = true;
            };
            DragEventHandler overAny = (s, ev) =>
            {
                if (DragGhostPreviewV170.ActiveDragGhostV170 != null) DragGhostPreviewV170.ActiveDragGhostV170.UpdatePositionFromCursor();
                // v1.6.8: any slot cell accepts the dragged card's format with Move, so the cursor stays a hand / move cursor
                // (never the stop icon), even over the card's own slot. The drop handler ignores same-slot / other-fighter drops.
                if (get(ev) == null) return;
                ev.Effects = DragDropEffects.Move;
                ev.Handled = true;
                over(s, ev);
                ev.Effects = DragDropEffects.Move;
                ev.Handled = true;
            };
            cell.PreviewDragEnter += overAny;
            FighterDropTargetsWiredV168++;
            cell.PreviewDragOver += overAny;
            cell.DragEnter += over;
            cell.DragOver += over;
            cell.DragLeave += (s, ev) => { cell.BorderBrush = origBorder; cell.BorderThickness = origThick; overlay.Visibility = Visibility.Collapsed; };
            cell.Drop += (s, ev) =>
            {
                cell.BorderBrush = origBorder; cell.BorderThickness = origThick;
                overlay.Visibility = Visibility.Collapsed;
                ev.Handled = true;
                var d = get(ev);
                if (d == null || string.Equals(d.Slot, slot, StringComparison.OrdinalIgnoreCase)) return;
                if (!string.Equals(d.Fighter, fighter, StringComparison.OrdinalIgnoreCase)) return;
                // v1.6.8: run the move asynchronously behind the inline progress bar.
                var dd = d; string tslot = slot;
                RunFighterSlotWorkV168(win, "Moving " + dd.ModName + " from " + dd.Slot + " \u2192 " + tslot + "\u2026",
                    () => PerformFighterSlotDropV167(win, root, dd, tslot, null, null, false,
                        phase => { try { win.Dispatcher.BeginInvoke(new Action(() => SetFighterSlotProgressV168(win, true, "Moving " + dd.ModName + " from " + dd.Slot + " \u2192 " + tslot + " \u2014 " + phase))); } catch { } }),
                    msg =>
                    {
                        if (setStatus != null) setStatus(msg);
                        if (rebuild != null) rebuild();
                        if (msg == null || !msg.StartsWith("Moved ", StringComparison.Ordinal)) return;
                        var enabled = FighterSlotsV167.EnabledInSlot(root, dd.Fighter, tslot);
                        bool movedEnabled = enabled.Any(x => string.Equals(x.ModPath, dd.ModPath, StringComparison.OrdinalIgnoreCase));
                        if (enabled.Count >= 2 && movedEnabled)
                            ShowSlotConflictDialogV167(win, root, dd, tslot, enabled, setStatus, rebuild);
                    },
                    ex => { if (setStatus != null) setStatus("Move failed: " + ex.Message); });
            };
        }


        // ---------------- v1.6.8: progress bar for slot moves / swaps + Wi-Fi Unsafe warning for extra slots ----------------
        readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, StackPanel> fighterProgressPanelsV168 = new System.Runtime.CompilerServices.ConditionalWeakTable<Window, StackPanel>();
        public static int FighterSlotProgressShownCountV168;
        public static bool FighterSlotProgressLastActiveV168;
        public static int FighterSlotWorkDelayMsForTestV168;
        public static string ExtraSlotWarnChoiceForTestV168;   // "add" | "cancel" | null (show dialog)
        public static int ExtraSlotWarningsShownV168;
        public static Window LastExtraSlotWarningForTestV168;
        public static int ExtraSlotRemoveRefusalsV168;

        // "move" | "delete" | "cancel" | null (show dialog). Target slot for "move" from ExtraSlotOccupiedTargetForTestV168.
        public static string ExtraSlotOccupiedChoiceForTestV168;
        public static string ExtraSlotOccupiedTargetForTestV168;
        public static int ExtraSlotOccupiedDialogsShownV168;
        public static Window LastExtraSlotOccupiedDialogForTestV168;

        internal void ShowOccupiedExtraSlotDialogV168(Window owner, string fighter, string slot, List<FighterSlotEntryV1514> mods, List<string> targets, out string choice, out string target)
        {
            ExtraSlotOccupiedDialogsShownV168++;
            string chosen = "cancel", chosenTarget = targets.Count > 0 ? targets[0] : "c00";
            var w = new Window
            {
                Title = "Remove extra slot " + slot, Width = 560, SizeToContent = SizeToContent.Height, Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)), Tag = "ExtraSlotOccupiedDialogV168", ResizeMode = ResizeMode.NoResize
            };
            var sp = new StackPanel { Margin = new Thickness(16) };
            var title = ToolTextV1514("\u26a0 Extra slot " + slot + " still contains " + mods.Count + " mod(s)", 15, new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x4A)));
            title.FontWeight = FontWeights.Bold;
            sp.Children.Add(title);
            foreach (var m in mods)
            {
                var t = ToolTextV1514((m.Enabled ? "[ENABLED] " : "[DISABLED] ") + m.ModName, 12.5, m.Enabled ? Brushes.White : Brushes.Gray);
                t.TextWrapping = TextWrapping.Wrap;
                sp.Children.Add(t);
            }
            var note = ToolTextV1514("Move the mod(s) to another slot, or delete them, before this extra slot can be removed. Deleted mods are moved to the app's backups folder.", 12, Brushes.LightGray);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(note);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            row.Children.Add(ToolTextV1514("Target slot:", 12.5));
            var cb = new ComboBox { Tag = "ExtraSlotOccupiedTargetV168", Width = 110, Margin = new Thickness(8, 0, 0, 0) };
            foreach (var t in targets) cb.Items.Add(t);
            cb.SelectedIndex = 0;
            row.Children.Add(cb);
            sp.Children.Add(row);
            var btns = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
            var bMove = ToolBtnV1514("Move to Selected Slot & Remove", () => { chosen = "move"; chosenTarget = Convert.ToString(cb.SelectedItem); try { w.Close(); } catch { } });
            bMove.Tag = "ExtraSlotOccupiedMoveV168";
            var bDel = ToolBtnV1514("Delete Mod(s) & Remove Slot", () => { chosen = "delete"; try { w.Close(); } catch { } });
            bDel.Tag = "ExtraSlotOccupiedDeleteV168";
            bDel.Background = new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C));
            bDel.Foreground = Brushes.White;
            var bCancel = ToolBtnV1514("Cancel", () => { chosen = "cancel"; try { w.Close(); } catch { } });
            bCancel.Tag = "ExtraSlotOccupiedCancelV168";
            btns.Children.Add(bMove); btns.Children.Add(bDel); btns.Children.Add(bCancel);
            sp.Children.Add(btns);
            w.Content = sp;
            LastExtraSlotOccupiedDialogForTestV168 = w;
            if (ExtraSlotOccupiedChoiceForTestV168 != null)
            {
                chosen = ExtraSlotOccupiedChoiceForTestV168;
                if (!string.IsNullOrEmpty(ExtraSlotOccupiedTargetForTestV168)) chosenTarget = ExtraSlotOccupiedTargetForTestV168;
            }
            else if (Program.SelfTestRunV1422) chosen = "cancel";   // never block a self-test on a modal
            else if (owner != null && owner.IsVisible) w.ShowDialog(); else w.Show();
            choice = chosen; target = chosenTarget;
        }

        public static string ExtraSlotRemoveConfirmForTestV168;   // "remove" | "cancel" | null (show dialog)
        public static int ExtraSlotRemoveConfirmsShownV168;
        public static Window LastExtraSlotRemoveConfirmForTestV168;

        internal bool ConfirmRemoveExtraSlotV168(Window owner, string slot)
        {
            ExtraSlotRemoveConfirmsShownV168++;
            var w = new Window
            {
                Title = "Remove extra slot " + slot, Width = 440, SizeToContent = SizeToContent.Height, Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)), Tag = "ExtraSlotRemoveConfirmV168", ResizeMode = ResizeMode.NoResize
            };
            var sp = new StackPanel { Margin = new Thickness(16) };
            var q = ToolTextV1514("Are you sure you want to remove extra slot " + slot + "?", 14, Brushes.White);
            q.FontWeight = FontWeights.SemiBold; q.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(q);
            var note = ToolTextV1514("Only empty extra slots can be removed. No SD card files are deleted.", 12, Brushes.LightGray);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(note);
            bool result = false;
            var btns = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
            var bRm = ToolBtnV1514("Remove Slot", () => { result = true; try { w.Close(); } catch { } });
            bRm.Tag = "ExtraSlotRemoveConfirmRemoveV168";
            var bCancel = ToolBtnV1514("Cancel", () => { result = false; try { w.Close(); } catch { } });
            bCancel.Tag = "ExtraSlotRemoveConfirmCancelV168";
            btns.Children.Add(bRm); btns.Children.Add(bCancel);
            sp.Children.Add(btns);
            w.Content = sp;
            LastExtraSlotRemoveConfirmForTestV168 = w;
            if (ExtraSlotRemoveConfirmForTestV168 != null) return ExtraSlotRemoveConfirmForTestV168 == "remove";
            if (Program.SelfTestRunV1422) return true;   // never block a self-test on a modal
            if (owner != null && owner.IsVisible) w.ShowDialog(); else w.Show();
            return result;
        }

        internal void SetFighterSlotProgressV168(Window win, bool on, string text)
        {
            try
            {
                StackPanel p;
                if (win == null || !fighterProgressPanelsV168.TryGetValue(win, out p) || p == null) return;
                var lbl = p.Children.OfType<TextBlock>().FirstOrDefault();
                if (lbl != null && text != null)
                {
                    lbl.Text = text;
                    lbl.Foreground = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9));
                    lbl.FontWeight = FontWeights.Normal;
                    lbl.FontSize = 12;
                }
                var bar = p.Children.OfType<ProgressBar>().FirstOrDefault();
                if (bar != null && on)
                {
                    bar.IsIndeterminate = true;
                    bar.Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                }
                p.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                if (on) { FighterSlotProgressShownCountV168++; FighterSlotProgressLastActiveV168 = true; }
            }
            catch { }
        }

        // v1.7.10: failed slot work leaves the progress panel up, red, saying why.
        internal void SetFighterSlotProgressErrorV1710(Window win, string text)
        {
            try
            {
                StackPanel p;
                if (win == null || !fighterProgressPanelsV168.TryGetValue(win, out p) || p == null) return;
                var lbl = p.Children.OfType<TextBlock>().FirstOrDefault();
                if (lbl != null)
                {
                    lbl.Text = text ?? "";
                    lbl.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x4D));
                    lbl.FontWeight = FontWeights.Bold;
                    lbl.FontSize = 14;
                    lbl.TextWrapping = TextWrapping.Wrap;
                }
                var bar = p.Children.OfType<ProgressBar>().FirstOrDefault();
                if (bar != null)
                {
                    bar.IsIndeterminate = false;
                    bar.Value = bar.Maximum;
                    bar.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x4D));
                }
                p.Visibility = Visibility.Visible;
                FighterSlotProgressLastActiveV168 = true;
            }
            catch { }
        }

        // Runs SD-writing slot work on a background thread, showing the inline progress bar; done/failed run on the UI thread.
        internal void RunFighterSlotWorkV168<T>(Window win, string text, Func<T> work, Action<T> done, Action<Exception> failed)
        {
            if (EmulatorModeV200.On && !ConfirmEmulatorWriteV200(text)) return;   // v2.0.0
            SetFighterSlotProgressV168(win, true, text);
            BeginSdWriteOperationV162(text);
            int released = 0;
            Action release = () => { if (System.Threading.Interlocked.Exchange(ref released, 1) == 0) try { Dispatcher.BeginInvoke(new Action(() => { try { EndSdWriteOperationV162(); } catch { } })); } catch { } };
            int delay = FighterSlotWorkDelayMsForTestV168;
            RunToolWorkAsyncV162(win, () => { try { if (delay > 0) System.Threading.Thread.Sleep(delay); return work(); } finally { release(); } },
                res =>
                {
                    release();
                    string resMsg = res as string;
                    if (resMsg != null && (resMsg.IndexOf("WARNING", StringComparison.Ordinal) >= 0
                        || resMsg.IndexOf("Could not", StringComparison.OrdinalIgnoreCase) >= 0
                        || resMsg.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0))
                        SetFighterSlotProgressErrorV1710(win, resMsg);
                    else
                        SetFighterSlotProgressV168(win, false, null);
                    if (done != null) done(res);
                },
                ex => { release(); SetFighterSlotProgressErrorV1710(win, "Failed: " + ex.Message); if (failed != null) failed(ex); });
        }

        // Returns true if the extra slot may be added.
        internal bool ConfirmAddExtraSlotV168(Window owner)
        {
            ExtraSlotWarningsShownV168++;
            var w = new Window
            {
                Title = "Wi-Fi Unsafe \u2014 Extra Slot", Width = 540, SizeToContent = SizeToContent.Height, Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)), Tag = "ExtraSlotWifiUnsafeWarningV168", ResizeMode = ResizeMode.NoResize
            };
            var sp = new StackPanel { Margin = new Thickness(16) };
            var title = ToolTextV1514("\u26a0 Extra slots (c08+) are Wi-Fi Unsafe", 15, new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x4A)));
            title.FontWeight = FontWeights.Bold;
            sp.Children.Add(title);
            var msg = ToolTextV1514("Adding and using extra costume slots c08 and above is Wi-Fi unsafe. If you pick a c08+ slot online, opponents who do not have matching extra slots can desync or crash. Extra slots also need extra-slot support, such as config.json \"new-dir-infos\" entries or ui_chara_db edits. Stick to c00\u2013c07 for Wi-Fi-safe play.", 12.5, Brushes.White);
            msg.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(msg);
            bool result = false;
            var btns = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
            var bAdd = ToolBtnV1514("Add Extra Slot Anyway", () => { result = true; try { w.Close(); } catch { } });
            bAdd.Tag = "ExtraSlotWarnAddAnywayV168";
            var bCancel = ToolBtnV1514("Cancel", () => { result = false; try { w.Close(); } catch { } });
            bCancel.Tag = "ExtraSlotWarnCancelV168";
            btns.Children.Add(bAdd); btns.Children.Add(bCancel);
            sp.Children.Add(btns);
            w.Content = sp;
            LastExtraSlotWarningForTestV168 = w;
            if (ExtraSlotWarnChoiceForTestV168 != null) return ExtraSlotWarnChoiceForTestV168 == "add";
            if (owner != null && owner.IsVisible) w.ShowDialog(); else w.Show();
            return result;
        }

        internal string PerformFighterSlotDropV167(Window win, string root, FighterSlotDragDataV167 d, string targetSlot, Action<string> setStatus, Action rebuild, bool showDialog, Action<string> progress = null)
        {
            var entry = FighterSlotsV1514.ScanAll(root).FirstOrDefault(x =>
                string.Equals(x.ModPath, d.ModPath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Fighter, d.Fighter, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Slot, d.Slot, StringComparison.OrdinalIgnoreCase));
            if (entry == null) { if (setStatus != null) setStatus("The dragged mod is no longer in " + d.Slot + "."); return "missing"; }
            string msg = "";
            SdWriteGuardV162("Moving fighter slot mod", () => { msg = FighterSlotsV167.MoveModToSlot(root, entry, targetSlot, progress); });
            if (setStatus != null) setStatus(msg);
            if (rebuild != null) rebuild();
            if (!msg.StartsWith("Moved ", StringComparison.Ordinal)) return msg;
            var enabled = FighterSlotsV167.EnabledInSlot(root, d.Fighter, targetSlot);
            bool movedEnabled = enabled.Any(x => string.Equals(x.ModPath, d.ModPath, StringComparison.OrdinalIgnoreCase));
            if (enabled.Count >= 2 && movedEnabled && showDialog)
                ShowSlotConflictDialogV167(win, root, d, targetSlot, enabled, setStatus, rebuild);
            return msg;
        }

        internal Window ShowSlotConflictDialogV167(Window owner, string root, FighterSlotDragDataV167 moved, string slot, List<FighterSlotEntryV1514> enabled, Action<string> setStatus, Action rebuild)
        {
            SlotConflictDialogsShownV167++;
            var others = enabled.Where(x => !string.Equals(x.ModPath, moved.ModPath, StringComparison.OrdinalIgnoreCase)).ToList();
            var w = new Window
            {
                Title = "Slot conflict — " + slot,
                Width = 520, SizeToContent = SizeToContent.Height, Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)), Tag = "FighterSlotConflictDialogV167",
                ResizeMode = ResizeMode.NoResize
            };
            var sp = new StackPanel { Margin = new Thickness(16) };
            var title = ToolTextV1514("⚠ Conflict (" + enabled.Count + " enabled) in " + FighterSlotsV1514.DisplayName(moved.Fighter) + " " + slot, 15, new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x4A)));
            title.FontWeight = FontWeights.Bold;
            sp.Children.Add(title);
            sp.Children.Add(ToolTextV1514("Multiple mods are enabled in slot " + slot + ": " + string.Join(", ", enabled.Select(x => x.ModName).ToArray()) + ". One of them needs to be disabled to avoid a conflict in the active ARCropolis workspace.", 12.5, Brushes.White));
            var btns = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            Action<string> apply = choice =>
            {
                if (choice == "others" || choice == "moved")
                {
                    var targets = choice == "others" ? others : enabled.Where(x => string.Equals(x.ModPath, moved.ModPath, StringComparison.OrdinalIgnoreCase)).ToList();
                    var msgs = new List<string>();
                    SdWriteGuardV162("Disabling conflicting fighter slot mod", () => { foreach (var t in targets) msgs.Add(FighterSlotsV1514.SetEnabled(t, false, root)); }); PublishExternalV2121(root, "toggle", System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(targets, t => t.ModName)));
                    if (setStatus != null) setStatus(string.Join(" ", msgs.ToArray()));
                    if (rebuild != null) rebuild();
                }
                try { w.Close(); } catch { }
            };
            var bOthers = ToolBtnV1514(others.Count == 1 ? "Disable " + others[0].ModName : "Disable the other " + others.Count + " mod(s)", () => apply("others"));
            bOthers.Tag = "SlotConflictDisableOthersV167";
            var bMoved = ToolBtnV1514("Disable moved mod (" + moved.ModName + ")", () => apply("moved"));
            bMoved.Tag = "SlotConflictDisableMovedV167";
            var bKeep = ToolBtnV1514("Keep both", () => apply("keep"));
            bKeep.Tag = "SlotConflictKeepBothV167";
            btns.Children.Add(bOthers); btns.Children.Add(bMoved); btns.Children.Add(bKeep);
            sp.Children.Add(btns);
            w.Content = sp;
            LastSlotConflictDialogForTestV167 = w;
            if (SlotConflictChoiceForTestV167 != null) return w;   // tests inspect / invoke the dialog themselves
            if (owner != null && owner.IsVisible) w.ShowDialog(); else w.Show();
            return w;
        }
    }
    
    // ---------- v1.6.7: extra character slots (c08+) ----------
    public static class ExtraSlotsV167
    {
        public static readonly string[] ExtraSlotPlugins = { "libcs_manager.nro", "libone_slot_eff.nro", "libparam_config.nro", "libsmashline_hook.nro", "libcss_slot.nro", "libslot_manager.nro" };

        public static int SlotIndex(string slot)
        {
            if (string.IsNullOrEmpty(slot) || slot[0] != 'c') return -1;
            int n; return int.TryParse(slot.Substring(1), out n) ? n : -1;
        }
        public static bool IsExtra(string slot) { return SlotIndex(slot) >= 8; }
        public static string SlotName(int i) { return "c" + i.ToString("D2"); }

        // Skyline plugins that add / manage extra costume slots (enabled or temporarily disabled).
        public static List<string> DetectExtraSlotPlugins(string root)
        {
            var found = new List<string>();
            try
            {
                string contents = Path.Combine(root ?? "", "atmosphere", "contents");
                if (!Directory.Exists(contents)) return found;
                foreach (var title in Directory.GetDirectories(contents))
                {
                    string plug = Path.Combine(title, "romfs", "skyline", "plugins");
                    if (!Directory.Exists(plug)) continue;
                    foreach (var f in Directory.GetFiles(plug, "*.nro", SearchOption.AllDirectories))
                    {
                        string n = Path.GetFileName(f).ToLowerInvariant();
                        if (ExtraSlotPlugins.Contains(n) && !found.Contains(n)) found.Add(n);
                    }
                }
            }
            catch { }
            return found;
        }

        // Slots >= c08 referenced by config.json (new-dir-infos / share-to-added etc.) of a mod for a fighter,
        // even when no folder with that name exists.
        public static List<string> ConfigSlots(string modPath, string fighter)
        {
            var res = new List<string>();
            try
            {
                string cfg = Path.Combine(modPath ?? "", "config.json");
                if (!File.Exists(cfg)) return res;
                string txt = File.ReadAllText(cfg);
                foreach (Match m in Regex.Matches(txt, @"fighter[/\\]+([a-z0-9_]+)[/\\]+[^""]*?[/\\](c\d{2,3})(?=[/\\""]|$)", RegexOptions.IgnoreCase))
                {
                    if (!string.Equals(m.Groups[1].Value, fighter, StringComparison.OrdinalIgnoreCase)) continue;
                    string s = m.Groups[2].Value.ToLowerInvariant();
                    if (IsExtra(s) && !res.Contains(s)) res.Add(s);
                }
                foreach (Match m in Regex.Matches(txt, @"""(?:slot|costume)""\s*:\s*""?(c?\d{1,3})""?", RegexOptions.IgnoreCase))
                {
                    string v = m.Groups[1].Value.ToLowerInvariant();
                    int n; if (!int.TryParse(v.TrimStart('c'), out n) || n < 8) continue;
                    string s = SlotName(n);
                    if (!res.Contains(s)) res.Add(s);
                }
            }
            catch { }
            return res;
        }

        public static List<string> ExtraSlotsFor(string root, List<FighterSlotEntryV1514> all, string fighter)
        {
            var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in all ?? new List<FighterSlotEntryV1514>())
                if (string.Equals(e.Fighter, fighter, StringComparison.OrdinalIgnoreCase) && IsExtra(e.Slot)) set.Add(e.Slot.ToLowerInvariant());
            var mods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in all ?? new List<FighterSlotEntryV1514>()) mods.Add(e.ModPath);
            foreach (var baseDir in new[] { Path.Combine(root ?? "", "ultimate", "mods"), Path.Combine(root ?? "", "ultimate", "disabled_mods") })
            {
                try { if (Directory.Exists(baseDir)) foreach (var d in Directory.GetDirectories(baseDir)) mods.Add(d); } catch { }
            }
            foreach (var m in mods) foreach (var s in ConfigSlots(m, fighter)) set.Add(s);
            return set.ToList();
        }
    }
}
