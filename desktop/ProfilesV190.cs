// v1.9.0 (Eric): multi-profile support. Each profile is a snapshot of what is enabled on the card:
// Switch + Smash plugins, the disabled plugins folder state, the ARCropolis workspace and cosmetic mod toggles.
// Stored locally in profiles.json next to the app settings. Never stores credentials and never touches emuMMC.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace SwitchAutoUpdater
{
    public class ProfileItemV190
    {
        public string Path = "";      // canonical enabled location on the SD card
        public string Name = "";
        public string Kind = "";      // Plugin | Sysmodule | Overlay | Homebrew | Cosmetic
        public bool Enabled = true;

        public bool IsCosmetic { get { return Kind == "Cosmetic"; } }
        public bool IsSmash { get { return Kind == "Plugin" || Kind == "Cosmetic"; } }

        public ProfileItemV190 Clone() { return new ProfileItemV190 { Path = Path, Name = Name, Kind = Kind, Enabled = Enabled }; }

        public string DisabledPath
        {
            get
            {
                string file = ProfileEngineV190.NameOf(Path), dir = ProfileEngineV190.DirOf(Path);
                switch (Kind)
                {
                    case "Plugin": return dir + "/" + DisableToggle.PluginDisabledDirName + "/" + file;
                    case "Sysmodule": return Path + "/flags/boot2.flag.disabled";
                    case "Overlay": return DisableToggle.OverlayDisabledDir + "/" + file;
                    case "Homebrew": return DisableToggle.HomebrewDisabledDir + "/" + file;
                    case "Cosmetic": return DisableToggle.CosmeticDisabledDir + "/" + file;
                }
                return "";
            }
        }
    }

    public class ModProfileV190
    {
        public string Name = "";
        public string ArcWorkspace = "";
        public string ArcWorkspaceLabel = "";
        public List<ProfileItemV190> Plugins = new List<ProfileItemV190>();
        public List<ProfileItemV190> CosmeticMods = new List<ProfileItemV190>();

        public List<string> DisabledPlugins { get { return Plugins.Where(p => !p.Enabled).Select(p => p.DisabledPath).ToList(); } }
        public List<ProfileItemV190> SwitchPlugins { get { return Plugins.Where(p => !p.IsSmash).ToList(); } }
        public List<ProfileItemV190> SmashPlugins { get { return Plugins.Where(p => p.IsSmash).ToList(); } }
        public IEnumerable<ProfileItemV190> AllItems { get { return Plugins.Concat(CosmeticMods); } }

        public ProfileItemV190 Find(string path)
        {
            foreach (var i in AllItems) if (string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase)) return i;
            return null;
        }

        public string WorkspaceName
        {
            get
            {
                int bar = (ArcWorkspace ?? "").LastIndexOf('|');
                return bar >= 0 ? ArcWorkspace.Substring(bar + 1) : (ArcWorkspace ?? "");
            }
        }

        public ModProfileV190 Clone(string name)
        {
            return new ModProfileV190
            {
                Name = name, ArcWorkspace = ArcWorkspace, ArcWorkspaceLabel = ArcWorkspaceLabel,
                Plugins = Plugins.Select(p => p.Clone()).ToList(),
                CosmeticMods = CosmeticMods.Select(p => p.Clone()).ToList()
            };
        }
    }

    public class ProfileStoreV190
    {
        public const string DefaultName = "Main";
        public const int MaxNameLength = 40;
        public static string PathOverrideForTest = null;
        public static string Path_ { get { return PathOverrideForTest ?? EmulatorModeV200.StatePath("profiles.json", HardwarePathV200); } }
        public static string HardwarePathV200 { get { return Path.Combine(Program.BaseDir ?? ".", "profiles.json"); } }
        string boundPathV200;   // v2.0.0: a store always saves back to the file it was loaded from
        string FileV200 { get { return boundPathV200 ?? Path_; } }

        public List<ModProfileV190> Profiles = new List<ModProfileV190>();
        public string ActiveName = DefaultName;
        public bool Persist = true;
        string lastSaved = null;

        public ModProfileV190 Active { get { return Get(ActiveName) ?? Profiles[0]; } }

        public ModProfileV190 Get(string name)
        {
            return Profiles.FirstOrDefault(p => string.Equals(p.Name, name ?? "", StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsMain(string name) { return string.Equals(name ?? "", DefaultName, StringComparison.OrdinalIgnoreCase); }

        public string ValidateName(string raw, string renaming)
        {
            string n = (raw ?? "").Trim();
            if (n.Length == 0) return "Enter a profile name.";
            if (n.Length > MaxNameLength) return "Use " + MaxNameLength + " characters or fewer.";
            if (n.Any(ch => char.IsControl(ch))) return "That name has characters that can't be used.";
            var hit = Get(n);
            if (hit != null && (renaming == null || !string.Equals(hit.Name, renaming, StringComparison.OrdinalIgnoreCase)))
                return "There is already a profile named \"" + hit.Name + "\".";
            return null;
        }

        // New profile = copy of the current setup, activated right away (identical, so nothing to push).
        public ModProfileV190 Create(string raw, ModProfileV190 current, out string error)
        {
            error = ValidateName(raw, null);
            if (error != null) return null;
            var p = (current ?? Active).Clone(raw.Trim());
            Profiles.Add(p);
            ActiveName = p.Name;
            Save();
            return p;
        }

        public bool Rename(string from, string to, out string error)
        {
            var p = Get(from);
            if (p == null) { error = "That profile no longer exists."; return false; }
            if (IsMain(p.Name)) { error = "The Main profile can't be renamed."; return false; }
            error = ValidateName(to, p.Name);
            if (error != null) return false;
            bool wasActive = string.Equals(ActiveName, p.Name, StringComparison.OrdinalIgnoreCase);
            p.Name = to.Trim();
            if (wasActive) ActiveName = p.Name;
            Save();
            return true;
        }

        public bool Delete(string name, out string error)
        {
            var p = Get(name);
            if (p == null) { error = "That profile no longer exists."; return false; }
            if (IsMain(p.Name)) { error = "The Main profile can't be deleted."; return false; }
            if (string.Equals(ActiveName, p.Name, StringComparison.OrdinalIgnoreCase)) { error = "Switch to another profile before deleting this one."; return false; }
            Profiles.Remove(p);
            Save();
            error = null;
            return true;
        }

        public void SetActive(string name)
        {
            var p = Get(name);
            if (p == null) return;
            ActiveName = p.Name;
            Save();
        }

        static JavaScriptSerializer Ser() { return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }; }

        static List<object> ItemsOut(IEnumerable<ProfileItemV190> items)
        {
            return items.Select(i => (object)new Dictionary<string, object> { { "path", i.Path }, { "name", i.Name }, { "kind", i.Kind }, { "enabled", i.Enabled } }).ToList();
        }

        public string Serialize()
        {
            var list = new List<object>();
            foreach (var p in Profiles)
            {
                list.Add(new Dictionary<string, object>
                {
                    { "name", p.Name },
                    { "arc_workspace", p.ArcWorkspace ?? "" },
                    { "arc_workspace_label", p.ArcWorkspaceLabel ?? "" },
                    { "enabled_plugins", p.Plugins.Where(i => i.Enabled).Select(i => i.Path).ToList() },
                    { "disabled_plugins", p.DisabledPlugins },
                    { "plugins", ItemsOut(p.Plugins) },
                    { "cosmetic_mods", ItemsOut(p.CosmeticMods) }
                });
            }
            return Ser().Serialize(new Dictionary<string, object>
            {
                { "format", "SwitchModsAutoUpdater-profiles" }, { "version", 1 }, { "active", ActiveName }, { "profiles", list }
            });
        }

        static string S(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        static IEnumerable<object> A(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null || v is string) return new object[0];
            var e = v as IEnumerable;
            return e == null ? new object[0] : e.Cast<object>();
        }

        static List<ProfileItemV190> ItemsIn(Dictionary<string, object> d, string k, bool cosmetic)
        {
            var res = new List<ProfileItemV190>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in A(d, k))
            {
                var m = o as Dictionary<string, object>;
                if (m == null) continue;
                string path = S(m, "path"), kind = cosmetic ? "Cosmetic" : S(m, "kind");
                if (!ProfileEngineV190.ValidPath(kind, path) || !seen.Add(path)) continue;
                object en;
                bool enabled = !m.TryGetValue("enabled", out en) || !(en is bool) || (bool)en;
                res.Add(new ProfileItemV190 { Path = path, Name = S(m, "name"), Kind = kind, Enabled = enabled });
            }
            return res;
        }

        public static ProfileStoreV190 Load(bool persist) { return LoadFromV200(persist, PathOverrideForTest != null ? null : Path_); }

        public static ProfileStoreV190 LoadFromV200(bool persist, string path)
        {
            var st = new ProfileStoreV190 { Persist = persist, boundPathV200 = path };
            string Path_ = st.FileV200;
            if (persist)
            {
                try
                {
                    if (File.Exists(Path_))
                    {
                        var root = Ser().DeserializeObject(File.ReadAllText(Path_, Encoding.UTF8)) as Dictionary<string, object>;
                        foreach (var o in A(root, "profiles"))
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            string name = S(d, "name").Trim();
                            if (name.Length == 0 || st.Get(name) != null) continue;
                            string ws = S(d, "arc_workspace");
                            if (!ProfileEngineV190.ValidWorkspaceKey(ws)) ws = "";
                            st.Profiles.Add(new ModProfileV190
                            {
                                Name = IsMain(name) ? DefaultName : name, ArcWorkspace = ws, ArcWorkspaceLabel = ws.Length > 0 ? S(d, "arc_workspace_label") : "",
                                Plugins = ItemsIn(d, "plugins", false), CosmeticMods = ItemsIn(d, "cosmetic_mods", true)
                            });
                        }
                        st.ActiveName = S(root, "active");
                    }
                }
                catch { st.Profiles.Clear(); }
            }
            var main = st.Get(DefaultName);
            if (main == null) { main = new ModProfileV190 { Name = DefaultName }; st.Profiles.Insert(0, main); }
            else if (st.Profiles[0] != main) { st.Profiles.Remove(main); st.Profiles.Insert(0, main); }
            var act = st.Get(st.ActiveName);
            st.ActiveName = act != null ? act.Name : DefaultName;
            if (persist && File.Exists(Path_)) st.lastSaved = st.Serialize();
            return st;
        }

        public void Save()
        {
            if (!Persist) return;
            string Path_ = FileV200;
            try
            {
                string json = Serialize();
                if (json == lastSaved && File.Exists(Path_)) return;
                string dir = Path.GetDirectoryName(Path_);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = Path_ + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(Path_)) File.Delete(Path_);
                File.Move(tmp, Path_);
                lastSaved = json;
            }
            catch { }
        }
    }

    public class ProfileChangeV190
    {
        public ProfileItemV190 Item;
        public bool Enable;
        public string Text { get { return (Enable ? "Enable " : "Disable ") + ProfileEngineV190.KindLabel(Item.Kind) + ": " + Item.Name; } }
    }

    public class ProfileDiffV190
    {
        public string From = "", To = "";
        public List<ProfileChangeV190> Changes = new List<ProfileChangeV190>();
        public bool WorkspaceChanges;
        public string FromWorkspace = "", ToWorkspace = "";
        public int Untouched;

        public List<ProfileChangeV190> PluginChanges { get { return Changes.Where(c => !c.Item.IsCosmetic).ToList(); } }
        public List<ProfileChangeV190> CosmeticChanges { get { return Changes.Where(c => c.Item.IsCosmetic).ToList(); } }
        public int Count { get { return Changes.Count + (WorkspaceChanges ? 1 : 0); } }

        public List<string> Lines()
        {
            var res = new List<string>();
            if (WorkspaceChanges) res.Add("ARCropolis workspace: " + (FromWorkspace.Length > 0 ? FromWorkspace : "(none)") + " → " + ToWorkspace);
            foreach (var c in PluginChanges) res.Add(c.Text);
            foreach (var c in CosmeticChanges) res.Add(c.Text);
            return res;
        }
    }

    public class ProfileApplyResultV190
    {
        public bool Ok;
        public bool Refused;
        public int Applied;
        public List<string> Log = new List<string>();
        public List<string> Errors = new List<string>();
        public Dictionary<string, string> RowPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // canonical -> actual
        public Dictionary<string, bool> States = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);         // canonical -> enabled
        public string WorkspaceKey = "";
        public bool PresetDriven;
        public string Message = "";
    }

    public static class ProfileEngineV190
    {
        public static string NameOf(string rel) { rel = (rel ?? "").TrimEnd('/'); int i = rel.LastIndexOf('/'); return i < 0 ? rel : rel.Substring(i + 1); }
        public static string DirOf(string rel) { rel = (rel ?? "").TrimEnd('/'); int i = rel.LastIndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }

        public static string FirstPath(string p)
        {
            p = (p ?? "").Trim();
            int par = p.IndexOf(" (", StringComparison.Ordinal); if (par > 0) p = p.Substring(0, par);
            int c = p.IndexOf(','); if (c > 0) p = p.Substring(0, c);
            return p.Trim().Trim('/').Replace('\\', '/');
        }

        public static string KindLabel(string kind)
        {
            switch (kind)
            {
                case "Plugin": return "Smash plugin";
                case "Sysmodule": return "sysmodule";
                case "Overlay": return "overlay";
                case "Homebrew": return "homebrew app";
                case "Cosmetic": return "mod";
            }
            return "item";
        }

        static bool SafeRel(string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.Contains(":") || rel.Contains("\\") || rel.StartsWith("/")) return false;
            foreach (var part in rel.Split('/'))
            {
                if (part.Length == 0 || part == "." || part == "..") return false;
                if (part.Equals("emuMMC", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        public static bool ValidPath(string kind, string path)
        {
            if (!SafeRel(path)) return false;
            string l = path.ToLowerInvariant();
            string[] parts = path.Split('/');
            switch (kind)
            {
                case "Plugin": return l.StartsWith("atmosphere/contents/") && l.Contains("/skyline/plugins/") && l.EndsWith(".nro") && DirOf(l).EndsWith("/skyline/plugins");
                case "Sysmodule": return l.StartsWith("atmosphere/contents/") && parts.Length == 3;
                case "Overlay": return l.StartsWith("switch/.overlays/") && parts.Length == 3 && l.EndsWith(".ovl");
                case "Homebrew": return l.StartsWith("switch/") && parts.Length == 2 && !l.StartsWith("switch/.") && l != DisableToggle.HomebrewDisabledDir;
                case "Cosmetic": return l.StartsWith("ultimate/mods/") && parts.Length == 3;
            }
            return false;
        }

        public static bool ValidWorkspaceKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            int bar = key.IndexOf('|');
            if (bar <= 0 || bar == key.Length - 1) return false;
            string dir = key.Substring(0, bar);
            return SafeRel(dir) && dir.ToLowerInvariant().StartsWith(ArcPresetReader.ConfigRootRel + "/");
        }

        public static string WorkspaceLabel(ArcWorkspaceChoice c)
        {
            if (c == null) return "";
            string b = c.FromCacheV1422 && !string.IsNullOrEmpty(c.CachedLabelV1422) ? c.CachedLabelV1422 : c.Label;
            return b.Replace(" (active)", "").Replace(" (Latest)", "");
        }

        // Snapshot entry for one scanned row (null when the row has no Enable / Disable toggle).
        public static ProfileItemV190 FromRow(ComponentRow r, ArcEnabledState arc)
        {
            if (r == null) return null;
            DisableKind k = DisableToggle.KindOf(r);
            if (k == DisableKind.None) return null;
            string p = FirstPath(r.SwitchPath);
            string l = p.ToLowerInvariant();
            bool enabled = !DisableToggle.IsDisabledRow(r);
            string canon = p;
            switch (k)
            {
                case DisableKind.Plugin:
                    {
                        string dir = DirOf(p);
                        if (dir.ToLowerInvariant().EndsWith("/" + DisableToggle.PluginDisabledDirName)) dir = DirOf(dir);
                        canon = dir + "/" + NameOf(p);
                        break;
                    }
                case DisableKind.Sysmodule:
                    canon = string.Join("/", p.Split('/').Take(3).ToArray());
                    break;
                case DisableKind.Overlay:
                    canon = "switch/.overlays/" + NameOf(p);
                    break;
                case DisableKind.Homebrew:
                    {
                        string rest = l.StartsWith(DisableToggle.HomebrewDisabledDir + "/") ? p.Substring(DisableToggle.HomebrewDisabledDir.Length + 1) : p.Substring("switch/".Length);
                        canon = "switch/" + rest.Split('/')[0];
                        break;
                    }
                case DisableKind.Cosmetic:
                    {
                        string folder = p.Split('/').Length > 2 ? p.Split('/')[2] : NameOf(p);
                        if (folder.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)) return null;
                        string clean = folder.TrimStart('.');
                        canon = "ultimate/mods/" + clean;
                        if (l.StartsWith(DisableToggle.CosmeticDisabledDir + "/")) enabled = false;
                        else if (folder.StartsWith(".")) enabled = false;
                        else if (arc != null) enabled = !arc.IsDisabledInArc(folder);
                        break;
                    }
            }
            string kind = k.ToString();
            if (!ValidPath(kind, canon)) return null;
            string name = (r.Component ?? "").Replace(" (Disabled)", "").Replace(" (Custom / Local)", "").Trim();
            if (name.Length == 0) name = NameOf(canon);
            return new ProfileItemV190 { Path = canon, Name = name, Kind = kind, Enabled = enabled };
        }

        // Merges the scanned rows of one page into a profile. Pages that were not scanned keep their saved entries.
        public static void MergePage(ModProfileV190 profile, IEnumerable<ComponentRow> rows, bool smash, ArcEnabledState arc, bool keepCosmetics)
        {
            var fresh = new List<ProfileItemV190>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows ?? new ComponentRow[0])
            {
                ProfileItemV190 it = null;
                try { it = FromRow(r, arc); } catch { }
                if (it == null || it.IsSmash != smash || !seen.Add(it.Path)) continue;
                fresh.Add(it);
            }
            var plugins = profile.Plugins.Where(p => p.IsSmash != smash).Concat(fresh.Where(i => !i.IsCosmetic)).ToList();
            profile.Plugins = plugins.OrderBy(p => p.IsSmash ? 1 : 0).ThenBy(p => p.Path, StringComparer.OrdinalIgnoreCase).ToList();
            if (smash && !keepCosmetics)
                profile.CosmeticMods = fresh.Where(i => i.IsCosmetic).OrderBy(p => p.Path, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static ProfileDiffV190 Diff(ModProfileV190 current, ModProfileV190 target)
        {
            var d = new ProfileDiffV190 { From = current.Name, To = target.Name };
            string tw = target.ArcWorkspace ?? "", cw = current.ArcWorkspace ?? "";
            if (tw.Length > 0 && tw != cw)
            {
                d.WorkspaceChanges = true;
                d.FromWorkspace = cw.Length > 0 ? (string.IsNullOrEmpty(current.ArcWorkspaceLabel) ? current.WorkspaceName : current.ArcWorkspaceLabel) : "";
                d.ToWorkspace = string.IsNullOrEmpty(target.ArcWorkspaceLabel) ? target.WorkspaceName : target.ArcWorkspaceLabel;
            }
            var cur = new Dictionary<string, ProfileItemV190>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in current.AllItems) cur[i.Path] = i;
            var tgt = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in target.AllItems)
            {
                tgt.Add(t.Path);
                ProfileItemV190 c;
                if (!cur.TryGetValue(t.Path, out c)) continue;   // not on the card any more
                if (c.Enabled != t.Enabled) d.Changes.Add(new ProfileChangeV190 { Item = t.Clone(), Enable = t.Enabled });
            }
            d.Untouched = cur.Keys.Count(k => !tgt.Contains(k));
            return d;
        }

        static void PutText(IPushTarget t, string rel, string text)
        {
            string tmp = Path.GetTempFileName();
            try { File.WriteAllText(tmp, text, new UTF8Encoding(false)); t.Put(rel, tmp); }
            finally { try { File.Delete(tmp); } catch { } }
        }

        static string Read(ISwitchFs fs, string rel)
        {
            if (!fs.Exists(rel)) return null;
            var b = fs.ReadBytes(rel, 8 * 1024 * 1024);
            return b == null ? null : Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
        }

        static void Move(IPushTarget t, string from, string to)
        {
            var ren = t as IRenameTarget;
            if (ren == null) throw new InvalidOperationException("This connection does not support moving files.");
            if (t.Exists(to)) throw new InvalidOperationException("sd:/" + to + " already exists");
            string parent = DirOf(to);
            if (parent.Length > 0) t.MakeDir(parent);
            ren.Rename(from, to);
            if (!t.Exists(to)) throw new InvalidOperationException("sd:/" + to + " was not found after moving");
        }

        static HashSet<ulong> Hashes(string folder)
        {
            return new HashSet<ulong> {
                ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder) & 0xFFFFFFFFFFul,
                ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder + "/") & 0xFFFFFFFFFFul,
                ArcPresetReader.Hash40("ultimate/mods/" + folder) & 0xFFFFFFFFFFul };
        }
        static ulong Tok(string s) { ulong v; return ulong.TryParse(s, out v) ? (v & 0xFFFFFFFFFFul) : 0; }

        // Applies a profile to the connected SD card / FTP target. Reads the real on-card state of every item first.
        public static ProfileApplyResultV190 Apply(ModProfileV190 profile, ISwitchFs fs, IPushTarget t) { return Apply(profile, null, fs, t); }

        public static ProfileApplyResultV190 Apply(ModProfileV190 profile, ProfileDiffV190 diff, ISwitchFs fs, IPushTarget t)
        {
            var res = new ProfileApplyResultV190();
            if (fs == null || t == null) { res.Refused = true; res.Message = "No Switch SD card or Wi-Fi FTP connection was found. Nothing was changed."; return res; }
            int hb = DisableToggle.HeartbeatHook != null ? DisableToggle.HeartbeatHook(t) : PushEngine.HeartbeatState(t);
            if (hb == 1) { res.Refused = true; res.Message = "Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was changed."; return res; }

            BackupManager.Begin("profile_" + profile.Name);
            string note = "";
            try
            {
                // 1. ARCropolis workspace
                ArcWorkspaceChoice choice = null;
                var choices = new List<ArcWorkspaceChoice>();
                try { choices = ArcPresetReader.ListChoices(fs); } catch { }
                if (ValidWorkspaceKey(profile.ArcWorkspace))
                {
                    choice = choices.FirstOrDefault(c => c.Key == profile.ArcWorkspace);
                    if (choice == null) res.Errors.Add("ARCropolis workspace \"" + profile.WorkspaceName + "\" was not found on the card.");
                    else if (!choice.IsActiveWorkspace)
                    {
                        try
                        {
                            string rel = choice.Dir + "/workspace";
                            string before = Read(fs, rel) ?? "";
                            string b = before.Trim();
                            string body = b.Length >= 2 && b.StartsWith("\"") && b.EndsWith("\"") ? "\"" + choice.Workspace + "\"" : choice.Workspace;
                            BackupManager.BeforeChange(t, rel);
                            PutText(t, rel, body);
                            if ((Read(fs, rel) ?? "").Trim().Trim('"') != choice.Workspace) throw new InvalidOperationException("sd:/" + rel + " did not update as expected");
                            res.Applied++;
                            res.Log.Add("ARCropolis workspace set to " + choice.Workspace + " (sd:/" + rel + ").");
                        }
                        catch (Exception ex) { res.Errors.Add("Could not switch the ARCropolis workspace: " + ex.Message); }
                    }
                }
                if (choice == null) choice = ArcPresetReader.PickChoice(choices, ArcPresetReader.SelectedChoiceKey);
                if (choice != null) res.WorkspaceKey = choice.Key;

                // 2. Plugins, sysmodules, overlays, homebrew
                var only = diff == null ? null : new HashSet<string>(diff.Changes.Select(c => c.Item.Path), StringComparer.OrdinalIgnoreCase);
                foreach (var p in profile.Plugins)
                {
                    if (!ValidPath(p.Kind, p.Path)) continue;
                    if (only != null && !only.Contains(p.Path)) continue;
                    try
                    {
                        if (p.Kind == "Sysmodule")
                        {
                            if (!t.Exists(p.Path)) continue;
                            string on = p.Path + "/flags/boot2.flag", off = p.DisabledPath;
                            bool isOff = t.Exists(off) && !t.Exists(on);
                            if (p.Enabled && isOff) { Move(t, off, on); res.Applied++; res.Log.Add("Enabled " + p.Name + "."); }
                            else if (!p.Enabled && !isOff)
                            {
                                t.MakeDir(p.Path + "/flags");
                                if (t.Exists(on)) { if (t.Exists(off)) t.DeleteFile(off); Move(t, on, off); }
                                else PutText(t, off, "");
                                res.Applied++; res.Log.Add("Disabled " + p.Name + ".");
                            }
                            res.States[p.Path] = p.Enabled;
                            res.RowPaths[p.Path] = p.Path;
                            continue;
                        }
                        string dis = p.DisabledPath;
                        bool hasOn = t.Exists(p.Path), hasOff = t.Exists(dis);
                        if (!hasOn && !hasOff) continue;
                        string want = p.Enabled ? p.Path : dis, other = p.Enabled ? dis : p.Path;
                        if (t.Exists(other))
                        {
                            Move(t, other, want);
                            res.Applied++;
                            res.Log.Add((p.Enabled ? "Enabled " : "Disabled ") + p.Name + ": moved sd:/" + other + " -> sd:/" + want + ".");
                        }
                        res.States[p.Path] = p.Enabled;
                        res.RowPaths[p.Path] = want;
                    }
                    catch (Exception ex) { res.Errors.Add("Could not " + (p.Enabled ? "enable " : "disable ") + p.Name + ": " + ex.Message); }
                }

                // 3. Cosmetic mods
                bool preset = ArcPresetToggleV1422.Enabled && choice != null && choice.HasPresetFile && !choice.Legacy;
                res.PresetDriven = preset;
                string presetRel = preset ? choice.Dir + "/" + (string.IsNullOrEmpty(choice.PresetFile) ? "presets" : choice.PresetFile) : "";
                if (preset && !SafeRel(presetRel)) { preset = false; res.PresetDriven = false; }
                if (preset && !t.Exists(presetRel)) presetRel = choice.Dir + "/presets";
                var tokens = preset ? ArcPresetToggleV1422.ParseTokens(Read(fs, presetRel) ?? "[]") : new List<string>();
                int presetChanges = 0;
                var onSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var offSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (profile.CosmeticMods.Count > 0)
                {
                    try { foreach (var e in fs.List("ultimate/mods")) if (e != null && e.IsDir) onSet.Add(e.Name); } catch { }
                    try { foreach (var e in fs.List(DisableToggle.CosmeticDisabledDir)) if (e != null && e.IsDir) offSet.Add(e.Name); } catch { }
                }
                foreach (var m in profile.CosmeticMods)
                {
                    if (!ValidPath("Cosmetic", m.Path)) continue;
                    // A workspace switch can flip mods that look unchanged, so every saved toggle is applied to the target preset.
                    if (only != null && !diff.WorkspaceChanges && !only.Contains(m.Path)) continue;
                    try
                    {
                        string folder = NameOf(m.Path);
                        string on = m.Path, off = m.DisabledPath, dot = "ultimate/mods/." + folder;
                        bool hasOn = onSet.Contains(folder), hasOff = offSet.Contains(folder), hasDot = !hasOn && onSet.Contains("." + folder);
                        if (!hasOn && !hasOff && !hasDot) continue;
                        string actual = hasOn ? on : hasDot ? dot : off;
                        if (preset)
                        {
                            if (m.Enabled && !hasOn) { Move(t, actual, on); actual = on; res.Applied++; }
                            var hs = Hashes(folder);
                            bool listed = tokens.Any(x => hs.Contains(Tok(x)));
                            if (m.Enabled && !listed) { tokens.Add(ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder).ToString()); presetChanges++; }
                            else if (!m.Enabled && listed) { tokens = tokens.Where(x => !hs.Contains(Tok(x))).ToList(); presetChanges++; }
                        }
                        else
                        {
                            if (m.Enabled && !hasOn) { Move(t, actual, on); actual = on; res.Applied++; res.Log.Add("Enabled " + m.Name + "."); }
                            else if (!m.Enabled && hasOn) { Move(t, on, off); actual = off; res.Applied++; res.Log.Add("Disabled " + m.Name + "."); }
                        }
                        res.States[m.Path] = m.Enabled;
                        res.RowPaths[m.Path] = actual;
                    }
                    catch (Exception ex) { res.Errors.Add("Could not " + (m.Enabled ? "enable " : "disable ") + m.Name + ": " + ex.Message); }
                }
                if (preset && presetChanges > 0)
                {
                    try
                    {
                        BackupManager.BeforeChange(t, presetRel);
                        PutText(t, presetRel, ArcPresetToggleV1422.FormatPreset(tokens));
                        var after = ArcPresetToggleV1422.ParseTokens(Read(fs, presetRel) ?? "");
                        if (!after.Select(Tok).SequenceEqual(tokens.Select(Tok))) throw new InvalidOperationException("sd:/" + presetRel + " did not update as expected");
                        res.Applied += presetChanges;
                        res.Log.Add("Updated " + presetChanges + " cosmetic mod toggle(s) in ARCropolis workspace " + choice.Workspace + " (sd:/" + presetRel + ").");
                    }
                    catch (Exception ex) { res.Errors.Add("Could not update cosmetic mod toggles: " + ex.Message); }
                }

                if (res.WorkspaceKey.Length > 0) ArcPresetReader.SelectedChoiceKey = res.WorkspaceKey;
                ArcPresetReader.InvalidateFreshChoicesV1422();
                try
                {
                    var mods = fs.List(ModConflictDetector.ModsRootRel).Where(e => e != null && e.IsDir).Select(e => e.Name).ToList();
                    ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, mods);
                }
                catch { }
            }
            catch (Exception ex) { res.Errors.Add(ex.Message); }
            finally { note = BackupManager.End(); }
            if (!string.IsNullOrEmpty(note)) res.Log.Add(note);
            res.Ok = res.Errors.Count == 0;
            res.Message = res.Ok
                ? "Profile " + profile.Name + " is active (" + res.Applied + " change" + (res.Applied == 1 ? "" : "s") + " pushed to the Switch)."
                : "Profile " + profile.Name + " was pushed with " + res.Errors.Count + " problem(s): " + res.Errors[0];
            return res;
        }
    }
}
