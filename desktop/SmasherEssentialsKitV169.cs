// Smasher Essentials Kit (Smash Mods page).
// - Big blue primary button is relabeled "Smasher Essentials Kit" ONLY when a scan found ZERO core Smash essentials
//   (Ozone, ARCropolis, NRO Hook, Param Hook, Smashline). If at least one is detected it keeps its normal label/behavior.
// - While relabeled, the secondary "Push Smash Updates to Switch" button is shown compact beside it. Both live in a
//   fixed-width host locked to the width the normal big button had, so Offline Push / Start from Unmodded and the rest
//   of the header never shift horizontally.
// - The toolbar "Smasher Essentials" button is always visible on the Smash Mods page (utility-section fallback).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class SmashStarterKitDetectV169
    {
        public const string KitLabel = "Smasher Essentials Kit";
        public const string UtilityLabel = "Smasher Essentials";

        public static int CoreCount()
        {
            return SmashStarterKit.Definitions().Count(e => e.Core);
        }

        static List<string> SafeList(IPushTarget t, string dir)
        {
            try { return t.List(dir).Where(f => !f.IsDir).Select(f => f.Name).ToList(); } catch { return new List<string>(); }
        }

        static bool WildcardMatch(string name, string pattern)
        {
            string rx = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(name, rx, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        // Core Smash essentials detected as present. A core plugin parked in skyline/plugins/temporarily disabled/
        // still counts as detected (it is installed, just switched off), so the kit is not offered on such a card.
        public static int DetectedCoreCount(IPushTarget t)
        {
            if (t == null) return 0;
            var defs = SmashStarterKit.Definitions().Where(e => e.Core).ToList();
            var detected = SmashStarterKit.Detect(t).Where(e => e.Core && e.Installed).Select(e => e.Id).ToList();
            string disabledDir = SmashStarterKit.PluginDir + "/temporarily disabled";
            List<string> disabledFiles = SafeList(t, disabledDir);
            foreach (var e in defs)
            {
                if (detected.Contains(e.Id)) continue;
                bool found = false;
                foreach (var p in e.DetectPaths ?? new string[0])
                {
                    string dp = p;
                    int slash = p.LastIndexOf('/');
                    if (p.StartsWith(SmashStarterKit.PluginDir + "/", StringComparison.OrdinalIgnoreCase) && slash >= 0)
                        dp = disabledDir + p.Substring(slash);
                    try { found = t.Exists(dp); } catch { found = false; }
                    if (found) break;
                }
                if (!found && e.DetectPatterns != null)
                    foreach (var f in disabledFiles)
                        if (e.DetectPatterns.Any(pat => WildcardMatch(f, pat))) { found = true; break; }
                if (found) detected.Add(e.Id);
            }
            return detected.Count;
        }
    }

    public partial class MainWindow
    {
        internal Grid smasherCtaHostV169;                 // fixed-width host around pushBtn + pushInsteadBtn
        internal FrameworkElement sideBtnColV169;         // Offline Push + Start from Unmodded stack (first header element after the CTA)
        internal int smashDetectedCoreCountV169 = -1;     // -1 = not scanned yet
        double smasherNormalHostWidthV169 = double.NaN;   // host width while the big button shows its normal label
        double smasherNormalBtnWidthV169 = double.NaN;
        bool pushInsteadCompactSavedV169 = false;
        double pushInsteadFontV169; Thickness pushInsteadPadV169, pushInsteadMarginV169;
        HorizontalAlignment pushBtnNormalAlignV169 = HorizontalAlignment.Stretch;

        internal void InitSmasherEssentialsKitV169(StackPanel pushRow, StackPanel sideBtnCol)
        {
            if (pushRow == null || pushBtn == null || pushInsteadBtn == null) return;
            sideBtnColV169 = sideBtnCol;
            int idx = pushRow.Children.IndexOf(pushBtn);
            if (idx < 0) return;
            pushRow.Children.Remove(pushBtn);
            pushRow.Children.Remove(pushInsteadBtn);
            var host = new Grid { VerticalAlignment = VerticalAlignment.Stretch, Tag = "smasher-cta-host-v169" };
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(pushBtn, 0);
            Grid.SetColumn(pushInsteadBtn, 1);
            host.Children.Add(pushBtn);
            host.Children.Add(pushInsteadBtn);
            pushRow.Children.Insert(idx, host);
            smasherCtaHostV169 = host;
            pushBtnNormalAlignV169 = pushBtn.HorizontalAlignment;
            pushInsteadFontV169 = pushInsteadBtn.FontSize;
            pushInsteadPadV169 = pushInsteadBtn.Padding;
            pushInsteadMarginV169 = pushInsteadBtn.Margin;
            pushInsteadCompactSavedV169 = true;
            host.LayoutUpdated += (s, e) => RememberSmasherNormalWidthV169();
        }

        void RememberSmasherNormalWidthV169()
        {
            if (smasherCtaHostV169 == null || SmasherKitActiveV169 || activePage != AppPage.Smash) return;
            if (pushInsteadBtn != null && pushInsteadBtn.Visibility == Visibility.Visible) return;   // Switch-page secondary shown
            double w = smasherCtaHostV169.ActualWidth;
            if (w > 40 && pushBtn.ActualWidth > 40)
            {
                smasherNormalHostWidthV169 = w;
                smasherNormalBtnWidthV169 = pushBtn.ActualWidth;
            }
        }

        // Called by the scan with the detected core count (includes temporarily disabled core plugins).
        public void SetSmashDetectedCoreCountV169(int detected) { smashDetectedCoreCountV169 = detected; }

        // Test hook: simulate a scan result (missing core names + how many core essentials were detected).
        public void ApplySmashScanForTestV169(List<string> missingCore, int detectedCore)
        {
            smashDetectedCoreCountV169 = detectedCore;
            ApplyStarterCta(missingCore, AppPage.Smash);
        }

        // True only on the Smash Mods page when a scan ran and found no core Smash essential at all.
        internal bool SmasherKitActiveV169
        {
            get
            {
                if (activePage != AppPage.Smash || pushBtn == null) return false;
                if (smashDetectedCoreCountV169 >= 0) return smashDetectedCoreCountV169 == 0;
                return missingSmashEssentials != null && missingSmashEssentials.Count >= SmashStarterKitDetectV169.CoreCount();
            }
        }

        public bool SmasherKitActiveForTestV169 { get { return SmasherKitActiveV169; } }
        public Button PrimaryCtaButtonForTestV169 { get { return pushBtn; } }
        public Button StarterToolbarButtonForTestV169 { get { return starterEssentialsBtn; } }
        public Grid SmasherCtaHostForTestV169 { get { return smasherCtaHostV169; } }
        public FrameworkElement SideButtonColumnForTestV169 { get { return sideBtnColV169; } }
        public Button OfflinePushButtonForTestV169 { get { return bundleBtnTop; } }

        double MeasureSmasherNormalButtonWidthV169()
        {
            try
            {
                string label = "Push Smash Updates to Switch";
                var ft = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(pushBtn.FontFamily, pushBtn.FontStyle, FontWeights.Bold, pushBtn.FontStretch), pushBtn.FontSize, Brushes.White, 1.0);
                return Math.Ceiling(ft.WidthIncludingTrailingWhitespace) + pushBtn.Padding.Left + pushBtn.Padding.Right + pushBtn.BorderThickness.Left + pushBtn.BorderThickness.Right + 2;
            }
            catch { return 240; }
        }

        // Applies / reverts the Smasher Essentials Kit layout. Safe to call any time; does nothing without the big button.
        internal void UpdateSmasherEssentialsKitV169()
        {
            if (pushBtn == null) return;
            bool kit = SmasherKitActiveV169 && smasherCtaHostV169 != null;
            if (kit)
            {
                pushBtn.Content = SmashStarterKitDetectV169.KitLabel;
                pushBtn.ToolTip = "No Smash essentials (Ozone, ARCropolis, NRO Hook, Param Hook, Smashline) were detected on the connected Switch / SD card. Opens the Smasher Essentials Kit to install them.";
                if (pushInsteadBtn != null)
                {
                    pushInsteadBtn.Visibility = Visibility.Visible;
                    pushInsteadBtn.Content = "Push Smash Updates to Switch";
                    pushInsteadBtn.FontSize = 10;
                    pushInsteadBtn.Padding = new Thickness(6, 2, 6, 2);
                    pushInsteadBtn.Margin = new Thickness(6, 0, 0, 0);
                    pushInsteadBtn.ToolTip = "Push Smash Updates to Switch without installing the Smasher Essentials Kit.";
                }
                double hostW = smasherNormalHostWidthV169;
                if (double.IsNaN(hostW) || hostW <= 40)
                {
                    // Never measured yet (e.g. started directly on a blank Smash card): estimate from the normal label text.
                    double bw = MeasureSmasherNormalButtonWidthV169();
                    hostW = bw + pushBtn.Margin.Left + pushBtn.Margin.Right;
                    smasherNormalBtnWidthV169 = bw;
                }
                smasherCtaHostV169.Width = hostW;
                pushBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
                pushBtn.Margin = new Thickness(pushBtn.Margin.Left, pushBtn.Margin.Top, 0, pushBtn.Margin.Bottom);
                FitSmasherKitPairV169(hostW);
            }
            else
            {
                if (smasherCtaHostV169 != null)
                {
                    smasherCtaHostV169.Width = double.NaN;
                    smasherCtaHostV169.RenderTransform = null;
                }
                pushBtn.HorizontalAlignment = pushBtnNormalAlignV169;
                if (smasherCtaHostV169 != null && Grid.GetColumn(pushBtn) == 0 && pushBtn.Margin.Right == 0)
                    pushBtn.Margin = new Thickness(pushBtn.Margin.Left, pushBtn.Margin.Top, 8, pushBtn.Margin.Bottom);
                if (pushInsteadBtn != null && pushInsteadCompactSavedV169)
                {
                    pushInsteadBtn.FontSize = pushInsteadFontV169;
                    pushInsteadBtn.Padding = pushInsteadPadV169;
                    pushInsteadBtn.Margin = pushInsteadMarginV169;
                }
            }
        }

        // If the kit label + compact push button are wider than the reserved normal width, scale the pair down uniformly
        // so it still fits inside the reserved slot (header buttons to the right keep their positions).
        void FitSmasherKitPairV169(double hostW)
        {
            try
            {
                var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
                pushBtn.Measure(inf);
                double need = pushBtn.DesiredSize.Width;
                if (pushInsteadBtn != null)
                {
                    pushInsteadBtn.Measure(inf);
                    need += pushInsteadBtn.DesiredSize.Width + pushInsteadBtn.Margin.Left + pushInsteadBtn.Margin.Right;
                }
                double scale = (need > hostW && need > 0) ? Math.Max(0.5, hostW / need) : 1.0;
                var cur = smasherCtaHostV169.RenderTransform as ScaleTransform;
                if (scale >= 0.999) { if (cur != null) smasherCtaHostV169.RenderTransform = null; }
                else if (cur == null || Math.Abs(cur.ScaleX - scale) > 0.001) smasherCtaHostV169.RenderTransform = new ScaleTransform(scale, scale);
            }
            catch { }
        }

        internal void UpdateSmasherUtilityButtonV169()
        {
            if (starterEssentialsBtn == null) return;
            if (activePage == AppPage.Smash)
            {
                starterEssentialsBtn.Content = SmashStarterKitDetectV169.UtilityLabel;
                starterEssentialsBtn.ToolTip = "Smasher Essentials Kit: install missing Smash essentials (Ozone, ARCropolis, NRO Hook, Param Hook, Smashline) and optional add-ons. Always available.";
                starterEssentialsBtn.Visibility = Visibility.Visible;
            }
            else if (Equals(starterEssentialsBtn.Content, SmashStarterKitDetectV169.UtilityLabel))
            {
                starterEssentialsBtn.Content = "Starter Essentials\u2026";
                starterEssentialsBtn.ToolTip = "Install missing essentials (Atmosph\u00e8re, Hekate, sys-patch, ftpsrv, nx-ovlloader, Ultrahand, SwitchUpdater.ovl) on a blank, stock or partially modded SD card.";
            }
        }
    }
}
