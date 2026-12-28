// v1.5.7: live RCM detector panel inside the main window's no-connection empty-list state, directly under the
// "Get Started / Start from Unmodded Switch" + "How to Connect?" buttons. Uses the same USB RCM + libusbK detector
// (RcmDetector) and one-click driver installer (ApxDriverInstaller) as the Start from Unmodded wizard.
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string EmptyRcmNotDetectedV157 = "RCM not detected";
        public const string EmptyRcmNotDetectedHintV157 = "Plug in your Switch while in RCM mode to inject a payload.";
        public const string EmptyRcmReadyV157 = "RCM detected (libusbK ready)";

        Border emptyRcmPanelV157;
        Ellipse emptyRcmDotV157;
        TextBlock emptyRcmTitleV157, emptyRcmDetailV157;
        Button emptyRcmInjectBtnV157, emptyRcmInstallBtnV157;
        DispatcherTimer emptyRcmTimerV157;
        RcmDeviceInfo emptyRcmDeviceV157;
        bool emptyRcmPollingV157, emptyRcmInstallingV157;
        bool emptyRcmRepollPendingV166;
        int emptyRcmPollGenV166;
        int emptyRcmPollCountV157;

        public const string EmptyRcmSdHintTextV159 = "Boots straight into Hekate USB Tools \u2192 SD Card (if your SD card doesn\u2019t have Hekate\u2019s bootloader folder yet, tap Tools \u2192 USB Tools \u2192 SD Card in Hekate).";
        TextBlock emptyRcmSdHintV159;
        public TextBlock EmptyRcmSdHintForTestV159 { get { return emptyRcmSdHintV159; } }
        public Border EmptyRcmPanelForTestV157 { get { return emptyRcmPanelV157; } }
        public string EmptyRcmTitleForTestV157 { get { return emptyRcmTitleV157 != null ? emptyRcmTitleV157.Text : ""; } }
        public string EmptyRcmDetailForTestV157 { get { return emptyRcmDetailV157 != null ? emptyRcmDetailV157.Text : ""; } }
        public Button EmptyRcmInjectButtonForTestV157 { get { return emptyRcmInjectBtnV157; } }
        public Button EmptyRcmInstallButtonForTestV157 { get { return emptyRcmInstallBtnV157; } }
        public bool EmptyRcmTimerRunningForTestV157 { get { return emptyRcmTimerV157 != null && emptyRcmTimerV157.IsEnabled; } }
        public int EmptyRcmPollCountForTestV157 { get { return emptyRcmPollCountV157; } }
        public void PollEmptyRcmForTestV157() { PollEmptyRcmV157(true); }

        static Button MakeEmptyRcmButtonV157(string label, Color bg)
        {
            var b = new Button
            {
                Content = label,
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(26, 12, 26, 12),
                MinHeight = 52,
                Foreground = Brushes.White,
                Background = new SolidColorBrush(bg),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(8)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        UIElement BuildEmptyRcmPanelV157()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            emptyRcmDotV157 = new Ellipse { Width = 14, Height = 14, Margin = new Thickness(0, 3, 10, 0), VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(emptyRcmDotV157, 0);
            grid.Children.Add(emptyRcmDotV157);

            var textCol = new StackPanel();
            emptyRcmTitleV157 = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
            emptyRcmDetailV157 = new TextBlock { FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(0xA4, 0xAC, 0xBE)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            textCol.Children.Add(emptyRcmTitleV157);
            textCol.Children.Add(emptyRcmDetailV157);
            Grid.SetColumn(textCol, 1);
            grid.Children.Add(textCol);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
            emptyRcmInstallBtnV157 = MakeEmptyRcmButtonV157("Install APX Driver", Color.FromRgb(0xB8, 0x82, 0x2E));
            emptyRcmInstallBtnV157.Visibility = Visibility.Collapsed;
            emptyRcmInstallBtnV157.ToolTip = "Install the libusbK APX driver (TegraRcmGUI-compatible) in one click so payloads can be injected.";
            emptyRcmInstallBtnV157.Click += (s, e) => StartEmptyRcmDriverInstallV157();
            emptyRcmInjectBtnV157 = MakeEmptyRcmButtonV157(CustomPayloadLabelV164, Color.FromRgb(0x2E, 0xB8, 0x6B));   // v1.6.4: renamed "Inject Custom Payload"
            emptyRcmInjectBtnV157.MinWidth = 160;   // v1.6.4
            emptyRcmInjectBtnV157.Padding = new Thickness(16, 8, 16, 8);   // v1.6.4: three giant buttons side by side
            emptyRcmInjectBtnV157.Template = MakeEjectTemplateSharedV155();   // v1.5.7: custom template so the disabled state shows our muted gray
            ToolTipService.SetShowOnDisabled(emptyRcmInjectBtnV157, true);
            emptyRcmInjectBtnV157.ToolTip = "Open Inject Payload to send a custom .bin payload (or Hekate) to the Switch in RCM.";
            emptyRcmInjectBtnV157.Click += (s, e) => { try { OpenInjectPayloadDialog(); } catch { } };
            btnRow.Children.Add(emptyRcmInstallBtnV157);
            btnRow.Children.Add(emptyRcmInjectBtnV157);   // v1.5.14: giant Inject Payload restored beside Inject Hekate USB Tools; v1.6.4: right-most "Inject Custom Payload"
            AddQuickInjectButtonV158(btnRow);   // v1.5.8: adaptive quick-inject button to the left of Inject Payload
            Grid.SetRow(btnRow, 1);
            Grid.SetColumn(btnRow, 0);
            Grid.SetColumnSpan(btnRow, 2);
            grid.Children.Add(btnRow);

            AddAutoInjectCheckV159(grid);   // v1.5.9; v1.6.3: Auto-inject row moved directly under the giant inject buttons, above the Hekate USB Tools instructions.

            // v1.5.9: always-visible Hekate SD-card instructions (v1.6.3: below the Auto-inject row).
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            emptyRcmSdHintV159 = new TextBlock
            {
                Text = EmptyRcmSdHintTextV159,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xEA, 0xF2)),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(emptyRcmSdHintV159, grid.RowDefinitions.Count - 1);
            Grid.SetColumn(emptyRcmSdHintV159, 0);
            Grid.SetColumnSpan(emptyRcmSdHintV159, 2);
            grid.Children.Add(emptyRcmSdHintV159);

            emptyRcmPanelV157 = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x80, 0x1E, 0x22, 0x2C)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x45, 0x36, 0x3A)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 12, 0, 0),   // v1.5.10
                MinWidth = 520,
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = grid
            };
            ApplyEmptyRcmStateV157(null);

            emptyRcmTimerV157 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            emptyRcmTimerV157.Tick += (s, e) => PollEmptyRcmV157(false);
            StateChanged += (s, e) => UpdateEmptyRcmPollingV157();
            IsVisibleChanged += (s, e) => UpdateEmptyRcmPollingV157();
            Closed += (s, e) => { try { emptyRcmTimerV157.Stop(); } catch { } };
            return emptyRcmPanelV157;
        }

        bool ModalDialogOpenV157()
        {
            try
            {
                if (!IsEnabled) return true;   // a modal ShowDialog disables its owner
                foreach (Window w in OwnedWindows)
                    if (w != null && w.IsVisible && (w is StartUnmoddedWizard || w is InjectPayloadDialog)) return true;
            }
            catch { }
            return false;
        }

        internal void UpdateEmptyRcmPollingV157()
        {
            if (emptyRcmTimerV157 == null) return;
            // The timer keeps running while a modal dialog is open, but each tick skips detection (see PollEmptyRcmV157),
            // so polling resumes by itself as soon as the dialog closes.
            bool run = disconnectedListOverlayV152 != null && disconnectedListOverlayV152.Visibility == Visibility.Visible
                && IsVisible && WindowState != WindowState.Minimized && !EmulatorModeV200.On;
            if (run && !emptyRcmTimerV157.IsEnabled) { emptyRcmTimerV157.Start(); PollEmptyRcmV157(false); }
            else if (!run && emptyRcmTimerV157.IsEnabled) emptyRcmTimerV157.Stop();
        }

        void PollEmptyRcmV157(bool force)
        {
            if (emptyRcmPanelV157 == null) return;
            if (!force)
            {
                if (ModalDialogOpenV157() || !IsVisible || WindowState == WindowState.Minimized
                    || disconnectedListOverlayV152 == null || disconnectedListOverlayV152.Visibility != Visibility.Visible)
                {
                    UpdateEmptyRcmPollingV157();
                    return;
                }
            }
            // v1.6.6: a forced poll that arrives while another poll is in flight is re-run afterwards, so it never gets lost
            // (and never applies a detection that started before the forced request).
            // v1.6.6: with a test detection hook installed, detect synchronously so a forced poll always reflects the
            // hook's current device (no thread-pool / dispatcher latency races). Any older async result is discarded.
            if (RcmDetector.DetectHookForTest != null)
            {
                emptyRcmPollGenV166++;
                emptyRcmPollingV157 = false;
                emptyRcmRepollPendingV166 = false;
                RcmDeviceInfo hookDev = null;
                try { hookDev = RcmDetector.Detect(); } catch { }
                emptyRcmPollCountV157++;
                emptyRcmDeviceV157 = hookDev;
                ApplyEmptyRcmStateV157(hookDev);
                return;
            }
            if (emptyRcmPollingV157) { if (force) emptyRcmRepollPendingV166 = true; return; }
            emptyRcmPollingV157 = true;
            emptyRcmPollCountV157++;
            int genV166 = ++emptyRcmPollGenV166;
            Task.Factory.StartNew(() =>
            {
                RcmDeviceInfo dev = null;
                try { dev = RcmDetector.Detect(); } catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    emptyRcmPollingV157 = false;
                    if (genV166 != emptyRcmPollGenV166) return;   // v1.6.6: superseded by a synchronous hook poll
                    emptyRcmDeviceV157 = dev;
                    ApplyEmptyRcmStateV157(dev);
                    if (emptyRcmRepollPendingV166) { emptyRcmRepollPendingV166 = false; PollEmptyRcmV157(true); }   // v1.6.6
                }));
            });
        }

        static readonly Brush EmptyRcmGreenV157 = new SolidColorBrush(Color.FromRgb(0x2E, 0xB8, 0x6B));
        static readonly Brush EmptyRcmGrayBgV157 = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38));
        static readonly Brush EmptyRcmGrayFgV157 = new SolidColorBrush(Color.FromRgb(0x7A, 0x80, 0x8C));

        // v1.5.7: the giant Inject Payload button is always visible; green + enabled only when RCM + libusbK are ready.
        void SetEmptyRcmInjectEnabledV157(bool ready)
        {
            emptyRcmInjectBtnV157.Visibility = Visibility.Visible;   // v1.5.14: restored
            emptyRcmInjectBtnV157.IsEnabled = ready;
            emptyRcmInjectBtnV157.Background = ready ? EmptyRcmGreenV157 : EmptyRcmGrayBgV157;
            emptyRcmInjectBtnV157.Foreground = ready ? Brushes.White : EmptyRcmGrayFgV157;
            emptyRcmInjectBtnV157.Cursor = ready ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
            SetQuickInjectEnabledV158(ready);   // v1.5.8: quick-inject button mirrors the same ready / disabled states
            SetStandardInjectEnabledV164(ready);   // v1.6.4: middle "Inject Hekate (Standard)" mirrors the same states
            RefreshQuickInjectLabelV158();   // v1.5.12: re-evaluate nyx.bin fallback (never last_payload.json)
        }

        void ApplyEmptyRcmStateV157(RcmDeviceInfo dev)
        {
            if (emptyRcmPanelV157 == null) return;
            if (dev == null)
            {
                emptyRcmPanelV157.Background = new SolidColorBrush(Color.FromArgb(0x80, 0x1E, 0x22, 0x2C));
                emptyRcmPanelV157.BorderBrush = new SolidColorBrush(Color.FromRgb(0x45, 0x36, 0x3A));
                emptyRcmDotV157.Fill = new SolidColorBrush(Color.FromRgb(0xD9, 0x3B, 0x3B));
                emptyRcmTitleV157.Text = EmptyRcmNotDetectedV157;
                emptyRcmTitleV157.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x8A));
                emptyRcmDetailV157.Text = EmptyRcmNotDetectedHintV157;
                emptyRcmInstallBtnV157.Visibility = Visibility.Collapsed;
                SetEmptyRcmInjectEnabledV157(false);
                emptyRcmInjectBtnV157.ToolTip = "Waiting for the Switch in RCM. Plug in your Switch while in RCM mode to inject a payload.";
            }
            else if (RcmDriverStates.IsReady(dev.Driver))
            {
                emptyRcmPanelV157.Background = new SolidColorBrush(Color.FromArgb(0x80, 0x17, 0x29, 0x22));
                emptyRcmPanelV157.BorderBrush = new SolidColorBrush(Color.FromRgb(0x2F, 0x8F, 0x62));
                emptyRcmDotV157.Fill = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
                emptyRcmTitleV157.Text = EmptyRcmReadyV157;
                emptyRcmTitleV157.Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
                emptyRcmDetailV157.Text = "Your Switch is in RCM and the libusbK driver is ready. Click Inject Hekate USB SD Tool to boot straight into Hekate USB Tools \u2192 SD Card, Inject Hekate (Standard) to boot the normal Hekate menu, or Inject Custom Payload to send a custom .bin payload.";
                emptyRcmInstallBtnV157.Visibility = Visibility.Collapsed;
                SetEmptyRcmInjectEnabledV157(true);
                emptyRcmInjectBtnV157.ToolTip = "Open Inject Payload to send a custom .bin payload (or Hekate) to the Switch in RCM.";
            }
            else
            {
                emptyRcmPanelV157.Background = new SolidColorBrush(Color.FromArgb(0x80, 0x2B, 0x24, 0x18));
                emptyRcmPanelV157.BorderBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0x82, 0x2E));
                emptyRcmDotV157.Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                emptyRcmTitleV157.Text = "RCM detected — APX driver needed";
                emptyRcmTitleV157.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                emptyRcmDetailV157.Text = emptyRcmInstallingV157
                    ? "Installing the libusbK APX driver…"
                    : "Your Switch is in RCM, but the libusbK APX driver is needed before a payload can be injected (" + RcmDriverStates.ShortName(dev.Driver) + "). Click Install APX Driver to set it up in one click.";
                emptyRcmInstallBtnV157.Visibility = Visibility.Visible;
                emptyRcmInstallBtnV157.IsEnabled = !emptyRcmInstallingV157;
                SetEmptyRcmInjectEnabledV157(false);
                emptyRcmInjectBtnV157.ToolTip = "The libusbK APX driver is needed before a payload can be injected. Click Install APX Driver first.";
            }
            EvaluateAutoInjectV159(dev);   // v1.5.9: edge-triggered opt-in auto-inject
        }

        void StartEmptyRcmDriverInstallV157()
        {
            if (emptyRcmInstallingV157) return;
            emptyRcmInstallingV157 = true;
            ApplyEmptyRcmStateV157(emptyRcmDeviceV157);
            Task.Factory.StartNew(() =>
            {
                ApxDriverInstallResult res;
                try { res = ApxDriverInstaller.InstallLibusbK(msg => { }); }
                catch (Exception ex) { res = new ApxDriverInstallResult { Ok = false, ExitCode = -1, Message = "Driver install failed: " + ex.Message }; }
                var r = res ?? new ApxDriverInstallResult { Ok = false, Message = "Driver install failed." };
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    emptyRcmInstallingV157 = false;
                    if (!r.Ok && emptyRcmDetailV157 != null) { ApplyEmptyRcmStateV157(emptyRcmDeviceV157); emptyRcmDetailV157.Text = r.Message; }
                    PollEmptyRcmV157(true);
                }));
            });
        }
    }
}
