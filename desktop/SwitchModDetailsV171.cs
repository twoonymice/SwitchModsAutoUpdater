// v1.7.1: Details button on every Switch Mods page row (CFW & Patches, Sysmodules & Overlays, Homebrew Apps, Other),
// including rows that are not installed. Details opens a dark-theme modal (same look as the Essentials kit Details modal):
// name, section badge, installed / latest version, SD card path, description, Open Source Page, Open File Location,
// and live GitHub / GameBanana details fetched asynchronously with the Essentials session cache.
// Open File Location opens the item's location on the connected Switch SD card (local SD / USB drive first, otherwise the
// Wi-Fi FTP connection through explorer.exe). It only opens File Explorer; it never writes to the SD card or FTP.
// FTP credentials stay in memory and are never logged or displayed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class SwitchModDetailsV171
    {
        // True while the Switch Mods page is the active page (set by MainWindow.SwitchPage and at startup).
        public static volatile bool SwitchPageActive = true;

        public static bool IsSwitchModsRow(ComponentRow r)
        {
            if (r == null) return false;
            try { return !SafetyClassifier.IsSmashRow(r); } catch { return !r.IsCosmeticMod; }
        }

        public static bool ShowDetails(ComponentRow r)
        {
            return SwitchPageActive && IsSwitchModsRow(r);
        }

        public const string NotConnectedMessage = "Connect your Switch SD card (USB/card reader or Wi-Fi FTP) to open this item's location.";

        // SD-relative path of a row: its scanned SwitchPath, else its catalog target path, else a catalog detect path / title id,
        // else a folder guessed from its category. Forward slashes, first entry when several are listed.
        public static string SdRelativePath(ComponentRow r)
        {
            if (r == null) return "";
            string p = FirstPath(r.SwitchPath);
            if (p.Length > 0) return p;
            p = FirstPath(r.TargetPath);
            if (p.Length > 0) return p;
            CatalogEntry e = null;
            try
            {
                var cat = Catalog.Load();
                if (!string.IsNullOrEmpty(r.CatalogId)) e = cat.FirstOrDefault(x => string.Equals(x.Id, r.CatalogId, StringComparison.OrdinalIgnoreCase));
                if (e == null && !string.IsNullOrEmpty(r.Component)) e = cat.FirstOrDefault(x => string.Equals(x.Name, r.Component, StringComparison.OrdinalIgnoreCase));
            }
            catch { }
            if (e != null)
            {
                p = FirstPath(e.TargetPath);
                if (p.Length > 0) return p;
                if (e.Paths != null && e.Paths.Count > 0) { p = FirstPath(e.Paths[0]); if (p.Length > 0) return p; }
                if (!string.IsNullOrEmpty(e.TitleId)) return "atmosphere/contents/" + e.TitleId.Trim();
                if (!string.IsNullOrEmpty(e.VersionFile)) { p = FirstPath(e.VersionFile); if (p.Length > 0) return p; }
            }
            string c = (r.Category ?? "").Trim();
            if (c == "Overlay") return "switch/.overlays";
            if (c == "Sysmodule") return "atmosphere/contents";
            if (c == "Homebrew App") return "switch";
            if (c == "Payload") return "bootloader/payloads";
            if (c == "CFW") return "atmosphere";
            if (c == "Patches") return "atmosphere";
            return "";
        }

        static string FirstPath(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0) return "";
            s = s.Split(',')[0].Trim().Replace('\\', '/').Trim('/');
            if (s.Length == 2 && s[1] == ':') return "";   // absolute Windows path is not SD-relative
            if (s.Contains("..")) return "";
            return s;
        }

        public static string ParentRel(string rel)
        {
            rel = (rel ?? "").Trim('/');
            int i = rel.LastIndexOf('/');
            return i <= 0 ? "" : rel.Substring(0, i);
        }

        static string Local(string root, string rel)
        {
            string m = EmulatorModeV200.Map(root, rel);   // v2.0.0
            if (m != null) return m;
            return Path.Combine(root, (rel ?? "").Replace('/', '\\'));
        }

        public class LocationResult
        {
            public bool Ok;
            public string Message = "";
        }

        // Resolves and opens the item's location. Runs on a background thread (drive scan / FTP reachability check).
        public static LocationResult OpenLocation(ComponentRow r, Action<string> log)
        {
            var res = new LocationResult();
            string rel = SdRelativePath(r);
            OpenSdTarget t;
            try { t = OpenSdCard.Detect(AppSettings.Load(), null, null, new List<string>()); }
            catch { t = new OpenSdTarget(); }
            if (t == null || !t.Found)
            {
                res.Message = NotConnectedMessage;
                return res;
            }
            try
            {
                if (t.Kind == "sd")
                {
                    string root = OpenSdCard.FindLocalSdRoot(AppSettings.Load(), null);
                    if (root.Length == 0) { res.Message = NotConnectedMessage; return res; }
                    string full = rel.Length > 0 ? Local(root, rel) : root;
                    string args;
                    if (rel.Length > 0 && File.Exists(full)) args = "/select,\"" + full + "\"";
                    else
                    {
                        string dir = Directory.Exists(full) ? full : null;
                        string probe = dir == null ? Path.GetDirectoryName(full) : null;
                        while (dir == null && !string.IsNullOrEmpty(probe))
                        {
                            if (Directory.Exists(probe)) { dir = probe; break; }
                            if (string.Equals(probe.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) break;
                            probe = Path.GetDirectoryName(probe);
                        }
                        if (dir == null) dir = root;
                        args = "\"" + dir.TrimEnd('\\') + "\"";
                    }
                    if (OpenSdCard.LaunchHookForTest != null) OpenSdCard.LaunchHookForTest("explorer.exe", args);
                    else Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = false });
                    res.Ok = true;
                    res.Message = "Opened " + (rel.Length > 0 ? "/" + rel : "the SD card root") + " in File Explorer (" + t.DisplayDescription + ").";
                }
                else
                {
                    // FTP: open the item's parent folder (or the item itself when it is a folder path we cannot probe cheaply).
                    string folder = rel;
                    string leaf = rel.Length > 0 ? rel.Substring(rel.LastIndexOf('/') + 1) : "";
                    if (leaf.Contains(".")) folder = ParentRel(rel);
                    string uri = t.ExplorerArgument;
                    if (folder.Length > 0)
                        uri = uri.TrimEnd('/') + "/" + string.Join("/", folder.Split('/').Select(Uri.EscapeDataString));
                    if (OpenSdCard.LaunchHookForTest != null) OpenSdCard.LaunchHookForTest("explorer.exe", uri);
                    else Process.Start(new ProcessStartInfo("explorer.exe", uri) { UseShellExecute = false });
                    res.Ok = true;
                    res.Message = "Opened /" + folder + " on the Switch in File Explorer (" + t.DisplayDescription + ").";
                }
            }
            catch
            {
                res.Ok = false;
                res.Message = "Could not open this item's location in File Explorer.";
            }
            if (log != null && res.Message.Length > 0) { try { log("Details: " + res.Message); } catch { } }
            return res;
        }
    }

    public partial class ComponentRow
    {
        // v1.7.1: Details button on every Switch Mods page row.
        public bool ShowSwitchDetailsV171 { get { return SwitchModDetailsV171.ShowDetails(this); } }
        public void RaiseSwitchDetailsV171() { Raise("ShowSwitchDetailsV171"); }
    }

    public partial class MainWindow
    {
        void RefreshSwitchDetailsButtonsV171()
        {
            try
            {
                SwitchModDetailsV171.SwitchPageActive = activePage != AppPage.Smash;
                foreach (var r in allRows.Concat(switchRows).Concat(smashRows).Distinct().ToList())
                    if (r != null) r.RaiseSwitchDetailsV171();
            }
            catch { }
        }

        internal void OpenSwitchModDetailsV171(ComponentRow row, string banner = null, Window origin = null)
        {
            if (row == null) { NotifyDetailsErrorV1777(origin ?? this, "", new InvalidOperationException("No mod row is attached to this Details button.")); return; }
            try
            {
                var dlg = new SwitchModDetailsDialogV171(origin ?? this, row, s => AppendLog(s));
                PrependBannerV1739(dlg, banner);
                ShowDetailsWindowV1777(origin ?? this, dlg);
            }
            catch (Exception ex) { AppendLog("Could not open Details: " + ex.Message); NotifyDetailsErrorV1777(origin ?? this, row.Component, ex); }
        }
    }

    public class SwitchModDetailsDialogV171 : Window
    {
        static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        static readonly Brush Muted = B(0x9A, 0xA6, 0xBC);
        readonly ComponentRow row;
        readonly Action<string> log;
        readonly string url;
        TextBlock liveStatus, metaText, descText, notesHeader, notesText, locStatus;
        Button locBtn;
        Image preview;
        bool closed;
        public string LocationStatusForTest { get { return locStatus.Text; } }

        static string Dash(string s) { s = (s ?? "").Trim(); return s.Length == 0 ? "—" : s; }

        public SwitchModDetailsDialogV171(Window owner, ComponentRow row, Action<string> log)
        {
            this.row = row;
            this.log = log;
            try { url = BrowserLinks.UrlFor(row) ?? ""; } catch { url = ""; }
            string site = EssentialsSourceV171.SiteName(url);
            string name = string.IsNullOrEmpty(row.Component) ? "Switch mod" : row.Component;
            Title = "Details — " + name;
            Width = 680; Height = 640; MinWidth = 520; MinHeight = 380;
            Background = B(0x10, 0x15, 0x22); Foreground = Brushes.White; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            try { UiThemeV1423.ApplyToWindow(this); } catch { }
            var wa = SystemParameters.WorkArea; if (Height > wa.Height) Height = wa.Height;
            Closed += (s, e) => closed = true;

            var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = name, FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Tag = "SwitchModDetailsNameV171" });
            var cat = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
            cat.Children.Add(new Border
            {
                Background = B(0x1B, 0x2A, 0x4A), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1),
                Child = new TextBlock { Text = string.IsNullOrEmpty(row.Category) ? row.Section : row.Category, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = B(0xCF, 0xE0, 0xFF) }
            });
            cat.Children.Add(new TextBlock { Text = row.Section ?? "", Foreground = Muted, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(cat);

            string rel = SwitchModDetailsV171.SdRelativePath(row);
            var info = new StringBuilder();
            info.AppendLine("Installed: " + Dash(row.Installed) + "      Latest: " + Dash(row.Latest));
            info.AppendLine("SD card path: " + (rel.Length > 0 ? "/" + rel : "—"));
            if (!string.IsNullOrWhiteSpace(row.Status)) info.Append("Status: " + row.Status.Trim());
            head.Children.Add(new TextBlock { Text = info.ToString().TrimEnd(), Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6), Tag = "SwitchModDetailsInfoV171" });
            string summary = (row.Compat ?? "").Trim();
            if (summary.Length > 0) head.Children.Add(new TextBlock { Text = summary, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            var srcRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var open = new Button { Content = "Open Source Page", Padding = new Thickness(12, 4, 12, 4), Cursor = System.Windows.Input.Cursors.Hand, IsEnabled = url.Length > 0, ToolTip = url.Length > 0 ? "Open on " + site + ": " + url : "No source page known", Tag = "SwitchModDetailsOpenSourceV171" };
            open.Click += (s, e) => BrowserLinks.Open(url);
            srcRow.Children.Add(open);
            locBtn = new Button { Content = "Open File Location", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Open this item's location on the connected Switch SD card (USB/card reader or Wi-Fi FTP)", Tag = "SwitchModDetailsOpenLocationV171" };
            locBtn.Click += (s, e) => StartOpenLocation();
            srcRow.Children.Add(locBtn);
            if (url.Length > 0) srcRow.Children.Add(EssentialsSourceV171.MakeBrowserIcon(url, row.CatalogId ?? name));
            srcRow.Children.Add(new TextBlock { Text = url, Foreground = Muted, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(srcRow);
            locStatus = new TextBlock { Text = "", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed, Tag = "SwitchModDetailsLocationStatusV171" };
            head.Children.Add(locStatus);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var close = new Button { Content = "Close", Padding = new Thickness(16, 4, 16, 4), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom); root.Children.Add(close);

            var body = new StackPanel();
            liveStatus = new TextBlock { Text = url.Length > 0 ? "Loading details from " + site + "…" : "No source page is known for this item.", Foreground = B(0x4C, 0x8D, 0xFF), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            body.Children.Add(liveStatus);
            preview = new Image { MaxHeight = 220, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
            body.Children.Add(preview);
            metaText = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            body.Children.Add(metaText);
            descText = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            body.Children.Add(descText);
            notesHeader = new TextBlock { Foreground = Muted, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
            body.Children.Add(notesHeader);
            notesText = new TextBlock { Foreground = B(0xD6, 0xDB, 0xE6), TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas, Segoe UI") };
            body.Children.Add(notesText);
            root.Children.Add(new Border { Background = B(0x17, 0x1C, 0x2A), CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            try { SourceCandidatesTabV226.AttachSwitch(this, row, root); } catch { }   // v2.2.6
            Content = root;

            if (url.Length == 0) return;
            var cached = EssentialsDetailsFetcherV171.Cached(url);
            if (cached != null) { Apply(cached); return; }
            var th = new Thread(() =>
            {
                EssentialsLiveDetailsV171 d;
                try { d = EssentialsDetailsFetcherV171.Fetch(url); } catch { d = new EssentialsLiveDetailsV171 { Note = "Could not load live details." }; }
                try { Dispatcher.BeginInvoke(new Action(() => { if (!closed) Apply(d); })); } catch { }
            });
            th.IsBackground = true; th.Start();
        }

        void StartOpenLocation()
        {
            locBtn.IsEnabled = false;
            locStatus.Visibility = Visibility.Visible;
            locStatus.Foreground = B(0x4C, 0x8D, 0xFF);
            locStatus.Text = "Looking for the connected Switch SD card…";
            var r = row;
            var th = new Thread(() =>
            {
                SwitchModDetailsV171.LocationResult res;
                try { res = SwitchModDetailsV171.OpenLocation(r, log); }
                catch { res = new SwitchModDetailsV171.LocationResult { Message = "Could not open this item's location in File Explorer." }; }
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (closed) return;
                        locBtn.IsEnabled = true;
                        locStatus.Text = res.Message;
                        locStatus.Foreground = res.Ok ? B(0x3D, 0xD6, 0x8C) : B(0xFF, 0xB8, 0x4D);
                    }));
                }
                catch { }
            });
            th.IsBackground = true; th.Start();
        }

        void Apply(EssentialsLiveDetailsV171 d)
        {
            bool gb = d.Site == "GameBanana";
            liveStatus.Text = d.Ok ? "Live details from " + d.Site : (d.Note.Length > 0 ? d.Note : "Live details unavailable.");
            liveStatus.Foreground = d.Ok ? B(0x3D, 0xD6, 0x8C) : B(0xFF, 0xB8, 0x4D);
            var meta = new StringBuilder();
            if (d.Title.Length > 0) meta.AppendLine((gb ? "GameBanana page: " : "Repository: ") + d.Title);
            if (d.Author.Length > 0) meta.AppendLine("Author: " + d.Author);
            if (d.Stars.Length > 0) meta.AppendLine("Stars: " + d.Stars);
            if (d.License.Length > 0) meta.AppendLine("License: " + d.License);
            if (d.Homepage.Length > 0 && BrowserLinks.IsWebUrl(d.Homepage)) meta.AppendLine("Homepage: " + d.Homepage);
            if (d.LatestTag.Length > 0) meta.AppendLine("Latest release: " + d.LatestTag + (d.LatestDate.Length > 0 ? "  (" + d.LatestDate + ")" : ""));
            if (d.Version.Length > 0) meta.AppendLine("Version: " + d.Version);
            if (d.Updated.Length > 0) meta.AppendLine("Updated: " + d.Updated);
            metaText.Text = meta.ToString().TrimEnd();
            descText.Text = d.Description;
            if (d.Ok && d.Note.Length > 0) descText.Text = (descText.Text.Length > 0 ? descText.Text + "\n\n" : "") + d.Note;
            if (d.ReleaseNotes.Trim().Length > 0)
            {
                notesHeader.Text = gb ? "Description" : (d.LatestTag.Length > 0 ? "Release notes (" + d.LatestTag + ")" : "README");
                notesHeader.Visibility = Visibility.Visible;
                notesText.Text = d.ReleaseNotes;
            }
            if (d.PreviewBytes != null && d.PreviewBytes.Length > 0)
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = new MemoryStream(d.PreviewBytes); bmp.EndInit(); bmp.Freeze();
                    preview.Source = bmp; preview.Visibility = Visibility.Visible;
                }
                catch { }
            }
        }
    }
}
