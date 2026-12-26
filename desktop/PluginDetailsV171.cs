// v1.7.1: Installed-column "Details" button for installed Skyline plugins (Category "Smash Plugin"), opening a plugin
// Details modal: display name, .nro filename + SD/local path, installed vs latest version, enabled / temporarily-disabled
// status, description/notes from sources_catalog.json, and a clickable GitHub / source link. No cosmetic-only sections.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed class PluginDetailsDataV171
    {
        public string DisplayName = "";
        public string NroFileName = "";
        public string Path = "";
        public string InstalledVersion = "";
        public string LatestVersion = "";
        public string StatusText = "";
        public string Description = "";
        public string SourceUrl = "";
        public string CatalogId = "";
    }

    public static class PluginDetailsLoaderV171
    {
        public static bool IsSkylinePluginRow(ComponentRow row)
        {
            if (row == null) return false;
            if (string.Equals(row.Category ?? "", "Smash Plugin", StringComparison.OrdinalIgnoreCase)) return true;
            string sp = (row.SwitchPath ?? "") + " " + (row.TargetPath ?? "");
            return sp.IndexOf("skyline/plugins", StringComparison.OrdinalIgnoreCase) >= 0 || sp.IndexOf("skyline\\plugins", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool IsInstalled(ComponentRow row)
        {
            string inst = (row.Installed ?? "").Trim();
            if (inst.Length == 0 || inst.Equals("Not installed", StringComparison.OrdinalIgnoreCase) || inst == "—" || inst == "-") return false;
            return true;
        }

        public static bool ShouldShowDetails(ComponentRow row)
        {
            return IsSkylinePluginRow(row) && IsInstalled(row);
        }

        public static PluginDetailsDataV171 Load(ComponentRow row, string sdRoot)
        {
            var d = new PluginDetailsDataV171();
            if (row == null) return d;
            d.DisplayName = row.Component ?? "";
            d.CatalogId = row.CatalogId ?? "";
            string sp = !string.IsNullOrEmpty(row.SwitchPath) ? row.SwitchPath : (row.TargetPath ?? "");
            d.Path = sp;
            d.NroFileName = "";
            try { if (sp.Length > 0) d.NroFileName = Path.GetFileName(sp.Replace('/', '\\')); } catch { }
            d.InstalledVersion = string.IsNullOrWhiteSpace(row.Installed) ? "—" : row.Installed;
            d.LatestVersion = string.IsNullOrWhiteSpace(row.Latest) ? "—" : row.Latest;

            bool tempDisabled = row.IsDisabled || sp.IndexOf("temporarily disabled", StringComparison.OrdinalIgnoreCase) >= 0;
            try
            {
                if (!tempDisabled && !string.IsNullOrEmpty(sdRoot) && d.NroFileName.Length > 0)
                {
                    string dis = Path.Combine(sdRoot, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", "temporarily disabled", d.NroFileName);
                    if (File.Exists(dis)) tempDisabled = true;
                }
            }
            catch { }
            d.StatusText = tempDisabled ? "Temporarily disabled (skyline\\plugins\\temporarily disabled)" : (row.IsDisabledState ? "Disabled" : "Enabled");

            string repo = row.Repo ?? "";
            try
            {
                foreach (var e in Catalog.Load())
                {
                    bool match = (d.CatalogId.Length > 0 && string.Equals(e.Id, d.CatalogId, StringComparison.OrdinalIgnoreCase))
                        || (d.NroFileName.Length > 0 && e.Files != null && e.Files.Any(f => string.Equals(Path.GetFileName(f.Replace('/', '\\')), d.NroFileName, StringComparison.OrdinalIgnoreCase)));
                    if (!match) continue;
                    if (!string.IsNullOrWhiteSpace(e.Note)) d.Description = e.Note.Trim();
                    if (repo.Length == 0 && !string.IsNullOrWhiteSpace(e.Repo)) repo = e.Repo.Trim();
                    if (string.IsNullOrWhiteSpace(d.DisplayName) && !string.IsNullOrWhiteSpace(e.Name)) d.DisplayName = e.Name;
                    break;
                }
            }
            catch { }
            if (d.Description.Length == 0) d.Description = "No description available for this plugin in sources_catalog.json.";
            if (repo.Length > 0)
                d.SourceUrl = repo.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? repo : "https://github.com/" + repo.Trim('/');
            else if (!string.IsNullOrEmpty(row.GameBananaUrl)) d.SourceUrl = row.GameBananaUrl;
            return d;
        }
    }

    public sealed class PluginDetailsDialogV171 : Window
    {
        public PluginDetailsDataV171 Data;
        public TextBlock NameText, FileText, PathText, VersionsText, StatusText, DescriptionText;
        public TextBlock LinkText;
        public string OpenedUrlForTest = "";
        public static PluginDetailsDialogV171 LastOpenedForTest;
        public static bool NonModalForTest = false;

        static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }

        public PluginDetailsDialogV171(Window owner, PluginDetailsDataV171 data)
        {
            Data = data ?? new PluginDetailsDataV171();
            Title = "Plugin Details — " + Data.DisplayName;
            Width = 640; Height = 420; MinWidth = 520; MinHeight = 340;
            Background = B(0x10, 0x15, 0x22);
            Foreground = Brushes.White;
            FontFamily = new FontFamily("Segoe UI");
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            try { UiThemeV1423.ApplyToWindow(this); } catch { }

            var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
            NameText = new TextBlock { Text = Data.DisplayName, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Tag = "PluginDetailsNameV171" };
            DockPanel.SetDock(NameText, Dock.Top);
            root.Children.Add(NameText);
            var kind = new TextBlock { Text = "Skyline plugin", FontSize = 11.5, Foreground = B(0x9A, 0xA6, 0xBC), Margin = new Thickness(0, 2, 0, 10) };
            DockPanel.SetDock(kind, Dock.Top);
            root.Children.Add(kind);

            var close = new Button { Content = "Close", Padding = new Thickness(16, 4, 16, 4), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Tag = "PluginDetailsCloseV171" };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom);
            root.Children.Add(close);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int r = 0;
            Action<string, TextBlock> addRow = (label, value) =>
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var l = new TextBlock { Text = label, Foreground = B(0x9A, 0xA6, 0xBC), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 8, 4) };
                Grid.SetRow(l, r); Grid.SetColumn(l, 0); grid.Children.Add(l);
                value.Margin = new Thickness(0, 4, 0, 4);
                value.TextWrapping = TextWrapping.Wrap;
                Grid.SetRow(value, r); Grid.SetColumn(value, 1); grid.Children.Add(value);
                r++;
            };
            FileText = new TextBlock { Text = Data.NroFileName.Length > 0 ? Data.NroFileName : "—", Foreground = Brushes.White, Tag = "PluginDetailsFileV171" };
            PathText = new TextBlock { Text = Data.Path.Length > 0 ? Data.Path : "—", Foreground = Brushes.White, Tag = "PluginDetailsPathV171" };
            VersionsText = new TextBlock { Text = "Installed: " + Data.InstalledVersion + "    Latest: " + Data.LatestVersion, Foreground = Brushes.White, Tag = "PluginDetailsVersionsV171" };
            StatusText = new TextBlock { Text = Data.StatusText, Foreground = Data.StatusText.StartsWith("Enabled") ? B(0x4A, 0xDE, 0x80) : B(0xFB, 0xBF, 0x24), Tag = "PluginDetailsStatusV171" };
            DescriptionText = new TextBlock { Text = Data.Description, Foreground = Brushes.White, Tag = "PluginDetailsDescriptionV171" };
            LinkText = new TextBlock { Tag = "PluginDetailsLinkV171" };
            if (Data.SourceUrl.Length > 0)
            {
                var link = new Hyperlink(new Run(Data.SourceUrl)) { NavigateUri = new Uri(Data.SourceUrl, UriKind.RelativeOrAbsolute) };
                link.Click += (s, e) => { OpenedUrlForTest = Data.SourceUrl; if (!Program.SelfTestRunV1422) BrowserLinks.Open(Data.SourceUrl); };
                LinkText.Inlines.Add(link);
            }
            else LinkText.Text = "—";
            addRow(".nro file", FileText);
            addRow("SD / local path", PathText);
            addRow("Version", VersionsText);
            addRow("Status", StatusText);
            addRow("Description", DescriptionText);
            addRow("Source", LinkText);
            root.Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = root;
        }
    }

    public partial class MainWindow
    {
        public PluginDetailsDialogV171 OpenPluginDetailsV171(ComponentRow row, string banner = null, Window origin = null)
        {
            if (row == null) { NotifyDetailsErrorV1777(origin ?? this, "", new InvalidOperationException("No mod row is attached to this Details button.")); return null; }
            string root = "";
            try { root = ToolSdRootV1514(); } catch { }
            var data = PluginDetailsLoaderV171.Load(row, root);
            var dlg = new PluginDetailsDialogV171(origin ?? this, data);
            PluginDetailsDialogV171.LastOpenedForTest = dlg;
            PrependBannerV1739(dlg, banner);
            ShowDetailsWindowV1777(origin ?? this, dlg);   // v1.7.77: modeless + front, never behind Push
            return dlg;
        }
    }
}
