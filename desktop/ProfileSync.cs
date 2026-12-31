// v1.4.0: Shared GameBanana profile & unified status JSON sync (Desktop <-> Switch SD).
// Zero credentials: never reads, writes, or transmits FTP passwords or personal tokens.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SwitchAutoUpdater
{
    public static class ProfileSync
    {
        public const string SdProfileDir = "config/switch_updater";
        public const string SdGbProfilePath = "config/switch_updater/gamebanana_mods.json";
        public const string SdStatusDir = "ultimate/autoupdater";
        public const string SdStatusJsonPath = "ultimate/autoupdater/status.json";
        public const string SdStatusTxtPath = "ultimate/autoupdater/update_status.txt";

        // Strip any accidental credentials (user:pass@host -> host).
        public static string SanitizeFtpEndpoint(string endpoint)
        {
            string s = (endpoint ?? "").Trim();
            if (s.Length == 0) return "";
            int at = s.LastIndexOf('@');
            if (at >= 0) s = s.Substring(at + 1).Trim();
            if (s.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)) s = s.Substring(6);
            int slash = s.IndexOf('/');
            if (slash >= 0) s = s.Substring(0, slash);
            return s.Trim();
        }

        public static string SerializeMappingsJson(Dictionary<string, GbModMapping> map)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"mods\": [");
            var items = (map ?? new Dictionary<string, GbModMapping>())
                .Values
                .Where(x => x != null && !string.IsNullOrEmpty(x.Folder) && !string.IsNullOrEmpty(x.ModId))
                .OrderBy(x => x.Folder, StringComparer.OrdinalIgnoreCase)
                .ToList();
            for (int i = 0; i < items.Count; i++)
            {
                var m = items[i];
                sb.Append("    { ");
                sb.Append("\"folder\": \"" + GameBananaClient.JsonEscape(m.Folder) + "\", ");
                sb.Append("\"mod_id\": \"" + GameBananaClient.JsonEscape(m.ModId) + "\", ");
                sb.Append("\"url\": \"" + GameBananaClient.JsonEscape(m.Url) + "\", ");
                sb.Append("\"name\": \"" + GameBananaClient.JsonEscape(m.Name) + "\", ");
                sb.Append("\"installed_version\": \"" + GameBananaClient.JsonEscape(m.InstalledVersion) + "\", ");
                sb.Append("\"installed_date_updated\": " + m.InstalledDateUpdated + ", ");
                sb.Append("\"installed_md5\": \"" + GameBananaClient.JsonEscape(m.InstalledMd5) + "\"");
                sb.Append(UploadLinkV2218.Json("", m.Upload));
                sb.Append(i < items.Count - 1 ? " }," : " }");
                sb.AppendLine();
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        // Merge missing folder->GameBanana links from SD card JSON into local PC mappings.
        // Local PC mappings win on conflict; SD fills in missing links. Returns count added.
        public static int MergeMappingsFromJson(Dictionary<string, GbModMapping> local, string sdJson)
        {
            if (local == null || string.IsNullOrWhiteSpace(sdJson)) return 0;
            int added = 0;
            try
            {
                string arr = GameBananaClient.ExtractJsonArray(sdJson, "mods");
                foreach (var obj in GameBananaClient.SplitTopLevelObjects(arr))
                {
                    var m = new GbModMapping
                    {
                        Folder = GameBananaClient.JsonStr(obj, "folder"),
                        ModId = GameBananaClient.JsonStr(obj, "mod_id"),
                        Url = GameBananaClient.JsonStr(obj, "url"),
                        Name = GameBananaClient.JsonStr(obj, "name"),
                        InstalledVersion = GameBananaClient.JsonStr(obj, "installed_version"),
                        InstalledDateUpdated = GameBananaClient.JsonLong(obj, "installed_date_updated"),
                        InstalledMd5 = GameBananaClient.JsonStr(obj, "installed_md5"),
                            Upload = UploadLinkV2218.ReadJson(obj)
                    };
                    if (string.IsNullOrEmpty(m.Folder) || string.IsNullOrEmpty(m.ModId)) continue;
                    if (!local.ContainsKey(m.Folder))
                    {
                        local[m.Folder] = m;
                        added++;
                    }
                }
            }
            catch { }
            return added;
        }

        // Pull missing GameBanana links from Switch SD into PC gamebanana_mods.json. Never throws.
        public static int SyncProfileFromSwitch(ISwitchFs fs, string localPath = null, List<string> log = null)
        {
            if (fs == null) return 0;
            if (EmulatorModeV200.On) return 0;   // v2.0.0
            try
            {
                var bytes = fs.ReadBytes(SdGbProfilePath, 2 * 1024 * 1024);
                if (bytes == null || bytes.Length == 0) return 0;
                string sdJson = Encoding.UTF8.GetString(bytes);
                var local = GameBananaClient.LoadMappings(localPath);
                int added = MergeMappingsFromJson(local, sdJson);
                if (added > 0)
                {
                    GameBananaClient.SaveMappings(local, localPath);
                    if (log != null) log.Add("ProfileSync: merged " + added + " GameBanana link(s) from Switch SD (" + SdGbProfilePath + ").");
                }
                return added;
            }
            catch { return 0; }
        }

        // Build unified status.json for SwitchUpdater.ovl v1.4.0 and libswitch_updater_hud.nro v1.4.0.
        public static string BuildStatusJson(
            IEnumerable<ComponentRow> switchRows,
            IEnumerable<ComponentRow> smashRows,
            Dictionary<string, GbModMapping> gbMappings,
            string ftpEndpoint,
            DateTime utcNow)
        {
            var swList = switchRows != null ? switchRows.ToList() : new List<ComponentRow>();
            var smList = smashRows != null ? smashRows.ToList() : new List<ComponentRow>();
            var map = gbMappings ?? new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);

            var swUpdates = swList.Where(r => r != null && r.StatusKind == "update").ToList();
            var smUpdates = smList.Where(r => r != null && r.StatusKind == "update").ToList();

            var linkedGb = new List<ComponentRow>();
            var seenGbIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in smList)
            {
                if (r == null || string.IsNullOrEmpty(r.GameBananaId)) continue;
                linkedGb.Add(r);
                seenGbIds.Add(r.GameBananaId);
            }

            int linkedCount = Math.Max(map.Count, linkedGb.Count);
            string localStr = utcNow.ToLocalTime().ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture);
            string utcStr = utcNow.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            string cleanFtp = SanitizeFtpEndpoint(ftpEndpoint);

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"schema_version\": 2,");
            sb.AppendLine("  \"app_version\": \"" + GameBananaClient.JsonEscape(RemoteSources.AppVersion) + "\",");
            sb.AppendLine("  \"last_checked\": \"" + GameBananaClient.JsonEscape(localStr) + "\",");
            sb.AppendLine("  \"last_checked_utc\": \"" + GameBananaClient.JsonEscape(utcStr) + "\",");
            sb.AppendLine("  \"ftp_endpoint\": \"" + GameBananaClient.JsonEscape(cleanFtp) + "\",");
            sb.AppendLine("  \"linked_gb_count\": " + linkedCount + ",");
            sb.AppendLine("  \"switch_updates_count\": " + swUpdates.Count + ",");
            sb.AppendLine("  \"smash_updates_count\": " + smUpdates.Count + ",");

            Func<ComponentRow, SafetyAssessment> safetyOf = r =>
            {
                if (r != null && !string.IsNullOrEmpty(r.SafetyLabel))
                    return new SafetyAssessment { Level = string.IsNullOrEmpty(r.SafetyLevel) ? "unknown" : r.SafetyLevel, Label = r.SafetyLabel, Reason = r.SafetyReason ?? "" };
                return SafetyClassifier.AssessRow(r);
            };

            // switch_updates
            sb.AppendLine("  \"switch_updates\": [");
            for (int i = 0; i < swUpdates.Count; i++)
            {
                var r = swUpdates[i];
                var sf = safetyOf(r);
                sb.Append("    { ");
                sb.Append("\"name\": \"" + GameBananaClient.JsonEscape(r.Component) + "\", ");
                sb.Append("\"installed\": \"" + GameBananaClient.JsonEscape(r.Installed) + "\", ");
                sb.Append("\"latest\": \"" + GameBananaClient.JsonEscape(r.Latest) + "\", ");
                sb.Append("\"status\": \"" + GameBananaClient.JsonEscape(r.Status) + "\", ");
                sb.Append("\"update_type\": \"" + GameBananaClient.JsonEscape(r.UpdateType) + "\", ");
                sb.Append("\"wifi_safe\": \"" + GameBananaClient.JsonEscape(sf.Level) + "\", ");
                sb.Append("\"wifi_label\": \"" + GameBananaClient.JsonEscape(sf.Label) + "\", ");
                sb.Append("\"wifi_warning\": \"" + GameBananaClient.JsonEscape(sf.Reason) + "\"");
                sb.AppendLine(i < swUpdates.Count - 1 ? " }," : " }");
            }
            sb.AppendLine("  ],");

            // smash_updates (Skyline plugins + linked GameBanana cosmetic mods with updates)
            sb.AppendLine("  \"smash_updates\": [");
            for (int i = 0; i < smUpdates.Count; i++)
            {
                var r = smUpdates[i];
                var sf = safetyOf(r);
                bool isGb = !string.IsNullOrEmpty(r.GameBananaId);
                sb.Append("    { ");
                sb.Append("\"name\": \"" + GameBananaClient.JsonEscape(r.Component) + "\", ");
                sb.Append("\"kind\": \"" + (isGb ? "gamebanana" : "plugin") + "\", ");
                sb.Append("\"installed\": \"" + GameBananaClient.JsonEscape(r.Installed) + "\", ");
                sb.Append("\"latest\": \"" + GameBananaClient.JsonEscape(r.Latest) + "\", ");
                sb.Append("\"status\": \"" + GameBananaClient.JsonEscape(r.Status) + "\", ");
                sb.Append("\"update_available\": true, ");
                sb.Append("\"gb_id\": \"" + GameBananaClient.JsonEscape(r.GameBananaId ?? "") + "\", ");
                sb.Append("\"wifi_safe\": \"" + GameBananaClient.JsonEscape(sf.Level) + "\", ");
                sb.Append("\"wifi_label\": \"" + GameBananaClient.JsonEscape(sf.Label) + "\", ");
                sb.Append("\"wifi_warning\": \"" + GameBananaClient.JsonEscape(sf.Reason) + "\"");
                sb.AppendLine(i < smUpdates.Count - 1 ? " }," : " }");
            }
            sb.AppendLine("  ],");

            // linked_gamebanana (all linked GameBanana mods from scan + any additional entries in map)
            var gbEntries = new List<string>();
            foreach (var r in linkedGb)
            {
                bool upd = r.StatusKind == "update";
                var sf = safetyOf(r);
                gbEntries.Add(
                    "    { "
                    + "\"name\": \"" + GameBananaClient.JsonEscape(r.Component) + "\", "
                    + "\"gb_id\": \"" + GameBananaClient.JsonEscape(r.GameBananaId) + "\", "
                    + "\"installed\": \"" + GameBananaClient.JsonEscape(r.Installed) + "\", "
                    + "\"latest\": \"" + GameBananaClient.JsonEscape(r.Latest) + "\", "
                    + "\"status\": \"" + GameBananaClient.JsonEscape(r.Status) + "\", "
                    + "\"update_available\": " + (upd ? "true" : "false") + ", "
                    + "\"wifi_safe\": \"" + GameBananaClient.JsonEscape(sf.Level) + "\", "
                    + "\"wifi_label\": \"" + GameBananaClient.JsonEscape(sf.Label) + "\", "
                    + "\"wifi_warning\": \"" + GameBananaClient.JsonEscape(sf.Reason) + "\""
                    + " }");
            }
            foreach (var m in map.Values.OrderBy(x => x.Folder, StringComparer.OrdinalIgnoreCase))
            {
                if (m == null || string.IsNullOrEmpty(m.ModId) || seenGbIds.Contains(m.ModId)) continue;
                string nm = !string.IsNullOrEmpty(m.Name) ? m.Name : m.Folder;
                gbEntries.Add(
                    "    { "
                    + "\"name\": \"" + GameBananaClient.JsonEscape(nm) + "\", "
                    + "\"gb_id\": \"" + GameBananaClient.JsonEscape(m.ModId) + "\", "
                    + "\"installed\": \"" + GameBananaClient.JsonEscape(m.InstalledVersion ?? "") + "\", "
                    + "\"latest\": \"\", "
                    + "\"status\": \"Linked (GameBanana)\", "
                    + "\"update_available\": false, "
                    + "\"wifi_safe\": \"unknown\", "
                    + "\"wifi_label\": \"Unknown\", "
                    + "\"wifi_warning\": \"Not scanned yet\""
                    + " }");
            }

            sb.AppendLine("  \"linked_gamebanana\": [");
            for (int i = 0; i < gbEntries.Count; i++)
            {
                sb.AppendLine(gbEntries[i] + (i < gbEntries.Count - 1 ? "," : ""));
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        public static string BuildLegacyStatusTxt(IEnumerable<ComponentRow> switchRows, string ftpEndpoint, DateTime localNow)
        {
            var swList = switchRows != null ? switchRows.ToList() : new List<ComponentRow>();
            var swUpdates = swList.Where(r => r != null && r.StatusKind == "update").ToList();
            string stamp = localNow.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture);
            string cleanFtp = SanitizeFtpEndpoint(ftpEndpoint);

            var sb = new StringBuilder();
            sb.AppendLine("last_checked=" + stamp);
            sb.AppendLine("status=" + (swUpdates.Count > 0 ? "UPDATE_NEEDED" : "UP_TO_DATE"));
            sb.AppendLine("link=" + (cleanFtp.Length > 0 ? ("OK (" + cleanFtp + ")") : "OK (SD)"));
            sb.AppendLine("last_pinged=" + stamp);
            foreach (var r in swUpdates)
            {
                sb.AppendLine("item=" + r.Component + ": " + r.Installed + " -> " + r.Latest + " [" + r.UpdateType + "]");
            }
            return sb.ToString();
        }

        static bool PutTextSafe(IPushTarget target, string relDir, string relPath, string content)
        {
            if (target == null) return false;
            string tmp = Path.Combine(Path.GetTempPath(), "swau_sync_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                try { target.MakeDir(relDir); } catch { }
                target.Put(relPath, tmp);
                return true;
            }
            catch { return false; }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        // Write portable gamebanana_mods.json + unified status.json (+ legacy update_status.txt if switchRows present)
        // to the Switch SD card. Silently skips if offline / read-only. Never throws.
        public static bool SyncToSwitch(
            IPushTarget target,
            IEnumerable<ComponentRow> switchRows,
            IEnumerable<ComponentRow> smashRows,
            string ftpEndpoint,
            string localMappingsPath = null,
            List<string> log = null)
        {
            if (target == null) return false;
            try
            {
                var mappings = GameBananaClient.LoadMappings(localMappingsPath);
                bool okGb = PutTextSafe(target, SdProfileDir, SdGbProfilePath, SerializeMappingsJson(mappings));
                string statusJson = BuildStatusJson(switchRows, smashRows, mappings, ftpEndpoint, DateTime.UtcNow);
                bool okStatus = PutTextSafe(target, SdStatusDir, SdStatusJsonPath, statusJson);
                if (switchRows != null && switchRows.Any())
                {
                    string txt = BuildLegacyStatusTxt(switchRows, ftpEndpoint, DateTime.Now);
                    PutTextSafe(target, SdStatusDir, SdStatusTxtPath, txt);
                }
                if (log != null && (okGb || okStatus))
                    log.Add("ProfileSync: synced profile & status.json to Switch SD.");
                return okGb && okStatus;
            }
            catch { return false; }
        }

        // Non-blocking background sync (used after scan, push, and single-row GameBanana link).
        public static void SyncAsync(
            Func<ISwitchFs> openFs,
            List<ComponentRow> switchRows,
            List<ComponentRow> smashRows,
            string ftpEndpoint)
        {
            if (openFs == null) return;
            if (EmulatorModeV200.On) return;   // v2.0.0
            var swCopy = switchRows != null ? new List<ComponentRow>(switchRows) : new List<ComponentRow>();
            var smCopy = smashRows != null ? new List<ComponentRow>(smashRows) : new List<ComponentRow>();
            var t = new Thread(() =>
            {
                try
                {
                    var fs = openFs();
                    if (fs == null) return;
                    var target = PushEngine.Wrap(fs, null);
                    if (target == null) return;
                    SyncToSwitch(target, swCopy, smCopy, ftpEndpoint);
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
