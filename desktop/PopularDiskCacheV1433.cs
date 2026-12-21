// v1.4.33: persistent per-mode disk cache for the Popular Mods browser, so reopening the window (even after restarting the
// app) shows the last results instantly while a stale list is refreshed silently in the background.
// TTLs: Most Starred (All-Time) 6 h, Hot / Trending 45 min, Recently Updated 45 min; manual Refresh always forces a fresh pull.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SwitchAutoUpdater
{
    public static class PopularDiskCacheV1433
    {
        static readonly object Gate = new object();
        public static bool DisabledForTest = false;   // lets older suites exercise the uncached cold-load path

        public static string CacheDir { get { return PopularModsV1421.CacheDirOverride ?? (!string.IsNullOrEmpty(Program.BaseDir) ? Program.BaseDir : AppDomain.CurrentDomain.BaseDirectory); } }

        public static string FileFor(bool smash, string mode)
        {
            var sb = new StringBuilder();
            foreach (char c in mode ?? "") sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
            return Path.Combine(CacheDir, "popular_modes_cache_" + (smash ? "smash_" : "switch_") + sb.ToString().Trim('_') + ".json");
        }

        public static TimeSpan Ttl(bool smash, string mode)
        {
            if (!smash && mode == PopularModsV1421.GhStars) return TimeSpan.FromHours(6);
            return TimeSpan.FromMinutes(45);
        }

        public static void Save(bool smash, string mode, PopularResult res)
        {
            if (DisabledForTest || res == null || !res.Ok || res.Source != "live") return;
            lock (Gate)
            {
                try
                {
                    var d = new Dictionary<string, object>();
                    d["savedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                    d["mode"] = mode;
                    d["source"] = res.Source;
                    d["note"] = res.Note ?? "";
                    var items = new List<object>();
                    foreach (var e in res.Items)
                    {
                        var m = new Dictionary<string, object>();
                        m["Rank"] = e.Rank; m["Id"] = e.Id; m["Model"] = e.Model; m["Name"] = e.Name; m["Author"] = e.Author;
                        m["Category"] = e.Category; m["Description"] = e.Description; m["ThumbnailUrl"] = e.ThumbnailUrl;
                        m["PageUrl"] = e.PageUrl; m["InstallUrl"] = e.InstallUrl; m["Likes"] = e.Likes; m["Views"] = e.Views;
                        m["Downloads"] = e.Downloads; m["Stars"] = e.Stars;
                        m["Updated"] = e.Updated.HasValue ? e.Updated.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) : "";
                        m["AddedUtc"] = e.AddedUtc.HasValue ? e.AddedUtc.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) : "";
                        m["Period"] = e.Period; m["WifiSafe"] = e.WifiSafe.HasValue ? (object)e.WifiSafe.Value : null;
                        m["SafetyLevel"] = e.SafetyLevel; m["SafetyLabel"] = e.SafetyLabel; m["SafetyReason"] = e.SafetyReason;
                        m["LatestTag"] = e.LatestTag; m["CatalogId"] = e.CatalogId; m["Repo"] = e.Repo;
                        items.Add(m);
                    }
                    d["items"] = items;
                    string json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.Serialize(d);
                    string path = FileFor(smash, mode);
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, json, new UTF8Encoding(false));
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                }
                catch { }
            }
        }

        static string S(Dictionary<string, object> m, string k) { object v; return m.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        static long L(Dictionary<string, object> m, string k) { object v; try { return m.TryGetValue(k, out v) && v != null ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : -1; } catch { return -1; } }
        static DateTime? D(Dictionary<string, object> m, string k)
        {
            string s = S(m, k);
            DateTime dt;
            if (s.Length > 0 && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dt)) return dt.ToUniversalTime();
            return null;
        }

        // Returns the cached result (fresh copies of the entries) or null. age = how old the cache is.
        public static PopularResult Load(bool smash, string mode, out TimeSpan age)
        {
            age = TimeSpan.MaxValue;
            if (DisabledForTest) return null;
            lock (Gate)
            {
                try
                {
                    string path = FileFor(smash, mode);
                    if (!File.Exists(path)) return null;
                    var root = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
                    if (root == null) return null;
                    DateTime saved;
                    if (!DateTime.TryParse(S(root, "savedUtc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out saved)) return null;
                    age = DateTime.UtcNow - saved.ToUniversalTime();
                    var res = new PopularResult { Source = "live", Note = S(root, "note"), FetchedAt = saved.ToLocalTime() };
                    object raw;
                    var arr = root.TryGetValue("items", out raw) ? raw as IEnumerable : null;
                    if (arr != null)
                        foreach (var o in arr)
                        {
                            var m = o as Dictionary<string, object>;
                            if (m == null) continue;
                            var e = new PopularModEntry();
                            e.Rank = (int)L(m, "Rank"); e.Id = S(m, "Id"); e.Model = S(m, "Model"); e.Name = S(m, "Name"); e.Author = S(m, "Author");
                            e.Category = S(m, "Category"); e.Description = S(m, "Description"); e.ThumbnailUrl = S(m, "ThumbnailUrl");
                            e.PageUrl = S(m, "PageUrl"); e.InstallUrl = S(m, "InstallUrl"); e.Likes = L(m, "Likes"); e.Views = L(m, "Views");
                            e.Downloads = L(m, "Downloads"); e.Stars = L(m, "Stars"); e.Updated = D(m, "Updated"); e.AddedUtc = D(m, "AddedUtc");
                            e.Period = S(m, "Period");
                            object w; if (m.TryGetValue("WifiSafe", out w) && w is bool) e.WifiSafe = (bool)w;
                            e.SafetyLevel = S(m, "SafetyLevel"); e.SafetyLabel = S(m, "SafetyLabel"); e.SafetyReason = S(m, "SafetyReason");
                            e.LatestTag = S(m, "LatestTag"); e.CatalogId = S(m, "CatalogId"); e.Repo = S(m, "Repo");
                            // v1.4.34: re-assess cached Smash entries so lists saved by 1.4.33 (all "Wi-Fi Unknown") pick up the new rules immediately.
                            if (smash) PopularModsV1421.AssessSmash(e);
                            res.Items.Add(e);
                        }
                    return res.Ok ? res : null;
                }
                catch { return null; }
            }
        }

        public static bool IsFresh(bool smash, string mode, TimeSpan age) { return age <= Ttl(smash, mode); }
    }
}
