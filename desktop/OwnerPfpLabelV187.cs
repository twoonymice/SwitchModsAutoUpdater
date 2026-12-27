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
                // v1.8.8: every thumbnail shows its short source label in the viewer (owner PFP keeps "Profile picture of <owner>").
                dlg.SetOwnerPfpCaptionV187(ThumbSourceLabelV188.ViewerLabel(thumb));
            }
            catch { }
        }
    }
}

// v1.8.8 (Eric): every thumbnail shows a short source label in the preview viewer, under the image.
// The "Owner PFP" caption under the gallery tile stays reserved for owner-PFP fallbacks (1.8.7).
namespace SwitchAutoUpdater
{
    public static class ThumbSourceLabelV188
    {
        public const string EmbeddedNroIcon = "Embedded .nro icon";
        public const string ModPreviewImage = "Mod preview image";
        public const string CharacterRender = "Smash mod character render";
        public const string StagePreview = "Smash mod stage preview";
        public const string UiArtwork = "Smash mod UI artwork";
        public const string ModArtwork = "Smash mod artwork";
        public const string GameBananaPreview = "GameBanana preview";
        public const string GitHubReadmeImage = "GitHub README image";
        public const string SitePreviewImage = "Site preview image";
        public const string SiteIcon = "Site icon";
        public const string Placeholder = "Placeholder";

        sealed class LabelInfo { public string Label = ""; }
        static readonly object gate = new object();
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, LabelInfo> byBitmap =
            new System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, LabelInfo>();

        public static void Set(BitmapSource bmp, string label)
        {
            if (bmp == null) return;
            lock (gate)
            {
                byBitmap.Remove(bmp);
                if (!string.IsNullOrEmpty(label)) byBitmap.Add(bmp, new LabelInfo { Label = label });
            }
        }

        public static string Get(ImageSource src)
        {
            var bmp = src as BitmapSource;
            if (bmp == null) return "";
            lock (gate)
            {
                LabelInfo i;
                return byBitmap.TryGetValue(bmp, out i) && i != null ? (i.Label ?? "") : "";
            }
        }

        // Local thumbnail file -> short source label.
        public static string FromLocalPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            // v1.8.10: layout.arc / font specimen thumbnails are hashed cache PNGs; their label is registered by generator.
            string generated1810 = LayoutArcThumbV1810.LabelForGeneratedPath(path);
            if (generated1810.Length > 0) return generated1810;
            string p = path.Replace('\\', '/').ToLowerInvariant();
            string file = Path.GetFileName(p);
            string stem = Path.GetFileNameWithoutExtension(file);
            if (file.StartsWith("nro_", StringComparison.Ordinal) || file.EndsWith(".nro", StringComparison.Ordinal)
                || p.IndexOf("/nro_", StringComparison.Ordinal) >= 0)
                return EmbeddedNroIcon;
            if (stem == "preview" || stem.StartsWith("preview_", StringComparison.Ordinal) || stem.StartsWith("preview-", StringComparison.Ordinal)
                || stem.StartsWith("preview.", StringComparison.Ordinal))
                return ModPreviewImage;
            if (stem.StartsWith("thumb", StringComparison.Ordinal) || stem.StartsWith("banner", StringComparison.Ordinal)
                || stem.StartsWith("cover", StringComparison.Ordinal) || stem.StartsWith("screenshot", StringComparison.Ordinal)
                || stem.StartsWith("showcase", StringComparison.Ordinal))
                return ModPreviewImage;
            bool selectScreen = p.IndexOf("chara_select", StringComparison.Ordinal) >= 0 || p.IndexOf("css_bg", StringComparison.Ordinal) >= 0;
            if (!selectScreen && (Regex.IsMatch(p, @"(^|/)chara_[0-9]+(/|$)") || Regex.IsMatch(stem, @"^chara_[0-9]+_")
                || p.IndexOf("/ui/replace/chara/", StringComparison.Ordinal) >= 0 || p.IndexOf("/ui/replace_patch/chara/", StringComparison.Ordinal) >= 0))
                return CharacterRender;
            if (Regex.IsMatch(p, @"(^|/)stage_[0-9]+(/|$)") || Regex.IsMatch(stem, @"^stage_[0-9]+_") || stem.StartsWith("stage_", StringComparison.Ordinal)
                || p.IndexOf("ui_stage", StringComparison.Ordinal) >= 0
                || p.IndexOf("/ui/replace/stage/", StringComparison.Ordinal) >= 0 || p.IndexOf("/ui/replace_patch/stage/", StringComparison.Ordinal) >= 0)
                return StagePreview;
            if (p.IndexOf("/ui/", StringComparison.Ordinal) >= 0 || p.StartsWith("ui/", StringComparison.Ordinal))
                return UiArtwork;
            if (p.IndexOf("/preview/", StringComparison.Ordinal) >= 0 || p.IndexOf("/previews/", StringComparison.Ordinal) >= 0
                || p.IndexOf("/screenshots/", StringComparison.Ordinal) >= 0)
                return ModPreviewImage;
            return ModArtwork;
        }

