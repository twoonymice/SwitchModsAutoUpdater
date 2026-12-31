// Part of GameBanana.cs (v1.3.5): smarter GameBanana discovery for /ultimate/mods/ cosmetic mods.
// Query cleaning, readme URL extraction, ranked candidate search + scoring, high-confidence auto-link, and per-scan caching.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SwitchAutoUpdater
{
    public class GbSearchCandidate
    {
        public string ModId = "";
        public string Name = "";
        public string Author = "";
        public string ProfileUrl = "";
        public double Score = 0;          // 0..1 title similarity (+ author boost)
        public string Confidence = "low"; // high | medium | low
        public bool ExactTitle = false;
        public bool AuthorMatch = false;
        public string MatchedBy = "";     // which local title produced this candidate
        public string HintsV2200 = "";    // v2.2.0: which matching hints agreed
        public string ThumbnailUrl = "";  // v1.3.9: front-page preview image (compact size), "" if the endpoint had none

        public string Label
        {
            get { return Name + (string.IsNullOrEmpty(Author) ? "" : "  —  by " + Author); }
        }
    }

    public class GbMatchResult
    {
        public string AutoLinkId = "";
        public string AutoLinkReason = "";
        public List<GbSearchCandidate> Candidates = new List<GbSearchCandidate>();
        public List<string> Queries = new List<string>();
        public bool Offline = false;
        public string Error = "";
    }

    public static class GameBananaDiscovery
    {
        public const int MaxCandidates = 5;
        public const int ReadmeMaxBytes = 32768;
        public const double LikelyThreshold = 0.40;

        // ---------------- info.toml authors / description ----------------
        static string TomlString(string text, string key)
        {
            var m = Regex.Match(text ?? "", @"^\s*" + key + @"\s*=\s*""([^""]*)""", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value.Trim();
            m = Regex.Match(text ?? "", @"^\s*" + key + @"\s*=\s*'([^']*)'", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        // authors = "A, B" | authors = ["A", "B"] | author = "A"
        public static string ParseTomlAuthors(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            foreach (var key in new[] { "authors", "author" })
            {
                var arr = Regex.Match(text, @"^\s*" + key + @"\s*=\s*\[([^\]]*)\]", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                if (arr.Success)
                {
                    var names = Regex.Matches(arr.Groups[1].Value, "\"([^\"]*)\"|'([^']*)'").Cast<Match>()
                        .Select(x => (x.Groups[1].Success ? x.Groups[1].Value : x.Groups[2].Value).Trim()).Where(x => x.Length > 0).ToList();
                    if (names.Count > 0) return string.Join(", ", names.ToArray());
                }
                string s = TomlString(text, key);
                if (s.Length > 0) return s;
            }
            return "";
        }

        public static string ParseTomlDescription(string text) { return TomlString(text, "description"); }
        public static string ParseTomlUrl(string text) { return TomlString(text, "url"); }

        // ---------------- readme / credits files ----------------
        static readonly Regex GbUrlRx = new Regex(@"(?:https?://)?(?:www\.)?gamebanana\.com/(?:mods|skins|sounds|maps|guis|effects|gamefiles|wips|sprays)/(?:download/)?(\d{3,10})", RegexOptions.IgnoreCase);   // v1.4.14

        public static string ExtractGameBananaIdFromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var m = GbUrlRx.Match(text);
            return m.Success ? m.Groups[1].Value : "";
        }

        // Picks small text/markdown files likely to mention the source (readme, credits, info, links...).
        public static bool IsReadmeLikeFile(string name, long size)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            if (!(n.EndsWith(".txt") || n.EndsWith(".md") || n.EndsWith(".nfo") || n.EndsWith(".url") || n.EndsWith(".ini"))) return false;
            if (n == "info.toml") return false;
            if (size > ReadmeMaxBytes) return false;
            return true;
        }

        static int ReadmePriority(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("readme") || n.Contains("read me") || n.Contains("read_me")) return 0;
            if (n.Contains("credit")) return 1;
            if (n.Contains("info") || n.Contains("source") || n.Contains("link") || n.Contains("about")) return 2;
            return 3;
        }

        // Scans up to 4 small text files already listed in the mod folder for a gamebanana.com/mods/<id> link.
        public static string FindGameBananaIdInFolderText(ISwitchFs fs, string relDir, List<FsEntry> children)
        {
            if (fs == null || children == null) return "";
            var files = children.Where(c => !c.IsDir && IsReadmeLikeFile(c.Name, c.Size))
                .OrderBy(c => ReadmePriority(c.Name)).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Take(4).ToList();
            foreach (var f in files)
            {
                try
                {
                    var b = fs.ReadBytes(relDir + "/" + f.Name, ReadmeMaxBytes);
                    if (b == null || b.Length == 0) continue;
                    string id = ExtractGameBananaIdFromText(Encoding.UTF8.GetString(b));
                    if (id.Length > 0) return id;
                }
                catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            }
            return "";
        }

        // ---------------- query cleaning ----------------
        static readonly HashSet<string> SlotWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "slot", "slots", "skin", "skins", "costume" };

        public static string CleanModSearchQuery(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            s = s.Replace('\u2019', '\'').Replace('\u2018', '\'');
            // Disabled markers
            s = Regex.Replace(s, @"^\.+|\.disabled$", " ", RegexOptions.IgnoreCase);
            // Bracketed / parenthesized / braced tags: [c00], (c00-c07), [v1.2], (slot 3), [HD]...
            s = Regex.Replace(s, @"\[[^\]]*\]|\([^\)]*\)|\{[^\}]*\}", " ");
            // Separators
            s = s.Replace('_', ' ').Replace('+', ' ');
            s = Regex.Replace(s, @"(?<=\S)\s*-\s*(?=\S)|(?<=\S)-|-(?=\S)", " ");
            s = s.Replace('-', ' ');
            // Version tags: v1.2, v2, ver 1.0, version 2.1
            s = Regex.Replace(s, @"(?<![A-Za-z0-9])(?:version|ver\.?|v)\s*\.?\s*\d+(?:\.\d+)*(?![A-Za-z])", " ", RegexOptions.IgnoreCase);
            // Slot tokens anywhere: c00, c07, c00-c07, c00 c07, slot 3, slots
            s = Regex.Replace(s, @"(?<![A-Za-z0-9])c\d{1,3}(?:\s*c\d{1,3})*(?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?<![A-Za-z0-9])slots?\s*\d*(?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);
            // Trailing copy markers
            s = Regex.Replace(s, @"(?<![A-Za-z0-9])(?:copy|final|new)\s*$", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s;
        }

        // ---------------- normalization & similarity ----------------
        public static string NormalizeTitle(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.ToLowerInvariant().Replace("&", " and ").Replace('\u2019', '\'').Replace("'", "");
            s = Regex.Replace(s, @"\[[^\]]*\]|\([^\)]*\)", " ");
            s = Regex.Replace(s, @"[^a-z0-9]+", " ").Trim();
            s = Regex.Replace(s, @"\s+", " ");
            return s;
        }

        static readonly HashSet<string> StopWords = new HashSet<string> { "the", "a", "an", "of", "for", "by", "mod", "skin", "over" };

        static List<string> Tokens(string norm)
        {
            return norm.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(t => !StopWords.Contains(t)).Distinct().ToList();
        }

        static int Levenshtein(string a, string b)
        {
            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                var t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }

        static double LevRatio(string a, string b)
        {
            int m = Math.Max(a.Length, b.Length);
            return m == 0 ? 0 : 1.0 - (double)Levenshtein(a, b) / m;
        }

        // Title similarity in 0..1 between a local title and a GameBanana title.
        public static double TitleSimilarity(string local, string gb, out bool exact)
        {
            string a = NormalizeTitle(CleanModSearchQuery(local));
            string b = NormalizeTitle(gb);
            exact = false;
            if (a.Length == 0 || b.Length == 0) return 0;
            string ac = a.Replace(" ", ""), bc = b.Replace(" ", "");
            if (a == b || ac == bc) { exact = true; return 1.0; }
            // Also compare the un-cleaned local title (cleaning may drop a meaningful token).
            string a2 = NormalizeTitle(local);
            if (a2 == b || a2.Replace(" ", "") == bc) { exact = true; return 1.0; }

            var ta = Tokens(a); var tb = Tokens(b);
            if (ta.Count == 0 || tb.Count == 0) return LevRatio(ac, bc) * 0.8;
            int inter = ta.Count(t => tb.Contains(t));
            double jacc = (double)inter / (ta.Count + tb.Count - inter);
            double coverLocal = (double)inter / ta.Count;   // how much of the local title is in the GB title
            double coverGb = (double)inter / tb.Count;
            double contain = 0;
            if (ac.Length >= 4 && bc.Length >= 4 && (bc.Contains(ac) || ac.Contains(bc)))
                contain = (double)Math.Min(ac.Length, bc.Length) / Math.Max(ac.Length, bc.Length);
            double lev = LevRatio(ac, bc);
            double score = Math.Max(Math.Max(0.55 * jacc + 0.30 * coverLocal + 0.15 * coverGb, contain * 0.9), lev * 0.9);
            // Local title fully contained in GB title as whole tokens (e.g. "Style Kirby" in "Art & Style Kirby").
            if (inter == ta.Count && ta.Count >= 2) score = Math.Max(score, 0.60 + 0.25 * coverGb);
            return Math.Min(0.97, score);
        }

        static List<string> SplitAuthors(string authors)
        {
            if (string.IsNullOrEmpty(authors)) return new List<string>();
            return Regex.Split(authors, @"\s*(?:,|;|/|&|\band\b|\+)\s*", RegexOptions.IgnoreCase)
                .Select(x => NormalizeTitle(x).Replace(" ", "")).Where(x => x.Length >= 2).Distinct().ToList();
        }

        public static bool AuthorsMatch(string localAuthors, string gbAuthor)
        {
            string g = NormalizeTitle(gbAuthor).Replace(" ", "");
            if (g.Length < 2) return false;
            foreach (var a in SplitAuthors(localAuthors))
            {
                if (a == g) return true;
                if (a.Length >= 4 && g.Length >= 4 && (a.Contains(g) || g.Contains(a))) return true;
            }
            return false;
        }

        // ---------------- search ----------------
        // Test hook: when set, used instead of HTTP (returns JSON for a URL).
        public static Func<string, string> HttpGetHook = null;

        static string Get(string url)
        {
            if (HttpGetHook != null) return HttpGetHook(url);
            return GameBananaClient.HttpGet(url);
        }

        static readonly Dictionary<string, List<GbSearchCandidate>> QueryCache = new Dictionary<string, List<GbSearchCandidate>>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, GbMatchResult> ModCache = new Dictionary<string, GbMatchResult>(StringComparer.OrdinalIgnoreCase);

        public static void ClearCaches() { lock (QueryCache) QueryCache.Clear(); lock (ModCache) ModCache.Clear(); }

        public static List<GbSearchCandidate> ParseSearchRecords(string json)
        {
            var list = new List<GbSearchCandidate>();
            if (string.IsNullOrEmpty(json)) return list;
            string arr = GameBananaClient.ExtractJsonArray(json, "_aRecords");
            foreach (var obj in GameBananaClient.SplitTopLevelObjects(arr))
            {
                string model = GameBananaClient.JsonStr(obj, "_sModelName");
                // v1.4.14: accept Mod, Wip and Sound submissions (no cosmetic-only filtering).
                if (model.Length > 0 && !model.Equals("Mod", StringComparison.OrdinalIgnoreCase) && !model.Equals("Wip", StringComparison.OrdinalIgnoreCase) && !model.Equals("Sound", StringComparison.OrdinalIgnoreCase)) continue;
                string section = model.Equals("Wip", StringComparison.OrdinalIgnoreCase) ? "wips" : model.Equals("Sound", StringComparison.OrdinalIgnoreCase) ? "sounds" : "mods";
                long id = GameBananaClient.JsonLong(obj, "_idRow");
                string name = GameBananaClient.JsonStr(obj, "_sName");
                if (id <= 0 || name.Length == 0) continue;
                string author = "";
                string sub = ExtractJsonObject(obj, "_aSubmitter");
                if (sub.Length > 0) author = GameBananaClient.JsonStr(sub, "_sName");
                string url = GameBananaClient.JsonStr(obj, "_sProfileUrl");
                if (url.Length == 0 || !url.Contains("/" + section + "/")) url = "https://gamebanana.com/" + section + "/" + id;
                GameBananaClient.RememberModel(id.ToString(), url);
                if (list.Any(c => c.ModId == id.ToString())) continue;
                list.Add(new GbSearchCandidate { ModId = id.ToString(), Name = name, Author = author, ProfileUrl = url, ThumbnailUrl = GameBananaClient.ExtractPreviewThumbnail(obj) });
            }
            return list;
        }

        static string ExtractJsonObject(string json, string key)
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

        // Raw SSBU search for one query (cached). Throws on network failure.
        // v2.1.24: Quick Match results reused by Deep Scan (tests can stub the HTTP with SearchHookForTestV2124).
        public static Func<string, List<GbSearchCandidate>> SearchHookForTestV2124;
        public static List<GbSearchCandidate> SearchRawForDeepScanV2124(string query)
        {
            if (SearchHookForTestV2124 != null) return SearchHookForTestV2124(query) ?? new List<GbSearchCandidate>();
            return SearchRaw(query);
        }

        public static List<GbSearchCandidate> SearchRaw(string query)
        {
            query = (query ?? "").Trim();
            if (query.Length == 0) return new List<GbSearchCandidate>();
            lock (QueryCache) { List<GbSearchCandidate> c; if (QueryCache.TryGetValue(query, out c)) return c; }
            string url = "https://gamebanana.com/apiv11/Util/Search/Results?_sModelName=Mod&_idGameRow=" + GameBananaClient.SsbuGameId +
                         "&_sSearchString=" + Uri.EscapeDataString(query) + "&_nPerpage=8";
            var recs = ParseSearchRecords(Get(url));
            // v1.4.14: few Mod results -> also search WIPs and Sounds for this SSBU query.
            if (recs.Count < 3)
            {
                foreach (var model in new[] { "Wip", "Sound" })
                {
                    try
                    {
                        string um = "https://gamebanana.com/apiv11/Util/Search/Results?_sModelName=" + model + "&_idGameRow=" + GameBananaClient.SsbuGameId +
                                    "&_sSearchString=" + Uri.EscapeDataString(query) + "&_nPerpage=8";
                        foreach (var r in ParseSearchRecords(Get(um)))
                            if (!recs.Any(x => x.ModId == r.ModId && x.ProfileUrl == r.ProfileUrl)) recs.Add(r);
                    }
                    catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                }
            }
            // GameBanana's relevance search is fuzzy; the SSBU Subfeed _sName filter is a literal title match and
            // often surfaces exact titles the relevance search buries. Best effort (ignored if it fails).
            try
            {
                string url2 = "https://gamebanana.com/apiv11/Game/" + GameBananaClient.SsbuGameId + "/Subfeed?_nPage=1&_sName=" + Uri.EscapeDataString(query);
                foreach (var r in ParseSearchRecords(Get(url2)))
                    if (!recs.Any(x => x.ModId == r.ModId)) recs.Add(r);
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            lock (QueryCache) QueryCache[query] = recs;
            return recs;
        }

        // Builds the ordered list of search queries for a mod: cleaned display_name, cleaned folder, then a shorter variant.
        public static List<string> BuildQueries(string displayName, string folder)
        {
            var q = new List<string>();
            Action<string> add = s => { s = (s ?? "").Trim(); if (s.Length >= 2 && !q.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase))) q.Add(s); };
            add(CleanModSearchQuery(displayName));
            add(CleanModSearchQuery(folder));
            // Shorter variant: drop leading bracket leftovers already removed; try without a trailing fighter name? skip.
            return q.Take(3).ToList();
        }

        static GbSearchCandidate Clone(GbSearchCandidate c)
        {
            return new GbSearchCandidate { ModId = c.ModId, Name = c.Name, Author = c.Author, ProfileUrl = c.ProfileUrl, ThumbnailUrl = c.ThumbnailUrl, Score = c.Score, Confidence = c.Confidence, ExactTitle = c.ExactTitle, AuthorMatch = c.AuthorMatch, MatchedBy = c.MatchedBy };
        }

        static GbMatchResult CloneResult(GbMatchResult r)
        {
            return new GbMatchResult { AutoLinkId = r.AutoLinkId, AutoLinkReason = r.AutoLinkReason, Candidates = r.Candidates.Select(Clone).ToList(), Queries = new List<string>(r.Queries), Offline = r.Offline, Error = r.Error };
        }

        // Scores candidates for the given local titles and decides whether a high-confidence auto-link is justified.
        public static GbMatchResult RankCandidates(IEnumerable<GbSearchCandidate> raw, List<string> localTitles, string authors)
        {
            var res = new GbMatchResult();
            var byId = new Dictionary<string, GbSearchCandidate>();
            foreach (var c0 in raw)
            {
                var c = Clone(c0);
                double best = 0; bool bestExact = false; string by = "";
                foreach (var t in localTitles)
                {
                    bool ex;
                    double s = TitleSimilarity(t, c.Name, out ex);
                    if (s > best || (ex && !bestExact)) { best = s; bestExact = ex; by = t; }
                }
                c.Score = best; c.ExactTitle = bestExact; c.MatchedBy = by;
                c.AuthorMatch = AuthorsMatch(authors, c.Author);
                if (c.AuthorMatch) c.Score = Math.Min(1.0, c.Score + 0.15);
                c.Confidence = (c.ExactTitle || (c.Score >= 0.85 && c.AuthorMatch)) ? "high" : (c.Score >= 0.6 ? "medium" : "low");
                GbSearchCandidate prev;
                if (!byId.TryGetValue(c.ModId, out prev) || prev.Score < c.Score) byId[c.ModId] = c;
            }
            var ranked = byId.Values.OrderByDescending(c => c.Score).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();

            // Auto-link only when genuinely confident.
            var exacts = ranked.Where(c => c.ExactTitle).ToList();
            if (exacts.Count == 1) { res.AutoLinkId = exacts[0].ModId; res.AutoLinkReason = "exact title match"; }
            else if (exacts.Count > 1)
            {
                var ea = exacts.Where(c => c.AuthorMatch).ToList();
                if (ea.Count == 1) { res.AutoLinkId = ea[0].ModId; res.AutoLinkReason = "exact title + author match"; }
            }
            if (res.AutoLinkId.Length == 0 && ranked.Count > 0)
            {
                var top = ranked[0];
                double second = ranked.Count > 1 ? ranked[1].Score : 0;
                if (!top.ExactTitle && top.AuthorMatch && top.Score >= 0.90 && top.Score - second >= 0.10)
                { res.AutoLinkId = top.ModId; res.AutoLinkReason = "strong title similarity + author match"; }
            }

            res.Candidates = ranked.Where(c => c.Score >= LikelyThreshold).Take(MaxCandidates).ToList();
            return res;
        }

        // Full discovery for one unlinked mod. Results cached in memory per folder + titles so re-sorting/filtering never re-hits GameBanana.
        public static GbMatchResult FindCandidates(string folder, string displayName, string authors, bool allowNetwork)
        {
            string key = (folder ?? "") + "|" + (displayName ?? "") + "|" + (authors ?? "");
            lock (ModCache) { GbMatchResult cached; if (ModCache.TryGetValue(key, out cached)) return CloneResult(cached); }
            var res = new GbMatchResult();
            res.Queries = BuildQueries(displayName, folder);
            var titles = new List<string>();
            if (!string.IsNullOrEmpty(displayName)) titles.Add(displayName);
            if (!string.IsNullOrEmpty(folder) && !titles.Contains(folder)) titles.Add(folder);
            if (!allowNetwork) { res.Offline = true; return res; }
            var raw = new List<GbSearchCandidate>();
            int failures = 0;
            foreach (var q in res.Queries)
            {
                try { raw.AddRange(SearchRaw(q)); }
                catch (Exception ex) { failures++; res.Error = ex.Message; }
            }
            if (failures > 0 && raw.Count == 0) { res.Offline = true; return res; }   // don't cache failures
            res = RankCandidates(raw, titles, authors);
            res.Queries = BuildQueries(displayName, folder);
            lock (ModCache) ModCache[key] = CloneResult(res);
            return res;
        }

        // Manual search from the candidates dialog (user-tweaked query). Shows up to 8 scored results, even weak ones,
        // so the user can pick; never auto-links.
        public static GbMatchResult SearchManual(string query, List<string> localTitles, string authors)
        {
            var res = new GbMatchResult();
            string q = (query ?? "").Trim();
            if (q.Length == 0) return res;
            res.Queries.Add(q);
            try
            {
                var raw = SearchRaw(q);
                var titles = new List<string>(localTitles ?? new List<string>());
                titles.Add(q);
                var all = RankCandidates(raw, titles, authors);
                // Re-rank without the "likely" cut-off.
                var scored = new List<GbSearchCandidate>();
                foreach (var c0 in raw)
                {
                    var c = Clone(c0);
                    double best = 0; bool bestExact = false;
                    foreach (var t in titles) { bool ex; double sc = TitleSimilarity(t, c.Name, out ex); if (sc > best) { best = sc; bestExact = ex; } }
                    c.ExactTitle = bestExact;
                    c.AuthorMatch = AuthorsMatch(authors, c.Author);
                    c.Score = c.AuthorMatch ? Math.Min(1.0, best + 0.15) : best;
                    c.Confidence = (c.ExactTitle || (c.Score >= 0.85 && c.AuthorMatch)) ? "high" : (c.Score >= 0.6 ? "medium" : "low");
                    if (!scored.Any(x => x.ModId == c.ModId)) scored.Add(c);
                }
                res.Candidates = scored.OrderByDescending(c => c.Score).Take(8).ToList();
                res.AutoLinkId = "";
            }
            catch (Exception ex) { res.Offline = true; res.Error = ex.Message; }
            return res;
        }

        public static string CandidatesTooltip(List<GbSearchCandidate> c)
        {
            if (c == null || c.Count == 0) return "No likely GameBanana match found. Click Update to link a GameBanana URL manually.";
            var sb = new StringBuilder("Likely GameBanana matches (click Match to link one):");
            int i = 1;
            foreach (var x in c) sb.Append("\n" + (i++) + ". " + x.Name + (string.IsNullOrEmpty(x.Author) ? "" : " — by " + x.Author) + "  (#" + x.ModId + ")");
            return sb.ToString();
        }
    }
}
