// v1.7.42: SD Format / Format Details. Destructive format is gated behind typed confirmation,
// the central write gate, and drive-letter sanity checks (never C:, must be the detected SD root).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        internal void OpenSdFormatV1742()
        {
            string root = ToolSdRootV1514();
            bool ftp = connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Ftp;
            bool hasSwitchSd = !ftp && !string.IsNullOrEmpty(root) && Directory.Exists(root);
            var drives = SdFormatDialogV1742.RemovableDrivesV1749();
            if (!hasSwitchSd && drives.Count == 0)
            {
                MessageBox.Show(this, ftp ? "Not available on WiFi connection" : "No removable SD card detected. Plug a card into this PC (card reader or Hekate USB Tools) and try again.", "SD Format / Format Details", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string banner = hasSwitchSd ? "" : (ftp ? "Not available on WiFi connection for the Switch's card — plug a card into this PC, or pick another removable drive below." : "No Switch SD card detected — pick a removable drive below to manage it.");
            var dlg = new SdFormatDialogV1742(this, hasSwitchSd ? root : drives[0].RootDirectory.FullName, banner);
            ShowModelessV1736(dlg);
        }

        // v1.7.49: picker for opening a non-Switch removable drive in Explorer.
        internal void ShowOpenDrivePickerV1749()
        {
            var drives = SdFormatDialogV1742.RemovableDrivesV1749();
            if (drives.Count == 0)
            {
                MessageBox.Show(this, OpenSdCard.NotConnectedMessage, OpenSdCard.NotConnectedTitle, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var win = new Window
            {
                Title = "Open SD Card", Width = 520, Height = 300, Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = new SolidColorBrush(Color.FromRgb(0x11, 0x16, 0x22)), Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"), FontSize = 13
            };
            UiThemeV1423.ApplyToWindow(win);
            var stack = new StackPanel { Margin = new Thickness(18) };
            stack.Children.Add(new TextBlock { Text = "No Switch SD card detected. Open another removable drive?", FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
            var list = new ListBox { Margin = new Thickness(0, 12, 0, 12), Height = 130 };
            foreach (var d in drives) list.Items.Add(SdFormatDialogV1742.DescribeDriveV1749(d));
            list.SelectedIndex = 0;
            stack.Children.Add(list);
            var openBtn = new Button { Content = "Open in Explorer", Padding = new Thickness(14, 8, 14, 8), FontWeight = FontWeights.Bold };
            openBtn.Click += (s, e) =>
            {
                int i = list.SelectedIndex; if (i < 0) return;
                try { Process.Start("explorer.exe", "\"" + drives[i].RootDirectory.FullName + "\""); } catch { }
                win.Close();
            };
            stack.Children.Add(openBtn);
            win.Content = stack;
            ShowModelessV1736(win);
        }
    }

    public class SdFormatDialogV1742 : Window
    {
        readonly MainWindow owner;
        string root;
        readonly string detectedSwitchRoot;
        readonly ComboBox drivePicker;
        readonly TextBlock detailsText;
        readonly TextBlock nonSwitchWarning;
        readonly TextBlock status;
        readonly TextBox confirmBox;
        readonly Button formatBtn;

        public static List<DriveInfo> RemovableDrivesV1749()
        {
            var list = new List<DriveInfo>();
            try { foreach (var d in DriveInfo.GetDrives()) { try { if (d.DriveType == DriveType.Removable && d.IsReady) list.Add(d); } catch { } } } catch { }
            return list;
        }

        public static string DescribeDriveV1749(DriveInfo d)
        {
            string label = "", fmt = "", size = "";
            try { label = d.VolumeLabel; } catch { }
            try { fmt = d.DriveFormat; } catch { }
            try { size = (d.TotalSize / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB"; } catch { }
            bool sw = false; try { sw = LocalSdFs.LooksLikeSwitchSd(d.RootDirectory.FullName); } catch { }
            return d.Name.TrimEnd('\\') + (label.Length > 0 ? " " + label : "") + " — " + size + " " + fmt + (sw ? "  [Switch SD]" : "");
        }

        public SdFormatDialogV1742(MainWindow owner, string root) : this(owner, root, "") { }

        public SdFormatDialogV1742(MainWindow owner, string root, string banner)
        {
            this.owner = owner; this.root = root; Owner = owner;
            detectedSwitchRoot = owner != null ? owner.ToolSdRootV1514() : "";
            Title = "SD Format / Format Details";
            Width = 640; Height = 560; MinWidth = 520; MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            UiThemeV1423.ApplyToWindow(this);
            Background = new SolidColorBrush(Color.FromRgb(0x11, 0x16, 0x22));
            Foreground = Brushes.White; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;

            var stack = new StackPanel { Margin = new Thickness(18) };
            stack.Children.Add(new TextBlock { Text = "SD Format / Format Details", FontSize = 19, FontWeight = FontWeights.Bold });
            if (!string.IsNullOrEmpty(banner))
                stack.Children.Add(new TextBlock { Text = banner, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x3D)), FontWeight = FontWeights.SemiBold });
            stack.Children.Add(new TextBlock { Text = "Drive:", Margin = new Thickness(0, 12, 0, 4), Foreground = Brushes.LightGray });
            drivePicker = new ComboBox { FontSize = 13, Padding = new Thickness(6) };
            var drives = RemovableDrivesV1749();
            int sel = 0;
            for (int i = 0; i < drives.Count; i++)
            {
                drivePicker.Items.Add(DescribeDriveV1749(drives[i]));
                if (string.Equals(drives[i].RootDirectory.FullName, root, StringComparison.OrdinalIgnoreCase)) sel = i;
            }
            if (drives.Count > 0) { drivePicker.SelectedIndex = sel; root = drives[sel].RootDirectory.FullName; }
            stack.Children.Add(drivePicker);
            detailsText = new TextBlock
            {
                Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)), FontWeight = FontWeights.SemiBold
            };
            stack.Children.Add(detailsText);
            nonSwitchWarning = new TextBlock
            {
                Text = "⚠ This drive does NOT look like a Switch SD card. Formatting it will erase whatever is on it — double-check the drive letter, label and size above.",
                Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x3D)), FontWeight = FontWeights.Bold
            };
            stack.Children.Add(nonSwitchWarning);
            drivePicker.SelectionChanged += (s, e) =>
            {
                var ds = RemovableDrivesV1749();
                int i = drivePicker.SelectedIndex;
                if (i >= 0 && i < ds.Count) root = ds[i].RootDirectory.FullName;
                RefreshDetailsV1749();
            };
            RefreshDetailsV1749();
            stack.Children.Add(new TextBlock
            {
                Text = "Recommended formats:\n" +
                    "• FAT32 (32 KB cluster) — recommended for Switch homebrew / Atmosphère. Most stable; avoids the exFAT corruption homebrew can trigger.\n" +
                    "• exFAT — only if you need single files over 4 GB (e.g. large game dumps) and accept the corruption risk with homebrew. Nintendo's official driver handles it, homebrew often doesn't.\n" +
                    "• emuMMC — use a dedicated partition set up in Hekate (Partition SD Card), not a whole-card format; keep the FAT32 data partition for files.",
                Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap, LineHeight = 19
            });
            stack.Children.Add(new TextBlock
            {
                Text = "⚠ Formatting WIPES EVERYTHING on the card — games, saves, mods, emuMMC, all of it. There is no undo. Back up anything you care about first (Guided SD-to-SD Migration can copy to a new card).",
                Margin = new Thickness(0, 14, 0, 0), TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)), FontWeight = FontWeights.Bold
            });
            stack.Children.Add(new TextBlock { Text = "Type FORMAT to enable the format button:", Margin = new Thickness(0, 12, 0, 4), Foreground = Brushes.LightGray });
            confirmBox = new TextBox { FontSize = 14, Padding = new Thickness(6) };
            stack.Children.Add(confirmBox);
            formatBtn = new Button
            {
                Content = "Format SD Card as FAT32 — ERASE EVERYTHING",
                Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(14, 10, 14, 10),
                FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromRgb(0xC9, 0x3B, 0x3B)), BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, IsEnabled = false
            };
            confirmBox.TextChanged += (s, e) => formatBtn.IsEnabled = confirmBox.Text.Trim() == "FORMAT";
            formatBtn.Click += (s, e) => RunFormat();
            stack.Children.Add(formatBtn);
            status = new TextBlock { Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray };
            stack.Children.Add(status);
            Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }


        void RefreshDetailsV1749()
        {
            string fmt = "unknown", size = "", free = "";
            try
            {
                var di = new DriveInfo(Path.GetPathRoot(root));
                fmt = di.DriveFormat;
                size = (di.TotalSize / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB";
                free = (di.AvailableFreeSpace / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB free";
            }
            catch { }
            detailsText.Text = "Card: " + root + "\nCurrent format: " + fmt + (size.Length > 0 ? "   ·   " + size + "   ·   " + free : "");
            bool sw = false; try { sw = LocalSdFs.LooksLikeSwitchSd(root); } catch { }
            nonSwitchWarning.Visibility = sw ? Visibility.Collapsed : Visibility.Visible;
        }

        // v1.7.44: format chain — Windows format (Win11 updated allows FAT32 to 2TB),
        // PowerShell Format-Volume, then Ridgecrop fat32format.exe downloaded on demand.
        static string RunProcV1744(string exe, string args, string stdinText, out int exit)
        {
            exit = -1;
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = stdinText != null
            };
            using (var p = Process.Start(psi))
            {
                if (stdinText != null) { try { p.StandardInput.WriteLine(stdinText); p.StandardInput.Close(); } catch { } }
                string outp = p.StandardOutput.ReadToEnd();
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit(); exit = p.ExitCode;
                return (err + " " + outp).Trim();
            }
        }

        static bool IsFat32V1744(string letter)
        {
            try { return string.Equals(new DriveInfo(letter + "\\").DriveFormat, "FAT32", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        static string FormatChainV1744(string letter)
        {
            int exit; string detail;
            try
            {
                detail = RunProcV1744("format.com", letter + " /FS:FAT32 /Q /V:SWITCHSD /Y", null, out exit);
                if (exit == 0 && IsFat32V1744(letter)) return "✓ Formatted " + letter + " as FAT32 (label SWITCHSD). Reinstall Starter Essentials to set the card up again.";
            }
            catch (Exception ex) { detail = ex.Message; }
            try
            {
                string ps = "Format-Volume -DriveLetter " + letter[0] + " -FileSystem FAT32 -AllocationUnitSize 32768 -NewFileSystemLabel SWITCHSD -Force -Confirm:$false";
                detail = RunProcV1744("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps + "\"", null, out exit);
                if (exit == 0 && IsFat32V1744(letter)) return "✓ Formatted " + letter + " as FAT32 via Format-Volume. Reinstall Starter Essentials to set the card up again.";
            }
            catch (Exception ex) { detail = ex.Message; }
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater", "tools");
                Directory.CreateDirectory(dir);
                string exe = Path.Combine(dir, "fat32format.exe");
                if (!File.Exists(exe) || new FileInfo(exe).Length < 10000)
                {
                    using (var wc = new System.Net.WebClient())
                        wc.DownloadFile("https://ridgecrop.co.uk/fat32format.exe", exe);
                }
                if (new FileInfo(exe).Length < 10000) throw new Exception("fat32format download looks invalid");
                detail = RunProcV1744(exe, "-c64 " + letter, "y", out exit);
                if (IsFat32V1744(letter)) return "✓ Formatted " + letter + " as FAT32 via Ridgecrop fat32format. Reinstall Starter Essentials to set the card up again.";
            }
            catch (Exception ex) { detail = ex.Message; }
            return "Format failed. " + detail + "\nIf Windows refused FAT32 over 32 GB and the fat32format download was blocked, run guiformat/Rufus manually (FAT32, 32 KB cluster), then come back here.";
        }

        void RunFormat()
        {
            string driveRoot = Path.GetPathRoot(root) ?? "";
            string letter = driveRoot.TrimEnd('\\', '/');
            bool valid = letter.Length == 2 && letter[1] == ':' && char.ToUpperInvariant(letter[0]) != 'C' && Directory.Exists(root);
            if (valid)
            {
                try
                {
                    var di = new DriveInfo(letter + "\\");
                    string sys = Path.GetPathRoot(Environment.SystemDirectory) ?? "";
                    // v1.7.49: picker selection must still match; Switch-SD check only for the detected Switch card.
                    var ds = RemovableDrivesV1749();
                    int i = drivePicker.SelectedIndex;
                    bool pickerMatch = i >= 0 && i < ds.Count && string.Equals(ds[i].RootDirectory.FullName, root, StringComparison.OrdinalIgnoreCase);
                    bool isDetectedSwitch = !string.IsNullOrEmpty(detectedSwitchRoot) && string.Equals(detectedSwitchRoot, root, StringComparison.OrdinalIgnoreCase);
                    valid = di.DriveType == DriveType.Removable
                        && !string.Equals(driveRoot, sys, StringComparison.OrdinalIgnoreCase)
                        && pickerMatch
                        && (!isDetectedSwitch || LocalSdFs.LooksLikeSwitchSd(root));
                }
                catch { valid = false; }
            }
            if (!valid)
            {
                status.Text = "Refusing to format: " + root + " is not a currently detected removable drive (it may have been unplugged or swapped).";
                return;
            }
            if (owner != null && owner.MutatingBusyV1435)
            {
                status.Text = "⚠ Another SD write is already running. Wait for it to finish before formatting.";
                return;
            }
            bool looksSwitch = false; try { looksSwitch = LocalSdFs.LooksLikeSwitchSd(root); } catch { }
            var r = MessageBox.Show(this,
                "LAST WARNING: format " + letter + " as FAT32?\n\nEVERYTHING on the card will be erased permanently." + (looksSwitch ? "" : "\n\nThis drive does NOT look like a Switch SD card."),
                "Format SD Card", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (r != MessageBoxResult.Yes) return;
            if (!MainWriteNotifierV1435.TryBegin(owner, "Formatting SD card"))
            {
                status.Text = "⚠ Another SD write is already running. Wait for it to finish before formatting.";
                return;
            }
            formatBtn.IsEnabled = false; confirmBox.IsEnabled = false;
            status.Text = "Formatting " + letter + " as FAT32… do not unplug the card.";
            var t = new Thread(() =>
            {
                string msg = FormatChainV1744(letter);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    MainWriteNotifierV1435.End(owner);
                    status.Text = msg;
                    confirmBox.Text = ""; confirmBox.IsEnabled = true;
                }));
            });
            t.IsBackground = true; t.Start();
        }
    }
}
