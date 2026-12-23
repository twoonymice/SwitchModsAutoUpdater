// v1.6.7: big bold status lettering on the background Switch console screen.
//  - CONNECTED (green) + Wi-Fi or SD card vector symbol, or NOT CONNECTED (red).
//  - RCM CONNECTED (green) or RCM OFF (red) underneath.
// Lives between the background artwork and the UI, IsHitTestVisible = false, so it never blocks foreground controls.
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Grid consoleStatusOverlayV167;
        TextBlock consoleConnTextV167, consoleRcmTextV167;
        StackPanel consoleIconRowV167;
        Path consoleWifiIconV167, consoleSdIconV167;
        DispatcherTimer consoleRcmTimerV167;
        bool consoleRcmDetectedV167;
        bool consoleRcmPollingV167;
        public Grid ConsoleStatusOverlayForTestV167 { get { return consoleStatusOverlayV167; } }
        public TextBlock ConsoleConnTextForTestV167 { get { return consoleConnTextV167; } }
        public TextBlock ConsoleRcmTextForTestV167 { get { return consoleRcmTextV167; } }
        public Path ConsoleWifiIconForTestV167 { get { return consoleWifiIconV167; } }
        public Path ConsoleSdIconForTestV167 { get { return consoleSdIconV167; } }
        public bool ConsoleRcmDetectedForTestV167 { get { return consoleRcmDetectedV167; } }
        public void SetConsoleRcmForTestV167(bool detected) { consoleRcmDetectedV167 = detected; UpdateConsoleStatusV167(); }

        static readonly Brush ConsoleGreenV167 = FreezeBrushV167(new SolidColorBrush(Color.FromRgb(0x3D, 0xF0, 0x8C)));
        static readonly Brush ConsoleRedV167 = FreezeBrushV167(new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x4D)));
        static Brush FreezeBrushV167(Brush b) { b.Freeze(); return b; }

        static TextBlock ConsoleLetteringV167(string tag, double size)
        {
            return new TextBlock
            {
                Tag = tag,
                FontSize = size,
                FontWeight = FontWeights.Black,
                FontFamily = new FontFamily("Segoe UI, Arial"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.95 }
            };
        }

        internal void InitConsoleStatusV167(Grid bgRoot)
        {
            try
            {
                if (bgRoot == null || consoleStatusOverlayV167 != null) return;
                consoleConnTextV167 = ConsoleLetteringV167("ConsoleConnTextV167", 46);
                consoleRcmTextV167 = ConsoleLetteringV167("ConsoleRcmTextV167", 30);
                consoleRcmTextV167.Margin = new Thickness(0, 10, 0, 0);

                consoleWifiIconV167 = new Path
                {
                    Tag = "ConsoleWifiIconV167",
                    Data = Geometry.Parse("M2,9 A15,15 0 0 1 30,9 M7,14 A9,9 0 0 1 25,14 M12,19 A3.5,3.5 0 0 1 20,19 M16,23.5 m-1.8,0 a1.8,1.8 0 1 0 3.6,0 a1.8,1.8 0 1 0 -3.6,0"),
                    StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                    Width = 32, Height = 26, Stretch = Stretch.Uniform, Margin = new Thickness(6, 0, 6, 0),
                    Fill = ConsoleGreenV167
                };
                consoleSdIconV167 = new Path
                {
                    Tag = "ConsoleSdIconV167",
                    Data = Geometry.Parse("M6,1 L17,1 L23,7 L23,27 L6,27 Z M9,4 L9,10 M12,4 L12,10 M15,4 L15,10 M18.5,6 L18.5,10"),
                    StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                    Width = 24, Height = 28, Stretch = Stretch.Uniform, Margin = new Thickness(6, 0, 6, 0),
                    Fill = Brushes.Transparent
                };
                consoleIconRowV167 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0), Tag = "ConsoleIconRowV167" };
                consoleIconRowV167.Children.Add(consoleWifiIconV167);
                consoleIconRowV167.Children.Add(consoleSdIconV167);

                var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                stack.Children.Add(consoleConnTextV167);
                stack.Children.Add(consoleIconRowV167);
                stack.Children.Add(consoleRcmTextV167);

                consoleStatusOverlayV167 = new Grid
                {
                    Tag = "ConsoleStatusOverlayV167",
                    IsHitTestVisible = false,
                    Opacity = 0.82,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                // Keep the lettering centered on the console screen (center of the artwork) and scaled with the window.
                var vb = new Viewbox { Stretch = Stretch.Uniform, Width = 560, Height = 230, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = stack };
                consoleStatusOverlayV167.Children.Add(vb);
                int idx = bgRoot.Children.IndexOf(pageBgImage);
                if (idx >= 0) bgRoot.Children.Insert(idx + 1, consoleStatusOverlayV167); else bgRoot.Children.Insert(0, consoleStatusOverlayV167);

                linkText.TargetUpdated += (s, e) => UpdateConsoleStatusV167();
                var dpd = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
                if (dpd != null && linkText != null) dpd.AddValueChanged(linkText, (s, e) => UpdateConsoleStatusV167());

                consoleRcmTimerV167 = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
                consoleRcmTimerV167.Tick += (s, e) => PollConsoleRcmV167();
                if (!isTestMode && !Program.SelfTestRunV1422) { consoleRcmTimerV167.Start(); PollConsoleRcmV167(); }
                Closed += (s, e) => { try { consoleRcmTimerV167.Stop(); } catch { } };
                UpdateConsoleStatusV167();
            }
            catch { }
        }

        void PollConsoleRcmV167()
        {
            if (consoleRcmPollingV167) return;
            consoleRcmPollingV167 = true;
            Task.Factory.StartNew(() =>
            {
                bool det = false;
                try { det = RcmDetector.Detect() != null; } catch { det = false; }
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        consoleRcmPollingV167 = false;
                        if (consoleRcmDetectedV167 != det) { consoleRcmDetectedV167 = det; UpdateConsoleStatusV167(); }
                    }));
                }
                catch { consoleRcmPollingV167 = false; }
            });
        }

        public void UpdateConsoleStatusV167PublicForTest() { UpdateConsoleStatusV167(); }

        internal void UpdateConsoleStatusV167()
        {
            try
            {
                if (consoleStatusOverlayV167 == null || linkText == null) return;
                string t = linkText.Text ?? "";
                bool connected = t.IndexOf("connected", StringComparison.OrdinalIgnoreCase) >= 0 && t.IndexOf("Not connected", StringComparison.OrdinalIgnoreCase) < 0
                    && t.IndexOf("Checking", StringComparison.OrdinalIgnoreCase) < 0;
                // The header text names the active transport ("SD Card (F:\) — connected" / "Switch Wi-Fi (ip) — connected at ...").
                bool sd, wifi;
                if (t.IndexOf("SD Card", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("SD card", StringComparison.OrdinalIgnoreCase) >= 0) { sd = connected; wifi = false; }
                else if (t.IndexOf("Wi-Fi", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("connected at", StringComparison.OrdinalIgnoreCase) >= 0) { sd = false; wifi = connected; }
                else { sd = connected && connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd; wifi = connected && !sd; }
                // Both transports available: show both symbols, active one first.
                bool bothSd = false;
                try { bothSd = wifi && ConsoleSdProbeV167.FindSwitchSdDrivesCachedV167(); } catch { }

                if (connected)
                {
                    consoleConnTextV167.Text = "CONNECTED";
                    consoleConnTextV167.Foreground = ConsoleGreenV167;
                    consoleIconRowV167.Visibility = Visibility.Visible;
                    consoleWifiIconV167.Visibility = (wifi || bothSd) ? Visibility.Visible : Visibility.Collapsed;
                    consoleSdIconV167.Visibility = (sd || bothSd) ? Visibility.Visible : Visibility.Collapsed;
                    consoleWifiIconV167.Stroke = ConsoleGreenV167;
                    consoleSdIconV167.Stroke = ConsoleGreenV167;
                    consoleWifiIconV167.Opacity = wifi ? 1.0 : 0.7;
                    consoleSdIconV167.Opacity = sd ? 1.0 : 0.7;
                }
                else
                {
                    consoleConnTextV167.Text = "NOT CONNECTED";
                    consoleConnTextV167.Foreground = ConsoleRedV167;
                    consoleIconRowV167.Visibility = Visibility.Collapsed;
                }
                if (consoleRcmDetectedV167)
                {
                    consoleRcmTextV167.Text = "RCM CONNECTED";
                    consoleRcmTextV167.Foreground = ConsoleGreenV167;
                }
                else
                {
                    consoleRcmTextV167.Text = "RCM OFF";
                    consoleRcmTextV167.Foreground = ConsoleRedV167;
                }
            }
            catch { }
        }
    }

    public static class ConsoleSdProbeV167
    {
        static DateTime sdScanCacheUtcV167 = DateTime.MinValue;
        static bool sdScanCacheValV167;
        // Cached (5 s) check so the console overlay never enumerates drives on every text change.
        public static bool FindSwitchSdDrivesCachedV167()
        {
            if ((DateTime.UtcNow - sdScanCacheUtcV167).TotalSeconds < 5) return sdScanCacheValV167;
            sdScanCacheUtcV167 = DateTime.UtcNow;
            try { sdScanCacheValV167 = LocalSdFs.FindSwitchSdDrives().Count > 0; } catch { sdScanCacheValV167 = false; }
            return sdScanCacheValV167;
        }
    }
}
