// v1.8.7 (Eric): label thumbnails that came from the 1.8.6 owner/author PFP (avatar) fallback.
//   under the thumbnail: "Owner PFP" (regular gallery, compact gallery, Mod Menu header)
//   in the preview viewer: "Profile picture of <owner>" under the viewable image.
// Provenance is kept per bitmap instance (live fetch, memory cache) and persisted in the
// disk cache sidecar JSON ("ownerPfp" / "ownerName"), so cached loads are labeled too.
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class OwnerPfpLabelV187
    {
        public const string LabelText = "Owner PFP";
        public const string LabelTag = "OwnerPfpLabelV187";
        const string TipSuffix = "  \u2022  Owner PFP";

        sealed class Info
        {
            public string OwnerName = "";
        }

        static readonly object gate = new object();
        static readonly ConditionalWeakTable<BitmapSource, Info> byBitmap = new ConditionalWeakTable<BitmapSource, Info>();

        static readonly DependencyProperty LabelRefProperty = DependencyProperty.RegisterAttached(
            "OwnerPfpLabelRefV187", typeof(TextBlock), typeof(OwnerPfpLabelV187), new PropertyMetadata(null));

        public static void Mark(BitmapSource bmp, bool isOwnerPfp, string ownerName)
        {
            if (bmp == null) return;
            lock (gate)
            {
                byBitmap.Remove(bmp);
                if (isOwnerPfp) byBitmap.Add(bmp, new Info { OwnerName = (ownerName ?? "").Trim() });
            }
        }

        public static bool TryGet(ImageSource src, out string ownerName)
        {
            ownerName = "";
            var bmp = src as BitmapSource;
            if (bmp == null) return false;
            lock (gate)
            {
                Info i;
                if (!byBitmap.TryGetValue(bmp, out i) || i == null) return false;
                ownerName = i.OwnerName ?? "";
                return true;
            }
        }

        public static string ProfileCaption(string ownerName)
        {
            string o = (ownerName ?? "").Trim();
            return o.Length == 0 ? "Owner profile picture" : "Profile picture of " + o;
        }

        static string Esc(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        static string Field(string json, string field)
        {
            var m = Regex.Match(json ?? "", "\"" + field + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            return m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        // Sidecar JSON fragment appended by the disk cache writer.
        public static string SidecarFragment(BitmapSource bmp)
        {
            string owner;
            bool pfp = TryGet(bmp, out owner);
            return ",\"ownerPfp\":\"" + (pfp ? "1" : "0") + "\",\"ownerName\":\"" + Esc(pfp ? owner : "") + "\"";
        }

        // Disk cache hit: restore provenance recorded when the thumbnail was stored.
        public static void RestoreFromSidecar(string pngPath, BitmapSource bmp)
        {
            if (bmp == null || string.IsNullOrEmpty(pngPath)) return;
            try
            {
                string side = pngPath + ".json";
                if (!File.Exists(side)) { Mark(bmp, false, ""); return; }
                string json = File.ReadAllText(side);
                bool pfp = Field(json, "ownerPfp") == "1";
                Mark(bmp, pfp, pfp ? Field(json, "ownerName") : "");
            }
            catch { }
        }

        // Wraps a gallery / Mod Menu header thumbnail with the "Owner PFP" caption underneath.
        // The caption is Collapsed for every non-avatar thumbnail, so those cards keep their layout.
        public static FrameworkElement Wrap(Border thumb, bool compact)
        {
            if (thumb == null) return null;
            var col = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Top, Tag = "OwnerPfpThumbColumnV187" };
            var label = new TextBlock
            {
                Text = LabelText,
                Tag = LabelTag,
                FontSize = compact ? 8.5 : 9.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xB5)),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(thumb.Margin.Left, 1, thumb.Margin.Right, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            col.Children.Add(thumb);
            col.Children.Add(label);
            thumb.SetValue(LabelRefProperty, label);
            Sync(thumb);
            return col;
        }

        public static TextBlock LabelFor(Border thumb)
        {
            return thumb == null ? null : thumb.GetValue(LabelRefProperty) as TextBlock;
        }

        // Re-evaluates the caption and tooltip for the thumbnail's current image.
        public static void Sync(Border thumb)
        {
            if (thumb == null) return;
            try
            {
                var src = ExtractImageSource(thumb);
                string owner;
                bool pfp = TryGet(src, out owner);
                var label = LabelFor(thumb);
                if (label != null) label.Visibility = pfp ? Visibility.Visible : Visibility.Collapsed;
                string tip = thumb.ToolTip as string;
                if (tip == null) return;
                int at = tip.IndexOf(TipSuffix, StringComparison.Ordinal);
                if (at >= 0) tip = tip.Substring(0, at);
                if (pfp) tip = tip + TipSuffix + (owner.Length > 0 ? " (" + ProfileCaption(owner) + ")" : "");
                thumb.ToolTip = tip;
            }
            catch { }
        }

        public static ImageSource ExtractImageSource(Border box)
        {
            return ModThumbnailsV161.ExtractImageSource(box);
        }

        // Preview viewer: caption under the viewable image when the clicked thumbnail is an owner PFP.
        public static void ApplyLightbox(ImageLightboxDialog dlg, Border thumb)
        {
            if (dlg == null || thumb == null) return;
            try
            {
                string owner;
                if (TryGet(ExtractImageSource(thumb), out owner)) dlg.SetOwnerPfpCaptionV187(ProfileCaption(owner));
                else dlg.SetOwnerPfpCaptionV187("");
            }
            catch { }
        }
    }
}
