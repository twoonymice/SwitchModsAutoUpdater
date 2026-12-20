// v1.4.14: resolves the public web page for a linked row (Component column open-in-browser icon).
using System;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class BrowserLinks
    {
        public static Func<string, bool> OpenHookForTest = null;   // tests capture the URL instead of launching a browser
        public static string LastOpenedForTest = "";

        // http/https only; anything else (file:, javascript:, ftp:, bare text) is rejected.
        public static bool IsWebUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            Uri u;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out u)) return false;
            return (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) && u.Host.Length > 0;
        }

        static string GitHubOrUrl(string repo)
        {
            string s = (repo ?? "").Trim();
            if (s.Length == 0) return "";
            if (Regex.IsMatch(s, @"^https?://", RegexOptions.IgnoreCase)) return IsWebUrl(s) ? s : "";
            if (Regex.IsMatch(s, @"^[A-Za-z][A-Za-z0-9+.\-]*:")) return "";   // other scheme
            if (Regex.IsMatch(s, @"^(www\.)?github\.com/", RegexOptions.IgnoreCase)) s = "https://" + s;
            if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return IsWebUrl(s) ? s : "";
            var m = Regex.Match(s, @"^([A-Za-z0-9_.\-]+)/([A-Za-z0-9_.\-]+?)(?:\.git)?/?$");
            if (m.Success) return "https://github.com/" + m.Groups[1].Value + "/" + m.Groups[2].Value;
            return "";
        }

        // Known source URL of a row, or "" when the row has no linked source.
        public static string UrlFor(ComponentRow r)
        {
            if (r == null) return "";
            try
            {
                if (r.IsCosmeticMod)
                {
                    string id = (r.GameBananaId ?? "").Trim();
                    string u = (r.GameBananaUrl ?? "").Trim();
                    if (id.Length == 0 && u.Length == 0) return "";
                    if (IsWebUrl(u)) return u;
                    if (Regex.IsMatch(id, @"^\d+$")) return "https://gamebanana.com/mods/" + id;
                    return "";
                }
                // v1.4.14: Smash plugin linked to GameBanana -> its GameBanana page.
                if (!string.IsNullOrEmpty(r.GameBananaId) || IsWebUrl(r.GameBananaUrl))
                {
                    if (IsWebUrl(r.GameBananaUrl)) return r.GameBananaUrl.Trim();
                    if (System.Text.RegularExpressions.Regex.IsMatch(r.GameBananaId.Trim(), @"^\d+$")) return "https://gamebanana.com/mods/" + r.GameBananaId.Trim();
                }
                if (r.ShowLinkSource) return "";
                var e = SourceLinks.ResolveRow(r);
                if (e.Unlinked) return "";
                string src = e.IsDirect ? e.DirectUrl : e.Repo;
                if (string.IsNullOrEmpty(src)) src = r.Repo ?? "";
                return GitHubOrUrl(src);
            }
            catch { return ""; }
        }

        public static bool Open(string url)
        {
            if (!IsWebUrl(url)) return false;
            url = url.Trim();
            LastOpenedForTest = url;
            if (OpenHookForTest != null) return OpenHookForTest(url);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); return true; }
            catch { return false; }
        }
    }

    // v1.4.14: lays out the mod name, then the open-in-browser icon immediately to its right (name is trimmed first when space is tight).
    public class NameWithIconPanel : System.Windows.Controls.Panel
    {
        protected override System.Windows.Size MeasureOverride(System.Windows.Size available)
        {
            double iconW = 0, h = 0;
            var icon = InternalChildren.Count > 1 ? InternalChildren[1] : null;
            if (icon != null)
            {
                icon.Measure(new System.Windows.Size(double.PositiveInfinity, available.Height));
                if (icon.Visibility != System.Windows.Visibility.Collapsed) iconW = icon.DesiredSize.Width;
                h = icon.DesiredSize.Height;
            }
            var text = InternalChildren.Count > 0 ? InternalChildren[0] : null;
            double tw = 0;
            if (text != null)
            {
                double avail = double.IsInfinity(available.Width) ? available.Width : Math.Max(0, available.Width - iconW);
                text.Measure(new System.Windows.Size(avail, available.Height));
                tw = text.DesiredSize.Width; h = Math.Max(h, text.DesiredSize.Height);
            }
            double w = tw + iconW;
            if (!double.IsInfinity(available.Width)) w = Math.Min(w, available.Width);
            return new System.Windows.Size(w, h);
        }
        protected override System.Windows.Size ArrangeOverride(System.Windows.Size final)
        {
            var text = InternalChildren.Count > 0 ? InternalChildren[0] : null;
            var icon = InternalChildren.Count > 1 ? InternalChildren[1] : null;
            double iconW = icon != null && icon.Visibility != System.Windows.Visibility.Collapsed ? icon.DesiredSize.Width : 0;
            double tw = Math.Max(0, final.Width - iconW);
            if (text != null)
            {
                tw = Math.Min(tw, text.DesiredSize.Width);
                text.Arrange(new System.Windows.Rect(0, 0, tw, final.Height));
            }
            if (icon != null) icon.Arrange(new System.Windows.Rect(tw, 0, iconW, final.Height));
            return final;
        }
    }
}
