// v1.7.80: ☰ mod menu (Fighter Slots + gallery), main-list gallery view, disabled greying.
// Reuses: EssentialsDetailsFetcherV171 (fetched details + gallery ImageUrls), PopularGalleryV1763,
// ImageLightbox.ShowGallery, ModThumbnailsV161, GbThumbnails, and the existing main-list row
// action handlers (update / uninstall / revert / toggle / link source / reset / sync / conflicts).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        // ---------- shared helpers ----------
        internal ComponentRow RowForSlotModV1780(FighterSlotEntryV1514 e)
        {
            if (e == null) return null;
            try
            {
                return smashRows.Concat(allRows).Concat(switchRows).Distinct().FirstOrDefault(r =>
                    string.Equals(ModConflictDetector.ExtractModFolderName(r), e.ModName, StringComparison.OrdinalIgnoreCase));
            }
            catch { return null; }
        }

        static ComponentRow SyntheticRowV1780(string folder)
        {
            return new ComponentRow
            {
                Component = folder, ModFolder = folder, IsCosmeticMod = true,
                SwitchPath = "ultimate/mods/" + folder, Installed = "Installed", Status = "Unknown", StatusKind = "unknown"
            };
        }

        static string SourceUrlV1780(ComponentRow r)
        {
            if (r == null) return "";
            string u = "";
            try { u = BrowserLinks.UrlFor(r) ?? ""; } catch { }
            if (BrowserLinks.IsWebUrl(u)) return u;
            if (!string.IsNullOrEmpty(r.GameBananaId)) return "https://gamebanana.com/mods/" + r.GameBananaId;
            if (!string.IsNullOrEmpty(r.Repo) && r.Repo.Contains("/")) return "https://github.com/" + r.Repo.Trim('/');
            return "";
        }

        // v1.7.108 (Eric): clicking a thumbnail ALWAYS opens the picture
        // viewer/gallery, never the details mod menu -- gallery card and
        // mod-menu header alike. With a linked source the fetched images
        // load into the viewer (cached instantly, lazy otherwise); with
        // no source the viewer shows the thumbnail image itself enlarged.
        internal static void OpenThumbGalleryV17108(Window owner, string title, Border thumb, string url)
        {
            var cardPreview = ModThumbnailsV161.ExtractPreviewImageSourceV17121(thumb); // v1.7.121: placeholder shows in viewer, not blank
            string modDir = FullResViewerV2117.GetModDir(thumb);
            string stageFolder = FullResViewerV2117.GetStageFolder(thumb);
            if (string.IsNullOrEmpty(url)) url = FullResViewerV2117.GetSourceUrl(thumb);
            if (string.IsNullOrEmpty(url) && !string.IsNullOrEmpty(modDir))
            {
                string dName, dAuth;
                url = ModSourceDiscoveryV2117.DiscoverLocalSourceUrl(modDir, out dName, out dAuth);
            }
            string fullSrcLabel;
            ImageSource preview = FullResViewerV2117.ResolveBestFullResLocal(modDir, stageFolder, cardPreview, out fullSrcLabel) ?? cardPreview;
            ImageLightboxDialog dlg187;
            if (string.IsNullOrEmpty(url))
            {
                dlg187 = ImageLightbox.ShowGallery(owner, title, new List<string>(), 0, preview, null);
                OwnerPfpLabelV187.ApplyLightbox(dlg187, thumb);   // v1.8.7
                return;
            }
            var cached = EssentialsDetailsFetcherV171.Cached(url);
            if (cached != null && cached.ImageUrls != null && cached.ImageUrls.Count > 0)
                dlg187 = ImageLightbox.ShowGallery(owner, title, cached.ImageUrls, 0, preview, null);
            else
                dlg187 = ImageLightbox.ShowGallery(owner, title, new List<string>(), 0, preview,
                    () =>
                    {
                        var d = EssentialsDetailsFetcherV171.Fetch(url);
                        return d != null && d.ImageUrls != null ? d.ImageUrls : new List<string>();
                    });
            OwnerPfpLabelV187.ApplyLightbox(dlg187, thumb);   // v1.8.7: "Profile picture of <owner>" for avatar fallbacks
        }

        static TextBlock TxtV1780(string t, double size, Brush fg, bool bold)
        {
            return new TextBlock
            {
                Text = t ?? "", FontSize = size, Foreground = fg ?? Brushes.White, TextWrapping = TextWrapping.Wrap,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 1, 0, 1)
            };
        }

        Button MenuBtnV1780(string label, Action act, bool primary)
        {
            return MenuBtnV1784(label, act, primary ? "update" : "default");
        }

        // v1.7.84: gallery + menu buttons carry the exact main-list row colors
        // (ActionButtonCol / ToggleCol / StatusCol Revert / ConflictsCol / Details).
        static readonly Dictionary<string, Brush[]> rowButtonBrushesV189 = new Dictionary<string, Brush[]>();
        internal static void ApplyRowButtonColorsV1784(Button b, string kind)
        {
            Brush[] hit189;
            if (rowButtonBrushesV189.TryGetValue(kind ?? "", out hit189))
            {
                b.Background = hit189[0]; b.BorderBrush = hit189[1]; b.Foreground = hit189[2];
                b.BorderThickness = new Thickness(1);
                return;
            }
            string bg, border, fg;
            switch (kind)
            {
                case "update": bg = "#2B5DB8"; border = "#4C8DFF"; fg = "#FFFFFF"; break;          // update available (blue)
                case "link": bg = "#EA580C"; border = "#F59E0B"; fg = "#FFFFFF"; break;            // Link Source (orange)
                case "toggle-disable": bg = "#2A2230"; border = "#5A3A44"; fg = "#E3A3AE"; break;  // Disable (pink)
                case "toggle-enable": bg = "#17332B"; border = "#2F6B57"; fg = "#7FE0B8"; break;   // Enable (green)
                case "revert": bg = "#4A2A0E"; border = "#E07B1F"; fg = "#FFB25E"; break;          // Revert (orange)
                case "uninstall": bg = "#361E22"; border = "#6E333B"; fg = "#FF9494"; break;       // Uninstall (red)
                case "details": bg = "#1B2A4A"; border = "#3B5BDB"; fg = "#CFE0FF"; break;         // Details (blue)
                case "uptodate": bg = "#23262E"; border = "#343A46"; fg = "#8A91A0"; break;      // v1.8.10 NSM-25: up to date (grayed, clickable)
                case "conflict": bg = "#3A2A14"; border = "#92400E"; fg = "#FBBF24"; break;        // Inspect Conflicts (amber)
                default: bg = "#272D3A"; border = "#3D475C"; fg = "#E6E8EE"; break;                // plain Update / other row actions
            }
            var conv = new BrushConverter();
            var set189 = new[] { (Brush)conv.ConvertFromString(bg), (Brush)conv.ConvertFromString(border), (Brush)conv.ConvertFromString(fg) };
            foreach (var br189 in set189) br189.Freeze();
            rowButtonBrushesV189[kind ?? ""] = set189;   // v1.8.9: parse once, reuse frozen brushes
            b.Background = set189[0];
            b.BorderBrush = set189[1];
            b.Foreground = set189[2];
            b.BorderThickness = new Thickness(1);
        }

        static string ToggleKindV1784(ComponentRow r)
        {
            return r != null && r.IsDisabledState ? "toggle-enable" : "toggle-disable";
        }

        // v1.8.10 NSM-25: the single Update / Install / Link Source button shared by gallery cards and the mod menu.
        Button RowActionButtonV1810(ComponentRow rr, Window ownerWin, Action after)
        {
            RowActionStateV1810 st = RowActionV1810.StateOf(rr);
            Action act;
            if (st == RowActionStateV1810.LinkSource) act = () => OpenLinkSourceFor(rr);
            else if (st == RowActionStateV1810.UpToDate) act = () => { ShowAlreadyUpToDateV1810(rr, ownerWin); if (after != null) after(); };
            else act = () => { OnRowUpdateClick(rr); if (after != null) after(); };
            var b = MenuBtnV1784(RowActionV1810.LabelOf(rr), act, RowActionV1810.KindOf(rr));
            b.Tag = "RowActionV1810:" + RowActionV1810.LabelOf(rr);
            if (st == RowActionStateV1810.UpToDate) b.ToolTip = "Already up to date — click for reinstall, revert or source options";
            return b;
        }

        static string UpdateKindV1784(ComponentRow r)
        {
            return RowActionV1810.KindOf(r);   // v1.8.10 NSM-25: link / bright update+install / grayed up-to-date / plain
        }

        Button MenuBtnV1784(string label, Action act, string kind)
        {
            var b = MakeButton(label, false, (s, e) =>
            {
                try { act(); }
                catch (Exception ex) { NotifyDetailsErrorV1777(this, label, ex); }
            });
            b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(9, 3, 9, 3); b.FontSize = 11.5;
            b.Tag = "ModMenuActionV1780:" + label;
            ApplyRowButtonColorsV1784(b, kind);
            return b;
        }

        // All main-list row options except Details itself. ownerWin = window the menu lives in;
        // after = refresh callback (slot rebuild / gallery refresh) run after mutating actions.
        WrapPanel BuildRowActionsV1780(Window ownerWin, ComponentRow r, FighterSlotEntryV1514 slot, Action after)
        {
            var panel = new WrapPanel { Tag = "ModMenuActionsV1780" };
            Action done = () => { if (after != null) after(); RefreshGalleryV1780(); };
            if (r == null)
            {
                panel.Children.Add(TxtV1780("This mod isn't in the main list yet (scan the Smash page first). You can still link a source:", 11.5, Muted, false));
                string folder = slot != null ? slot.ModName : "";
                panel.Children.Add(MenuBtnV1784("Link Source…", () => OpenLinkSourceFor(SyntheticRowV1780(folder)), "link"));
                return panel;
            }
            var rr = r;
            panel.Children.Add(RowActionButtonV1810(rr, ownerWin, done));   // v1.8.10 NSM-25: same slot, coherent states
            if (rr.ShowDisableToggle)
                panel.Children.Add(MenuBtnV1784(rr.DisableToggleText, () => { OnRowDisableToggleClick(rr); done(); }, ToggleKindV1784(rr)));
            panel.Children.Add(MenuBtnV1784("Revert", () =>
            {
                var dlg = new RevertDialogV1727(ownerWin ?? this, rr, OpenSwitchFunc(), l => AppendLog(l), () => done());
                ShowDetailsWindowV1777(ownerWin ?? this, dlg);
            }, "revert"));
            panel.Children.Add(MenuBtnV1784("Uninstall", () => { OnRowUninstallClick(rr); done(); }, "uninstall"));
            // v1.7.123 (Eric): open file location lives in the details/menu
            // actions, NOT the gallery bottom button group.
            var folderBtn = MenuBtnV1784("Open File Location", () => OpenGalleryModFolderV17120(rr), "details");
            folderBtn.Tag = "ModMenuOpenFolderV17123";
            folderBtn.ToolTip = "Open this mod's folder in Explorer";
            panel.Children.Add(folderBtn);
            string url = SourceUrlV1780(rr);
            if (url.Length > 0)
                panel.Children.Add(MenuBtnV1784("Open Source Page", () => BrowserLinks.Open(url), "details"));
            panel.Children.Add(MenuBtnV1784(rr.SourceLinked && rr.ActionLabel != "Link Source…" ? "Link / Change Source…" : "Link Source…",
                () => OpenLinkSourceFor(rr), "link"));
            if (SourceLinks.HasCustom(SourceLinks.RowKey(rr)))
                panel.Children.Add(MenuBtnV1784("Reset Source to Default", () =>
                {
                    SourceLinks.ResetCustom(SourceLinks.RowKey(rr));
                    AppendLog("Reset source of " + rr.Component + " to the catalog default.");
                    RefreshRowSourceInPlace(rr); done();
                }, "default"));
            if (ArcMetadataV1430.IsArcModV17127(rr))
                panel.Children.Add(MenuBtnV1784("Sync ARCropolis Metadata…", () => OpenPerModMetadataDialogV1430(rr), "details"));
            if (rr.IsConflictClickable)
                panel.Children.Add(MenuBtnV1784("Inspect Conflicts", () => OpenConflictDetector(ModConflictDetector.ExtractModFolderName(rr)), "conflict"));
            if (PostPushState.IsPendingReboot(rr.Component))
                panel.Children.Add(MenuBtnV1784("I've Rebooted — Clear Reboot Reminder", () => { DismissRebootReminder(rr.Component); done(); }, "toggle-enable"));
            return panel;
        }


        // v1.7.84: non-fighter mods often have no local preview/.bntx, so MakeBox
        // showed the placeholder even though clicking fetched source pictures.
        // Fall back to the SAME source/images as the details gallery: lazy
        // EssentialsDetailsFetcherV171.Fetch (cached), first gallery image
        // (GameBanana PreviewBytes when already downloaded), bitmap cached by
        // source URL, panel thumbnail swapped in place when it arrives.
        static readonly Dictionary<string, BitmapSource> RemoteThumbCacheV1784 =
            new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, List<Border>> RemoteThumbWaitersV1784 =
            new Dictionary<string, List<Border>>(StringComparer.OrdinalIgnoreCase);
        static readonly object RemoteThumbGateV1784 = new object();

        // v1.7.93: gallery startup must not stall the app. Remote thumbnail /
        // description fetches go through a capped queue (max 3 concurrent,
        // short initial delay so scan/connect/UI work gets headroom first)
        // instead of one unbounded Task.Run per card. Stale work (superseded
        // rebuild) is dropped before it fetches.
        internal const int GalleryFetchCapV1793 = 3;
        static readonly Queue<KeyValuePair<Action, Func<bool>>> GalleryFetchQueueV1793 =
            new Queue<KeyValuePair<Action, Func<bool>>>();
        static readonly Queue<KeyValuePair<Action, Func<bool>>> GalleryFetchHighQueueV1793 =
            new Queue<KeyValuePair<Action, Func<bool>>>();
        static int galleryFetchActiveV1793, galleryFetchMaxV1793;
        static readonly HashSet<string> descFetchQueuedV17134 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static bool DescFetchQueuedV17134(string url)
        {
            lock (descFetchQueuedV17134) return descFetchQueuedV17134.Add(url);
        }
        public static int GalleryFetchMaxForTestV1793 { get { lock (RemoteThumbGateV1784) return galleryFetchMaxV1793; } }
        public static int GalleryFetchPendingForTestV1793 { get { lock (RemoteThumbGateV1784) return GalleryFetchQueueV1793.Count + GalleryFetchHighQueueV1793.Count + galleryFetchActiveV1793; } }
        internal static void EnqueueGalleryFetchV1793(Action work, Func<bool> stillValid)
        {
            EnqueueGalleryFetchV1793(work, stillValid, false);
        }
        internal static void EnqueueGalleryFetchV1793(Action work, Func<bool> stillValid, bool highPriority)
        {
            if (work == null) return;
            bool start;
            lock (RemoteThumbGateV1784)
            {
                (highPriority ? GalleryFetchHighQueueV1793 : GalleryFetchQueueV1793)
                    .Enqueue(new KeyValuePair<Action, Func<bool>>(work, stillValid));
                start = galleryFetchActiveV1793 < GalleryFetchCapV1793;
                if (start) galleryFetchActiveV1793++;
            }
            if (!start) return;
            LowPriorityWorkerV189.Start("SuaGalleryFetchV189", () =>   // v1.8.9: BelowNormal worker
            {
                System.Threading.Thread.Sleep(250);   // headroom for startup ops
                while (true)
                {
                    KeyValuePair<Action, Func<bool>> item;
                    lock (RemoteThumbGateV1784)
                    {
                        if (GalleryFetchHighQueueV1793.Count == 0 && GalleryFetchQueueV1793.Count == 0) { galleryFetchActiveV1793--; return; }
                        item = GalleryFetchHighQueueV1793.Count > 0
                            ? GalleryFetchHighQueueV1793.Dequeue() : GalleryFetchQueueV1793.Dequeue();
                        int running = galleryFetchActiveV1793;
                        if (running > galleryFetchMaxV1793) galleryFetchMaxV1793 = running;
                    }
                    try { if (item.Value == null || item.Value()) item.Key(); } catch { }
                }
            });
        }

        // v1.7.107 (Eric correction): wider thumbnails are supported
        // WITHIN the same square box boundary (104 normal / 72 compact /
        // 96 menu) - the boundary never expands. A wide image is
        // letterboxed/fit centered inside the square, showing up to a
        // 16:9 frame (wider images center-crop to that frame);
        // square/tall images keep filling the square as before.
        internal static Size ThumbImageSizeV17107(double aspect, double box)
        {
            if (aspect <= 1.0 || double.IsNaN(aspect) || double.IsInfinity(aspect))
                return new Size(box, box);
            double capped = Math.Min(aspect, 16.0 / 9.0);
            return new Size(box, box / capped);
        }
        internal static void AdaptThumbBoxV17107(Border thumb, BitmapSource bmp)
        {
            if (thumb == null || bmp == null || bmp.PixelHeight <= 0) return;
            ModThumbnailsV161.ApplyImageSlotChromeV184(thumb);   // v1.8.4: transparent slot behind letterboxed wide images
            double box = thumb.MinHeight > 0 ? thumb.MinHeight : thumb.Height;
            if (double.IsNaN(box) || box <= 0) box = 104;
            if (thumb.Width != box) thumb.Width = box;
            if (thumb.Height != box) thumb.Height = box;   // boundary stays square
            var clip189 = thumb.Clip as RectangleGeometry;
            if (clip189 == null || clip189.Rect.Width != box || clip189.Rect.Height != box)
            {
                clip189 = new RectangleGeometry(new Rect(0, 0, box, box), 6, 6);
                clip189.Freeze();
                thumb.Clip = clip189;
            }
            var size = ThumbImageSizeV17107((double)bmp.PixelWidth / bmp.PixelHeight, box);
            var g = thumb.Child as Grid;
            if (g == null) return;
            foreach (var child in g.Children)
            {
                var img = child as Image;
                if (img == null) continue;
                img.Width = size.Width; img.Height = size.Height;
                img.Stretch = Stretch.UniformToFill;
                img.HorizontalAlignment = HorizontalAlignment.Center;
                img.VerticalAlignment = VerticalAlignment.Center;
                ThumbCenterCropV185.Center(img);   // v1.8.5: center-crop wide/tall art instead of top-left bias
                break;
            }
        }

        internal static bool SetThumbImageV1784(Border thumb, BitmapSource bmp)
        {
            if (thumb == null || bmp == null) return false;
            var g = thumb.Child as Grid;
            if (g == null) { g = new Grid(); thumb.Child = g; }
            if (g.Children.Count > 0 && ReferenceEquals(ModThumbnailsV161.ExtractImageSource(thumb), bmp)
                && Convert.ToString(thumb.Tag).EndsWith(":image", StringComparison.Ordinal)) return true;   // v1.8.9: already showing
            g.Children.Clear();
            var remoteImg185 = new Image { Source = bmp, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Tag = "RemoteThumbImageV1784" };
            ThumbCenterCropV185.Center(remoteImg185);
            g.Children.Add(remoteImg185);
            AdaptThumbBoxV17107(thumb, bmp);
            string tag = Convert.ToString(thumb.Tag);
            thumb.Tag = tag.EndsWith(":fallback", StringComparison.Ordinal)
                ? tag.Substring(0, tag.Length - ":fallback".Length) + ":image" : tag + ":image";
            thumb.ToolTip = "Click for gallery";
            OwnerPfpLabelV187.Sync(thumb);   // v1.8.7: show/hide "Owner PFP" under the thumbnail
            return true;
        }

        internal static void SeedRemoteThumbCacheForTestV1784(string url, BitmapSource bmp)
        {
            lock (RemoteThumbGateV1784) RemoteThumbCacheV1784[url ?? ""] = bmp;
        }

        internal static bool EnsureRemoteThumbV1784(Border thumb, string url)
        {
            return EnsureRemoteThumbV1793(thumb, url, null);
        }
        internal static bool EnsureRemoteThumbV1793(Border thumb, string url, Func<bool> stillValid)
        {
            return EnsureRemoteThumbV17130(thumb, url, stillValid, "", "");
        }
        // v1.7.130: modDir/modName so a fetched online thumbnail is
        // also remembered/stored under the mod's own cache key --
        // the next panel build (page switch included) hits it in
        // MakeBox before any folder walk or internet fetch.
        internal static bool EnsureRemoteThumbV17130(Border thumb, string url, Func<bool> stillValid, string modDir, string modName)
        {
            if (thumb == null || string.IsNullOrEmpty(url)) return false;
            if (Convert.ToString(thumb.Tag).EndsWith(":image", StringComparison.Ordinal)) return false;   // local thumb already
            // v1.7.130: in-memory first (no disk, no internet), then
            // the v1.7.129 persistent online cache.
            BitmapSource memBmp30;
            if (ModThumbnailsV161.TryGetMemOnlineThumbV17130(url, out memBmp30))
            {
                lock (RemoteThumbGateV1784) RemoteThumbCacheV1784[url] = memBmp30;
                if (!string.IsNullOrEmpty(modName))
                    ModThumbnailsV161.RememberThumbV17130(modDir, modName, ModThumbnailsV161.ThumbKindOnlineV17129, memBmp30);
                SetThumbImageV1784(thumb, memBmp30);
                return true;
            }
            // v1.8.9: the persistent online cache is read on the fetch worker below, not on the UI thread.
            BitmapSource cached;
            lock (RemoteThumbGateV1784)
            {
                if (RemoteThumbCacheV1784.TryGetValue(url, out cached) && cached != null)
                {
                    // apply below, outside the lock
                }
                else
                {
                    List<Border> waiters;
                    if (RemoteThumbWaitersV1784.TryGetValue(url, out waiters))
                    {
                        if (!waiters.Contains(thumb)) waiters.Add(thumb);
                        return true;   // fetch already in flight for this source
                    }
                    RemoteThumbWaitersV1784[url] = new List<Border> { thumb };
                    cached = null;
                }
            }
            if (cached != null)
            {
                ModThumbnailsV161.RememberOnlineThumbV17130(url, cached);   // v1.7.130
                if (!string.IsNullOrEmpty(modName))
                    ModThumbnailsV161.RememberThumbV17130(modDir, modName, ModThumbnailsV161.ThumbKindOnlineV17129, cached);
                SetThumbImageV1784(thumb, cached); return true;
            }
            string srcUrl = url; string fetchModDir30 = modDir; string fetchModName30 = modName;
            EnqueueGalleryFetchV1793(() =>
            {
                BitmapSource disk189 = null;
                try { disk189 = ModThumbnailsV161.LoadCachedOnlineThumbV189(srcUrl); } catch { }
                if (disk189 != null)
                {
                    if (!string.IsNullOrEmpty(fetchModName30))
                        ModThumbnailsV161.RememberThumbV17130(fetchModDir30, fetchModName30, ModThumbnailsV161.ThumbKindOnlineV17129, disk189);
                    List<Border> t189;
                    lock (RemoteThumbGateV1784)
                    {
                        RemoteThumbCacheV1784[srcUrl] = disk189;
                        RemoteThumbWaitersV1784.TryGetValue(srcUrl, out t189);
                        RemoteThumbWaitersV1784.Remove(srcUrl);
                    }
                    if (t189 != null) foreach (var t in t189) PostThumbSwapV189(t, disk189);
                    return;
                }
                BitmapSource bmp = null;
                EssentialsLiveDetailsV171 d = null;   // v1.8.6
                bool artwork188 = false;   // v1.8.8
                try
                {
                    d = EssentialsDetailsFetcherV171.Fetch(srcUrl);   // same fetch/cache as details gallery
                    if (d != null && d.PreviewBytes != null && d.PreviewBytes.Length > 0)
                    {
                        bmp = GbThumbnails.Decode(d.PreviewBytes);
                        artwork188 = bmp != null;
                    }
                    if (bmp == null && d != null && d.ImageUrls != null)
                    {
                        foreach (var imgUrl in d.ImageUrls)
                        {
                            if (string.IsNullOrEmpty(imgUrl)) continue;
                            try
                            {
                                byte[] bytes;
                                using (var wc = new System.Net.WebClient())
                                {
                                    wc.Headers[System.Net.HttpRequestHeader.UserAgent] = "SwitchAutoUpdater/" + RemoteSources.AppVersion;
                                    bytes = wc.DownloadData(imgUrl);
                                }
                                bmp = GbThumbnails.Decode(bytes);
                            }
                            catch { bmp = null; }
                            if (bmp != null) { artwork188 = true; break; }
                        }
                    }
                }
                catch { bmp = null; }
                bool isOwnerPfp187 = false; string ownerName187 = "";   // v1.8.7
                string layer188 = "";   // v1.8.8
                if (bmp == null)
                {
                    // v1.8.6 (Eric): final online layer before the placeholder -- generic host og:image
                    // (artwork) first, then the owner/author avatar (GitHub owner avatar, GameBanana
                    // submitter avatar, GitLab avatar / generic apple-touch-icon).
                    try { bmp = AvatarThumbFallbackV186.FetchLastLayerThumbV188(srcUrl, d != null ? d.AvatarUrl : "", d != null ? d.Author : "", out isOwnerPfp187, out ownerName187, out layer188); } catch { bmp = null; }
                    if (bmp != null) OwnerPfpLabelV187.Mark(bmp, isOwnerPfp187, ownerName187);   // v1.8.7 provenance
                }
                if (bmp != null)
                {
                    // v1.8.8: viewer source label for the online thumbnail.
                    if (artwork188) ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.FromOnlineArtwork(srcUrl));
                    else if (isOwnerPfp187) ThumbSourceLabelV188.Set(bmp, OwnerPfpLabelV187.ProfileCaption(ownerName187));
                    else if (layer188 == "site") ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.SitePreviewImage);
                    else if (layer188 == "icon") ThumbSourceLabelV188.Set(bmp, ThumbSourceLabelV188.SiteIcon);
                }
                List<Border> targets;
                if (bmp != null)
                {
                    ModThumbnailsV161.QueueStoreCachedOnlineThumbV17129(srcUrl, bmp);   // v1.7.129 marked online cache
                    // v1.7.130: also under the mod's own key (memory
                    // now + persistent), so MakeBox hits it directly.
                    if (!string.IsNullOrEmpty(fetchModName30))
                        ModThumbnailsV161.QueueStoreCachedThumbV17129(fetchModDir30, fetchModName30,
                            ModThumbnailsV161.ThumbKindOnlineV17129, "", bmp, srcUrl);
                }
                lock (RemoteThumbGateV1784)
                {
                    if (bmp != null) RemoteThumbCacheV1784[srcUrl] = bmp;
                    RemoteThumbWaitersV1784.TryGetValue(srcUrl, out targets);
                    RemoteThumbWaitersV1784.Remove(srcUrl);
                }
                if (bmp == null && targets != null)
                {
                    // v2.1.16 (Eric): no GameBanana / source image either -> stage mods fall back to the same vanilla stage
                    // artwork the Stage Mod Manager uses (only while the card still shows the placeholder).
                    foreach (var t in targets) QueueMainListStageFallbackV2116(t, "", fetchModName30);
                    return;
                }
                if (bmp == null || targets == null) return;
                foreach (var t in targets) PostThumbSwapV189(t, bmp);   // v1.8.9: coalesced Background-priority swaps
            }, stillValid, true);
            return true;
        }

        static void PostThumbSwapV189(Border target, BitmapSource image)
        {
            try
            {
                ThumbSwapBatcherV189.Post(target.Dispatcher, () =>
                {
                    if (Convert.ToString(target.Tag).EndsWith(":image", StringComparison.Ordinal)) return;   // local art landed first
                    SetThumbImageV1784(target, image);
                });
            }
            catch { }
        }

        // ---------- ☰ details-style mod menu ----------
        internal Window OpenModMenuV1780(Window origin, ComponentRow row, FighterSlotEntryV1514 slot, Action after, bool galleryMoreInfo)
        {
            string title = row != null ? row.Component : (slot != null ? slot.ModName : "Mod");
            var win = new Window
            {
                Title = title + " — Mod Menu", Width = 640, Height = 620, MinWidth = 460, MinHeight = 420,
                Background = new SolidColorBrush(Color.FromRgb(0x14, 0x18, 0x24)), Foreground = Fg,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                Tag = "ModMenuV1780"
            };
            var dock = new DockPanel { Margin = new Thickness(14) };

            // Header: thumbnail left, title/status right.
            var head = new DockPanel();
            string modDir = slot != null ? slot.ModPath : ResolveLocalModDirForDetailsV170(row);
            string url = SourceUrlV1780(row);
            // v1.7.109: no-source non-fighter header shows what it replaces.
            var thumb = ModThumbnailsV161.MakeBoxV17130(modDir ?? "", title, 96, 96, "★", "ModMenuThumbV1780", slot != null || activePage == AppPage.Smash, slot == null, url.Length > 0 ? ModThumbnailsV161.ThumbKindOfflineV17129 : ModThumbnailsV161.ThumbKindUnsourcedV17129, url);   // v1.7.130 cache-first
            thumb.MinHeight = 96;
            AdaptThumbBoxV17107(thumb, ModThumbnailsV161.ExtractImageSource(thumb) as BitmapSource);
            thumb.Cursor = Cursors.Hand;
            thumb.ToolTip = "Click for gallery";
            var thumbCol187 = OwnerPfpLabelV187.Wrap(thumb, false);   // v1.8.7: "Owner PFP" caption under avatar fallbacks
            DockPanel.SetDock(thumbCol187, Dock.Left);
            head.Children.Add(thumbCol187);
            var headText = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            headText.Children.Add(TxtV1780(title, 17, Brushes.White, true));
            if (row != null)
            {
                headText.Children.Add(TxtV1780("Installed: " + row.Installed + "   Latest: " + row.Latest, 12, Muted, false));
                headText.Children.Add(TxtV1780(row.Status + (row.IsDisabledState ? "  (disabled)" : ""), 12,
                    row.StatusKind == "update" ? new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D)) : Muted, true));
            }
            else if (slot != null)
                headText.Children.Add(TxtV1780(FighterSlotsV1514.DisplayName(slot.Fighter) + " " + slot.Slot + (slot.Enabled ? "  [ENABLED]" : "  [DISABLED]"), 12, Muted, true));
            head.Children.Add(headText);
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head);

            // Actions pinned at the bottom.
            var actionsHost = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            actionsHost.Children.Add(TxtV1780("Actions", 12.5, Brushes.White, true));
            actionsHost.Children.Add(BuildRowActionsV1780(win, row, slot, after));
            DockPanel.SetDock(actionsHost, Dock.Bottom);
            dock.Children.Add(actionsHost);

            // Tabs: Details (+ More Info in gallery mode).
            var tabs = new TabControl { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 10, 0, 0) };
            var detailsScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var details = new StackPanel { Margin = new Thickness(4) };
            detailsScroll.Content = details;
            tabs.Items.Add(new TabItem { Header = "Details", Content = detailsScroll, Tag = "ModMenuDetailsTabV1780" });
            if (galleryMoreInfo)
            {
                var moreScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                moreScroll.Content = BuildMoreInfoV1780(row, slot);
                tabs.Items.Add(new TabItem { Header = "More Info", Content = moreScroll, Tag = "ModMenuMoreInfoTabV1780" });
            }
            dock.Children.Add(tabs);
            win.Content = dock;

            // v1.7.108: header thumbnail click = picture viewer, attached
            // once up front so it works before/without fetched details.
            thumb.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenThumbGalleryV17108(win, title, thumb, url); };
            if (slot != null || activePage == AppPage.Smash) RememberStageFallbackDirV2116(thumb, modDir);   // v2.1.16
            if (!EnsureRemoteThumbV1784(thumb, url) && url.Length == 0 && (slot != null || activePage == AppPage.Smash))
            {
                // v2.1.16 (Eric): mod menu / Details header thumbnail of a stage mod with no preview and no source image.
                QueueMainListStageFallbackV2116(thumb, modDir, title);
            }
            var desc = TxtV1780(url.Length > 0 ? "Loading details from source…" : "No source linked for this mod yet.", 12.5, Fg, false);
            desc.Tag = "ModMenuDescriptionV1780";
            details.Children.Add(desc);
            var meta = TxtV1780("", 11.5, Muted, false);
            details.Children.Add(meta);
            var galleryStrip = new WrapPanel { Tag = "ModMenuGalleryV1780", Margin = new Thickness(0, 8, 0, 0) };
            details.Children.Add(galleryStrip);

            if (url.Length == 0)
            {
                var linkBtn = MenuBtnV1784("Link a Source…", () =>
                {
                    var target = row ?? SyntheticRowV1780(slot != null ? slot.ModName : title);
                    OpenLinkSourceFor(target);
                }, "link");
                details.Children.Add(linkBtn);
            }
            else
            {
                // Fetched details + gallery, async like Popular Mods details.
                var cached = EssentialsDetailsFetcherV171.Cached(url);
                Action<EssentialsLiveDetailsV171> apply = d =>
                {
                    if (d == null) { desc.Text = "Could not load details from the source."; return; }
                    desc.Text = !string.IsNullOrEmpty(d.Description) ? d.Description
                        : (!string.IsNullOrEmpty(d.Note) ? d.Note : "No description on the source page.");
                    var bits = new List<string>();
                    if (!string.IsNullOrEmpty(d.Author)) bits.Add("Author: " + d.Author);
                    if (!string.IsNullOrEmpty(d.Version)) bits.Add("Version: " + d.Version);
                    if (!string.IsNullOrEmpty(d.LatestTag)) bits.Add("Latest release: " + d.LatestTag + (d.LatestDate.Length > 0 ? " (" + d.LatestDate + ")" : ""));
                    if (!string.IsNullOrEmpty(d.Updated)) bits.Add("Updated: " + d.Updated);
                    if (!string.IsNullOrEmpty(d.Stars)) bits.Add("Stars: " + d.Stars);
                    if (!string.IsNullOrEmpty(d.License)) bits.Add("License: " + d.License);
                    bits.Add("Source: " + url);
                    meta.Text = string.Join("\n", bits.ToArray());
                    galleryStrip.Children.Clear();
                    var urls = d.ImageUrls ?? new List<string>();
                    for (int i = 0; i < urls.Count; i++)
                    {
                        int idx = i;
                        var cell = new Border
                        {
                            Width = 120, Height = 84, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(6),
                            Background = Panel2, Cursor = Cursors.Hand, Tag = "ModMenuGalleryCellV1780",
                            ToolTip = "Click to view gallery"
                        };
                        var img = new Image { Stretch = Stretch.UniformToFill };
                        cell.Child = img;
                        LoadRemoteImageV1780(urls[idx], img, win);
                        cell.MouseLeftButtonUp += (s, e) =>
                            ImageLightbox.ShowGallery(win, title, urls, idx, img.Source, null);
                        galleryStrip.Children.Add(cell);
                    }
                };
                if (cached != null) apply(cached);
                else Task.Run(() =>
                {
                    var d = EssentialsDetailsFetcherV171.Fetch(url);
                    try { win.Dispatcher.BeginInvoke(new Action(() => { if (win.IsVisible) apply(d); })); } catch { }
                });
            }

            ShowDetailsWindowV1777(origin ?? this, win);
            return win;
        }

        static void LoadRemoteImageV1780(string url, Image img, Window owner)
        {
            Task.Run(() =>
            {
                try
                {
                    byte[] bytes;
                    using (var wc = new System.Net.WebClient())
                    {
                        wc.Headers[System.Net.HttpRequestHeader.UserAgent] = "SwitchAutoUpdater/" + RemoteSources.AppVersion;
                        bytes = wc.DownloadData(url);
                    }
                    var bmp = GbThumbnails.Decode(bytes);
                    if (bmp == null) return;
                    img.Dispatcher.BeginInvoke(new Action(() => { if (owner == null || owner.IsVisible) img.Source = bmp; }));
                }
                catch { }
            });
        }

        StackPanel BuildMoreInfoV1780(ComponentRow r, FighterSlotEntryV1514 slot)
        {
            var sp = new StackPanel { Margin = new Thickness(4), Tag = "ModMenuMoreInfoV1780" };
            Action<string, string> line = (k, v) =>
            {
                if (string.IsNullOrEmpty(v)) return;
                var t = TxtV1780(k + ": " + v, 12, Fg, false);
                t.Tag = "MoreInfo:" + k;
                sp.Children.Add(t);
            };
            if (slot != null)
            {
                line("Fighter", FighterSlotsV1514.DisplayName(slot.Fighter));
                line("Slot", slot.Slot);
                line("Folder", slot.ModName);
                line("Path", slot.ModPath);
                line("Enabled", slot.Enabled ? "Yes" : "No");
            }
            if (r != null)
            {
                line("Component", r.Component);
                line("Installed", r.Installed);
                line("Latest", r.Latest);
                line("Status", r.Status);
                line("Update type", r.UpdateType);
                line("Category", r.Category);
                line("Section", r.Section);
                line("Compatibility", r.Compat);
                line("Online risk / Wi-Fi", r.SafetyLabel + (string.IsNullOrEmpty(r.SafetyReason) ? "" : " — " + r.SafetyReason));
                line("Conflicts", r.ConflictLabel);
                line("Authors", r.ModAuthors);
                line("Mod folder", r.ModFolder);
                line("Switch path", r.SwitchPath);
                line("Repository", r.Repo);
                line("GameBanana ID", r.GameBananaId);
                line("Source", SourceUrlV1780(r));
                line("Disabled", r.IsDisabledState ? "Yes" : "No");
            }
            if (sp.Children.Count == 0) sp.Children.Add(TxtV1780("No additional information.", 12, Muted, false));
            return sp;
        }

        // ---------- main-list gallery view ----------
        bool galleryModeV1780;
        Border galleryToggleV1780;
        TextBlock galleryToggleTextV1780;
        System.Windows.Controls.Primitives.UniformGrid galleryIconV1782;   // v1.7.82: true 4-squares icon
        public FrameworkElement GalleryIconForTestV1782 { get { return galleryIconV1782; } }
        ScrollViewer galleryHostV1780;
        Grid galleryHostWrapV17134;
        Border galleryProgressWrapV17134;
        ProgressBar galleryProgressBarV17134;
        TextBlock galleryProgressTextV17134;
        WrapPanel galleryPanelV1780;
        // v1.7.134 (Eric: stalls switching views/pages): shown-entry
        // keys + pending-thumb set keep refresh/preload O(n) instead
        // of Any()/FirstOrDefault() scans per row (O(n^2) at 200+ mods,
        // run synchronously on every switch).
        readonly HashSet<string> galleryShownKeysV17134 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<Border> pendingThumbSetV17134 = new HashSet<Border>();
        readonly Dictionary<string, KeyValuePair<long, Dictionary<string, ComponentRow>>> galleryDesiredCacheV17134 =
            new Dictionary<string, KeyValuePair<long, Dictionary<string, ComponentRow>>>();
        readonly Dictionary<string, KeyValuePair<string, DateTime>> galleryModDirCacheV17134 =
            new Dictionary<string, KeyValuePair<string, DateTime>>(StringComparer.OrdinalIgnoreCase);
        public bool GalleryProgressVisibleForTestV17134
        { get { return galleryProgressWrapV17134 != null && galleryPanelProgressOnV213; } }   // v2.1.3: logical panel-loading state (shown in the pill)
        public double GalleryProgressValueForTestV17134
        { get { return galleryProgressBarV17134 != null ? galleryProgressBarV17134.Value : -1; } }
        // Time-sliced panel building: first panel inline (switch is
        // visible immediately), then batches within a frame budget
        // so WrapPanel lays out once per batch, not once per panel.
        // v1.8.9: smaller slices so each Background turn stays well under one frame.
        internal const int GalleryChunkBudgetMsV17134 = 8;
        internal const int GalleryChunkMaxV17134 = 14;
        internal const int ViewPreloadBudgetMsV17134 = 5;
        internal const int ViewPreloadMaxV17134 = 8;
        internal const int ViewPreloadGapMsV189 = 12;
        internal const System.Windows.Threading.DispatcherPriority GalleryChunkPriorityV189 = System.Windows.Threading.DispatcherPriority.Background;
        void UpdateGalleryProgressV17134()
        {
            if (galleryProgressWrapV17134 == null) return;
            int total = 0, built = 0;
            foreach (var e in galleryEntriesV17100)
                if (!e.IsHeader) { total++; if (e.Built) built++; }
            bool show = galleryModeV1780 && total > 0 && built < total;
            galleryPanelProgressOnV213 = show;   // v2.1.3: logical state; the green bar itself is never shown
            galleryProgressWrapV17134.Visibility = Visibility.Collapsed;   // v2.1.3: replaced by the bottom-right progress pill
            if (show)
            {
                galleryProgressBarV17134.Maximum = total;
                galleryProgressBarV17134.Value = built;
                galleryProgressTextV17134.Text = "Loading panels " + built + " / " + total;
            }
            SyncProgressPillV213();   // v2.1.3
        }
        UIElement tableHostV1780;
        int galleryRefreshSeqV1780;
        // v1.7.93: incremental panel building. First chunk builds inline so
        // something shows immediately; the rest build in small chunks at
        // Dispatcher Background priority, yielding to input/scan/connect
        // work between chunks. A newer refresh bumps the sequence and the
        // stale chunk chain cancels itself.
        // v1.7.96 (Eric): panels load ONE BY ONE like the regular list —
        // chunk of 1, first panel inline immediately, each next panel on
        // its own Background dispatcher turn, so something is visible
        // right away and panels stream in individually.
        internal const int GalleryChunkSizeV1793 = 1;
        // v1.7.100 (Eric): gallery is append-only / incremental during scan
        // streaming. Previously every list update (streamed row, filter,
        // scan completion, empty-state refresh) cleared the panel and
        // restarted the one-by-one build from panel #1, so panels visibly
        // restarted their count on each update. Now RefreshGalleryV1780
        // reconciles the desired rows against existing card entries:
        // unchanged cards are reused in place (same element, thumbnails
        // and descriptions intact), only new rows append (one by one)
        // and only changed rows rebuild their own card. Removed rows
        // drop out (kept in a small cache so clearing a filter reuses
        // their cards instead of rebuilding).
        class GalleryEntryV17100
        {
            public string Key;
            public ComponentRow Row;          // null for section headers
            public string Section;
            public bool IsHeader;
            public int Count;                 // header: rows in section
            public bool Collapsed;            // header: category collapsed (shared with details list)
            public string HeaderSig = "";     // v1.8.1: category header action buttons state
            public Border Element;            // card / header host, null while pending
            public Border Thumb;
            public string Url = "";
            public string ModDir = "";   // v1.7.130: thumbnail cache identity
            public string Sig = "";
            public bool Built { get { return Element != null; } }
            public bool Compact;              // v1.7.119: card variant (both preloaded)
            public bool Smash;                // v1.7.119: page variant (both preloaded)
            public bool PreloadOnly;          // built in background, not currently shown
        }
        readonly List<GalleryEntryV17100> galleryEntriesV17100 = new List<GalleryEntryV17100>();
        readonly Dictionary<string, GalleryEntryV17100> galleryEntryCacheV17100 =
            new Dictionary<string, GalleryEntryV17100>(StringComparer.OrdinalIgnoreCase);
        bool galleryChunkScheduledV17100;
        internal int GalleryChunksRunForTestV189, GalleryChunksCancelledForTestV189, GalleryChunkLargestForTestV189;
        internal Action GalleryChunkHookForTestV189;
        internal bool GalleryChunkScheduledForTestV189 { get { return galleryChunkScheduledV17100; } }
        public int GalleryPendingForTestV1793
        {
            get { return galleryEntriesV17100.Count(e => !e.IsHeader && !e.Built); }
        }
        public void PumpGalleryForTestV1793()
        {
            int guard = 0;
            while (GalleryPendingForTestV1793 > 0 && guard++ < 100000) BuildGalleryChunkV1793(galleryRefreshSeqV1780);
        }
        // v1.7.130 (Eric: thumbnails reload on page switch): before
        // a built card is discarded for a rebuild (row resolved /
        // signature changed / row object replaced), remember its
        // finished thumbnail in the in-memory cache keyed by mod
        // and source URL, so the rebuilt panel paints it
        // synchronously from MakeBox instead of placeholder ->
        // folder walk -> internet fetch all over again.
        void StashThumbV17130(GalleryEntryV17100 e)
        {
            try
            {
                if (e == null || e.Thumb == null) return;
                var bmp = ModThumbnailsV161.ExtractImageSource(e.Thumb) as BitmapSource;
                if (bmp == null) return;
                string name = e.Row != null ? e.Row.Component : "";
                string kind = Convert.ToString(e.Thumb.DataContext);
                if (kind != ModThumbnailsV161.ThumbKindOfflineV17129
                    && kind != ModThumbnailsV161.ThumbKindUnsourcedV17129
                    && kind != ModThumbnailsV161.ThumbKindOnlineV17129)
                    kind = string.IsNullOrEmpty(e.Url)
                        ? ModThumbnailsV161.ThumbKindUnsourcedV17129
                        : ModThumbnailsV161.ThumbKindOnlineV17129;
                ModThumbnailsV161.RememberThumbV17130(e.ModDir, name, kind, bmp);
                if (!string.IsNullOrEmpty(e.Url)) ModThumbnailsV161.RememberOnlineThumbV17130(e.Url, bmp);
            }
            catch { }
        }
        string GalleryRowKeyV17100(ComponentRow r)
        {
            return ((r.ModFolder ?? "") + "|" + (r.Component ?? "") + "|" + (r.SwitchPath ?? "") + "|" + (r.CatalogId ?? "")).ToLowerInvariant();
        }
        // v1.7.110 (Eric): gallery stays loaded across page switches like
        // the details list. Card cache keys are per-page, so switching to
        // the other page parks this page's built cards (thumbnails and
        // descriptions intact) instead of evicting/rebuilding them, and
        // returning reuses every built card immediately -- no one-by-one
        // reload. Only genuinely new/changed rows build.
        string GalleryPagePrefixV17110()
        {
            return activePage == AppPage.Smash ? "smash\u001f" : "switch\u001f";
        }
        public int GalleryCachedCardsForTestV17110
        {
            get { return galleryEntryCacheV17100.Values.Count(e => e.Built && !e.IsHeader); }
        }
        public Border[] GalleryCardsForTestV17110
        {
            get { return galleryEntriesV17100.Where(e => e.Built && !e.IsHeader).Select(e => e.Element).ToArray(); }
        }
        string GalleryCardSigV17100(ComponentRow r) { return GalleryCardSigV17119(r, compactMode, activePage == AppPage.Smash); }
        string GalleryCardSigV17119(ComponentRow r, bool compact, bool smash)
        {
            // Everything the card paints / wires. Description text is
            // excluded: it updates in place when its fetch lands, and
            // rebuilding for it would churn panels during streaming.
            return string.Join("\u001f", new[]
            {
                compact ? "compact" : "full",
                smash ? "smash" : "switch",
                r.Component ?? "", r.Installed ?? "", r.Latest ?? "",
                r.Status ?? "", r.StatusKind ?? "", r.Section ?? "",
                r.IsDisabledState ? "disabled" : "enabled",
                r.ShowLinkSource ? "link" : "update",
                r.ShowDisableToggle ? r.DisableToggleText ?? "" : "",
                SourceUrlV1780(r), r.ModFolder ?? "",
                // v2.1.13: the Conflicts (N) button follows the conflict state/count, so a profile
                // switch or enable/disable toggle that changes conflicts rebuilds just this card.
                r.IsConflictClickable ? "conflict:" + r.ConflictCount + ":" + (r.ConflictTip ?? "") : "noconflict"
            });
        }
        // v1.7.93 (Eric): thumbnails load LAST, viewport-first. Remote
        // thumbnail fetches are not queued when a card builds; they wait
        // until the card is actually on screen (or near it), then queue
        // ahead of description fetches, nearest-to-viewport first. Scrolling
        // lazily queues newly-visible cards. Off-screen cards never fetch.
        class PendingThumbV1793 { public Border Thumb; public Border Card; public string Url; public int Seq; public string ModDir = ""; public string ModName = ""; }   // v1.7.130 mod identity for cache
        readonly List<PendingThumbV1793> pendingThumbsV1793 = new List<PendingThumbV1793>();
        public int PendingThumbsForTestV1793 { get { return pendingThumbsV1793.Count; } }
        void RegisterPendingThumbV1793(Border thumb, Border card, string url, int seq)
        {
            RegisterPendingThumbV17130(thumb, card, url, seq, "", "");
        }
        void RegisterPendingThumbV17130(Border thumb, Border card, string url, int seq, string modDir, string modName)
        {
            if (thumb == null || string.IsNullOrEmpty(url)) return;
            if (Convert.ToString(thumb.Tag).EndsWith(":image", StringComparison.Ordinal)) return;
            if (!pendingThumbSetV17134.Add(thumb)) return;   // v1.7.134 O(1); reused cards re-register
            pendingThumbsV1793.Add(new PendingThumbV1793 { Thumb = thumb, Card = card, Url = url, Seq = seq, ModDir = modDir ?? "", ModName = modName ?? "" });
            ScheduleVisibleThumbsV1793();
        }
        bool visibleThumbsScheduledV189;
        void ScheduleVisibleThumbsV1793()
        {
            if (visibleThumbsScheduledV189 || pendingThumbsV1793.Count == 0) return;   // v1.8.9: coalesce
            visibleThumbsScheduledV189 = true;
            try
            {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => { visibleThumbsScheduledV189 = false; ProcessVisibleThumbsV1793(); }));
            }
            catch { visibleThumbsScheduledV189 = false; }
        }
        internal void ProcessVisibleThumbsV1793()
        {
            if (galleryHostV1780 == null || pendingThumbsV1793.Count == 0) return;
            double vh = galleryHostV1780.ActualHeight, vw = galleryHostV1780.ActualWidth;
            var shownCardsV17134 = new HashSet<Border>();
            foreach (var e in galleryEntriesV17100) if (e.Element != null) shownCardsV17134.Add(e.Element);
            var ready = new List<KeyValuePair<double, PendingThumbV1793>>();
            for (int i = pendingThumbsV1793.Count - 1; i >= 0; i--)
            {
                var pt = pendingThumbsV1793[i];
                if (!galleryModeV1780)
                {
                    pendingThumbSetV17134.Remove(pt.Thumb); pendingThumbsV1793.RemoveAt(i);
                    continue;
                }
                // v1.7.100: card filtered/removed out of the desired list:
                // drop its pending thumb (re-registering on reuse). Cards
                // still desired but not yet laid out keep waiting below.
                if (!shownCardsV17134.Contains(pt.Card))
                {
                    pendingThumbSetV17134.Remove(pt.Thumb); pendingThumbsV1793.RemoveAt(i);
                    continue;
                }
                string loading189;
                if (loadingThumbsV189.TryGetValue(pt.Thumb, out loading189))
                {
                    // v1.8.9: wait for the background local/cache lookup before going online.
                    if (vh > 0 && vw > 0)
                    {
                        try
                        {
                            var lr = pt.Card.TransformToAncestor(galleryHostV1780).TransformBounds(new Rect(0, 0, pt.Card.ActualWidth, pt.Card.ActualHeight));
                            if (lr.Bottom >= -220 && lr.Top <= vh + 220) GalleryThumbLoaderV189.Promote(loading189);
                        }
                        catch { }
                    }
                    continue;
                }
                double dist = 0;
                bool visible = vh <= 0 || vw <= 0;   // no layout yet: don't starve
                if (!visible)
                {
                    try
                    {
                        var r = pt.Card.TransformToAncestor(galleryHostV1780)
                            .TransformBounds(new Rect(0, 0, pt.Card.ActualWidth, pt.Card.ActualHeight));
                        visible = r.Bottom >= -220 && r.Top <= vh + 220 && r.Right >= -60 && r.Left <= vw + 60;
                        dist = Math.Abs((r.Top + r.Bottom) / 2 - vh / 2);
                    }
                    catch { visible = false; }   // not in visual tree yet; retry on scroll/layout
                }
                if (visible) { ready.Add(new KeyValuePair<double, PendingThumbV1793>(dist, pt)); pendingThumbSetV17134.Remove(pt.Thumb); pendingThumbsV1793.RemoveAt(i); }
            }
            ready.Sort((a, b) => a.Key.CompareTo(b.Key));   // viewport-centre first
            foreach (var kv in ready)
            {
                var pt = kv.Value;
                var cardRef = pt.Card;
                var thumbRef = pt.Thumb;
                Func<bool> validFn = () => galleryModeV1780 && galleryShownKeysV17134.Count >= 0 && shownCardsV17134.Contains(cardRef);
                EnsureRemoteThumbV17130(thumbRef, pt.Url, validFn, pt.ModDir, pt.ModName);   // v1.7.130 (v1.8.9: local art already resolved by GalleryThumbLoaderV189)
            }
        }
        System.Windows.Threading.DispatcherTimer galleryRefreshTimerV1789;
        // v1.7.89: rows stream in one by one during a scan; rebuild gallery
        // panels debounced instead of per row (cards build thumbnails).
        // v1.7.96: 350ms -> 75ms so streamed panels appear with minimal delay.
        internal void ScheduleGalleryRefreshV1789()
        {
            if (!galleryModeV1780 || galleryPanelV1780 == null) return;
            if (galleryRefreshTimerV1789 == null)
            {
                galleryRefreshTimerV1789 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
                galleryRefreshTimerV1789.Tick += (s, e) => { galleryRefreshTimerV1789.Stop(); if (!emptyOverlayShowV1787) RefreshGalleryV1780(); };
            }
            galleryRefreshTimerV1789.Stop(); galleryRefreshTimerV1789.Start();
        }

        internal Border BuildGalleryToggleV1780()
        {
            galleryToggleTextV1780 = new TextBlock
            {
                Text = "Gallery", FontSize = 12, FontWeight = FontWeights.SemiBold,
                Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Tag = "GalleryToggleTextV1780",
                Margin = new Thickness(6, 0, 0, 0)
            };
            // v1.7.82: true 4-squares icon — 2x2 grid of drawn squares
            // (the old ▦ glyph was not four squares).
            // v1.7.88: ~20% smaller (14->11) and centered. The old 6px
            // squares with 2px left/top margins overflowed their 7px
            // UniformGrid cells, shifting the icon down and right; now
            // each 5px square has symmetric 0.25 margins inside its
            // 5.5px cell and is center-aligned, so nothing overflows.
            galleryIconV1782 = new System.Windows.Controls.Primitives.UniformGrid
            {
                Rows = 2, Columns = 2, Width = 11, Height = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Tag = "GalleryIconV1782"
            };
            for (int i = 0; i < 4; i++)
                galleryIconV1782.Children.Add(new System.Windows.Shapes.Rectangle
                {
                    Width = 5, Height = 5, RadiusX = 1, RadiusY = 1, Fill = Fg,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0.25)
                });
            var toggleRowV1782 = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            toggleRowV1782.Children.Add(galleryIconV1782);
            toggleRowV1782.Children.Add(galleryToggleTextV1780);
            galleryToggleV1780 = new Border
            {
                Child = toggleRowV1782, CornerRadius = new CornerRadius(12),
                Padding = new Thickness(11, 3, 11, 3), Margin = new Thickness(8, 0, 0, 0),
                Background = Panel2, Cursor = Cursors.Hand, Tag = "GalleryToggleV1780",
                ToolTip = "Gallery view: medium panels with thumbnails and short descriptions instead of the table. Only one List View (Gallery or Details) can be on at a time."
            };
            galleryToggleV1780.MouseLeftButtonUp += (s, e) => SetGalleryModeV1780(!galleryModeV1780, true);
            return galleryToggleV1780;
        }

        // v1.8.0: 4 cached gallery containers (Switch/Smash x Regular/Compact) so
        // switching views or pages is an O(1) Visibility toggle with preserved scroll offsets.
        readonly ScrollViewer[] galleryScrollSlotsV180 = new ScrollViewer[4];
        readonly WrapPanel[] galleryPanelSlotsV180 = new WrapPanel[4];
        readonly bool[] gallerySlotBuiltV181 = new bool[4];
        readonly string[] gallerySlotFingerprintV181 = new string[4];
        readonly List<GalleryEntryV17100>[] gallerySlotEntriesV181 = new List<GalleryEntryV17100>[] {
            new List<GalleryEntryV17100>(), new List<GalleryEntryV17100>(),
            new List<GalleryEntryV17100>(), new List<GalleryEntryV17100>()
        };
        int activeGallerySlotV180 = -1;
        public int GallerySlotCountForTestV180 { get { return galleryScrollSlotsV180.Length; } }
        public int ActiveGallerySlotForTestV180 { get { return activeGallerySlotV180; } }
        public ScrollViewer GetGallerySlotScrollForTestV180(int slot) { return (slot >= 0 && slot < 4) ? galleryScrollSlotsV180[slot] : null; }
        public WrapPanel GetGallerySlotPanelForTestV180(int slot) { return (slot >= 0 && slot < 4) ? galleryPanelSlotsV180[slot] : null; }
        public int GalleryFastPathHitsForTestV181;
        public int GalleryFullReconcilesForTestV181;

        int ComputeGallerySlotV180()
        {
            return (activePage == AppPage.Smash ? 2 : 0) + (compactMode ? 1 : 0);
        }

        // v1.8.1: already-built inactive slots stay Visibility.Hidden (with IsHitTestVisible=false,
        // Focusable=false, ZIndex=0) so WPF preserves their measured/arranged layout in the visual tree
        // and switching back does ZERO Measure/Arrange (~1ms GPU compositing flip). Unbuilt slots stay
        // Collapsed until first populated so startup stays fast.
        internal void SwitchActiveGallerySlotV180()
        {
            if (galleryScrollSlotsV180[0] == null) return;
            int slot = ComputeGallerySlotV180();
            if (slot == activeGallerySlotV180 && galleryHostV1780 != null && galleryPanelV1780 != null) return;
            activeGallerySlotV180 = slot;
            for (int i = 0; i < 4; i++)
            {
                var sv = galleryScrollSlotsV180[i];
                if (sv == null) continue;
                if (i == slot)
                {
                    sv.Visibility = Visibility.Visible;
                    sv.IsHitTestVisible = true;
                    sv.Focusable = true;
                    System.Windows.Controls.Panel.SetZIndex(sv, 1);
                }
                else
                {
                    sv.Visibility = gallerySlotBuiltV181[i] ? Visibility.Hidden : Visibility.Collapsed;
                    sv.IsHitTestVisible = false;
                    sv.Focusable = false;
                    System.Windows.Controls.Panel.SetZIndex(sv, 0);
                }
            }
            galleryHostV1780 = galleryScrollSlotsV180[slot];
            galleryPanelV1780 = galleryPanelSlotsV180[slot];
        }

        string ComputeGallerySlotFingerprintV181(List<ComponentRow> rows)
        {
            var sb = new System.Text.StringBuilder(160);
            sb.Append(activePage == AppPage.Smash ? "S" : "W").Append('|')
              .Append(compactMode ? "C" : "R").Append('|')
              .Append(sectionFilter ?? "").Append('|')
              .Append(searchQuery ?? "").Append('|')
              .Append(statusFilter ?? "").Append('|')
              .Append(sortKey ?? "").Append('|')
              .Append(sortFlipped ? "1" : "0").Append('|')
              .Append(rows.Count).Append('|');
            if (collapsedCategoriesV1420.Count > 0)
            {
                var cols = collapsedCategoriesV1420.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                for (int ci = 0; ci < cols.Count; ci++) sb.Append(cols[ci]).Append(',');
            }
            sb.Append('|');
            int h = 17;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                unchecked
                {
                    h = h * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(r);
                    h = h * 31 + (r.Status != null ? r.Status.GetHashCode() : 0);
                    h = h * 31 + (r.Section != null ? r.Section.GetHashCode() : 0);
                    h = h * 31 + (r.ShowDisableToggle ? 1 : 0);
                    h = h * 31 + (DisableToggle.IsDisabledRow(r) ? 2 : 0);
                    h = h * 31 + (r.ShowLinkSource ? 4 : 0);
                }
            }
            sb.Append(h);
            return sb.ToString();
        }

        void MarkGallerySlotWarmIfCompleteV181(int slot, string fp)
        {
            if (slot < 0 || slot >= 4) return;
            if (galleryPanelV1780 == null || galleryEntriesV17100.Count == 0) return;
            for (int i = 0; i < galleryEntriesV17100.Count; i++)
            {
                var e = galleryEntriesV17100[i];
                if (!e.Built) return;
            }
            gallerySlotBuiltV181[slot] = true;
            if (!string.IsNullOrEmpty(fp)) gallerySlotFingerprintV181[slot] = fp;
            gallerySlotEntriesV181[slot].Clear();
            gallerySlotEntriesV181[slot].AddRange(galleryEntriesV17100);
        }

        internal UIElement BuildGalleryHostV1780()
        {
            for (int i = 0; i < 4; i++)
            {
                var wp = new WrapPanel { Tag = "GalleryPanelV1780", Margin = new Thickness(2, 0, 2, 2) };
                var sv = new ScrollViewer
                {
                    Content = wp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Tag = "GalleryHostV1780",
                    Visibility = Visibility.Collapsed
                };
                sv.ScrollChanged += (s, e) =>
                {
                    if (e.VerticalChange != 0 && e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0) ScrollActivityV189.Note();   // v1.8.9
                    ScheduleVisibleThumbsV1793();
                };
                sv.SizeChanged += (s, e) => ScheduleVisibleThumbsV1793();
                galleryPanelSlotsV180[i] = wp;
                galleryScrollSlotsV180[i] = sv;
            }
            SwitchActiveGallerySlotV180();
            // v1.7.134 (Eric): progress bar while panels populate
            // one by one after a view/page switch; the switch itself
            // is instant (first panel + buttons inline, rest stream).
            galleryProgressBarV17134 = new ProgressBar
            {
                Height = 6, Minimum = 0, Maximum = 1, Value = 0,
                Tag = "GalleryProgressBarV17134", Margin = new Thickness(0, 2, 0, 0)
            };
            galleryProgressTextV17134 = TxtV1780("", 11, Muted, false);
            galleryProgressTextV17134.Tag = "GalleryProgressTextV17134";
            var progStack = new StackPanel();
            progStack.Children.Add(galleryProgressTextV17134);
            progStack.Children.Add(galleryProgressBarV17134);
            galleryProgressWrapV17134 = new Border
            {
                Child = progStack, Tag = "GalleryProgressV17134",
                Background = Panel2, CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 4, 10, 6), Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Bottom,
                Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            galleryHostWrapV17134 = new Grid
            {
                Visibility = Visibility.Collapsed, Tag = "GalleryHostWrapV17134"
            };
            for (int i = 0; i < 4; i++)
                galleryHostWrapV17134.Children.Add(galleryScrollSlotsV180[i]);
            galleryHostWrapV17134.Children.Add(galleryProgressWrapV17134);
            return galleryHostWrapV17134;
        }

        internal void SetGalleryModeV1780(bool on, bool save)
        {
            // v1.7.99 (Eric): exclusive List Views - turning Gallery on
            // turns Details off, so both never show as enabled (Details
            // did nothing while gallery panels were showing). Startup
            // restores Details first, then Gallery, so a persisted
            // gallery view wins over the Details default/pref.
            if (on && listDetailsModeV1797 && !viewModeSwitchingV1799)
            {
                viewModeSwitchingV1799 = true;
                try { SetListDetailsModeV1797(false, save); }
                finally { viewModeSwitchingV1799 = false; }
            }
            galleryModeV1780 = on;
            if (galleryToggleV1780 != null)
            {
                galleryToggleV1780.Background = on ? Accent : Panel2;
                galleryToggleTextV1780.Foreground = on ? Brushes.White : Fg;
                galleryToggleTextV1780.Text = on ? "Gallery ✓" : "Gallery";   // v1.7.82: checkmark when on
                if (galleryIconV1782 != null)
                    foreach (var sq in galleryIconV1782.Children)
                    {
                        var rect = sq as System.Windows.Shapes.Rectangle;
                        if (rect != null) rect.Fill = on ? Brushes.White : Fg;
                    }
            }
            if (save) PersistListViewV17111();
            // v1.7.87: host visibility is owned by UpdateDisconnectedListUiV152
            // so toggling gallery (or restoring the persisted preference at
            // launch) can never hide the disconnected / connected-empty
            // overlay. Refresh only when the gallery will actually be shown.
            int refreshSeqBeforeV17100 = galleryRefreshSeqV1780;
            UpdateDisconnectedListUiV152();
            // v1.7.100: UpdateDisconnectedListUiV152 already refreshes the
            // gallery when it is the visible host. Refreshing again here
            // built a second panel inline (append-only progress), breaking
            // the one-by-one pacing (and self-test checks 62/64/68, which
            // assert exactly one panel after toggling gallery on). Only
            // refresh here if that call did not (early return in ctor).
            if (on && !emptyOverlayShowV1787 && galleryRefreshSeqV1780 == refreshSeqBeforeV17100)
                RefreshGalleryV1780();
            ScheduleViewPreloadDeferredV17134();   // v1.7.134: after the switch paints, not during it
        }

        internal void RefreshGalleryV1780()
        {
            SwitchActiveGallerySlotV180();
            if (!galleryModeV1780 || galleryPanelV1780 == null) return;
            int seq = ++galleryRefreshSeqV1780;   // v1.7.100: counts refreshes (SetGalleryMode dedupe); card reuse is by entry key/sig, not seq
            galleryChunkScheduledV17100 = false;   // v1.8.9: any in-flight chunk chain of an older generation cancels itself
            var rows = new List<ComponentRow>();
            try
            {
                var view = grid != null ? grid.ItemsSource as ICollectionView : null;
                if (view != null) foreach (var o in view) { var r = o as ComponentRow; if (r != null) rows.Add(r); }
            }
            catch { }
            if (rows.Count == 0)
            {
                // v1.7.118 (Eric): mods disappeared at random. Root cause:
                // ResetLiveView clears viewRows then ApplyRowFilter refreshes
                // the gallery against the momentarily-empty view, wiping every
                // panel; SyncLiveView then repopulates rows with no gallery
                // refresh, so panels stayed gone. If rows are expected
                // (allRows pass section+filter) but the bound view is
                // transiently empty, keep existing panels and retry shortly.
                int expectedV17118 = 0;
                try { expectedV17118 = allRows.Count(r => (sectionFilter == "All" || r.Section == sectionFilter) && RowPassesFilter(r)); } catch { }
                if (expectedV17118 > 0 && galleryEntriesV17100.Any(e => e.Built && !e.IsHeader))
                {
                    ScheduleGalleryRefreshV1789();
                    ScheduleGalleryChunkV1793(seq);   // v1.8.9: keep the retained panels building
                    return;
                }
                // v1.7.87: distinct empty texts. Disconnected / connected-empty
                // never reach here (overlay outranks gallery); this is either
                // still loading, or mods exist but the filter hides them all.
                // v1.7.100: park built/pending entries in the cache so rows
                // coming back (filter cleared, scan lands) reuse their cards.
                foreach (var e in galleryEntriesV17100) galleryEntryCacheV17100[e.Key] = e;
                galleryEntriesV17100.Clear();
                galleryShownKeysV17134.Clear();
                UpdateGalleryProgressV17134();
                if (activeGallerySlotV180 >= 0 && activeGallerySlotV180 < 4)
                {
                    gallerySlotBuiltV181[activeGallerySlotV180] = false;
                    gallerySlotFingerprintV181[activeGallerySlotV180] = null;
                    gallerySlotEntriesV181[activeGallerySlotV180].Clear();
                }
                galleryPanelV1780.Children.Clear();
                string emptyMsgV1787 = allRows.Count > 0
                    ? "No mods match your search/filter."
                    : (scanLoading || EmptyListStateV1787() == "loading" ? "Loading mods\u2026" : "No mods to show.");
                var emptyTxtV1787 = TxtV1780(emptyMsgV1787, 13, Muted, false);
                emptyTxtV1787.Tag = "GalleryEmptyTextV1787";
                emptyTxtV1787.Margin = new Thickness(8, 8, 0, 0);
                galleryPanelV1780.Children.Add(emptyTxtV1787);
                return;
            }
            // v1.8.1: Slot Fingerprint Fast-Path -- if this cached slot is already built
            // and matches the exact rows/filter/sort/collapse fingerprint, skip Reconcile
            // and card iteration completely (O(1) visibility flip).
            int curSlotV181 = activeGallerySlotV180;
            string slotFpV181 = ComputeGallerySlotFingerprintV181(rows);
            if (curSlotV181 >= 0 && curSlotV181 < 4
                && gallerySlotBuiltV181[curSlotV181]
                && gallerySlotFingerprintV181[curSlotV181] == slotFpV181
                && galleryPanelV1780.Children.Count > 0
                && gallerySlotEntriesV181[curSlotV181].Count > 0)
            {
                var cachedSlotEntries = gallerySlotEntriesV181[curSlotV181];
                bool allIntact = true;
                for (int ci = 0; ci < cachedSlotEntries.Count; ci++)
                {
                    if (!cachedSlotEntries[ci].Built) { allIntact = false; break; }
                    // v2.1.12: a cached card painted for a different enabled/disabled state (e.g. the
                    // previous ARCropolis profile) must not be shown as-is by the fast path.
                    var ceV2112 = cachedSlotEntries[ci];
                    if (!ceV2112.IsHeader && ceV2112.Row != null && ceV2112.Sig != GalleryCardSigV17119(ceV2112.Row, ceV2112.Compact, ceV2112.Smash))
                    { allIntact = false; break; }
                }
                if (allIntact)
                {
                    if (galleryEntriesV17100.Count > 0)
                    {
                        foreach (var oldE in galleryEntriesV17100) galleryEntryCacheV17100[oldE.Key] = oldE;
                    }
                    galleryEntriesV17100.Clear();
                    galleryEntriesV17100.AddRange(cachedSlotEntries);
                    galleryShownKeysV17134.Clear();
                    for (int ci = 0; ci < cachedSlotEntries.Count; ci++)
                        galleryShownKeysV17134.Add(cachedSlotEntries[ci].Key);
                    GalleryFastPathHitsForTestV181++;
                    UpdateGalleryProgressV17134();
                    ScheduleVisibleThumbsV1793();
                    ScheduleViewPreloadDeferredV17134();
                    return;
                }
            }
            GalleryFullReconcilesForTestV181++;
            if (curSlotV181 >= 0 && curSlotV181 < 4)
            {
                // v1.8.9: the slot is only warm again once this rebuild finishes; otherwise a second
                // refresh mid-build took the fast path back to the previous rows and stalled the build.
                gallerySlotBuiltV181[curSlotV181] = false;
                gallerySlotEntriesV181[curSlotV181].Clear();
                gallerySlotFingerprintV181[curSlotV181] = slotFpV181;
            }

            // Desired sequence: section header (on section change) + cards.
            var desired = new List<GalleryEntryV17100>();
            var keyCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var sectionCountsV17134 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var r0 in rows)
            {
                int c0; sectionCountsV17134.TryGetValue(r0.Section ?? "", out c0);
                sectionCountsV17134[r0.Section ?? ""] = c0 + 1;
            }
            string lastSection = null;
            for (int ri = 0; ri < rows.Count; ri++)
            {
                var r = rows[ri];
                if (r.Section != lastSection)
                {
                    lastSection = r.Section;
                    string hk = "\u00a7" + (lastSection ?? "");
                    int hc; keyCounts.TryGetValue(hk, out hc); keyCounts[hk] = hc + 1;
                    int sectionCount; sectionCountsV17134.TryGetValue(lastSection ?? "", out sectionCount);
                    desired.Add(new GalleryEntryV17100 { Key = GalleryPagePrefixV17110() + (compactMode ? "compact\u001f" : "full\u001f") + hk + "#" + hc, Section = lastSection, IsHeader = true, Count = sectionCount, Collapsed = IsCategoryCollapsedV1420(lastSection), HeaderSig = ComputeGalleryHeaderSigV181(lastSection, rows) });
                }
                // v1.7.118 (Eric): gallery categories collapse like details
                // (same collapsedCategoriesV1420 set, so both views agree).
                // Collapsed rows are omitted from desired; their built cards
                // park in the cache and return instantly on expand.
                if (IsCategoryCollapsedV1420(r.Section)) continue;
                string rk = GalleryRowKeyV17100(r);
                int rc; keyCounts.TryGetValue(rk, out rc); keyCounts[rk] = rc + 1;
                desired.Add(new GalleryEntryV17100 { Key = GalleryPagePrefixV17110() + (compactMode ? "compact\u001f" : "full\u001f") + rk + "#" + rc, Row = r, Section = r.Section, Compact = compactMode, Smash = activePage == AppPage.Smash });
            }
            // Reconcile: reuse unchanged entries, rebuild only changed,
            // append only new. Nothing already built is thrown away.
            var oldByKey = new Dictionary<string, GalleryEntryV17100>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in galleryEntriesV17100) oldByKey[e.Key] = e;
            var next = new List<GalleryEntryV17100>();
            foreach (var d in desired)
            {
                GalleryEntryV17100 e;
                if (!oldByKey.TryGetValue(d.Key, out e) && !galleryEntryCacheV17100.TryGetValue(d.Key, out e))
                    e = d;
                else
                {
                    oldByKey.Remove(d.Key);
                    galleryEntryCacheV17100.Remove(d.Key);
                    if (e.IsHeader)
                    {
                        if (e.Built && (e.Count != d.Count || e.Collapsed != d.Collapsed || e.HeaderSig != d.HeaderSig))
                        {
                            galleryPanelV1780.Children.Remove(e.Element);
                            e.Element = null;
                        }
                        e.Count = d.Count; e.Collapsed = d.Collapsed; e.HeaderSig = d.HeaderSig;
                    }
                    else
                    {
                        string sig = GalleryCardSigV17100(d.Row);
                        // A different row object (closures would be stale)
                        // or a changed signature rebuilds only this card.
                        if (e.Built && (!ReferenceEquals(e.Row, d.Row) || e.Sig != sig))
                        {
                            StashThumbV17130(e);   // v1.7.130: rebuilt card repaints from cache, no reload
                            pendingThumbsV1793.RemoveAll(pt => { if (ReferenceEquals(pt.Card, e.Element)) { pendingThumbSetV17134.Remove(pt.Thumb); return true; } return false; });
                            galleryPanelV1780.Children.Remove(e.Element);
                            e.Element = null; e.Thumb = null; e.Url = "";
                        }
                        e.Row = d.Row; e.Section = d.Section; e.Sig = sig; e.Compact = d.Compact; e.Smash = d.Smash; e.PreloadOnly = false;
                    }
                }
                if (!e.IsHeader && e.Sig.Length == 0) e.Sig = GalleryCardSigV17100(e.Row);
                next.Add(e);
            }
            foreach (var leftover in oldByKey.Values)
            {
                // v1.8.0: only detach elements that belong to the CURRENT slot's WrapPanel;
                // cards from the other 3 cached slots remain attached for instant 0ms switch-back.
                if (leftover.Element != null && ReferenceEquals(System.Windows.Media.VisualTreeHelper.GetParent(leftover.Element), galleryPanelV1780))
                    galleryPanelV1780.Children.Remove(leftover.Element);
                galleryEntryCacheV17100[leftover.Key] = leftover;   // filter-clear reuse
            }
            galleryEntriesV17100.Clear();
            galleryEntriesV17100.AddRange(next);
            galleryShownKeysV17134.Clear();
            foreach (var e in next) galleryShownKeysV17134.Add(e.Key);
            // Drop any empty-state text, then order built elements to match
            // the desired sequence (moves only; elements are not rebuilt).
            for (int i = galleryPanelV1780.Children.Count - 1; i >= 0; i--)
            {
                var fe = galleryPanelV1780.Children[i] as FrameworkElement;
                if (fe != null && Convert.ToString(fe.Tag) == "GalleryEmptyTextV1787")
                    galleryPanelV1780.Children.RemoveAt(i);
            }
            // v1.7.134: one-pass ordering. The old IndexOf+Remove+
            // Insert per card was O(n^2) and invalidated WrapPanel
            // layout on every move -- a visible stall on page switch
            // with 200+ built panels. Compare first; rebuild the
            // child list once only when order actually differs.
            bool orderOkV17134 = true; int pos = 0;
            foreach (var e in galleryEntriesV17100)
            {
                if (!e.Built) continue;
                if (pos >= galleryPanelV1780.Children.Count
                    || !ReferenceEquals(galleryPanelV1780.Children[pos], e.Element)) { orderOkV17134 = false; break; }
                pos++;
            }
            if (orderOkV17134 && pos != galleryPanelV1780.Children.Count) orderOkV17134 = false;
            if (!orderOkV17134)
            {
                galleryPanelV1780.Children.Clear();
                foreach (var e in galleryEntriesV17100)
                    if (e.Built) galleryPanelV1780.Children.Add(e.Element);
            }
            foreach (var e in galleryEntriesV17100)
                if (e.Built && !e.IsHeader && e.Thumb != null)
                    RegisterPendingThumbV17130(e.Thumb, e.Element, e.Url, seq, e.ModDir, e.Row != null ? e.Row.Component : "");
            // One new/changed panel inline (immediate progress), the rest
            // one by one in the background. Already-built panels stay put.
            BuildGalleryChunkV1793(seq);
            MarkGallerySlotWarmIfCompleteV181(curSlotV181, slotFpV181);
            ScheduleGalleryChunkV1793(galleryRefreshSeqV1780);
            UpdateGalleryProgressV17134();
            ScheduleViewPreloadDeferredV17134();   // v1.7.134: deferred past first paint
        }

        // v1.7.119 (Eric): all currently cached listed mods start a
        // background progress loading every list-view position --
        // gallery full + gallery compact, both pages -- so switching
        // views (Gallery/Details/plain, Compact on/off, page switch)
        // never waits for panels to populate. Details/plain list rows
        // are virtualized DataGrid rows (column visibility + row
        // height only), already instant; the costly part was gallery
        // cards, whose cache key/signature included Compact, so every
        // compact toggle rebuilt one by one. Cards are now cached per
        // variant and the inactive variants build one per Background
        // dispatcher turn, yielding to input/scan work.
        readonly Queue<GalleryEntryV17100> viewPreloadQueueV17119 = new Queue<GalleryEntryV17100>();
        bool viewPreloadScheduledV17119;
        public int ViewPreloadPendingForTestV17119 { get { return viewPreloadQueueV17119.Count; } }
        public int ViewPreloadCachedForTestV17119
        {
            get { return galleryEntryCacheV17100.Values.Count(e => e.Built && !e.IsHeader); }
        }
        bool viewPreloadDeferredV17134;
        // v1.7.134 (Eric): scheduling preload used to run
        // synchronously inside every view/page switch (O(n^2) scans),
        // stalling the switch itself. Defer it to a Background turn
        // after the switch has painted; coalesce repeat requests.
        internal void ScheduleViewPreloadDeferredV17134()
        {
            if (viewPreloadDeferredV17134) return;
            viewPreloadDeferredV17134 = true;
            try
            {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                {
                    viewPreloadDeferredV17134 = false;
                    ScheduleViewPreloadV17119();
                }));
            }
            catch { viewPreloadDeferredV17134 = false; ScheduleViewPreloadV17119(); }
        }
        internal void ScheduleViewPreloadV17119()
        {
            try
            {
                var pages = new List<KeyValuePair<bool, List<ComponentRow>>>();
                pages.Add(new KeyValuePair<bool, List<ComponentRow>>(false,
                    switchRows.Count > 0 ? switchRows : (activePage == AppPage.Switch ? allRows : switchRows)));
                pages.Add(new KeyValuePair<bool, List<ComponentRow>>(true,
                    smashRows.Count > 0 ? smashRows : (activePage == AppPage.Smash ? allRows : smashRows)));
                // v1.7.128 priority (current page current view ->
                // compact -> regular -> details, then other page),
                // v1.7.134 O(n): shown/queued lookups are hash sets
                // (was Any/FirstOrDefault per row per variant), and
                // each page's rows are section-ordered once, not
                // once per variant.
                bool curSmash128 = activePage == AppPage.Smash;
                int curKind128 = CurrentViewKindV17128();
                var queuedByKeyV17134 = new Dictionary<string, GalleryEntryV17100>(StringComparer.OrdinalIgnoreCase);
                foreach (var q in viewPreloadQueueV17119) queuedByKeyV17134[q.Key] = q;
                foreach (var pg in pages.OrderBy(p => p.Key == curSmash128 ? 0 : 1))
                {
                    var ordered = pg.Value.Where(r => r != null)
                        .OrderBy(r => SectionMap.OrderOf(r.Section)).ToList();
                    foreach (bool compact in new[] { true, false }
                        .OrderBy(c => BackgroundViewRankV17128(true, c ? 0 : 1, curKind128)))
                    {
                        var keyCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        foreach (var r in ordered)
                        {
                            string rk = GalleryRowKeyV17100(r);
                            int rc; keyCounts.TryGetValue(rk, out rc); keyCounts[rk] = rc + 1;
                            string key = (pg.Key ? "smash\u001f" : "switch\u001f")
                                + (compact ? "compact\u001f" : "full\u001f") + rk + "#" + rc;
                            if (galleryShownKeysV17134.Contains(key)) continue;   // shown variant builds via gallery chunk
                            if (r.StatusKind == "checking" && !isTestMode && !Program.SelfTestRunV1422 && ((scanLoading && !bgPromotedV165) || (bgRunningV165 && bgPanelPhaseV17126 == 0))) continue;   // v1.8.9: would be rebuilt once resolved
                            GalleryEntryV17100 e;
                            string sig = GalleryCardSigV17119(r, compact, pg.Key);
                            if (galleryEntryCacheV17100.TryGetValue(key, out e)
                                && e.Built && ReferenceEquals(e.Row, r) && e.Sig == sig) continue;
                            GalleryEntryV17100 queued128;
                            if (queuedByKeyV17134.TryGetValue(key, out queued128))
                            { queued128.Row = r; queued128.Sig = sig; continue; }
                            var entry = new GalleryEntryV17100
                            {
                                Key = key, Row = r, Section = r.Section, Compact = compact,
                                Smash = pg.Key, PreloadOnly = true, Sig = sig
                            };
                            viewPreloadQueueV17119.Enqueue(entry);
                            queuedByKeyV17134[key] = entry;
                        }
                    }
                }
            }
            catch { }
            SortViewPreloadQueueV17128();
            PumpViewPreloadV17119();
        }
        // v1.7.128 (Eric): view kinds for background priority:
        // 0 compact gallery, 1 regular gallery, 2 details list
        // (plain list counts as the list view). The order within a
        // page is: current view first, then compact, regular,
        // details (duplicates dropped) -- and the same order then
        // applies to the other page.
        internal int CurrentViewKindV17128()
        {
            return galleryModeV1780 ? (compactMode ? 0 : 1) : 2;
        }
        public static int[] BackgroundViewOrderV17128(int currentKind)
        {
            var order = new List<int>();
            foreach (int k in new[] { currentKind, 0, 1, 2 })
                if (!order.Contains(k)) order.Add(k);
            return order.ToArray();
        }
        public static int BackgroundViewRankV17128(bool currentPage, int kind, int currentKind)
        {
            // v1.7.134: allocation-free (was building the order
            // list/array on every call, inside queue sorts).
            int idx;
            if (kind == currentKind) idx = 0;
            else if (kind < 0 || kind > 2) idx = 9;
            else
            {
                idx = 1;
                for (int k = 0; k < kind; k++) if (k != currentKind) idx++;
            }
            return (currentPage ? 0 : 10) + idx;
        }
        // Re-sort the pending queue to the v1.7.128 priority (stable
        // within a group, so section/row order is preserved). Called
        // whenever panels are scheduled, so a view or page change
        // immediately re-prioritizes work already queued.
        internal void SortViewPreloadQueueV17128()
        {
            if (viewPreloadQueueV17119.Count > 1)
            {
                bool curSmash = activePage == AppPage.Smash;
                int curKind = CurrentViewKindV17128();
                var items = viewPreloadQueueV17119.ToList();
                viewPreloadQueueV17119.Clear();
                foreach (var e in items.OrderBy(x => BackgroundViewRankV17128(
                    x.Smash == curSmash, x.Compact ? 0 : 1, curKind)))
                    viewPreloadQueueV17119.Enqueue(e);
            }
        }
        // v1.7.126 (Eric): built-panel count for one page+variant
        // (shown entries + parked cache, by key), for the background
        // loading % phases.
        internal int GalleryBuiltCountV17126(bool smash, bool compact)
        {
            // v1.7.128 (Eric: switching Switch->Smash, no views
            // prepared): count only FRESH panels -- same row object
            // and same signature the gallery would reuse on switch.
            // Panels built early from disk-cached / still-loading
            // rows go stale when source resolution updates
            // Latest/Status; counting them let the background %
            // reach 100 with a queue full of rebuilds, and every
            // stale panel then rebuilt one by one after the switch.
            var rows = smash ? smashRows : switchRows;
            if (rows.Count == 0 && (activePage == AppPage.Smash) == smash) rows = allRows;
            // v1.7.134: this runs on the 100ms background-% tick;
            // cache the desired-key map (was sort + key strings for
            // every row on every tick). Fingerprint = count + row
            // identity sum + first/last refs; row fields mutating
            // in place don't change keys, and freshness is still
            // checked per panel below via signature.
            long fpV17134 = rows.Count;
            foreach (var r in rows) if (r != null) fpV17134 = fpV17134 * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(r);
            string cacheKeyV17134 = (smash ? "s" : "w") + (compact ? "c" : "f");
            KeyValuePair<long, Dictionary<string, ComponentRow>> cachedDesiredV17134;
            Dictionary<string, ComponentRow> desired;
            if (galleryDesiredCacheV17134.TryGetValue(cacheKeyV17134, out cachedDesiredV17134)
                && cachedDesiredV17134.Key == fpV17134)
                desired = cachedDesiredV17134.Value;
            else
            {
                desired = new Dictionary<string, ComponentRow>(StringComparer.OrdinalIgnoreCase);
                var keyCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows.Where(x => x != null)
                    .OrderBy(x => SectionMap.OrderOf(x.Section)))
                {
                    string rk = GalleryRowKeyV17100(r);
                    int rc; keyCounts.TryGetValue(rk, out rc); keyCounts[rk] = rc + 1;
                    string key = (smash ? "smash\u001f" : "switch\u001f")
                        + (compact ? "compact\u001f" : "full\u001f") + rk + "#" + rc;
                    desired[key] = r;
                }
                galleryDesiredCacheV17134[cacheKeyV17134] =
                    new KeyValuePair<long, Dictionary<string, ComponentRow>>(fpV17134, desired);
            }
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in galleryEntriesV17100.Concat(galleryEntryCacheV17100.Values))
            {
                ComponentRow want;
                if (e.Built && !e.IsHeader && e.Smash == smash && e.Compact == compact
                    && desired.TryGetValue(e.Key, out want)
                    && ReferenceEquals(e.Row, want)
                    && e.Sig == GalleryCardSigV17119(want, compact, smash))
                    keys.Add(e.Key);
            }
            return keys.Count;
        }
        // v1.7.128: re-prioritize to current page (current view,
        // compact, regular, details), then the same order on the
        // other page -- the queue may already hold panels queued
        // before the background phase started. (The smash argument
        // is kept for call-site compatibility; priority is now
        // anchored on the page/view the user is actually on.)
        internal void PrioritizeViewPreloadV17126(bool smash)
        {
            SortViewPreloadQueueV17128();
            PumpViewPreloadV17119();
        }
        public string[] ViewPreloadQueueKeysForTestV17126
        {
            get { return viewPreloadQueueV17119.Select(e => e.Key).ToArray(); }
        }
        public void SetPageRowsForTestV17128(bool smash, List<ComponentRow> rows)
        {
            var list = smash ? smashRows : switchRows;
            list.Clear(); if (rows != null) list.AddRange(rows);
        }
        public int CurrentViewKindForTestV17128 { get { return CurrentViewKindV17128(); } }
        void PumpViewPreloadV17119()
        {
            if (viewPreloadScheduledV17119 || viewPreloadQueueV17119.Count == 0) return;
            viewPreloadScheduledV17119 = true;
            try
            {
                // v1.7.134 (Eric: regular gallery was NOT preloaded
                // when switched to): the old pump built ONE panel
                // per Background turn plus a 12ms gap timer, and
                // paused entirely while busy/scanning -- 200+ mods
                // x 2 variants x 2 pages took minutes, so the
                // regular variant (queued after compact) was still
                // pending at switch time. Now: time-sliced batches
                // (budget per turn, then yield to input/render via
                // a fresh Background turn, no gap timer), and
                // foreground scan/busy only shrinks the budget
                // instead of pausing -- headroom without starvation.
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                {
                    viewPreloadScheduledV17119 = false;
                    if (externalWriteV1435 || ScrollActivityV189.IsScrolling() || (galleryModeV1780 && galleryChunkScheduledV17100))
                    {
                        // v1.8.9: step aside while the user scrolls or the visible gallery is still building.
                        viewPreloadScheduledV17119 = true;
                        var retry = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
                            { Interval = TimeSpan.FromMilliseconds(externalWriteV1435 ? 250 : 100) };
                        retry.Tick += (s2, e2) => { retry.Stop(); viewPreloadScheduledV17119 = false; PumpViewPreloadV17119(); };
                        retry.Start();
                        return;
                    }
                    int budgetMs = (busy || scanLoading) ? ViewPreloadBudgetMsV17134 / 2 : ViewPreloadBudgetMsV17134;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    int builtBatch = 0;
                    while (viewPreloadQueueV17119.Count > 0 && builtBatch < ViewPreloadMaxV17134)
                    {
                        BuildOneViewPreloadV17119();
                        builtBatch++;
                        if (sw.ElapsedMilliseconds >= budgetMs) break;
                    }
                    if (viewPreloadQueueV17119.Count > 0)
                    {
                        // v1.8.9: short breather between preload slices keeps the UI thread mostly idle.
                        viewPreloadScheduledV17119 = true;
                        var gap = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
                            { Interval = TimeSpan.FromMilliseconds(ViewPreloadGapMsV189) };
                        gap.Tick += (s2, e2) => { gap.Stop(); viewPreloadScheduledV17119 = false; PumpViewPreloadV17119(); };
                        gap.Start();
                    }
                }));
            }
            catch { viewPreloadScheduledV17119 = false; }
        }
        System.Windows.Threading.DispatcherTimer viewPreloadThrottleV17128;
        // v1.7.128: background rows stream in / resolve over time;
        // schedule panel preparation as they land (coalesced), not
        // only after the whole background scan finishes -- otherwise
        // switching pages mid-load finds no views prepared.
        internal void ScheduleViewPreloadThrottledV17128()
        {
            try
            {
                if (viewPreloadThrottleV17128 == null)
                {
                    viewPreloadThrottleV17128 = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
                        { Interval = TimeSpan.FromMilliseconds(1200) };   // v1.8.9: fewer re-schedules while rows stream
                    viewPreloadThrottleV17128.Tick += (s, e) =>
                    { viewPreloadThrottleV17128.Stop(); ScheduleViewPreloadV17119(); };
                }
                if (!viewPreloadThrottleV17128.IsEnabled) viewPreloadThrottleV17128.Start();
            }
            catch { }
        }
        public void ScheduleViewPreloadForTestV17119() { ScheduleViewPreloadV17119(); }
        public void PumpViewPreloadForTestV17119()
        {
            int guard = 0;
            while (viewPreloadQueueV17119.Count > 0 && guard++ < 100000) BuildOneViewPreloadV17119();
        }
        void BuildOneViewPreloadV17119()
        {
            if (viewPreloadQueueV17119.Count == 0) return;
            var e = viewPreloadQueueV17119.Dequeue();
            // Stale by the time we get here (row replaced / already shown)?
            if (galleryShownKeysV17134.Contains(e.Key)) return;   // v1.7.134 O(1)
            // Paint/signature from the row as it is NOW (it may have
            // resolved since queueing), so the built panel is fresh
            // and reused on page switch instead of rebuilt.
            e.Sig = GalleryCardSigV17119(e.Row, e.Compact, e.Smash);
            GalleryEntryV17100 old;
            if (galleryEntryCacheV17100.TryGetValue(e.Key, out old)
                && old.Built && ReferenceEquals(old.Row, e.Row) && old.Sig == e.Sig) return;
            if (old != null) StashThumbV17130(old);   // v1.7.130: keep its thumbnail for the rebuild
            e.Element = BuildGalleryCardV1780(e.Row, galleryRefreshSeqV1780, e);
            galleryEntryCacheV17100[e.Key] = e;
        }

        void ScheduleGalleryChunkV1793(int seq)
        {
            if (galleryChunkScheduledV17100 || GalleryPendingForTestV1793 == 0) return;
            galleryChunkScheduledV17100 = true;
            try
            {
                // v1.7.134 (Eric): panels populate one by one with
                // buttons, but in time-sliced batches at Input
                // priority (after input, before background work;
                // render/layout runs between batches). One panel
                // per Background turn meant 200+ layout passes and
                // a long visible trickle; a batch lays out once.
                Dispatcher.BeginInvoke(GalleryChunkPriorityV189, new Action(() =>   // v1.8.9: below Input and Render
                {
                    if (seq != galleryRefreshSeqV1780) { GalleryChunksCancelledForTestV189++; return; }   // superseded by a newer page/filter/compact build
                    galleryChunkScheduledV17100 = false;
                    if (!galleryModeV1780) { UpdateGalleryProgressV17134(); return; }
                    int pendingBefore189 = GalleryPendingForTestV1793;
                    BuildGalleryChunkBatchV17134(seq);
                    GalleryChunksRunForTestV189++;
                    int built189 = pendingBefore189 - GalleryPendingForTestV1793;
                    if (seq == galleryRefreshSeqV1780 && built189 > GalleryChunkLargestForTestV189) GalleryChunkLargestForTestV189 = built189;
                    UpdateGalleryProgressV17134();
                    ScheduleGalleryChunkV1793(galleryRefreshSeqV1780);
                    ScheduleVisibleThumbsV1793();
                    if (GalleryChunkHookForTestV189 != null) GalleryChunkHookForTestV189();
                }));
            }
            catch { galleryChunkScheduledV17100 = false; }
        }
        void BuildGalleryChunkBatchV17134(int seq)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int builtBatch = 0;
            bool scrolling189 = ScrollActivityV189.IsScrolling();
            int budget189 = scrolling189 ? 3 : GalleryChunkBudgetMsV17134;
            int pending189 = GalleryPendingForTestV1793;
            while (pending189 > 0 && builtBatch < GalleryChunkMaxV17134)
            {
                BuildGalleryChunkV1793(seq);   // one panel (with its header)
                int after189 = GalleryPendingForTestV1793;
                if (after189 >= pending189) break;   // no progress (header-only tail)
                pending189 = after189;
                builtBatch++;
                if (sw.ElapsedMilliseconds >= budget189) break;
            }
        }

        void BuildGalleryChunkV1793(int seq)
        {
            if (galleryPanelV1780 == null) return;
            int built = 0;
            for (int i = 0; i < galleryEntriesV17100.Count && built < GalleryChunkSizeV1793; i++)
            {
                var e = galleryEntriesV17100[i];
                if (e.Built) continue;
                if (e.IsHeader)
                {
                    // Headers build together with the card that follows
                    // them, never as a wall of headers up front. A header
                    // with no following card stays pending.
                    bool hasCardAfter = false;
                    for (int j = i + 1; j < galleryEntriesV17100.Count; j++)
                        if (!galleryEntriesV17100[j].IsHeader) { hasCardAfter = true; break; }
                    if (!hasCardAfter && !e.Collapsed) continue;   // collapsed header always shows
                    // v1.7.111 (Eric): gallery category headers blue
                    // tinted exactly like the details list headers
                    // (CategoryBulkV1420): same translucent light-blue
                    // glass background/border, chevron, ice-white
                    // title and pale-blue count.
                    var hdrRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
                    var chev = TxtV1780(e.Collapsed ? "\u25b8" : "\u25be", 13, FrozenBrush2(0xFF, 0x4C, 0x8D, 0xFF), true);
                    chev.Width = 16; chev.FontWeight = FontWeights.Bold; chev.Tag = "GallerySectionChevronV17111";
                    hdrRow.Children.Add(chev);
                    var hdrTitle = TxtV1780(e.Section ?? "", 13, GalleryDefaultCategoryForegroundBrush, true);
                    hdrTitle.Tag = "GallerySectionTitleV17111"; hdrTitle.FontWeight = FontWeights.Bold;
                    hdrRow.Children.Add(hdrTitle);
                    var hdrCount = TxtV1780(" (" + e.Count + ")", 13, FrozenBrush2(0xFF, 0xD6, 0xEA, 0xFF), false);
                    hdrCount.Tag = "GallerySectionCountV17111";
                    hdrRow.Children.Add(hdrCount);
                    string sectionV17118 = e.Section;
                    AddGalleryCategoryButtonsV181(hdrRow, sectionV17118);
                    e.Element = new Border
                    {
                        Width = 4000, Child = hdrRow, Tag = "GallerySectionV1780",
                        Background = GalleryDefaultCategoryBrush,
                        BorderBrush = GalleryDefaultCategoryBorderBrush,
                        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(8, 4, 6, 4), Margin = new Thickness(0, 2, 0, 4),
                        Cursor = Cursors.Hand, ToolTip = "Click to collapse / expand this category"
                    };
                    e.Element.MouseLeftButtonUp += (s, ev) =>
                    {
                        if (IsInsideButtonV181(ev.OriginalSource as DependencyObject)) return;
                        ev.Handled = true;
                        ToggleCategoryV1420(sectionV17118);
                    };
                    InsertGalleryElementV17100(i, e.Element);
                    continue;
                }
                e.Element = BuildGalleryCardV1780(e.Row, seq, e);
                InsertGalleryElementV17100(i, e.Element);
                built++;
            }
            MarkGallerySlotWarmIfCompleteV181(activeGallerySlotV180, activeGallerySlotV180 >= 0 && activeGallerySlotV180 < 4 ? gallerySlotFingerprintV181[activeGallerySlotV180] : null);
            ScheduleVisibleThumbsV1793();
        }

        static bool IsInsideButtonV181(DependencyObject d)
        {
            while (d != null)
            {
                if (d is Button) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        List<ComponentRow> GallerySectionRowsV181(string section)
        {
            var res = new List<ComponentRow>();
            try
            {
                var view = grid != null ? grid.ItemsSource as ICollectionView : null;
                if (view != null)
                {
                    foreach (var o in view)
                    {
                        var r = o as ComponentRow;
                        if (r != null && (r.Section ?? "") == (section ?? "")) res.Add(r);
                    }
                }
                if (res.Count == 0 && allRows != null)
                {
                    for (int i = 0; i < allRows.Count; i++)
                    {
                        var r = allRows[i];
                        if (r != null && (r.Section ?? "") == (section ?? "") && RowPassesFilter(r)) res.Add(r);
                    }
                }
            }
            catch { }
            return res;
        }

        string ComputeGalleryHeaderSigV181(string section, List<ComponentRow> viewRows)
        {
            int tog = 0, en = 0, dis = 0, load = 0, unl = 0, uninst = 0;
            var cat = SourceLinkSnapshotV189.CatalogEntries();
            for (int i = 0; i < viewRows.Count; i++)
            {
                var r = viewRows[i];
                if (r == null || (r.Section ?? "") != (section ?? "")) continue;
                if (r.ShowDisableToggle)
                {
                    tog++;
                    if (ArcPresetStateV1426.ToggleBlocked(r)) load++;
                    if (DisableToggle.IsDisabledRow(r)) dis++; else en++;
                }
                if (CategoryBulkLinkV1420.IsUnlinked(r)) unl++;
                if (uninst == 0 && IsUninstallableRowV1427(r, cat)) uninst++;   // v1.8.9: only the flag is used
            }
            return tog + ":" + en + ":" + dis + ":" + load + ":" + unl + ":" + (uninst > 0 ? 1 : 0);
        }

        // v1.8.1: adds the exact same 4 Details-view category header action buttons
        // (Enable All, Disable All, Link Unlinked (N), Uninstall All) onto Regular & Compact
        // gallery category headers, with click isolation so buttons never collapse the category.
        void AddGalleryCategoryButtonsV181(StackPanel hdrRow, string section)
        {
            var secRows = GallerySectionRowsV181(section);
            var toggleRows = secRows.Where(r => r != null && r.ShowDisableToggle).ToList();
            bool loading = toggleRows.Any(r => ArcPresetStateV1426.ToggleBlocked(r));
            bool anyEnabled = toggleRows.Any(r => !DisableToggle.IsDisabledRow(r));
            bool anyDisabled = toggleRows.Any(r => DisableToggle.IsDisabledRow(r));
            var unlinkedRows = secRows.Where(CategoryBulkLinkV1420.IsUnlinked).ToList();
            var cat = SourceLinkSnapshotV189.CatalogEntries();
            bool anyUninstall = secRows.Any(r => IsUninstallableRowV1427(r, cat));

            if (toggleRows.Count > 0)
            {
                var enBtn = new Button
                {
                    Tag = "CategoryEnableAllV1426", Content = "Enable All", Height = 20,
                    Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(12, 0, 0, 0),
                    FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = FrozenBrush2(0xFF, 0x17, 0x33, 0x2B),
                    Foreground = FrozenBrush2(0xFF, 0x7F, 0xE0, 0xB8),
                    BorderBrush = FrozenBrush2(0xFF, 0x2F, 0x6B, 0x57),
                    BorderThickness = new Thickness(1),
                    IsEnabled = !loading && anyDisabled,
                    ToolTip = "Enable every toggleable mod in this category"
                };
                enBtn.Click += (s, ev) =>
                {
                    ev.Handled = true;
                    var curRows = GallerySectionRowsV181(section).Where(r => r != null && r.ShowDisableToggle).ToList();
                    if (curRows.Count > 0) RunCategoryToggleAllV1426(section, curRows, false);
                };
                hdrRow.Children.Add(enBtn);

                var disBtn = new Button
                {
                    Tag = "CategoryDisableAllV1426", Content = "Disable All", Height = 20,
                    Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(6, 0, 0, 0),
                    FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = FrozenBrush2(0xFF, 0x2A, 0x22, 0x30),
                    Foreground = FrozenBrush2(0xFF, 0xE3, 0xA3, 0xAE),
                    BorderBrush = FrozenBrush2(0xFF, 0x5A, 0x3A, 0x44),
                    BorderThickness = new Thickness(1),
                    IsEnabled = !loading && anyEnabled,
                    ToolTip = "Disable every toggleable mod in this category"
                };
                disBtn.Click += (s, ev) =>
                {
                    ev.Handled = true;
                    var curRows = GallerySectionRowsV181(section).Where(r => r != null && r.ShowDisableToggle).ToList();
                    if (curRows.Count > 0) RunCategoryToggleAllV1426(section, curRows, true);
                };
                hdrRow.Children.Add(disBtn);
            }

            if (unlinkedRows.Count > 0)
            {
                var linkBtn = new Button
                {
                    Tag = "CategoryBulkLinkV1420", Content = "Link Unlinked (" + unlinkedRows.Count + ")", Height = 20,
                    Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(toggleRows.Count > 0 ? 6 : 12, 0, 0, 0),
                    FontSize = 11, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                    Background = FrozenBrush2(0xFF, 0xEA, 0x58, 0x0C), Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    ToolTip = "Find the most likely source for every unlinked mod in this category, then review and confirm before linking"
                };
                linkBtn.Click += (s, ev) =>
                {
                    ev.Handled = true;
                    var curUnl = GallerySectionRowsV181(section).Where(CategoryBulkLinkV1420.IsUnlinked).ToList();
                    if (curUnl.Count > 0) StartCategoryBulkLinkV1420(section, curUnl, true);
                };
                hdrRow.Children.Add(linkBtn);
            }

            if (anyUninstall)
            {
                var unBtn = new Button
                {
                    Tag = "CategoryUninstallAllV1427", Content = "Uninstall All", Height = 20,
                    Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness((toggleRows.Count > 0 || unlinkedRows.Count > 0) ? 6 : 12, 0, 0, 0),
                    FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = FrozenBrush2(0xFF, 0x7F, 0x1D, 0x1D),
                    Foreground = FrozenBrush2(0xFF, 0xFF, 0xE4, 0xE6),
                    BorderBrush = FrozenBrush2(0xFF, 0xEF, 0x44, 0x44),
                    BorderThickness = new Thickness(1),
                    ToolTip = "Uninstall every uninstallable mod in this category from the Switch SD card (asks for confirmation first; protected core CFW items are kept)"
                };
                unBtn.Click += (s, ev) =>
                {
                    ev.Handled = true;
                    var curRows = GallerySectionRowsV181(section);
                    if (curRows.Count > 0) RunCategoryUninstallAllV1427(section, curRows);
                };
                hdrRow.Children.Add(unBtn);
            }
        }

        void InsertGalleryElementV17100(int entryIndex, Border element)
        {
            int pos = 0;
            for (int i = 0; i < entryIndex && i < galleryEntriesV17100.Count; i++)
                if (galleryEntriesV17100[i].Built) pos++;
            if (pos > galleryPanelV1780.Children.Count) pos = galleryPanelV1780.Children.Count;
            galleryPanelV1780.Children.Insert(pos, element);
        }

        internal static readonly Brush GalleryCardBgV17119 = FrozenBrush2(0xB0, 0x1C, 0x22, 0x30);
        internal static readonly Brush GalleryCardBorderV17119 = FrozenBrush2(0xFF, 0x3A, 0x41, 0x55);
        internal static readonly Brush GalleryCardHoverBgV17119 = FrozenBrush2(0xCD, 0x39, 0x70, 0x68);
        // v1.7.127 (Eric): single-click selects a gallery panel and it
        // STAYS highlighted like details-list selection (#243247).
        internal static readonly Brush GalleryCardSelectedBgV17127 = FrozenBrush2(0xFF, 0x24, 0x32, 0x47);
        static readonly Brush StatusUpdateBrushV17136 = FrozenBrush2(0xFF, 0xFF, 0xB8, 0x4D);
        static readonly Brush StatusOkBrushV17136 = FrozenBrush2(0xFF, 0x3D, 0xD6, 0x8C);
        string selectedGalleryKeyV17127 = "";
        internal string SelectedGalleryKeyForTestV17127 { get { return selectedGalleryKeyV17127; } }
        internal void SelectGalleryCardForTestV17127(Border card) { SelectGalleryCardV17127(card); }
        void SelectGalleryCardV17127(Border card)
        {
            if (card == null) return;
            selectedGalleryKeyV17127 = Convert.ToString(card.DataContext) ?? "";
            foreach (var c in AllGalleryCardsV17127())
            {
                bool sel = Convert.ToString(c.DataContext) == selectedGalleryKeyV17127 && selectedGalleryKeyV17127.Length > 0;
                c.Background = sel ? GalleryCardSelectedBgV17127 : GalleryCardBgV17119;
                c.BorderBrush = sel ? RowHoverBorderV1431 : GalleryCardBorderV17119;
            }
        }
        System.Collections.Generic.List<Border> AllGalleryCardsV17127()
        {
            var list = new System.Collections.Generic.List<Border>();
            var seen = new System.Collections.Generic.HashSet<Border>();
            try
            {
                foreach (var e in galleryEntryCacheV17100.Values)
                {
                    var b = e != null ? e.Element as Border : null;
                    if (b != null && Convert.ToString(b.Tag) == "GalleryCardV1780" && seen.Add(b))
                        list.Add(b);
                }
                for (int si = 0; si < 4; si++)
                {
                    var sp = galleryPanelSlotsV180[si];
                    if (sp == null) continue;
                    foreach (UIElement c in sp.Children)
                    {
                        var b = c as Border;
                        if (b != null && Convert.ToString(b.Tag) == "GalleryCardV1780" && seen.Add(b)) list.Add(b);
                    }
                }
            }
            catch { }
            return list;
        }
        void ApplyGallerySelectionV17127(Border card)
        {
            bool sel = selectedGalleryKeyV17127.Length > 0
                && Convert.ToString(card.DataContext) == selectedGalleryKeyV17127;
            card.Background = sel ? GalleryCardSelectedBgV17127 : GalleryCardBgV17119;
            card.BorderBrush = sel ? RowHoverBorderV1431 : GalleryCardBorderV17119;
        }
        internal string LastGalleryFolderV17120 = "";
        void OpenGalleryModFolderV17120(ComponentRow rr)
        {
            string dir = ResolveLocalModDirForDetailsV170(rr);
            LastGalleryFolderV17120 = dir ?? "";
            if (string.IsNullOrEmpty(dir)) { AppendLog("Open file location: no local folder found for " + rr.Component); return; }
            if (Program.SelfTestRunV1422) return;
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\""); } catch { }
        }
        // v2.1.13: true when the click started on the gallery card's Conflicts (N) button.
        static bool IsInsideGalleryConflictButtonV2113(DependencyObject src, DependencyObject card)
        {
            while (src != null && src != card)
            {
                var b = src as Button;
                if (b != null && Convert.ToString(b.Tag) == "GalleryConflictV2113") return true;
                bool visual = src is System.Windows.Media.Visual || src is System.Windows.Media.Media3D.Visual3D;
                src = visual ? System.Windows.Media.VisualTreeHelper.GetParent(src) : LogicalTreeHelper.GetParent(src);
            }
            return false;
        }

        Border BuildGalleryCardV1780(ComponentRow r, int seq, GalleryEntryV17100 entry)
        {
            bool disabled = r.IsDisabledState;
            // v1.7.97 (Eric): Compact shrinks gallery panels too, so more
            // fit on screen; regular-list compact tightening is unchanged.
            bool compact = entry != null ? entry.Compact : compactMode;   // v1.7.119: variant being built (may be preload)
            // v1.7.116 (Eric): compact panel narrowed 18px from the right
            // (272 -> 254) so the top-right menu button's right edge aligns
            // with the bottom-right browser icon when the full button set
            // (Update/Disable/Revert/Uninstall + browser) is present;
            // applied to every compact panel regardless of its buttons.
            var card = new Border
            {
                Width = compact ? 254 : 356, Height = compact ? 132 : 178,
                Margin = new Thickness(compact ? 3 : 4), Padding = new Thickness(compact ? 7 : 10),
                CornerRadius = new CornerRadius(compact ? 8 : 10), Tag = "GalleryCardV1780",
                Background = GalleryCardBgV17119,
                BorderBrush = GalleryCardBorderV17119, BorderThickness = new Thickness(1),
                DataContext = GalleryRowKeyV17100(r)
            };
            ApplyGallerySelectionV17127(card);
            var dock = new DockPanel();

            // Buttons stay fully opaque/clickable even when the mod is disabled.
            var btns = new WrapPanel { Tag = "GalleryCardActionsV1780", Margin = new Thickness(0, compact ? 4 : 6, 0, 0) };
            var rr = r;
            btns.Children.Add(RowActionButtonV1810(rr, this, () => RefreshGalleryV1780()));   // v1.8.10 NSM-25
            if (rr.ShowDisableToggle)
                btns.Children.Add(MenuBtnV1784(rr.DisableToggleText, () => { OnRowDisableToggleClick(rr); RefreshGalleryV1780(); }, ToggleKindV1784(rr)));
            btns.Children.Add(MenuBtnV1784("Revert", () =>
            {
                var dlg = new RevertDialogV1727(this, rr, OpenSwitchFunc(), l => AppendLog(l), () => RefreshGalleryV1780());
                ShowDetailsWindowV1777(this, dlg);
            }, "revert"));
            btns.Children.Add(MenuBtnV1784("Uninstall", () => { OnRowUninstallClick(rr); RefreshGalleryV1780(); }, "uninstall"));
            string url = SourceUrlV1780(rr);
            // v1.7.123 (Eric): browser icon rightmost in the bottom group;
            // open file location is in the details/menu actions instead,
            // so the full set fits the 254 compact panel unshrunk.
            if (url.Length > 0)
            {
                var browserBtn = EssentialsSourceV171.MakeBrowserIcon(url, rr.Component);
                browserBtn.Tag = "GalleryBrowserV17120";
                btns.Children.Add(browserBtn);
            }
            if (compact)
                foreach (UIElement el in btns.Children)
                {
                    var cb = el as Button;
                    if (cb != null) { cb.FontSize = 10.5; cb.Padding = new Thickness(6, 2, 6, 2); cb.Margin = new Thickness(0, 0, 4, 4); }
                }
            DockPanel.SetDock(btns, Dock.Bottom);
            dock.Children.Add(btns);

            // Info area greys out when disabled.
            var info = new DockPanel { Opacity = disabled ? 0.5 : 1.0, Tag = "GalleryCardInfoV1780" };
            string modDir;
            // v1.8.9: memory cache only on the UI thread; folder lookup, disk cache and decodes run on workers.
            var thumb = BuildGalleryThumbV189(rr, entry, url, compact, entry != null ? entry.Smash : activePage == AppPage.Smash, out modDir);
            thumb.Cursor = Cursors.Hand;
            thumb.ToolTip = "Click for gallery";
            thumb.MinHeight = compact ? 72 : 104;   // v1.7.107 fixed square boundary
            AdaptThumbBoxV17107(thumb, ModThumbnailsV161.ExtractImageSource(thumb) as BitmapSource);
            thumb.VerticalAlignment = VerticalAlignment.Top;
            var thumbCol187 = OwnerPfpLabelV187.Wrap(thumb, compact);   // v1.8.7: "Owner PFP" caption under avatar fallbacks
            DockPanel.SetDock(thumbCol187, Dock.Left);
            info.Children.Add(thumbCol187);
            if (entry != null) { entry.Thumb = thumb; entry.Url = url; entry.ModDir = modDir ?? ""; }
            if (entry == null || !entry.PreloadOnly) RegisterPendingThumbV17130(thumb, card, url, seq, modDir ?? "", rr.Component);   // v1.7.93 viewport-first; preload registers on show

            var text = new StackPanel { Margin = new Thickness(compact ? 6 : 8, 0, compact ? 26 : 30, 0) };   // v1.7.84: room for top-right menu button
            var name = TxtV1780(rr.Component + (disabled ? "  (disabled)" : ""), compact ? 12 : 13.5, Brushes.White, true);
            name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxHeight = compact ? 30 : 36;
            text.Children.Add(name);
            text.Children.Add(TxtV1780(rr.Installed + "  →  " + rr.Latest, compact ? 10.5 : 11.5, Muted, false));
            text.Children.Add(TxtV1780(rr.Status, compact ? 10.5 : 11.5,
                rr.StatusKind == "update" ? StatusUpdateBrushV17136
                : rr.StatusKind == "ok" ? StatusOkBrushV17136 : Muted, true));
            var desc = TxtV1780(ShortDescriptionV1780(rr), compact ? 10.5 : 11.5, Fg, false);
            desc.Tag = "GalleryDescriptionV1780";
            desc.MaxHeight = compact ? 34 : 52; desc.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(desc);
            // v2.1.13: clickable Conflicts (N) button, same rule, colors, tooltip and viewer as the
            // Details view Conflicts column (shown only when the mod has active conflicts).
            if (rr.IsConflictClickable)
            {
                int conflictN = rr.ConflictCount;
                var confBtn = MenuBtnV1784("Conflicts (" + conflictN + ")",
                    delegate { OpenConflictDetector(ModConflictDetector.ExtractModFolderName(rr)); }, "conflict");
                confBtn.Tag = "GalleryConflictV2113";
                confBtn.ToolTip = string.IsNullOrEmpty(rr.ConflictTip) ? "Click to inspect conflicts" : rr.ConflictTip;
                confBtn.HorizontalAlignment = HorizontalAlignment.Left;
                confBtn.Margin = new Thickness(0, compact ? 1 : 2, 0, 0);
                confBtn.Padding = compact ? new Thickness(6, 0, 6, 0) : new Thickness(7, 1, 7, 1);
                confBtn.FontSize = compact ? 10 : 11;
                confBtn.FontWeight = FontWeights.SemiBold;
                confBtn.Focusable = false;
                confBtn.Cursor = Cursors.Hand;
                // Keep the card height fixed: give the button its line by trimming the description.
                desc.MaxHeight = Math.Max(compact ? 16 : 17, desc.MaxHeight - (compact ? 18 : 22));
                text.Children.Add(confBtn);
            }
            info.Children.Add(text);
            dock.Children.Add(info);
            // v1.7.84: menu button pinned to the top-right of the gallery panel
            // (same placement as Fighter Slots cards), Details-blue like the
            // main-list Details button; stays opaque/clickable when disabled.
            var menuBtn = MenuBtnV1784("☰", () => OpenModMenuV1780(this, rr, null, () => RefreshGalleryV1780(), true), "details");
            menuBtn.Tag = "GalleryMenuV1784";
            menuBtn.ToolTip = "More options: details, gallery and all mod actions";
            menuBtn.HorizontalAlignment = HorizontalAlignment.Right;
            menuBtn.VerticalAlignment = VerticalAlignment.Top;
            menuBtn.Margin = new Thickness(0);
            menuBtn.Padding = compact ? new Thickness(5, 0, 5, 0) : new Thickness(7, 1, 7, 1);
            menuBtn.FontSize = compact ? 11 : 12;
            menuBtn.MinWidth = 0;
            var cardOverlay = new Grid();
            cardOverlay.Children.Add(dock);
            cardOverlay.Children.Add(menuBtn);
            card.Child = cardOverlay;

            // v1.7.108: thumbnail click = picture viewer/gallery, never
            // the details mod menu (that stays on the top-right menu button).
            thumb.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                OpenThumbGalleryV17108(this, rr.Component, thumb, url);
            };

            // v1.7.119 (Eric): gallery panels hover-highlight exactly
            // like details-view rows -- same translucent light-blue
            // wash (RowHoverBgV1431 alpha 95, rgb 110/185/255) over the
            // card base and same accent border (RowHoverBorderV1431).
            // Wash pre-blended over card base #B01C2230 = #CD397068.
            // v1.7.120 (Eric): double-click panel = details mod menu
            // (buttons/thumbnail keep their own actions).
            card.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 1 && !IsInsideGalleryConflictButtonV2113(e.OriginalSource as DependencyObject, card)) SelectGalleryCardV17127(card);   // v1.7.127 stays highlighted; v2.1.13 Conflicts (N) click only opens the conflict viewer
                if (e.ClickCount != 2) return;
                var src = e.OriginalSource as DependencyObject;
                while (src != null && src != card)
                {
                    if (src is Button || src == thumb) return;
                    src = System.Windows.Media.VisualTreeHelper.GetParent(src);
                }
                e.Handled = true;
                OpenModMenuV1780(this, rr, null, () => RefreshGalleryV1780(), true);
            };
            card.MouseEnter += (s, e) => { card.Background = GalleryCardHoverBgV17119; card.BorderBrush = RowHoverBorderV1431; };
            card.MouseLeave += (s, e) => ApplyGallerySelectionV17127(card);   // selected stays highlighted

            // Lazily fetch the short description if we don't have one locally.
            // v1.7.134: dedupe by URL -- both variants x both pages
            // used to enqueue the same fetch up to 4x per mod.
            if (url.Length > 0 && EssentialsDetailsFetcherV171.Cached(url) == null
                && (rr.GbInfoToml == null || string.IsNullOrEmpty(rr.GbInfoToml.Description))
                && DescFetchQueuedV17134(url))
            {
                string descUrl = url; int descSeq = seq;
                EnqueueGalleryFetchV1793(() =>
                {
                    var d = EssentialsDetailsFetcherV171.Fetch(descUrl);
                    if (d == null || string.IsNullOrEmpty(d.Description))
                    { lock (descFetchQueuedV17134) descFetchQueuedV17134.Remove(descUrl); return; }
                    try
                    {
                        string descText189 = TrimDescV1780(d.Description);
                        ThumbSwapBatcherV189.Post(Dispatcher, () =>
                        {
                            desc.Text = descText189;   // v1.7.119: cached/preload cards too
                        });
                    }
                    catch { }
                }, () => true);   // v1.7.119: background preload fetches too
            }
            return card;
        }

        internal static string OfflineDescriptionV17110(ComponentRow r)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(r.Section)) parts.Add(r.Section);
            if (!string.IsNullOrEmpty(r.Installed)) parts.Add("Installed " + r.Installed);
            if (!string.IsNullOrEmpty(r.Status)) parts.Add(r.Status);
            if (parts.Count == 0) parts.Add(r.Component ?? "");
            return string.Join(" \u00b7 ", parts.ToArray());
        }
        static string TrimDescV1780(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Length <= 180 ? s : s.Substring(0, 180).TrimEnd() + "…";
        }

        string ShortDescriptionV1780(ComponentRow r)
        {
            if (r.GbInfoToml != null && !string.IsNullOrEmpty(r.GbInfoToml.Description))
                return TrimDescV1780(r.GbInfoToml.Description);
            string url = SourceUrlV1780(r);
            var cached = url.Length > 0 ? EssentialsDetailsFetcherV171.Cached(url) : null;
            if (cached != null && !string.IsNullOrEmpty(cached.Description)) return TrimDescV1780(cached.Description);
            if (url.Length == 0) return "No source linked — use ☰ to link one and see details.";
            // v1.7.110 (Eric): offline version until the online source
            // is fetched -- show local facts, never a loading placeholder.
            return OfflineDescriptionV17110(r);
        }

        // ---------- test hooks ----------
        public bool GalleryModeForTestV1780 { get { return galleryModeV1780; } }
        public string GalleryToggleTextForTestV1780 { get { return galleryToggleTextV1780 != null ? galleryToggleTextV1780.Text : ""; } }
        public int GalleryCardCountForTestV1780
        {
            get
            {
                if (galleryPanelV1780 == null) return -1;
                int n = 0;
                foreach (UIElement c in galleryPanelV1780.Children)
                    if (Convert.ToString((c as FrameworkElement).Tag) == "GalleryCardV1780") n++;
                return n;
            }
        }
        public void SetGalleryModeForTestV1780(bool on) { SetGalleryModeV1780(on, false); }
        public void SetGalleryModeForTestV17111(bool on, bool save) { SetGalleryModeV1780(on, save); }
        public void RefreshGalleryForTestV17118() { RefreshGalleryV1780(); }
        // Simulates ResetLiveView's momentarily-empty bound view.
        public void SimulateTransientEmptyViewForTestV17118()
        {
            var keep = grid.ItemsSource;
            grid.ItemsSource = new System.Windows.Data.ListCollectionView(new List<ComponentRow>());
            RefreshGalleryV1780();
            grid.ItemsSource = keep;
        }
        public Border[] GalleryHeadersForTestV17118
        {
            get { return galleryEntriesV17100.Where(e => e.Built && e.IsHeader).Select(e => e.Element).ToArray(); }
        }
    }
}
