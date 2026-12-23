// v1.5.0: Start from Unmodded — first-run RCM setup wizard, pinned RCM status banner,
// real embedded RCM jig & paperclip photos, one-click libwdi APX driver installer,
// and in-app Inject Payload dialog.
// Header button sits directly below "Offline Push" to the right of "Push Updates to Switch"
// inside the existing compact header height.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string StartFromUnmoddedButtonText = "Start from Unmodded";
        Button startUnmoddedBtn;

        StartUnmoddedWizard startUnmoddedWizard;
        InjectPayloadDialog injectPayloadDialog;
        public Button StartFromUnmoddedButtonForTest { get { return startUnmoddedBtn; } }
        public Button StartUnmoddedButtonForTest { get { return startUnmoddedBtn; } }
        public Button InjectPayloadButtonForTest { get { return payloadsBtn; } }
        public StartUnmoddedWizard StartUnmoddedWizardForTest { get { return startUnmoddedWizard; } }
        public InjectPayloadDialog InjectPayloadDialogForTest { get { return injectPayloadDialog; } }
        public Button OfflinePushButtonForTest { get { return bundleBtnTop; } }
        public Button PushUpdatesButtonForTest { get { return pushBtn; } }
        public string StartUnmoddedButtonTextForTest { get { return startUnmoddedBtn != null ? Convert.ToString(startUnmoddedBtn.Content) : ""; } }

        // Compact blue button placed directly below "Offline Push" to the right of the big "Push Updates to Switch" button.
        public Button BuildStartUnmoddedButton()
        {
            startUnmoddedBtn = MakeButton(StartFromUnmoddedButtonText, true, (s, e) => OpenStartUnmoddedWizard(0));
            startUnmoddedBtn.FontSize = 11;
            startUnmoddedBtn.FontWeight = FontWeights.SemiBold;
            startUnmoddedBtn.Padding = new Thickness(9, 2, 9, 2);
            startUnmoddedBtn.Margin = new Thickness(0, 3, 0, 0);
            startUnmoddedBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            startUnmoddedBtn.ToolTip = "Start from a completely unmodded Switch: guided walkthrough for RCM, one-click APX driver install, injecting Hekate, and installing Starter Essentials.";
            return startUnmoddedBtn;
        }

        public StartUnmoddedWizard OpenStartUnmoddedWizard()
        {
            return OpenStartUnmoddedWizard(0);
        }

        public StartUnmoddedWizard OpenStartUnmoddedWizard(int initialStep)
        {
            var dlg = new StartUnmoddedWizard(this, initialStep);
            startUnmoddedWizard = dlg;
            dlg.OnLaunchStarterEssentials = () =>
            {
                try { OpenStarter(); } catch { }
            };
            // v1.5.4: "Set Up Wi-Fi (How to Connect?)" on Step 4 closes the wizard and opens How to Connect? on the Wi-Fi (FTP) tab.
            dlg.OnOpenWifiConnectGuideV154 = () =>
            {
                Dispatcher.BeginInvoke(new Action(() => { try { OpenConnectGuide(0); } catch { } }));
            };
            // v1.5.4: Done on Step 4 closes the wizard and makes the main window pick up the detected Switch SD card
            // (immediate background connection check + a normal scan when the main window is idle).
            dlg.OnDoneV154 = root =>
            {
                try { RequestConnCheckV1438(true); } catch { }
                try
                {
                    if (!busy && !isTestMode && !Program.SelfTestRunV1422)
                        RunUniversalScan(activePage == AppPage.Smash ? "Scan Smash / SD" : "Scan Switch / SD", null, false);
                }
                catch { }
            };
            if (Program.SelfTestRunV1422)
            {
                dlg.ShowInTaskbar = false;
                dlg.ShowActivated = false;
                dlg.WindowStartupLocation = WindowStartupLocation.Manual;
                dlg.Left = -32000; dlg.Top = -32000; dlg.Opacity = 0;
                dlg.Show();
                return dlg;
            }
            dlg.ShowDialog();
            return dlg;
        }

        public InjectPayloadDialog OpenInjectPayloadDialog()
        {
            var dlg = new InjectPayloadDialog(this);
            injectPayloadDialog = dlg;
            if (Program.SelfTestRunV1422)
            {
                dlg.ShowInTaskbar = false;
                dlg.ShowActivated = false;
                dlg.WindowStartupLocation = WindowStartupLocation.Manual;
                dlg.Left = -32000; dlg.Top = -32000; dlg.Opacity = 0;
                dlg.Show();
                return dlg;
            }
            dlg.ShowDialog();
            return dlg;
        }
    }

    // Prominent 3-state live RCM status banner (pinned at top of wizard, outside ScrollViewer).
    public class RcmIndicator : Border
    {
        readonly Ellipse dot;
        readonly TextBlock title;
        readonly TextBlock detail;
        readonly Button injectBannerBtnV155;   // v1.5.5: large primary Inject Hekate button on the pinned banner (Step 2 & Step 3)
        public Button InjectHekateButtonForTestV155 { get { return injectBannerBtnV155; } }
        public event Action InjectHekateRequestedV155;
        RcmDeviceInfo lastDeviceV155;
        bool bannerInjectBusyV155;
        bool bannerInjectStepAllowedV155;
        public bool BannerHasDriverControlsForTestV155
        {
            get
            {
                foreach (var d in DescendantsV155(this))
                {
                    var b = d as Button;
                    if (b != null && Convert.ToString(b.Content) == "Install APX Driver") return true;
                    var t = d as TextBlock;
                    if (t != null && (t.Text ?? "").IndexOf("Already installed", StringComparison.Ordinal) >= 0) return true;
                }
                return false;
            }
        }
        static IEnumerable<DependencyObject> DescendantsV155(DependencyObject root)
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                yield return c;
                foreach (var g in DescendantsV155(c)) yield return g;
            }
        }

        public bool IsDetected { get; private set; }
        public Button InstallDriverButtonForTest { get { return null; } }   // v1.5.5: removed from the pinned banner
        public bool InstallButtonVisibleForTest { get { return false; } }
        public bool IsDriverNeededStateForTest { get { return title.Text == "APX Connected — Driver Needed"; } }
        bool bannerInstallBusy;
        public bool BannerInstallBusyForTest { get { return bannerInstallBusy; } }

        public void SetInstallBusy(bool busy)
        {
            bannerInstallBusy = busy;
            UpdateInjectButtonV155();
        }

        // v1.5.5: show the big Inject Hekate button only on Step 2 / Step 3; enable it only when the Switch is in RCM
        // with libusbK ready and no injection / driver install is running.
        public void SetInjectStepAllowedV155(bool allowed)
        {
            bannerInjectStepAllowedV155 = allowed;
            UpdateInjectButtonV155();
        }
        public void SetInjectBusyV155(bool busy)
        {
            bannerInjectBusyV155 = busy;
            injectBannerBtnV155.Content = busy ? "Injecting…" : "Inject Hekate";
            UpdateInjectButtonV155();
        }
        public bool InjectReadyV155
        {
            get { return lastDeviceV155 != null && RcmDriverStates.IsReady(lastDeviceV155.Driver); }
        }
        void UpdateInjectButtonV155()
        {
            if (injectBannerBtnV155 == null) return;
            injectBannerBtnV155.Visibility = bannerInjectStepAllowedV155 ? Visibility.Visible : Visibility.Collapsed;
            bool ready = InjectReadyV155 && !bannerInjectBusyV155 && !bannerInstallBusy;
            injectBannerBtnV155.IsEnabled = ready;
            if (bannerInjectBusyV155) injectBannerBtnV155.ToolTip = "Injecting the Hekate payload…";
            else if (lastDeviceV155 == null) injectBannerBtnV155.ToolTip = "Waiting for the Switch in RCM. Put the Switch into RCM and plug it into this PC over USB-C.";
            else if (!RcmDriverStates.IsReady(lastDeviceV155.Driver)) injectBannerBtnV155.ToolTip = "The libusbK APX driver is not ready yet. Click Install APX Driver in the driver panel below first.";
            else injectBannerBtnV155.ToolTip = "Inject the Hekate payload into the Switch in RCM.";
        }
        public void SetBannerDetailV155(string text)
        {
            if (!string.IsNullOrEmpty(text)) detail.Text = text;
        }
        public RcmDriverKind LastDriverKind { get; private set; }
        public string StatusTitleForTest { get { return title.Text; } }
        public string TitleText { get { return title.Text; } }
        public string StatusDetailForTest { get { return detail.Text; } }

        public RcmIndicator()
        {
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2C));
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x36, 0x3C, 0x4E));
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(12, 7, 12, 7);
            Margin = new Thickness(0, 0, 0, 8);

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            dot = new Ellipse { Width = 13, Height = 13, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(dot, 0);
            row.Children.Add(dot);

            var textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            title = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.Bold };
            detail = new TextBlock { FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0xA4, 0xAC, 0xBE)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
            textCol.Children.Add(title);
            textCol.Children.Add(detail);
            Grid.SetColumn(textCol, 1);
            row.Children.Add(textCol);

            // v1.5.5: the pinned banner no longer carries Install APX Driver / the libusbK badge (those stay in the
            // Step 2 / Step 3 driver panels and the Inject Payload dialog). Its right side holds one large primary
            // Inject Hekate button, shown on Step 2 and Step 3 only.
            injectBannerBtnV155 = new Button
            {
                Content = "Inject Hekate",
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(26, 10, 26, 10),
                MinHeight = 44,
                MinWidth = 170,
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)),
                Background = new SolidColorBrush(Color.FromRgb(0x2E, 0xB8, 0x6B)),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Visibility = Visibility.Collapsed,
                ToolTip = "Inject the Hekate payload into the Switch in RCM."
            };
            System.Windows.Controls.ToolTipService.SetShowOnDisabled(injectBannerBtnV155, true);
            var bst = new Style(typeof(Border));
            bst.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(8)));
            injectBannerBtnV155.Resources.Add(typeof(Border), bst);
            injectBannerBtnV155.Click += (s, e) => { var h = InjectHekateRequestedV155; if (h != null) h(); };
            Grid.SetColumn(injectBannerBtnV155, 2);
            row.Children.Add(injectBannerBtnV155);

            Child = row;
            SetDetected(null);
        }

        public void SetDetected(RcmDeviceInfo device)
        {
            IsDetected = device != null;
            LastDriverKind = device != null ? device.Driver : RcmDriverKind.Disconnected;
            lastDeviceV155 = device;
            if (device == null)
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2C));
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x45, 0x36, 0x3A));
                dot.Fill = new SolidColorBrush(Color.FromRgb(0xD9, 0x3B, 0x3B));
                title.Text = "Waiting for Switch in RCM…";
                title.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x8A));
                detail.Text = "No Switch in RCM detected on USB yet. Turns green automatically once Windows sees APX (VID 0955, PID 7321).";
            }
            else if (RcmDriverStates.IsReady(device.Driver))
            {
                Background = new SolidColorBrush(Color.FromRgb(0x17, 0x29, 0x22));
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2F, 0x8F, 0x62));
                dot.Fill = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
                title.Text = "RCM Detected — Ready to Inject";
                title.Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
                detail.Text = device.Description + " · libusbK driver (TegraRcmGUI-compatible) is ready.";
            }
            else
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x24, 0x18));
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0x82, 0x2E));
                dot.Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                title.Text = "APX Connected — Driver Needed";
                title.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                detail.Text = device.Description + " · Click \"Install APX Driver\" to bind libusbK (TegraRcmGUI-compatible) in one click.";
            }
            UpdateInjectButtonV155();
        }
    }

    public class StartUnmoddedWizard : Window
    {
        public const string WizardTitle = "Start from Unmodded — First-Run Setup";
        public const string HekateUsbToolsPath = "Tools → USB Tools → SD Card";

        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));

        readonly List<FrameworkElement> stepPanels = new List<FrameworkElement>();
        readonly TextBlock stepHeading;
        readonly ScrollViewer wizardScroll;
        readonly Button backBtn, nextBtn, cancelBtn;
        Button doneBtnV154;
        Button setupWifiBtnV154;
        public Button SetupWifiButtonForTestV154 { get { return setupWifiBtnV154; } }
        public bool WifiGuideClickedV154 { get; private set; }
        public Action OnOpenWifiConnectGuideV154;
        public Button DoneButtonForTestV154 { get { return doneBtnV154; } }
        public bool DoneClickedV154 { get; private set; }
        public Action<string> OnDoneV154;
        void UpdateDoneButtonV154()
        {
            if (doneBtnV154 == null) return;
            bool sdFound = lastSd != null && lastSd.Found;
            bool show = stepIndex == 3 && sdFound;
            doneBtnV154.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            doneBtnV154.IsEnabled = show;
        }
        readonly DispatcherTimer pollTimer;
        readonly int initialStepIndex;

        // Step 1
        CheckBox offCheck, pluggedCheck;
        CheckBox unpatchedCheckV151;          // v1.5.1: unpatched V1 confirmation
        CheckBox skipSerialCheckV151;         // v1.5.1: skip serial check
        public CheckBox SkipSerialCheckForTestV151 { get { return skipSerialCheckV151; } }
        Border unpatchedWarnV151;
        TextBlock unpatchedWarnTextV152;      // v1.5.2: collapsed when skip is checked
        DockPanel serialRowV152;              // v1.5.2: collapsed when skip is checked
        TextBlock skipSerialStatusV152;       // v1.5.2: green skipped status shown when checked
        TextBox serialBoxV151;
        Border serialBadgeV151;
        TextBlock serialBadgeTextV151;
        public FrameworkElement SerialRowForTestV152 { get { return serialRowV152; } }
        public TextBlock SkipSerialStatusForTestV152 { get { return skipSerialStatusV152; } }
        public TextBlock UnpatchedWarnTextForTestV152 { get { return unpatchedWarnTextV152; } }
        SerialCheckResultV151 lastSerialV151;
        // Pinned RCM banner + Step 2
        RcmIndicator rcmIndicator;
        Image jigPhotoImg, paperclipPhotoImg;
        FrameworkElement step2Panel;
        // Step 3
        TextBlock hekatePayloadText, injectStatusText;
        ProgressBar injectProgress;
        Button injectHekateBtn, downloadHekateBtn, browsePayloadBtn;
        DriverStatusPanel driverPanelStep2, driverPanelStep3;
        string customPayloadPath = "";
        bool hekateInjected;
        bool injectBusy;
        // Step 4
        TextBlock sdStatusText, sdDetailsText;
        Button launchStarterBtn, finishBtn;
        internal CheckBox overlayInstallCheckV1511;   // v1.5.11
        public CheckBox OverlayInstallCheckForTestV1511 { get { return overlayInstallCheckV1511; } }

        int stepIndex;
        // v1.5.4: Step 1 checkbox sync state
        Action applySkipCollapseV152;
        bool syncingStep1Checks;
        bool applyingSerialCheckV154;
        bool TypedSerialIsUnpatchedV154()
        {
            return lastSerialV151 != null && lastSerialV151.Status == SerialPatchStatusV151.Unpatched
                && serialBoxV151 != null && !string.IsNullOrWhiteSpace(serialBoxV151.Text);
        }
        // fromSkip=true: the skip-serial checkbox changed; otherwise the bottom unpatched-V1 checkbox changed.
        void SyncStep1ChecksV154(bool fromSkip, bool isChecked)
        {
            if (syncingStep1Checks) return;
            syncingStep1Checks = true;
            try
            {
                if (fromSkip)
                {
                    if (isChecked)
                    {
                        if (unpatchedCheckV151 != null) unpatchedCheckV151.IsChecked = true;
                    }
                    else if (unpatchedCheckV151 != null && !TypedSerialIsUnpatchedV154())
                    {
                        unpatchedCheckV151.IsChecked = false;
                    }
                }
                else if (!applyingSerialCheckV154 && skipSerialCheckV151 != null)
                {
                    if (isChecked) skipSerialCheckV151.IsChecked = true;
                    else if (skipSerialCheckV151.IsChecked == true) skipSerialCheckV151.IsChecked = false;
                }
            }
            finally { syncingStep1Checks = false; }
            if (applySkipCollapseV152 != null) applySkipCollapseV152();
        }
        bool rcmSeen;
        SdWatchResult lastSd = new SdWatchResult();

        public Action OnLaunchStarterEssentials;

        // Test hooks & accessors
        public int CurrentStepForTest { get { return stepIndex; } }
        public int StepIndexForTest { get { return stepIndex; } }
        public RcmIndicator RcmIndicatorForTest { get { return rcmIndicator; } }
        public Button NextButtonForTest { get { return nextBtn; } }
        public Button BackButtonForTest { get { return backBtn; } }
        public CheckBox OffCheckForTest { get { return offCheck; } }
        public CheckBox PluggedCheckForTest { get { return pluggedCheck; } }
        public CheckBox InjectConfirmForTest { get { return null; } }
        public Button InjectHekateButtonForTest { get { return injectHekateBtn; } }
        public Button ScanModsButtonForTest { get { return finishBtn; } }
        public Button StarterButtonForTest { get { return launchStarterBtn; } }
        public TextBlock SdStatusForTest { get { return sdDetailsText; } }
        public TextBlock InjectStatusForTest { get { return injectStatusText; } }
        public Button BrowseCustomButtonForTest { get { return browsePayloadBtn; } }
        public string CustomPayloadPathForTest { get { return customPayloadPath; } }
        public SdWatchResult LastSdResultForTest { get { return lastSd; } }
        public InjectResult LastInjectResultForTest { get; private set; }
        public bool NextEnabledForTest { get { return nextBtn.IsEnabled; } }
        public bool BackEnabledForTest { get { return backBtn.IsEnabled; } }
        public bool RcmDetectedForTest { get { return rcmIndicator != null && rcmIndicator.IsDetected; } }
        public RcmIndicator PinnedRcmBannerForTest { get { return rcmIndicator; } }
        public ScrollViewer WizardScrollViewerForTest { get { return wizardScroll; } }
        public Image JigPhotoImageForTest { get { return jigPhotoImg; } }
        public Image PaperclipPhotoImageForTest { get { return paperclipPhotoImg; } }
        public FrameworkElement Step2PanelForTest { get { return step2Panel; } }
        public bool StarterButtonEnabledForTest { get { return launchStarterBtn != null && launchStarterBtn.IsEnabled; } }
        public string SdStatusTextForTest { get { return sdStatusText != null ? sdStatusText.Text : ""; } }
        public string InjectStatusTextForTest { get { return injectStatusText != null ? injectStatusText.Text : ""; } }
        public bool InjectBusyForTest { get { return injectBusy; } }
        public DriverStatusPanel DriverPanelStep2ForTest { get { return driverPanelStep2; } }
        public DriverStatusPanel DriverPanelStep3ForTest { get { return driverPanelStep3; } }
        public string SelectedPayloadPathForTest { get { return customPayloadPath; } }
        public string HekatePayloadLabelForTest { get { return hekatePayloadText != null ? hekatePayloadText.Text : ""; } }
        public void SetStep1ChecksForTest(bool off, bool plugged) { offCheck.IsChecked = off; pluggedCheck.IsChecked = plugged; if (unpatchedCheckV151 != null) unpatchedCheckV151.IsChecked = true; RefreshNav(); }
        public void SetStep1ChecksV151ForTest(bool off, bool plugged, bool unpatched) { offCheck.IsChecked = off; pluggedCheck.IsChecked = plugged; unpatchedCheckV151.IsChecked = unpatched; RefreshNav(); }
        public CheckBox UnpatchedCheckForTestV151 { get { return unpatchedCheckV151; } }
        public Border UnpatchedWarningForTestV151 { get { return unpatchedWarnV151; } }
        public TextBox SerialBoxForTestV151 { get { return serialBoxV151; } }
        public Border SerialBadgeForTestV151 { get { return serialBadgeV151; } }
        public string SerialBadgeTextForTestV151 { get { return serialBadgeTextV151 != null ? serialBadgeTextV151.Text : ""; } }
        public SerialCheckResultV151 LastSerialResultForTestV151 { get { return lastSerialV151; } }

        // Live offline lookup as the user types. Unpatched auto-ticks the confirmation checkbox; Patched un-ticks it.
        public SerialCheckResultV151 ApplySerialCheckV151(string text)
        {
            var r = SwitchSerialCheckV151.Check(text);
            lastSerialV151 = r;
            if (serialBadgeV151 == null) return r;
            if (r.Status == SerialPatchStatusV151.Empty) { serialBadgeV151.Visibility = Visibility.Collapsed; return r; }
            serialBadgeV151.Visibility = Visibility.Visible;
            serialBadgeTextV151.Text = r.Badge;
            serialBadgeV151.ToolTip = string.IsNullOrEmpty(r.Detail) ? null : r.Detail;
            Color bg, fg;
            switch (r.Status)
            {
                case SerialPatchStatusV151.Unpatched: bg = Color.FromRgb(0x17, 0x3A, 0x2A); fg = Color.FromRgb(0x3D, 0xD6, 0x8C); break;
                case SerialPatchStatusV151.PossiblyPatched: bg = Color.FromRgb(0x3D, 0x30, 0x16); fg = Color.FromRgb(0xFF, 0xB8, 0x4D); break;
                case SerialPatchStatusV151.Patched: bg = Color.FromRgb(0x3E, 0x1C, 0x1C); fg = Color.FromRgb(0xFF, 0x7B, 0x7B); break;
                case SerialPatchStatusV151.Invalid: bg = Color.FromRgb(0x3E, 0x1C, 0x1C); fg = Color.FromRgb(0xFF, 0x7B, 0x7B); break;
                default: bg = Color.FromRgb(0x25, 0x29, 0x33); fg = Color.FromRgb(0xC4, 0xCA, 0xD8); break;
            }
            serialBadgeV151.Background = new SolidColorBrush(bg);
            serialBadgeTextV151.Foreground = new SolidColorBrush(fg);
            if (unpatchedCheckV151 != null)
            {
                // v1.5.4: an automatic tick/untick from a typed serial must not collapse the serial row the user is typing in.
                applyingSerialCheckV154 = true;
                try
                {
                    if (r.Status == SerialPatchStatusV151.Unpatched) unpatchedCheckV151.IsChecked = true;
                    else if (r.Status == SerialPatchStatusV151.Patched) unpatchedCheckV151.IsChecked = false;
                }
                finally { applyingSerialCheckV154 = false; }
            }
            return r;
        }
        public void SetCustomPayloadForTest(string path) { SetCustomPayload(path); }
        public bool HekateInjectedForTest { get { return hekateInjected; } set { hekateInjected = value; RefreshNav(); } }

        public void ForceRcmDetectedForTest()
        {
            rcmSeen = true;
            var dev = new RcmDeviceInfo { Description = "Nintendo APX (RCM) device (VID 0955, PID 7321)", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
            if (rcmIndicator != null) rcmIndicator.SetDetected(dev);
            UpdateDriverPanels(dev);
            RefreshInstalledBadgesV154(dev);
            RefreshNav();
        }

        public void GoToStepForTest(int index) { ShowStep(index); }

        public StartUnmoddedWizard(Window owner) : this(owner, 0) { }

        public StartUnmoddedWizard(Window owner, int initialStep)
        {
            initialStepIndex = Math.Max(0, Math.Min(3, initialStep));
            Title = WizardTitle;
            Width = 760; Height = 640; MinWidth = 660; MinHeight = 520;
            if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;

            var root = new DockPanel { Margin = new Thickness(16, 12, 16, 12), LastChildFill = true };

            // Top header (title + step subtitle)
            var header = new StackPanel { Margin = new Thickness(2, 0, 0, 6) };
            header.Children.Add(new TextBlock { Text = "Start from Unmodded", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Fg });
            stepHeading = new TextBlock { Text = "", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            header.Children.Add(stepHeading);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Pinned prominent RCM status banner — OUTSIDE the ScrollViewer so it is always visible without scrolling!
            rcmIndicator = new RcmIndicator();
            rcmIndicator.InjectHekateRequestedV155 += () => StartHekateInjection();
            DockPanel.SetDock(rcmIndicator, Dock.Top);
            root.Children.Add(rcmIndicator);

            // Bottom navigation bar
            var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            backBtn = MakeBtn("Back", false); backBtn.Click += (s, e) => ShowStep(stepIndex - 1);
            nextBtn = MakeBtn("Next", true); nextBtn.Click += (s, e) => ShowStep(stepIndex + 1);
            // v1.5.4: Step 4 bottom-right primary Done button, shown & enabled only once the Switch SD card is detected.
            doneBtnV154 = MakeBtn("Done", true);
            doneBtnV154.Visibility = Visibility.Collapsed;
            doneBtnV154.IsEnabled = false;
            doneBtnV154.ToolTip = "Available once the Switch SD card is detected on this PC.";
            doneBtnV154.Click += (s, e) => { DoneClickedV154 = true; Close(); if (OnDoneV154 != null) { try { OnDoneV154(lastSd != null ? lastSd.Root : ""); } catch { } } };
            cancelBtn = MakeBtn("Cancel", false); cancelBtn.IsCancel = true; cancelBtn.Click += (s, e) => Close();
            nav.Children.Add(backBtn); nav.Children.Add(nextBtn); nav.Children.Add(doneBtnV154); nav.Children.Add(cancelBtn);
            DockPanel.SetDock(nav, Dock.Bottom);
            root.Children.Add(nav);

            var body = new StackPanel();
            body.Children.Add(BuildStepConfirmOff());
            step2Panel = BuildStepRcm();
            body.Children.Add(step2Panel);
            body.Children.Add(BuildStepInject());
            body.Children.Add(BuildStepSdCard());
            wizardScroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            root.Children.Add(wizardScroll);
            Content = root;

            pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            pollTimer.Tick += (s, e) => PollDevices();
            Loaded += (s, e) => { ShowStep(initialStepIndex); PollDevices(); pollTimer.Start(); };
            Closed += (s, e) =>
            {
                try { pollTimer.Stop(); } catch { }
                try { if (jigGifV151 != null) jigGifV151.Stop(); } catch { }
                try { if (paperclipGifV151 != null) paperclipGifV151.Stop(); } catch { }
            };
        }

        FrameworkElement BuildStepConfirmOff()
        {
            var sp = StepPanel();
            sp.Children.Add(BodyText("This walkthrough starts a completely unmodded (stock) Switch from scratch. It only works on unpatched, RCM-capable units; patched and Mariko units can show a black screen in RCM but cannot run an injected payload."));
            // v1.5.1: compact unpatched-V1 warning + serial check link at the top of Step 1.
            unpatchedWarnV151 = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x24, 0x18)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0x82, 0x2E)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 7)
            };
            var wsp = new StackPanel();
            unpatchedWarnTextV152 = new TextBlock
            {
                Text = "⚠ Only unpatched V1 Switch models can be modded through RCM. Patched V1, V2, Switch Lite and OLED models cannot — they need a modchip.",
                Foreground = Amber, FontWeight = FontWeights.SemiBold, FontSize = 12, TextWrapping = TextWrapping.Wrap
            };
            wsp.Children.Add(unpatchedWarnTextV152);
            // v1.5.1: built-in offline serial checker (no web request) + live badge.
            serialRowV152 = new DockPanel { Margin = new Thickness(0, 5, 0, 0), LastChildFill = true };
            serialRowV152.Children.Add(new TextBlock { Text = "Serial (bottom of Switch):", Foreground = Fg, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            serialBoxV151 = new TextBox
            {
                Width = 170, MaxLength = 20, FontFamily = new FontFamily("Consolas"), FontSize = 12.5,
                Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x10, 0x13, 0x1A)),
                Foreground = Fg, CaretBrush = Fg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x40, 0x52)), BorderThickness = new Thickness(1),
                ToolTip = "Type the serial number from the sticker on the bottom of the Switch, e.g. XAW1004500…  Only the prefix and first 6 digits are used. Checked offline.",
                CharacterCasing = CharacterCasing.Upper
            };
            serialRowV152.Children.Add(serialBoxV151);
            serialBadgeV151 = new Border
            {
                CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33)), Visibility = Visibility.Collapsed
            };
            serialBadgeTextV151 = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            serialBadgeV151.Child = serialBadgeTextV151;
            serialRowV152.Children.Add(serialBadgeV151);
            wsp.Children.Add(serialRowV152);
            // v1.5.2: green compact skipped status shown when skipSerialCheckV151 is checked.
            skipSerialStatusV152 = new TextBlock
            {
                Text = "✓ Serial check skipped — confirmed unpatched / modded",
                Foreground = Green, FontWeight = FontWeights.SemiBold, FontSize = 12,
                TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed
            };
            wsp.Children.Add(skipSerialStatusV152);
            // v1.5.1/v1.5.2: experienced / returning users can skip typing the serial (collapses serial input & turns panel green).
            skipSerialCheckV151 = new CheckBox
            {
                Content = "I already know my Switch is unpatched / modded (skip serial check)",
                Foreground = Fg, FontSize = 11.5, Margin = new Thickness(0, 5, 0, 0)
            };
            applySkipCollapseV152 = () =>
            {
                bool skipped = skipSerialCheckV151 != null && skipSerialCheckV151.IsChecked == true;
                if (unpatchedWarnTextV152 != null) unpatchedWarnTextV152.Visibility = skipped ? Visibility.Collapsed : Visibility.Visible;
                if (serialRowV152 != null) serialRowV152.Visibility = skipped ? Visibility.Collapsed : Visibility.Visible;
                if (skipSerialStatusV152 != null) skipSerialStatusV152.Visibility = skipped ? Visibility.Visible : Visibility.Collapsed;
                if (unpatchedWarnV151 != null)
                {
                    unpatchedWarnV151.Background = skipped
                        ? new SolidColorBrush(Color.FromRgb(0x13, 0x2A, 0x1E))
                        : new SolidColorBrush(Color.FromRgb(0x2B, 0x24, 0x18));
                    unpatchedWarnV151.BorderBrush = skipped
                        ? new SolidColorBrush(Color.FromRgb(0x2E, 0x9B, 0x5E))
                        : new SolidColorBrush(Color.FromRgb(0xB8, 0x82, 0x2E));
                }
                if (skipSerialCheckV151 != null)
                    skipSerialCheckV151.Margin = skipped ? new Thickness(0, 3, 0, 0) : new Thickness(0, 5, 0, 0);
            };
            // v1.5.4: two-way sync between the skip-serial checkbox and the bottom unpatched-V1 confirmation checkbox.
            skipSerialCheckV151.Checked += (s, e) => { SyncStep1ChecksV154(true, true); RefreshNav(); };
            skipSerialCheckV151.Unchecked += (s, e) => { SyncStep1ChecksV154(true, false); RefreshNav(); };
            wsp.Children.Add(skipSerialCheckV151);
            serialBoxV151.TextChanged += (s, e) => ApplySerialCheckV151(serialBoxV151.Text);
            unpatchedWarnV151.Child = wsp;
            sp.Children.Add(unpatchedWarnV151);

            var card = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 2, 0, 8) };
            var csp = new StackPanel();
            csp.Children.Add(new TextBlock { Text = "Before anything else, get the Switch ready:", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 5) });
            csp.Children.Add(Bullet("Fully turn the Switch OFF — hold Power, choose Power Options → Turn Off (sleep mode is not off)."));
            csp.Children.Add(Bullet("Remove any game card, and keep the microSD card you want to mod inserted in the Switch."));
            csp.Children.Add(Bullet("Plug the Switch directly into this PC with a USB-C data cable (not a charge-only cable)."));
            card.Child = csp;
            sp.Children.Add(card);
            offCheck = MakeCheck("My Switch is fully turned off (not sleeping)");
            pluggedCheck = MakeCheck("My Switch is plugged into this PC with a USB-C data cable");
            sp.Children.Add(offCheck);
            sp.Children.Add(pluggedCheck);
            unpatchedCheckV151 = MakeCheck("I confirmed my Switch is an unpatched V1 model");
            unpatchedCheckV151.Checked += (s, e) => { SyncStep1ChecksV154(false, true); RefreshNav(); };
            unpatchedCheckV151.Unchecked += (s, e) => { SyncStep1ChecksV154(false, false); RefreshNav(); };
            sp.Children.Add(unpatchedCheckV151);
            sp.Children.Add(BodyText("When all three boxes are ticked, choose Next. Nothing is sent to the Switch on this step."));
            return sp;
        }

        FrameworkElement BuildStepRcm()
        {
            var sp = StepPanel();
            sp.Children.Add(BodyText("Put the Switch into RCM (Recovery Mode — the screen stays completely black). Pick ONE method below:"));

            // Side-by-side 2-column grid so Method A and Method B fit cleanly with minimal/zero scrolling
            var cols = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var jigCard = BuildMethodCard(true);
            Grid.SetColumn(jigCard, 0);
            cols.Children.Add(jigCard);

            var clipCard = BuildMethodCard(false);
            Grid.SetColumn(clipCard, 2);
            cols.Children.Add(clipCard);
            sp.Children.Add(cols);

            var comboNote = new Border { Background = Panel, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 6) };
            comboNote.Child = new TextBlock
            {
                Text = "Then (with jig/paperclip seated & USB-C plugged in): hold Volume Up, tap Power once, and release both. Watch the pinned banner at the top — it turns green as soon as RCM is detected.",
                Foreground = Fg, FontSize = 12, TextWrapping = TextWrapping.Wrap
            };
            sp.Children.Add(comboNote);

            driverPanelStep2 = new DriverStatusPanel(() => PollDevices());
            driverPanelStep2.ShowInstalledBadgeV154 = true;   // v1.5.4: same green "already installed (libusbK)" badge as the Inject Payload dialog
            sp.Children.Add(driverPanelStep2);

            sp.Children.Add(new TextBlock
            {
                Text = "Still waiting? Unplug USB, hold Power for 12s to force off, verify only pins 1 & 10 are bridged, and retry. Never force anything into the rail.",
                Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            });
            return sp;
        }

        Border BuildMethodCard(bool jig)
        {
            var card = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 10, 8) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = jig ? "Method A — RCM Jig (recommended)" : "Method B — Paperclip (no jig handy)",
                FontWeight = FontWeights.Bold, FontSize = 12.5,
                Foreground = jig ? Green : Amber,
                Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap
            });

            // v1.5.1: looping animated GIF in a dark-glass rounded frame — shows the jig / paperclip sliding down the right rail.
            var photoFrame = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x10, 0x13, 0x1A)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x3A, 0x4C)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 3),
                Height = 104,
                ClipToBounds = true
            };
            var player = new AnimatedGifPlayerV151(jig ? StartUnmoddedAssets.JigAnimResource : StartUnmoddedAssets.PaperclipAnimResource);
            var img = player.Image;
            if (jig) { jigPhotoImg = img; jigGifV151 = player; } else { paperclipPhotoImg = img; paperclipGifV151 = player; }
            photoFrame.Child = img;
            sp.Children.Add(photoFrame);

            // v1.5.2: dual-use credit & video guide link directly under each Step 2 GIF.
            var guideRow = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 5) };
            var linkBrush = new SolidColorBrush(Color.FromRgb(0x7B, 0xAA, 0xFF));
            if (jig)
            {
                guideRow.Inlines.Add(new Run("Clip & guide: ") { Foreground = Muted });
                var h = new Hyperlink(new Run("Lotus Tech (YouTube)")) { NavigateUri = new Uri(RcmJigGuideUrlV152), Foreground = linkBrush, ToolTip = RcmJigGuideUrlV152 };
                h.Click += (s, e) => { try { BrowserLinks.Open(RcmJigGuideUrlV152); } catch { } };
                guideRow.Inlines.Add(h);
                methodAGuideLinkV152 = guideRow;
            }
            else
            {
                guideRow.Inlines.Add(new Run("Clip & guide: ") { Foreground = Muted });
                var h1 = new Hyperlink(new Run("MajorKooper (YouTube)")) { NavigateUri = new Uri(RcmPaperclipGuideUrlV152), Foreground = linkBrush, ToolTip = RcmPaperclipGuideUrlV152 };
                h1.Click += (s, e) => { try { BrowserLinks.Open(RcmPaperclipGuideUrlV152); } catch { } };
                guideRow.Inlines.Add(h1);
                guideRow.Inlines.Add(new Run("  ·  button clip: ") { Foreground = Muted });
                var h2 = new Hyperlink(new Run("Lotus Tech")) { NavigateUri = new Uri(RcmJigGuideUrlV152), Foreground = linkBrush, ToolTip = RcmJigGuideUrlV152 };
                h2.Click += (s, e) => { try { BrowserLinks.Open(RcmJigGuideUrlV152); } catch { } };
                guideRow.Inlines.Add(h2);
                methodBGuideLinkV152 = guideRow;
            }
            sp.Children.Add(guideRow);

            if (jig)
            {
                sp.Children.Add(CompactBullet("Slide the right Joy-Con off the Switch."));
                sp.Children.Add(CompactBullet("Slide the RCM jig down the right rail until seated (bridges pins 1 & 10)."));
                sp.Children.Add(CompactBullet("Leave it in for Vol+ & Power, then remove once in RCM."));
            }
            else
            {
                sp.Children.Add(CompactBullet("Bend a small paperclip into a tight “U” shape as shown."));
                sp.Children.Add(CompactBullet("Slide off the right Joy-Con and gently touch only pins 1 & 10 at the bottom of the rail."));
                sp.Children.Add(CompactBullet("Hold steady for Vol+ & Power, then remove right away. Do not scrape pins."));
            }
            if (jig)
            {
                // v1.5.1: buy link + optional RCM Loader note at the bottom of the Method A instructions panel.
                var linkRow = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 3, 0, 0) };
                var buy = new Hyperlink(new Run("Buy an RCM jig (Amazon)"))
                {
                    NavigateUri = new Uri(RcmJigBuyUrlV151),
                    Foreground = new SolidColorBrush(Color.FromRgb(0x7B, 0xAA, 0xFF)),
                    ToolTip = RcmJigBuyUrlV151
                };
                buy.Click += (s, e) => { try { BrowserLinks.Open(RcmJigBuyUrlV151); } catch { } };
                linkRow.Inlines.Add(buy);
                linkRow.Inlines.Add(new Run("  ·  optional: an RCM Loader dongle can boot payloads later without a PC.") { Foreground = Muted });
                sp.Children.Add(linkRow);
                methodABuyLinkV151 = linkRow;
                methodAPanelV151 = card;
            }
            card.Child = sp;
            return card;
        }

        public const string RcmJigBuyUrlV151 = "https://www.amazon.com/s?k=nintendo+switch+rcm+jig";
        public const string RcmJigGuideUrlV152 = "https://www.youtube.com/watch?v=EYlAqWJyw0E";
        public const string RcmPaperclipGuideUrlV152 = "https://www.youtube.com/watch?v=4uJjEf2oBAM";
        AnimatedGifPlayerV151 jigGifV151, paperclipGifV151;
        TextBlock methodABuyLinkV151;
        TextBlock methodAGuideLinkV152, methodBGuideLinkV152;
        Border methodAPanelV151;
        public AnimatedGifPlayerV151 JigGifForTestV151 { get { return jigGifV151; } }
        public AnimatedGifPlayerV151 PaperclipGifForTestV151 { get { return paperclipGifV151; } }
        public TextBlock MethodABuyLinkForTestV151 { get { return methodABuyLinkV151; } }
        public TextBlock MethodAGuideLinkForTestV152 { get { return methodAGuideLinkV152; } }
        public TextBlock MethodBGuideLinkForTestV152 { get { return methodBGuideLinkV152; } }
        public Border MethodAPanelForTestV151 { get { return methodAPanelV151; } }

        FrameworkElement BuildStepInject()
        {
            var sp = StepPanel();
            sp.Children.Add(BodyText("Inject Hekate into your Switch in RCM. Hekate gives you a safe on-screen menu and lets you mount the Switch's microSD card over the same USB-C cable."));

            var box = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 2, 0, 8) };
            var bsp = new StackPanel();
            hekatePayloadText = new TextBlock { Text = "", Foreground = Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            bsp.Children.Add(hekatePayloadText);

            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            injectHekateBtn = MakeBtn("Inject Hekate", true);
            injectHekateBtn.Margin = new Thickness(0, 0, 8, 4);
            injectHekateBtn.Click += (s, e) => StartHekateInjection();
            downloadHekateBtn = MakeBtn("Download Latest Hekate", false);
            downloadHekateBtn.Margin = new Thickness(0, 0, 8, 4);
            downloadHekateBtn.Click += (s, e) => StartHekateDownloadOnly();
            browsePayloadBtn = MakeBtn("Browse .bin…", false);
            browsePayloadBtn.Margin = new Thickness(0, 0, 0, 4);
            browsePayloadBtn.ToolTip = "Pick any local .bin payload file instead of the downloaded Hekate payload.";
            browsePayloadBtn.Click += (s, e) => BrowseCustomPayload();
            row.Children.Add(injectHekateBtn);
            row.Children.Add(downloadHekateBtn);
            row.Children.Add(browsePayloadBtn);
            bsp.Children.Add(row);

            injectProgress = new ProgressBar { Height = 6, IsIndeterminate = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 6), Foreground = Accent, Background = Panel2, BorderThickness = new Thickness(0) };
            bsp.Children.Add(injectProgress);

            injectStatusText = new TextBlock { Text = "Ready. Click Inject Hekate once the pinned banner at the top is green.", Foreground = Muted, TextWrapping = TextWrapping.Wrap };
            bsp.Children.Add(injectStatusText);
            driverPanelStep3 = new DriverStatusPanel(() => PollDevices());
            driverPanelStep3.ShowInstalledBadgeV154 = true;   // v1.5.4: same green "already installed (libusbK)" badge as the Inject Payload dialog
            bsp.Children.Add(driverPanelStep3);
            box.Child = bsp;
            sp.Children.Add(box);

            sp.Children.Add(BodyText("If the Switch screen shows the Hekate menu (or a \"Missing nyx\" text menu on a blank SD card), injection succeeded — choose Next."));
            return sp;
        }

        FrameworkElement BuildStepSdCard()
        {
            var sp = StepPanel();
            sp.Children.Add(BodyText("Now expose the Switch's microSD card to this PC through Hekate — you do not need to take the card out of the Switch:"));
            var stepsCard = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 2, 0, 8) };
            var sc = new StackPanel();
            sc.Children.Add(Bullet("On the Switch in Hekate, choose " + HekateUsbToolsPath + "."));
            sc.Children.Add(Bullet("Wait a moment while Windows mounts the Switch's SD card as a removable drive."));
            sc.Children.Add(Bullet("When it appears below, click Open Starter Essentials… to copy Atmosphère, Hekate, sys-patch, ftpsrv, Ultrahand and SwitchUpdater.ovl onto the card."));
            stepsCard.Child = sc;
            sp.Children.Add(stepsCard);

            var card = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8) };
            var csp = new StackPanel();
            sdStatusText = new TextBlock { Text = "Waiting for the Switch SD card to appear on this PC…", FontWeight = FontWeights.SemiBold, Foreground = Amber, TextWrapping = TextWrapping.Wrap };
            sdDetailsText = new TextBlock { Text = "No mounted Switch SD card yet. On the Switch, open " + HekateUsbToolsPath + ".", Foreground = Muted, Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap };
            csp.Children.Add(sdStatusText);
            csp.Children.Add(sdDetailsText);

            var row = new DockPanel { LastChildFill = true };
            // v1.5.5: Safely Eject on the far right of the SD panel's action row (same helper as the main window's Eject SD).
            safeEjectBtnV155 = MakeBtn("\u23cf Safely Eject", false);
            safeEjectBtnV155.Margin = new Thickness(8, 0, 0, 0);
            safeEjectBtnV155.Visibility = Visibility.Collapsed;
            // v1.5.5: green with white text, matching the main window's Safely Eject SD Card button.
            safeEjectBtnV155.Background = new SolidColorBrush(Color.FromRgb(0x2E, 0xB8, 0x6B));
            safeEjectBtnV155.Foreground = Brushes.White;
            safeEjectBtnV155.FontWeight = FontWeights.SemiBold;
            safeEjectBtnV155.Template = MainWindow.MakeEjectTemplateSharedV155();
            safeEjectBtnV155.IsEnabled = false;
            safeEjectBtnV155.ToolTip = "Safely eject the Switch SD card (Windows safe removal) before unplugging it or closing USB Tools in Hekate.";
            safeEjectBtnV155.Click += (s, e) => StartStep4SafeEjectV155();
            DockPanel.SetDock(safeEjectBtnV155, Dock.Right);
            row.Children.Add(safeEjectBtnV155);
            var leftRowV155 = new StackPanel { Orientation = Orientation.Horizontal };
            launchStarterBtn = MakeBtn("Open Starter Essentials…", true);
            launchStarterBtn.Margin = new Thickness(0, 0, 8, 0);
            launchStarterBtn.IsEnabled = false;
            launchStarterBtn.Click += (s, e) => { Close(); if (OnLaunchStarterEssentials != null) OnLaunchStarterEssentials(); };
            var rescanBtn = MakeBtn("Check SD Card Now", false);
            rescanBtn.Margin = new Thickness(0, 0, 8, 0);
            rescanBtn.Click += (s, e) => InspectSd(PostHekateSd.FindSdRoot());
            finishBtn = MakeBtn("Finish", false);
            finishBtn.Click += (s, e) => Close();
            leftRowV155.Children.Add(launchStarterBtn);
            leftRowV155.Children.Add(rescanBtn);
            leftRowV155.Children.Add(finishBtn);
            row.Children.Add(leftRowV155);
            csp.Children.Add(row);
            // v1.5.11: explicit option to install the Switch Auto-Updater overlay during Step 4 setup (checked by default).
            overlayInstallCheckV1511 = new CheckBox
            {
                Content = "Install Switch Auto-Updater Overlay (SwitchUpdater.ovl)",
                IsChecked = OverlayInstallOptionV1511.Include,
                Foreground = Fg,
                Margin = new Thickness(0, 8, 0, 0),
                ToolTip = "When checked, Starter Essentials installs SwitchUpdater.ovl to sd:/switch/.overlays/ so you can check mod updates from Tesla / Ultrahand."
            };
            overlayInstallCheckV1511.Checked += (s2, e2) => OverlayInstallOptionV1511.Include = true;
            overlayInstallCheckV1511.Unchecked += (s2, e2) => OverlayInstallOptionV1511.Include = false;
            csp.Children.Add(overlayInstallCheckV1511);
            ejectStatusTextV155 = new TextBlock { Text = "", Foreground = Muted, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            csp.Children.Add(ejectStatusTextV155);
            card.Child = csp;
            sp.Children.Add(card);

            sp.Children.Add(BodyText("Note: on a brand-new blank SD card, Hekate may boot in its text-only menu — navigate with Volume +/- and Power to USB Tools → SD Card."));

            // v1.5.4: compact callout offering the Wi-Fi (FTP) guide next.
            var wifiCalloutV154 = new Border
            {
                Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 4), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x33, 0x42))
            };
            var wifiRowV154 = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            wifiRowV154.Children.Add(new TextBlock
            {
                Text = "Want to manage mods wirelessly over Wi-Fi next?", Foreground = Fg, FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
            });
            setupWifiBtnV154 = MakeBtn("Set Up Wi-Fi (How to Connect?)", true);   // v1.5.5: blue primary style with white text
            setupWifiBtnV154.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            setupWifiBtnV154.ToolTip = "Closes this wizard and opens How to Connect? on the Wi-Fi (FTP) tab.";
            setupWifiBtnV154.Click += (s, e) =>
            {
                WifiGuideClickedV154 = true;
                Close();
                if (OnOpenWifiConnectGuideV154 != null) { try { OnOpenWifiConnectGuideV154(); } catch { } }
            };
            wifiRowV154.Children.Add(setupWifiBtnV154);
            wifiCalloutV154.Child = wifiRowV154;
            sp.Children.Add(wifiCalloutV154);
            return sp;
        }

        StackPanel StepPanel()
        {
            var sp = new StackPanel { Visibility = Visibility.Collapsed };
            stepPanels.Add(sp);
            return sp;
        }

        static TextBlock BodyText(string text)
        {
            return new TextBlock { Text = text, Foreground = Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        }

        static TextBlock Bullet(string text)
        {
            return new TextBlock { Text = "•  " + text, Foreground = Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 4) };
        }

        static TextBlock CompactBullet(string text)
        {
            return new TextBlock { Text = "• " + text, Foreground = Fg, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 3) };
        }

        CheckBox MakeCheck(string label)
        {
            var cb = new CheckBox { Content = label, Foreground = Fg, Margin = new Thickness(0, 2, 0, 5) };
            cb.Checked += (s, e) => RefreshNav();
            cb.Unchecked += (s, e) => RefreshNav();
            return cb;
        }

        Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0),
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        void ShowStep(int index)
        {
            if (index < 0) index = 0;
            if (index >= stepPanels.Count) index = stepPanels.Count - 1;
            stepIndex = index;
            for (int i = 0; i < stepPanels.Count; i++)
                stepPanels[i].Visibility = i == stepIndex ? Visibility.Visible : Visibility.Collapsed;
            string[] titles = {
                "Step 1 of 4 — Confirm the Switch is completely powered off",
                "Step 2 of 4 — Enter RCM (Recovery Mode) & APX driver",
                "Step 3 of 4 — Inject Hekate payload",
                "Step 4 of 4 — Mount SD card via Hekate & install Starter Essentials"
            };
            stepHeading.Text = titles[stepIndex];
            if (wizardScroll != null) wizardScroll.ScrollToTop();
            if (stepIndex == 2) RefreshHekatePayloadText();
            if (stepIndex == 3) InspectSd(PostHekateSd.FindSdRoot());
            UpdatePinnedRcmBannerVisibilityV154();
            if (rcmIndicator != null) rcmIndicator.SetInjectStepAllowedV155(stepIndex == 1 || stepIndex == 2);   // v1.5.5
            RefreshNav();
        }

        // v1.5.4: the pinned RCM status banner is redundant on Step 4 (the payload is already sent and the Switch is in Hekate),
        // so it is collapsed there and shown again on Steps 1-3 (including when stepping Back from Step 4 to Step 3).
        void UpdatePinnedRcmBannerVisibilityV154()
        {
            if (rcmIndicator == null) return;
            rcmIndicator.Visibility = stepIndex == 3 ? Visibility.Collapsed : Visibility.Visible;
        }
        public Visibility PinnedRcmBannerVisibilityForTestV154 { get { return rcmIndicator != null ? rcmIndicator.Visibility : Visibility.Collapsed; } }

        void RefreshNav()
        {
            backBtn.IsEnabled = stepIndex > 0 && !injectBusy;
            nextBtn.Visibility = stepIndex < stepPanels.Count - 1 ? Visibility.Visible : Visibility.Collapsed;
            if (stepIndex == 0)
                nextBtn.IsEnabled = (offCheck.IsChecked == true) && (pluggedCheck.IsChecked == true) && (unpatchedCheckV151 == null || unpatchedCheckV151.IsChecked == true || (skipSerialCheckV151 != null && skipSerialCheckV151.IsChecked == true));
            else if (stepIndex == 1)
                nextBtn.IsEnabled = rcmSeen;
            else if (stepIndex == 2)
                nextBtn.IsEnabled = hekateInjected && !injectBusy;
            else
                nextBtn.IsEnabled = false;
            UpdateDoneButtonV154();
            UpdateStep4SafeEjectV155();
        }

        void PollDevices()
        {
            RcmDeviceInfo dev = RcmDetector.Detect();
            if (dev != null) rcmSeen = true;
            if (rcmIndicator != null) rcmIndicator.SetDetected(dev);
            UpdateDriverPanels(dev);
            RefreshInstalledBadgesV154(dev);
            if (stepIndex == 3)
            {
                string sdRoot = PostHekateSd.FindSdRoot();
                if (!string.Equals(sdRoot, lastSd.Root, StringComparison.OrdinalIgnoreCase) || (!lastSd.Found && sdRoot.Length > 0))
                    InspectSd(sdRoot);
            }
            RefreshNav();
        }

        void InspectSd(string root)
        {
            lastSd = PostHekateSd.Inspect(root);
            if (sdStatusText == null) return;
            if (lastSd.Found)
            {
                sdStatusText.Text = "Switch SD card detected at " + lastSd.Root;
                sdStatusText.Foreground = Green;
                sdDetailsText.Text = lastSd.Message;
                launchStarterBtn.IsEnabled = true;
            }
            else
            {
                sdStatusText.Text = "Waiting for the Switch SD card to appear on this PC…";
                sdStatusText.Foreground = Amber;
                sdDetailsText.Text = "No mounted Switch SD card yet. On the Switch, open " + HekateUsbToolsPath + ".";
                launchStarterBtn.IsEnabled = false;
            }
            UpdateDoneButtonV154();
            UpdateStep4SafeEjectV155();
        }

        public void InspectSdForTest(string root) { InspectSd(root); }

        // ---- v1.5.5: Step 4 "Safely Eject" ----
        Button safeEjectBtnV155;
        TextBlock ejectStatusTextV155;
        bool step4EjectBusyV155;
        public Button SafeEjectButtonForTestV155 { get { return safeEjectBtnV155; } }
        public string EjectStatusTextForTestV155 { get { return ejectStatusTextV155 != null ? ejectStatusTextV155.Text : ""; } }
        public SafeEjectResultV154 LastStep4EjectResultForTestV155 { get; private set; }

        void UpdateStep4SafeEjectV155()
        {
            if (safeEjectBtnV155 == null) return;
            bool found = lastSd != null && lastSd.Found && stepIndex == 3;
            safeEjectBtnV155.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
            bool busy4 = step4EjectBusyV155 || injectBusy;
            safeEjectBtnV155.IsEnabled = found && !busy4;
            // v1.5.6: gray out while busy and show a visible amber "do not unplug" warning on the panel.
            bool warn = found && busy4;
            // v1.5.6: red warning while busy (SD detected), green when idle, gray otherwise.
            safeEjectBtnV155.Background = (found && !busy4) ? Step4EjectGreenV156 : (warn ? Step4EjectRedV156 : Step4EjectGrayBgV156);
            safeEjectBtnV155.Foreground = ((found && !busy4) || warn) ? Brushes.White : Step4EjectGrayFgV156;
            if (warn)
            {
                if (!step4BusyWarnV156) { step4BusyWarnV156 = true; step4PrevStatusV156 = ejectStatusTextV155 != null ? ejectStatusTextV155.Text : ""; step4PrevBrushV156 = ejectStatusTextV155 != null ? ejectStatusTextV155.Foreground : null; step4NormalTipV156 = safeEjectBtnV155.ToolTip; }
                safeEjectBtnV155.Content = MainWindow.EjectBusyWarningV156;
                safeEjectBtnV155.ToolTip = MainWindow.EjectBusyTipV156;
                ShowStep4EjectStatusV155("\u26a0 Busy \u2014 do not unplug Switch or SD card. " + MainWindow.EjectBusyTipV156, Step4EjectWarnFgV156);
            }
            else if (step4BusyWarnV156)
            {
                step4BusyWarnV156 = false;
                safeEjectBtnV155.Content = "\u23cf Safely Eject";
                safeEjectBtnV155.ToolTip = step4NormalTipV156;
                if (ejectStatusTextV155 != null && (ejectStatusTextV155.Text ?? "").StartsWith("\u26a0 Busy", StringComparison.Ordinal))
                    ShowStep4EjectStatusV155(step4PrevStatusV156, step4PrevBrushV156 ?? Muted);
            }
        }

        bool step4BusyWarnV156;
        string step4PrevStatusV156 = "";
        Brush step4PrevBrushV156;
        object step4NormalTipV156;
        static readonly Brush Step4EjectGreenV156 = new SolidColorBrush(Color.FromRgb(0x2E, 0xB8, 0x6B));
        static readonly Brush Step4EjectGrayBgV156 = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38));
        static readonly Brush Step4EjectGrayFgV156 = new SolidColorBrush(Color.FromRgb(0x7A, 0x80, 0x8C));
        static readonly Brush Step4EjectRedV156 = new SolidColorBrush(Color.FromRgb(0xC9, 0x3B, 0x3B));
        static readonly Brush Step4EjectWarnFgV156 = new SolidColorBrush(Color.FromRgb(0xF5, 0xB8, 0x3D));
        public bool Step4BusyWarningShownForTestV156 { get { return step4BusyWarnV156 && ejectStatusTextV155 != null && ejectStatusTextV155.IsVisible && (ejectStatusTextV155.Text ?? "").IndexOf("do not unplug", StringComparison.Ordinal) >= 0; } }
        public void SetInjectBusyForTestV156(bool b) { injectBusy = b; UpdateStep4SafeEjectV155(); }

        void ShowStep4EjectStatusV155(string text, Brush color)
        {
            if (ejectStatusTextV155 == null) return;
            ejectStatusTextV155.Text = text ?? "";
            ejectStatusTextV155.Foreground = color;
            ejectStatusTextV155.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        internal void StartStep4SafeEjectV155()
        {
            if (step4EjectBusyV155 || injectBusy) return;
            if (lastSd == null || !lastSd.Found) return;
            string root = lastSd.Root;
            step4EjectBusyV155 = true;
            UpdateStep4SafeEjectV155();
            ShowStep4EjectStatusV155("Safely ejecting " + root + "\u2026", Amber);
            Task.Factory.StartNew(() =>
            {
                SafeEjectResultV154 res;
                try { res = SafeEjectSdV154.Eject(root); }
                catch (Exception ex) { res = new SafeEjectResultV154 { Ok = false, Root = root, Message = "Could not safely eject " + root + " \u2014 " + ex.Message }; }
                Dispatcher.BeginInvoke(new Action(() => FinishStep4SafeEjectV155(res)));
            });
        }

        public SafeEjectResultV154 Step4SafeEjectSyncForTestV155()
        {
            string root = lastSd != null ? lastSd.Root : "";
            SafeEjectResultV154 res;
            try { res = SafeEjectSdV154.Eject(root); } catch (Exception ex) { res = new SafeEjectResultV154 { Ok = false, Root = root, Message = ex.Message }; }
            FinishStep4SafeEjectV155(res);
            return res;
        }

        void FinishStep4SafeEjectV155(SafeEjectResultV154 res)
        {
            step4EjectBusyV155 = false;
            LastStep4EjectResultForTestV155 = res;
            if (res != null && res.Ok)
            {
                var mw = Owner as MainWindow;
                if (mw != null) { try { mw.MarkSdEjectedSafelyV155(res.Root); } catch { } }
                InspectSd(PostHekateSd.FindSdRoot());
                ShowStep4EjectStatusV155("\u2713 " + SafeEjectSdV154.SuccessMessage(res.Root), Green);
            }
            else
            {
                string msg = res != null && !string.IsNullOrEmpty(res.Message) ? res.Message : SafeEjectSdV154.FailMessage(lastSd != null ? lastSd.Root : "");
                ShowStep4EjectStatusV155(msg, Amber);
            }
            UpdateStep4SafeEjectV155();
            RefreshNav();
        }

        void SetCustomPayload(string path)
        {
            customPayloadPath = string.IsNullOrEmpty(path) ? "" : path;
            RefreshHekatePayloadText();
        }

        void BrowseCustomPayload()
        {
            string picked = StartUnmoddedFilePicker.PickPayloadBin(this);
            if (!string.IsNullOrEmpty(picked)) SetCustomPayload(picked);
        }

        void UpdateDriverPanels(RcmDeviceInfo dev)
        {
            if (driverPanelStep2 != null) driverPanelStep2.Update(dev);
            if (driverPanelStep3 != null) driverPanelStep3.Update(dev);
            SyncBannerInstallState();
        }

        // v1.5.1: the pinned banner's Install APX Driver runs the same one-click libwdi installer as the step panels.
        bool bannerInstallRunning;
        public ApxDriverInstallResult LastBannerInstallResultForTest { get; private set; }
        public void ClickBannerInstallForTest() { StartBannerDriverInstall(); }

        void SyncBannerInstallState()
        {
            if (rcmIndicator == null) return;
            bool busy = bannerInstallRunning
                || (driverPanelStep2 != null && driverPanelStep2.InstallBusyForTest)
                || (driverPanelStep3 != null && driverPanelStep3.InstallBusyForTest);
            if (rcmIndicator.BannerInstallBusyForTest != busy) rcmIndicator.SetInstallBusy(busy);
        }

        void StartBannerDriverInstall()
        {
            if (bannerInstallRunning) return;
            if (driverPanelStep2 != null && driverPanelStep2.InstallBusyForTest) return;
            if (driverPanelStep3 != null && driverPanelStep3.InstallBusyForTest) return;
            bannerInstallRunning = true;
            SyncBannerInstallState();
            if (driverPanelStep2 != null) driverPanelStep2.ShowExternalInstallProgress("Starting one-click libusbK APX driver install…");
            Task.Factory.StartNew(() =>
            {
                ApxDriverInstallResult res;
                try
                {
                    res = ApxDriverInstaller.InstallLibusbK(msg =>
                    {
                        Dispatcher.BeginInvoke(new Action(() => { if (driverPanelStep2 != null) driverPanelStep2.ShowExternalInstallProgress(msg); }));
                    });
                }
                catch (Exception ex) { res = new ApxDriverInstallResult { Ok = false, ExitCode = -1, Message = "Driver install failed: " + ex.Message }; }
                var r = res ?? new ApxDriverInstallResult { Ok = false, Message = "Driver install failed." };
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    bannerInstallRunning = false;
                    LastBannerInstallResultForTest = r;
                    if (driverPanelStep2 != null) driverPanelStep2.ShowExternalInstallResult(r);
                    PollDevices();   // live update: banner turns green when libusbK is now bound
                    SyncBannerInstallState();
                }));
            });
        }

        // v1.5.4: refresh the green "already installed (libusbK)" badge beside every Install APX Driver in the wizard
        // (pinned banner + Step 2 + Step 3 driver panels) on open, on live RCM refresh, and after an install finishes.
        public void PollDevicesForTestV154() { PollDevices(); }

        void RefreshInstalledBadgesV154(RcmDeviceInfo dev)
        {
            if (driverPanelStep2 != null) driverPanelStep2.RefreshInstalledBadgeV154(dev);
            if (driverPanelStep3 != null) driverPanelStep3.RefreshInstalledBadgeV154(dev);
        }

        void RefreshHekatePayloadText()
        {
            if (hekatePayloadText == null) return;
            if (!string.IsNullOrEmpty(customPayloadPath))
            {
                hekatePayloadText.Text = File.Exists(customPayloadPath)
                    ? "Selected custom payload: " + Path.GetFileName(customPayloadPath) + "  (" + customPayloadPath + ")"
                    : "Selected custom payload not found: " + customPayloadPath;
                return;
            }
            string p = InjectPayloadCatalog.FindHekate() ?? "";   // v1.6.9: FindHekate returns null when no Hekate payload is downloaded yet (crashed the Start Unmodded wizard on Loaded)
            hekatePayloadText.Text = p.Length > 0
                ? "Payload ready: " + Path.GetFileName(p) + "  (" + p + ")"
                : "No Hekate payload downloaded yet. Clicking Inject Hekate will download the latest official Hekate automatically, or pick a local .bin with Browse .bin….";
        }

        void StartHekateDownloadOnly()
        {
            if (injectBusy) return;
            injectBusy = true;
            SetBannerInjectBusyV155(true);
            injectProgress.Visibility = Visibility.Visible;
            injectHekateBtn.IsEnabled = false;
            downloadHekateBtn.IsEnabled = false;
            injectStatusText.Text = "Downloading the latest official Hekate payload…";
            injectStatusText.Foreground = Muted;
            RefreshNav();
            Task.Factory.StartNew(() =>
            {
                Payloads.Result res = null; string err = null;
                try { res = Payloads.Fetch(null); } catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    injectBusy = false;
                    SetBannerInjectBusyV155(false);
                    injectProgress.Visibility = Visibility.Collapsed;
                    injectHekateBtn.IsEnabled = true;
                    downloadHekateBtn.IsEnabled = true;
                    customPayloadPath = "";
                    RefreshHekatePayloadText();
                    if (err != null) { injectStatusText.Text = "Download failed: " + err; injectStatusText.Foreground = Amber; }
                    else if (res != null && res.Problems.Count > 0) { injectStatusText.Text = string.Join(" ", res.Problems.ToArray()); injectStatusText.Foreground = Amber; }
                    else { injectStatusText.Text = "Downloaded the latest official payloads. Ready to inject."; injectStatusText.Foreground = Green; }
                    RefreshNav();
                }));
            });
        }

        void SetBannerInjectBusyV155(bool busy)
        {
            if (rcmIndicator != null) rcmIndicator.SetInjectBusyV155(busy);
        }

        void StartHekateInjection()
        {
            if (injectBusy) return;
            // v1.5.5: the pinned banner's big Inject Hekate is only usable on Step 2 / Step 3 with RCM + libusbK ready.
            if (stepIndex != 1 && stepIndex != 2) return;
            injectBusy = true;
            SetBannerInjectBusyV155(true);
            injectProgress.Visibility = Visibility.Visible;
            injectHekateBtn.IsEnabled = false;
            downloadHekateBtn.IsEnabled = false;
            injectStatusText.Text = "Preparing Hekate payload…";
            injectStatusText.Foreground = Muted;
            RefreshNav();
            Task.Factory.StartNew(() =>
            {
                string payload;
                if (!string.IsNullOrEmpty(customPayloadPath)) payload = customPayloadPath;
                else
                {
                    // v1.5.8: check GitHub for the latest Hekate first (short timeout, falls back to the cached .bin offline).
                    Dispatcher.BeginInvoke(new Action(() => { injectStatusText.Text = "Checking for updates…"; if (rcmIndicator != null) rcmIndicator.SetBannerDetailV155("Checking for updates…"); }));
                    payload = HekateFreshnessV158.EnsureLatestOrCached(null);
                }
                InjectResult res;
                if (payload.Length == 0)
                    res = new InjectResult { Ok = false, Message = "Could not download a Hekate .bin payload. Check your internet connection or use Browse .bin…." };
                else
                    res = PayloadInjector.Inject(payload, msg => Dispatcher.BeginInvoke(new Action(() => { injectStatusText.Text = msg; if (rcmIndicator != null) rcmIndicator.SetBannerDetailV155(msg); })));
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    injectBusy = false;
                    SetBannerInjectBusyV155(false);
                    injectProgress.Visibility = Visibility.Collapsed;
                    injectHekateBtn.IsEnabled = true;
                    downloadHekateBtn.IsEnabled = true;
                    RefreshHekatePayloadText();
                    if (res.Ok)
                    {
                        try { LastPayloadV158.RecordSuccess(string.IsNullOrEmpty(customPayloadPath) ? "hekate" : "custom", payload); } catch { }   // v1.5.8
                        hekateInjected = true;
                        injectStatusText.Text = res.Message + " Check the Switch screen for Hekate.";
                        injectStatusText.Foreground = Green;
                        if (rcmIndicator != null) rcmIndicator.SetBannerDetailV155("Hekate injected. Check the Switch screen for the Hekate menu.");
                        // v1.5.5: a successful injection from Step 2 or Step 3 goes straight to Step 4.
                        if (stepIndex == 1 || stepIndex == 2) ShowStep(3);
                    }
                    else
                    {
                        injectStatusText.Text = res.Message;
                        injectStatusText.Foreground = Amber;
                        if (rcmIndicator != null) rcmIndicator.SetBannerDetailV155("Injection failed: " + res.Message);
                    }
                    RefreshNav();
                }));
            });
        }

        public InjectResult InjectHekateSyncForTest(string payloadPath)
        {
            if (string.IsNullOrEmpty(customPayloadPath) && LastPayloadV158.IsHekatePath(payloadPath)) { string fresh = HekateFreshnessV158.EnsureLatestOrCached(null); if (fresh.Length > 0) payloadPath = fresh; }
            var res = PayloadInjector.Inject(payloadPath, null);   // v1.5.12: Start from Unmodded keeps unpatched Hekate (normal menu)
            LastInjectResultForTest = res;
            if (res.Ok) { hekateInjected = true; try { LastPayloadV158.RecordSuccess(string.IsNullOrEmpty(customPayloadPath) ? "hekate" : "custom", payloadPath); } catch { } }
            injectStatusText.Text = res.Message;
            RefreshNav();
            return res;
        }
    }

    // Standalone "Inject Payload" dialog (replaces "Payloads / TegraRcmGUI" on the toolbar).
    public class InjectPayloadDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));

        readonly RcmIndicator indicator;
        readonly DriverStatusPanel driverPanel;
        readonly ListBox payloadList;
        readonly TextBlock statusText;
        readonly ProgressBar progress;
        readonly Button injectBtn, downloadBtn, browseBtn, openFolderBtn;
        readonly DispatcherTimer pollTimer;
        readonly List<PayloadChoice> payloadChoices = new List<PayloadChoice>();
        readonly List<string> customPaths = new List<string>();
        bool busy;

        public RcmIndicator IndicatorForTest { get { return indicator; } }
        public RcmIndicator RcmIndicatorForTest { get { return indicator; } }
        public Button InjectButtonForTest { get { return injectBtn; } }
        public Button DownloadButtonForTest { get { return downloadBtn; } }
        public TextBlock StatusForTest { get { return statusText; } }
        public Button BrowseButtonForTest { get { return browseBtn; } }
        public InjectResult LastInjectResultForTest { get; private set; }
        public DriverStatusPanel DriverPanelForTest { get { return driverPanel; } }
        public ListBox PayloadListForTest { get { return payloadList; } }
        public string StatusTextForTest { get { return statusText.Text; } }
        public int PayloadCountForTest { get { return payloadChoices.Count; } }
        public void AddCustomPayloadForTest(string path) { AddCustomPayload(path); }

        public InjectPayloadDialog(Window owner)
        {
            Title = "Inject Payload";
            Width = 600; Height = 490; MinWidth = 520; MinHeight = 420;
            if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;

            var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };

            var top = new StackPanel();
            top.Children.Add(new TextBlock { Text = "Inject Payload", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Fg });
            top.Children.Add(new TextBlock { Text = "Download the latest official Hekate / Atmosphère payloads, or pick any .bin from your PC, and inject it into a Switch in RCM.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 8) });
            indicator = new RcmIndicator();
            top.Children.Add(indicator);
            driverPanel = new DriverStatusPanel(() => Poll());
            driverPanel.ShowInstalledBadgeV154 = true;   // v1.5.4: green "already installed (libusbK)" badge next to Install APX Driver
            top.Children.Add(driverPanel);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            progress = new ProgressBar { Height = 6, IsIndeterminate = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6), Foreground = Accent, Background = Panel2, BorderThickness = new Thickness(0) };
            bottom.Children.Add(progress);
            statusText = new TextBlock { Text = "Select a payload and click Inject Selected Payload.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            bottom.Children.Add(statusText);

            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            downloadBtn = MakeBtn("Download Latest Payloads", false);
            downloadBtn.Click += (s, e) => StartDownload();
            browseBtn = MakeBtn("Browse .bin…", false);
            browseBtn.ToolTip = "Pick any local .bin payload file on your PC.";
            browseBtn.Click += (s, e) => { string p = StartUnmoddedFilePicker.PickPayloadBin(this); if (!string.IsNullOrEmpty(p)) AddCustomPayload(p); };
            openFolderBtn = MakeBtn("Open Folder", false);
            openFolderBtn.Click += (s, e) => { try { Directory.CreateDirectory(Payloads.Folder); System.Diagnostics.Process.Start("explorer.exe", "\"" + Payloads.Folder + "\""); } catch { } };
            injectBtn = MakeBtn("Inject Selected Payload", true);
            injectBtn.Click += (s, e) => StartInject();
            var closeBtn = MakeBtn("Close", false);
            closeBtn.IsCancel = true;
            closeBtn.Click += (s, e) => Close();
            row.Children.Add(downloadBtn);
            row.Children.Add(browseBtn);
            row.Children.Add(openFolderBtn);
            row.Children.Add(injectBtn);
            row.Children.Add(closeBtn);
            bottom.Children.Add(row);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            payloadList = new ListBox
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27)),
                Foreground = Fg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x33, 0x42)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 4, 0, 0)
            };
            payloadList.SelectionChanged += (s, e) => RefreshInjectEnabled();
            root.Children.Add(payloadList);
            Content = root;

            RefreshPayloadList();

            pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            pollTimer.Tick += (s, e) => Poll();
            Loaded += (s, e) => { Poll(); pollTimer.Start(); };
            Closed += (s, e) => { try { pollTimer.Stop(); } catch { } };
        }

        public void PollForTestV154() { Poll(); }

        void Poll()
        {
            var dev = RcmDetector.Detect();
            indicator.SetDetected(dev);
            driverPanel.Update(dev);
            driverPanel.RefreshInstalledBadgeV154(dev);
            RefreshInjectEnabled();
        }

        Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(6, 0, 0, 4),
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        public void RefreshPayloadList()
        {
            payloadChoices.Clear();
            payloadList.Items.Clear();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in InjectPayloadCatalog.ListDownloaded())
            {
                if (seen.Add(c.Path)) { payloadChoices.Add(c); payloadList.Items.Add(c); }
            }
            foreach (var p in customPaths)
            {
                if (File.Exists(p) && seen.Add(p))
                {
                    var c = InjectPayloadCatalog.Custom(p);
                    payloadChoices.Add(c);
                    payloadList.Items.Add(c);
                }
            }
            if (payloadChoices.Count > 0 && payloadList.SelectedIndex < 0) payloadList.SelectedIndex = 0;
            RefreshInjectEnabled();
        }

        public void AddCustomPayloadForTestV1514(string path) { AddCustomPayload(path); }   // v1.5.14 self-test hook (same as Browse .bin…)
        void AddCustomPayload(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            if (!customPaths.Any(x => string.Equals(x, path, StringComparison.OrdinalIgnoreCase)))
                customPaths.Add(path);
            RefreshPayloadList();
            for (int i = 0; i < payloadChoices.Count; i++)
                if (string.Equals(payloadChoices[i].Path, path, StringComparison.OrdinalIgnoreCase))
                { payloadList.SelectedIndex = i; break; }
            statusText.Text = "Selected custom payload: " + Path.GetFileName(path);
            statusText.Foreground = Fg;
            RefreshInjectEnabled();
        }

        void RefreshInjectEnabled()
        {
            bool hasSelection = payloadList.SelectedIndex >= 0 && payloadList.SelectedIndex < payloadChoices.Count;
            bool ok = !busy && hasSelection && indicator.IsDetected;
            injectBtn.IsEnabled = ok;
            injectBtn.ToolTip = ok ? "Inject the selected .bin payload into the Switch in RCM." : "Connect a Switch in RCM and select a .bin payload first.";
        }

        public bool InjectEnabledForTest()
        {
            RefreshInjectEnabled();
            return injectBtn.IsEnabled;
        }

        void StartDownload()
        {
            if (busy) return;
            busy = true;
            progress.Visibility = Visibility.Visible;
            downloadBtn.IsEnabled = false;
            RefreshInjectEnabled();
            statusText.Text = "Downloading latest official Hekate and Atmosphère payloads…";
            statusText.Foreground = Muted;
            Task.Factory.StartNew(() =>
            {
                Payloads.Result res = null; string err = null;
                try { res = Payloads.Fetch(null); } catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    progress.Visibility = Visibility.Collapsed;
                    downloadBtn.IsEnabled = true;
                    RefreshPayloadList();
                    if (err != null) { statusText.Text = "Download failed: " + err; statusText.Foreground = Amber; }
                    else if (res != null && res.Problems.Count > 0) { statusText.Text = string.Join(" ", res.Problems.ToArray()); statusText.Foreground = Amber; }
                    else { statusText.Text = "Downloaded " + (res != null ? res.Saved.Count : 0) + " payload(s) into " + Payloads.Folder + "."; statusText.Foreground = Green; }
                }));
            });
        }

        void StartInject()
        {
            if (busy || payloadList.SelectedIndex < 0 || payloadList.SelectedIndex >= payloadChoices.Count) return;
            string path = payloadChoices[payloadList.SelectedIndex].Path;
            bool isHekateChoiceV158 = payloadChoices[payloadList.SelectedIndex].Kind == "hekate";
            busy = true;
            progress.Visibility = Visibility.Visible;
            downloadBtn.IsEnabled = false;
            RefreshInjectEnabled();
            statusText.Text = isHekateChoiceV158 ? "Checking for updates…" : "Injecting " + Path.GetFileName(path) + "…";
            statusText.Foreground = Muted;
            Task.Factory.StartNew(() =>
            {
                if (isHekateChoiceV158) { string fresh = HekateFreshnessV158.EnsureLatestOrCached(null); if (fresh.Length > 0) path = fresh; }   // v1.5.8
                var res = PayloadInjector.Inject(path, msg => Dispatcher.BeginInvoke(new Action(() => { statusText.Text = msg; })));
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    progress.Visibility = Visibility.Collapsed;
                    downloadBtn.IsEnabled = true;
                    statusText.Text = res.Message;
                    statusText.Foreground = res.Ok ? Green : Amber;
                    if (res.Ok) { try { LastPayloadV158.RecordSuccess(null, path); } catch { } }   // v1.5.8: remember last injected payload
                    RefreshInjectEnabled();
                }));
            });
        }

        public InjectResult InjectSelectedSyncForTest()
        {
            if (payloadList.SelectedIndex < 0 || payloadList.SelectedIndex >= payloadChoices.Count)
                return new InjectResult { Ok = false, Message = "No payload selected." };
            string selPathV158 = payloadChoices[payloadList.SelectedIndex].Path;
            if (payloadChoices[payloadList.SelectedIndex].Kind == "hekate") { string fresh = HekateFreshnessV158.EnsureLatestOrCached(null); if (fresh.Length > 0) selPathV158 = fresh; }
            var res = PayloadInjector.Inject(selPathV158, null);
            if (res.Ok) { try { LastPayloadV158.RecordSuccess(null, selPathV158); } catch { } }
            LastInjectResultForTest = res;
            statusText.Text = res.Message;
            return res;
        }
    }

    public static class StartUnmoddedFilePicker
    {
        public static Func<string> PickPayloadHookForTest = null;
        public static Func<string> PickHookForTest { get { return PickPayloadHookForTest; } set { PickPayloadHookForTest = value; } }

        public static string PickPayloadBin(Window owner)
        {
            if (PickPayloadHookForTest != null) return PickPayloadHookForTest() ?? "";
            try
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Choose a Nintendo Switch RCM payload (.bin)",
                    Filter = "Switch payloads (*.bin)|*.bin|All files (*.*)|*.*",
                    CheckFileExists = true
                };
                if (Directory.Exists(Payloads.Folder)) dlg.InitialDirectory = Payloads.Folder;
                return dlg.ShowDialog(owner) == true ? (dlg.FileName ?? "") : "";
            }
            catch { return ""; }
        }
    }

    // Compact Driver status + one-click Install APX Driver button (libwdi) + secondary Zadig manual fallback.
    public class DriverStatusPanel : Border
    {
        readonly TextBlock stateText;
        readonly Button installDriverBtn;
        readonly TextBlock zadigLink;
        readonly Action onAfterInstall;
        bool installBusy;
        // v1.5.4: Inject Payload dialog only — compact green badge next to Install APX Driver.
        TextBlock installedBadgeV154;
        RcmDeviceInfo lastDevV154;
        public bool ShowInstalledBadgeV154 { get; set; }
        public TextBlock InstalledBadgeForTestV154 { get { return installedBadgeV154; } }
        public bool InstalledBadgeVisibleForTestV154 { get { return installedBadgeV154 != null && installedBadgeV154.Visibility == Visibility.Visible; } }
        public string InstalledBadgeTextForTestV154 { get { return installedBadgeV154 != null ? installedBadgeV154.Text : ""; } }
        public const string InstalledBadgeTextV154 = "✓ Already installed (libusbK)";

        public DriverStatusPanel() : this(null) { }

        public DriverStatusPanel(Action onAfterInstall)
        {
            this.onAfterInstall = onAfterInstall;
            Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x33, 0x42));
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(7);
            Padding = new Thickness(10, 7, 10, 7);
            Margin = new Thickness(0, 2, 0, 4);

            var sp = new StackPanel();
            stateText = new TextBlock
            {
                Text = "Windows needs the libusbK driver (TegraRcmGUI-compatible) for Nintendo APX once per PC (no Zadig required).",
                Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2)),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap
            };
            sp.Children.Add(stateText);

            var row = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            installDriverBtn = new Button
            {
                Content = "Install APX Driver",
                Padding = new Thickness(11, 4, 11, 4),
                Margin = new Thickness(0, 0, 10, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE)),
                Background = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF)),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                ToolTip = "One-click libusbK driver installer (TegraRcmGUI-compatible) for Nintendo Switch APX (VID 0955, PID 7321) using official libwdi — requires one Windows admin prompt."
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(5)));
            installDriverBtn.Resources.Add(typeof(Border), st);
            installDriverBtn.Click += (s, e) => StartDriverInstall();
            row.Children.Add(installDriverBtn);
            installedBadgeV154 = new TextBlock
            {
                Text = InstalledBadgeTextV154,
                Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C)),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                Visibility = Visibility.Collapsed,
                ToolTip = "The libusbK APX driver (TegraRcmGUI-compatible) is installed on this PC. Install APX Driver stays available to reinstall or repair it."
            };
            row.Children.Add(installedBadgeV154);

            zadigLink = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            var hl = new Hyperlink(new Run("Open Zadig (manual fallback)"))
            {
                NavigateUri = new Uri(RcmDriverStates.ZadigUrl),
                Foreground = new SolidColorBrush(Color.FromRgb(0x7B, 0xAA, 0xFF))
            };
            hl.Click += (s, e) => { try { BrowserLinks.Open(RcmDriverStates.ZadigUrl); } catch { } };
            zadigLink.Inlines.Add(hl);
            row.Children.Add(zadigLink);

            sp.Children.Add(row);
            Child = sp;
            Update(null);
        }

        public string StateTextForTest { get { return stateText.Text; } }
        public bool LinkVisibleForTest { get { return zadigLink.Visibility == Visibility.Visible; } }
        public Button InstallDriverButtonForTest { get { return installDriverBtn; } }
        public bool InstallBusyForTest { get { return installBusy; } }
        public ApxDriverInstallResult LastInstallResultForTest { get; private set; }
        public RcmDriverKind KindForTest { get; private set; }

        public void StartDriverInstall()
        {
            if (installBusy) return;
            installBusy = true;
            installDriverBtn.IsEnabled = false;
            installDriverBtn.Content = "Installing APX Driver…";
            stateText.Text = "Starting one-click libusbK APX driver install…";
            stateText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
            Task.Factory.StartNew(() =>
            {
                var res = ApxDriverInstaller.InstallLibusbK(msg =>
                {
                    Dispatcher.BeginInvoke(new Action(() => { stateText.Text = msg; }));
                });
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    installBusy = false;
                    LastInstallResultForTest = res;
                    installDriverBtn.IsEnabled = true;
                    installDriverBtn.Content = "Install APX Driver";
                    stateText.Text = res.Message;
                    stateText.Foreground = res.Ok
                        ? new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C))
                        : new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                    if (onAfterInstall != null) onAfterInstall();
                    RefreshInstalledBadgeV154(lastDevV154);
                }));
            });
        }

        // v1.5.1: mirror progress / result of an install started from the pinned banner button.
        public void ShowExternalInstallProgress(string msg)
        {
            if (installBusy) return;
            stateText.Text = msg ?? "";
            stateText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
        }

        public void ShowExternalInstallResult(ApxDriverInstallResult res)
        {
            if (installBusy || res == null) return;
            stateText.Text = res.Message;
            stateText.Foreground = res.Ok
                ? new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C))
                : new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
        }

        // v1.5.4: show the green badge when libusbK is bound to the detected APX device, or (Switch not plugged in)
        // when a previously seen APX instance on this PC uses the libusbK service and libusbK.dll is present.
        public void RefreshInstalledBadgeV154(RcmDeviceInfo dev)
        {
            lastDevV154 = dev;
            if (installedBadgeV154 == null) return;
            if (!ShowInstalledBadgeV154) { installedBadgeV154.Visibility = Visibility.Collapsed; return; }
            bool installed = ApxLibusbKInstalledV154.IsInstalled(dev);
            installedBadgeV154.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
            if (installed && !installBusy)
            {
                // Keep Install APX Driver available for reinstall / repair even though libusbK is already installed.
                installDriverBtn.Visibility = Visibility.Visible;
            }
        }

        public void Update(RcmDeviceInfo dev)
        {
            lastDevV154 = dev;
            RcmDriverKind k = dev == null ? RcmDriverKind.Disconnected : dev.Driver;
            KindForTest = k;
            if (installBusy) return;
            if (k == RcmDriverKind.Disconnected)
            {
                stateText.Text = "First time on this PC? Click Install APX Driver (one-click libusbK, no Zadig needed) once the Switch is in RCM.";
                stateText.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
                installDriverBtn.Visibility = Visibility.Visible;
                zadigLink.Visibility = Visibility.Collapsed;
                return;
            }
            stateText.Text = RcmDriverStates.Describe(k);
            if (RcmDriverStates.IsReady(k))
            {
                stateText.Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
                installDriverBtn.Visibility = Visibility.Collapsed;
                zadigLink.Visibility = Visibility.Collapsed;
            }
            else
            {
                stateText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                installDriverBtn.Visibility = Visibility.Visible;
                zadigLink.Visibility = Visibility.Visible;
            }
        }
    }

    // v1.5.1: small looping animated-GIF player for the Step 2 RCM jig / paperclip demonstrations.
    // Decodes every frame with the same fully composited GIF decoder the Discord avatar badge uses
    // (frame offsets, transparency and disposal methods), then advances frames on a DispatcherTimer using each
    // frame's own delay. Starts automatically when the image is loaded and stops when it is unloaded.
    public class AnimatedGifPlayerV151
    {
        readonly Image image = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly string resource;
        BitmapSource[] frames;
        int[] delays;
        int index;
        DispatcherTimer timer;

        public AnimatedGifPlayerV151(string resourceName)
        {
            resource = resourceName;
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            frames = StartUnmoddedAssets.DecodeEmbeddedGifV151(resource, out delays);
            if (frames != null && frames.Length > 0) image.Source = frames[0];
            image.Loaded += (s, e) => Start();
            image.Unloaded += (s, e) => Stop();
        }

        public Image Image { get { return image; } }
        public string ResourceName { get { return resource; } }
        public int FrameCount { get { return frames == null ? 0 : frames.Length; } }
        public int FrameIndex { get { return index; } }
        public bool IsRunning { get { return timer != null && timer.IsEnabled; } }
        public BitmapSource[] Frames { get { return frames; } }
        public int[] FrameDelaysMsForTestV152 { get { return delays; } }

        public void Start()
        {
            if (frames == null || frames.Length < 2) return;
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Render);
                timer.Tick += (s, e) => Tick();
            }
            if (timer.IsEnabled) return;
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(20, delays[index]));
            timer.Start();
        }

        public void Stop() { try { if (timer != null) timer.Stop(); } catch { } }

        void Tick()
        {
            if (frames == null || frames.Length == 0) { Stop(); return; }
            index = (index + 1) % frames.Length;
            image.Source = frames[index];
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(20, delays[index]));
        }
    }

    // v1.5.4: is the libusbK APX driver installed on this PC?
    public static class ApxLibusbKInstalledV154
    {
        public const string ApxEnumKey = @"SYSTEM\CurrentControlSet\Enum\USB\VID_0955&PID_7321";
        // Test override: returns the answer directly so self-tests are deterministic.
        public static Func<RcmDeviceInfo, bool> HookForTest;

        public static bool IsInstalled(RcmDeviceInfo dev)
        {
            if (HookForTest != null) return HookForTest(dev);
            try
            {
                if (dev != null && dev.Driver != RcmDriverKind.Disconnected)
                    return dev.Driver == RcmDriverKind.LibusbK;
                return RegistryHasLibusbKApx() && LibusbKDllPresent();
            }
            catch { return false; }
        }

        public static bool RegistryHasLibusbKApx()
        {
            foreach (var view in new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 })
            {
                try
                {
                    using (var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, view))
                    using (var k = baseKey.OpenSubKey(ApxEnumKey))
                    {
                        if (k == null) continue;
                        foreach (string sub in k.GetSubKeyNames())
                        {
                            using (var inst = k.OpenSubKey(sub))
                            {
                                string svc = inst != null ? Convert.ToString(inst.GetValue("Service")) : null;
                                if (!string.IsNullOrEmpty(svc) && string.Equals(svc.Trim(), "libusbK", StringComparison.OrdinalIgnoreCase)) return true;
                            }
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        public static bool LibusbKDllPresent()
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (File.Exists(Path.Combine(win, "System32", "libusbK.dll"))) return true;
            if (File.Exists(Path.Combine(win, "SysWOW64", "libusbK.dll"))) return true;
            if (!Environment.Is64BitProcess && File.Exists(Path.Combine(win, "Sysnative", "libusbK.dll"))) return true;
            return false;
        }
    }
}
