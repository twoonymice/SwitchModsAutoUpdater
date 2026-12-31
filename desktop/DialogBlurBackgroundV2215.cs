// v2.2.15 (Eric): Heavily Gaussian-blurred static background for every window except MainWindow.
// Copies the static embedded background JPEG of the page the window was opened from (Switch or Smash),
// uses the exact same opacity (UiPrefsV166.BgArtworkOpacity), has zero animated effects, caches the
// static source, leaves button opacity untouched, and keeps text crisp and readable.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    // v2.2.16: measures as 0x0 (so it never affects a window's SizeToContent size) and arranges its child
    // centered, scaled uniformly to fill the panel (even crop on opposite edges).
    public sealed class CenterFillPanelV2216 : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement c in InternalChildren)
                if (c != null) c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return new Size(0, 0);
        }

        public static Rect CenterFillRect(Size natural, Size final)
        {
            if (natural.Width <= 0 || natural.Height <= 0 || final.Width <= 0 || final.Height <= 0) return new Rect(final);
            double scale = Math.Max(final.Width / natural.Width, final.Height / natural.Height);
            double aw = natural.Width * scale, ah = natural.Height * scale;
            return new Rect((final.Width - aw) / 2, (final.Height - ah) / 2, aw, ah);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (UIElement c in InternalChildren)
            {
                if (c == null) continue;
                var fe = c as FrameworkElement;
                Size nat = c.DesiredSize;   // DesiredSize already includes the child's margin
                c.Arrange(CenterFillRect(nat, finalSize));
            }
            return finalSize;
        }
    }

    public static class DialogBlurBackgroundV2215
    {
        public const string HostTag = "DialogBlurHostV2215";
        public const string BlurImageTag = "DialogBlurImageV2215";
        public const double BlurRadius = 36.0;

        static readonly DependencyProperty PageBgNameProperty = DependencyProperty.RegisterAttached(
            "PageBgNameV2215", typeof(string), typeof(DialogBlurBackgroundV2215), new PropertyMetadata(null));

        static readonly Dictionary<string, BitmapSource> StaticBgCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        static readonly List<WeakReference> BlurImages = new List<WeakReference>();

        public static string GetPageBgName(Window w)
        {
            return w != null ? (w.GetValue(PageBgNameProperty) as string) : null;
        }

        // Determines which static page background ("bg_smash_mods.jpg" or "bg_switch_mods.jpg") belongs to this dialog.
        public static string ResolveOwnerBackgroundName(Window w)
        {
            if (w == null) return UiPrefsV166.LastPage == "smash" ? "bg_smash_mods.jpg" : "bg_switch_mods.jpg";
            // Walk Owner chain: inherit from a parent dialog if nested, or read MainWindow's active page.
            Window cur = w.Owner;
            int guard = 0;
            while (cur != null && guard++ < 8)
            {
                var mw = cur as MainWindow;
                if (mw != null)
                {
                    string ab = mw.ActiveBackgroundForTest;
                    if (!string.IsNullOrEmpty(ab)) return ab;
                    break;
                }
                string inherited = GetPageBgName(cur);
                if (!string.IsNullOrEmpty(inherited)) return inherited;
                cur = cur.Owner;
            }
            try
            {
                if (Application.Current != null)
                {
                    var mw = Application.Current.MainWindow as MainWindow;
                    if (mw != null && !string.IsNullOrEmpty(mw.ActiveBackgroundForTest))
                        return mw.ActiveBackgroundForTest;
                }
            }
            catch { }
            return UiPrefsV166.LastPage == "smash" ? "bg_smash_mods.jpg" : "bg_switch_mods.jpg";
        }

        static BitmapSource LoadStaticBackground(string bgName)
        {
            if (string.IsNullOrEmpty(bgName)) bgName = "bg_switch_mods.jpg";
            lock (StaticBgCache)
            {
                BitmapSource cached;
                if (StaticBgCache.TryGetValue(bgName, out cached)) return cached;
            }
            BitmapSource bmp = null;
            try { bmp = MainWindow.LoadEmbeddedImage(bgName); } catch { }
            if (bmp != null)
            {
                lock (StaticBgCache) StaticBgCache[bgName] = bmp;
            }
            return bmp;
        }

        static bool IsDarkCanvasBrush(Brush b, out Color col)
        {
            col = Color.FromRgb(0x14, 0x18, 0x21);
            var sc = b as SolidColorBrush;
            if (sc == null) return false;
            col = sc.Color;
            // Opaque dark window/canvas background (e.g. #141821, #181C26, #11151E, #0F131B, #161B26).
            return col.A == 255 && col.R <= 42 && col.G <= 48 && col.B <= 64;
        }

        // Softens only opaque dark structural container backgrounds (never buttons, text inputs, or controls)
        // so the blurred background image shows through at BgArtworkOpacity while keeping text readable.
        static void SoftenStructuralBackgrounds(DependencyObject root, int depth)
        {
            if (root == null || depth > 3) return;
            if (root is Button || root is System.Windows.Controls.Primitives.ButtonBase ||
                root is TextBox || root is PasswordBox || root is ComboBox || root is CheckBox ||
                root is ListBox || root is DataGrid)
                return;

            var panel = root as Panel;
            if (panel != null)
            {
                Color c;
                if (IsDarkCanvasBrush(panel.Background, out c))
                    panel.Background = depth == 0 ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(165, c.R, c.G, c.B));
                foreach (UIElement child in panel.Children)
                    SoftenStructuralBackgrounds(child, depth + 1);
                return;
            }

            var border = root as Border;
            if (border != null)
            {
                Color c;
                if (IsDarkCanvasBrush(border.Background, out c))
                    border.Background = new SolidColorBrush(Color.FromArgb(depth == 0 ? (byte)150 : (byte)185, c.R, c.G, c.B));
                if (border.Child != null) SoftenStructuralBackgrounds(border.Child, depth + 1);
                return;
            }

            var tc = root as TabControl;
            if (tc != null)
            {
                Color c;
                if (IsDarkCanvasBrush(tc.Background, out c))
                    tc.Background = new SolidColorBrush(Color.FromArgb(155, c.R, c.G, c.B));
                return;
            }

            var sv = root as ScrollViewer;
            if (sv != null)
            {
                Color c;
                if (IsDarkCanvasBrush(sv.Background, out c))
                    sv.Background = Brushes.Transparent;
                var inner = sv.Content as DependencyObject;
                if (inner != null) SoftenStructuralBackgrounds(inner, depth + 1);
            }
        }

        public static void Apply(Window w)
        {
            if (w == null || w is MainWindow) return;
            if (Equals(w.Tag, "DragGhostPreviewWindowV170")) return;
            if (w.WindowStyle == WindowStyle.None && w.AllowsTransparency && !w.ShowActivated && !w.IsHitTestVisible && w.Topmost) return;

            var existingHost = w.Content as Grid;
            if (existingHost != null && Equals(existingHost.Tag, HostTag)) return;

            var origContent = w.Content as UIElement;
            if (origContent == null) return;

            string bgName = ResolveOwnerBackgroundName(w);
            w.SetValue(PageBgNameProperty, bgName);
            BitmapSource src = LoadStaticBackground(bgName);
            if (src == null) return;

            try
            {
                Brush baseBg = w.Background;
                if (baseBg == null || baseBg == Brushes.Transparent)
                    baseBg = new SolidColorBrush(Color.FromRgb(0x14, 0x18, 0x21));

                var blurImg = new Image
                {
                    Source = src,
                    Stretch = Stretch.UniformToFill,
                    IsHitTestVisible = false,
                    Opacity = UiPrefsV166.BgArtworkOpacity,
                    Margin = new Thickness(-44),
                    Tag = BlurImageTag,
                    Effect = new BlurEffect
                    {
                        Radius = BlurRadius,
                        KernelType = KernelType.Gaussian,
                        RenderingBias = RenderingBias.Quality
                    },
                    CacheMode = new BitmapCache()
                };
                RenderOptions.SetBitmapScalingMode(blurImg, BitmapScalingMode.LowQuality);

                // v2.2.16 (Eric): center the blurred background (uniform-to-fill, cropped evenly on both sides)
                // and never let the 1280x720 image inflate SizeToContent windows.
                blurImg.Stretch = Stretch.Fill;
                var clipLayer = new CenterFillPanelV2216
                {
                    ClipToBounds = true,
                    IsHitTestVisible = false
                };
                clipLayer.Children.Add(blurImg);

                // Detach original content before re-parenting into the blur host.
                w.Content = null;
                SoftenStructuralBackgrounds(origContent, 0);

                var host = new Grid
                {
                    Background = baseBg,
                    Tag = HostTag
                };
                host.Children.Add(clipLayer);
                host.Children.Add(origContent);
                w.Content = host;

                BlurImages.Add(new WeakReference(blurImg));
                w.Closed += (s, e) => { try { BlurImages.RemoveAll(r => !r.IsAlive); } catch { } };
            }
            catch { }
        }

        // Helpers so WindowWorkAreaV2214.EnsureScrollable wraps the inner dialog content instead of scrolling the background.
        public static FrameworkElement GetInnerContent(Window w)
        {
            if (w == null) return null;
            var host = w.Content as Grid;
            if (host != null && Equals(host.Tag, HostTag) && host.Children.Count >= 2)
                return host.Children[1] as FrameworkElement;
            return w.Content as FrameworkElement;
        }

        public static FrameworkElement DetachInnerContent(Window w)
        {
            if (w == null) return null;
            var host = w.Content as Grid;
            if (host != null && Equals(host.Tag, HostTag) && host.Children.Count >= 2)
            {
                var inner = host.Children[1] as FrameworkElement;
                host.Children.RemoveAt(1);
                return inner;
            }
            var fe = w.Content as FrameworkElement;
            w.Content = null;
            return fe;
        }

        public static void SetInnerContent(Window w, UIElement newContent)
        {
            if (w == null || newContent == null) return;
            var host = w.Content as Grid;
            if (host != null && Equals(host.Tag, HostTag))
            {
                while (host.Children.Count > 1) host.Children.RemoveAt(1);
                host.Children.Add(newContent);
            }
            else
            {
                w.Content = newContent;
            }
        }

        public static Image FindBlurImageForTest(Window w)
        {
            if (w == null) return null;
            var host = w.Content as Grid;
            if (host == null || !Equals(host.Tag, HostTag) || host.Children.Count < 1) return null;
            var clip = host.Children[0] as Panel;   // v2.2.16: CenterFillPanelV2216
            if (clip == null || clip.Children.Count < 1) return null;
            return clip.Children[0] as Image;
        }

        public static void RefreshOpacityAll()
        {
            double op = UiPrefsV166.BgArtworkOpacity;
            foreach (var r in BlurImages.ToArray())
            {
                var img = r.Target as Image;
                if (img != null) { try { img.Opacity = op; } catch { } }
            }
            BlurImages.RemoveAll(r => !r.IsAlive);
        }
    }
}
