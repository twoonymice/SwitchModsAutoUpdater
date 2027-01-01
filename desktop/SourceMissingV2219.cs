// v2.2.19 (Eric): flag linked mods whose GameBanana source is missing (page deleted, 404, withheld/private/trashed,
// or the linked upload no longer exists) as "Source missing – scan again". Never unlinks and never scans automatically.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace SwitchAutoUpdater
{
    public enum GbSourceStateV2219 { Ok, Missing, Transient }

    public static class SourceMissingV2219
    {
        public const string StatusText = "Source missing – scan again";
        public static Func<string, GbSourceStateV2219> StateHookForTest;   // overrides the page state for a mod id

        static string Get(string url, out int code)
        {
            code = 0;
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Accept = "application/json";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 15000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    code = (int)resp.StatusCode;
                    return sr.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                var hr = wex.Response as HttpWebResponse;
                code = hr != null ? (int)hr.StatusCode : -1;   // -1: network failure, timeout, DNS
                try { if (hr != null) hr.Close(); } catch { }
                return null;
            }
            catch { code = -1; return null; }
        }

        static bool Flag(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json ?? "", "\"" + key + "\"\\s*:\\s*(true|false)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success && m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        // Page state of a GameBanana submission. Only a definite answer (404 on every model, or withheld / private / trashed) is Missing.
        public static GbSourceStateV2219 CheckPage(string modId)
        {
            modId = GameBananaClient.ExtractModId(modId);
            if (string.IsNullOrEmpty(modId)) return GbSourceStateV2219.Transient;
            if (StateHookForTest != null) return StateHookForTest(modId);
            if (GameBananaClient.ProfileFetchHook != null)
            {
                try { return GameBananaClient.ProfileFetchHook(modId) != null ? GbSourceStateV2219.Ok : GbSourceStateV2219.Transient; } catch { return GbSourceStateV2219.Transient; }
            }
            bool transient = false;
            foreach (var model in new[] { "Mod", "Wip", "Sound" })
            {
                int code;
                string json = Get("https://gamebanana.com/apiv11/" + model + "/" + modId + "/ProfilePage", out code);
                if (code == 200 && !string.IsNullOrEmpty(json) && json.Contains("_idRow"))
                {
                    bool hidden = Flag(json, "_bIsTrashed") || Flag(json, "_bIsWithheld") || (Flag(json, "_bIsPrivate") && !Flag(json, "_bAccessorIsSubmitter"));
                    return hidden ? GbSourceStateV2219.Missing : GbSourceStateV2219.Ok;
                }
                if (code == 404) continue;   // not this submission type
                transient = true;            // 429, 5xx, network errors, unexpected bodies
            }
            return transient ? GbSourceStateV2219.Transient : GbSourceStateV2219.Missing;
        }

        // True when the saved upload link points at a file that the page no longer offers.
        public static bool LinkedUploadMissing(GbModProfile prof, GbModMapping mapping)
        {
            try
            {
                if (prof == null || mapping == null || mapping.Upload == null || !mapping.Upload.Resolved) return false;
                if (!string.IsNullOrEmpty(mapping.Upload.ModId) && mapping.Upload.ModId != (prof.ModId ?? "")) return false;
                if (prof.Files == null) return false;
                return UploadMatchV2218.FileFor(prof, mapping.Upload) == null;
            }
            catch { return false; }
        }

        public static bool IsFlagged(ComponentRow row)
        {
            return row != null && string.Equals((row.Status ?? "").Trim(), StatusText, StringComparison.Ordinal);
        }

        // Called from the update check after the linked GameBanana page was fetched.
        public static void ApplyAfterUpdateCheck(ComponentRow row, string gbId, GbModProfile prof, GbModMapping mapping)
        {
            try
            {
                if (row == null || string.IsNullOrEmpty(gbId)) return;
                bool missing;
                if (prof == null) missing = CheckPage(gbId) == GbSourceStateV2219.Missing;
                else missing = HiddenProfile(prof) || LinkedUploadMissing(prof, mapping ?? UploadMatchV2218.GetMapping(GbLinkHelper.FolderOf(row)));
                if (!missing) return;
                row.Status = StatusText;
                row.StatusKind = "error";
                row.LatestTip = "The linked GameBanana source (#" + gbId + ") is missing, deleted, private or no longer has the linked file. Right-click the mod and choose \"Deep Scan again\" to find its source. The link is kept.";
            }
            catch { }
        }

        // v2.2.20: Smash plugins linked to GameBanana get the same flag. Plugins are re-linked through Link Sources.
        public static void ApplyToPluginRowsV2220(List<ComponentRow> rows)
        {
            if (rows == null) return;
            Dictionary<string, GbModMapping> map = null;
            try { map = GameBananaClient.LoadMappings(); } catch { }
            foreach (var row in rows)
            {
                try
                {
                    if (row == null || row.IsCosmeticMod) continue;
                    if (row.IsDisabled && !DisabledModsV2223.IncludeInLinking) continue;   // v2.2.23
                    if (!LinkSourceDialog.IsSmashPluginRow(row)) continue;
                    string id = (row.GameBananaId ?? "").Trim();
                    GbModMapping m = null;
                    if (map != null) map.TryGetValue(GbLinkHelper.FolderOf(row), out m);
                    if (id.Length == 0 && m != null) id = (m.ModId ?? "").Trim();
                    if (id.Length == 0) continue;
                    GbModProfile prof = null;
                    try { prof = GameBananaClient.FetchProfile(id, true); } catch { prof = null; }
                    ApplyAfterUpdateCheck(row, id, prof, m);
                    if (IsFlagged(row))
                        row.LatestTip = "The linked GameBanana source (#" + id + ") is missing, deleted, private or no longer has the linked file. Right-click the plugin and choose \"Link Source…\" to link it again. The link is kept.";
                }
                catch { }
            }
        }

        public static bool IsPluginRowV2220(ComponentRow row)
        {
            try { return row != null && !row.IsCosmeticMod && LinkSourceDialog.IsSmashPluginRow(row); } catch { return false; }
        }

        static readonly Dictionary<string, bool> hiddenById = new Dictionary<string, bool>();
        public static void NoteProfileJson(string modId, string json)
        {
            try
            {
                bool hidden = Flag(json, "_bIsTrashed") || Flag(json, "_bIsWithheld") || (Flag(json, "_bIsPrivate") && !Flag(json, "_bAccessorIsSubmitter"));
                lock (hiddenById) hiddenById[modId ?? ""] = hidden;
            }
            catch { }
        }
        static bool HiddenProfile(GbModProfile prof)
        {
            if (prof == null) return false;
            lock (hiddenById) { bool h; return hiddenById.TryGetValue(prof.ModId ?? "", out h) && h; }
        }
    }
}
