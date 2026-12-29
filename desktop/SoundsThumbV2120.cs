// v2.1.20 (Eric): one consistent thumbnail per mod in Sounds Mod Manager.
// Before, the stage pipeline and the shared resolver both wrote into the same box, and the centered-crop brush
// layer of the replaced picture survived underneath (overlapping art). Details rows and Gallery cards also resolved
// separately and used UniformToFill, which cropped portraits. Now each mod resolves once and every view shares it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static partial class SoundsThumbV2120
    {
        sealed class Slot
        {
            public int Token;
            public string Name = "";
            public bool Small;
            public string DirV225, StageV225; public bool TrackV225;   // v2.2.5
            public double MirrorSide;
            public readonly List<Action<Border>> Listeners = new List<Action<Border>>();
        }
        sealed class Entry
        {
            public string Key, ModDir, ModName, Stage, Linked;
            public bool PerTrack, Done;
            public StageThumbV190 Thumb;
            public string Kind = "";
            public readonly List<Action<Entry>> Waiters = new List<Action<Entry>>();
        }

        static readonly DependencyProperty SlotProperty = DependencyProperty.RegisterAttached("SlotV2120", typeof(object), typeof(SoundsThumbV2120));
        static readonly object gate = new object();
        static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        static readonly LinkedList<Entry> queue = new LinkedList<Entry>();
        static int workers;

        public static Func<string, StageThumbV190> HookForTest;

        public static bool Idle() { lock (gate) return workers == 0 && queue.Count == 0; }

        public static void ClearCache() { lock (gate) entries.Clear(); }

        public static Border Make(string modDir, string modName, string stage, bool perTrack, double w, double h)
        {
            var box = ModThumbnailsV161.MakeStageBoxV190(w, h, "StageModThumbV161");
            box.Clip = null;
            var slot = new Slot { Name = modName ?? "", Small = h < 50 };
            box.SetValue(SlotProperty, slot);
            bool results = (stage ?? "").StartsWith("resultstage", StringComparison.OrdinalIgnoreCase);
            if (perTrack && !string.IsNullOrEmpty(stage) && !results) box.SetValue(SoundsThumbResolverV2118.KindProperty, "scoped");
            Load(box, modDir ?? "", modName ?? "", stage ?? "", perTrack);
            return box;
        }

        // v2.2.5: reload after an FTP thumbnail arrives.
        public static void ReloadV225(Border box)
        {
            var s = SlotOf(box);
            if (s == null || s.DirV225 == null) return;
            Load(box, s.DirV225, s.Name, s.StageV225 ?? "", s.TrackV225);
        }

        static Slot SlotOf(Border box) { return box == null ? null : box.GetValue(SlotProperty) as Slot; }
        public static bool IsManaged(Border box) { return SlotOf(box) != null; }

        // Starts a new load for this box; any earlier load's token becomes stale.
        public static int Begin(Border box)
        {
            var s = SlotOf(box);
            if (s == null) { s = new Slot(); box.SetValue(SlotProperty, s); }
            return ++s.Token;
        }

        public static void Load(Border box, string modDir, string modName, string stage, bool perTrack)
        {
            int token = Begin(box);
            { var sv225 = SlotOf(box); if (sv225 != null) { sv225.DirV225 = modDir; sv225.StageV225 = stage; sv225.TrackV225 = perTrack; } }
            string linked = UserLinkedSourceV2118.MemoV2123(modDir) ?? "";
            string key = modDir + "|" + stage + "|" + (perTrack ? "t" : "m") + "|" + linked;
            var ui = box.Dispatcher;
            Action<Entry> apply = en =>
            {
                Action run = () => Show(box, token, en.Thumb, en.Kind, en.Stage);
                if (ui.CheckAccess()) run();
                else try { ui.BeginInvoke(DispatcherPriority.Background, run); } catch { }
            };
            Entry e;
            lock (gate)
            {
                if (entries.TryGetValue(key, out e))
                {
                    if (!e.Done) { e.Waiters.Add(apply); return; }
                }
                else
                {
                    e = new Entry { Key = key, ModDir = modDir, ModName = modName, Stage = stage, Linked = linked, PerTrack = perTrack };
                    e.Waiters.Add(apply);
                    if (entries.Count > 600) entries.Clear();
                    entries[key] = e;
                    queue.AddLast(e);
                    if (workers < 4) { workers++; LowPriorityWorkerV189.Start("SuaSoundThumbV2120", Loop); }
                    return;
                }
            }
            apply(e);
        }

        static void Loop()
        {
            while (true)
            {
                Entry e;
                lock (gate)
                {
                    if (queue.Count == 0) { workers--; return; }
                    e = queue.First.Value; queue.RemoveFirst();
                }
                StageThumbnailsV190.LastWorkerThreadForTest = System.Threading.Thread.CurrentThread.ManagedThreadId;
                StageThumbV190 t = null; string kind = "musiccard";
                try
                {
                    var hook = HookForTest;
                    if (hook != null) { t = hook(e.ModDir); kind = t != null ? "preview" : "musiccard"; }
                    else t = SoundsThumbResolverV2118.ResolveOneV2120(e.ModDir, e.ModName, e.Stage, e.PerTrack, e.Linked, out kind);
                    if (t != null && t.Image != null && !t.Image.IsFrozen)
                    {
                        if (t.Image.CanFreeze) t.Image.Freeze(); else t = null;
                    }
                }
                catch { t = null; kind = "musiccard"; }
                List<Action<Entry>> ws;
                lock (gate)
                {
                    e.Thumb = t; e.Kind = t != null ? kind : "musiccard"; e.Done = true;
                    ws = new List<Action<Entry>>(e.Waiters); e.Waiters.Clear();
                    // Don't pin a miss for the whole session outside tests; a later online lookup may succeed.
                    if (t == null && !e.PerTrack && HookForTest == null) entries.Remove(e.Key);
                }
                foreach (var w in ws) w(e);
            }
        }

        // Puts the result in the box, replacing whatever was there. Stale tokens are ignored.
        public static bool Show(Border box, int token, StageThumbV190 t, string kind, string stage)
        {
            var s = SlotOf(box);
            if (s == null || token != s.Token) return false;
            var g = box.Child as Grid;
            if (g == null) { g = new Grid(); box.Child = g; }
            for (int i = g.Children.Count - 1; i >= 0; i--)   // keep only the (non-image) hover eye overlay of stage rows
            {
                var fe = g.Children[i] as FrameworkElement;
                if (fe == null || Convert.ToString(fe.Tag) != "ModThumbPreviewHoverV170") g.Children.RemoveAt(i);
            }
            if (t != null && t.Image != null)
            {
                var img = new Image { Source = t.Image, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Tag = "SoundThumbImageV2120" };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                g.Children.Insert(0, img);
                box.Background = Brushes.Transparent;
                box.BorderBrush = Brushes.Transparent;
                box.Tag = "StageModThumbV161:image";
                box.DataContext = t;
                string tip;
                if (t.Label == "Base Stage") tip = "Base Stage: the default art for this stage";
                else if (t.Online) tip = t.Label;
                else { string fn = ""; try { fn = Path.GetFileName(t.SourcePath ?? ""); } catch { } tip = "Mod thumbnail: " + fn; }
                box.ToolTip = tip + " \u2014 click to preview";
                box.Cursor = System.Windows.Input.Cursors.Hand;
            }
            else
            {
                string title = !string.IsNullOrEmpty(stage) ? StageThumbnailsV190.PlaceholderTextV216(stage) : s.Name;
                var card = ThumbFallbackV217.StyledCard(s.Small ? "" : title, "", "\u266A");
                var inner = card.Child; card.Child = null;
                g.Children.Insert(0, s.Small ? (UIElement)new TextBlock { Text = "\u266A", FontSize = 16, Foreground = ToolRevampV216.B(0x7F, 0xA8, 0xF0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : inner);
                box.Tag = "StageModThumbV161:stageplaceholder";
                box.DataContext = null;
                box.ToolTip = "No thumbnail found for " + title;
                kind = "musiccard";
            }
            box.SetValue(SoundsThumbResolverV2118.KindProperty, kind ?? "");
            foreach (var l in s.Listeners.ToArray()) { try { l(box); } catch { } }
            return true;
        }

        public static ImageSource SourceOf(Border box)
        {
            var t = box != null ? box.DataContext as StageThumbV190 : null;
            return t != null ? t.Image : null;
        }

        public static void OnShown(Border box, Action<Border> a)
        {
            var s = SlotOf(box);
            if (s != null && a != null) { s.Listeners.Clear(); s.Listeners.Add(a); }
        }

        // Full-size version of the SAME picture shown in the box.
        public static ImageSource FullOf(Border box)
        {
            var t = box != null ? box.DataContext as StageThumbV190 : null;
            if (t == null || t.Image == null) return null;
            try
            {
                string p = t.SourcePath ?? "";
                if (p.Length > 0 && File.Exists(p))
                {
                    BitmapSource full;
                    if (p.EndsWith(".bntx", StringComparison.OrdinalIgnoreCase)) full = StageFullViewV171.DecodeBntxFull(p);
                    else { try { full = ImageLightbox.DecodeFull(File.ReadAllBytes(p)); } catch { full = null; } }
                    if (full != null && (long)full.PixelWidth * full.PixelHeight > (long)t.Image.PixelWidth * t.Image.PixelHeight) return full;
                }
            }
            catch { }
            return t.Image;
        }
    }
}
