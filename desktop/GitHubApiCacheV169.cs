using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace SwitchAutoUpdater
{
    // v1.6.9: GitHub API conditional requests (ETag / If-None-Match) with a small persistent cache.
    // A 304 Not Modified response does not count against GitHub's unauthenticated rate limit.
    // When GitHub answers 403/429 because the rate limit is exhausted, the last cached body is returned.
    // An optional personal access token is read from the GITHUB_TOKEN environment variable or the
    // "github_token" field of ui_prefs.json; it is never written to disk by this class and never logged.
    public static class GitHubApiCacheV169
    {
        public const string FileName = "github_etag_cache.json";
        public const string RateLimitMessage = "GitHub API rate limit reached (60 requests/hour without a token) and no cached response is available yet. Try again later, or set a GitHub token in the GITHUB_TOKEN environment variable.";
        const int MaxEntries = 200;

        public static string OverridePathForTest;
        public static Func<string, string, RawResponse> TransportForTest;   // url, ifNoneMatch -> response (tests; no live GitHub)
        public static string LastNotice = "";
        public static int NotModifiedHits, RateLimitFallbacks;

        public sealed class RawResponse
        {
            public int Status;
            public string Body = "";
            public string ETag = "";
            public string RateRemaining = "";
            public string RateLimitMessage = "";
        }

        public sealed class RateLimitedException : WebException
        {
            public RateLimitedException(string msg) : base(msg) { }
        }

        sealed class Entry { public string ETag = ""; public string Body = ""; public long Saved = 0; }

        static readonly object Gate = new object();
        static Dictionary<string, Entry> mem;
        static string memPath;

        public static bool IsGitHubApi(string url)
        {
            return !string.IsNullOrEmpty(url) && url.StartsWith("https://api.github.com/", StringComparison.OrdinalIgnoreCase);
        }

        static string CachePath()
        {
            if (!string.IsNullOrEmpty(OverridePathForTest)) return OverridePathForTest;
            return Path.Combine(Program.BaseDir ?? ".", FileName);
        }

        static void LoadLocked()
        {
            string p = CachePath();
            if (mem != null && string.Equals(memPath, p, StringComparison.OrdinalIgnoreCase)) return;
            mem = new Dictionary<string, Entry>(StringComparer.Ordinal);
            memPath = p;
            try
            {
                if (!File.Exists(p)) return;
                var ser = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
                var root = ser.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
                object ents;
                if (root == null || !root.TryGetValue("entries", out ents)) return;
                var d = ents as Dictionary<string, object>;
                if (d == null) return;
                foreach (var kv in d)
                {
                    var e = kv.Value as Dictionary<string, object>;
                    if (e == null) continue;
                    object et, b, sv;
                    var en = new Entry();
                    if (e.TryGetValue("etag", out et) && et != null) en.ETag = et.ToString();
                    if (e.TryGetValue("body", out b) && b != null) en.Body = b.ToString();
                    if (e.TryGetValue("saved", out sv) && sv != null) { long l; long.TryParse(sv.ToString(), out l); en.Saved = l; }
                    mem[kv.Key] = en;
                }
            }
            catch { mem = new Dictionary<string, Entry>(StringComparer.Ordinal); }
        }

        static void SaveLocked()
        {
            try
            {
                if (mem.Count > MaxEntries)
                {
                    var keys = new List<string>(mem.Keys);
                    keys.Sort((a, b) => mem[a].Saved.CompareTo(mem[b].Saved));
                    for (int i = 0; i < keys.Count - MaxEntries; i++) mem.Remove(keys[i]);
                }
                var ents = new Dictionary<string, object>();
                foreach (var kv in mem)
                    ents[kv.Key] = new Dictionary<string, object> { { "etag", kv.Value.ETag }, { "body", kv.Value.Body }, { "saved", kv.Value.Saved } };
                var ser = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
                string p = CachePath();
                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = p + ".tmp";
                File.WriteAllText(tmp, ser.Serialize(new Dictionary<string, object> { { "entries", ents } }), new UTF8Encoding(false));
                if (File.Exists(p)) File.Replace(tmp, p, null); else File.Move(tmp, p);
            }
            catch { }
        }

        public static void ResetMemoryForTest() { lock (Gate) { mem = null; memPath = null; } NotModifiedHits = 0; RateLimitFallbacks = 0; LastNotice = ""; }

        public static string CachedBody(string url)
        {
            lock (Gate) { LoadLocked(); Entry e; return mem.TryGetValue(url ?? "", out e) ? e.Body : null; }
        }

        static string Token()
        {
            try
            {
                string t = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
                if (!string.IsNullOrWhiteSpace(t)) return t.Trim();
            }
            catch { }
            try
            {
                string p = Path.Combine(Path.GetDirectoryName(UiPrefsV166.OverridePathForTest ?? Path.Combine(Program.BaseDir ?? ".", "ui_prefs.json")) ?? ".", "ui_prefs.json");
                if (!string.IsNullOrEmpty(UiPrefsV166.OverridePathForTest)) p = UiPrefsV166.OverridePathForTest;
                if (File.Exists(p))
                {
                    var ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                    var d = ser.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
                    object v;
                    if (d != null && d.TryGetValue("github_token", out v) && v != null && v.ToString().Trim().Length > 0) return v.ToString().Trim();
                }
            }
            catch { }
            return "";
        }

        // Exposed for tests: true when a token would be sent (never returns the token).
        public static bool HasToken { get { return Token().Length > 0; } }

        static RawResponse Send(string url, string ifNoneMatch, int timeoutMs)
        {
            if (TransportForTest != null) return TransportForTest(url, ifNoneMatch);
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Accept = "application/vnd.github+json";
            req.Timeout = timeoutMs > 0 ? timeoutMs : 15000;
            req.ReadWriteTimeout = req.Timeout * 2;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (!string.IsNullOrEmpty(ifNoneMatch)) req.Headers["If-None-Match"] = ifNoneMatch;
            string tok = Token();
            if (tok.Length > 0) req.Headers["Authorization"] = "Bearer " + tok;
            HttpWebResponse resp = null;
            try
            {
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException wex)
                {
                    resp = wex.Response as HttpWebResponse;
                    if (resp == null) throw;
                }
                var rr = new RawResponse();
                rr.Status = (int)resp.StatusCode;
                rr.ETag = resp.Headers["ETag"] ?? "";
                rr.RateRemaining = resp.Headers["X-RateLimit-Remaining"] ?? "";
                using (var s = resp.GetResponseStream())
                using (var sr = new StreamReader(s, Encoding.UTF8))
                    rr.Body = sr.ReadToEnd();
                return rr;
            }
            finally { if (resp != null) resp.Close(); }
        }

        static bool IsRateLimited(RawResponse r)
        {
            if (r.Status == 429) return true;
            if (r.Status != 403) return false;
            if (r.RateRemaining == "0") return true;
            string b = (r.Body ?? "").ToLowerInvariant();
            return b.Contains("rate limit") || b.Contains("secondary rate");
        }

        // Returns the response body. Throws on non-success statuses exactly like the old direct calls,
        // except a rate-limited response with a cached body returns that body.
        public static string GetString(string url) { return GetString(url, 15000); }

        public static string GetString(string url, int timeoutMs)
        {
            int status;
            return GetString(url, timeoutMs, out status);
        }

        public static string GetString(string url, int timeoutMs, out int status)
        {
            if (!IsGitHubApi(url)) throw new ArgumentException("Not a GitHub API URL");
            string etag = "", cached = null;
            lock (Gate)
            {
                LoadLocked();
                Entry e;
                if (mem.TryGetValue(url, out e)) { etag = e.ETag ?? ""; cached = e.Body; if (string.IsNullOrEmpty(etag)) etag = ""; }
            }
            RawResponse r = Send(url, cached != null ? etag : "", timeoutMs);
            status = r.Status;
            if (r.Status == 200)
            {
                if (!string.IsNullOrEmpty(r.ETag))
                {
                    lock (Gate)
                    {
                        LoadLocked();
                        mem[url] = new Entry { ETag = r.ETag, Body = r.Body ?? "", Saved = DateTime.UtcNow.Ticks };
                        SaveLocked();
                    }
                }
                LastNotice = "";
                return r.Body ?? "";
            }
            if (r.Status == 304 && cached != null)
            {
                NotModifiedHits++;
                LastNotice = "";
                status = 200;
                return cached;
            }
            if (IsRateLimited(r) && cached != null)
            {
                RateLimitFallbacks++;
                LastNotice = "GitHub API rate limit reached; showing the last cached GitHub data.";
                status = 200;
                return cached;
            }
            if (IsRateLimited(r))
            {
                LastNotice = RateLimitMessage;
                throw new RateLimitedException(RateLimitMessage);
            }
            // Other failures (404, non-rate-limit 403, ...): behave like the previous direct request.
            var fake = MakeError(url, r);
            throw fake;
        }

        static WebException MakeError(string url, RawResponse r)
        {
            return new WebException("The remote server returned an error: (" + r.Status + ") for " + url + ".");
        }

        public static byte[] GetBytes(string url, int timeoutMs)
        {
            return Encoding.UTF8.GetBytes(GetString(url, timeoutMs));
        }
    }
}
