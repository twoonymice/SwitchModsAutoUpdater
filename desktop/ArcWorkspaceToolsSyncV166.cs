// v1.6.6: Unified ARCropolis Profile / Workspace sync & selector dropdown across Smash tools
// (Fighter Slots, Smash Music Tracks, Smash Stage Mod Manager, Wi-Fi Safe Mode, Mod Conflict Detector).
// Strictly evaluates enabled mods from the active ARCropolis preset (0 hashes = 0 enabled mods, NEVER falls back to all mods).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class ArcToolWorkspaceSyncV166
    {
        public static event Action<string> WorkspaceChanged;

        public static void NotifyWorkspaceChanged(string key)
        {
            var h = WorkspaceChanged;
            if (h != null) { try { h(key ?? ""); } catch { } }
        }

        // Evaluates enabled mod folder names under ultimate/mods for the specified ARCropolis choiceKey (null = active choice).
        // When an ARCropolis preset exists (even with 0 enabled hashes!), ONLY folders matching those hashes are enabled.
        // Falls back to all non-dot folders in ultimate/mods ONLY when no ARCropolis preset file exists at all.
        public static HashSet<string> EvaluateEnabledModNames(string root, string choiceKey, out List<ArcWorkspaceChoice> choices, out ArcWorkspaceChoice activeChoice, out bool hasPreset)
        {
            choices = new List<ArcWorkspaceChoice>();
            activeChoice = null;
            hasPreset = false;
            var enabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return enabled;

            string modsDir = Path.Combine(root, "ultimate", "mods");
            if (!Directory.Exists(modsDir)) return enabled;
            var folders = Directory.GetDirectories(modsDir).Select(Path.GetFileName).Where(n => !string.IsNullOrEmpty(n)).ToList();

            try
            {
                var fs = new LocalSdFs(root);
                choices = ArcPresetReader.ListChoices(fs) ?? new List<ArcWorkspaceChoice>();
                string keyToUse = choiceKey ?? ArcPresetReader.SelectedChoiceKey;
                activeChoice = ArcPresetReader.PickChoice(choices, keyToUse);
                if (activeChoice != null && activeChoice.HasPresetFile && !activeChoice.Legacy)
                {
                    hasPreset = true;
                    var hashes = new HashSet<ulong>(activeChoice.Hashes);
                    foreach (var f in folders)
                    {
                        if (f.StartsWith(".", StringComparison.Ordinal)) continue;
                        if (hashes.Contains(ArcPresetReader.Hash40("sd:/ultimate/mods/" + f))
                            || hashes.Contains(ArcPresetReader.Hash40("sd:/ultimate/mods/" + f + "/"))
                            || hashes.Contains(ArcPresetReader.Hash40("ultimate/mods/" + f)))
                        {
                            enabled.Add(f);
                        }
                    }
                    return enabled;
                }
            }
            catch { }

            // No ARCropolis preset file found: fall back to all non-dot folders in ultimate/mods
            foreach (var f in folders)
                if (!f.StartsWith(".", StringComparison.Ordinal)) enabled.Add(f);
            return enabled;
        }

        public static List<string> EvaluateEnabledModDirs(string root, string choiceKey = null)
        {
            List<ArcWorkspaceChoice> ch; ArcWorkspaceChoice act; bool hp;
            var names = EvaluateEnabledModNames(root, choiceKey, out ch, out act, out hp);
            string modsDir = Path.Combine(root ?? "", "ultimate", "mods");
            if (!Directory.Exists(modsDir)) return new List<string>();
            return Directory.GetDirectories(modsDir)
                .Where(d => names.Contains(Path.GetFileName(d)))
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public partial class MainWindow
    {
        // Builds a compact live-synced ARCropolis Profile / Workspace dropdown bar for Smash tool dialogs.
        internal StackPanel BuildArcWorkspaceBarV166(Window ownerDialog, string root, Action<string> onChanged, out ComboBox comboOut)
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 4), Tag = "ArcWorkspaceBarV166" };
            bar.Children.Add(ToolTextV1514("ARCropolis Profile:", 12.5, Brushes.LightGray));
            var combo = new ComboBox { Width = 260, Margin = new Thickness(6, 0, 0, 0), Tag = "ArcWorkspaceComboV166" };
            
            bar.Children.Add(combo);
            comboOut = combo;

            bool filling = false;
            Action populate = () =>
            {
                filling = true;
                try
                {
                    combo.Items.Clear();
                    if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    {
                        combo.Items.Add(new ComboBoxItem { Content = "(no SD connected)", Tag = "", IsEnabled = false });
                        combo.SelectedIndex = 0;
                        return;
                    }
                    var fs = new LocalSdFs(root);
                    var choices = ArcPresetReader.ListChoices(fs) ?? new List<ArcWorkspaceChoice>();
                    if (choices.Count == 0)
                    {
                        combo.Items.Add(new ComboBoxItem { Content = "(no ARCropolis profile found)", Tag = "" });
                        combo.SelectedIndex = 0;
                        return;
                    }
                    var pick = ArcPresetReader.PickChoice(choices, ArcPresetReader.SelectedChoiceKey);
                    int selIdx = 0;
                    for (int i = 0; i < choices.Count; i++)
                    {
                        var c = choices[i];
                        combo.Items.Add(new ComboBoxItem { Content = c.Label, Tag = c.Key });
                        if (pick != null && c.Key == pick.Key) selIdx = i;
                    }
                    combo.SelectedIndex = selIdx;
                }
                catch { }
                finally { filling = false; }
            };

            populate();

            combo.SelectionChanged += (s, e) =>
            {
                if (filling) return;
                var ci = combo.SelectedItem as ComboBoxItem;
                string key = ci != null ? Convert.ToString(ci.Tag) : "";
                if (string.IsNullOrEmpty(key)) return;
                ArcPresetReader.SelectedChoiceKey = key;
                try { SelectArcProfileV1420(key, true); } catch { }
                ArcToolWorkspaceSyncV166.NotifyWorkspaceChanged(key);
                if (onChanged != null) onChanged(key);
            };

            Action<string> extHandler = key =>
            {
                if (ownerDialog == null || !ownerDialog.IsLoaded) return;
                ownerDialog.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (filling) return;
                    filling = true;
                    try
                    {
                        for (int i = 0; i < combo.Items.Count; i++)
                        {
                            var ci = combo.Items[i] as ComboBoxItem;
                            if (ci != null && Convert.ToString(ci.Tag) == key) { combo.SelectedIndex = i; break; }
                        }
                    }
                    finally { filling = false; }
                    if (onChanged != null) onChanged(key);
                }));
            };
            ArcToolWorkspaceSyncV166.WorkspaceChanged += extHandler;
            if (ownerDialog != null)
                ownerDialog.Closed += (s, e) => { try { ArcToolWorkspaceSyncV166.WorkspaceChanged -= extHandler; } catch { } };

            return bar;
        }
    }
}
