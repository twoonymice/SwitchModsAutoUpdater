// v1.6.7: default (c00) Smash Ultimate stock icons for the Fighter Slots fighter dropdown.
// Local-first: cached PNGs in %LocalAppData%\SwitchModsAutoUpdater\stock_icons\<codename>.png; otherwise fetched asynchronously
// from the public ReFramed SSBU icon set (raw.githubusercontent.com/reframedultimate/ReFramed/.../ssbu_icons/chara_2_<codename>_00.png,
// verified HTTP 200 for mario, link, pikachu, cloud, trail, eflame, elight, demon, edge, koopa, reflet, packun).
// Offline and uncached: falls back to a local chara_2_<codename>_00.bntx decoded by BntxDecoderV166, else a subtle placeholder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed class FighterChoiceV167 : System.ComponentModel.INotifyPropertyChanged
    {
        public string Codename = "";
        // v1.6.8: Name must be a PROPERTY (WPF bindings cannot read fields). In 1.6.7 it was a public field, so the
        // ItemTemplate binding "{Binding Name}" silently failed and only the stock icon was shown.
        string name = "";
        public string Name { get { return name; } set { name = value ?? ""; var h = PropertyChanged; if (h != null) h(this, new System.ComponentModel.PropertyChangedEventArgs("Name")); } }
        ImageSource icon;
        public ImageSource Icon { get { return icon; } set { icon = value; var h = PropertyChanged; if (h != null) h(this, new System.ComponentModel.PropertyChangedEventArgs("Icon")); } }
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        public override string ToString() { return Name; }
    }

    public static class StockIconsV167
    {
        public const string BaseUrl = "https://raw.githubusercontent.com/reframedultimate/ReFramed/master/application/res/ssbu_icons/chara_2_";
        public static string CacheDirOverrideForTest;
        public static bool DisableNetworkForTest;
        public static Func<string, byte[]> DownloadHookForTest;

        static readonly Dictionary<string, string> Alias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "pokemontrainer", "ptrainer" }, { "bowser", "koopa" }, { "robin", "reflet" }, { "sora", "trail" },
            { "pyra", "eflame" }, { "mythra", "elight" }, { "kazuya", "demon" }, { "sephiroth", "edge" }, { "piranha", "packun" },
            // v1.6.8: folder names found on real SD cards that have no chara_2_<name>_00.png of their own (HTTP 404 -> blank icon in 1.6.7).
            { "element", "eflame" },                                   // Pyra/Mythra shared "element" folder (e.g. shared swap/diver models)
            { "popo", "ice_climber" }, { "nana", "ice_climber" }, { "iceclimber", "ice_climber" }, { "iceclimbers", "ice_climber" },
            { "pzenigame", "ptrainer" }, { "pfushigisou", "ptrainer" }, { "plizardon", "ptrainer" },   // Pokemon Trainer's Pokemon
            { "zenigame", "ptrainer" }, { "fushigisou", "ptrainer" }, { "lizardon", "ptrainer" },
            { "miienemyf", "miifighter" }, { "miienemys", "miiswordsman" }, { "miienemyg", "miigunner" }
        };

        // v1.6.8: every codename that exists as chara_2_<name>_00.png in the ReFramed stock icon set (verified HTTP 200).
        public static readonly HashSet<string> KnownIconCodenamesV168 = new HashSet<string>(new[] {
            "bayonetta","brave","buddy","captain","chrom","cloud","daisy","dedede","demon","diddy","dolly","donkey","duckhunt","edge","eflame","elight","falco","fox","gamewatch","ganon","gaogaen","gekkouga","ice_climber","ike","inkling","jack","kamui","ken","kirby","koopa","koopajr","krool","link","littlemac","lucario","lucas","lucina","luigi","mario","mariod","marth","master","metaknight","mewtwo","miifighter","miigunner","miiswordsman","murabito","ness","packun","pacman","palutena","peach","pfushigisou","pichu","pickel","pikachu","pikmin","pit","pitb","plizardon","ptrainer","purin","pzenigame","reflet","richter","ridley","robot","rockman","rosetta","roy","ryu","samus","samusd","sheik","shizue","shulk","simon","snake","sonic","szerosuit","tantan","toonlink","trail","wario","wiifit","wolf","yoshi","younglink","zelda"
        }, StringComparer.OrdinalIgnoreCase);

        public static string NormalizeCodename(string codename)
        {
            string c = (codename ?? "").Trim().ToLowerInvariant();
            string a;
            return Alias.TryGetValue(c, out a) ? a : c;
        }

        public static string UrlFor(string codename) { return BaseUrl + NormalizeCodename(codename) + "_00.png"; }

        public static string CacheDir()
        {
            if (!string.IsNullOrEmpty(CacheDirOverrideForTest)) return CacheDirOverrideForTest;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater", "stock_icons");
        }

        public static string CachePath(string codename) { return Path.Combine(CacheDir(), NormalizeCodename(codename) + ".png"); }

        public static BitmapSource LoadPng(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var bi = new BitmapImage();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = fs;
                    bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        static byte[] Download(string url)
        {
            try
            {
                if (DownloadHookForTest != null) return DownloadHookForTest(url);
                if (DisableNetworkForTest) return null;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 15000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        static BitmapSource DecodeBytes(byte[] bytes)
        {
            try
            {
                if (bytes == null || bytes.Length < 8) return null;
                if (!(bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)) return null;
                var bi = new BitmapImage();
                using (var ms = new MemoryStream(bytes))
                {
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = ms;
                    bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        static BitmapSource LocalBntxFallback(string root, string codename)
        {
            try
            {
                if (string.IsNullOrEmpty(root)) return null;
                string c = NormalizeCodename(codename);
                foreach (var baseDir in new[] { Path.Combine(root, "ultimate", "mods"), Path.Combine(root, "ultimate", "disabled_mods") })
                {
                    if (!Directory.Exists(baseDir)) continue;
                    foreach (var mod in Directory.GetDirectories(baseDir))
                    {
                        foreach (var sub in new[] { Path.Combine("ui", "replace", "chara", "chara_2"), Path.Combine("ui", "replace_patch", "chara", "chara_2") })
                        {
                            string p = Path.Combine(mod, sub, "chara_2_" + c + "_00.bntx");
                            if (!File.Exists(p)) continue;
                            string png = BntxDecoderV166.DecodeBntxToCachedPng(p);
                            var b = LoadPng(png);
                            if (b != null) return b;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        // Blocking resolve (call from a background thread). Never throws.
        public static BitmapSource Resolve(string codename, string sdRoot)
        {
            try
            {
                string cache = CachePath(codename);
                var cached = LoadPng(cache);
                if (cached != null) return cached;
                byte[] bytes = Download(UrlFor(codename));
                var bmp = DecodeBytes(bytes);
                if (bmp != null)
                {
                    try { Directory.CreateDirectory(CacheDir()); File.WriteAllBytes(cache, bytes); } catch { }
                    return bmp;
                }
                return LocalBntxFallback(sdRoot, codename);
            }
            catch { return null; }
        }

        public static Border Placeholder()
        {
            return new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0x50, 0x6B, 0x72, 0x80)), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Tag = "FighterStockIconPlaceholderV167" };
        }
    }

    public partial class MainWindow
    {
        internal static readonly Brush FighterNameBrushV168 = MakeFighterNameBrushV168();
        static Brush MakeFighterNameBrushV168() { var b = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)); b.Freeze(); return b; }

        // Applies the icon-on-left item template and loads stock icons asynchronously.
        internal void ApplyFighterStockIconsV167(ComboBox combo, string sdRoot)
        {
            try
            {
                combo.Tag = "FighterSlotsFighterComboV167";
                var template = new DataTemplate();
                var sp = new FrameworkElementFactory(typeof(StackPanel));
                sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
                var img = new FrameworkElementFactory(typeof(Image));
                img.SetValue(FrameworkElement.WidthProperty, 22.0);
                img.SetValue(FrameworkElement.HeightProperty, 22.0);
                img.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0));
                img.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                img.SetValue(FrameworkElement.TagProperty, "FighterStockIconV167");
                img.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
                img.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("Icon"));
                var txt = new FrameworkElementFactory(typeof(TextBlock));
                txt.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Name"));
                txt.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                // v1.6.8: explicit local light foreground (#F1F5F9) so the name is always readable on the dark combo box,
                // both in the closed selection box and in every dropdown row.
                txt.SetValue(FrameworkElement.TagProperty, "FighterStockNameV168");
                txt.SetValue(TextBlock.ForegroundProperty, FighterNameBrushV168);
                txt.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, FighterNameBrushV168);
                txt.SetValue(UIElement.VisibilityProperty, Visibility.Visible);
                txt.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
                // v1.6.8: subtle placeholder behind the icon so a still-loading or unavailable icon is never an empty gap.
                var ig = new FrameworkElementFactory(typeof(Grid));
                ig.SetValue(FrameworkElement.WidthProperty, 22.0);
                ig.SetValue(FrameworkElement.HeightProperty, 22.0);
                ig.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0));
                ig.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                ig.SetValue(FrameworkElement.TagProperty, "FighterStockIconHostV168");
                var ph = new FrameworkElementFactory(typeof(Border));
                ph.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
                ph.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x50, 0x6B, 0x72, 0x80)));
                ph.SetValue(FrameworkElement.TagProperty, "FighterStockIconPlaceholderV167");
                img.SetValue(FrameworkElement.MarginProperty, new Thickness(0));
                ig.AppendChild(ph);
                ig.AppendChild(img);
                sp.AppendChild(ig);
                sp.AppendChild(txt);
                template.VisualTree = sp;
                combo.ItemTemplate = template;
                combo.Foreground = FighterNameBrushV168;
            }
            catch { }
        }

        internal void LoadFighterStockIconV167(FighterChoiceV167 item, string sdRoot)
        {
            if (item == null) return;
            string codename = item.Codename;
            Task.Factory.StartNew(() =>
            {
                BitmapSource bmp = null;
                try { bmp = StockIconsV167.Resolve(codename, sdRoot); } catch { }
                if (bmp == null) return;
                try { comboDispatcherV167(item, bmp); } catch { }
            });
        }

        void comboDispatcherV167(FighterChoiceV167 item, BitmapSource bmp)
        {
            Dispatcher.BeginInvoke(new Action(() => { try { item.Icon = bmp; } catch { } }));
        }
    }
}
