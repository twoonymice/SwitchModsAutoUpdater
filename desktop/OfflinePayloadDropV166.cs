// v1.6.6: Offline RCM drag-and-drop payload inspector + outdated check (reusing the existing drag-and-drop overlay).
// NEVER auto-injects on drop; opens immediately with local validation/detection + inline progress bar for async version check.
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public Window LastOfflinePayloadInspectorForTestV166;
        public PayloadInfoV166 LastInspectedPayloadForTestV166;
        public PayloadFreshnessV166 LastInspectedFreshnessForTestV166;
        public static Action<string> OfflinePayloadInjectHookForTestV166;
        public static bool? OfflineRcmReadyOverrideForTestV166;

        internal bool IsDisconnectedForPayloadDropV166()
        {
            if (connCoreV1438 == null) return true;
            return connCoreV1438.State != ConnKindV1438.Sd && connCoreV1438.State != ConnKindV1438.Ftp && !UsbConnectionsV210.IsUsbState(connCoreV1438.State);
        }

        internal bool IsRcmReadyForPayloadDropV166()
        {
            if (OfflineRcmReadyOverrideForTestV166.HasValue) return OfflineRcmReadyOverrideForTestV166.Value;
            return emptyRcmDeviceV157 != null && RcmDriverStates.IsReady(emptyRcmDeviceV157.Driver);
        }

        public Window HandleOfflinePayloadDropV166(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return null;
            var info = PayloadFingerprintV166.InspectFile(filePath);
            LastInspectedPayloadForTestV166 = info;
            LastInspectedFreshnessForTestV166 = null;

            DockPanel body;
            var win = ToolShellV1514("RCM Payload Inspector", 640, 400, out body);
            win.Tag = "OfflinePayloadInspectorV166";
            LastOfflinePayloadInspectorForTestV166 = win;

            var status = ToolTextV1514("Review payload details before injecting. Dropping a file never auto-injects.", 12, Brushes.LightGray);
            status.Tag = "PayloadInspectorStatusV166";
            DockPanel.SetDock(status, Dock.Bottom);
            body.Children.Add(status);

            var btns = new WrapPanel { Margin = new Thickness(0, 10, 0, 6) };
            DockPanel.SetDock(btns, Dock.Bottom);
            body.Children.Add(btns);

            bool rcmReady = IsRcmReadyForPayloadDropV166();
            bool canInject = info.Exists && info.HasBinExtension && info.SizeValid && rcmReady;

            var injectBtn = ToolBtnV1514("Inject Now", () =>
            {
                if (!info.Exists || !info.HasBinExtension || !info.SizeValid)
                {
                    status.Text = "Cannot inject: file must be a valid .bin payload (≤ 126 KB).";
                    return;
                }
                if (OfflinePayloadInjectHookForTestV166 != null)
                {
                    OfflinePayloadInjectHookForTestV166(filePath);
                    status.Text = "Injected " + info.FileName + " (test hook).";
                    return;
                }
                status.Text = "Injecting " + info.FileName + "…";
                Task.Factory.StartNew(() =>
                {
                    var res = PayloadInjector.Inject(filePath, msg => Dispatcher.BeginInvoke(new Action(() => status.Text = msg)));
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        status.Text = res != null && res.Ok ? "✓ Injected " + info.FileName + "!" : "Injection failed: " + (res != null ? res.Message : "unknown error");
                    }));
                });
            });
            injectBtn.Tag = "PayloadInjectNowBtnV166";
            injectBtn.IsEnabled = canInject;
            injectBtn.Background = canInject ? new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32)) : new SolidColorBrush(Color.FromRgb(0x3A, 0x3F, 0x4B));
            injectBtn.Foreground = Brushes.White;
            injectBtn.FontWeight = FontWeights.Bold;
            injectBtn.ToolTip = canInject
                ? "Send this .bin payload to the Switch in RCM."
                : (!info.SizeValid || !info.HasBinExtension ? "Invalid payload size or extension." : "Connect your Switch in RCM mode with libusbK ready to inject.");
            btns.Children.Add(injectBtn);

            var useLatestBtn = ToolBtnV1514("Use Latest Instead", () =>
            {
                string target = info.Kind == PayloadKindV166.Fusee ? DongleSlotTargetsV166.TargetFusee : DongleSlotTargetsV166.TargetHekate;
                status.Text = "Fetching latest " + info.DisplayName + "…";
                Task.Factory.StartNew(() =>
                {
                    string lbl, err;
                    string latestPath = DongleSlotTargetsV166.ResolvePayloadFileForTarget(target, out lbl, out err);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (string.IsNullOrEmpty(latestPath)) { status.Text = "Could not fetch latest " + info.DisplayName + ": " + err; return; }
                        if (OfflinePayloadInjectHookForTestV166 != null)
                        {
                            OfflinePayloadInjectHookForTestV166(latestPath);
                            status.Text = "Injected latest " + lbl + " (test hook).";
                            return;
                        }
                        if (!IsRcmReadyForPayloadDropV166())
                        {
                            status.Text = "Downloaded latest " + lbl + " (" + Path.GetFileName(latestPath) + "). Connect Switch in RCM to inject.";
                            return;
                        }
                        var res = PayloadInjector.Inject(latestPath, msg => Dispatcher.BeginInvoke(new Action(() => status.Text = msg)));
                        status.Text = res != null && res.Ok ? "✓ Injected latest " + lbl + "!" : "Injection failed: " + (res != null ? res.Message : "unknown error");
                    }));
                });
            });
            useLatestBtn.Tag = "PayloadUseLatestBtnV166";
            useLatestBtn.Visibility = Visibility.Collapsed;
            useLatestBtn.Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x5E, 0xA8));
            useLatestBtn.Foreground = Brushes.White;
            useLatestBtn.FontWeight = FontWeights.SemiBold;
            btns.Children.Add(useLatestBtn);

            var setAutoBtn = ToolBtnV1514("Set as Auto-Inject Payload", () =>
            {
                if (!info.Exists || !info.HasBinExtension || !info.SizeValid)
                {
                    status.Text = "Cannot set as auto-inject payload: invalid .bin file.";
                    return;
                }
                AutoInjectSettingV159.SavePayload(AutoInjectPayloadV162.Custom, filePath);
                AutoInjectSyncV165.Raise();
                status.Text = "✓ Auto-inject payload set to " + info.FileName + " (synced with Settings & offline RCM panel).";
            });
            setAutoBtn.Tag = "PayloadSetAutoInjectBtnV166";
            setAutoBtn.IsEnabled = info.Exists && info.HasBinExtension && info.SizeValid;
            btns.Children.Add(setAutoBtn);

            var cancelBtn = ToolBtnV1514("Cancel", () => win.Close());
            cancelBtn.Tag = "PayloadCancelBtnV166";
            btns.Children.Add(cancelBtn);

            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = info.FileName, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(new TextBlock { Text = "Path: " + info.FilePath, FontSize = 11.5, Foreground = Brushes.LightGray, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = info.FilePath, Margin = new Thickness(0, 0, 0, 10) });

            // Local validation badge
            var sizeColor = (info.HasBinExtension && info.SizeValid) ? Brushes.LightGreen : Brushes.Tomato;
            var sizeTb = new TextBlock
            {
                Text = (!info.HasBinExtension ? "✗ Not a .bin file. " : (info.SizeValid ? "✓ " : "✗ ")) + info.SizeNote,
                Foreground = sizeColor,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
                Tag = "PayloadSizeValidationV166"
            };
            sp.Children.Add(sizeTb);

            // Local detection badge
            bool isUnknown = info.Kind == PayloadKindV166.Custom;
            var detText = isUnknown
                ? "⚠ Unknown custom payload — only inject if you trust the source."
                : "✓ " + info.ShortBadge();
            var detTb = new TextBlock
            {
                Text = detText,
                Foreground = isUnknown ? Brushes.Orange : new SolidColorBrush(Color.FromRgb(0x6D, 0xC4, 0xFF)),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10),
                Tag = "PayloadDetectedLabelV166"
            };
            sp.Children.Add(detTb);

            // Inline loading/progress bar for async upstream version freshness check
            var progressRow = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 4, 0, 8), Tag = "PayloadVersionCheckPanelV166" };
            var progressLabel = new TextBlock
            {
                Text = info.IsUpdatable ? "Checking latest version…" : "Local inspection complete.",
                FontSize = 12.5,
                Foreground = Brushes.LightGray,
                Tag = "PayloadFreshnessLabelV166"
            };
            var progressBar = new ProgressBar
            {
                IsIndeterminate = true,
                Height = 6,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = info.IsUpdatable ? Visibility.Visible : Visibility.Collapsed,
                Tag = "PayloadFreshnessProgressV166"
            };
            progressRow.Children.Add(progressLabel);
            progressRow.Children.Add(progressBar);
            sp.Children.Add(progressRow);

            // RCM connection note
            sp.Children.Add(new TextBlock
            {
                Text = rcmReady
                    ? "● Switch in RCM detected (libusbK ready) — ready to inject when you confirm."
                    : "○ Switch not currently in RCM (or libusbK not ready) — you can still inspect or set as Auto-Inject Payload.",
                FontSize = 12,
                Foreground = rcmReady ? Brushes.LightGreen : Brushes.LightGray,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            });

            body.Children.Add(sp);

            // Kick off non-blocking background upstream version check after dialog opens
            if (info.IsUpdatable)
            {
                LoadAfterRenderV162(win, null, "", () =>
                {
                    RunToolWorkAsyncV162(win, () => PayloadFingerprintV166.EvaluateFreshness(info), fresh =>
                    {
                        LastInspectedFreshnessForTestV166 = fresh;
                        progressBar.Visibility = Visibility.Collapsed;
                        if (fresh.IsOutdated)
                        {
                            progressLabel.Text = "⚠ " + fresh.StatusText;
                            progressLabel.Foreground = Brushes.Orange;
                            useLatestBtn.Visibility = Visibility.Visible;
                        }
                        else if (fresh.HasUpstream)
                        {
                            progressLabel.Text = "✓ " + fresh.StatusText;
                            progressLabel.Foreground = Brushes.LightGreen;
                        }
                        else
                        {
                            progressLabel.Text = fresh.StatusText;
                            progressLabel.Foreground = Brushes.LightGray;
                        }
                        win.Tag = "OfflinePayloadInspectorV166:ready";
                    }, ex =>
                    {
                        progressBar.Visibility = Visibility.Collapsed;
                        progressLabel.Text = "Could not check latest version: " + ex.Message;
                        win.Tag = "OfflinePayloadInspectorV166:ready";
                    });
                });
            }
            else
            {
                win.Tag = "OfflinePayloadInspectorV166:ready";
            }

            ShowToolWindowV1514(win);
            return win;
        }
    }
}
