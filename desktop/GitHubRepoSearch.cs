// v1.4.11: live GitHub repository candidate search for the Link Source dialog (Switch mods / Smash plugins).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class GhRepoCandidate
    {
        public string FullName = "";
        public string Description = "";
        public int Stars = 0;
        public string UpdatedAt = "";
        public bool Fork = false;
        public bool Archived = false;
        public int Confidence = 0;   // v1.4.13: 0-100 match confidence shown as a badge
        public string StarsText { get { return "★ " + Stars.ToString("N0"); } }
        public string UpdatedText
        {
            get
            {
                DateTime d;
                if (DateTime.TryParse(UpdatedAt, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out d))
                    return "updated " + d.ToString("yyyy-MM-dd");
                return "";
            }
        }
    }

    public class GhSearchResult
    {
        public List<GhRepoCandidate> Items = new List<GhRepoCandidate>();
        public string Error = "";
        public bool Ok { get { return Error.Length == 0; } }
    }

    public static class GitHubRepoSearch
    {
        // Test hook: given the query, returns the raw JSON body (or throws to simulate offline / rate limits).
        public static Func<string, string> FetchHook = null;

        static readonly HashSet<string> DropWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "lib", "plugin", "sysmodule", "mod", "the", "for", "nro", "ovl" };

        // Turns a mod name / file name into a smart GitHub search query.
        //   "libultimate_latency.nro" -> "ultimate latency switch"
        //   "Tinfoil" -> "tinfoil switch"
        //   "smash-present" -> "smash-present"
        public static string NormalizeQuery(string name)
        {
            string s = (name ?? "").Trim();
            if (s.Length == 0) return "switch homebrew";
            // strip trailing parenthetical notes, e.g. "Foo (Custom / Local)"
            s = Regex.Replace(s, @"\s*\((?:custom|local)[^)]*\)\s*$", "", RegexOptions.IgnoreCase).Trim();
            // take the file name if a path was given
            int slash = s.LastIndexOfAny(new[] { '/', '\\' });
            if (slash >= 0 && slash < s.Length - 1) s = s.Substring(slash + 1);
            s = Regex.Replace(s, @"\.(nro|ovl|nsp|kip|zip|nso|bin)$", "", RegexOptions.IgnoreCase);
            s = s.Replace('_', ' ');
            var words = s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (words.Count > 1 && words[0].Equals("lib", StringComparison.OrdinalIgnoreCase)) words.RemoveAt(0);
            else if (words.Count > 1 && words[0].Length > 5 && words[0].StartsWith("lib", StringComparison.OrdinalIgnoreCase)) words[0] = words[0].Substring(3);
            else if (words.Count == 1 && words[0].Length > 5 && words[0].StartsWith("lib", StringComparison.OrdinalIgnoreCase) && !words[0].StartsWith("lib-", StringComparison.OrdinalIgnoreCase))
                words[0] = words[0].Substring(3);
            words = words.Where(w => !DropWords.Contains(w)).ToList();
            words = DropRendererSuffixV2229(words);
            s = string.Join(" ", words).Trim();
            if (s.Length == 0) return "switch homebrew";
            string low = s.ToLowerInvariant();
            bool smashy = low.StartsWith("smash") || low.Contains("ssbu");
            if (!low.Contains("switch") && !smashy) s += " switch";
            return s;
        }


        // v2.2.29: graphics-backend suffixes (PPSSPP_GL.nro, PPSSPP_GLES2.nro) are not part of the project name.
        // GitHub search treats every word as required, so "ppsspp gl switch" returns nothing.
        static readonly HashSet<string> RendererSuffixV2229 = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "gl", "gles", "gles2", "gles3", "vk", "vulkan" };
        public static List<string> DropRendererSuffixV2229(List<string> words)
        {
            if (words == null || words.Count < 2) return words;
            var kept = new List<string>(words);
            while (kept.Count > 1 && RendererSuffixV2229.Contains(kept[kept.Count - 1]))
                kept.RemoveAt(kept.Count - 1);
            return kept;
        }

        // Query for a table row: prefer the detected file name (libultimate_latency.nro), else the component name.
        public static string QueryForRow(ComponentRow r)
        {
            if (r == null) return "switch homebrew";
            var files = SourceLinks.DetectedFiles(r);
            string basis = files.Count > 0 ? files[0] : (r.Component ?? "");
            if (string.IsNullOrWhiteSpace(basis)) basis = r.Component ?? "";
            return NormalizeQuery(basis);
        }

        public static string SearchUrl(string query)
        {
            return "https://api.github.com/search/repositories?q=" + Uri.EscapeDataString(query ?? "") + "&sort=stars&order=desc&per_page=8";
        }

        public static bool IsSn0wDeluxeFork(string fullName)
        {
            string f = (fullName ?? "").ToLowerInvariant();
            return f.Contains("sn0w") && f.Contains("deluxe");
        }

        static string Unescape(string v)
        {
            if (v == null) return "";
            v = v.Trim();
            if (v == "null") return "";
            if (v.Length >= 2 && v[0] == '"' && v[v.Length - 1] == '"') v = v.Substring(1, v.Length - 2);
            var sb = new StringBuilder();
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] == '\\' && i + 1 < v.Length)
                {
                    char c = v[++i];
                    if (c == 'n' || c == 'r' || c == 't') sb.Append(' ');
                    else if (c == 'u' && i + 4 < v.Length) { int code; if (int.TryParse(v.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out code)) sb.Append((char)code); i += 4; }
                    else sb.Append(c);
                }
                else sb.Append(v[i]);
            }
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        public static List<GhRepoCandidate> Parse(string json)
        {
            var list = new List<GhRepoCandidate>();
            if (string.IsNullOrEmpty(json)) return list;
            foreach (var o in JsonLite.Objects(json, "items"))
            {
                var m = JsonLite.Members(o).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
                var c = new GhRepoCandidate();
                if (m.ContainsKey("full_name")) c.FullName = Unescape(m["full_name"]);
                if (c.FullName.Length == 0 || !c.FullName.Contains("/")) continue;
                if (m.ContainsKey("description")) c.Description = Unescape(m["description"]);
                int st; if (m.ContainsKey("stargazers_count") && int.TryParse(m["stargazers_count"].Trim(), out st)) c.Stars = st;
                if (m.ContainsKey("pushed_at")) c.UpdatedAt = Unescape(m["pushed_at"]);
                if (c.UpdatedAt.Length == 0 && m.ContainsKey("updated_at")) c.UpdatedAt = Unescape(m["updated_at"]);
                if (m.ContainsKey("fork")) c.Fork = m["fork"].Trim() == "true";
                if (m.ContainsKey("archived")) c.Archived = m["archived"].Trim() == "true";
                if (IsSn0wDeluxeFork(c.FullName)) continue;   // never offer the SN0W Online Deluxe fork
                list.Add(c);
            }
            return list;
        }

        static string Fetch(string query)
        {
            if (FetchHook != null) return FetchHook(query);
            return GitHubApiCacheV169.GetString(SearchUrl(query), 15000);   // v1.6.9
        }

        // Never throws: network / rate-limit problems come back as Error text.
        public static GhSearchResult Search(string query)
        {
            var res = new GhSearchResult();
            if (string.IsNullOrWhiteSpace(query)) { res.Error = "Enter something to search for."; return res; }
            try
            {
                string body = Fetch(query.Trim());
                res.Items = Parse(body);
            }
            catch (WebException wex)
            {
                var hr = wex.Response as HttpWebResponse;
                int code = hr != null ? (int)hr.StatusCode : 0;
                if (code == 403 || code == 429) res.Error = "GitHub search rate limit reached — try again in a few minutes, or paste a repo link below.";
                else if (code == 422) res.Error = "GitHub could not understand that search — try different words.";
                else res.Error = "Could not reach GitHub search (offline?) — you can still paste a repo link below.";
            }
            catch (Exception)
            {
                res.Error = "Could not reach GitHub search — you can still paste a repo link below.";
            }
            return res;
        }
    }
}
