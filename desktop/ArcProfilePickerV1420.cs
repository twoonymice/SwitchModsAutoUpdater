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
        public static string Path_ { get { return Path.Combine(Program.BaseDir ?? ".", "ui_prefs.json"); } }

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
            if (statusFilterBox != null) { arcProfileBoxV1420.ItemContainerStyle = statusFilterBox.ItemContainerStyle; }
            arcProfileBoxV1420.SelectionChanged += (s, e) =>
            {
                if (arcProfileFillingV1420) return;
                var c = arcProfileBoxV1420.SelectedItem as ArcWorkspaceChoice;
                if (c == null) return;
                SelectArcProfileV1420(c.Key, true);
            };
            bar.Children.Add(arcProfileLabelV1420);
            bar.Children.Add(arcProfileBoxV1420);
        }

        void UpdateArcProfilePickerVisibilityV1420()
        {
            if (arcProfileBoxV1420 == null) return;
            bool smash = activePage == AppPage.Smash;
            RefreshArcProfileChoicesV1420();
            bool show = smash && arcProfileBoxV1420.Items.Count > 1;
            arcProfileBoxV1420.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            arcProfileLabelV1420.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        public void RefreshArcProfileChoicesV1420()
        {
            if (arcProfileBoxV1420 == null) return;
            var choices = ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>();
            arcProfileFillingV1420 = true;
            try
            {
                arcProfileBoxV1420.Items.Clear();
                foreach (var c in choices.OrderBy(c => c.ProfileRank).ThenBy(c => c.IsActiveWorkspace ? 0 : 1).ThenBy(c => c.Workspace, StringComparer.OrdinalIgnoreCase))
                    arcProfileBoxV1420.Items.Add(c);
                string sel = ArcPresetReader.LastSelectedKey;
                foreach (var o in arcProfileBoxV1420.Items) { var c = o as ArcWorkspaceChoice; if (c != null && c.Key == sel) { arcProfileBoxV1420.SelectedItem = c; break; } }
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
        }

        public ComboBox ArcProfileBoxForTest { get { return arcProfileBoxV1420; } }
    }
}
