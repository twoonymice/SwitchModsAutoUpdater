// v2.1.10 (Eric): click-to-preview on thumbnails in Stage Mod Manager and Sounds Mod Manager (Music + Sound Effects tabs),
// Gallery view and Details view, in Hardware Mode and Emulator Mode (same dialogs). Clicking the thumbnail selects the item
// and opens the full-size preview viewer (stage mods use the stage full-view loader, like the main Smash Mods gallery);
// clicking the rest of the card / row still only selects it.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed partial class ToolRevampHostV216
    {
        public int ThumbPreviewOpensForTestV2110;

        void AttachThumbPreviewV2110(Border thumb, ListBoxItem li)
        {
            if (thumb == null || li == null) return;
            thumb.Cursor = Cursors.Hand;
            string tip = thumb.ToolTip as string;
            if (tip == null || tip.IndexOf("click to preview", StringComparison.OrdinalIgnoreCase) < 0)
                thumb.ToolTip = (string.IsNullOrEmpty(tip) ? "Thumbnail" : tip) + " - click to preview";
            thumb.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                list.SelectedItem = li;
                SyncCards();
                UpdatePane();
                UpdateActionsV217();
                e.Handled = true;   // keep the card handler from treating this as a card double-click
            };
            thumb.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                OpenThumbPreviewV2110(li, thumb);
            };
        }

        public void OpenThumbPreviewV2110(ListBoxItem li, Border thumb)
        {
            if (li == null) return;
            try
            {
                list.SelectedItem = li;
                var s = li.Tag as StageModEntryV160;
                if (s != null)
                {
                    ImageSource cur = thumb != null ? ModThumbnailsV161.ExtractImageSource(thumb) : null;
                    ThumbPreviewOpensForTestV2110++;
                    StageFullViewV171.OpenStageFullView(thumb ?? new Border(), win, s.Display(), s.ModPath, s.ModName, s.StageFolder, cur);
                    return;
                }
                var sharedV2120 = RowThumbV2120(li);
                if (sharedV2120 != null)
                {
                    var mirror = SoundsThumbV2120.MirrorOf(sharedV2120);
                    if (mirror != null && ModThumbnailsV161.ExtractImageSource(sharedV2120) != null)
                    {
                        // v2.1.21: the same viewer the main gallery opens for this thumbnail.
                        ThumbPreviewOpensForTestV2110++;
                        MainWindow.OpenThumbGalleryV17108(win, ModNameOfV217(li), sharedV2120, mirror.Url);
                        return;
                    }
                    var same = SoundsThumbV2120.FullOf(sharedV2120);
                    if (same == null) { status.Text = "No preview image yet."; return; }
                    ThumbPreviewOpensForTestV2110++;
                    ImageLightbox.Show(win, ModNameOfV217(li), "", same);
                    return;
                }
                ImageSource src = thumb != null ? ModThumbnailsV161.ExtractImageSource(thumb) : null;
                Border card;
                if (src == null && cards.TryGetValue(li, out card)) src = FindImageSourceV2110(card);
                if (src == null && PaneImage != null && list.SelectedItem == li) src = PaneImage.Source;
                if (src == null)
                {
                    if (preview != null && !Music) { preview(); return; }
                    status.Text = "No preview image yet.";
                    return;
                }
                string cap = "";
                string modDir = FullResViewerV2117.GetModDir(thumb);
                string stageFolder = FullResViewerV2117.GetStageFolder(thumb);
                var m = li.Tag as BgmTrackV1514;
                var sx = li.Tag as SfxEntryV217;
                if (m != null) { cap = m.Display(); if (string.IsNullOrEmpty(modDir)) modDir = m.ModPath; }
                else if (sx != null) { cap = sx.ModName + " - " + sx.FighterDisplay; if (string.IsNullOrEmpty(modDir)) modDir = sx.ModPath; }
                string fullLabel;
                var fullImg = FullResViewerV2117.ResolveBestFullResLocal(modDir, stageFolder, src, out fullLabel);
                ThumbPreviewOpensForTestV2110++;
                ImageLightbox.Show(win, cap, "", fullImg ?? src);
            }
            catch (Exception ex) { status.Text = "Could not open the preview: " + ex.Message; }
        }

        static ImageSource FindImageSourceV2110(DependencyObject root)
        {
            if (root == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                var im = c as Image;
                if (im != null && im.Source != null) return im.Source;
                var d = FindImageSourceV2110(c);
                if (d != null) return d;
            }
            return null;
        }
    }

    public partial class MainWindow
    {
        internal static void AttachSfxRowPreviewV2110(Border thumb, Window win, SfxEntryV217 e)
        {
            if (thumb == null || e == null) return;
            ModThumbnailsV161.AttachPreview(thumb, win, e.ModName + " - " + e.FighterDisplay);
        }
    }
}
