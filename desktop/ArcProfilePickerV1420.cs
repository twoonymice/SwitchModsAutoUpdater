// v1.4.20: ARCropolis Profile/Workspace dropdown on the Smash Mods toolbar. Conflicts are evaluated against ONE
// ARCropolis profile + workspace (default: newest profile's active workspace), never a union of all profiles.
// Switching the selection re-reads only the small ARCropolis config files and recalculates conflicts in memory
// from the cached mod file index (no full rescan). The choice is saved in ui_prefs.json.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class ArcProfilePrefsV1420
    {
        public static string Path_ { get { return EmulatorModeV200.StatePath("arc_prefs.json", Path.Combine(Program.BaseDir ?? ".", "ui_prefs.json")); } }

        public static string EscapeForJsonV1420(string s) { var sb = new StringBuilder(); foreach (char ch in s ?? "") { if (ch == (char)92 || ch == (char)34) sb.Append((char)92); sb.Append(ch); } return sb.ToString(); }

        public static string Load()
        {
            try
            {
                if (!File.Exists(Path_)) return "";
                var m = Regex.Match(File.ReadAllText(Path_), "\"arc_profile_workspace\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                return m.Success ? m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\") : "";
            }
            catch { return ""; }
        }

        public static void Save(string key)
        {
            try
            {
                string json = File.Exists(Path_) ? File.ReadAllText(Path_) : "";
                string esc = (key ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
                string pair = "\"arc_profile_workspace\": \"" + esc + "\"";
                if (Regex.IsMatch(json, "\"arc_profile_workspace\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\""))
                    json = Regex.Replace(json, "\"arc_profile_workspace\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"", pair);
                else
                {
                    int close = json.LastIndexOf('}');
                    if (close < 0) json = "{\r\n  " + pair + "\r\n}\r\n";
                    else
                    {
                        string before = json.Substring(0, close).TrimEnd();
                        bool empty = before.EndsWith("{");
                        json = before + (empty ? "" : ",") + "\r\n  " + pair + "\r\n}\r\n";
                    }
                }
                File.WriteAllText(Path_, json, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    public partial class MainWindow
    {
        ComboBox arcProfileBoxV1420;
        TextBlock arcProfileLabelV1420;
        bool arcProfileFillingV1420 = false;
        bool arcPrefLoadedV1420 = false;
        public int ArcProfileRecalcCountForTest = 0;

        void SetupArcProfilePickerV1420(Panel bar)
        {
            if (bar == null || arcProfileBoxV1420 != null) return;
            if (!arcPrefLoadedV1420)
            {
                arcPrefLoadedV1420 = true;
                string saved = ArcProfilePrefsV1420.Load();
                ArcPresetReader.SelectedChoiceKey = string.IsNullOrEmpty(saved) ? null : saved;
            }
            arcProfileLabelV1420 = new TextBlock { Text = "ARCropolis:", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0), Visibility = Visibility.Collapsed };
            arcProfileBoxV1420 = new ComboBox
            {
                MinWidth = 150, MaxWidth = 260, Height = 26, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x33)), Foreground = Fg,
                ToolTip = "ARCropolis profile + workspace used to decide which Smash mods are enabled for conflict detection. Default: the most recently modified profile's active workspace."
            };
            ComboThemeV1424.ApplyToCombo(arcProfileBoxV1420);   // v1.4.24: full dark template (closed box + popup), not only item containers
            arcProfileBoxV1420.SelectionChanged += (s, e) =>
            {
                if (arcProfileFillingV1420) return;
                var c = arcProfileBoxV1420.SelectedItem as ArcWorkspaceChoice;
                if (c == null) return;
                SelectArcProfileV1426(c.Key, true);   // v1.4.26: instant from cache / async otherwise, never blocks the UI thread
            };
            BuildNewWorkspaceButtonV1429();   // v1.4.29: + New Workspace right beside the ARCropolis dropdown
            arcPresetStatusV1426 = new TextBlock { Text = "", Foreground = Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0), Visibility = Visibility.Collapsed };   // v1.4.26
            bar.Children.Add(BuildArcGroupPanelV189());   // v1.8.9: grouped ARCropolis controls
        }

        void UpdateArcProfilePickerVisibilityV1420()
        {
            if (arcProfileBoxV1420 == null) return;
            bool smash = activePage == AppPage.Smash;
            RefreshArcProfileChoicesV1420();
            bool show = smash && arcProfileBoxV1420.Items.Count > 1;
            arcProfileBoxV1420.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            arcProfileLabelV1420.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            UpdateNewWorkspaceButtonVisibilityV1429();   // v1.4.29
            UpdateOfflineDisabledControlsV1510();   // v1.5.10
            SyncArcGroupPanelV189();
        }

        public void RefreshArcProfileChoicesV1420()
        {
            if (arcProfileBoxV1420 == null) return;
            var choices = ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>();
            arcProfileFillingV1420 = true;
            try
            {
                arcProfileBoxV1420.Items.Clear();
                foreach (var c in choices.OrderBy(c => c.UserNumberV202 <= 0 ? 999 : c.UserNumberV202).ThenBy(c => UserNamesV202.UidKeyV202(c.Dir), StringComparer.OrdinalIgnoreCase).ThenBy(c => c.IsActiveWorkspace ? 0 : 1).ThenBy(c => c.Workspace, StringComparer.OrdinalIgnoreCase))   // v2.0.2: User 1, User 2, ... order
                    arcProfileBoxV1420.Items.Add(c);
                // v1.4.24: always select something when choices exist (saved choice if still present, else the
                // newest profile's active workspace), so the closed dropdown is never blank.
                var list = arcProfileBoxV1420.Items.OfType<ArcWorkspaceChoice>().ToList();
                // v1.4.29: an explicit user/app selection wins over the last applied key, so the closed dropdown
                // always shows the workspace that is actually selected (e.g. right after creating a workspace).
                string sel = ArcPresetReader.LastSelectedKey;
                if (!string.IsNullOrEmpty(ArcPresetReader.SelectedChoiceKey) && list.Any(c => c.Key == ArcPresetReader.SelectedChoiceKey)) sel = ArcPresetReader.SelectedChoiceKey;
                var chosen = list.FirstOrDefault(c => !string.IsNullOrEmpty(sel) && c.Key == sel);
                if (chosen == null) chosen = ArcPresetReader.PickChoice(list, ArcPresetReader.SelectedChoiceKey);
                bool autoDefault = string.IsNullOrEmpty(ArcPresetReader.SelectedChoiceKey) || !list.Any(c => c.Key == ArcPresetReader.SelectedChoiceKey);
                var latest = autoDefault ? ArcPresetReader.PickChoice(list, null) : null;
                foreach (var c in list) c.IsLatestDefaultV1424 = latest != null && c == latest;
                if (chosen != null)
                {
                    arcProfileBoxV1420.SelectedItem = chosen;
                    ArcPresetReader.LastSelectedKey = chosen.Key;
                }
                else if (list.Count > 0) arcProfileBoxV1420.SelectedIndex = 0;
            }
            finally { arcProfileFillingV1420 = false; }
        }

        // Re-evaluates ARCropolis enabled/disabled state for the chosen profile/workspace and recalculates conflicts
        // from the cached index (no mod file rescan). key null/"" = automatic newest profile.
        public void SelectArcProfileV1420(string key, bool save)
        {
            ArcPresetReader.SelectedChoiceKey = string.IsNullOrEmpty(key) ? null : key;
            if (save) ArcProfilePrefsV1420.Save(key ?? "");
            try
            {
                var fs = ArcPresetReader.LastFs;
                if (fs != null && ModConflictDetector.Cache.HasData)
                {
                    var snap = ModConflictDetector.Cache.Snapshot();
                    ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, snap.Keys);
                    var updated = ModConflictDetector.ComputeFromIndex(snap);
                    ModConflictDetector.ApplyToRows(smashRows, updated);
                    if (activePage == AppPage.Smash) ModConflictDetector.ApplyToRows(allRows, updated);
                    ArcProfileRecalcCountForTest++;
                    var st = ModConflictDetector.Cache.ArcState;
                    AppendLog("ARCropolis conflicts now evaluated against " + (st != null ? st.Source : "no preset") + " (recalculated in memory, no rescan).");
                }
            }
            catch (Exception ex) { AppendLog("Could not switch ARCropolis profile/workspace: " + ex.Message); }
            RefreshArcProfileChoicesV1420();
            QueueProfileSyncV190();   // v1.9.0
            PublishFromMainV2121("workspace");   // v2.1.21
        }

        public ComboBox ArcProfileBoxForTest { get { return arcProfileBoxV1420; } }
    }
}
