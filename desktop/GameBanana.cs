// v1.3.0: GameBanana API v11 support for Super Smash Bros. Ultimate (game ID 6498) cosmetic mods in /ultimate/mods/.
// Strictly scoped to the Smash Mods page — never called during Switch-page startup.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class GbFileInfo
    {
        public string FileName = "";
        public string DownloadUrl = "";
        public string Md5 = "";
        public long FileSize = 0;
        public string FileId = "";   // v2.2.18: GameBanana upload id
        public string Description = "";   // v1.4.5: file description from _aFiles
        public bool IsArchived;           // v2.2.24: true when loaded from _aArchivedFiles
    }

    public class GbModProfile
    {
        public string ModId = "";
        public string Name = "";
        public string Version = "";
        public long DateUpdated = 0;
        public string ProfileUrl = "";
        public string ThumbnailUrl = "";   // v1.3.9: front-page preview image (compact size)
        public string Author = "";         // v1.4.5: _aSubmitter._sName
        public string Category = "";       // v1.4.5: _aCategory._sName
        public bool? IsWifiSafe = null;    // v1.4.15: _bIsWifiSafe / Wi-Fi Safe attribute
        public string Description = "";    // v1.4.30: _sText / _sDescription from ProfilePage
        public List<string> PreviewImageUrls = new List<string>();   // v1.4.30: all _aPreviewMedia._aImages URLs (preferring _sFile530 / _sFile)
        public List<GbFileInfo> Files = new List<GbFileInfo>();
        public List<GbFileInfo> ArchivedFiles = new List<GbFileInfo>();   // v2.2.24: older/archived uploads for Deep Scan CRC matching

        public GbFileInfo PrimaryFile
        {
            get
            {
                if (Files == null || Files.Count == 0) return null;
                var zip = Files.FirstOrDefault(f => f.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ?? Files.FirstOrDefault(f => ArchiveExtractV1761.IsSupportedArchive(f.FileName));
                return zip ?? Files[0];
            }
        }

        public string LatestDisplay
        {
            get
            {
                if (!string.IsNullOrEmpty(Version)) return Version;
                if (DateUpdated > 0)
                {
                    try { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(DateUpdated).ToString("yyyy-MM-dd"); }
                    catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                }
                return "GameBanana #" + ModId;
            }
        }
    }

    public class GbModMapping
    {
        public string Folder = "";
        public string ModId = "";
        public string Url = "";
        public string Name = "";
        public string InstalledVersion = "";
        public long InstalledDateUpdated = 0;
        public string InstalledMd5 = "";
        public string BundleId = "";   // v1.4.23: shared GameBanana pack / bundle id
        public UploadLinkV2218 Upload = null;   // v2.2.18: optional; older versions ignore it and keep the page link
    }

    public class ModInfoToml
    {
        public string DisplayName = "";
        public string Version = "";
        public string GameBananaId = "";
        public string GameBananaUrl = "";
        public string Category = "";
        public string Authors = "";       // v1.3.5: info.toml authors/author
        public string Description = "";   // v1.3.5: info.toml description
        public string Url = "";           // v1.3.5: info.toml url field as written
    }

    public static class GameBananaClient
    {
        // v1.3.5: internal JSON/HTTP helpers exposed to GameBananaDiscovery.
        public const int SsbuGameId = 6498;
        public static Func<string, GbModProfile> ProfileFetchHook = null;   // v1.3.5: self-test stub
        static readonly Dictionary<string, GbModProfile> ProfileCache = new Dictionary<string, GbModProfile>(StringComparer.OrdinalIgnoreCase);

        public static string MappingPath
        {
            get { return Path.Combine(Program.BaseDir, "gamebanana_mods.json"); }
        }

        // Extracts numeric mod ID from a GameBanana URL like https://gamebanana.com/mods/123456 or raw numeric string.
        public static string ExtractModId(string urlOrId)
        {
            if (string.IsNullOrEmpty(urlOrId)) return "";
            string s = urlOrId.Trim();
            if (Regex.IsMatch(s, @"^\d{3,10}$")) return s;
            var m = Regex.Match(s, @"gamebanana\.com/(?:mods|skins|sounds|maps|guis|effects|gamefiles|wips|sprays)/(?:download/)?(\d+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }

        // Parses ARCropolis info.toml for display_name, version, category, and any gamebanana.com/mods/<id> link.
        public static ModInfoToml ParseInfoToml(string text)
        {
            var info = new ModInfoToml();
            if (string.IsNullOrEmpty(text)) return info;
            var mName = Regex.Match(text, @"^\s*display_name\s*=\s*""([^""]+)""", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (mName.Success) info.DisplayName = mName.Groups[1].Value.Trim();
            var mVer = Regex.Match(text, @"^\s*version\s*=\s*""([^""]+)""", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (mVer.Success) info.Version = mVer.Groups[1].Value.Trim();
            var mCat = Regex.Match(text, @"^\s*category\s*=\s*""([^""]+)""", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (mCat.Success) info.Category = mCat.Groups[1].Value.Trim();
            info.Authors = GameBananaDiscovery.ParseTomlAuthors(text);
            info.Description = GameBananaDiscovery.ParseTomlDescription(text);
            info.Url = GameBananaDiscovery.ParseTomlUrl(text);
            var mGb = Regex.Match(text, @"(?:https?://)?(?:www\.)?gamebanana\.com/(mods|skins|sounds|maps|guis|effects|gamefiles|wips|sprays)/(?:download/)?(\d+)", RegexOptions.IgnoreCase);   // v1.4.14: wips/sounds too
            if (mGb.Success)
            {
                info.GameBananaId = mGb.Groups[2].Value;
                info.GameBananaUrl = "https://gamebanana.com/" + mGb.Groups[1].Value.ToLowerInvariant() + "/" + info.GameBananaId;
            }
            return info;
        }

        internal static string JsonUnescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\/", "/").Replace("\\\"", "\"").Replace("\\\\", "\\").Replace("\\n", "\n").Replace("\\r", "").Replace("\\t", "\t");
        }

        internal static string JsonEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");
        }

        internal static string JsonStr(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? JsonUnescape(m.Groups[1].Value) : "";
        }

        internal static long JsonLong(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(\\d+)");
            long v;
            return m.Success && long.TryParse(m.Groups[1].Value, out v) ? v : 0;
        }

        internal static string ExtractJsonArray(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[");
            if (!m.Success) return "";
            int start = m.Index + m.Length - 1;
            int depth = 0; bool inStr = false; bool esc = false;
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc) { esc = false; continue; }
                    if (c == '\\') { esc = true; continue; }
                    if (c == '"') inStr = false;
                }
                else
                {
                    if (c == '"') inStr = true;
                    else if (c == '[') depth++;
                    else if (c == ']') { depth--; if (depth == 0) return json.Substring(start, i - start + 1); }
                }
            }
            return "";
        }

        internal static List<string> SplitTopLevelObjects(string arrayJson)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(arrayJson)) return list;
            int depth = 0; int objStart = -1; bool inStr = false; bool esc = false;
            for (int i = 0; i < arrayJson.Length; i++)
            {
                char c = arrayJson[i];
                if (inStr)
                {
                    if (esc) { esc = false; continue; }
                    if (c == '\\') { esc = true; continue; }
                    if (c == '"') inStr = false;
                }
                else
                {
                    if (c == '"') inStr = true;
                    else if (c == '{') { if (depth == 0) objStart = i; depth++; }
                    else if (c == '}')
                    {
                        depth--;
                        if (depth == 0 && objStart >= 0) { list.Add(arrayJson.Substring(objStart, i - objStart + 1)); objStart = -1; }
                    }
                }
            }
            return list;
        }

        // Parses https://gamebanana.com/apiv11/Mod/<id>/ProfilePage JSON.
        public static GbModProfile ParseProfilePageJson(string json, string fallbackId)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var p = new GbModProfile();
            long idRow = JsonLong(json, "_idRow");
            p.ModId = idRow > 0 ? idRow.ToString() : (fallbackId ?? "");
            p.Name = JsonStr(json, "_sName");
            p.Version = JsonStr(json, "_sVersion");
            long upd = JsonLong(json, "_tsDateUpdated");
            long mod = JsonLong(json, "_tsDateModified");
            p.DateUpdated = upd > 0 ? upd : mod;
            p.ProfileUrl = JsonStr(json, "_sProfileUrl");
            p.ThumbnailUrl = ExtractPreviewThumbnail(json);
            p.PreviewImageUrls = ExtractAllPreviewImages(json);
            string rawDesc = JsonStr(json, "_sText");
            if (string.IsNullOrEmpty(rawDesc)) rawDesc = JsonStr(json, "_sDescription");
            p.Description = rawDesc;
            string subObj = ExtractJsonObjectShared(json, "_aSubmitter");
            if (subObj.Length > 0) p.Author = JsonStr(subObj, "_sName");
            string catObj = ExtractJsonObjectShared(json, "_aCategory");
            if (catObj.Length > 0) p.Category = JsonStr(catObj, "_sName");
            // v1.4.15: parse GameBanana Wi-Fi Safe metadata (_bIsWifiSafe or _aAttributes)
            var mWifi = Regex.Match(json, @"""_bIsWifiSafe""\s*:\s*(true|false)", RegexOptions.IgnoreCase);
            if (mWifi.Success) p.IsWifiSafe = string.Equals(mWifi.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
            else if (Regex.IsMatch(json, @"""_aAttributes""[^}]*""Wi-?Fi\s+Unsafe""", RegexOptions.IgnoreCase)) p.IsWifiSafe = false;
            else if (Regex.IsMatch(json, @"""_aAttributes""[^}]*""Wi-?Fi\s+Safe""", RegexOptions.IgnoreCase)) p.IsWifiSafe = true;
            if (string.IsNullOrEmpty(p.ProfileUrl) && !string.IsNullOrEmpty(p.ModId))
                p.ProfileUrl = "https://gamebanana.com/mods/" + p.ModId;

            string filesArr = ExtractJsonArray(json, "_aFiles");
            foreach (var obj in SplitTopLevelObjects(filesArr))
            {
                var fi = new GbFileInfo
                {
                    FileName = JsonStr(obj, "_sFile"),
                    DownloadUrl = JsonStr(obj, "_sDownloadUrl"),
                    Md5 = JsonStr(obj, "_sMd5Checksum"),
                    FileSize = JsonLong(obj, "_nFilesize"),
                    Description = JsonStr(obj, "_sDescription")
                };
                if (JsonLong(obj, "_idRow") > 0) fi.FileId = JsonLong(obj, "_idRow").ToString();
                if (!string.IsNullOrEmpty(fi.DownloadUrl)) p.Files.Add(fi);
            }
            string archArr = ExtractJsonArray(json, "_aArchivedFiles");
            foreach (var obj in SplitTopLevelObjects(archArr))
            {
                long fid = JsonLong(obj, "_idRow");
                string durl = JsonStr(obj, "_sDownloadUrl");
                if (string.IsNullOrEmpty(durl) && fid > 0) durl = "https://gamebanana.com/dl/" + fid;
                var fi = new GbFileInfo
                {
                    FileId = fid > 0 ? fid.ToString() : "",
                    FileName = JsonStr(obj, "_sFile"),
                    DownloadUrl = durl,
                    Md5 = JsonStr(obj, "_sMd5Checksum"),
                    FileSize = JsonLong(obj, "_nFilesize"),
                    Description = JsonStr(obj, "_sDescription"),
                    IsArchived = true
                };
                if (!string.IsNullOrEmpty(fi.DownloadUrl)) p.ArchivedFiles.Add(fi);
            }
            return string.IsNullOrEmpty(p.Name) && p.Files.Count == 0 && p.ArchivedFiles.Count == 0 ? null : p;
        }

        // v1.3.9: first preview image of a GameBanana API v11 record/profile (_aPreviewMedia._aImages[0]).
        // Prefers the compact _sFile220, then _sFile100, _sFile530, then the full _sFile. Returns "" if there is none.
        internal static string ExtractPreviewThumbnail(string json)
        {
            if (string.IsNullOrEmpty(json)) return "";
            string media = ExtractJsonObjectShared(json, "_aPreviewMedia");
            if (media.Length == 0) return "";
            string imgs = ExtractJsonArray(media, "_aImages");
            var objs = SplitTopLevelObjects(imgs);
            if (objs.Count == 0) return "";
            string img = objs[0];
            string baseUrl = JsonStr(img, "_sBaseUrl").TrimEnd('/');
            if (baseUrl.Length == 0) return "";
            foreach (var key in new[] { "_sFile220", "_sFile100", "_sFile530", "_sFile" })
            {
                string f = JsonStr(img, key).Trim().TrimStart('/');
                if (f.Length > 0) return baseUrl + "/" + f;
            }
            return "";
        }

        // v1.4.30: all preview images from _aPreviewMedia._aImages, preferring crisp _sFile530 / _sFile for ARCropolis preview.webp.
        internal static List<string> ExtractAllPreviewImages(string json)
        {
            var res = new List<string>();
            if (string.IsNullOrEmpty(json)) return res;
            string media = ExtractJsonObjectShared(json, "_aPreviewMedia");
            if (media.Length == 0) return res;
            string imgs = ExtractJsonArray(media, "_aImages");
            foreach (var img in SplitTopLevelObjects(imgs))
            {
                string baseUrl = JsonStr(img, "_sBaseUrl").TrimEnd('/');
                if (baseUrl.Length == 0) continue;
                foreach (var key in new[] { "_sFile530", "_sFile", "_sFile220", "_sFile100" })
                {
                    string f = JsonStr(img, key).Trim().TrimStart('/');
                    if (f.Length > 0)
                    {
                        string full = baseUrl + "/" + f;
                        if (!res.Contains(full)) res.Add(full);
                        break;
                    }
                }
            }
            return res;
        }

        static string ExtractJsonObjectShared(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\{");
            if (!m.Success) return "";
            int start = m.Index + m.Length - 1, depth = 0; bool inStr = false, esc = false;
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr) { if (esc) { esc = false; continue; } if (c == '\\') { esc = true; continue; } if (c == '"') inStr = false; }
                else { if (c == '"') inStr = true; else if (c == '{') depth++; else if (c == '}') { depth--; if (depth == 0) return json.Substring(start, i - start + 1); } }
                }
            return "";
        }

        internal static string HttpGet(string url)
        {
            if (DeepFileMatchV2211.BudgetDeadlineUtc != DateTime.MaxValue && !ExtraCheckConsentV2218.AllowExtraNow && DeepFileMatchV2211.BudgetExpired)
                throw new IOException("scan budget exceeded");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Accept = "application/json";
            DeepFileMatchV2211.ClampScanTimeoutV2218(req, 10000, 15000);
            try
            {
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var resp = req.GetResponse())
                using (var sr = new StreamReader(new DeepFileMatchV2211.DlBudgetStream(resp.GetResponseStream()), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex) { UploadMatchV2218.NoteUploadErrorV2225(ex); throw; }
        }

        // v1.4.14: id -> "Mod" | "Wip" | "Sound" learned from URLs the user / info.toml supplied.
        public static readonly Dictionary<string, string> ModelById = new Dictionary<string, string>();
        public static void RememberModel(string id, string url)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(url)) return;
            var m = Regex.Match(url, @"gamebanana\.com/(mods|wips|sounds)/", RegexOptions.IgnoreCase);
            if (!m.Success) return;
            string k = m.Groups[1].Value.ToLowerInvariant();
            lock (ModelById) ModelById[id] = k == "wips" ? "Wip" : k == "sounds" ? "Sound" : "Mod";
        }
        static string PreferredModel(string id)
        {
            lock (ModelById) { string m; if (id != null && ModelById.TryGetValue(id, out m)) return m; }
            return "Mod";
        }

        public static GbModProfile FetchProfile(string modId, bool useCache)
        {
            modId = ExtractModId(modId);
            if (string.IsNullOrEmpty(modId)) return null;
            if (ProfileFetchHook != null) return ProfileFetchHook(modId);   // v1.3.5: self-test stub
            if (useCache)
            {
                lock (ProfileCache)
                {
                    GbModProfile cached;
                    if (ProfileCache.TryGetValue(modId, out cached)) return cached;
                }
            }
            try
            {
                string json = null;
                // v1.4.14: submissions may be Mods, WIPs or Sounds (movesets / audio packs are often WIPs or Sounds).
                string[] models = PreferredModel(modId) == "Mod" ? new[] { "Mod", "Wip", "Sound" } : new[] { PreferredModel(modId), "Mod", "Wip", "Sound" };
                foreach (var model in models.Distinct())
                {
                    if (DeepFileMatchV2211.BudgetDeadlineUtc != DateTime.MaxValue && !ExtraCheckConsentV2218.AllowExtraNow && DeepFileMatchV2211.BudgetExpired) break;
                    if (UploadMatchV2218.StopBackgroundUploadV2225()) break;
                    try { json = HttpGet("https://gamebanana.com/apiv11/" + model + "/" + modId + "/ProfilePage"); } catch { json = null; }
                    if (!string.IsNullOrEmpty(json) && json.Contains("_idRow")) break;
                    json = null;
                }
                if (json == null) return null;
                SourceMissingV2219.NoteProfileJson(modId, json);   // v2.2.19: remember withheld / private / trashed flags
                var p = ParseProfilePageJson(json, modId);
                if (p != null) { lock (ProfileCache) ProfileCache[modId] = p; }
                return p;
            }
            catch { return null; }
        }

        static string NormalizeTitle(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Regex.Replace(s.ToLowerInvariant(), @"\[[^\]]*\]|\([^\)]*\)", " ");
            s = Regex.Replace(s, @"[^a-z0-9]+", " ").Trim();
            return s;
        }

        // v2.1.17: internal hooks for ModSourceDiscoveryV2117 exact/near-exact GameBanana SSBU search.
        internal static string HttpGetForSearchV2117(string url) { return HttpGet(url); }
        internal static string ExtractJsonArrayForV2117(string json, string key) { return ExtractJsonArray(json, key); }
        internal static List<string> SplitTopLevelObjectsForV2117(string arr) { return SplitTopLevelObjects(arr); }
        internal static string JsonStrForV2117(string obj, string key) { return JsonStr(obj, key); }
        internal static long JsonLongForV2117(string obj, string key) { return JsonLong(obj, key); }

        // High-confidence SSBU (6498) search lookup (v2.1.17: exact-raw priority, version tolerance, author match).
        public static string TryHighConfidenceSearchSsbu(string modTitle)
        {
            return ModSourceDiscoveryV2117.SearchSsbuModId(modTitle, "");
        }

        // Evaluates whether a GameBanana mod has an update compared to local info.toml / saved mapping.
        // Returns statusKind: "update" | "ok"
        public static void EvaluateStatus(GbModProfile profile, ModInfoToml toml, GbModMapping mapping, out string installedDisplay, out string latestDisplay, out string statusText, out string statusKind)
        {
            string instVer = (toml != null && !string.IsNullOrEmpty(toml.Version)) ? toml.Version : (mapping != null ? mapping.InstalledVersion : "");
            long instDate = mapping != null ? mapping.InstalledDateUpdated : 0;
            string instMd5 = mapping != null ? mapping.InstalledMd5 : "";

            installedDisplay = !string.IsNullOrEmpty(instVer) ? instVer : (instDate > 0 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(instDate).ToString("yyyy-MM-dd") : "Installed");
            latestDisplay = profile != null ? profile.LatestDisplay : "n/a";

            if (profile == null)
            {
                statusText = "Installed (local)";
                statusKind = "ok";
                return;
            }

            bool hasUpdate = false;
            if (!string.IsNullOrEmpty(instVer) && !string.IsNullOrEmpty(profile.Version))
            {
                var cmp = ReleaseChecker.Compare(profile.Version, instVer);
                if (cmp != null) hasUpdate = cmp.Value > 0;
                else hasUpdate = !string.Equals(profile.Version.Trim(), instVer.Trim(), StringComparison.OrdinalIgnoreCase);
            }
            else if (instDate > 0 && profile.DateUpdated > instDate)
            {
                hasUpdate = true;
            }
            else if (!string.IsNullOrEmpty(instMd5) && UploadMatchV2218.StatusFile(profile, mapping) != null && !string.IsNullOrEmpty(UploadMatchV2218.StatusFile(profile, mapping).Md5)
                     && !string.Equals(instMd5, UploadMatchV2218.StatusFile(profile, mapping).Md5, StringComparison.OrdinalIgnoreCase))
            {
                hasUpdate = true;
            }

            if (hasUpdate)
            {
                statusText = "Update available (GameBanana)";
                statusKind = "update";
            }
            else if (!string.IsNullOrEmpty(instVer) || instDate > 0 || !string.IsNullOrEmpty(instMd5))
            {
                statusText = "Up to date (GameBanana)";
                statusKind = "ok";
            }
            else
            {
                statusText = "Up to date (GameBanana)";   // v1.4.12: linked to GameBanana and no newer update detected -> Up to date (was "Installed")
                statusKind = "ok";
            }
        }

        // Load persistent local mapping (gamebanana_mods.json).
        public static Dictionary<string, GbModMapping> LoadMappings(string path = null)
        {
            var map = new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);
            string p = path ?? MappingPath;
            if (!File.Exists(p)) return map;
            try
            {
                string json = File.ReadAllText(p, Encoding.UTF8);
                string arr = ExtractJsonArray(json, "mods");
                foreach (var obj in SplitTopLevelObjects(arr))
                {
                    var m = new GbModMapping
                    {
                        Folder = JsonStr(obj, "folder"),
                        ModId = JsonStr(obj, "mod_id"),
                        Url = JsonStr(obj, "url"),
                        Name = JsonStr(obj, "name"),
                        InstalledVersion = JsonStr(obj, "installed_version"),
                        InstalledDateUpdated = JsonLong(obj, "installed_date_updated"),
                        InstalledMd5 = JsonStr(obj, "installed_md5"),
                        BundleId = JsonStr(obj, "bundle_id"),
                        Upload = UploadLinkV2218.ReadJson(obj)
                    };
                    if (!string.IsNullOrEmpty(m.Folder) && !string.IsNullOrEmpty(m.ModId))
                        map[m.Folder] = m;
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return map;
        }

        public static void SaveMappings(Dictionary<string, GbModMapping> map, string path = null)
        {
            string p = path ?? MappingPath;
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"mods\": [");
            var items = map.Values.OrderBy(x => x.Folder, StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = 0; i < items.Count; i++)
            {
                var m = items[i];
                sb.Append("    { ");
                sb.Append("\"folder\": \"" + JsonEscape(m.Folder) + "\", ");
                sb.Append("\"mod_id\": \"" + JsonEscape(m.ModId) + "\", ");
                sb.Append("\"url\": \"" + JsonEscape(m.Url) + "\", ");
                sb.Append("\"name\": \"" + JsonEscape(m.Name) + "\", ");
                sb.Append("\"installed_version\": \"" + JsonEscape(m.InstalledVersion) + "\", ");
                sb.Append("\"installed_date_updated\": " + m.InstalledDateUpdated + ", ");
                sb.Append("\"installed_md5\": \"" + JsonEscape(m.InstalledMd5) + "\"");
                if (!string.IsNullOrEmpty(m.BundleId)) sb.Append(", \"bundle_id\": \"" + JsonEscape(m.BundleId) + "\"");
                if (m.Upload != null && !string.IsNullOrEmpty(m.Upload.ModId) && m.Upload.ModId != (m.ModId ?? "")) m.Upload = null;
                sb.Append(UploadLinkV2218.Json("", m.Upload));
                sb.Append(i < items.Count - 1 ? " }," : " }");
                sb.AppendLine();
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            SourceLinkSnapshotV189.Invalidate();
        }

        internal static GbModProfile CachedProfileV2218(string id)
        {
            lock (ProfileCache) { GbModProfile p; return !string.IsNullOrEmpty(id) && ProfileCache.TryGetValue(id, out p) ? p : null; }
        }

        public static void SaveSingleMapping(GbModMapping entry, string path = null)
        {
            if (path == null) UploadMatchV2218.PrepareSave(entry, null, false);
            var map = LoadMappings(path);
            map[entry.Folder] = entry;
            SaveMappings(map, path);
        }

        public static void DownloadFile(string url, string destPath)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 180000;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var f = File.Create(destPath))
                s.CopyTo(f);
        }
    }
}
