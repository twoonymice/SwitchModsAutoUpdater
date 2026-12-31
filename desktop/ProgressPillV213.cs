// v2.1.3: unified semi-transparent progress pill floating at the bottom-right of the mod list.
// Replaces the layout-shifting progress strip (between Utilities and the search bar), the Deep Scan strip,
// and the green gallery "Loading panels" bar. The old strip objects are kept off the visual tree as state
// holders, so every existing progress update keeps working and is mirrored into the pill.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Grid listHostV213;
        Border progressPillV213;
        TextBlock pillTextV213, pillPctV213;
        Grid pillTrackV213;
        Border pillFillV213, pillPulseV213;
        Button pillCancelV213;
        TranslateTransform pillPulseShiftV213;
        bool pillPulseRunningV213;
        string pillSourceV213 = "";

        internal const double PillWidthV213 = 300;
        internal const double PillHeightV213 = 46;
        internal const double PillBottomMarginV213 = 14;
        internal const double PillScrollGapV213 = 10;

        public FrameworkElement ProgressPillForTestV213 { get { return progressPillV213; } }
        public FrameworkElement ListHostForTestV213 { get { return listHostV213; } }
        public FrameworkElement SearchBarForTestV213 { get { return searchBar; } }
        public FrameworkElement ModGridForTestV213 { get { return grid; } }
        public string ProgressPillTextForTestV213 { get { return pillTextV213 != null ? pillTextV213.Text : ""; } }
        public string ProgressPillPercentForTestV213 { get { return pillPctV213 != null ? pillPctV213.Text : ""; } }
        public string ProgressPillSourceForTestV213 { get { return pillSourceV213; } }
        public bool ProgressPillIndeterminateForTestV213 { get { return pillPulseRunningV213; } }
        public bool ProgressPillCancelVisibleForTestV213 { get { return pillCancelV213 != null && pillCancelV213.Visibility == Visibility.Visible; } }
        public bool LegacyStripsDetachedForTestV213
        {
            get
            {
                return progressStrip != null && deepScanStrip != null && progressStrip.Parent == null && deepScanStrip.Parent == null
                    && galleryProgressWrapV17134 != null && galleryProgressWrapV17134.Visibility != Visibility.Visible;
            }
        }
        public void StartProgressForTestV213(bool smash) { StartProgress(smash ? AppPage.Smash : AppPage.Switch); }
        public void SetProgressTotalForTestV213(int total) { SetProgressTotal(total); }
        public void SetProgressCountsForTestV213(int done, int total, bool remote)
        {
            progDone = done; progTotal = total; progPhase = remote ? "remote" : "local";
            UpdateProgressText();
        }
        public void StopProgressForTestV213() { StopProgress(null); }
        public void SetBusyForTestV213(bool on, string what) { SetBusy(on, what); }
        public void SetDeepScanStripForTestV213(bool on, string text, int done, int total)
        {
            if (deepScanStrip == null) return;
            if (on)
            {
                deepScanStatus.Text = text;
                deepScanProgress.IsIndeterminate = total <= 0;
                if (total > 0) { deepScanProgress.Maximum = total; deepScanProgress.Value = Math.Min(done, total); }
            }
            deepScanStrip.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            SyncProgressPillV213();
        }
        public void SetGalleryPanelProgressForTestV213(bool on, int built, int total)
        {
            if (galleryProgressBarV17134 == null) return;
            galleryProgressBarV17134.Maximum = Math.Max(1, total);
            galleryProgressBarV17134.Value = built;
            galleryProgressTextV17134.Text = "Loading panels " + built + " / " + total;
            galleryPanelProgressOnV213 = on;
            SyncProgressPillV213();
        }
        bool galleryPanelProgressOnV213;

        void BuildProgressPillV213(Grid host)
        {
            PillEtaV2217.Refresh = () => { try { if (progressPillV213 != null && progressPillV213.Visibility == Visibility.Visible) SyncProgressPillV213(); } catch { } };   // v2.2.17
            listHostV213 = host;
            var body = new Grid { Margin = new Thickness(14, 6, 12, 7) };
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new DockPanel { LastChildFill = true };
            pillCancelV213 = new Button
            {
                Content = "Cancel", Tag = "ProgressPillCancelV213", Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(8, 0, 0, 0),
                Height = 18, FontSize = 10.5, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x66, 0x2B, 0x3A, 0x55)), Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x6A, 0x78, 0x96)), BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed, ToolTip = "Stop the current scan / update check / conflict scan / Deep Scan now."
            };
            pillCancelV213.Click += delegate(object s, RoutedEventArgs e) { OnPillCancelV213(); };
            DockPanel.SetDock(pillCancelV213, Dock.Right);
            top.Children.Add(pillCancelV213);
            pillPctV213 = new TextBlock
            {
                Text = "", Tag = "ProgressPillPercentV213", Foreground = new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xFE)),
                FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0), MinWidth = 30, TextAlignment = TextAlignment.Right
            };
            DockPanel.SetDock(pillPctV213, Dock.Right);
            top.Children.Add(pillPctV213);
            pillTextV213 = new TextBlock
            {
                Text = "", Tag = "ProgressPillTextV213", Foreground = Brushes.White, FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap
            };
            top.Children.Add(pillTextV213);
            Grid.SetRow(top, 0);
            body.Children.Add(top);

            pillTrackV213 = new Grid
            {
                Height = 4, Margin = new Thickness(0, 3, 0, 0), ClipToBounds = true, Tag = "ProgressPillTrackV213",
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF))
            };
            pillTrackV213.SizeChanged += delegate(object s, SizeChangedEventArgs e)
            {
                pillTrackV213.Clip = new RectangleGeometry(new Rect(0, 0, pillTrackV213.ActualWidth, pillTrackV213.ActualHeight), 2, 2);
            };
            pillFillV213 = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left, Width = 0, CornerRadius = new CornerRadius(2),
                Background = new LinearGradientBrush(Color.FromRgb(0x60, 0xA5, 0xFA), Color.FromRgb(0xA7, 0x8B, 0xFA), 0)
            };
            pillPulseShiftV213 = new TranslateTransform();
            pillPulseV213 = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left, Width = 80, CornerRadius = new CornerRadius(2),
                Background = new LinearGradientBrush(Color.FromArgb(0x00, 0xA7, 0x8B, 0xFA), Color.FromRgb(0xA7, 0x8B, 0xFA), 0),
                RenderTransform = pillPulseShiftV213, Visibility = Visibility.Collapsed
            };
            pillTrackV213.Children.Add(pillFillV213);
            pillTrackV213.Children.Add(pillPulseV213);
            Grid.SetRow(pillTrackV213, 1);
            body.Children.Add(pillTrackV213);

            progressPillV213 = new Border
            {
                Tag = "ProgressPillV213", Child = body, Width = PillWidthV213, Height = PillHeightV213,
                CornerRadius = new CornerRadius(PillHeightV213 / 2),
                Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x0E, 0x12, 0x1C)),   // ~72% dark glass
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xA5, 0xB4, 0xFC)), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Visibility = Visibility.Collapsed, SnapsToDevicePixels = true
            };
            System.Windows.Controls.Panel.SetZIndex(progressPillV213, 1000);
            host.Children.Add(progressPillV213);
            host.SizeChanged += delegate(object s, SizeChangedEventArgs e) { PositionProgressPillV213(); };
            PositionProgressPillV213();
        }

        // Bottom-right of the mod list, kept clear of the vertical scrollbar (always reserved width) and the right edge.
        void PositionProgressPillV213()
        {
            if (progressPillV213 == null || listHostV213 == null) return;
            double sbw = System.Windows.SystemParameters.VerticalScrollBarWidth;
            double right = sbw + PillScrollGapV213;
            double avail = listHostV213.ActualWidth - right - 12;
            double w = PillWidthV213;
            if (avail > 0 && avail < w) w = Math.Max(160, avail);
            progressPillV213.Width = w;
            progressPillV213.Margin = new Thickness(0, 0, right, PillBottomMarginV213);
        }

        void OnPillCancelV213()
        {
            bool scanCancel = cancelScanBtnV1425 != null && cancelScanBtnV1425.Visibility == Visibility.Visible
                && progressStrip != null && progressStrip.Visibility == Visibility.Visible;
            if (!scanCancel && deepScanStrip != null && deepScanStrip.Visibility == Visibility.Visible) { CancelDeepScanV1423(); return; }
            CancelScanByUserV1425();
        }

        void StartPillPulseV213()
        {
            if (pillPulseRunningV213) return;
            pillPulseRunningV213 = true;
            pillPulseV213.Visibility = Visibility.Visible;
            pillFillV213.Visibility = Visibility.Collapsed;
            double trackW = pillTrackV213.ActualWidth > 0 ? pillTrackV213.ActualWidth : PillWidthV213 - 30;
            double pulseW = Math.Max(40, trackW * 0.32);
            pillPulseV213.Width = pulseW;
            var anim = new DoubleAnimation(-pulseW, trackW, new Duration(TimeSpan.FromMilliseconds(1100)));
            anim.RepeatBehavior = RepeatBehavior.Forever;
            pillPulseShiftV213.BeginAnimation(TranslateTransform.XProperty, anim);
        }

        void StopPillPulseV213()
        {
            if (!pillPulseRunningV213) return;
            pillPulseRunningV213 = false;
            pillPulseShiftV213.BeginAnimation(TranslateTransform.XProperty, null);
            pillPulseV213.Visibility = Visibility.Collapsed;
            pillFillV213.Visibility = Visibility.Visible;
        }

        static string CleanPillTextV213(string t)
        {
            if (t == null) return "";
            t = t.Trim();
            if (t.StartsWith("\u23F3", StringComparison.Ordinal)) t = t.Substring(1).Trim();
            return t;
        }

        // Picks the active progress source (scan/page strip > Deep Scan > gallery panels > busy operation) and mirrors it.
        internal void SyncProgressPillV213()
        {
            if (progressPillV213 == null) return;
            string text = null, pct = "";
            bool indeterminate = true, showCancel = false;
            double frac = 0;
            string source = "";

            if (progressStrip != null && progressStrip.Visibility == Visibility.Visible)
            {
                source = "scan";
                text = CleanPillTextV213(progressCounter != null ? progressCounter.Text : "");
                if (scanProgress != null && !scanProgress.IsIndeterminate && scanProgress.Maximum > 0)
                {
                    indeterminate = false;
                    frac = scanProgress.Value / scanProgress.Maximum;
                }
                showCancel = cancelScanBtnV1425 != null && cancelScanBtnV1425.Visibility == Visibility.Visible;
                if (progressElapsed != null && !string.IsNullOrEmpty(progressElapsed.Text) && scanWatch.Elapsed.TotalSeconds >= 1.0)
                    text = text + "  " + progressElapsed.Text;
            }
            else if (deepScanStrip != null && deepScanStrip.Visibility == Visibility.Visible)
            {
                source = "deepscan";
                text = CleanPillTextV213(deepScanStatus != null ? deepScanStatus.Text : "Deep Scan\u2026");
                if (deepScanProgress != null && !deepScanProgress.IsIndeterminate && deepScanProgress.Maximum > 0)
                {
                    indeterminate = false;
                    frac = deepScanProgress.Value / deepScanProgress.Maximum;
                }
                showCancel = true;
            }
            else if (galleryPanelProgressOnV213 && galleryModeV1780)
            {
                source = "panels";
                text = CleanPillTextV213(galleryProgressTextV17134 != null ? galleryProgressTextV17134.Text : "Loading panels\u2026");
                if (galleryProgressBarV17134 != null && galleryProgressBarV17134.Maximum > 0)
                {
                    indeterminate = false;
                    frac = galleryProgressBarV17134.Value / galleryProgressBarV17134.Maximum;
                }
            }
            else if ((busy || externalWriteV1435) && busyText != null && !string.IsNullOrEmpty(busyText.Text)
                && (busy || busyText.Text.StartsWith("⏳", StringComparison.Ordinal)))
            {
                source = "busy";
                text = CleanPillTextV213(busyText.Text);
            }

            if (source.Length == 0)
            {
                pillSourceV213 = "";
                StopPillPulseV213();
                if (progressPillV213.Visibility != Visibility.Collapsed) progressPillV213.Visibility = Visibility.Collapsed;
                return;
            }

            pillSourceV213 = source;
            // v2.2.17: live ETA on the pill for page scans / Quick Scan and the background Deep Scan.
            string etaV2217 = "";
            try
            {
                if (source == "scan" && scanEtaV2217 != null && cancelScanBtnV1425 != null && cancelScanBtnV1425.Visibility == Visibility.Visible)
                {
                    if (!indeterminate) scanEtaV2217.Observe(scanProgress.Value, scanProgress.Maximum, progPhase);
                    etaV2217 = scanEtaV2217.Text();
                }
                else if (source == "deepscan" && deepEtaV2217 != null)
                {
                    etaV2217 = deepEtaV2217.Text();
                }
            }
            catch { etaV2217 = ""; }
            pillEtaTextV2217 = etaV2217;
            if (etaV2217.Length > 0) text = (text ?? "") + "  ·  " + etaV2217;
            pillTextV213.Text = text ?? "";
            pillTextV213.ToolTip = text;
            pillCancelV213.Visibility = showCancel ? Visibility.Visible : Visibility.Collapsed;
            if (indeterminate)
            {
                pillPctV213.Text = "";
                StartPillPulseV213();
            }
            else
            {
                StopPillPulseV213();
                frac = Math.Max(0, Math.Min(1, frac));
                pct = ((int)Math.Round(frac * 100)).ToString(CultureInfo.InvariantCulture) + "%";
                pillPctV213.Text = pct;
                double trackW = pillTrackV213.ActualWidth > 0 ? pillTrackV213.ActualWidth : Math.Max(0, progressPillV213.Width - 28);
                pillFillV213.Width = trackW * frac;
            }
            PositionProgressPillV213();
            progressPillV213.Visibility = Visibility.Visible;
            System.Windows.Controls.Panel.SetZIndex(progressPillV213, 1000);
        }
    }
}
