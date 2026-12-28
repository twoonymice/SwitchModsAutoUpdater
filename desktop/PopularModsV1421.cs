// v1.4.21: live Popular Mods browsers for both pages.
//  Smash Mods : GameBanana API v11 (game 6498) — Hot / Trending, Popular (Month), All-Time Popular, Most Liked,
//               Most Downloaded, Recently Updated, Newest.
//  Switch Mods: GitHub public API — Most Starred (All-Time), Hot / Trending (Recently Active), Recently Updated,
//               with a cached / curated fallback when the unauthenticated search API is rate-limited (403/429).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SwitchAutoUpdater
{
    public class PopularModEntry
    {
        public int Rank;
        public string Id = "";            // GameBanana mod id or GitHub full name
        public string Model = "Mod";      // GameBanana: Mod | Wip
        public string Name = "";
        public string Author = "";        // GameBanana submitter or GitHub owner
        public string Category = "";
        public string Description = "";
        public string ThumbnailUrl = "";
        public string PageUrl = "";
        public string InstallUrl = "";
        public long Likes = -1, Views = -1, Downloads = -1, Stars = -1;
        public DateTime? Updated;
        public DateTime? AddedUtc;     // GameBanana _tsDateAdded
        public string Period = "";        // GameBanana TopSubs period (today/week/month/...)
        public bool? WifiSafe;
        public string SafetyLevel = "unknown", SafetyLabel = "Unknown", SafetyReason = "";
        public string LatestTag = "";
        public string CatalogId = "";
        public bool Installed;
        public string Repo = "";
        public string SourceLabelV17113 = "";   // v1.7.113 homebrew source (GitHub / hb-appstore)
        public bool OpenPageOnlyV200;     // v2.0.0: opens the official page instead of installing
        public string TargetPathV17113 = "";    // v1.7.113 SD target, e.g. switch/appstore.nro
    }

    public class PopularResult
    {
        public List<PopularModEntry> Items = new List<PopularModEntry>();
        public string Source = "live";    // live | cached | curated
        public string Note = "";
        public string Error = "";
        public DateTime FetchedAt = DateTime.Now;
        public bool Ok { get { return Error.Length == 0 && Items.Count > 0; } }
    }

    public static class PopularModsV1421
    {
        public const int TopN = 20;
        public const string ButtonLabel = "Browse Mods";
        public const string SmashButtonTip = "Browse Mods: live Top 20 Super Smash Bros. Ultimate mods from GameBanana (Hot / Trending, Popular (Month), All-Time Popular, Most Liked, Most Downloaded, Recently Updated, Newest).";
        public const string SwitchButtonTip = "Browse Mods: live Top 20 Nintendo Switch homebrew, overlays, sysmodules and CFW from GitHub (Most Starred, Hot / Trending, Recently Updated).";

        // Smash ranking modes
        public const string GbHot = "Hot / Trending";
        public const string GbMonth = "Popular (Month)";
        public const string GbAllTime = "All-Time Popular";
        public const string GbLiked = "Most Liked";
        public const string GbDownloaded = "Most Downloaded";
        public const string GbUpdated = "Recently Updated";
        public const string GbNewest = "Newest";
        public static readonly string[] SmashModes = { GbHot, GbMonth, GbAllTime, GbLiked, GbDownloaded, GbUpdated, GbNewest };

        // Switch ranking modes
        public const string GhStars = "Most Starred (All-Time)";
        public const string GhHot = "Hot / Trending (Recently Active)";
        public const string GhUpdated = "Recently Updated";
        public static readonly string[] SwitchModes = { GhStars, GhHot, GhUpdated };

        // v1.7.130 (Eric): full merge of the button groups. Every
        // menu -- Popular Switch Mods, Popular Smash Mods and
        // Popular Homebrew -- shows the SAME category/ranking
        // buttons: the homebrew categories (All Homebrew /
        // Essentials / Tools / Emulators / Media / Games & Ports)
        // plus the GitHub rankings (Most Starred, Hot / Trending
        // (Recently Active)) plus the GameBanana rankings (Hot /
        // Trending, Popular (Month), All-Time Popular, Most Liked,
        // Most Downloaded, Newest) and the shared Recently
        // Updated. Content follows the button, not the menu: a
        // homebrew category shows the curated homebrew catalog, a
        // GitHub ranking shows live GitHub Switch results and a
        // GameBanana ranking shows live Smash results, whichever
        // menu (or page) it was opened from. Recently Updated is
        // the one shared label: it follows the page the menu was
        // opened from (GameBanana from Smash, GitHub from Switch).
        public static readonly string[] MergedModesV17130 =
        {
            "All Homebrew", "Essentials", "Tools", "Emulators", "Media", "Games & Ports",
            GhStars, GhHot,
            GbHot, GbMonth, GbAllTime, GbLiked, GbDownloaded,
            "Recently Updated", GbNewest
        };
        // Mode kinds: 0 = GitHub Switch ranking, 1 = GameBanana
        // Smash ranking, 2 = curated homebrew category.
        public static int ModeKindV17130(string mode, bool originSmash)
        {
            if (EmulatorModeV200.On) return mode == EmulatorBrowseV200.Mode ? 2 : 1;   // v2.0.0
            if (mode != null && HomebrewPopularV17113.Modes.Contains(mode)) return 2;
            if (mode == GbHot || mode == GbMonth || mode == GbAllTime
                || mode == GbLiked || mode == GbDownloaded || mode == GbNewest) return 1;
            if (mode == GhStars || mode == GhHot) return 0;
            if (mode == "Recently Updated") return originSmash ? 1 : 0;
            return originSmash ? 1 : 0;
        }

        // Test hooks (replace network access).
        public static Func<string, string> HttpHook = null;          // GET url -> body (throw WebException to simulate errors)
        public static Func<string, string> TagHook = null;           // GitHub repo -> latest release tag
        public static int HttpCalls = 0;
        public static string CacheDirOverride = null;

        static readonly Dictionary<string, PopularResult> SessionCache = new Dictionary<string, PopularResult>(StringComparer.OrdinalIgnoreCase);
        static readonly object Gate = new object();

        public static void ClearSessionCache() { lock (Gate) SessionCache.Clear(); }
        public static int SessionCacheCount { get { lock (Gate) return SessionCache.Count; } }

        public static string CacheKey(bool smash, string mode) { return (smash ? "smash:" : "switch:") + mode; }

        public static PopularResult GetCached(bool smash, string mode)
        {
            lock (Gate) { PopularResult r; return SessionCache.TryGetValue(CacheKey(smash, mode), out r) ? r : null; }
        }

        static void PutCached(bool smash, string mode, PopularResult r)
        {
            if (r == null || !r.Ok) return;
            lock (Gate) SessionCache[CacheKey(smash, mode)] = r;
        }

        // ---------------- HTTP ----------------
        public static string HttpGet(string url, bool github)
        {
            HttpCalls++;
            if (HttpHook != null) return HttpHook(url);
            if (github && GitHubApiCacheV169.IsGitHubApi(url)) return GitHubApiCacheV169.GetString(url, 15000);   // v1.6.9
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Accept = github ? "application/vnd.github+json" : "application/json";
            req.Timeout = 15000; req.ReadWriteTimeout = 20000;
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        public static Func<Exception, bool> RateLimitHookForTest = null;   // tests simulate HTTP 403 without a real response

        public static bool IsRateLimit(Exception ex)
        {
            if (RateLimitHookForTest != null && RateLimitHookForTest(ex)) return true;
            var wex = ex as WebException;
            var hr = wex != null ? wex.Response as HttpWebResponse : null;
            int code = hr != null ? (int)hr.StatusCode : 0;
            return code == 403 || code == 429;
        }

        public static int StatusCode(Exception ex)
        {
            var wex = ex as WebException;
            var hr = wex != null ? wex.Response as HttpWebResponse : null;
            return hr != null ? (int)hr.StatusCode : 0;
        }

        // ---------------- JSON ----------------
        public static object ParseJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            var ser = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024, RecursionLimit = 200 };
            return ser.DeserializeObject(json);
        }

        static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
        static object Get(object o, string key)
        {
            var d = Obj(o); object v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }
        static string S(object o, string key)
        {
            object v = Get(o, key);
            return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
        static long L(object o, string key, long dflt = -1)
        {
            object v = Get(o, key);
            if (v == null) return dflt;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return dflt; }
        }
        static bool? B(object o, string key)
        {
            object v = Get(o, key);
            if (v is bool) return (bool)v;
            return null;
        }
        static IEnumerable Records(object root)
        {
            if (root is object[]) return (object[])root;
            if (root is ArrayList) return (ArrayList)root;
            object recs = Get(root, "_aRecords");
            if (recs is object[]) return (object[])recs;
            if (recs is ArrayList) return (ArrayList)recs;
            object items = Get(root, "items");
            if (items is object[]) return (object[])items;
            if (items is ArrayList) return (ArrayList)items;
            return new object[0];
        }

        static DateTime? Unix(long ts) { return ts > 0 ? (DateTime?)new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts) : null; }
        static DateTime? Iso(string s)
        {
            DateTime d;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d)) return d;
            return null;
        }

        // ---------------- GameBanana (Smash Mods) ----------------
        public static string GbIndexUrl(string sort, int page, int perPage)
        {
            return "https://gamebanana.com/apiv11/Mod/Index?_nPage=" + page + "&_nPerpage=" + perPage + "&_aFilters[Generic_Game]=" + GameBananaClient.SsbuGameId + "&_sSort=" + sort;
        }
        public static string GbTopSubsUrl { get { return "https://gamebanana.com/apiv11/Game/" + GameBananaClient.SsbuGameId + "/TopSubs"; } }

        public static string GbSortFor(string mode)
        {
            switch (mode)
            {
                case GbAllTime: return "Generic_MostDownloaded";
                case GbLiked: return "Generic_MostLiked";
                case GbDownloaded: return "Generic_MostDownloaded";
                case GbUpdated: return "Generic_LatestUpdated";
                case GbNewest: return "Generic_Newest";
                default: return "";
            }
        }

        static string ThumbOf(object rec)
        {
            string t = S(rec, "_sThumbnailUrl");
            if (t.Length > 0) return t;
            object pm = Get(rec, "_aPreviewMedia");
            object imgs = Get(pm, "_aImages");
            var list = imgs as object[] ?? (imgs as ArrayList != null ? ((ArrayList)imgs).ToArray() : null);
            if (list == null) return "";
            foreach (var im in list)
            {
                string b = S(im, "_sBaseUrl");
                if (b.Length == 0) continue;
                string f = S(im, "_sFile220");
                if (f.Length == 0) f = S(im, "_sFile530");
                if (f.Length == 0) f = S(im, "_sFile");
                if (f.Length > 0) return b.TrimEnd('/') + "/" + f;
            }
            return "";
        }

        public static PopularModEntry ParseGbRecord(object rec)
        {
            if (Obj(rec) == null) return null;
            var e = new PopularModEntry();
            e.Id = S(rec, "_idRow");
            e.Model = S(rec, "_sModelName"); if (e.Model.Length == 0) e.Model = "Mod";
            if (!string.Equals(e.Model, "Mod", StringComparison.OrdinalIgnoreCase) && !string.Equals(e.Model, "Wip", StringComparison.OrdinalIgnoreCase)) return null;
            e.Name = S(rec, "_sName");
            e.Author = S(Get(rec, "_aSubmitter"), "_sName");
            string sub = S(Get(rec, "_aSubCategory"), "_sName");
            string root = S(Get(rec, "_aRootCategory"), "_sName");
            e.Category = root.Length > 0 ? root : sub;
            if (sub.Length > 0 && root.Length > 0 && !string.Equals(sub, root, StringComparison.OrdinalIgnoreCase)) e.Category = root + " / " + sub;
            e.Description = S(rec, "_sDescription");
            e.ThumbnailUrl = ThumbOf(rec);
            e.PageUrl = S(rec, "_sProfileUrl");
            if (e.PageUrl.Length == 0 && e.Id.Length > 0) e.PageUrl = "https://gamebanana.com/" + (e.Model.ToLowerInvariant() == "wip" ? "wips" : "mods") + "/" + e.Id;
            e.InstallUrl = e.PageUrl;
            e.Likes = L(rec, "_nLikeCount");
            e.Views = L(rec, "_nViewCount");
            e.Downloads = L(rec, "_nDownloadCount");
            e.Period = S(rec, "_sPeriod");
            long upd = L(rec, "_tsDateModified", 0); if (upd <= 0) upd = L(rec, "_tsDateUpdated", 0);
            e.Updated = Unix(upd);
            e.WifiSafe = B(rec, "_bIsWifiSafe");
            long added = L(rec, "_tsDateAdded", 0);
            // Downloads filled from ProfilePage when available
            AssessSmash(e);
            if (added > 0 && e.Updated == null) e.Updated = Unix(added);
            return e.Id.Length > 0 && e.Name.Length > 0 ? e : null;
        }

        public static List<PopularModEntry> ParseGbList(string json)
        {
            var list = new List<PopularModEntry>();
            object root = ParseJson(json);
            foreach (var rec in Records(root))
            {
                var e = ParseGbRecord(rec);
                if (e != null && !list.Any(x => x.Id == e.Id && x.Model == e.Model)) list.Add(e);
            }
            return list;
        }

        static readonly Regex MovesetWords = new Regex(@"\b(movesets?|gameplay|overhaul|rebalance|hitbox|hurtbox)\b", RegexOptions.IgnoreCase);

        public static void AssessSmash(PopularModEntry e)
        {
            var a = SafetyClassifier.AssessArcMod(new string[0], e.WifiSafe, e.Category ?? "", e.Name ?? "");
            // SafetyClassifier's name hint regex is ineffective, so apply the same moveset / gameplay keyword check here.
            if (a.Level != "unsafe" && MovesetWords.IsMatch((e.Name ?? "") + " " + (e.Category ?? "")))
                a = new SafetyAssessment { IsSmash = true, Level = "unsafe", Label = "Wi-Fi Unsafe", Reason = "Moveset / gameplay mod — can cause online desyncs" };
            e.SafetyLevel = a.Level; e.SafetyLabel = a.Label; e.SafetyReason = a.Reason;
            if (e.SafetyLevel == "safe") e.SafetyLabel = "Wi-Fi Safe";
            else if (e.SafetyLevel == "unsafe") e.SafetyLabel = "Wi-Fi Unsafe";
            else if (e.SafetyLevel == "caution") e.SafetyLabel = "Wi-Fi Caution";
            else e.SafetyLabel = "Wi-Fi Unknown";
            // v1.4.34: GameBanana no longer exposes _bIsWifiSafe, so fall back to the GameBanana category for cosmetic
            // categories when nothing explicit says otherwise (movesets / gameplay are already "unsafe" above).
            if (e.SafetyLevel == "unknown" && !e.WifiSafe.HasValue && IsCosmeticSmashCategoryV1434(e.Category))
            {
                e.SafetyLevel = "safe"; e.SafetyLabel = "Wi-Fi Safe";
                e.SafetyReason = "Cosmetic category on GameBanana (" + e.Category + ") — skins, UI, audio and effects mods are client-side only";
            }
        }

        // v1.4.34: cosmetic GameBanana root categories ("Skins / Mario", "UI / ...", "Music Packs", ...).
        static readonly Regex CosmeticCatRxV1434 = new Regex(@"^(skins?|ui|music|music packs|sound|sounds|audio|voice|voices|voice clips|effects|visual effects|animation|animations|textures|portraits|css)\b", RegexOptions.IgnoreCase);
        public static bool IsCosmeticSmashCategoryV1434(string category)
        {
            string c = (category ?? "").Trim();
            if (c.Length == 0) return false;
            if (MovesetWords.IsMatch(c) || Regex.IsMatch(c, @"\b(skyline|plugins?|gameplay|stages?|modpacks?)\b", RegexOptions.IgnoreCase)) return false;
            return CosmeticCatRxV1434.IsMatch(c);
        }

        // v1.4.34: live GameBanana ProfilePage JSON has no _bIsWifiSafe; authors declare it with tags such as
        // {"_sValue":"Wifi Safe","_sIconClasses":"MiscIcon WifiIcon"}, {"_sTitle":"Wi-Fi safe","_sValue":"Yes"} or {"_sTitle":"Wifi-Safe","_sValue":"No"}.
        static readonly Regex WifiWordRxV1434 = new Regex(@"wi[\s\-_]*fi", RegexOptions.IgnoreCase);
        public static bool? WifiSafeFromTagsV1434(object profile)
        {
            object tags = Get(profile, "_aTags");
            IEnumerable list = tags as object[] ?? (IEnumerable)(tags as ArrayList);
            if (list == null) return null;
            bool? result = null;
            foreach (var t in list)
            {
                string title = S(t, "_sTitle"), value = S(t, "_sValue"), icon = S(t, "_sIconClasses");
                string all = title + " " + value;
                bool wifiTag = WifiWordRxV1434.IsMatch(all) || icon.IndexOf("WifiIcon", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!wifiTag) continue;
                string v = value.Trim().ToLowerInvariant();
                bool no = v == "no" || v == "false" || v == "unsafe" || v == "not safe" || Regex.IsMatch(all, @"\b(unsafe|not\s+safe)\b", RegexOptions.IgnoreCase);
                if (no) return false;          // an explicit "No" wins
                result = true;
            }
            return result;
        }

        // v1.4.34: explicit statements in the mod description / install instructions ("This mod is Wi-Fi Safe", "NOT wifi safe").
        static readonly Regex WifiNegRxV1434 = new Regex(@"(?:\b(?:not|isn['’]?t|aren['’]?t|never|no\s+longer)\b[\s\-]*(?:be\s+|been\s+|fully\s+|completely\s+|100%\s+)?|\bnon[\s\-]?)wi[\s\-_]*fi[\s\-_]*(?:safe|friendly|compatible)|wi[\s\-_]*fi[\s\-_]*(?:unsafe|un-safe|not\s+safe)", RegexOptions.IgnoreCase);
        static readonly Regex WifiPosRxV1434 = new Regex(@"wi[\s\-_]*fi[\s\-_]*(?:safe|friendly)", RegexOptions.IgnoreCase);
        static readonly Regex WifiUncertainRxV1434 = new Regex(@"(?:don['’]?t\s+know|not\s+sure|unsure|unknown|maybe|probably|possibly|whether|idk)[^.!?]{0,30}wi[\s\-_]*fi", RegexOptions.IgnoreCase);
        public static bool? WifiSafeFromTextV1434(object profile)
        {
            var sb = new StringBuilder();
            foreach (var k in new[] { "_sText", "_sDescription", "_sFeedbackInstructions" })
            {
                string t = S(profile, k);
                if (t.Length > 0) sb.Append(Regex.Replace(t, "<[^>]+>", " ")).Append(' ');
            }
            object files = Get(profile, "_aFiles");
            IEnumerable fl = files as object[] ?? (IEnumerable)(files as ArrayList);
            if (fl != null) foreach (var f in fl) sb.Append(S(f, "_sDescription")).Append(' ');
            string text = System.Net.WebUtility.HtmlDecode(sb.ToString());
            if (text.Trim().Length == 0) return null;
            bool neg = WifiNegRxV1434.IsMatch(text);
            bool uncertain = WifiUncertainRxV1434.IsMatch(text);
            string rest = WifiNegRxV1434.Replace(text, " ");
            bool pos = WifiPosRxV1434.IsMatch(rest) && !uncertain;
            if (neg && pos) return null;   // mixed statements (e.g. one variant is not safe): leave to other signals
            if (neg) return false;
            if (pos) return true;
            return null;
        }

        // Applies ProfilePage details (downloads, Wi-Fi Safe flag, thumbnail) to an entry.
        public static void ApplyGbProfile(PopularModEntry e, string profileJson)
        {
            if (e == null || string.IsNullOrEmpty(profileJson)) return;
            try
            {
                object p = ParseJson(profileJson);
                long dl = L(p, "_nDownloadCount"); if (dl >= 0) e.Downloads = dl;
                long vw = L(p, "_nViewCount"); if (vw >= 0 && e.Views < 0) e.Views = vw;
                long lk = L(p, "_nLikeCount"); if (lk >= 0 && e.Likes < 0) e.Likes = lk;
                bool? w = B(p, "_bIsWifiSafe");
                if (!w.HasValue)
                {
                    if (Regex.IsMatch(profileJson, "\"_aAttributes\"[^}]*\"Wi-?Fi\\s+Unsafe\"", RegexOptions.IgnoreCase)) w = false;
                    else if (Regex.IsMatch(profileJson, "\"_aAttributes\"[^}]*\"Wi-?Fi\\s+Safe\"", RegexOptions.IgnoreCase)) w = true;
                }
                if (!w.HasValue) w = WifiSafeFromTagsV1434(p);    // v1.4.34: GameBanana "Wifi Safe" tags
                if (!w.HasValue) w = WifiSafeFromTextV1434(p);    // v1.4.34: explicit Wi-Fi Safe / not Wi-Fi Safe statements
                if (w.HasValue) e.WifiSafe = w;
                if (string.IsNullOrEmpty(e.ThumbnailUrl)) e.ThumbnailUrl = ThumbOf(p);
                if (string.IsNullOrEmpty(e.Category)) e.Category = S(Get(p, "_aCategory"), "_sName");
                AssessSmash(e);
            }
            catch { }
        }

        public static string GbProfileUrl(PopularModEntry e)
        {
            string model = string.Equals(e.Model, "Wip", StringComparison.OrdinalIgnoreCase) ? "Wip" : "Mod";
            return "https://gamebanana.com/apiv11/" + model + "/" + e.Id + "/ProfilePage";
        }

        // Rank a pool of recent mods (added in the last 30 days) by likes — the live "Popular (Month)" list.
        public static List<PopularModEntry> RankMonthly(IEnumerable<PopularModEntry> pool, IEnumerable<PopularModEntry> topSubsMonth, DateTime nowUtc)
        {
            var byId = new Dictionary<string, PopularModEntry>();
            foreach (var e in pool ?? new PopularModEntry[0])
                byId[e.Model + e.Id] = e;
            var list = byId.Values.Where(e => e.AddedUtc.HasValue && (nowUtc - e.AddedUtc.Value).TotalDays <= 31).ToList();
            foreach (var t in topSubsMonth ?? new PopularModEntry[0])
                if (!list.Any(x => x.Id == t.Id)) list.Add(t);
            return list.OrderByDescending(e => e.Likes < 0 ? 0 : e.Likes).ThenByDescending(e => e.Views < 0 ? 0 : e.Views).Take(TopN).ToList();
        }

        // Added date is stored separately because Updated holds the modified time.
        // (PopularModEntry.AddedUtc)

        static readonly Dictionary<string, long> AddedTimes = new Dictionary<string, long>();

        public static List<PopularModEntry> ParseGbListWithAdded(string json)
        {
            var list = new List<PopularModEntry>();
            object root = ParseJson(json);
            foreach (var rec in Records(root))
            {
                var e = ParseGbRecord(rec);
                if (e == null) continue;
                long added = L(rec, "_tsDateAdded", 0);
                e.AddedUtc = Unix(added);
                if (!list.Any(x => x.Id == e.Id && x.Model == e.Model)) list.Add(e);
            }
            return list;
        }

        public static List<PopularModEntry> OrderTopSubs(List<PopularModEntry> subs)
        {
            var order = new[] { "today", "week", "month", "3month", "6month", "year", "alltime" };
            return subs.OrderBy(e => { int i = Array.IndexOf(order, (e.Period ?? "").ToLowerInvariant()); return i < 0 ? 99 : i; }).ToList();
        }

        // Blocking fetch (call from a background thread). Never throws.
        public static PopularResult FetchSmash(string mode, bool forceRefresh)
        {
            if (!forceRefresh) { var c = GetCached(true, mode); if (c != null) return c; }
            var res = new PopularResult();
            try
            {
                if (mode == GbHot)
                {
                    var subs = OrderTopSubs(ParseGbListWithAdded(HttpGet(GbTopSubsUrl, false)));
                    // TopSubs lists ~3 mods per period; top up to 20 with the most-liked mods added in the last 7 days.
                    var pool = RecentPool(2);
                    var hot = subs.Where(s => s.Period == "today" || s.Period == "week").ToList();
                    foreach (var s in subs) if (!hot.Contains(s) && (s.Period == "month")) hot.Add(s);
                    foreach (var p in pool.Where(p => p.AddedUtc.HasValue && (DateTime.UtcNow - p.AddedUtc.Value).TotalDays <= 7).OrderByDescending(p => p.Likes < 0 ? 0 : p.Likes))
                        if (hot.Count >= TopN) break; else if (!hot.Any(h => h.Id == p.Id)) hot.Add(p);
                    foreach (var s in subs) if (hot.Count < TopN && !hot.Any(h => h.Id == s.Id)) hot.Add(s);
                    res.Items = hot.Take(TopN).ToList();
                    res.Note = "Live from GameBanana Top Subs (today / this week / this month), topped up with the most-liked mods added in the last 7 days.";
                }
                else if (mode == GbMonth)
                {
                    var pool = RecentPool(6);
                    List<PopularModEntry> monthSubs = new List<PopularModEntry>();
                    try { monthSubs = ParseGbListWithAdded(HttpGet(GbTopSubsUrl, false)).Where(s => s.Period == "month" || s.Period == "week").ToList(); } catch { }
                    res.Items = RankMonthly(pool, monthSubs, DateTime.UtcNow);
                    res.Note = "Live: mods added in the last 30 days on GameBanana, ranked by likes.";
                }
                else
                {
                    string sort = GbSortFor(mode);
                    res.Items = ParseGbListWithAdded(HttpGet(GbIndexUrl(sort, 1, TopN), false)).Take(TopN).ToList();
                    res.Note = "Live from GameBanana (" + sort + ").";
                }
                res.Source = "live";
                if (res.Items.Count == 0) res.Error = "GameBanana returned no mods.";
            }
            catch (Exception ex)
            {
                res.Error = "Could not load Smash mods from GameBanana: " + (StatusCode(ex) > 0 ? "HTTP " + StatusCode(ex) : ex.Message);
                var c = GetCached(true, mode);
                if (c != null) { var copy = Clone(c); copy.Source = "cached"; copy.Note = "Offline / GameBanana unreachable — showing the list cached earlier this session."; copy.Error = ""; return copy; }
            }
            Rank(res.Items);
            PutCached(true, mode, res);
            return res;
        }

        static List<PopularModEntry> RecentPool(int pages)
        {
            var pool = new List<PopularModEntry>();
            foreach (var sort in new[] { "Generic_Newest", "Generic_LatestUpdated" })
                for (int p = 1; p <= pages; p++)
                {
                    List<PopularModEntry> page;
                    try { page = ParseGbListWithAdded(HttpGet(GbIndexUrl(sort, p, 50), false)); }
                    catch { if (pool.Count > 0) return pool; throw; }
                    foreach (var e in page) if (!pool.Any(x => x.Id == e.Id && x.Model == e.Model)) pool.Add(e);
                    if (page.Count < 50) break;
                }
            return pool;
        }

        static PopularResult Clone(PopularResult r)
        {
            var c = new PopularResult { Source = r.Source, Note = r.Note, Error = r.Error, FetchedAt = r.FetchedAt };
            c.Items = r.Items.ToList();
            return c;
        }

        public static void Rank(List<PopularModEntry> items) { for (int i = 0; i < items.Count; i++) items[i].Rank = i + 1; }

        // ---------------- GitHub (Switch Mods) ----------------
        public static List<CatalogEntry> SwitchCatalog()
        {
            try { return Catalog.Load().Where(c => !string.IsNullOrEmpty(c.Repo) && c.Category != "Smash Plugin" && !c.Repo.StartsWith("twoonymice/", StringComparison.OrdinalIgnoreCase)).ToList(); }
            catch { return new List<CatalogEntry>(); }
        }

        static HashSet<string> SmashPluginRepos()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (var c in Catalog.Load()) if (c.Category == "Smash Plugin" && !string.IsNullOrEmpty(c.Repo)) set.Add(c.Repo.Trim()); } catch { }
            return set;
        }

        public static List<string> CatalogRepos(List<CatalogEntry> cat)
        {
            return cat.Select(c => c.Repo.Trim()).Where(r => Regex.IsMatch(r, @"^[\w.\-]+/[\w.\-]+$")).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // GitHub search caps query length (~256 chars): split repo: qualifiers into chunks.
        public static List<string> RepoSearchUrls(List<string> repos, string sort)
        {
            var urls = new List<string>();
            var cur = new List<string>();
            Action flush = () => { if (cur.Count > 0) { urls.Add(SearchUrl(string.Join(" ", cur.Select(r => "repo:" + r).ToArray()), sort)); cur.Clear(); } };
            foreach (var r in repos)
            {
                int len = cur.Sum(x => x.Length + 6) + r.Length + 5;
                if (len > 230) flush();
                cur.Add(r);
            }
            flush();
            return urls;
        }

        public static string SearchUrl(string q, string sort)
        {
            return "https://api.github.com/search/repositories?q=" + Uri.EscapeDataString(q) + "&per_page=100" + (string.IsNullOrEmpty(sort) ? "" : "&sort=" + sort + "&order=desc");
        }

        public static readonly string[] DiscoveryQueries = { "topic:nintendo-switch topic:homebrew", "topic:nintendo-switch sysmodule", "topic:nintendo-switch overlay" };

        static readonly string[] PcOnlyTopics = { "emulator", "emulation", "ios", "macos", "windows", "linux", "decompilation", "reverse-engineering", "driver", "yuzu", "suyu", "cemu", "dolphin-emu", "citra", "ryujinx", "api", "guide", "tutorial", "awesome", "sdk", "library", "devkitpro" };
        static readonly Regex PcOnlyText = new Regex(@"\b(emulator|emulation|iphone|ipad|mac ?os|windows|linux|decompil\w*|reverse[- ]engineered|driver|guide|tutorial|sdk|library|for pc|firta|payload injector)\b", RegexOptions.IgnoreCase);

        public static bool IsLikelySwitchHomebrew(string fullName, string description, IEnumerable<string> topics, bool isCatalog)
        {
            if (isCatalog) return true;
            string fn = (fullName ?? "").ToLowerInvariant();
            if (fn.StartsWith("twoonymice/")) return false;
            var t = (topics ?? new string[0]).Select(x => (x ?? "").ToLowerInvariant()).ToList();
            if (t.Any(x => PcOnlyTopics.Contains(x))) return false;
            if (PcOnlyText.IsMatch(description ?? "")) return false;
            if (Regex.IsMatch(fn, @"(emulator|yuzu|suyu|template|example|docs?$|guide)")) return false;
            bool switchy = t.Any(x => x.Contains("nintendo-switch") || x == "switch" || x == "homebrew" || x == "libnx" || x == "atmosphere" || x == "cfw" || x == "sysmodule");
            return switchy;
        }

        static List<string> Topics(object rec)
        {
            object t = Get(rec, "topics");
            var arr = t as object[] ?? (t as ArrayList != null ? ((ArrayList)t).ToArray() : null);
            return arr == null ? new List<string>() : arr.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToList();
        }

        public static List<PopularModEntry> ParseGitHubSearch(string json, List<CatalogEntry> cat)
        {
            var list = new List<PopularModEntry>();
            object root = ParseJson(json);
            foreach (var rec in Records(root))
            {
                string full = S(rec, "full_name");
                if (full.Length == 0) continue;
                bool archived = B(rec, "archived") == true;
                if (SmashPluginRepos().Contains(full)) continue;   // Smash plugins belong on the Smash Mods page
                var matches = cat.Where(c => string.Equals(c.Repo, full, StringComparison.OrdinalIgnoreCase)).ToList();
                bool isCat = matches.Count > 0;
                if (!IsLikelySwitchHomebrew(full, S(rec, "description"), Topics(rec), isCat)) continue;
                if (archived && !isCat) continue;
                var e = new PopularModEntry();
                e.Repo = full; e.Id = full;
                e.Name = isCat ? matches[0].Name : (full.Contains("/") ? full.Substring(full.IndexOf('/') + 1) : full);
                e.Author = full.Contains("/") ? full.Substring(0, full.IndexOf('/')) : "";
                e.Category = isCat ? matches[0].Category : GuessCategory(Topics(rec), full, S(rec, "description"));
                e.CatalogId = isCat ? matches[0].Id : "";
                e.Description = S(rec, "description");
                e.Stars = L(rec, "stargazers_count");
                e.Updated = Iso(S(rec, "pushed_at"));
                e.PageUrl = S(rec, "html_url"); if (e.PageUrl.Length == 0) e.PageUrl = "https://github.com/" + full;
                e.InstallUrl = e.PageUrl;
                AssessSwitch(e);
                list.Add(e);
            }
            return list;
        }

        static string GuessCategory(List<string> topics, string full, string desc)
        {
            string s = (string.Join(" ", topics.ToArray()) + " " + full + " " + desc).ToLowerInvariant();
            if (s.Contains("sysmodule") || Regex.IsMatch(s, @"\bsys-")) return "Sysmodule";
            if (s.Contains("overlay") || s.Contains("tesla") || s.Contains("ultrahand")) return "Overlay";
            if (s.Contains("cfw") || s.Contains("custom-firmware") || s.Contains("custom firmware") || s.Contains("payload")) return "CFW";
            return "Homebrew App";
        }

        public static void AssessSwitch(PopularModEntry e)
        {
            var a = SafetyClassifier.AssessSwitchComponent(e.CatalogId ?? "", e.Name ?? "", e.Category ?? "", "");
            e.SafetyLevel = a.Level; e.SafetyReason = a.Reason;
            e.SafetyLabel = a.Level == "unsafe" ? "High / Offline" : a.Level == "caution" ? "Caution" : a.Level == "safe" ? "Low" : "Unknown";
        }

        public static List<PopularModEntry> SortSwitch(List<PopularModEntry> all, string mode, DateTime nowUtc)
        {
            IEnumerable<PopularModEntry> q = all;
            if (mode == GhUpdated) q = all.OrderByDescending(e => e.Updated ?? DateTime.MinValue).ThenByDescending(e => e.Stars);
            else if (mode == GhHot)
            {
                // Recently active = pushed within the last 120 days, ranked by stars; then the rest by stars.
                q = all.OrderByDescending(e => e.Updated.HasValue && (nowUtc - e.Updated.Value).TotalDays <= 120 ? 1 : 0).ThenByDescending(e => e.Stars).ThenByDescending(e => e.Updated ?? DateTime.MinValue);
            }
            else q = all.OrderByDescending(e => e.Stars).ThenByDescending(e => e.Updated ?? DateTime.MinValue);
            return q.Take(TopN).ToList();
        }

        static string CachePath { get { return Path.Combine(CacheDirOverride ?? AppDomain.CurrentDomain.BaseDirectory, "popular_switch_cache.json"); } }

        public static void SaveDiskCache(List<PopularModEntry> all)
        {
            try
            {
                var sb = new StringBuilder("[");
                for (int i = 0; i < all.Count; i++)
                {
                    var e = all[i];
                    if (i > 0) sb.Append(",");
                    sb.Append("{\"full_name\":\"").Append(Esc(e.Repo)).Append("\",\"description\":\"").Append(Esc(e.Description)).Append("\",\"stargazers_count\":").Append(e.Stars)
                      .Append(",\"pushed_at\":\"").Append(e.Updated.HasValue ? e.Updated.Value.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) : "").Append("\",\"html_url\":\"").Append(Esc(e.PageUrl))
                      .Append("\",\"topics\":[],\"archived\":false,\"_catalog\":").Append(e.CatalogId.Length > 0 ? "true" : "false").Append("}");
                }
                sb.Append("]");
                File.WriteAllText(CachePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " "); }

        public static List<PopularModEntry> LoadDiskCache(List<CatalogEntry> cat)
        {
            try
            {
                if (!File.Exists(CachePath)) return new List<PopularModEntry>();
                object root = ParseJson(File.ReadAllText(CachePath));
                var list = new List<PopularModEntry>();
                foreach (var rec in Records(root))
                {
                    string full = S(rec, "full_name");
                    if (full.Length == 0) continue;
                    var matches = cat.Where(c => string.Equals(c.Repo, full, StringComparison.OrdinalIgnoreCase)).ToList();
                    var e = new PopularModEntry { Repo = full, Id = full, Description = S(rec, "description"), Stars = L(rec, "stargazers_count"), Updated = Iso(S(rec, "pushed_at")), PageUrl = S(rec, "html_url") };
                    e.InstallUrl = e.PageUrl.Length > 0 ? e.PageUrl : "https://github.com/" + full;
                    e.Author = full.Contains("/") ? full.Substring(0, full.IndexOf('/')) : "";
                    e.Name = matches.Count > 0 ? matches[0].Name : (full.Contains("/") ? full.Substring(full.IndexOf('/') + 1) : full);
                    e.Category = matches.Count > 0 ? matches[0].Category : "Homebrew App";
                    e.CatalogId = matches.Count > 0 ? matches[0].Id : "";
                    AssessSwitch(e);
                    list.Add(e);
                }
                return list;
            }
            catch { return new List<PopularModEntry>(); }
        }

        public static List<PopularModEntry> CuratedFallback(List<CatalogEntry> cat)
        {
            var list = new List<PopularModEntry>();
            foreach (var repo in CatalogRepos(cat))
            {
                var m = cat.First(c => string.Equals(c.Repo, repo, StringComparison.OrdinalIgnoreCase));
                var e = new PopularModEntry { Repo = repo, Id = repo, Name = m.Name, Category = m.Category, CatalogId = m.Id, PageUrl = "https://github.com/" + repo, InstallUrl = "https://github.com/" + repo };
                e.Author = repo.Substring(0, repo.IndexOf('/'));
                AssessSwitch(e);
                list.Add(e);
            }
            return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Blocking fetch (background thread). Never throws.
        public static PopularResult FetchSwitch(string mode, bool forceRefresh)
        {
            if (!forceRefresh) { var c = GetCached(false, mode); if (c != null) return c; }
            var res = new PopularResult();
            var cat = SwitchCatalog();
            var all = new List<PopularModEntry>();
            bool rateLimited = false; string err = "";
            try
            {
                string sort = mode == GhUpdated ? "updated" : "stars";
                foreach (var url in RepoSearchUrls(CatalogRepos(cat), sort))
                    foreach (var e in ParseGitHubSearch(HttpGet(url, true), cat))
                        if (!all.Any(x => string.Equals(x.Repo, e.Repo, StringComparison.OrdinalIgnoreCase))) all.Add(e);
                foreach (var q in DiscoveryQueries)
                {
                    try
                    {
                        foreach (var e in ParseGitHubSearch(HttpGet(SearchUrl(q, sort), true), cat))
                            if (!all.Any(x => string.Equals(x.Repo, e.Repo, StringComparison.OrdinalIgnoreCase))) all.Add(e);
                    }
                    catch (Exception dex) { if (IsRateLimit(dex)) { rateLimited = true; break; } }
                }
                if (all.Count == 0) throw new InvalidOperationException("GitHub returned no repositories.");
                res.Source = "live";
                res.Note = rateLimited ? "Live from GitHub (catalog repos); discovery search hit the GitHub rate limit." : "Live from the GitHub public API.";
                SaveDiskCache(all);
            }
            catch (Exception ex)
            {
                rateLimited = IsRateLimit(ex);
                err = rateLimited ? "GitHub API rate limit reached (HTTP " + StatusCode(ex) + ")" : "GitHub unreachable (" + (StatusCode(ex) > 0 ? "HTTP " + StatusCode(ex) : ex.Message) + ")";
                all = LoadDiskCache(cat);
                if (all.Count > 0) { res.Source = "cached"; res.Note = err + " — showing the cached GitHub list from the last successful refresh."; }
                else { all = CuratedFallback(cat); res.Source = "curated"; res.Note = err + " — showing the built-in curated Switch homebrew list (no live star counts)."; }
            }
            res.Items = SortSwitch(all, mode, DateTime.UtcNow);
            if (res.Source == "curated" && mode != GhStars) res.Items = all.Take(TopN).ToList();
            Rank(res.Items);
            if (res.Items.Count == 0) res.Error = err.Length > 0 ? err : "No Switch mods found.";
            PutCached(false, mode, res);
            return res;
        }

        // Latest release tag via the public releases/latest redirect (not subject to the API rate limit).
        public static string LatestReleaseTag(string repo)
        {
            if (string.IsNullOrEmpty(repo)) return "";
            if (TagHook != null) return TagHook(repo);
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create("https://github.com/" + repo + "/releases/latest");
                req.AllowAutoRedirect = false; req.Method = "HEAD";
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = 10000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    string loc = resp.Headers["Location"] ?? "";
                    var m = Regex.Match(loc, @"/releases/tag/([^/?#]+)");
                    return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : "";
                }
            }
            catch (WebException wex)
            {
                try
                {
                    var hr = wex.Response as HttpWebResponse;
                    string loc = hr != null ? (hr.Headers["Location"] ?? "") : "";
                    var m = Regex.Match(loc, @"/releases/tag/([^/?#]+)");
                    return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : "";
                }
                catch { return ""; }
            }
            catch { return ""; }
        }

        // ---------------- Installed detection ----------------
        public static string NormName(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), @"[^a-z0-9]", ""); }

        public static bool IsInstalledSmash(PopularModEntry e, IEnumerable<ComponentRow> rows)
        {
            if (e == null || rows == null) return false;
            foreach (var r in rows)
            {
                if (r == null) continue;
                string id = (r.GameBananaId ?? "").Trim();
                var m = Regex.Match(id, @"(\d+)$");
                if (m.Success && m.Groups[1].Value == e.Id) return true;
                string u = (r.GameBananaUrl ?? "") + " " + (r.Repo ?? "");
                if (Regex.IsMatch(u, @"gamebanana\.com/(mods|wips)/" + Regex.Escape(e.Id) + @"\b")) return true;
            }
            try
            {
                foreach (var kv in GameBananaClient.LoadMappings())
                {
                    if (kv.Value == null) continue;
                    var m = Regex.Match(kv.Value.ModId ?? "", @"(\d+)$");
                    if (!m.Success || m.Groups[1].Value != e.Id) continue;
                    if (rows.Any(r => r != null && string.Equals(ModConflictDetector.ExtractModFolderName(r) ?? "", kv.Key, StringComparison.OrdinalIgnoreCase))) return true;
                }
            }
            catch { }
            string n = NormName(e.Name);
            return n.Length >= 4 && rows.Any(r => r != null && r.IsCosmeticMod && NormName(r.Component) == n);
        }

        public static bool IsInstalledSwitch(PopularModEntry e, IEnumerable<ComponentRow> rows)
        {
            if (e == null || rows == null) return false;
            string repo = (e.Repo ?? "").Trim().ToLowerInvariant();
            foreach (var r in rows)
            {
                if (r == null) continue;
                string rr = (r.Repo ?? "").Trim().ToLowerInvariant().Replace("https://github.com/", "").TrimEnd('/');
                if (repo.Length > 0 && rr == repo) return true;
                if (e.CatalogId.Length > 0 && string.Equals(r.CatalogId ?? "", e.CatalogId, StringComparison.OrdinalIgnoreCase)) return true;
                if (repo.Length > 0 && (r.BrowserUrl ?? "").ToLowerInvariant().TrimEnd('/').EndsWith("github.com/" + repo)) return true;
            }
            return false;
        }

        public static string FormatCount(long n)
        {
            if (n < 0) return "—";
            if (n >= 1000000) return (n / 1000000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            if (n >= 10000) return (n / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k";
            return n.ToString("#,0", CultureInfo.InvariantCulture);
        }
    }
}
