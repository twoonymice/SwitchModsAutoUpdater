// v1.4.23: Instant offline-first mod list cache + progressive in-place reconciliation.
// Stores lightweight local row metadata (no credentials) in mod_list_cache.json so both Switch Mods and
// Smash Mods populate immediately on startup / page switch with "Loading…" in online-dependent columns while
// background online checks run without blocking the UI or resetting scroll/sort/filter/collapsed state.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class ModListCacheV1423
    {
        public const string LoadingText = "Loading…";

        public static string CachePath
        {
            get { return EmulatorModeV200.StatePath("mod_list_cache.json", Path.Combine(Program.BaseDir ?? ".", "mod_list_cache.json")); }
        }

        public static string PageKey(bool isSmash)
        {
            return isSmash ? "smash" : "switch";
        }

        // Stable identity key for reconciling cached rows with fresh Switch scan rows in place.
        public static string RowIdentityKey(ComponentRow r)
        {
            if (r == null) return "";
            if (!string.IsNullOrEmpty(r.SwitchPath)) return "p:" + r.SwitchPath.Replace('\\', '/').Trim('/').ToLowerInvariant();
            if (!string.IsNullOrEmpty(r.CatalogId)) return "c:" + r.CatalogId.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(r.ModFolder)) return "m:" + r.ModFolder.Trim().ToLowerInvariant();
            return "n:" + (r.Component ?? "").Trim().ToLowerInvariant();
        }

        public static bool NeedsOnlineCheck(ComponentRow r)
        {
            if (r == null || r.IsDisabled) return false;
            if (r.IsCosmeticMod) return true;
            if (!string.IsNullOrEmpty(r.Repo)) return true;
            if (!string.IsNullOrEmpty(r.GameBananaId)) return true;
            var eff = SourceLinks.ResolveRow(r);
            return eff != null && !eff.Unlinked;
        }

        // Marks online-dependent columns ("Latest", online "Status", and online-dependent "Compatibility")
        // as "Loading…" immediately while preserving all offline metadata (Installed, Safety, Toggle, etc.).
        public static void MarkRowLoading(ComponentRow r)
        {
            if (r == null) return;
            if (r.IsDisabled) return;
            if (NeedsOnlineCheck(r))
            {
                r.Latest = LoadingText;
                r.Status = LoadingText;
                r.StatusKind = "checking";
                if (string.IsNullOrEmpty(r.Compat) || r.Compat == "—" || r.Compat.IndexOf("Checking", StringComparison.OrdinalIgnoreCase) >= 0)
                    r.Compat = LoadingText;
            }
        }

        public static void MarkRowsLoading(IEnumerable<ComponentRow> rows)
        {
            if (rows == null) return;
            foreach (var r in rows) MarkRowLoading(r);
        }

        // Reconciles fresh local rows into an existing displayed list IN PLACE (updating matching ComponentRow
        // instances via CopyFrom so WPF DataGrid never resets scroll, selection, collapsed groups, filter, or sort).
        public static List<ComponentRow> ReconcileInPlace(List<ComponentRow> target, IList<ComponentRow> freshRows, Action<ComponentRow> onAdd, Action<ComponentRow> onRemove)
        {
            var byKey = new Dictionary<string, ComponentRow>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in target)
            {
                string k = RowIdentityKey(r);
                if (k.Length > 0 && !byKey.ContainsKey(k)) byKey[k] = r;
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ordered = new List<ComponentRow>();
            foreach (var f in freshRows)
            {
                string k = RowIdentityKey(f);
                seen.Add(k);
                ComponentRow ex;
                if (k.Length > 0 && byKey.TryGetValue(k, out ex))
                {
                    ex.CopyFrom(f);
                    ordered.Add(ex);
                }
                else
                {
                    target.Add(f);
                    if (onAdd != null) onAdd(f);
                    ordered.Add(f);
                }
            }
            for (int i = target.Count - 1; i >= 0; i--)
            {
                string k = RowIdentityKey(target[i]);
                if (!seen.Contains(k))
                {
                    var rem = target[i];
                    target.RemoveAt(i);
                    if (onRemove != null) onRemove(rem);
                }
            }
            return ordered;
        }

        static string Esc(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        static string Unesc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    if (n == 'n') sb.Append('\n');
                    else if (n == 'r') sb.Append('\r');
                    else if (n == 't') sb.Append('\t');
                    else sb.Append(n);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        static string StrField(string obj, string key)
        {
            var m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Unesc(m.Groups[1].Value) : "";
        }

        static bool BoolField(string obj, string key)
        {
            var m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)");
            return m.Success && m.Groups[1].Value == "true";
        }

        static int IntField(string obj, string key)
        {
            var m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            int v; return m.Success && int.TryParse(m.Groups[1].Value, out v) ? v : 0;
        }

        static string SerializeRow(ComponentRow r)
        {
            var sb = new StringBuilder();
            sb.Append("{");
            sb.Append("\"component\":\"").Append(Esc(r.Component)).Append("\",");
            sb.Append("\"installed\":\"").Append(Esc(r.Installed)).Append("\",");
            sb.Append("\"latest\":\"").Append(Esc(r.Latest)).Append("\",");
            sb.Append("\"status\":\"").Append(Esc(r.Status)).Append("\",");
            sb.Append("\"statusKind\":\"").Append(Esc(r.StatusKind)).Append("\",");
            sb.Append("\"updateType\":\"").Append(Esc(r.UpdateType)).Append("\",");
            sb.Append("\"onSwitch\":\"").Append(Esc(r.OnSwitch)).Append("\",");
            sb.Append("\"compat\":\"").Append(Esc(r.Compat)).Append("\",");
            sb.Append("\"category\":\"").Append(Esc(r.Category)).Append("\",");
            sb.Append("\"switchPath\":\"").Append(Esc(r.SwitchPath)).Append("\",");
            sb.Append("\"catalogId\":\"").Append(Esc(r.CatalogId)).Append("\",");
            sb.Append("\"repo\":\"").Append(Esc(r.Repo)).Append("\",");
            sb.Append("\"asset\":\"").Append(Esc(r.Asset)).Append("\",");
            sb.Append("\"targetPath\":\"").Append(Esc(r.TargetPath)).Append("\",");
            sb.Append("\"safetyLevel\":\"").Append(Esc(r.SafetyLevel)).Append("\",");
            sb.Append("\"safetyLabel\":\"").Append(Esc(r.SafetyLabel)).Append("\",");
            sb.Append("\"safetyReason\":\"").Append(Esc(r.SafetyReason)).Append("\",");
            sb.Append("\"conflictCount\":").Append(r.ConflictCount).Append(",");
            sb.Append("\"conflictLevel\":\"").Append(Esc(r.ConflictLevel)).Append("\",");
            sb.Append("\"conflictLabel\":\"").Append(Esc(r.ConflictLabel)).Append("\",");
            sb.Append("\"conflictTip\":\"").Append(Esc(r.ConflictTip)).Append("\",");
            sb.Append("\"isCosmeticMod\":").Append(r.IsCosmeticMod ? "true" : "false").Append(",");
            sb.Append("\"isDisabled\":").Append(r.IsDisabled ? "true" : "false").Append(",");
            sb.Append("\"gameBananaId\":\"").Append(Esc(r.GameBananaId)).Append("\",");
            sb.Append("\"gameBananaUrl\":\"").Append(Esc(r.GameBananaUrl)).Append("\",");
            sb.Append("\"modSubType\":\"").Append(Esc(r.ModSubType)).Append("\",");
            sb.Append("\"modAuthors\":\"").Append(Esc(r.ModAuthors)).Append("\",");
            sb.Append("\"modFolder\":\"").Append(Esc(r.ModFolder)).Append("\",");
            sb.Append("\"companionPaths\":\"").Append(Esc(r.CompanionPaths)).Append("\"");
            sb.Append("}");
            return sb.ToString();
        }

        static ComponentRow DeserializeRow(string obj)
        {
            var r = new ComponentRow
            {
                Component = StrField(obj, "component"),
                Installed = StrField(obj, "installed"),
                Latest = StrField(obj, "latest"),
                Status = StrField(obj, "status"),
                StatusKind = StrField(obj, "statusKind"),
                UpdateType = StrField(obj, "updateType"),
                OnSwitch = StrField(obj, "onSwitch"),
                Compat = StrField(obj, "compat"),
                Category = StrField(obj, "category"),
                SwitchPath = StrField(obj, "switchPath"),
                CatalogId = StrField(obj, "catalogId"),
                Repo = StrField(obj, "repo"),
                Asset = StrField(obj, "asset"),
                TargetPath = StrField(obj, "targetPath"),
                SafetyLevel = StrField(obj, "safetyLevel"),
                SafetyLabel = StrField(obj, "safetyLabel"),
                SafetyReason = StrField(obj, "safetyReason"),
                ConflictCount = IntField(obj, "conflictCount"),
                ConflictLevel = StrField(obj, "conflictLevel"),
                ConflictLabel = StrField(obj, "conflictLabel"),
                ConflictTip = StrField(obj, "conflictTip"),
                IsCosmeticMod = BoolField(obj, "isCosmeticMod"),
                IsDisabled = BoolField(obj, "isDisabled"),
                GameBananaId = StrField(obj, "gameBananaId"),
                GameBananaUrl = StrField(obj, "gameBananaUrl"),
                ModSubType = StrField(obj, "modSubType"),
                ModAuthors = StrField(obj, "modAuthors"),
                ModFolder = StrField(obj, "modFolder"),
                CompanionPaths = StrField(obj, "companionPaths")
            };
            if (string.IsNullOrEmpty(r.ConflictLevel)) r.ConflictLevel = "none";
            if (string.IsNullOrEmpty(r.ConflictLabel)) r.ConflictLabel = "None";
            return r;
        }

        static Dictionary<string, List<ComponentRow>> LoadAll(string path)
        {
            var res = new Dictionary<string, List<ComponentRow>>(StringComparer.OrdinalIgnoreCase);
            res["switch"] = new List<ComponentRow>();
            res["smash"] = new List<ComponentRow>();
            try
            {
                if (!File.Exists(path)) return res;
                string txt = File.ReadAllText(path, Encoding.UTF8);
                foreach (var pk in new[] { "switch", "smash" })
                {
                    var m = Regex.Match(txt, "\"" + pk + "\"\\s*:\\s*\\[([\\s\\S]*?)\\]\\s*(?:,|\\})");
                    if (!m.Success) continue;
                    string arr = m.Groups[1].Value;
                    foreach (Match om in Regex.Matches(arr, "\\{[^{}]*\\}"))
                    {
                        var r = DeserializeRow(om.Value);
                        if (!string.IsNullOrEmpty(r.Component)) res[pk].Add(r);
                    }
                }
            }
            catch { }
            return res;
        }

        public static List<ComponentRow> Load(bool isSmash, string path = null)
        {
            var all = LoadAll(path ?? CachePath);
            List<ComponentRow> list;
            return all.TryGetValue(PageKey(isSmash), out list) ? list : new List<ComponentRow>();
        }

        public static void Save(bool isSmash, IEnumerable<ComponentRow> rows, string path = null)
        {
            try
            {
                string p = path ?? CachePath;
                var all = LoadAll(p);
                all[PageKey(isSmash)] = rows != null ? rows.Where(r => r != null && !string.IsNullOrEmpty(r.Component)).ToList() : new List<ComponentRow>();
                var sb = new StringBuilder();
                sb.AppendLine("{");
                sb.AppendLine("  \"version\": 1,");
                sb.AppendLine("  \"saved_utc\": \"" + DateTime.UtcNow.ToString("o") + "\",");
                string[] keys = new[] { "switch", "smash" };
                for (int k = 0; k < keys.Length; k++)
                {
                    string pk = keys[k];
                    var list = all[pk];
                    sb.Append("  \"").Append(pk).AppendLine("\": [");
                    for (int i = 0; i < list.Count; i++)
                    {
                        sb.Append("    ").Append(SerializeRow(list[i])).AppendLine(i + 1 < list.Count ? "," : "");
                    }
                    sb.Append("  ]").AppendLine(k + 1 < keys.Length ? "," : "");
                }
                sb.AppendLine("}");
                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
