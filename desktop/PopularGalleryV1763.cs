// v1.7.63: multi-image gallery for Popular Mods details + thumbnail lightbox.
// GameBanana: all _aPreviewMedia._aImages from ProfilePage. GitHub: images embedded in the README.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class PopularGalleryV1763
    {
        public const int MaxImages = 16;

        // Wrap-around navigation index. Pure; unit-tested.
        public static int WrapIndex(int current, int delta, int count)
        {
            if (count <= 0) return 0;
            int i = (current + delta) % count;
            return i < 0 ? i + count : i;
        }

        // v1.7.66: GameBanana size variants (530-90_x.jpg, 220-90_x.jpg) -> original full-res file (x.jpg).
        // Non-GameBanana / already-original URLs pass through unchanged.
        public static string FullResUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url ?? "";
            return Regex.Replace(url, @"/\d+-\d+_", "/");
        }

        public static string Counter(int index, int count)
        {
            return count > 1 ? (index + 1) + " / " + count : "";
        }

        // All GameBanana preview images from ProfilePage JSON (reuses the v1.4.30 parser).
        public static List<string> ParseGameBananaImages(string profileJson)
        {
            var urls = GameBananaClient.ExtractAllPreviewImages(profileJson ?? "");
            return Cap(Dedupe(urls));
        }

        // Images embedded in a GitHub README (markdown ![alt](url) and <img src="url">).
        // Relative paths resolve against raw.githubusercontent.com/<repo>/HEAD/. Badges/SVGs skipped.
        public static List<string> ParseReadmeImages(string readme, string repo)
        {
            var urls = new List<string>();
            if (string.IsNullOrEmpty(readme)) return urls;
            string baseUrl = "https://raw.githubusercontent.com/" + (repo ?? "") + "/HEAD/";
            foreach (Match m in Regex.Matches(readme, @"!\[[^\]]*\]\(\s*<?([^)\s>]+)>?(?:\s+""[^""]*"")?\s*\)"))
                Add(urls, Resolve(m.Groups[1].Value, baseUrl));
            foreach (Match m in Regex.Matches(readme, @"<img[^>]+src\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase))
                Add(urls, Resolve(m.Groups[1].Value, baseUrl));
            return Cap(urls);
        }

        static string Resolve(string url, string baseUrl)
        {
            string u = (url ?? "").Trim();
            if (u.Length == 0) return "";
            if (u.StartsWith("//")) return "https:" + u;
            if (Regex.IsMatch(u, @"^https?://", RegexOptions.IgnoreCase))
            {
                // github.com/<owner>/<repo>/blob/<branch>/<path> -> raw URL
                var m = Regex.Match(u, @"^https?://github\.com/([^/]+/[^/]+)/blob/(.+)$", RegexOptions.IgnoreCase);
                if (m.Success) return "https://raw.githubusercontent.com/" + m.Groups[1].Value + "/" + m.Groups[2].Value;
                return u;
            }
            if (u.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || u.StartsWith("#")) return "";
            return baseUrl + u.TrimStart('.', '/').Replace("./", "");
        }

        static void Add(List<string> urls, string u)
        {
            if (string.IsNullOrEmpty(u)) return;
            string low = u.ToLowerInvariant();
            if (low.Contains("shields.io") || low.Contains("/badge") || low.Contains("badge.") ||
                low.EndsWith(".svg") || low.Contains(".svg?") || low.Contains("travis") ||
                low.Contains("codecov") || low.Contains("discord.gg") || low.Contains("patreon")) return;
            if (!Regex.IsMatch(low, @"\.(png|jpe?g|gif|webp|bmp)(\?|$)") && !low.Contains("user-images.githubusercontent.com") && !low.Contains("githubusercontent.com")) return;
            if (!urls.Contains(u)) urls.Add(u);
        }

        static List<string> Dedupe(List<string> urls)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var outp = new List<string>();
            foreach (var u in urls ?? new List<string>())
            {
                if (string.IsNullOrEmpty(u)) continue;
                string key = Regex.Replace(u, @"/\d+-\d+_", "/");   // GameBanana size variants of same image
                if (seen.Add(key)) outp.Add(u);
            }
            return outp;
        }

        static List<string> Cap(List<string> urls)
        {
            if (urls.Count > MaxImages) urls.RemoveRange(MaxImages, urls.Count - MaxImages);
            return urls;
        }

        // Merge a fetched list with the entry thumbnail (thumbnail first if not already present).
        public static List<string> Merge(string thumbnailUrl, List<string> fetched)
        {
            var urls = Dedupe(fetched);
            if (!string.IsNullOrEmpty(thumbnailUrl))
            {
                // Drop size-variant duplicates of the thumbnail (same file, different size prefix).
                string thumbFile = ImageLightbox.FullResolutionUrl(thumbnailUrl);
                urls.RemoveAll(u => string.Equals(ImageLightbox.FullResolutionUrl(u), thumbFile, StringComparison.OrdinalIgnoreCase));
                urls.Insert(0, thumbnailUrl);
            }
            return Cap(urls);
        }
    }
}
