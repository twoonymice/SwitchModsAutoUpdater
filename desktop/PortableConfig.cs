// v1.4.18: Portable Config Export & Import.
// Exports Link Source overrides (custom_sources.json), GameBanana mappings (gamebanana_mods.json), custom catalog
// components (sources_catalog.json entries with custom=true), disabled/toggle states from the last scan, and
// non-sensitive preferences into ONE JSON file that is safe to share.
// NEVER exports ftpsrv_config.ini, FTP users/passwords, Switch IP addresses, or connection settings.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class PortableRowsSnapshot
    {
        public List<ComponentRow> SwitchRows = new List<ComponentRow>();
        public List<ComponentRow> SmashRows = new List<ComponentRow>();
        public bool Scanned = false;
    }

    public class PortableToggleState
    {
        public string Name = "", Category = "", CatalogId = "", ModFolder = "", SwitchPath = "";
        public bool Disabled = false;
        public string Key
        {
            get
            {
                if (!string.IsNullOrEmpty(ModFolder)) return "mod:" + ModFolder.ToLowerInvariant();
                if (!string.IsNullOrEmpty(CatalogId)) return "id:" + CatalogId.ToLowerInvariant();
                return "name:" + (Name ?? "").ToLowerInvariant();
            }
        }
    }

    public class PortableConfigData
    {
        public int SchemaVersion = 1;
        public string AppVersion = "";
        public string ExportedAt = "";
        public Dictionary<string, CustomSource> LinkSourceOverrides = new Dictionary<string, CustomSource>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, GbModMapping> GameBananaMappings = new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);
        public List<string> CustomComponentsJson = new List<string>();
        public List<PortableToggleState> ToggleStates = new List<PortableToggleState>();
        public bool HasToggleStates = false;
        public Dictionary<string, string> Preferences = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public int DisabledCount { get { return ToggleStates.Count(t => t.Disabled); } }

        public string Summary()
        {
            return LinkSourceOverrides.Count + " Link Source override(s), "
                + GameBananaMappings.Count + " GameBanana mapping(s), "
                + CustomComponentsJson.Count + " custom source(s), "
                + ToggleStates.Count + " toggle state(s) (" + DisabledCount + " disabled), "
                + Preferences.Count + " preference(s)";
        }
    }

    public class PortableImportResult
    {
        public bool Ok = false;
        public string Message = "";
        public string BackupDir = "";
        public int LinkOverridesApplied = 0, GbMappingsApplied = 0, CustomComponentsApplied = 0, PrefsApplied = 0, ToggleStatesSaved = 0;
    }

    public static class PortableConfig
    {
        public const int SchemaVersion = 1;
        public const string FormatId = "SwitchModsAutoUpdater-portable-config";
        public static string BaseDirOverride = null;   // tests
        static string Base { get { return BaseDirOverride ?? Program.BaseDir ?? "."; } }

        public static string ToggleStatesPath { get { return Path.Combine(Base, "imported_toggle_states.json"); } }
        public static string DefaultFileName { get { return "SwitchModsAutoUpdater-config-" + DateTime.Now.ToString("yyyy-MM-dd") + ".json"; } }

        static readonly string[] AllowedPrefs = { "compact_mode", "max_backup_count", "max_backup_size_mb", "switch_fw_override", "ssbu_override" };

        // Defense in depth: these must never appear in an export.
        static readonly Regex SensitiveRx = new Regex("ftp_pass|ftp_user|ftpsrv_config|switch_ip|ftp_host|password", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex IpRx = new Regex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", RegexOptions.Compiled);

        static string Esc(string s) { return JsonLite.Esc(s ?? ""); }

        static string CustomSourcesPath { get { return SourceLinks.CustomPathOverride ?? Path.Combine(Base, "custom_sources.json"); } }
        static string GbPath { get { return Path.Combine(Base, "gamebanana_mods.json"); } }
        static string CatalogPath { get { return Path.Combine(Base, "sources_catalog.json"); } }
        static string UiPrefsPath { get { return Path.Combine(Base, "ui_prefs.json"); } }
        static string SettingsPath { get { return Path.Combine(Base, "updater_config.json"); } }

        static List<string> ReadCustomComponentObjects()
        {
            var res = new List<string>();
            try
            {
                if (!File.Exists(CatalogPath)) return res;
                foreach (var o in JsonLite.Objects(File.ReadAllText(CatalogPath), "components"))
                    if (JsonLite.Bool(o, "custom", false)) res.Add(o.Trim());
            }
            catch { }
            return res;
        }

        static Dictionary<string, CustomSource> LoadCustomHere()
        {
            string prev = SourceLinks.CustomPathOverride;
            try
            {
                if (BaseDirOverride != null && prev == null) SourceLinks.CustomPathOverride = CustomSourcesPath;
                return SourceLinks.LoadCustom();
            }
            finally { SourceLinks.CustomPathOverride = prev; }
        }

        public static PortableToggleState StateOf(ComponentRow r)
        {
            return new PortableToggleState
            {
                Name = r.Component ?? "",
                Category = r.Category ?? "",
                CatalogId = r.CatalogId ?? "",
                ModFolder = r.IsCosmeticMod ? ModConflictDetector.ExtractModFolderName(r) : (r.ModFolder ?? ""),
                SwitchPath = (r.SwitchPath ?? "").Replace('\\', '/'),
                Disabled = DisableToggle.IsDisabledRow(r)
            };
        }

        public static PortableConfigData Collect(IEnumerable<ComponentRow> switchRows, IEnumerable<ComponentRow> smashRows, bool scanned)
        {
            var d = new PortableConfigData { SchemaVersion = SchemaVersion, AppVersion = RemoteSources.AppVersion, ExportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
            try { d.LinkSourceOverrides = LoadCustomHere(); } catch { }
            try { d.GameBananaMappings = GameBananaClient.LoadMappings(GbPath); } catch { }
            d.CustomComponentsJson = ReadCustomComponentObjects();

            var rows = new List<ComponentRow>();
            if (switchRows != null) rows.AddRange(switchRows.Where(r => r != null));
            if (smashRows != null) rows.AddRange(smashRows.Where(r => r != null));
            d.HasToggleStates = scanned && rows.Count > 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows)
            {
                var t = StateOf(r);
                if (t.Name.Length == 0 && t.ModFolder.Length == 0) continue;
                if (seen.Add(t.Key)) d.ToggleStates.Add(t);
            }

            try
            {
                if (File.Exists(UiPrefsPath))
                    d.Preferences["compact_mode"] = Regex.IsMatch(File.ReadAllText(UiPrefsPath), "\"compact_mode\"\\s*:\\s*true", RegexOptions.IgnoreCase) ? "true" : "false";
            }
            catch { }
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string j = File.ReadAllText(SettingsPath);
                    foreach (var k in new[] { "max_backup_count", "max_backup_size_mb" })
                    {
                        var m = Regex.Match(j, "\"" + k + "\"\\s*:\\s*(\\d+)");
                        if (m.Success) d.Preferences[k] = m.Groups[1].Value;
                    }
                    foreach (var k in new[] { "switch_fw_override", "ssbu_override" })
                    {
                        string v = JsonLite.Str(j, k);
                        if (v.Length > 0 && Regex.IsMatch(v, @"^[0-9A-Za-z.\-]+$")) d.Preferences[k] = v;
                    }
                }
            }
            catch { }
            return d;
        }

        public static string Serialize(PortableConfigData d)
        {
            var sb = new StringBuilder();
            sb.Append("{\r\n");
            sb.Append("  \"format\": \"" + FormatId + "\",\r\n");
            sb.Append("  \"schema_version\": " + d.SchemaVersion + ",\r\n");
            sb.Append("  \"app_version\": \"" + Esc(d.AppVersion) + "\",\r\n");
            sb.Append("  \"exported_at\": \"" + Esc(d.ExportedAt) + "\",\r\n");
            sb.Append("  \"_note\": \"Portable config - contains no FTP logins or Switch network details. Safe to share.\",\r\n");

            sb.Append("  \"link_source_overrides\": {\r\n");
            var keys = d.LinkSourceOverrides.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = 0; i < keys.Count; i++)
            {
                var c = d.LinkSourceOverrides[keys[i]];
                sb.Append("    \"" + Esc(keys[i]) + "\": { \"repo\": \"" + Esc(c.Repo) + "\", \"mode\": \"" + Esc(c.Mode) + "\", \"bundle_id\": \"" + Esc(c.BundleId)
                    + "\", \"member_file\": \"" + Esc(c.MemberFile) + "\", \"note\": \"" + Esc(c.Note) + "\", \"tag\": \"" + Esc(c.Tag) + "\" }" + (i < keys.Count - 1 ? "," : "") + "\r\n");
            }
            sb.Append("  },\r\n");

            sb.Append("  \"gamebanana_mappings\": [\r\n");
            var gb = d.GameBananaMappings.Values.OrderBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = 0; i < gb.Count; i++)
            {
                var m = gb[i];
                sb.Append("    { \"folder\": \"" + Esc(m.Folder) + "\", \"mod_id\": \"" + Esc(m.ModId) + "\", \"url\": \"" + Esc(m.Url) + "\", \"name\": \"" + Esc(m.Name)
                    + "\", \"installed_version\": \"" + Esc(m.InstalledVersion) + "\", \"installed_date_updated\": " + m.InstalledDateUpdated + ", \"installed_md5\": \"" + Esc(m.InstalledMd5) + "\"" + UploadLinkV2218.Json("", m.Upload) + " }" + (i < gb.Count - 1 ? "," : "") + "\r\n");
            }
            sb.Append("  ],\r\n");

            sb.Append("  \"custom_sources\": [\r\n");
            for (int i = 0; i < d.CustomComponentsJson.Count; i++)
                sb.Append("    " + d.CustomComponentsJson[i].Replace("\r", "").Replace("\n", " ") + (i < d.CustomComponentsJson.Count - 1 ? "," : "") + "\r\n");
            sb.Append("  ],\r\n");

            sb.Append("  \"toggle_states_recorded\": " + (d.HasToggleStates ? "true" : "false") + ",\r\n");
            sb.Append("  \"toggle_states\": [\r\n");
            for (int i = 0; i < d.ToggleStates.Count; i++)
            {
                var t = d.ToggleStates[i];
                sb.Append("    { \"name\": \"" + Esc(t.Name) + "\", \"category\": \"" + Esc(t.Category) + "\", \"catalog_id\": \"" + Esc(t.CatalogId) + "\", \"mod_folder\": \"" + Esc(t.ModFolder)
                    + "\", \"switch_path\": \"" + Esc(t.SwitchPath) + "\", \"disabled\": " + (t.Disabled ? "true" : "false") + " }" + (i < d.ToggleStates.Count - 1 ? "," : "") + "\r\n");
            }
            sb.Append("  ],\r\n");

            sb.Append("  \"preferences\": {\r\n");
            var pk = d.Preferences.Keys.Where(k => AllowedPrefs.Contains(k, StringComparer.OrdinalIgnoreCase)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = 0; i < pk.Count; i++)
                sb.Append("    \"" + Esc(pk[i]) + "\": \"" + Esc(d.Preferences[pk[i]]) + "\"" + (i < pk.Count - 1 ? "," : "") + "\r\n");
            sb.Append("  }\r\n}\r\n");
            return sb.ToString();
        }

        public static bool ContainsSensitiveData(string json)
        {
            json = json ?? "";
            if (SensitiveRx.IsMatch(json)) return true;
            // Custom component objects / notes never legitimately contain IPs; flag any IPv4 literal.
            return IpRx.IsMatch(json);
        }

        public static void ExportToFile(string path, PortableConfigData d)
        {
            string json = Serialize(d);
            if (ContainsSensitiveData(json))
                throw new InvalidOperationException("Export blocked: the portable config would contain connection details or credentials.");
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }

        static string ExtractObject(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\{");
            if (!m.Success) return null;
            int start = m.Index + m.Length - 1;
            int depth = 0; bool inStr = false;
            for (int i = start; i < json.Length; i++)
            {
                char ch = json[i];
                if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
                if (ch == '"') inStr = true;
                else if (ch == '{') depth++;
                else if (ch == '}') { depth--; if (depth == 0) return json.Substring(start, i - start + 1); }
            }
            return null;
        }

        public static PortableConfigData Parse(string json, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(json)) { error = "The file is empty."; return null; }
            string fmt = JsonLite.Str(json, "format");
            if (!string.Equals(fmt, FormatId, StringComparison.Ordinal))
            { error = "This is not a Switch Mods Auto-Updater portable config file."; return null; }
            var sv = Regex.Match(json, "\"schema_version\"\\s*:\\s*(\\d+)");
            int schema = sv.Success ? int.Parse(sv.Groups[1].Value) : 0;
            if (schema < 1 || schema > SchemaVersion) { error = "Unsupported portable config schema version (" + schema + ")."; return null; }
            if (!json.TrimEnd().EndsWith("}", StringComparison.Ordinal)) { error = "The file is incomplete or damaged."; return null; }
            var d = new PortableConfigData { SchemaVersion = schema, AppVersion = JsonLite.Str(json, "app_version"), ExportedAt = JsonLite.Str(json, "exported_at") };
            try
            {
                string body = ExtractObject(json, "link_source_overrides");
                if (body != null)
                    foreach (var kv in JsonLite.Members(body))
                    {
                        if (!kv.Value.TrimStart().StartsWith("{")) continue;
                        var c = new CustomSource { Id = kv.Key };
                        c.Repo = JsonLite.Str(kv.Value, "repo");
                        c.Mode = JsonLite.Str(kv.Value, "mode"); if (c.Mode != "bundle") c.Mode = "single";
                        c.BundleId = JsonLite.Str(kv.Value, "bundle_id");
                        c.MemberFile = JsonLite.Str(kv.Value, "member_file");
                        c.Note = JsonLite.Str(kv.Value, "note");
                        c.Tag = JsonLite.Str(kv.Value, "tag");
                        if (c.Repo.Length > 0) d.LinkSourceOverrides[kv.Key] = c;
                    }
                foreach (var o in JsonLite.Objects(json, "gamebanana_mappings"))
                {
                    var m = new GbModMapping
                    {
                        Folder = JsonLite.Str(o, "folder"), ModId = JsonLite.Str(o, "mod_id"), Url = JsonLite.Str(o, "url"), Name = JsonLite.Str(o, "name"),
                        InstalledVersion = JsonLite.Str(o, "installed_version"), InstalledMd5 = JsonLite.Str(o, "installed_md5"), Upload = UploadLinkV2218.ReadJson(o)
                    };
                    var dm = Regex.Match(o, "\"installed_date_updated\"\\s*:\\s*(\\d+)");
                    if (dm.Success) m.InstalledDateUpdated = long.Parse(dm.Groups[1].Value);
                    if (m.Folder.Length > 0 && m.ModId.Length > 0) d.GameBananaMappings[m.Folder] = m;
                }
                foreach (var o in JsonLite.Objects(json, "custom_sources"))
                    if (JsonLite.Str(o, "id").Length > 0 || JsonLite.Str(o, "name").Length > 0) d.CustomComponentsJson.Add(o.Trim());
                d.HasToggleStates = JsonLite.Bool(json, "toggle_states_recorded", false);
                foreach (var o in JsonLite.Objects(json, "toggle_states"))
                {
                    d.ToggleStates.Add(new PortableToggleState
                    {
                        Name = JsonLite.Str(o, "name"), Category = JsonLite.Str(o, "category"), CatalogId = JsonLite.Str(o, "catalog_id"),
                        ModFolder = JsonLite.Str(o, "mod_folder"), SwitchPath = JsonLite.Str(o, "switch_path"), Disabled = JsonLite.Bool(o, "disabled", false)
                    });
                }
                string prefs = ExtractObject(json, "preferences");
                if (prefs != null)
                    foreach (var kv in JsonLite.Members(prefs))
                        if (AllowedPrefs.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                            d.Preferences[kv.Key] = kv.Value.Trim().Trim('"');
            }
            catch (Exception ex) { error = "Could not read the portable config: " + ex.Message; return null; }
            return d;
        }

        public static PortableConfigData LoadFile(string path, out string error)
        {
            error = "";
            try
            {
                if (!File.Exists(path)) { error = "File not found."; return null; }
                return Parse(File.ReadAllText(path, Encoding.UTF8), out error);
            }
            catch (Exception ex) { error = "Could not open the file: " + ex.Message; return null; }
        }

        static string BackupConfigs()
        {
            string dir = Path.Combine(Base, "backups", "config_import_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(dir);
            foreach (var f in new[] { CustomSourcesPath, GbPath, CatalogPath, UiPrefsPath, SettingsPath, ToggleStatesPath })
            {
                try { if (File.Exists(f)) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), true); } catch { }
            }
            return dir;
        }

        static void WriteCustomSources(Dictionary<string, CustomSource> d)
        {
            var sb = new StringBuilder();
            sb.Append("{\r\n  \"_comment\": \"Switch Mods Auto-Updater user source links (v1.4.8). Keyed by catalog id. repo = owner/repo or a direct https URL; mode = single | bundle.\",\r\n");
            var keys = d.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = 0; i < keys.Count; i++)
            {
                var c = d[keys[i]];
                sb.Append("  \"" + Esc(keys[i]) + "\": { \"repo\": \"" + Esc(c.Repo) + "\", \"mode\": \"" + Esc(c.Mode) + "\", \"bundle_id\": \"" + Esc(c.BundleId) +
                          "\", \"member_file\": \"" + Esc(c.MemberFile) + "\", \"note\": \"" + Esc(c.Note) + "\"");
                if (!string.IsNullOrEmpty(c.Tag)) sb.Append(", \"tag\": \"" + Esc(c.Tag) + "\"");
                sb.Append(" }" + (i < keys.Count - 1 ? "," : "") + "\r\n");
            }
            sb.Append("}\r\n");
            File.WriteAllText(CustomSourcesPath, sb.ToString(), new UTF8Encoding(false));
            SourceLinkSnapshotV189.Invalidate();
        }

        // replace = false -> Merge (keeps existing local entries not present in the file).
        public static PortableImportResult Import(PortableConfigData d, bool replace)
        {
            var res = new PortableImportResult();
            if (d == null) { res.Message = "Nothing to import."; return res; }
            try
            {
                res.BackupDir = BackupConfigs();

                var custom = replace ? new Dictionary<string, CustomSource>(StringComparer.OrdinalIgnoreCase) : LoadCustomHere();
                foreach (var kv in d.LinkSourceOverrides) { custom[kv.Key] = kv.Value; res.LinkOverridesApplied++; }
                WriteCustomSources(custom);

                var gb = replace ? new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase) : GameBananaClient.LoadMappings(GbPath);
                foreach (var kv in d.GameBananaMappings) { gb[kv.Key] = kv.Value; res.GbMappingsApplied++; }
                GameBananaClient.SaveMappings(gb, GbPath);

                if (d.CustomComponentsJson.Count > 0 || replace)
                {
                    var cat = Catalog.Load();
                    if (replace) cat.RemoveAll(e => e.Custom);
                    foreach (var o in d.CustomComponentsJson)
                    {
                        string id = JsonLite.Str(o, "id");
                        if (id.Length == 0) id = JsonLite.Str(o, "name").ToLowerInvariant().Replace(" ", "-");
                        var existing = cat.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
                        if (existing != null && !existing.Custom) continue;   // never overwrite built-in catalog entries
                        var ce = existing ?? new CatalogEntry();
                        ce.Id = id;
                        ce.Name = JsonLite.Str(o, "name");
                        ce.Category = JsonLite.Str(o, "category"); if (ce.Category.Length == 0) ce.Category = "Smash Plugin";
                        ce.Repo = JsonLite.Str(o, "repo");
                        ce.UpdateType = JsonLite.Str(o, "update_type"); if (ce.UpdateType.Length == 0) ce.UpdateType = "Wi-Fi Push";
                        ce.VersionMode = JsonLite.Str(o, "version"); if (ce.VersionMode.Length == 0) ce.VersionMode = "unknown";
                        ce.Enabled = JsonLite.Bool(o, "enabled", true);
                        ce.Custom = true;
                        string det = o; int di = o.IndexOf("\"detect\"", StringComparison.Ordinal); if (di >= 0) det = o.Substring(di);
                        ce.Files = JsonLite.Arr(det, "files"); ce.Patterns = JsonLite.Arr(det, "patterns"); ce.Paths = JsonLite.Arr(det, "paths");
                        if (existing == null) cat.Add(ce);
                        res.CustomComponentsApplied++;
                    }
                    Catalog.Save(cat);
                }

                if (d.HasToggleStates || d.ToggleStates.Count > 0)
                {
                    var merged = new Dictionary<string, PortableToggleState>(StringComparer.OrdinalIgnoreCase);
                    if (!replace)
                        foreach (var t in LoadSavedToggleStates()) merged[t.Key] = t;
                    foreach (var t in d.ToggleStates) merged[t.Key] = t;
                    SaveToggleStates(merged.Values.ToList());
                    res.ToggleStatesSaved = d.ToggleStates.Count;
                }

                foreach (var kv in d.Preferences)
                    if (ApplyPref(kv.Key, kv.Value)) res.PrefsApplied++;

                res.Ok = true;
                res.Message = (replace ? "Replaced" : "Merged") + " config: " + res.LinkOverridesApplied + " Link Source override(s), " + res.GbMappingsApplied
                    + " GameBanana mapping(s), " + res.CustomComponentsApplied + " custom source(s), " + res.ToggleStatesSaved + " toggle state(s), " + res.PrefsApplied + " preference(s).";
            }
            catch (Exception ex) { res.Ok = false; res.Message = "Import failed: " + ex.Message; }
            return res;
        }

        static string InsertSetting(string j, string member)
        {
            int i = j.IndexOf('{');
            if (i < 0) return "{\r\n  " + member + "\r\n}\r\n";
            return j.Substring(0, i + 1) + "\r\n  " + member + "," + j.Substring(i + 1);
        }

        static bool ApplyPref(string key, string val)
        {
            try
            {
                val = (val ?? "").Trim();
                if (key.Equals("compact_mode", StringComparison.OrdinalIgnoreCase))
                {
                    File.WriteAllText(UiPrefsPath, "{\r\n  \"compact_mode\": " + (val.Equals("true", StringComparison.OrdinalIgnoreCase) ? "true" : "false") + "\r\n}\r\n", new UTF8Encoding(false));
                    return true;
                }
                if (key.Equals("max_backup_count", StringComparison.OrdinalIgnoreCase) || key.Equals("max_backup_size_mb", StringComparison.OrdinalIgnoreCase))
                {
                    int n; if (!int.TryParse(val, out n) || n < 0) return false;
                    string j = File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath) : "{\r\n}\r\n";
                    var rx = new Regex("\"" + key + "\"\\s*:\\s*\\d+");
                    if (rx.IsMatch(j)) j = rx.Replace(j, "\"" + key + "\": " + n, 1);
                    else j = InsertSetting(j, "\"" + key + "\": " + n);
                    File.WriteAllText(SettingsPath, j, new UTF8Encoding(false));
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static void SaveToggleStates(List<PortableToggleState> list)
        {
            var sb = new StringBuilder();
            sb.Append("{\r\n  \"_comment\": \"Toggle states imported from a portable config (v1.4.18). Recorded only; the Switch is never changed automatically.\",\r\n  \"toggle_states\": [\r\n");
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                sb.Append("    { \"name\": \"" + Esc(t.Name) + "\", \"category\": \"" + Esc(t.Category) + "\", \"catalog_id\": \"" + Esc(t.CatalogId) + "\", \"mod_folder\": \"" + Esc(t.ModFolder)
                    + "\", \"switch_path\": \"" + Esc(t.SwitchPath) + "\", \"disabled\": " + (t.Disabled ? "true" : "false") + " }" + (i < list.Count - 1 ? "," : "") + "\r\n");
            }
            sb.Append("  ]\r\n}\r\n");
            File.WriteAllText(ToggleStatesPath, sb.ToString(), new UTF8Encoding(false));
        }

        public static List<PortableToggleState> LoadSavedToggleStates()
        {
            var res = new List<PortableToggleState>();
            try
            {
                if (!File.Exists(ToggleStatesPath)) return res;
                foreach (var o in JsonLite.Objects(File.ReadAllText(ToggleStatesPath), "toggle_states"))
                    res.Add(new PortableToggleState
                    {
                        Name = JsonLite.Str(o, "name"), Category = JsonLite.Str(o, "category"), CatalogId = JsonLite.Str(o, "catalog_id"),
                        ModFolder = JsonLite.Str(o, "mod_folder"), SwitchPath = JsonLite.Str(o, "switch_path"), Disabled = JsonLite.Bool(o, "disabled", false)
                    });
            }
            catch { }
            return res;
        }

        // Compares imported toggle states with current rows; returns differences. Never touches the Switch.
        public static List<string> DiffToggleStates(IEnumerable<PortableToggleState> imported, IEnumerable<ComponentRow> currentRows)
        {
            var diffs = new List<string>();
            if (imported == null || currentRows == null) return diffs;
            var cur = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in currentRows.Where(r => r != null))
            {
                var t = StateOf(r);
                cur[t.Key] = t.Disabled;
                if (!string.IsNullOrEmpty(r.Component)) cur["name:" + r.Component.ToLowerInvariant()] = t.Disabled;
            }
            foreach (var t in imported)
            {
                bool now;
                if (cur.TryGetValue(t.Key, out now) || cur.TryGetValue("name:" + (t.Name ?? "").ToLowerInvariant(), out now))
                {
                    if (now != t.Disabled)
                        diffs.Add((t.ModFolder.Length > 0 ? t.ModFolder : t.Name) + ": currently " + (now ? "Disabled" : "Enabled") + " -> config says " + (t.Disabled ? "Disabled" : "Enabled"));
                }
            }
            return diffs;
        }
    }
}
