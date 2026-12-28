// v1.4.26: local cache of every ARCropolis profile/workspace preset (hash40 set), so Smash /ultimate/mods/ toggles
// can be shown honestly (Loading… until a preset is genuinely known) and profile switching is instant.
// Stored in arc_preset_cache.json next to the app (next to ui_prefs.json). Updated on every live Switch read of the
// ARCropolis config and after every local Enable/Disable toggle.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class ArcPresetCacheV1426
    {
        public static string Path_ { get { return EmulatorModeV200.StatePath("arc_preset_cache.json", Path.Combine(Program.BaseDir ?? ".", "arc_preset_cache.json")); } }
        public static void ResetMemoryV200() { lock (gate) mem = null; }
        static readonly object gate = new object();
        static Dictionary<string, ArcWorkspaceChoice> mem = null;

        static string Esc(string s) { return ArcProfilePrefsV1420.EscapeForJsonV1420(s); }
        static string Unesc(string s) { return (s ?? "").Replace("\\\"", "\"").Replace("\\\\", "\\"); }

        static void EnsureLoaded()
        {
            if (mem != null) return;
            mem = new Dictionary<string, ArcWorkspaceChoice>(StringComparer.Ordinal);
            try
            {
                if (!File.Exists(Path_)) return;
                string json = File.ReadAllText(Path_);
                foreach (Match m in Regex.Matches(json, "\\{\"k\":\"((?:[^\"\\\\]|\\\\.)*)\",\"dir\":\"((?:[^\"\\\\]|\\\\.)*)\",\"ws\":\"((?:[^\"\\\\]|\\\\.)*)\",\"pf\":\"((?:[^\"\\\\]|\\\\.)*)\",\"hp\":(true|false),\"lg\":(true|false),\"h\":\\[([^\\]]*)\\]\\}"))
                {
                    var c = new ArcWorkspaceChoice
                    {
                        Dir = Unesc(m.Groups[2].Value), Workspace = Unesc(m.Groups[3].Value), PresetFile = Unesc(m.Groups[4].Value),
                        HasPresetFile = m.Groups[5].Value == "true", Legacy = m.Groups[6].Value == "true"
                    };
                    foreach (Match h in Regex.Matches(m.Groups[7].Value, "\\d+"))
                    {
                        ulong v; if (ulong.TryParse(h.Value, out v)) c.Hashes.Add(v & 0xFFFFFFFFFFul);
                    }
                    mem[Unesc(m.Groups[1].Value)] = c;
                }
            }
            catch { }
        }

        static void Persist()
        {
            try
            {
                var sb = new StringBuilder("{\"presets\":[");
                bool first = true;
                foreach (var kv in mem)
                {
                    var c = kv.Value;
                    if (!first) sb.Append(","); first = false;
                    sb.Append("{\"k\":\"").Append(Esc(kv.Key)).Append("\",\"dir\":\"").Append(Esc(c.Dir)).Append("\",\"ws\":\"").Append(Esc(c.Workspace))
                      .Append("\",\"pf\":\"").Append(Esc(c.PresetFile)).Append("\",\"hp\":").Append(c.HasPresetFile ? "true" : "false")
                      .Append(",\"lg\":").Append(c.Legacy ? "true" : "false").Append(",\"h\":[")
                      .Append(string.Join(",", c.Hashes.Select(h => (h & 0xFFFFFFFFFFul).ToString()).ToArray())).Append("]}");
                }
                sb.Append("]}");
                File.WriteAllText(Path_, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        // Called after every live read of the ARCropolis config (choices carry their preset hashes).
        public static void StoreChoices(List<ArcWorkspaceChoice> choices)
        {
            if (choices == null || choices.Count == 0) return;
            if (choices.All(c => c != null && c.FromCacheV1422)) return;   // cached dropdown labels carry no preset data
            lock (gate)
            {
                EnsureLoaded();
                foreach (var c in choices)
                {
                    if (c == null || c.FromCacheV1422) continue;
                    mem[c.Key] = new ArcWorkspaceChoice { Dir = c.Dir, Workspace = c.Workspace, PresetFile = c.PresetFile, HasPresetFile = c.HasPresetFile, Legacy = c.Legacy, Hashes = new HashSet<ulong>(c.Hashes ?? new HashSet<ulong>()) };
                }
                Persist();
            }
        }

        public static bool TryGet(string key, out ArcWorkspaceChoice choice)
        {
            choice = null;
            if (string.IsNullOrEmpty(key)) return false;
            lock (gate)
            {
                EnsureLoaded();
                ArcWorkspaceChoice c;
                if (!mem.TryGetValue(key, out c)) return false;
                choice = new ArcWorkspaceChoice { Dir = c.Dir, Workspace = c.Workspace, PresetFile = c.PresetFile, HasPresetFile = c.HasPresetFile, Legacy = c.Legacy, Hashes = new HashSet<ulong>(c.Hashes) };
                return true;
            }
        }

        public static bool Has(string key) { ArcWorkspaceChoice c; return TryGet(key, out c); }

        // After a local Enable/Disable of one mod in the selected workspace preset.
        public static void UpdateFolder(string key, string folder, bool enabled)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(folder)) return;
            lock (gate)
            {
                EnsureLoaded();
                ArcWorkspaceChoice c;
                if (!mem.TryGetValue(key, out c)) return;
                string baseFolder = folder.TrimStart('.');
                var variants = new[] {
                    ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder), ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder + "/"), ArcPresetReader.Hash40("ultimate/mods/" + folder),
                    ArcPresetReader.Hash40("sd:/ultimate/mods/" + baseFolder), ArcPresetReader.Hash40("sd:/ultimate/mods/" + baseFolder + "/"), ArcPresetReader.Hash40("ultimate/mods/" + baseFolder)
                }.Select(h => h & 0xFFFFFFFFFFul).ToList();
                if (enabled) { if (!variants.Any(v => c.Hashes.Contains(v))) c.Hashes.Add(ArcPresetReader.Hash40("sd:/ultimate/mods/" + baseFolder) & 0xFFFFFFFFFFul); }
                else c.Hashes.RemoveWhere(h => variants.Contains(h & 0xFFFFFFFFFFul));
                Persist();
            }
        }

        // v1.4.27: an uninstalled mod leaves every cached profile/workspace preset.
        public static void UpdateFolderAllV1427(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            lock (gate)
            {
                EnsureLoaded();
                foreach (var key in mem.Keys.ToList()) UpdateFolder(key, folder, false);
            }
        }

        public static void ClearForTest() { lock (gate) { mem = new Dictionary<string, ArcWorkspaceChoice>(StringComparer.Ordinal); try { if (File.Exists(Path_)) File.Delete(Path_); } catch { } } }
        public static void ReloadForTest() { lock (gate) { mem = null; } }
    }

    public static class ArcPresetStateV1426
    {
        // True once the selected profile/workspace preset is genuinely known (saved preset cache or live Switch read).
        public static bool Known = false;
        // True while the selected preset is being fetched and is not cached.
        public static bool Pending = false;
        // True when a load finished without finding any usable preset (never show a guessed Disable).
        public static bool Unavailable = false;
        public static string LastKnownKey = "";
        public static string PendingKey = "";

        public static bool IsArcModsRowLoose(ComponentRow r)
        {
            if (r == null || !r.IsCosmeticMod) return false;
            string p = (r.SwitchPath ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
            return p.StartsWith("ultimate/mods/");
        }

        // Toggle text override for Smash /ultimate/mods/ rows: null = normal Enable/Disable.
        public static string ToggleOverride(ComponentRow r)
        {
            if (!ArcPresetToggleV1422.Enabled) return null;
            if (!IsArcModsRowLoose(r)) return null;
            // Only when ARCropolis profiles/workspaces are known to exist (cached list or live read); otherwise legacy folder toggles apply.
            if (!Pending && (ArcPresetReader.LastChoices == null || ArcPresetReader.LastChoices.Count == 0)) return null;
            if (Known) return null;
            if (Unavailable) return "—";
            return "Loading…";
        }

        public static bool ToggleBlocked(ComponentRow r) { return ToggleOverride(r) != null; }

        // Builds the ARCropolis enabled state for one cached/live choice without touching the Switch.
        public static ArcEnabledState StateForChoice(ArcWorkspaceChoice pick, IEnumerable<string> folders)
        {
            var st = new ArcEnabledState();
            if (pick == null) { st.Source = "no ARCropolis preset found"; return st; }
            st.LegacyDiscovery = pick.Legacy;
            if (pick.HasPresetFile && !pick.Legacy)
            {
                st.HasPreset = true;
                st.EnabledHashes = new HashSet<ulong>(pick.Hashes ?? new HashSet<ulong>());
                st.SelectedKey = pick.Key;
                st.SelectedLabel = pick.Label;
                st.PresetRelV1422 = pick.Dir + "/" + (string.IsNullOrEmpty(pick.PresetFile) ? "presets" : pick.PresetFile);
                st.Source = "ARCropolis " + pick.Label + " (local preset cache)";
            }
            else st.Source = pick.Legacy ? "ARCropolis legacy discovery (leading-dot folders disabled)" : "no ARCropolis preset found";
            foreach (var f in folders ?? new string[0])
            {
                if (string.IsNullOrEmpty(f)) continue;
                st.SeenFolders.Add(f);
                bool disabled = f.StartsWith(".", StringComparison.Ordinal);
                if (!disabled && st.HasPreset)
                {
                    bool enabled = st.EnabledHashes.Contains(ArcPresetReader.Hash40("sd:/ultimate/mods/" + f))
                        || st.EnabledHashes.Contains(ArcPresetReader.Hash40("sd:/ultimate/mods/" + f + "/"))
                        || st.EnabledHashes.Contains(ArcPresetReader.Hash40("ultimate/mods/" + f));
                    disabled = !enabled;
                }
                if (disabled) st.DisabledFolders.Add(f);
            }
            return st;
        }
    }
}