        // Online artwork (details preview / gallery image) -> label by host.
        public static string FromOnlineArtwork(string sourceUrl)
        {
            if (AvatarThumbFallbackV186.IsGameBanana(sourceUrl)) return GameBananaPreview;
            if (AvatarThumbFallbackV186.IsGitHub(sourceUrl)) return GitHubReadmeImage;
            return SitePreviewImage;
        }

        static string Field(string json, string field)
        {
            var m = Regex.Match(json ?? "", "\"" + field + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            return m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }

        public static string SidecarFragment(BitmapSource bmp, string kind, string sourcePath, string sourceUrl)
        {
            string label = Get(bmp);
            if (label.Length == 0)
            {
                string owner;
                if (OwnerPfpLabelV187.TryGet(bmp, out owner)) label = OwnerPfpLabelV187.ProfileCaption(owner);
                else if (!string.IsNullOrEmpty(sourcePath)) label = FromLocalPath(sourcePath);
                else if (kind == ModThumbnailsV161.ThumbKindOnlineV17129 && !string.IsNullOrEmpty(sourceUrl)) label = FromOnlineArtwork(sourceUrl);
            }
            return ",\"sourceLabel\":\"" + Esc(label) + "\"";
        }

        // Disk cache hit: stored label first, then derive from the recorded local file / owner PFP / source URL.
        public static void RestoreFromSidecar(string pngPath, BitmapSource bmp, string kind)
        {
            if (bmp == null || string.IsNullOrEmpty(pngPath)) return;
            try
            {
                string side = pngPath + ".json";
                string json = File.Exists(side) ? File.ReadAllText(side) : "";
                string label = Field(json, "sourceLabel");
                if (label.Length == 0)
                {
                    string owner;
                    string src = Field(json, "sourcePath");
                    if (OwnerPfpLabelV187.TryGet(bmp, out owner)) label = OwnerPfpLabelV187.ProfileCaption(owner);
                    else if (src.Length > 0) label = FromLocalPath(src);
                    else if (kind == ModThumbnailsV161.ThumbKindOnlineV17129) label = FromOnlineArtwork(Field(json, "sourceUrl"));
                }
                if (label.Length > 0) Set(bmp, label);
            }
            catch { }
        }

        // Viewer caption for the clicked thumbnail box.
        public static string ViewerLabel(Border thumb)
        {
            if (thumb == null) return "";
            try
            {
                string owner;
                var src = ModThumbnailsV161.ExtractImageSource(thumb);
                if (OwnerPfpLabelV187.TryGet(src, out owner)) return OwnerPfpLabelV187.ProfileCaption(owner);
                string tag = Convert.ToString(thumb.Tag);
                if (src == null || tag.EndsWith(":fallback", StringComparison.Ordinal)) return Placeholder;
                string label = Get(src);
                if (label.Length > 0) return label;
                string tip = thumb.ToolTip as string;
                if (tip != null && tip.StartsWith("Mod thumbnail: ", StringComparison.Ordinal))
                {
                    string f = tip.Substring("Mod thumbnail: ".Length);
                    if (f.EndsWith(" icon", StringComparison.Ordinal)) return EmbeddedNroIcon;
                    return FromLocalPath(f);
                }
                return "";
            }
            catch { return ""; }
        }
    }
}
