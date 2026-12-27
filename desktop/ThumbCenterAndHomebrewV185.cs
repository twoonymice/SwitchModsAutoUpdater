// v1.8.5: Atmosphère-bundled homebrew (Daybreak, Haze, Reboot to Payload) use their own
// embedded .nro ASET icon instead of the shared Atmosphère banner, and cropped thumbnails
// are center-cropped (WPF Image + UniformToFill draws from the top-left otherwise).
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class HomebrewNroThumbV185
    {
        // Returns the local .nro file for a Switch-page row when it exists on the local SD root.
        public static string FindLocalNro(string root, ComponentRow row)
        {
            try
            {
                if (string.IsNullOrEmpty(root) || row == null || !Directory.Exists(root)) return "";
                var rels = new List<string>();
                AddPaths(rels, row.SwitchPath);
                AddPaths(rels, row.TargetPath);
                foreach (string rel in rels)
                {
                    if (!rel.EndsWith(".nro", StringComparison.OrdinalIgnoreCase)) continue;
                    string p = Path.Combine(root, rel.TrimStart('/').Replace('/', '\\'));
                    if (File.Exists(p)) return p;
                }
                string cat = (row.Category ?? "").Trim();
                bool hb = cat == "Homebrew App" || rels.Count > 0 && HasNro(rels)
                    || (row.CatalogId ?? "").StartsWith("hb-", StringComparison.OrdinalIgnoreCase);
                if (!hb) return "";
                var names = new List<string>();
                foreach (string rel in rels)
                {
                    if (!rel.EndsWith(".nro", StringComparison.OrdinalIgnoreCase)) continue;
                    string n = Path.GetFileName(rel.Replace('/', '\\'));
                    if (n.Length > 0 && !names.Contains(n)) names.Add(n);
                }
                string id = (row.CatalogId ?? "").ToLowerInvariant();
                if (id == "hb-daybreak") names.Add("daybreak.nro");
                else if (id == "hb-haze") names.Add("haze.nro");
                else if (id == "hb-reboot-payload") names.Add("reboot_to_payload.nro");
                string comp = (row.Component ?? "").ToLowerInvariant();
                if (comp.StartsWith("daybreak")) AddUnique(names, "daybreak.nro");
                if (comp.StartsWith("haze")) AddUnique(names, "haze.nro");
                if (comp.StartsWith("reboot to payload")) AddUnique(names, "reboot_to_payload.nro");
                string slug = Slug(row.Component);
                if (slug.Length > 0) AddUnique(names, slug + ".nro");
                string switchDir = Path.Combine(root, "switch");
                foreach (string n in names)
                {
                    string stem = Path.GetFileNameWithoutExtension(n);
                    string[] cands = {
                        Path.Combine(switchDir, n),
                        Path.Combine(Path.Combine(switchDir, stem), n),
                        Path.Combine(Path.Combine(switchDir, "disabled"), n),
                        Path.Combine(Path.Combine(Path.Combine(switchDir, "disabled"), stem), n)
                    };
                    foreach (string c in cands) if (File.Exists(c)) return c;
                    // switch/<folder>/<name>.nro where the folder name differs from the file name.
                    try
                    {
                        if (Directory.Exists(switchDir))
                        {
                            foreach (string sub in Directory.GetDirectories(switchDir))
                            {
                                string c = Path.Combine(sub, n);
                                if (File.Exists(c)) return c;
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return "";
        }

        static void AddUnique(List<string> list, string s) { if (!list.Contains(s)) list.Add(s); }

        static bool HasNro(List<string> rels)
        {
            foreach (string r in rels) if (r.EndsWith(".nro", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void AddPaths(List<string> rels, string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            foreach (string part in raw.Split(','))
            {
                string p = part.Trim().Replace('\\', '/').Trim('/');
                if (p.Length > 0) rels.Add(p);
            }
        }

        static string Slug(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            int cut = n.IndexOf(" (custom", StringComparison.Ordinal);
            if (cut > 0) n = n.Substring(0, cut);
            var sb = new System.Text.StringBuilder();
            foreach (char ch in n)
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
                else if (ch == ' ' || ch == '-' || ch == '_') sb.Append('_');
            }
            return sb.ToString().Trim('_');
        }

        public static bool IsNroFile(string path)
        {
            try { return !string.IsNullOrEmpty(path) && path.EndsWith(".nro", StringComparison.OrdinalIgnoreCase) && File.Exists(path); }
            catch { return false; }
        }

        // App-specific embedded icon PNG for a local .nro file ("" when none).
        public static string OwnIconPng(string nroPath)
        {
            if (!IsNroFile(nroPath)) return "";
            try { return NroIconExtractorV17136.ResolveLocalNroIconAsPng(nroPath, 256) ?? ""; }
            catch { return ""; }
        }
    }

    public static class ThumbCenterCropV185
    {
        static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
            "HookedV185", typeof(bool), typeof(ThumbCenterCropV185), new PropertyMetadata(false));

        // WPF Image with Stretch.UniformToFill draws the scaled artwork from its top-left corner,
        // so overflow is clipped on the right/bottom only. Shift the rendering by half the overflow
        // on each axis so the crop is centered. Layout size is unchanged (no extra layout passes).
        public static void Center(Image img)
        {
            if (img == null) return;
            if (!(bool)img.GetValue(HookedProperty))
            {
                img.SetValue(HookedProperty, true);
                img.SizeChanged += delegate { ApplyShift(img); };
            }
            ApplyShift(img);
        }

        public static void CenterInBox(Border box)
        {
            if (box == null) return;
            var g = box.Child as Grid;
            if (g != null)
            {
                foreach (var child in g.Children)
                {
                    var im = child as Image;
                    if (im != null) Center(im);
                }
                return;
            }
            var direct = box.Child as Image;
            if (direct != null) Center(direct);
        }

        public static Point ShiftFor(double slotW, double slotH, double srcW, double srcH)
        {
            if (slotW <= 0 || slotH <= 0 || srcW <= 0 || srcH <= 0) return new Point(0, 0);
            double scale = Math.Max(slotW / srcW, slotH / srcH);
            double dx = (slotW - srcW * scale) / 2.0;
            double dy = (slotH - srcH * scale) / 2.0;
            if (dx > -0.01) dx = 0;
            if (dy > -0.01) dy = 0;
            return new Point(dx, dy);
        }

        public static void ApplyShift(Image img)
        {
            try
            {
                var src = img.Source as BitmapSource;
                if (src == null || img.Stretch != Stretch.UniformToFill) return;
                // The Image arranges itself to the scaled artwork size (larger than its slot on the
                // overflowing axis), so ActualWidth/ActualHeight are NOT the slot. Use the explicit
                // size when set (AdaptThumbBoxV17107), otherwise the parent slot's size.
                double w = !double.IsNaN(img.Width) && img.Width > 0 ? img.Width : 0;
                double h = !double.IsNaN(img.Height) && img.Height > 0 ? img.Height : 0;
                var slot = VisualTreeHelper.GetParent(img) as FrameworkElement;
                if (slot != null)
                {
                    if (w <= 0) w = slot.ActualWidth;
                    if (h <= 0) h = slot.ActualHeight;
                }
                if (w <= 0) w = img.ActualWidth;
                if (h <= 0) h = img.ActualHeight;
                Point s = ShiftFor(w, h, src.Width, src.Height);
                // A WPF Image clips its UniformToFill drawing to its own layout slot, so a
                // RenderTransform would slide the clipped drawing and leave an empty strip.
                // Paint the centered crop with an ImageBrush on a sibling Border instead and
                // hide the (still present, source-carrying) Image.
                PaintCenteredBrush(img, src, w, h, s.X != 0 || s.Y != 0);
                var tt = img.RenderTransform as TranslateTransform;
                if (tt != null) img.RenderTransform = Transform.Identity;
                return;
                if (s.X == 0 && s.Y == 0)
                {
                    if (tt != null) img.RenderTransform = Transform.Identity;
                    return;
                }
                if (tt == null || tt.IsFrozen)
                {
                    tt = new TranslateTransform();
                    img.RenderTransform = tt;
                }
                tt.X = s.X;
                tt.Y = s.Y;
            }
            catch { }
        }


        public const string BrushTagV185 = "ThumbCenterBrushV185";

        static void PaintCenteredBrush(Image img, BitmapSource src, double w, double h, bool cropped)
        {
            var panel = VisualTreeHelper.GetParent(img) as Panel;
            if (panel == null) return;
            Border layer = null;
            foreach (var ch in panel.Children)
            {
                var b = ch as Border;
                if (b != null && Convert.ToString(b.Tag) == BrushTagV185 && ReferenceEquals(b.DataContext, img)) { layer = b; break; }
            }
            if (!cropped)
            {
                if (layer != null) layer.Visibility = Visibility.Collapsed;
                img.Opacity = 1;
                return;
            }
            if (layer == null)
            {
                layer = new Border
                {
                    Tag = BrushTagV185,
                    DataContext = img,
                    IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                int idx = panel.Children.IndexOf(img);
                panel.Children.Insert(idx < 0 ? 0 : idx, layer);
            }
            var brush = layer.Background as ImageBrush;
            if (brush == null || !ReferenceEquals(brush.ImageSource, src))
            {
                brush = new ImageBrush(src)
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                };
                layer.Background = brush;
            }
            if (w > 0 && h > 0) { layer.Width = w; layer.Height = h; }
            layer.Visibility = Visibility.Visible;
            img.Opacity = 0;
        }

        // True when the centered ImageBrush layer is painting this image's crop.
        public static bool CenteredBrushActiveV185(Image img)
        {
            var panel = img != null ? VisualTreeHelper.GetParent(img) as Panel : null;
            if (panel == null) return false;
            foreach (var ch in panel.Children)
            {
                var b = ch as Border;
                if (b != null && Convert.ToString(b.Tag) == BrushTagV185 && ReferenceEquals(b.DataContext, img) && b.Visibility == Visibility.Visible)
                {
                    var ib = b.Background as ImageBrush;
                    return ib != null && ib.AlignmentX == AlignmentX.Center && ib.AlignmentY == AlignmentY.Center && ib.Stretch == Stretch.UniformToFill;
                }
            }
            return false;
        }

        public static Point CurrentShift(Image img)
        {
            try
            {
                var src = img != null ? img.Source as BitmapSource : null;
                if (src == null) return new Point(0, 0);
                double w = !double.IsNaN(img.Width) && img.Width > 0 ? img.Width : 0;
                double h = !double.IsNaN(img.Height) && img.Height > 0 ? img.Height : 0;
                var slot = VisualTreeHelper.GetParent(img) as FrameworkElement;
                if (slot != null)
                {
                    if (w <= 0) w = slot.ActualWidth;
                    if (h <= 0) h = slot.ActualHeight;
                }
                return ShiftFor(w, h, src.Width, src.Height);
            }
            catch { return new Point(0, 0); }
        }
    }
}
