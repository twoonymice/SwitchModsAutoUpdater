// v1.7.42: SD Format / Format Details. Destructive format is gated behind typed confirmation,
// the central write gate, and drive-letter sanity checks (never C:, must be the detected SD root).
using System;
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
            if (ftp || string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                MessageBox.Show(this, "Not available on WiFi connection", "SD Format / Format Details", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dlg = new SdFormatDialogV1742(this, root);
            ShowModelessV1736(dlg);
        }
    }

    public class SdFormatDialogV1742 : Window
    {
        readonly MainWindow owner;
        readonly string root;
        readonly TextBlock status;
        readonly TextBox confirmBox;
        readonly Button formatBtn;

        public SdFormatDialogV1742(MainWindow owner, string root)
        {
            this.owner = owner; this.root = root; Owner = owner;
            Title = "SD Format / Format Details";
            Width = 640; Height = 560; MinWidth = 520; MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            UiThemeV1423.ApplyToWindow(this);
            Background = new SolidColorBrush(Color.FromRgb(0x11, 0x16, 0x22));
            Foreground = Brushes.White; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;

            string fmt = "unknown", size = "", free = "";
            try
            {
                var di = new DriveInfo(Path.GetPathRoot(root));
                fmt = di.DriveFormat;
                size = (di.TotalSize / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB";
                free = (di.AvailableFreeSpace / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB free";
            }
            catch { }

            var stack = new StackPanel { Margin = new Thickness(18) };
            stack.Children.Add(new TextBlock { Text = "SD Format / Format Details", FontSize = 19, FontWeight = FontWeights.Bold });
            stack.Children.Add(new TextBlock
            {
                Text = "Card: " + root + "\nCurrent format: " + fmt + (size.Length > 0 ? "   ·   " + size + "   ·   " + free : ""),
                Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)), FontWeight = FontWeights.SemiBold
            });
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
                    valid = di.DriveType == DriveType.Removable
                        && !string.Equals(driveRoot, sys, StringComparison.OrdinalIgnoreCase)
                        && owner != null && string.Equals(owner.ToolSdRootV1514(), root, StringComparison.OrdinalIgnoreCase)
                        && LocalSdFs.LooksLikeSwitchSd(root);
                }
                catch { valid = false; }
            }
            if (!valid)
            {
                status.Text = "Refusing to format: " + root + " is not the currently detected removable Switch SD card.";
                return;
            }
            if (owner != null && owner.MutatingBusyV1435)
            {
                status.Text = "⚠ Another SD write is already running. Wait for it to finish before formatting.";
                return;
            }
            var r = MessageBox.Show(this,
                "LAST WARNING: format " + letter + " as FAT32?\n\nEVERYTHING on the card will be erased permanently.",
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
