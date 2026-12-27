// v1.8.6 (Eric): owner/author avatar as the FINAL online thumbnail fallback layer.
// Order for a linked source thumbnail:
//   local .nro ASET icon / local preview.* / ui/ artwork (MakeBox, never reaches the online fetch)
//   > online artwork (GameBanana preview media, GitHub README images, generic page og:image)
//   > owner/author avatar (this file)
//   > generic placeholder.
// GitHub:    https://github.com/<owner>.png?size=256 (redirects to the 256px avatar, no API call).
// GameBanana: _aSubmitter._sHdAvatarUrl, else _aSubmitter._sAvatarUrl from the ProfilePage JSON.
// Other hosts (GitLab, Codeberg, generic pages): page og:image counts as artwork; the last layer is
//   the GitLab group/user avatar (API) or the page's apple-touch-icon.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class AvatarThumbFallbackV186
    {
        public const string MarkerV186 = "v186";

        // Tests only: replaces every HTTP GET (text and bytes). Return null to simulate a failure.
        public static Func<string, byte[]> HttpHookForTest = null;

        public static string GitHubOwner(string url)
        {
            var m = Regex.Match(url ?? "", @"^https?://(?:www\.)?github\.com/([A-Za-z0-9\-]+)(?:/|$)", RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            string owner = m.Groups[1].Value;
            string low = owner.ToLowerInvariant();
            if (low == "orgs" || low == "sponsors" || low == "features" || low == "topics" || low == "marketplace") return "";
            return owner;
        }

        public static string GitHubOwnerAvatarUrl(string url)
        {
            string owner = GitHubOwner(url);
            return owner.Length == 0 ? "" : "https://github.com/" + owner + ".png?size=256";
        }

        public static bool IsGitHub(string url)
        {
            return Regex.IsMatch(url ?? "", @"^https?://(?:www\.)?github\.com/", RegexOptions.IgnoreCase);
        }

        public static bool IsGameBanana(string url)
        {
            return Regex.IsMatch(url ?? "", @"^https?://(?:www\.)?gamebanana\.com/", RegexOptions.IgnoreCase);
        }

        static string JsonObject(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return "";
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

        static string JsonString(string obj, string key)
        {
            if (string.IsNullOrEmpty(obj)) return "";
            var m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            return m.Groups[1].Value.Replace("\\/", "/").Replace("\\\\", "\\");
        }

        // GameBanana submitter avatar from ProfilePage JSON (HD first). "" when the submitter has none.
        public static string GameBananaSubmitterAvatar(string profileJson)
        {
            string sub = JsonObject(profileJson, "_aSubmitter");
            if (sub.Length == 0) return "";
            string hd = JsonString(sub, "_sHdAvatarUrl");
            if (IsHttp(hd)) return hd;
            string av = JsonString(sub, "_sAvatarUrl");
            return IsHttp(av) ? av : "";
        }

        static bool IsHttp(string u)
        {
            return !string.IsNullOrEmpty(u) && Regex.IsMatch(u, @"^https?://", RegexOptions.IgnoreCase);
        }

        // Last-layer avatar URL that can be derived without fetching a page (GitHub only).
        public static string StaticAvatarUrl(string sourceUrl)
        {
            if (IsGitHub(sourceUrl)) return GitHubOwnerAvatarUrl(sourceUrl);
            return "";
        }

        static string AbsUrl(string href, string pageUrl)
        {
            href = (href ?? "").Trim();
            if (href.Length == 0 || href.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return "";
            try
            {
                var b = new Uri(pageUrl);
                return new Uri(b, href).AbsoluteUri;
            }
            catch { return ""; }
        }

        static string MetaContent(string html, string prop)
        {
            foreach (Match m in Regex.Matches(html ?? "", @"<meta\b[^>]*>", RegexOptions.IgnoreCase))
            {
                string tag = m.Value;
                if (!Regex.IsMatch(tag, @"(?:property|name)\s*=\s*[""']" + Regex.Escape(prop) + @"[""']", RegexOptions.IgnoreCase)) continue;
                var c = Regex.Match(tag, @"content\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                if (c.Success) return System.Net.WebUtility.HtmlDecode(c.Groups[1].Value);
            }
            return "";
        }

        // Generic page artwork: og:image / twitter:image.
        public static string PageArtworkUrl(string html, string pageUrl)
        {
            string og = MetaContent(html, "og:image");
            if (og.Length == 0) og = MetaContent(html, "og:image:url");
            if (og.Length == 0) og = MetaContent(html, "twitter:image");
            return AbsUrl(og, pageUrl);
        }

        // Generic page icon: apple-touch-icon (largest declared size), used only as the last layer.
        public static string PageIconUrl(string html, string pageUrl)
        {
            string best = ""; int bestSize = -1;
            foreach (Match m in Regex.Matches(html ?? "", @"<link\b[^>]*>", RegexOptions.IgnoreCase))
            {
                string tag = m.Value;
                var rel = Regex.Match(tag, @"rel\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                if (!rel.Success || rel.Groups[1].Value.ToLowerInvariant().IndexOf("apple-touch-icon", StringComparison.Ordinal) < 0) continue;
                var href = Regex.Match(tag, @"href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                if (!href.Success) continue;
                int size = 0;
                var sz = Regex.Match(tag, @"sizes\s*=\s*[""'](\d+)", RegexOptions.IgnoreCase);
                if (sz.Success) int.TryParse(sz.Groups[1].Value, out size);
                if (size > bestSize) { bestSize = size; best = href.Groups[1].Value; }
            }
            if (best.Length == 0)
            {
                try { best = new Uri(new Uri(pageUrl), "/apple-touch-icon.png").AbsoluteUri; return best; } catch { return ""; }
            }
            return AbsUrl(best, pageUrl);
        }

        public static byte[] GetBytes(string url)
        {
            try
            {
                if (!IsHttp(url)) return null;
                if (HttpHookForTest != null) return HttpHookForTest(url);
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 15000;
                req.AllowAutoRedirect = true;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
            }
            catch { return null; }
        }

        static string GetText(string url)
        {
            byte[] b = GetBytes(url);
            if (b == null || b.Length == 0) return "";
            if (b.Length > 2 * 1024 * 1024) return "";
            return Encoding.UTF8.GetString(b);
        }

        // GitLab: /<group>/<project> -> group/user avatar via the public API (avatar_url).
        public static string GitLabAvatarFromApiJson(string json)
        {
            string a = JsonString(json, "avatar_url");
            return IsHttp(a) ? a : "";
        }

        // Ordered last-layer candidates for a source whose artwork candidates all failed.
        // knownAvatar: avatar already learned while fetching details (GameBanana submitter), may be "".
        // pageHtml: optional already-downloaded page HTML for generic hosts.
        public static List<string> LastLayerCandidates(string sourceUrl, string knownAvatar)
        {
            var list = new List<string>();
            if (IsHttp(knownAvatar)) list.Add(knownAvatar);
            if (IsGitHub(sourceUrl))
            {
                string gh = GitHubOwnerAvatarUrl(sourceUrl);
                if (gh.Length > 0 && !list.Contains(gh)) list.Add(gh);
                return list;
            }
            if (IsGameBanana(sourceUrl)) return list;   // submitter avatar only comes from the profile JSON
            var gl = Regex.Match(sourceUrl ?? "", @"^https?://(?:www\.)?gitlab\.com/([^/?#]+)", RegexOptions.IgnoreCase);
            if (gl.Success)
            {
                try
                {
                    string api = "https://gitlab.com/api/v4/groups/" + Uri.EscapeDataString(gl.Groups[1].Value);
                    string av = GitLabAvatarFromApiJson(GetText(api));
                    if (av.Length == 0)
                        av = GitLabAvatarFromApiJson(GetText("https://gitlab.com/api/v4/users?username=" + Uri.EscapeDataString(gl.Groups[1].Value)));
                    // users endpoint returns an array; avatar_url still extracted by key.
                    if (av.Length > 0 && !list.Contains(av)) list.Add(av);
                }
                catch { }
            }
            if (IsHttp(sourceUrl))
            {
                string html = GetText(sourceUrl);
                string icon = PageIconUrl(html, sourceUrl);
                if (icon.Length > 0 && !list.Contains(icon)) list.Add(icon);
            }
            return list;
        }

        // Generic host artwork (og:image), tried BEFORE the last-layer avatar/icon.
        public static string GenericArtworkUrl(string sourceUrl)
        {
            if (!IsHttp(sourceUrl) || IsGitHub(sourceUrl) || IsGameBanana(sourceUrl)) return "";
            return PageArtworkUrl(GetText(sourceUrl), sourceUrl);
        }
    
        // v1.8.6: runs only after every artwork candidate failed. Returns a decoded bitmap or null.
        // knownAvatar: avatar learned during the details fetch (may be empty).
        public static System.Windows.Media.Imaging.BitmapSource FetchLastLayerThumb(string sourceUrl, string knownAvatar)
        {
            bool isPfp; string owner;
            return FetchLastLayerThumbV187(sourceUrl, knownAvatar, "", out isPfp, out owner);
        }

        // v1.8.7 (Eric): same last-layer fetch, also reporting whether the picture that won is an
        // owner/author PFP (GitHub owner, GameBanana submitter, GitLab group/user) and that owner's name.
        // Generic og:image artwork and a site apple-touch-icon are never reported as an owner PFP.
        public static System.Windows.Media.Imaging.BitmapSource FetchLastLayerThumbV187(string sourceUrl, string knownAvatar, string knownOwner,
            out bool isOwnerPfp, out string ownerName)
        {
            string layer;
            return FetchLastLayerThumbV188(sourceUrl, knownAvatar, knownOwner, out isOwnerPfp, out ownerName, out layer);
        }

        // v1.8.8: also reports which last layer won: "owner" (owner/author PFP), "site" (og:image artwork) or "icon" (apple-touch-icon).
        public static System.Windows.Media.Imaging.BitmapSource FetchLastLayerThumbV188(string sourceUrl, string knownAvatar, string knownOwner,
            out bool isOwnerPfp, out string ownerName, out string layer)
        {
            layer = "";
            isOwnerPfp = false; ownerName = "";
            var tried = new List<string>();
            if (!IsGitHub(sourceUrl) && !IsGameBanana(sourceUrl))
            {
                string art = GenericArtworkUrl(sourceUrl);   // og:image is page artwork, ahead of any avatar/icon
                if (art.Length > 0)
                {
                    tried.Add(art);
                    var ab = DecodeBytes(GetBytes(art));
                    if (ab != null) { layer = "site"; return ab; }   // page artwork, not an owner PFP
                }
            }
            string known = knownAvatar ?? "";
            if (IsGameBanana(sourceUrl) && known.Length == 0)
            {
                // Details were unavailable/uncached: read the submitter avatar from the profile JSON directly.
                var m = Regex.Match(sourceUrl ?? "", @"gamebanana\.com/(mods|wips|sounds)/(\d+)", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    string model = m.Groups[1].Value.ToLowerInvariant() == "wips" ? "Wip" : m.Groups[1].Value.ToLowerInvariant() == "sounds" ? "Sound" : "Mod";
                    string pj = GetText("https://gamebanana.com/apiv11/" + model + "/" + m.Groups[2].Value + "/ProfilePage");
                    known = GameBananaSubmitterAvatar(pj);
                    if (string.IsNullOrEmpty(knownOwner)) knownOwner = GameBananaSubmitterName(pj);
                }
            }
            if (IsGameBanana(sourceUrl) && string.IsNullOrEmpty(knownOwner) && IsHttp(known))
            {
                // Avatar already learned from details, but not the submitter name: read it once (avatar fallback only).
                var m2 = Regex.Match(sourceUrl ?? "", @"gamebanana\.com/(mods|wips|sounds)/(\d+)", RegexOptions.IgnoreCase);
                if (m2.Success)
                {
                    string model2 = m2.Groups[1].Value.ToLowerInvariant() == "wips" ? "Wip" : m2.Groups[1].Value.ToLowerInvariant() == "sounds" ? "Sound" : "Mod";
                    knownOwner = GameBananaSubmitterName(GetText("https://gamebanana.com/apiv11/" + model2 + "/" + m2.Groups[2].Value + "/ProfilePage"));
                }
            }
            foreach (string u in LastLayerCandidates(sourceUrl, known))
            {
                if (tried.Contains(u)) continue;
                tried.Add(u);
                var b = DecodeBytes(GetBytes(u));
                if (b != null)
                {
                    bool icon = !IsGitHub(sourceUrl) && !IsGameBanana(sourceUrl) && !IsGitLabAvatarCandidateV187(sourceUrl, u, known);
                    if (!icon)
                    {
                        isOwnerPfp = true;
                        ownerName = OwnerNameForV187(sourceUrl, knownOwner);
                        layer = "owner";
                    }
                    else layer = "icon";
                    return b;
                }
            }
            return null;
        }

        static System.Windows.Media.Imaging.BitmapSource DecodeBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try { return GbThumbnails.Decode(bytes); } catch { return null; }
        }

        // v1.8.7: GameBanana submitter display name (_aSubmitter._sName).
        public static string GameBananaSubmitterName(string profileJson)
        {
            string sub = JsonObject(profileJson, "_aSubmitter");
            return sub.Length == 0 ? "" : JsonString(sub, "_sName").Trim();
        }

        public static string GitLabOwner(string url)
        {
            var gl = Regex.Match(url ?? "", @"^https?://(?:www\.)?gitlab\.com/([^/?#]+)", RegexOptions.IgnoreCase);
            if (!gl.Success) return "";
            try { return Uri.UnescapeDataString(gl.Groups[1].Value); } catch { return gl.Groups[1].Value; }
        }

        // A generic-host candidate is the GitLab avatar when the source is on gitlab.com and the URL is not the
        // site icon; the known avatar learned from details also counts.
        static bool IsGitLabAvatarCandidateV187(string sourceUrl, string candidate, string known)
        {
            if (GitLabOwner(sourceUrl).Length == 0) return false;
            if (!string.IsNullOrEmpty(known) && candidate == known) return true;
            string low = (candidate ?? "").ToLowerInvariant();
            return low.IndexOf("apple-touch-icon", StringComparison.Ordinal) < 0;
        }

        static string OwnerNameForV187(string sourceUrl, string knownOwner)
        {
            if (IsGitHub(sourceUrl)) return GitHubOwner(sourceUrl);
            if (IsGameBanana(sourceUrl)) return (knownOwner ?? "").Trim();
            string gl = GitLabOwner(sourceUrl);
            if (gl.Length > 0) return gl;
            return (knownOwner ?? "").Trim();
        }
}
}
