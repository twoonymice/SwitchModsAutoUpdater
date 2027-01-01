// v2.2.13 (Eric): Deep Scan file size limit sliders in Settings (Appearance & QoL tab).
// Emulator Mode shows only the SD card / USB slider, because Wi-Fi does not apply there.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class SettingsWindow
    {
        Slider sdUsbLimitSliderV2213, wifiLimitSliderV2213;
        TextBlock sdUsbLimitValV2213, wifiLimitValV2213;
        int sdUsbLimitSavedV2213, wifiLimitSavedV2213;
        bool limitsReadyV2213;
        CheckBox sdUsbAutoV2218, wifiAutoV2218;   // v2.2.18
        bool autoSyncV2218;

        public Slider SdUsbLimitSliderForTestV2213 { get { return sdUsbLimitSliderV2213; } }
        public Slider WifiLimitSliderForTestV2213 { get { return wifiLimitSliderV2213; } }

        void AddDeepScanLimitsV2213(StackPanel sp)
        {
            sdUsbLimitSavedV2213 = FileReadLimitV2213.SdUsbMb;
            wifiLimitSavedV2213 = FileReadLimitV2213.WifiMb;
            sp.Children.Add(H("Deep Scan file size limits", 18));
            sp.Children.Add(new TextBlock
            {
                Text = "Deep Scan compares your installed mod files with the files on GameBanana. These limits set how large a file it will read to compare. Files over the limit are compared by size only.",
                Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4)
            });

            sdUsbLimitSliderV2213 = new Slider
            {
                Minimum = FileReadLimitV2213.MinSdUsbMb, Maximum = FileReadLimitV2213.MaxSdUsbMb + 1,
                Value = FileReadLimitV2213.SdUsbSliderFromMb(sdUsbLimitSavedV2213),
                Width = 260, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 10,
                VerticalAlignment = VerticalAlignment.Center, Tag = "SettingsSdUsbLimitSliderV2213"
            };
            sdUsbLimitValV2213 = ValueLabelV2213("SettingsSdUsbLimitValueV2213");
            sp.Children.Add(LimitBlockV2213("SD card / USB limit", sdUsbLimitSliderV2213, sdUsbLimitValV2213,
                FileReadLimitV2213.SdUsbExplainer, FileReadLimitV2213.SdUsbDetails, "SettingsSdUsbLimitHelpV2213", "SettingsSdUsbLimitDetailsV2213"));
            sdUsbLimitSliderV2213.ValueChanged += delegate { UpdateLimitLabelsV2213(); };
            sdUsbAutoV2218 = AutoToggleV2218("SettingsSdUsbLimitAutoV2218", !AutoLimitsV2218.SdUsbUserSet);
            sp.Children.Add(sdUsbAutoV2218);
            sdUsbLimitSliderV2213.ValueChanged += delegate { if (limitsReadyV2213 && !autoSyncV2218 && sdUsbAutoV2218 != null) sdUsbAutoV2218.IsChecked = false; };

            if (!EmulatorModeV200.On)
            {
                wifiLimitSliderV2213 = new Slider
                {
                    Minimum = FileReadLimitV2213.MinWifiMb, Maximum = FileReadLimitV2213.MaxWifiMb,
                    Value = wifiLimitSavedV2213,
                    Width = 260, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 5,
                    VerticalAlignment = VerticalAlignment.Center, Tag = "SettingsWifiLimitSliderV2213"
                };
                wifiLimitValV2213 = ValueLabelV2213("SettingsWifiLimitValueV2213");
                sp.Children.Add(LimitBlockV2213("Wi-Fi (FTP) limit", wifiLimitSliderV2213, wifiLimitValV2213,
                    FileReadLimitV2213.WifiExplainer, FileReadLimitV2213.WifiDetails, "SettingsWifiLimitHelpV2213", "SettingsWifiLimitDetailsV2213"));
                wifiLimitSliderV2213.ValueChanged += delegate { UpdateLimitLabelsV2213(); };
                wifiAutoV2218 = AutoToggleV2218("SettingsWifiLimitAutoV2218", !AutoLimitsV2218.WifiUserSet);
                sp.Children.Add(wifiAutoV2218);
                wifiLimitSliderV2213.ValueChanged += delegate { if (limitsReadyV2213 && !autoSyncV2218 && wifiAutoV2218 != null) wifiAutoV2218.IsChecked = false; };
            }
            var dlInfo = new TextBlock
            {
                Text = "GameBanana download cap: " + AutoLimitsV2218.DownloadCapLabel() + ". Big archive downloads only run when they could still change the result.",
                Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Tag = "SettingsDownloadCapV2218"
            };
            sp.Children.Add(dlInfo);
            limitsReadyV2213 = true;
            UpdateLimitLabelsV2213();
        }


        CheckBox AutoToggleV2218(string tag, bool on)
        {
            var cb = new CheckBox
            {
                Content = "Auto (based on your speed)", IsChecked = on, Foreground = Fg, Margin = new Thickness(0, 2, 0, 0), Tag = tag,
                ToolTip = "Sets this default from your measured transfer speed so a Deep Scan stays within about 120 seconds. Moving the slider turns Auto off."
            };
            cb.Checked += delegate { ApplyAutoV2218(cb); };
            return cb;
        }

        void ApplyAutoV2218(CheckBox cb)
        {
            if (!limitsReadyV2213) return;
            autoSyncV2218 = true;
            try
            {
                if (cb == sdUsbAutoV2218 && sdUsbLimitSliderV2213 != null)
                {
                    AutoLimitsV2218.SdUsbUserSet = false;
                    sdUsbLimitSliderV2213.Value = FileReadLimitV2213.SdUsbSliderFromMb(AutoLimitsV2218.AutoSdUsbMb());
                }
                if (cb == wifiAutoV2218 && wifiLimitSliderV2213 != null)
                {
                    AutoLimitsV2218.WifiUserSet = false;
                    wifiLimitSliderV2213.Value = AutoLimitsV2218.AutoWifiMb();
                }
            }
            finally { autoSyncV2218 = false; }
            UpdateLimitLabelsV2213();
        }

        TextBlock ValueLabelV2213(string tag)
        {
            return new TextBlock { Foreground = Fg, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MinWidth = 70, Tag = tag };
        }

        UIElement LimitBlockV2213(string title, Slider slider, TextBlock value, string explainer, string details, string helpTag, string detailsTag)
        {
            var box = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
            box.Children.Add(new TextBlock { Text = title, Foreground = Fg, Margin = new Thickness(0, 4, 0, 2) });
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(slider);
            row.Children.Add(value);
            var help = new Button
            {
                Content = "?", Width = 24, Height = 24, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, Tag = helpTag, ToolTip = "Why is there a limit?"
            };
            var detail = new TextBlock
            {
                Text = details, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2),
                Visibility = Visibility.Collapsed, Tag = detailsTag
            };
            help.Click += delegate { detail.Visibility = detail.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; };
            row.Children.Add(help);
            box.Children.Add(row);
            box.Children.Add(new TextBlock { Text = explainer, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            box.Children.Add(detail);
            return box;
        }

        void UpdateLimitLabelsV2213()
        {
            if (sdUsbLimitValV2213 != null && sdUsbLimitSliderV2213 != null)
                sdUsbLimitValV2213.Text = FileReadLimitV2213.Label(FileReadLimitV2213.SdUsbMbFromSlider(sdUsbLimitSliderV2213.Value));
            if (wifiLimitValV2213 != null && wifiLimitSliderV2213 != null)
                wifiLimitValV2213.Text = FileReadLimitV2213.Label(FileReadLimitV2213.ClampWifi(wifiLimitSliderV2213.Value));
        }

        void SaveDeepScanLimitsV2213()
        {
            if (!limitsReadyV2213) return;
            if (sdUsbLimitSliderV2213 != null)
            {
                int v = FileReadLimitV2213.SdUsbMbFromSlider(sdUsbLimitSliderV2213.Value);
                bool auto = sdUsbAutoV2218 != null && sdUsbAutoV2218.IsChecked == true;
                AutoLimitsV2218.SdUsbUserSet = !auto;
                if (!auto) FileReadLimitV2213.SdUsbMb = v;
            }
            if (wifiLimitSliderV2213 != null)
            {
                int v = FileReadLimitV2213.WifiMb = wifiLimitSliderV2213 != null ? FileReadLimitV2213.ClampWifi(wifiLimitSliderV2213.Value) : FileReadLimitV2213.DefaultWifiMb;
                bool auto = wifiAutoV2218 != null && wifiAutoV2218.IsChecked == true;
                AutoLimitsV2218.WifiUserSet = !auto;
                if (!auto) FileReadLimitV2213.WifiMb = v;
            }
        }
    
        // v2.2.23 (Eric): two independent settings, both ON unless the user turns them off.
        CheckBox includeDisabledLinkingV2223, updateDisabledTooV2223;

        void AddDisabledModSettingsV2223(StackPanel sp)
        {
            sp.Children.Add(H("Disabled mods", 18));
            includeDisabledLinkingV2223 = new CheckBox
            {
                Content = "Include disabled mods in linking",
                IsChecked = DisabledModsV2223.IncludeInLinking,
                Foreground = Fg,
                Margin = new Thickness(0, 4, 0, 2),
                Tag = "SettingsIncludeDisabledLinkingV2223"
            };
            sp.Children.Add(includeDisabledLinkingV2223);
            sp.Children.Add(new TextBlock
            {
                Text = "On by default. Link Sources and Deep Scan also cover mods in ultimate/disabled_mods and plugins in skyline/plugins/temporarily disabled. They stay disabled.",
                Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 4)
            });
            updateDisabledTooV2223 = new CheckBox
            {
                Content = "Update disabled mods too",
                IsChecked = DisabledModsV2223.UpdateDisabledToo,
                Foreground = Fg,
                Margin = new Thickness(0, 4, 0, 2),
                Tag = "SettingsUpdateDisabledTooV2223"
            };
            sp.Children.Add(updateDisabledTooV2223);
            sp.Children.Add(new TextBlock
            {
                Text = "On by default. Update All, bulk updates, and single updates also update linked disabled mods and plugins in place, keeping the disabled folder and the exact file name. Turn this off to update only enabled mods and plugins.",
                Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 4)
            });
        }

        CheckBox verifyFilesAfterCheckV2223;

        void AddVerifyFilesSettingV2223(StackPanel sp)
        {
            verifyFilesAfterCheckV2223 = new CheckBox
            {
                Content = "Verify files after Check for Updates",
                IsChecked = UiPrefsV166.ReadBoolPublicV2223("verify_files_after_check", false),
                Foreground = Fg,
                Margin = new Thickness(0, 6, 0, 2),
                Tag = "SettingsVerifyFilesAfterCheckV2223"
            };
            sp.Children.Add(verifyFilesAfterCheckV2223);
            sp.Children.Add(new TextBlock
            {
                Text = "Off by default. After Check for Updates on the Switch page, compare linked homebrew, sysmodules, overlays and Skyline plugins with the official GitHub release for the installed version. Read-only.",
                Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 4)
            });
        }

        void SaveDisabledModSettingsV2223()
        {
            if (includeDisabledLinkingV2223 != null) DisabledModsV2223.IncludeInLinking = includeDisabledLinkingV2223.IsChecked == true;
            if (updateDisabledTooV2223 != null) DisabledModsV2223.UpdateDisabledToo = updateDisabledTooV2223.IsChecked == true;
            if (verifyFilesAfterCheckV2223 != null) UiPrefsV166.WriteBoolPublicV2223("verify_files_after_check", verifyFilesAfterCheckV2223.IsChecked == true);
        }

}
}
