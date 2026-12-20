// Settings window: connection (Wi-Fi FTP or SD drive), remote manifest / self-update, catalog toggles and custom repos.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class CatalogToggleRow
    {
        public bool Enabled { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Repo { get; set; }
        public string Id { get; set; }
    }

    public class SettingsWindow : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));

        ComboBox modeBox, sdBox;
        TextBox hostBox, portBox, userBox, manifestBox, selfBox, customNameBox, customRepoBox, fwBox, ssbuBox, maxBackupCountBox, maxBackupSizeBox;
        PasswordBox passBox;
        CheckBox clearPass;
        DataGrid catalogGrid;
        TextBlock credNote;
        AppSettings settings;
        List<CatalogEntry> catalog;

        public SettingsWindow()
        {
            Title = "Switch Mods Auto-Updater — Settings";
            Width = 860; Height = 720; MinWidth = 720; MinHeight = 560;
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            settings = AppSettings.Load();
            catalog = Catalog.Load();
            Build();
        }

        TextBlock L(string t) { return new TextBlock { Text = t, Foreground = Muted, Margin = new Thickness(0, 8, 0, 2) }; }
        TextBox T(string v) { return new TextBox { Text = v ?? "", Padding = new Thickness(6, 4, 6, 4), Background = Panel, Foreground = Fg, BorderBrush = Muted }; }

        void Build()
        {
            var root = new DockPanel { Margin = new Thickness(16) };
            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var save = new Button { Content = "Save", Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(18, 6, 18, 6), IsCancel = true };
            save.Click += (s, e) => { SaveAll(); DialogResult = true; };
            bottom.Children.Add(save); bottom.Children.Add(cancel);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var sp = new StackPanel();

            sp.Children.Add(new TextBlock { Text = "Connection", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg });
            sp.Children.Add(L("Scan source"));
            modeBox = new ComboBox { Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
            modeBox.Items.Add("Auto (SD card drive if inserted, otherwise Wi-Fi FTP)");
            modeBox.Items.Add("Wi-Fi FTP only");
            modeBox.Items.Add("SD card drive only");
            modeBox.SelectedIndex = settings.ConnectionMode == "ftp" ? 1 : settings.ConnectionMode == "sd" ? 2 : 0;
            sp.Children.Add(modeBox);

            var ftpGrid = new Grid();
            ftpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            ftpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            ftpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            ftpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ftpGrid.RowDefinitions.Add(new RowDefinition()); ftpGrid.RowDefinitions.Add(new RowDefinition());
            string[] heads = { "Switch IP (blank = auto-discover)", "Port", "FTP user", "FTP password" };
            for (int i = 0; i < 4; i++) { var h = L(heads[i]); Grid.SetColumn(h, i); ftpGrid.Children.Add(h); }
            hostBox = T(settings.FtpHost); hostBox.Margin = new Thickness(0, 0, 8, 0);
            portBox = T(settings.FtpPort.ToString()); portBox.Margin = new Thickness(0, 0, 8, 0);
            userBox = T(settings.FtpUser); userBox.Margin = new Thickness(0, 0, 8, 0);
            passBox = new PasswordBox { Padding = new Thickness(6, 4, 6, 4), Background = Panel, Foreground = Fg, BorderBrush = Muted };
            Grid.SetRow(hostBox, 1); Grid.SetColumn(hostBox, 0);
            Grid.SetRow(portBox, 1); Grid.SetColumn(portBox, 1);
            Grid.SetRow(userBox, 1); Grid.SetColumn(userBox, 2);
            Grid.SetRow(passBox, 1); Grid.SetColumn(passBox, 3);
            ftpGrid.Children.Add(hostBox); ftpGrid.Children.Add(portBox); ftpGrid.Children.Add(userBox); ftpGrid.Children.Add(passBox);
            sp.Children.Add(ftpGrid);
            string src;
            settings.ResolveCredential(out src);
            credNote = new TextBlock { Text = "Password: leave blank to keep the current one. Currently using login from: " + src + ". Passwords are never shown or logged.", Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            sp.Children.Add(credNote);
            clearPass = new CheckBox { Content = "Forget the FTP login saved in Settings (fall back to ftpsrv_config.ini)", Foreground = Fg, Margin = new Thickness(0, 4, 0, 0) };
            sp.Children.Add(clearPass);

            sp.Children.Add(L("SD card drive (used when the Switch SD card is plugged into this PC)"));
            sdBox = new ComboBox { Width = 320, HorizontalAlignment = HorizontalAlignment.Left, IsEditable = true };
            sdBox.Items.Add("");
            foreach (var d in DriveInfo.GetDrives())
            {
                try { if (d.IsReady) sdBox.Items.Add(d.RootDirectory.FullName + (LocalSdFs.LooksLikeSwitchSd(d.RootDirectory.FullName) ? "  (Switch SD detected)" : "")); } catch { }
            }
            sdBox.Text = settings.SdDrive;
            sp.Children.Add(sdBox);

            sp.Children.Add(new TextBlock { Text = "Remote sources & app updates", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg, Margin = new Thickness(0, 16, 0, 0) });
            sp.Children.Add(L("Remote sources manifest URL or GitHub owner/repo (optional — refreshes sources_catalog.json)"));
            manifestBox = T(settings.ManifestUrl); sp.Children.Add(manifestBox);
            sp.Children.Add(L("App self-update repo (GitHub owner/repo, optional)"));
            selfBox = T(settings.SelfUpdateRepo); sp.Children.Add(selfBox);

            sp.Children.Add(new TextBlock { Text = "Switch firmware & SSBU version", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg, Margin = new Thickness(0, 16, 0, 0) });
            sp.Children.Add(L("Used for the top status badges and the Compatibility column. Leave blank to auto-detect: Switch firmware from /ultimate/autoupdater/console_info.txt (written by SwitchUpdater.ovl on the Switch), otherwise installed_versions.json; SSBU from installed_versions.json."));
            var verRow = new StackPanel { Orientation = Orientation.Horizontal };
            fwBox = T(settings.SwitchFwOverride); fwBox.Width = 140; fwBox.Margin = new Thickness(0, 0, 16, 0);
            ssbuBox = T(settings.SsbuOverride); ssbuBox.Width = 140;
            verRow.Children.Add(new TextBlock { Text = "Switch FW override", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            verRow.Children.Add(fwBox);
            verRow.Children.Add(new TextBlock { Text = "SSBU override", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            verRow.Children.Add(ssbuBox);
            sp.Children.Add(verRow);
            var det = MainWindow.LastConsoleVersions;
            if (det != null)
                sp.Children.Add(new TextBlock { Text = "Currently detected: Switch FW " + (det.Hos.Length > 0 ? det.Hos + " (" + det.HosSource + ")" : "unknown") + " · SSBU " + (det.Ssbu.Length > 0 ? det.Ssbu + " (" + det.SsbuSource + ")" : "unknown"), Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });

            sp.Children.Add(new TextBlock { Text = "Automatic backups", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg, Margin = new Thickness(0, 16, 0, 0) });
            sp.Children.Add(L("Oldest backup snapshots are automatically pruned after each new backup when either limit is exceeded (0 = unlimited)."));
            var bkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            maxBackupCountBox = T(settings.MaxBackupCount.ToString()); maxBackupCountBox.Width = 90; maxBackupCountBox.Margin = new Thickness(0, 0, 16, 0);
            maxBackupSizeBox = T(settings.MaxBackupSizeMb.ToString()); maxBackupSizeBox.Width = 110;
            bkRow.Children.Add(new TextBlock { Text = "Max snapshots", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            bkRow.Children.Add(maxBackupCountBox);
            bkRow.Children.Add(new TextBlock { Text = "Max total size (MB)", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            bkRow.Children.Add(maxBackupSizeBox);
            sp.Children.Add(bkRow);
            int curBkCount; long curBkBytes;
            BackupManager.GetUsage(out curBkCount, out curBkBytes);
            sp.Children.Add(new TextBlock { Text = "Current backups: " + curBkCount + " snapshot" + (curBkCount == 1 ? "" : "s") + " using " + BackupManager.FormatBytes(curBkBytes) + " in " + BackupManager.Root, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });

            sp.Children.Add(new TextBlock { Text = "Tracked components (sources_catalog.json)", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg, Margin = new Thickness(0, 16, 0, 4) });
            catalogGrid = new DataGrid { AutoGenerateColumns = false, Height = 240, CanUserAddRows = false, Background = Panel, Foreground = Fg, RowBackground = Panel, HeadersVisibility = DataGridHeadersVisibility.Column };
            catalogGrid.Columns.Add(new DataGridCheckBoxColumn { Header = "Track", Binding = new System.Windows.Data.Binding("Enabled") { Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged }, Width = 60 });
            catalogGrid.Columns.Add(new DataGridTextColumn { Header = "Component", Binding = new System.Windows.Data.Binding("Name"), IsReadOnly = true, Width = 250 });
            catalogGrid.Columns.Add(new DataGridTextColumn { Header = "Category", Binding = new System.Windows.Data.Binding("Category"), IsReadOnly = true, Width = 110 });
            catalogGrid.Columns.Add(new DataGridTextColumn { Header = "GitHub repo", Binding = new System.Windows.Data.Binding("Repo") { Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.LostFocus }, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            catalogGrid.ItemsSource = catalog.Select(c => new CatalogToggleRow { Enabled = c.Enabled, Name = c.Name, Category = c.Category, Repo = c.Repo, Id = c.Id }).ToList();
            sp.Children.Add(catalogGrid);

            sp.Children.Add(L("Add a custom component (detected by file name in the Smash plugins folder or /switch/.overlays)"));
            var addRow = new StackPanel { Orientation = Orientation.Horizontal };
            customNameBox = T(""); customNameBox.Width = 200; customNameBox.Margin = new Thickness(0, 0, 8, 0);
            customRepoBox = T(""); customRepoBox.Width = 240; customRepoBox.Margin = new Thickness(0, 0, 8, 0);
            var addBtn = new Button { Content = "Add custom repo", Padding = new Thickness(12, 4, 12, 4) };
            addBtn.Click += (s, e) => AddCustom();
            addRow.Children.Add(new TextBlock { Text = "Name", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            addRow.Children.Add(customNameBox);
            addRow.Children.Add(new TextBlock { Text = "owner/repo", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            addRow.Children.Add(customRepoBox);
            addRow.Children.Add(addBtn);
            sp.Children.Add(addRow);

            scroll.Content = sp;
            root.Children.Add(scroll);
            Content = root;
        }

        void AddCustom()
        {
            catalogGrid.CommitEdit(DataGridEditingUnit.Row, true);
            string name = customNameBox.Text.Trim();
            string repo = customRepoBox.Text.Trim();
            if (name.Length == 0) { MessageBox.Show(this, "Enter a name for the custom component.", "Settings"); return; }
            var rows = ((List<CatalogToggleRow>)catalogGrid.ItemsSource).ToList();
            string id = "custom-" + name.ToLowerInvariant().Replace(" ", "-");
            var e = new CatalogEntry { Id = id, Name = name, Category = "Smash Plugin", Repo = repo, UpdateType = "Wi-Fi Push", Custom = true, Enabled = true };
            string stem = name.ToLowerInvariant().Replace(" ", "");
            e.Patterns.Add("*" + stem + "*");
            e.Files.Add(name);
            catalog.Add(e);
            rows.Add(new CatalogToggleRow { Enabled = true, Name = name, Category = e.Category, Repo = repo, Id = id });
            catalogGrid.ItemsSource = rows;
            customNameBox.Text = ""; customRepoBox.Text = "";
        }

        void SaveAll()
        {
            catalogGrid.CommitEdit(DataGridEditingUnit.Row, true);
            settings.ConnectionMode = modeBox.SelectedIndex == 1 ? "ftp" : modeBox.SelectedIndex == 2 ? "sd" : "auto";
            settings.FtpHost = hostBox.Text.Trim();
            int p; if (int.TryParse(portBox.Text.Trim(), out p) && p > 0) settings.FtpPort = p;
            string sd = (sdBox.Text ?? "").Trim();
            int paren = sd.IndexOf("  (", StringComparison.Ordinal);
            if (paren > 0) sd = sd.Substring(0, paren);
            settings.SdDrive = sd;
            settings.ManifestUrl = manifestBox.Text.Trim();
            settings.SelfUpdateRepo = selfBox.Text.Trim();
            settings.SwitchFwOverride = fwBox.Text.Trim();
            settings.SsbuOverride = ssbuBox.Text.Trim();
            int mbc; if (int.TryParse(maxBackupCountBox.Text.Trim(), out mbc) && mbc >= 0) settings.MaxBackupCount = mbc;
            int mbs; if (int.TryParse(maxBackupSizeBox.Text.Trim(), out mbs) && mbs >= 0) settings.MaxBackupSizeMb = mbs;
            if (clearPass.IsChecked == true) { settings.FtpUser = ""; settings.FtpPass = null; }
            else
            {
                if (userBox.Text.Trim().Length > 0) settings.FtpUser = userBox.Text.Trim();
                if (passBox.Password.Length > 0) settings.FtpPass = passBox.Password;
            }
            settings.Save();

            var rows = (List<CatalogToggleRow>)catalogGrid.ItemsSource;
            foreach (var r in rows)
            {
                var c = catalog.FirstOrDefault(x => x.Id == r.Id);
                if (c == null) continue;
                c.Enabled = r.Enabled;
                c.Repo = (r.Repo ?? "").Trim();
            }
            Catalog.Save(catalog);
        }
    }
}
