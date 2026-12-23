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
        public string Name = "";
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
            { "pyra", "eflame" }, { "mythra", "elight" }, { "kazuya", "demon" }, { "sephiroth", "edge" }, { "piranha", "packun" }
        };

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
                txt.SetValue(TextBlock.ForegroundProperty, Brushes.White);
                sp.AppendChild(img);
                sp.AppendChild(txt);
                template.VisualTree = sp;
                combo.ItemTemplate = template;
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
