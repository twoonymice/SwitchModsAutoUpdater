// v2.1.21 (Eric): Sounds Manager mod cards show exactly the thumbnail the main mod list shows.
// The old Sounds resolver ran its own picker first, which prefers chara_3 (an eye close-up) and then the largest
// texture, while the main list prefers chara_1 (full portrait) and its own cache. Here the main list's pipeline
// (live card, memory cache, GalleryThumbLoaderV189, remote fetch) is driven directly and its result is mirrored.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed class MainListThumbTargetV2121
    {
        public string ModDir = "", Name = "", Url = "", Kind = "";
        public BitmapSource Bmp;
        public bool Settled;
        internal Border Proxy;
        internal readonly List<WeakReference> Boxes = new List<WeakReference>();
    }

    public static partial class ModThumbnailsV161
    {
        internal static UIElement MainListPlaceholderV2121() { return PlaceholderV1785(true); }
    }

    public static partial class SoundsThumbV2120
    {
        const string MirrorKind = "mainlist";
        static readonly ConditionalWeakTable<Border, MainListThumbTargetV2121> mirrors = new ConditionalWeakTable<Border, MainListThumbTargetV2121>();

        public static Border MakeMirror(MainListThumbTargetV2121 target, double w, double h, bool card)
        {
            var box = ModThumbnailsV161.MakeStageBoxV190(w, h, "StageModThumbV161");
            box.Clip = null;
            // Same framing as the main gallery: 104 px square slot on cards (capped only by the host height).
            box.SetValue(SlotProperty, new Slot { Name = target.Name, Small = !card, MirrorSide = Math.Min(h, 104) });
            box.SetValue(SoundsThumbResolverV2118.KindProperty, MirrorKind);
            mirrors.Add(box, target);
            target.Boxes.Add(new WeakReference(box));
            PaintMirror(box, target);
            return box;
        }

        public static MainListThumbTargetV2121 MirrorOf(Border box)
        {
            MainListThumbTargetV2121 t;
            return box != null && mirrors.TryGetValue(box, out t) ? t : null;
        }

        internal static void UpdateMirror(MainListThumbTargetV2121 t)
        {
            t.Boxes.RemoveAll(r => !r.IsAlive);
            foreach (var r in t.Boxes.ToArray()) { var b = r.Target as Border; if (b != null) PaintMirror(b, t); }
        }

        static void PaintMirror(Border box, MainListThumbTargetV2121 t)
        {
            var s = SlotOf(box);
            var g = box.Child as Grid;
            if (s == null || g == null) return;
            if (t.Bmp == null)
            {
                if (g.Children.Count != 1 || g.Children[0] is Image) { g.Children.Clear(); g.Children.Add(ModThumbnailsV161.MainListPlaceholderV2121()); }
                box.Tag = "StageModThumbV161:fallback";
                box.DataContext = null;
            }
            else
            {
                g.Children.Clear();
                var img = new Image { Source = t.Bmp, Tag = "SoundThumbImageV2120" };
                g.Children.Add(img);
                FrameLikeMainList(img, t.Bmp, s.MirrorSide);
                box.Background = Brushes.Transparent;
                box.BorderBrush = Brushes.Transparent;
                box.Tag = "StageModThumbV161:image";
                box.DataContext = new StageThumbV190 { Image = t.Bmp, Label = "Main list thumbnail" };
                box.ToolTip = "Same thumbnail as the main mod list \u2014 click to preview";
                box.Cursor = System.Windows.Input.Cursors.Hand;
            }
            foreach (var l in s.Listeners.ToArray()) { try { l(box); } catch { } }
        }

        // Mirrors MainWindow.AdaptThumbBoxV17107: square (or capped 16:9) frame, centered crop.
        public static void FrameLikeMainList(Image img, BitmapSource bmp, double side)
        {
            if (img == null) return;
            var host = img.Parent as Panel;
            if (bmp == null || bmp.PixelHeight <= 0)
            {
                img.ClearValue(FrameworkElement.WidthProperty); img.ClearValue(FrameworkElement.HeightProperty);
                img.HorizontalAlignment = HorizontalAlignment.Stretch; img.VerticalAlignment = VerticalAlignment.Stretch;
                img.Stretch = Stretch.Uniform; img.Opacity = 1; img.RenderTransform = Transform.Identity;
                if (host != null) foreach (var layer in host.Children.OfType<Border>().Where(b => Convert.ToString(b.Tag) == ThumbCenterCropV185.BrushTagV185).ToList()) host.Children.Remove(layer);
                return;
            }
            var size = MainWindow.ThumbImageSizeV17107((double)bmp.PixelWidth / bmp.PixelHeight, side);
            img.Width = size.Width; img.Height = size.Height;
            double aspect = (double)bmp.PixelWidth / bmp.PixelHeight;
            // Same picture in both cases when the frame already has the artwork's aspect ratio.
            img.Stretch = Math.Abs(size.Width / size.Height - aspect) < 0.01 * aspect ? Stretch.Uniform : Stretch.UniformToFill;
            img.HorizontalAlignment = HorizontalAlignment.Center;
            img.VerticalAlignment = VerticalAlignment.Center;
            ThumbCenterCropV185.Center(img);
        }
    }

    public partial class MainWindow
    {
        static readonly ConditionalWeakTable<Border, MainListThumbTargetV2121> proxyTargetsV2121 = new ConditionalWeakTable<Border, MainListThumbTargetV2121>();
        readonly Dictionary<string, MainListThumbTargetV2121> mirrorTargetsV2121 = new Dictionary<string, MainListThumbTargetV2121>(StringComparer.OrdinalIgnoreCase);

        void ResetMainListMirrorsV2121() { mirrorTargetsV2121.Clear(); mirrorRowsV2121 = null; mirrorLiveV2121 = null; }
        bool reuseMirrorsV2123;
        void RefreshMainListMirrorsV2123() { reuseMirrorsV2123 = true; mirrorRowsV2121 = null; mirrorLiveV2121 = null; if (mirrorTargetsV2121.Count > 800) mirrorTargetsV2121.Clear(); }

        // Called by SetThumbImageV1784 whenever the main pipeline paints a box.
        static void MirrorPaintedV2121(Border thumb, BitmapSource bmp)
        {
            MainListThumbTargetV2121 t;
            if (!proxyTargetsV2121.TryGetValue(thumb, out t) || bmp == null || ReferenceEquals(t.Bmp, bmp)) return;
            t.Bmp = bmp;
            SoundsThumbV2120.UpdateMirror(t);
        }

        static string SfxStageV2123(SfxEntryV217 e)
        {
            var c = SoundsScanCacheV2123.Lookup(e.ModPath);
            string s;
            return c != null && c.SfxStages.TryGetValue(e.SampleFile ?? "", out s) ? s : SoundsThumbResolverV2118.StageForSfx(e);
        }

        static void TagSfxThumbV2121(Border box, SfxEntryV217 e)
        {
            var m = SoundsThumbV2120.MirrorOf(box);
            if (m != null) FullResViewerV2117.TagThumb(box, e.ModPath, "", m.Url);   // same inputs as the main gallery card
            else FullResViewerV2117.TagThumb(box, e.ModPath, SfxStageV2123(e), UserLinkedSourceV2118.MemoV2123(e.ModPath));
        }

        Border MakeMainListSoundThumbV2121(string modDir, string modName, double w, double h, bool card)
        {
            if (SoundsThumbV2120.HookForTest != null || (Program.SelfTestRunV1422 && !MirrorInSelfTestV2121)) return SoundsThumbResolverV2118.MakeThumb(modDir, modName, "", false, w, h);
            try { return SoundsThumbV2120.MakeMirror(MainListMirrorV2121(modDir ?? "", modName ?? ""), w, h, card); }
            catch { return SoundsThumbResolverV2118.MakeThumb(modDir, modName, "", false, w, h); }
        }

        Dictionary<string, ComponentRow> mirrorRowsV2121;
        Dictionary<string, BitmapSource> mirrorLiveV2121;
        internal bool GalleryConflictShownForTestV2121(ComponentRow r)
        {
            PumpGalleryForTestV1793();
            var e = galleryEntriesV17100.FirstOrDefault(x => x != null && ReferenceEquals(x.Row, r));
            return e != null && e.Element != null && ToolRevampHostV216.FindManagerButtonV2115(e.Element, "GalleryConflictV2113") != null;
        }
        internal static bool MirrorInSelfTestV2121;
        internal ImageSource MainThumbForTestV2121(ComponentRow r)
        {
            var e = galleryEntriesV17100.FirstOrDefault(x => x != null && x.Thumb != null && ReferenceEquals(x.Row, r));
            return e != null ? ModThumbnailsV161.ExtractImageSource(e.Thumb) : null;
        }

        internal MainListThumbTargetV2121 MainListMirrorV2121(string modDir, string modName)
        {
            if (mirrorRowsV2121 == null)
            {
                mirrorRowsV2121 = new Dictionary<string, ComponentRow>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in smashRows.Concat(allRows).ToList())
                {
                    try
                    {
                        if (r == null || !ModConflictDetector.IsArcModRow(r)) continue;
                        string f = ModConflictDetector.ExtractModFolderName(r) ?? "";
                        if (f.Length > 0 && !mirrorRowsV2121.ContainsKey(f)) mirrorRowsV2121[f] = r;
                    }
                    catch { }
                }
            }
            ComponentRow row;
            string folder = modName;
            try { if (modDir.Length > 0 && !mirrorRowsV2121.ContainsKey(folder)) folder = Path.GetFileName(modDir.TrimEnd('\\', '/')); } catch { }
            bool real = mirrorRowsV2121.TryGetValue(folder, out row);
            if (!real) row = SyntheticRowV1780(modName);
            string url = SourceUrlV1780(row) ?? "";
            string name = row.Component ?? "";
            string rowKey = GalleryRowKeyV17100(row);
            string key = rowKey + "|" + url + "|" + modDir;
            if (reuseMirrorsV2123)
            {
                var cmV2123 = SoundsScanCacheV2123.Lookup(modDir);
                key += "|" + UserLinkedSourceV2118.MemoV2123(modDir) + "|" + (cmV2123 != null ? cmV2123.Generation : 0);
            }
            MainListThumbTargetV2121 t;
            if (mirrorTargetsV2121.TryGetValue(key, out t)) return t;
            t = new MainListThumbTargetV2121 { ModDir = modDir, Name = name, Url = url };
            mirrorTargetsV2121[key] = t;

            // 1) A built main-gallery card is the authority on what the user sees there.
            BitmapSource live;
            if (mirrorLiveV2121 == null)
            {
                mirrorLiveV2121 = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in galleryEntriesV17100.Concat(galleryEntryCacheV17100.Values))
                {
                    if (e == null || e.IsHeader || !e.Smash || e.Thumb == null || e.Row == null) continue;
                    string k = GalleryRowKeyV17100(e.Row) + "|" + (e.Url ?? "");
                    var src = mirrorLiveV2121.ContainsKey(k) ? null : ModThumbnailsV161.ExtractImageSource(e.Thumb) as BitmapSource;
                    if (src != null) mirrorLiveV2121[k] = src;
                }
            }
            mirrorLiveV2121.TryGetValue(rowKey + "|" + url, out live);
            if (live != null) { t.Bmp = live; t.Settled = true; return t; }

            // 2) Otherwise run the same steps BuildGalleryThumbV189 + ProcessVisibleThumbsV1793 run, on an off-screen box.
            string kind = url.Length > 0 ? ModThumbnailsV161.ThumbKindOfflineV17129 : ModThumbnailsV161.ThumbKindUnsourcedV17129;
            KeyValuePair<string, DateTime> hit;
            bool known = galleryModDirCacheV17134.TryGetValue(rowKey, out hit) && !string.IsNullOrEmpty(hit.Key);
            string dir = known ? hit.Key : modDir;
            string root = ToolSdRootNoIoV189() ?? "";
            bool resolveLikeMain = real && !known && root.Length > 0;
            bool needsLoad;
            var proxy = ModThumbnailsV161.MakeGalleryBoxV189(dir, name, 104, "GalleryThumbV1780", true, kind, url, false, out needsLoad);
            t.Proxy = proxy;
            if (!needsLoad) { t.Bmp = ModThumbnailsV161.ExtractImageSource(proxy) as BitmapSource; t.Settled = true; return t; }
            proxyTargetsV2121.Add(proxy, t);
            RememberStageFallbackDirV2116(proxy, dir);
            var job = new GalleryThumbLoaderV189.Job
            {
                Key = root + "|" + rowKey + "|" + kind + "|" + url + "|s" + (resolveLikeMain || known ? "" : "|m:" + dir),
                Root = root, Row = row, ModName = name, SourceKind = kind, SourceUrl = url,
                Smash = true, KnownDir = !resolveLikeMain, Dir = resolveLikeMain ? "" : dir, Ui = Dispatcher
            };
            var target = t;
            GalleryThumbLoaderV189.Enqueue(job, delegate (GalleryThumbLoaderV189.Job done)
            {
                target.Settled = true;
                target.Kind = done.ResultKind ?? "";
                string used = string.IsNullOrEmpty(done.Dir) ? dir : done.Dir;
                try
                {
                    if (done.Result != null) SetThumbImageV1784(proxy, done.Result);
                    else if (url.Length > 0) EnsureRemoteThumbV17130(proxy, url, () => true, used, name);
                    else QueueMainListStageFallbackV2116(proxy, used, "");
                }
                catch { }
            }, true);
            return t;
        }
    }
}
