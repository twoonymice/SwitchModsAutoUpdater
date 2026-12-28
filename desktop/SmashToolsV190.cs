// v1.9.0: direct Smash tool buttons on the Smash page utility bar, plus helpers for the stage and music managers.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string FighterSlotsLabelV190 = "Fighter Slots (c00–c07+)";
        public const string StageManagerLabelV190 = "Stage Mod Manager";
        public const string MusicTracksLabelV190 = "Smash Music Tracks";
        public const string WifiSafeLabelV190 = "Wi-Fi Safe Mode";

        Border smashToolsPanelV190;
        WrapPanel smashToolsRowV190;
        readonly List<Button> smashToolButtonsV190 = new List<Button>();
        public Border SmashToolsPanelForTestV190 { get { return smashToolsPanelV190; } }
        public WrapPanel SmashToolsRowForTestV190 { get { return smashToolsRowV190; } }
        public List<Button> SmashToolButtonsForTestV190 { get { return smashToolButtonsV190; } }
        public Action StageRefreshForTestV190, MusicRefreshForTestV190;
        public string LastSmashToolNoticeForTestV190 = "";

        Border BuildSmashToolsPanelV190()
        {
            smashToolsRowV190 = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock { Text = "Smash Tools:", Foreground = UtilityPanelV189.Text, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 6, 2) };
            smashToolsRowV190.Children.Add(label);
            AddSmashToolButtonV190(FighterSlotsLabelV190, "SmashToolFighterSlotsV190", "See which mods use each fighter costume slot and move them between slots.", BuildFighterSlotsDialogV1514);
            AddSmashToolButtonV190(StageManagerLabelV190, "SmashToolStageManagerV190", "Browse, toggle and swap your Smash stage mods.", BuildStageManagerDialogV160);
            AddSmashToolButtonV190(MusicTracksLabelV190, "SmashToolMusicTracksV190", "Browse, preview and manage your Smash music mods.", BuildMusicDialogV1514);
            AddSmashToolButtonV190(WifiSafeLabelV190, "SmashToolWifiSafeV190", "Turn Wi-Fi Safe Mode on or off for your Smash mods.", BuildWifiSafeDialogV1514);
            smashToolsPanelV190 = UtilityPanelV189.Make(smashToolsRowV190, "SmashToolsPanelV190");
            smashToolsPanelV190.Padding = new Thickness(8, 1, 6, 1);
            smashToolsPanelV190.Margin = new Thickness(0, 0, 8, ToolbarRowGapV1424);
            SyncSmashToolsPanelV190();
            return smashToolsPanelV190;
        }

        void AddSmashToolButtonV190(string text, string tag, string tip, Func<Window> build)
        {
            var b = MakeButton(text, false, (s, e) => OpenSmashToolV190(text, build));
            b.Tag = tag;
            b.ToolTip = tip + " Needs the Switch SD card connected.";
            b.FontSize = 11.5;
            b.Padding = new Thickness(8, 3, 8, 3);
            b.Height = 26;
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Margin = new Thickness(2, 2, 2, 2);
            if (newWorkspaceBtnV1429 != null)
            {
                b.Background = newWorkspaceBtnV1429.Background;
                b.BorderBrush = newWorkspaceBtnV1429.BorderBrush;
                b.Foreground = newWorkspaceBtnV1429.Foreground;
            }
            smashToolButtonsV190.Add(b);
            smashToolsRowV190.Children.Add(b);
        }

        void SyncSmashToolsPanelV190()
        {
            if (smashToolsPanelV190 == null) return;
            smashToolsPanelV190.Visibility = activePage == AppPage.Smash ? Visibility.Visible : Visibility.Collapsed;
        }

        void OpenSmashToolV190(string text, Func<Window> build)
        {
            try
            {
                if (ToolSdRootV1514().Length == 0)
                {
                    string msg = text + " needs the Switch SD card connected to this PC. Wi-Fi FTP is read-only for this tool.";
                    LastSmashToolNoticeForTestV190 = msg;
                    AppendLog(msg);
                    if (!isTestMode && !Program.SelfTestRunV1422) MessageBox.Show(this, msg, text, MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                ShowToolWindowV1514(build());
            }
            catch (Exception ex) { AppendLog("Could not open " + text + ": " + ex.Message); }
        }

        // Linked GameBanana / GitHub pages of the scanned Smash mods, by mod folder.
        Dictionary<string, string> StageSourceUrlsV190()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var rows = smashRows.Count > 0 ? smashRows : (activePage == AppPage.Smash ? allRows : smashRows);
                foreach (var r in rows)
                {
                    if (r == null || !r.IsCosmeticMod) continue;
                    string folder = ModConflictDetector.ExtractModFolderName(r);
                    if (string.IsNullOrEmpty(folder) || map.ContainsKey(folder)) continue;
                    string url = SourceUrlV1780(r);
                    if (!string.IsNullOrEmpty(url)) map[folder] = url;
                }
            }
            catch { }
            return map;
        }

        static Border MakeDisabledBadgeV190()
        {
            return new Border
            {
                Tag = "MusicTrackDisabledBadgeV190",
                Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x3F, 0x4B)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 0, 5, 1),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "This music mod is turned off in the current ARCropolis workspace.",
                Child = new TextBlock { Text = "Disabled", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xD1, 0xD5, 0xDB)) }
            };
        }
    }
}
