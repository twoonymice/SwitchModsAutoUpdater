// v1.5.0: In-app Switch Firmware Compatibility Hold-Off Warning Banner.
// Checks whether the 4 essential CFW components (Atmosphère, Hekate / Nyx, sys-patch, nx-ovlloader)
// officially support the latest Switch firmware before recommending or allowing a firmware update.
// Collapsed (zero height) at rest when everything is compatible.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class FirmwareHoldOffResult
    {
        public bool ShouldHoldOff;
        public string LatestFirmware = "";
        public List<string> MissingEssentials = new List<string>();
        public string Message = "";
    }

    public static class FirmwareHoldOffEvaluator
    {
        public static readonly KeyValuePair<string, string>[] EssentialRepos = new[]
        {
            new KeyValuePair<string, string>("Atmosphère", "Atmosphere-NX/Atmosphere"),
            new KeyValuePair<string, string>("Hekate / Nyx", "CTCaer/hekate"),
            new KeyValuePair<string, string>("sys-patch", "impeeza/sys-patch"),
            new KeyValuePair<string, string>("nx-ovlloader", "ppkantorski/nx-ovlloader"),
        };

        public static Func<string, Dictionary<string, string>> SupportedFwHookForTest = null;

        public static FirmwareHoldOffResult Evaluate(string latestFirmware, Dictionary<string, string> essentialSupportedFw)
        {
            var res = new FirmwareHoldOffResult { LatestFirmware = latestFirmware ?? "" };
            if (string.IsNullOrEmpty(res.LatestFirmware) || essentialSupportedFw == null) return res;
            foreach (var kv in EssentialRepos)
            {
                string sup;
                if (!essentialSupportedFw.TryGetValue(kv.Key, out sup) || string.IsNullOrEmpty(sup)) continue;
                var cmp = ReleaseChecker.Compare(sup, res.LatestFirmware);
                if (cmp != null && cmp < 0)
                    res.MissingEssentials.Add(kv.Key);
            }
            if (res.MissingEssentials.Count > 0)
            {
                res.ShouldHoldOff = true;
                res.Message = "Hold off on updating Switch firmware (" + res.LatestFirmware + ") — " +
                    string.Join(", ", res.MissingEssentials.ToArray()) +
                    " don't officially support it yet. Don't update if you want to keep mods.";
            }
            return res;
        }

        public static FirmwareHoldOffResult CheckLive(string latestFirmware)
        {
            if (string.IsNullOrEmpty(latestFirmware)) return new FirmwareHoldOffResult();
            if (SupportedFwHookForTest != null)
                return Evaluate(latestFirmware, SupportedFwHookForTest(latestFirmware));
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in EssentialRepos)
            {
                try
                {
                    string sup = CompatEvaluator.GetSupportedHosForRepo(kv.Value);
                    if (!string.IsNullOrEmpty(sup)) map[kv.Key] = sup;
                }
                catch { }
            }
            return Evaluate(latestFirmware, map);
        }
    }

    public partial class MainWindow
    {
        Border fwHoldOffBannerV150;
        TextBlock fwHoldOffTextV150;

        Button fwUpgradeDaybreakBtnV1513;
        FirmwareHoldOffResult lastFwHoldOffResultV1513;
        Dictionary<string, string> lastFwSupportedMapV1513 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Border FwHoldOffBannerForTestV150 { get { return fwHoldOffBannerV150; } }
        public string FwHoldOffTextForTestV150 { get { return fwHoldOffTextV150 != null ? fwHoldOffTextV150.Text : ""; } }
        public Button FwUpgradeDaybreakBtnForTestV1513 { get { return fwUpgradeDaybreakBtnV1513; } }

        internal Border BuildFirmwareHoldOffBannerV150()
        {
            fwHoldOffBannerV150 = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x33, 0x24, 0x10)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xD9, 0x8A, 0x2B)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Collapsed
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new TextBlock
            {
                Text = "⚠",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x4D)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            fwHoldOffTextV150 = new TextBlock
            {
                Text = "",
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xDF, 0xA3)),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(fwHoldOffTextV150, 1);
            grid.Children.Add(fwHoldOffTextV150);

            fwUpgradeDaybreakBtnV1513 = new Button
            {
                Content = "Upgrade Firmware (Daybreak)…",
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(10, 0, 4, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x33, 0x14)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xD9, 0x8A, 0x2B)),
                BorderThickness = new Thickness(1),
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xE6, 0xB8)),
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Check core mod compatibility and view local Daybreak firmware upgrade instructions (no firmware downloads)."
            };
            fwUpgradeDaybreakBtnV1513.Click += (s, e) =>
            {
                string tfw = lastFwHoldOffResultV1513 != null ? lastFwHoldOffResultV1513.LatestFirmware : "";
                var verdict = FirmwareCompatEvaluatorV1513.Evaluate(tfw, lastFwSupportedMapV1513, CollectInstalledSysmoduleNamesV1513());
                var dlg = BuildDaybreakUpgradeDialogV1513(tfw, verdict, false);
                dlg.ShowDialog();
            };
            Grid.SetColumn(fwUpgradeDaybreakBtnV1513, 2);
            grid.Children.Add(fwUpgradeDaybreakBtnV1513);

            var closeBtn = new Button
            {
                Content = "×",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(6, 0, 6, 1),
                Margin = new Thickness(8, 0, 0, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x4D)),
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Dismiss warning for this session"
            };
            closeBtn.Click += (s, e) => { fwHoldOffBannerV150.Visibility = Visibility.Collapsed; };
            Grid.SetColumn(closeBtn, 3);
            grid.Children.Add(closeBtn);

            fwHoldOffBannerV150.Child = grid;
            return fwHoldOffBannerV150;
        }

        internal void ApplyFirmwareHoldOffV150(FirmwareHoldOffResult res)
        {
            lastFwHoldOffResultV1513 = res;
            if (fwHoldOffBannerV150 == null || fwHoldOffTextV150 == null) return;
            if (EmulatorModeV200.On) { fwHoldOffBannerV150.Visibility = Visibility.Collapsed; return; }   // v2.0.0
            if (res != null && res.ShouldHoldOff && !string.IsNullOrEmpty(res.Message))
            {
                fwHoldOffTextV150.Text = res.Message;
                fwHoldOffBannerV150.Visibility = Visibility.Visible;
            }
            else
            {
                fwHoldOffTextV150.Text = "";
                fwHoldOffBannerV150.Visibility = Visibility.Collapsed;
            }
        }

        public FirmwareHoldOffResult ApplyFirmwareHoldOffForTestV150(string latestFw, Dictionary<string, string> supported)
        {
            lastFwSupportedMapV1513 = supported != null ? new Dictionary<string, string>(supported, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var res = FirmwareHoldOffEvaluator.Evaluate(latestFw, supported);
            ApplyFirmwareHoldOffV150(res);
            return res;
        }
    }
}
