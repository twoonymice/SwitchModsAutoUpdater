// v1.4.22: the Enable / Disable toggle of ARCropolis Smash mods (/ultimate/mods/<folder>) follows the ARCropolis
// profile + workspace selected in the "ARCropolis:" dropdown.
//  - Status: enabled iff the folder is not dot-prefixed AND hash40("sd:/ultimate/mods/<folder>") is listed in the
//    selected workspace's preset file.
//  - Disable: removes the mod's hash40 from ONLY the selected workspace's preset file (folder stays in place, so
//    other profiles / workspaces are untouched).
//  - Enable: adds the mod's hash40 back to that preset file (compact JSON array, exactly as ARCropolis writes it via
//    serde_json and as found on Eric's SD card: [h1,h2,...] with no spaces); a leading-dot folder is un-dotted.
//  - The previous preset file is backed up locally first (BackupManager, respecting the retention cap).
//  - Skyline plugins keep using skyline/plugins/temporarily disabled/. If no ARCropolis preset exists (fresh SD card)
//    or legacy discovery is on, the existing folder toggle is used unchanged.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class ArcPresetToggleV1422
    {
        public static bool Enabled = true;   // tests may switch it off

        // The ARCropolis state currently used for rows (selected profile/workspace), if a preset drives it.
        public static ArcEnabledState ActiveState()
        {
            if (!Enabled) return null;
            var st = ModConflictDetector.Cache.ArcState;
            if (st == null || !st.HasPreset || st.LegacyDiscovery || string.IsNullOrEmpty(st.PresetRelV1422)) return null;
            return st;
        }

        public static bool IsArcModsRow(ComponentRow r)
        {
            if (r == null || DisableToggle.KindOf(r) != DisableKind.Cosmetic) return false;
            string p = (r.SwitchPath ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
            return p.StartsWith("ultimate/mods/");
        }

        // Is this toggle handled by the ARCropolis preset (instead of moving folders)?
        public static bool Handles(ComponentRow r) { return ActiveState() != null && IsArcModsRow(r); }

        static ulong[] HashVariants(string folder)
        {
            return new[] {
                ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder) & 0xFFFFFFFFFFul,
                ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder + "/") & 0xFFFFFFFFFFul,
                ArcPresetReader.Hash40("ultimate/mods/" + folder) & 0xFFFFFFFFFFul
            };
        }

        // Parses the preset preserving order and original number spellings.
        public static List<string> ParseTokens(string body)
        {
            var res = new List<string>();
            foreach (Match m in Regex.Matches(body ?? "", @"\d+")) res.Add(m.Value);
            return res;
        }

        public static string FormatPreset(IEnumerable<string> tokens)
        {
            return "[" + string.Join(",", tokens.ToArray()) + "]";
        }

        static ulong TokVal(string t) { ulong v; return ulong.TryParse(t, out v) ? (v & 0xFFFFFFFFFFul) : 0; }

        public static DisableResult Run(ComponentRow r, ISwitchFs fs, IPushTarget target, Action<string> progress)
        {
            var res = new DisableResult();
            var st = ActiveState();
            if (st == null || target == null || fs == null) { res.Message = "No ARCropolis preset is active."; return res; }
            string folder = ModConflictDetector.ExtractModFolderName(r);
            if (string.IsNullOrEmpty(folder)) { res.Message = "Could not determine the mod folder for " + r.Component + "."; return res; }
            bool disable = !DisableToggle.IsDisabledRow(r);
            string verb = disable ? "disable" : "enable";
            int hb = DisableToggle.HeartbeatHook != null ? DisableToggle.HeartbeatHook(target) : PushEngine.HeartbeatState(target);
            if (hb == 1)
            {
                res.Refused = true;
                res.Message = "Could not " + verb + " " + r.Component + ": Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was changed.";
                return res;
            }
            string presetRel = st.PresetRelV1422;
            string label = string.IsNullOrEmpty(st.SelectedLabel) ? "selected workspace" : st.SelectedLabel;
            BackupManager.Begin("arc_preset_" + verb);
            string backupNote = "";
            try
            {
                string body = "[]";
                if (target.Exists(presetRel))
                {
                    var b = fs.ReadBytes(presetRel, 8 * 1024 * 1024);
                    body = b == null ? "[]" : Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
                }
                var tokens = ParseTokens(body);
                string baseFolder = folder.StartsWith(".", StringComparison.Ordinal) ? folder.TrimStart('.') : folder;
                var variants = new HashSet<ulong>(HashVariants(folder).Concat(HashVariants(baseFolder)));
                bool changed = false;
                if (disable)
                {
                    int before = tokens.Count;
                    tokens = tokens.Where(t => !variants.Contains(TokVal(t))).ToList();
                    changed = tokens.Count != before;
                }
                else
                {
                    if (!tokens.Any(t => variants.Contains(TokVal(t))))
                    {
                        tokens.Add(ArcPresetReader.Hash40("sd:/ultimate/mods/" + baseFolder).ToString());
                        changed = true;
                    }
                }
                if (changed)
                {
                    BackupManager.BeforeChange(target, presetRel);
                    string tmp = Path.GetTempFileName();
                    try
                    {
                        File.WriteAllText(tmp, FormatPreset(tokens), new UTF8Encoding(false));
                        target.Put(presetRel, tmp);
                    }
                    finally { try { File.Delete(tmp); } catch { } }
                    var check = fs.ReadBytes(presetRel, 8 * 1024 * 1024);
                    var after = ParseTokens(check == null ? "" : Encoding.UTF8.GetString(check));
                    bool ok = disable ? !after.Any(t => variants.Contains(TokVal(t))) : after.Any(t => variants.Contains(TokVal(t)));
                    if (!ok) { res.Message = "Could not " + verb + " " + r.Component + ": sd:/" + presetRel + " did not update as expected."; return res; }
                }
                // Enable: un-dot a folder that was disabled by a leading-dot rename earlier.
                if (!disable && folder.StartsWith(".", StringComparison.Ordinal) && baseFolder.Length > 0)
                {
                    string from = "ultimate/mods/" + folder, to = "ultimate/mods/" + baseFolder;
                    var ren = target as IRenameTarget;
                    if (ren != null && target.Exists(from) && !target.Exists(to)) { ren.Rename(from, to); res.NewPath = to; folder = baseFolder; }
                }
                // Refresh ARCropolis state from the Switch (fresh read, selected profile/workspace).
                ArcPresetReader.InvalidateFreshChoicesV1422();
                var mods = new List<string>();
                try { mods = fs.List(ModConflictDetector.ModsRootRel).Where(e => e != null && e.IsDir).Select(e => e.Name).ToList(); } catch { }
                ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, mods);
                try { var stc = ModConflictDetector.Cache.ArcState; if (stc != null) ArcPresetCacheV1426.UpdateFolder(stc.SelectedKey, folder, !disable); } catch { }   // v1.4.26
                res.Ok = true;
                res.NowDisabled = disable;
                res.Message = (disable ? "Disabled " : "Enabled ") + r.Component + " in ARCropolis " + label + " (" + (disable ? "removed its hash40 from" : "added its hash40 to") + " sd:/" + presetRel + "; the mod folder and other profiles/workspaces were not changed).";
                if (progress != null) progress(res.Message);
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Message = "Could not " + verb + " " + r.Component + " in ARCropolis " + label + ": " + ex.Message;
            }
            finally { backupNote = BackupManager.End(); }
            if (res.Ok && !string.IsNullOrEmpty(backupNote)) res.Message += " " + backupNote;
            return res;
        }

        public class BatchResultV1426
        {
            public bool Ok;
            public string Message = "";
            public int Changed;
            public int Writes;
            public int Backups;
            public List<string> Folders = new List<string>();
        }

        // v1.4.26: Disable All / Enable All for a category — ONE read, ONE backup, ONE write of ONLY the selected
        // profile/workspace preset file.
        public static BatchResultV1426 RunBatchV1426(IEnumerable<ComponentRow> rows, bool disable, ISwitchFs fs, IPushTarget target)
        {
            var res = new BatchResultV1426();
            var st = ActiveState();
            if (st == null || target == null || fs == null) { res.Message = "No ARCropolis preset is active."; return res; }
            string presetRel = st.PresetRelV1422;
            string label = string.IsNullOrEmpty(st.SelectedLabel) ? "selected workspace" : st.SelectedLabel;
            var folders = new List<string>();
            foreach (var r in rows ?? new ComponentRow[0])
            {
                if (!IsArcModsRow(r)) continue;
                string f = ModConflictDetector.ExtractModFolderName(r);
                if (string.IsNullOrEmpty(f)) continue;
                if (!disable && f.StartsWith(".", StringComparison.Ordinal)) { res.Message = "Leading-dot folders need individual Enable."; }
                string bf = f.TrimStart('.');
                if (bf.Length > 0 && !folders.Contains(bf)) folders.Add(bf);
            }
            res.Folders = folders;
            if (folders.Count == 0) { res.Ok = true; res.Message = "Nothing to change."; return res; }
            int hb = DisableToggle.HeartbeatHook != null ? DisableToggle.HeartbeatHook(target) : PushEngine.HeartbeatState(target);
            if (hb == 1) { res.Message = "Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was changed."; return res; }
            BackupManager.Begin("arc_preset_" + (disable ? "disable" : "enable") + "_all");
            string backupNote = "";
            try
            {
                string body = "[]";
                if (target.Exists(presetRel))
                {
                    var b = fs.ReadBytes(presetRel, 8 * 1024 * 1024);
                    body = b == null ? "[]" : Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
                }
                var tokens = ParseTokens(body);
                var allVariants = new HashSet<ulong>();
                foreach (var f in folders)
                    foreach (var v in HashVariants(f)) allVariants.Add(v);
                int changed = 0;
                if (disable)
                {
                    int before = tokens.Count;
                    tokens = tokens.Where(t => !allVariants.Contains(TokVal(t))).ToList();
                    changed = before - tokens.Count;
                }
                else
                {
                    foreach (var f in folders)
                    {
                        var vs = new HashSet<ulong>(HashVariants(f));
                        if (!tokens.Any(t => vs.Contains(TokVal(t)))) { tokens.Add(ArcPresetReader.Hash40("sd:/ultimate/mods/" + f).ToString()); changed++; }
                    }
                }
                if (changed > 0)
                {
                    BackupManager.BeforeChange(target, presetRel);
                    res.Backups = 1;
                    string tmp = Path.GetTempFileName();
                    try
                    {
                        File.WriteAllText(tmp, FormatPreset(tokens), new UTF8Encoding(false));
                        target.Put(presetRel, tmp);
                        res.Writes = 1;
                    }
                    finally { try { File.Delete(tmp); } catch { } }
                    var check = fs.ReadBytes(presetRel, 8 * 1024 * 1024);
                    var after = ParseTokens(check == null ? "" : Encoding.UTF8.GetString(check));
                    bool ok = disable ? !after.Any(t => allVariants.Contains(TokVal(t)))
                        : folders.All(f => { var vs = new HashSet<ulong>(HashVariants(f)); return after.Any(t => vs.Contains(TokVal(t))); });
                    if (!ok) { res.Message = "sd:/" + presetRel + " did not update as expected."; return res; }
                }
                res.Changed = changed;
                ArcPresetReader.InvalidateFreshChoicesV1422();
                var mods = new List<string>();
                try { mods = fs.List(ModConflictDetector.ModsRootRel).Where(e => e != null && e.IsDir).Select(e => e.Name).ToList(); } catch { }
                ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, mods);
                try
                {
                    var stc = ModConflictDetector.Cache.ArcState;
                    if (stc != null) foreach (var f in folders) ArcPresetCacheV1426.UpdateFolder(stc.SelectedKey, f, !disable);
                }
                catch { }
                res.Ok = true;
                res.Message = (disable ? "Disabled " : "Enabled ") + folders.Count + " mod(s) in ARCropolis " + label + " with one preset write (sd:/" + presetRel + "; other profiles/workspaces unchanged).";
            }
            catch (Exception ex) { res.Message = "Could not update ARCropolis " + label + ": " + ex.Message; }
            finally { backupNote = BackupManager.End(); }
            if (res.Ok && !string.IsNullOrEmpty(backupNote)) res.Message += " " + backupNote;
            return res;
        }

        // Applies the selected ARCropolis profile/workspace enabled state to Smash mod rows' toggle state.
        // Restores rows that were marked Disabled only because of a previously selected preset, BEFORE conflict labels
        // are computed, so a mod enabled in the newly selected preset is evaluated again (the disable marking runs after).
        public static void RestoreBeforeConflicts(IEnumerable<ComponentRow> rows)
        {
            if (rows == null) return;
            var st = ActiveState();
            foreach (var row in rows.Distinct())
            {
                if (row == null) continue;
                if (!row.ArcDisabledByPresetV1422 && !(row.IsDisabled && st != null && IsArcModsRow(row))) continue;
                bool stillDisabled = false;
                if (st != null && IsArcModsRow(row))
                {
                    string folder = ModConflictDetector.ExtractModFolderName(row);
                    stillDisabled = !string.IsNullOrEmpty(folder) && (folder.StartsWith(".", StringComparison.Ordinal) || st.IsDisabledInArc(folder));
                }
                if (stillDisabled) continue;
                row.ArcDisabledByPresetV1422 = false;
                row.IsDisabled = false;
                row.Installed = "Installed";
                bool linked = LinkedStatusRule.IsLinked(row);
                row.Status = linked ? "Up to date (GameBanana)" : "Installed";
                row.StatusKind = "ok";
                row.Compat = "SSBU 13.0.5 (ARCropolis)";
                row.RaiseToggleChanged();
            }
        }

        // v1.4.24: marks an ARCropolis mod disabled WITHOUT overwriting Installed / Status / Compatibility.
        // The Toggle column (Enable vs Disable) and IsDisabled carry the disabled state.
        public static void MarkDisabledKeepInfoV1424(ComponentRow row)
        {
            if (row == null) return;
            row.IsDisabled = true;
            if (string.IsNullOrEmpty(row.Installed) || row.Installed.Trim().Equals("Disabled", StringComparison.OrdinalIgnoreCase)) row.Installed = "Installed";
            string st = (row.Status ?? "").Trim();
            if (st.Length == 0 || st.Equals("Disabled", StringComparison.OrdinalIgnoreCase))
            {
                bool linked = false;
                try { linked = LinkedStatusRule.IsLinked(row); } catch { }
                row.Status = linked ? "Up to date (GameBanana)" : "Installed";
                row.StatusKind = "ok";
            }
            else if (row.StatusKind == "disabled" || row.StatusKind == "none") row.StatusKind = "ok";
            if (!string.IsNullOrEmpty(row.Compat) && row.Compat.StartsWith("Disabled", StringComparison.OrdinalIgnoreCase)) row.Compat = "SSBU 13.0.5 (ARCropolis)";
            row.RaiseToggleChanged();
        }

        // v1.4.24: ARCropolis mods in /ultimate/disabled_mods/ (legacy folder disable) also keep normal Installed/Status.
        public static bool IsArcDisabledFolderRowV1424(ComponentRow r)
        {
            if (r == null || !r.IsCosmeticMod) return false;
            string p = (r.SwitchPath ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
            return p.StartsWith("ultimate/disabled_mods/");
        }

        public static int ApplyToRows(IEnumerable<ComponentRow> rows)
        {
            var st = ActiveState();
            if (rows == null) return 0;
            int changed = 0;
            if (st == null)
            {
                foreach (var row in rows.Distinct())
                    if (IsArcDisabledFolderRowV1424(row) && ((row.Status ?? "").Trim().Equals("Disabled", StringComparison.OrdinalIgnoreCase) || (row.Installed ?? "").Equals("Disabled", StringComparison.OrdinalIgnoreCase)))
                    { row.IsDisabled = true; MarkDisabledKeepInfoV1424(row); changed++; }
                return changed;
            }
            foreach (var row in rows.Distinct())
            {
                if (!IsArcModsRow(row)) continue;
                string folder = ModConflictDetector.ExtractModFolderName(row);
                if (string.IsNullOrEmpty(folder)) continue;
                bool dis = folder.StartsWith(".", StringComparison.Ordinal) || st.IsDisabledInArc(folder);
                if (dis && !DisableToggle.IsDisabledRow(row))
                {
                    row.ArcDisabledByPresetV1422 = true;
                    MarkDisabledKeepInfoV1424(row);   // v1.4.24: Toggle shows Enable; Installed/Status/Compatibility keep their normal values
                    // v1.4.24: keep the mod's real compatibility; Status/Toggle already show it is disabled in ARCropolis.
                    if (!string.IsNullOrEmpty(row.Compat) && row.Compat.StartsWith("Disabled", StringComparison.OrdinalIgnoreCase)) row.Compat = "SSBU 13.0.5 (ARCropolis)";
                    row.RaiseToggleChanged(); changed++;
                }
                else if (dis && row.ArcDisabledByPresetV1422)
                {
                    // v1.4.24: already marked disabled by the preset — make sure Installed/Status/Compatibility stay normal.
                    if ((row.Status ?? "").Trim().Equals("Disabled", StringComparison.OrdinalIgnoreCase) || (row.Installed ?? "").Equals("Disabled", StringComparison.OrdinalIgnoreCase) || (row.Compat ?? "").StartsWith("Disabled", StringComparison.OrdinalIgnoreCase))
                    { MarkDisabledKeepInfoV1424(row); changed++; }
                }
                else if (!dis && row.ArcDisabledByPresetV1422)
                {
                    row.ArcDisabledByPresetV1422 = false;
                    row.IsDisabled = false;
                    row.Installed = "Installed";
                    bool linked = LinkedStatusRule.IsLinked(row);
                    row.Status = linked ? "Up to date (GameBanana)" : "Installed";
                    row.StatusKind = "ok";
                    row.Compat = "SSBU 13.0.5 (ARCropolis)";
                    row.RaiseToggleChanged(); changed++;
                }
            }
            // v1.4.24: legacy folder-disabled ARCropolis mods (/ultimate/disabled_mods/) keep normal Installed/Status/Compatibility.
            foreach (var row in rows.Distinct())
            {
                if (!IsArcDisabledFolderRowV1424(row)) continue;
                if ((row.Status ?? "").Trim().Equals("Disabled", StringComparison.OrdinalIgnoreCase) || (row.Installed ?? "").Equals("Disabled", StringComparison.OrdinalIgnoreCase))
                { row.IsDisabled = true; MarkDisabledKeepInfoV1424(row); changed++; }
            }
            return changed;
        }
    }

    public partial class ComponentRow
    {
        public bool ArcDisabledByPresetV1422 = false;   // v1.4.22: row shows Disabled because of the selected ARCropolis preset
    }
}
