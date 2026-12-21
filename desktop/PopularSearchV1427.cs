// v1.4.27: global online search for the Popular Mods browser (GameBanana SSBU mods / GitHub Switch homebrew),
// plus the local inline filter over the currently displayed list.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class PopularSearchV1427
    {
        public const int MaxResults = 20;
        public static readonly List<string> CallsForTest = new List<string>();

        public static string GbSearchUrl(string query, int page)
        {
            return "https://gamebanana.com/apiv11/Util/Search/Results?_idGameRow=" + GameBananaClient.SsbuGameId +
                   "&_sSearchString=" + Uri.EscapeDataString(query ?? "") + "&_nPage=" + page;
        }

        public static string GhSearchUrl(string query)
        {
            return "https://api.github.com/search/repositories?q=" + Uri.EscapeDataString((query ?? "").Trim() + " nintendo switch") +
                   "&sort=stars&order=desc&per_page=60";
        }

        // Live online search across ALL SSBU mods on GameBanana (not bound to any category/sort tab).
        public static PopularResult SearchSmash(string query)
        {
            var res = new PopularResult();
            query = (query ?? "").Trim();
            if (query.Length == 0) { res.Error = "Type something to search for."; return res; }
            var all = new List<PopularModEntry>();
            try
            {
                for (int page = 1; page <= 3 && all.Count < MaxResults; page++)
                {
                    string url = GbSearchUrl(query, page);
                    lock (CallsForTest) CallsForTest.Add(url);
                    string json = PopularModsV1421.HttpGet(url, false);
                    var pageItems = PopularModsV1421.ParseGbList(json);   // keeps Mod / Wip only
                    int before = all.Count;
                    foreach (var e in pageItems) if (!all.Any(x => x.Id == e.Id && x.Model == e.Model)) all.Add(e);
                    if (pageItems.Count == 0 && before == all.Count) break;
                    object root = PopularModsV1421.ParseJson(json);
                    if (RawCount(root) < 15) break;
                }
            }
            catch (Exception ex)
            {
                if (all.Count == 0) { res.Error = PopularModsV1421.IsRateLimit(ex) ? "GameBanana is rate-limiting requests right now." : "GameBanana search failed: " + ex.Message; return res; }
            }
            res.Items = all.Take(MaxResults).ToList();
            PopularModsV1421.Rank(res.Items);
            res.Source = "live";
            res.Note = "GameBanana search for \"" + query + "\" (all SSBU mods)";
            if (res.Items.Count == 0) res.Error = "No Smash Ultimate mods found on GameBanana for \"" + query + "\".";
            return res;
        }

        static int RawCount(object root)
        {
            try
            {
                var d = root as Dictionary<string, object>;
                object recs;
                if (d != null && d.TryGetValue("_aRecords", out recs))
                {
                    var a = recs as object[]; if (a != null) return a.Length;
                    var l = recs as System.Collections.ArrayList; if (l != null) return l.Count;
                }
            }
            catch { }
            return 0;
        }

        // Live online search across Switch homebrew / plugins / sysmodules / overlays / CFW on GitHub.
        public static PopularResult SearchSwitch(string query)
        {
            var res = new PopularResult();
            query = (query ?? "").Trim();
            if (query.Length == 0) { res.Error = "Type something to search for."; return res; }
            try
            {
                string url = GhSearchUrl(query);
                lock (CallsForTest) CallsForTest.Add(url);
                string json = PopularModsV1421.HttpGet(url, true);
                var cat = PopularModsV1421.SwitchCatalog();
                var items = PopularModsV1421.ParseGitHubSearch(json, cat);
                // Keep repos that match the typed words even if the topic filter is strict: ParseGitHubSearch already
                // drops PC-only / emulator projects.
                res.Items = items.Take(MaxResults).ToList();
                PopularModsV1421.Rank(res.Items);
                res.Source = "live";
                res.Note = "GitHub search for \"" + query + "\" (Switch homebrew & plugins)";
                if (res.Items.Count == 0) res.Error = "No Switch homebrew or plugins found on GitHub for \"" + query + "\".";
            }
            catch (Exception ex)
            {
                res.Error = PopularModsV1421.IsRateLimit(ex) ? "GitHub is rate-limiting search requests right now. Try again in a minute." : "GitHub search failed: " + ex.Message;
            }
            return res;
        }

        public static bool MatchesFilter(PopularModEntry e, string filter)
        {
            if (e == null) return false;
            filter = (filter ?? "").Trim();
            if (filter.Length == 0) return true;
            string hay = string.Join(" ", new[] { e.Name, e.Author, e.Category, e.Repo, e.Description, e.SafetyLabel }.Select(s => s ?? "").ToArray());
            foreach (var word in filter.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (hay.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }
    }
}
