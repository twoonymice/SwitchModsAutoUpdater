// v2.1.7 (Eric): Stage Mod Manager and Music Mod Manager use the same effective enabled state as the main Smash Mods list:
// ultimate/disabled_mods folders are disabled, and when an ARCropolis workspace preset drives the selected profile/workspace,
// mods in ultimate/mods are enabled only if their hash40 is listed in that preset. Enable / Disable edits that preset
// (same rules as the main list toggle) when workspace mode is active, otherwise moves between mods and disabled_mods.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public sealed class WorkspaceStateV217
    {
        public bool HasPreset;
        public string Label = "Folder Mode";
        public string PresetPath = "";
        public HashSet<ulong> Hashes = new HashSet<ulong>();

        // v2.1.17 (Eric): fired whenever any manager (Sounds Manager or main list) toggles a mod's enabled state.
        public static event Action<string> WorkspaceToggledV2117;

        public static string EffectiveChoiceKeyV2117(string choiceKey)
        {
            if (!string.IsNullOrEmpty(choiceKey)) return choiceKey;
            if (!string.IsNullOrEmpty(ArcPresetReader.SelectedChoiceKey)) return ArcPresetReader.SelectedChoiceKey;
            if (!string.IsNullOrEmpty(ArcPresetReader.LastSelectedKey)) return ArcPresetReader.LastSelectedKey;
            return null;
        }

        public static WorkspaceStateV217 Read(string root, string choiceKey)
        {
            var scopeV2123 = SoundsScanCacheV2123.Scope;
            if (scopeV2123 != null && scopeV2123.Workspace != null && string.IsNullOrEmpty(choiceKey) && string.Equals(scopeV2123.Root, root, StringComparison.OrdinalIgnoreCase)) return scopeV2123.Workspace;
            var ws = new WorkspaceStateV217();
            try
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return ws;
                var fs = new LocalSdFs(root);
                var choices = ArcPresetReader.ListChoices(fs) ?? new List<ArcWorkspaceChoice>();
                string effKey = EffectiveChoiceKeyV2117(choiceKey);
                ArcWorkspaceChoice pick = null;
                if (string.IsNullOrEmpty(effKey))
                {
                    var active = ArcPresetToggleV1422.ActiveState();
                    if (active != null && !string.IsNullOrEmpty(active.PresetRelV1422))
                    {
                        string wantRel = active.PresetRelV1422.Replace('\\', '/');
                        pick = choices.FirstOrDefault(c => string.Equals(((c.Dir ?? "") + "/" + (string.IsNullOrEmpty(c.PresetFile) ? "presets" : c.PresetFile)).Replace('\\', '/'), wantRel, StringComparison.OrdinalIgnoreCase));
                    }
                }
                if (pick == null) pick = ArcPresetReader.PickChoice(choices, effKey);
                if (pick != null && pick.HasPresetFile && !pick.Legacy)
                {
                    ws.HasPreset = true;
                    ws.Hashes = new HashSet<ulong>(pick.Hashes);
                    ws.Label = "Workspace: " + (string.IsNullOrEmpty(pick.Workspace) ? pick.Label : pick.Workspace);
                    ws.PresetPath = Path.Combine(root, (pick.Dir + "/" + (string.IsNullOrEmpty(pick.PresetFile) ? "presets" : pick.PresetFile)).Replace('/', '\\'));
                }
                else if (pick != null && pick.Legacy) ws.Label = "Folder Mode (ARCropolis legacy discovery)";
            }
            catch { }
            return ws;
        }

        static bool Listed(HashSet<ulong> h, string folder)
        {
            return h.Contains(ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder))
                || h.Contains(ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder + "/"))
                || h.Contains(ArcPresetReader.Hash40("ultimate/mods/" + folder));
        }

        public bool IsEnabled(string modPath)
        {
            if (string.IsNullOrEmpty(modPath)) return false;
            string parent = Path.GetFileName(Path.GetDirectoryName(modPath.TrimEnd('\\', '/')) ?? "");
            if (!string.Equals(parent, "mods", StringComparison.OrdinalIgnoreCase)) return false;
            string name = Path.GetFileName(modPath.TrimEnd('\\', '/'));
            if (name.StartsWith(".", StringComparison.Ordinal)) return false;
            if (!HasPreset) return true;
            return Listed(Hashes, name);
        }

        public string HeaderText { get { return HasPreset ? Label : Label; } }

        // Returns a status message.
        public static string Toggle(string root, string modPath, string modName, bool currentlyEnabled, string choiceKey)
        {
            var ws = Read(root, choiceKey);
            bool inDisabledFolder = false;
            try
            {
                string parent = Path.GetFileName(Path.GetDirectoryName((modPath ?? "").TrimEnd('\\', '/')) ?? "");
                inDisabledFolder = string.Equals(parent, "disabled_mods", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            if (!ws.HasPreset || inDisabledFolder)
            {
                string folderMsg = StageModManagerV160.SetEnabled(new StageModEntryV160 { ModName = modName, ModPath = modPath }, !currentlyEnabled, root);
                changedV2121 = modName;
                NotifyChangedV2117(root, true);
                return folderMsg;
            }
            try
            {
                bool enable = !currentlyEnabled;
                string body = File.Exists(ws.PresetPath) ? File.ReadAllText(ws.PresetPath).TrimStart('\uFEFF') : "[]";
                var tokens = ArcPresetToggleV1422.ParseTokens(body);
                string baseFolder = modName.StartsWith(".", StringComparison.Ordinal) ? modName.TrimStart('.') : modName;
                var variants = new HashSet<ulong>();
                foreach (string f in new[] { modName, baseFolder })
                {
                    variants.Add(ArcPresetReader.Hash40("sd:/ultimate/mods/" + f) & 0xFFFFFFFFFFul);
                    variants.Add(ArcPresetReader.Hash40("sd:/ultimate/mods/" + f + "/") & 0xFFFFFFFFFFul);
                    variants.Add(ArcPresetReader.Hash40("ultimate/mods/" + f) & 0xFFFFFFFFFFul);
                }
                if (enable)
                {
                    if (!tokens.Any(t => variants.Contains(Tok(t)))) tokens.Add(ArcPresetReader.Hash40("sd:/ultimate/mods/" + baseFolder).ToString());
                }
                else tokens = tokens.Where(t => !variants.Contains(Tok(t))).ToList();
                try { File.Copy(ws.PresetPath, ws.PresetPath + ".bak", true); } catch { }
                File.WriteAllText(ws.PresetPath, ArcPresetToggleV1422.FormatPreset(tokens), new UTF8Encoding(false));
                changedV2121 = modName;
                NotifyChangedV2117(root, true);
                return (enable ? "Enabled " : "Disabled ") + modName + " in ARCropolis " + ws.Label.Replace("Workspace: ", "") + " (preset updated; mod folder not moved).";
            }
            catch (Exception ex) { return "Could not toggle " + modName + " in the ARCropolis workspace: " + ex.Message; }
        }

        // v2.1.16 (Eric): Stage / Sounds Mod Manager Enable goes through the same Conflict warning as the main mod list.
        // Disabling is unchanged. Returns the status message.
        public static string ToggleWithConflictWarningV2116(System.Windows.Window owner, string root, string modPath, string modName, bool currentlyEnabled, string choiceKey)
        {
            if (currentlyEnabled) return Toggle(root, modPath, modName, currentlyEnabled, choiceKey);
            var disableOthers = new List<string>();
            if (!ManagerConflictEnableV2116.ConfirmEnable(owner, root, modPath, modName, disableOthers))
                return "Enable of " + modName + " cancelled - nothing was changed.";
            var msgs = new List<string>();
            foreach (string other in disableOthers)
            {
                if (string.Equals(other, modName, StringComparison.OrdinalIgnoreCase)) continue;
                string otherPath = Path.Combine(root ?? "", "ultimate", "mods", other);
                msgs.Add(Toggle(root, otherPath, other, true, choiceKey));
            }
            string m = Toggle(root, modPath, modName, currentlyEnabled, choiceKey);
            if (msgs.Count > 0) m = m + " Disabled conflicting mod(s): " + string.Join(", ", disableOthers.ToArray()) + ".";
            return m;
        }

        // v2.1.17 (Eric): single shared sync path after any enable/disable toggle.
        // Refreshes ARCropolis preset caches + ModConflictDetector.Cache.ArcState and notifies all open views.
        [ThreadStatic] static string changedV2121;
        public static void NotifyChangedV2117(string root, bool rereadArcState)
        {
            string folderV2121 = changedV2121 ?? ""; changedV2121 = null;
            try
            {
                ManagerConflictCountsV2115.Clear();
                if (rereadArcState && !string.IsNullOrEmpty(root) && Directory.Exists(root))
                {
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    var fs = new LocalSdFs(root);
                    var choices = ArcPresetReader.ListChoices(fs) ?? new List<ArcWorkspaceChoice>();
                    if (choices.Count > 0)
                    {
                        ArcPresetReader.LastChoices = choices;
                        ArcPresetCacheV1426.StoreChoices(choices);
                    }
                    var mods = new List<string>();
                    string modsDir = Path.Combine(root, "ultimate", "mods");
                    if (Directory.Exists(modsDir))
                    {
                        foreach (string d in Directory.GetDirectories(modsDir))
                        {
                            string n = Path.GetFileName(d);
                            if (!string.IsNullOrEmpty(n)) mods.Add(n);
                        }
                    }
                    ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, mods);
                }
            }
            catch { }
            var h = WorkspaceToggledV2117;
            if (h != null) { try { h(root ?? ""); } catch { } }
            ModStateBusV2121.Publish(root, "toggle", false, folderV2121);   // v2.1.21
        }

        static ulong Tok(string t) { ulong v; return ulong.TryParse(t, out v) ? (v & 0xFFFFFFFFFFul) : 0; }
    }
}
