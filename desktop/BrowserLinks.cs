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

        // v1.4.18: GameBanana page for a row from its URL, numeric id, or the saved gamebanana_mods.json mapping.
        public static string GameBananaUrlFor(ComponentRow r)
        {
            if (r == null) return "";
            string u = (r.GameBananaUrl ?? "").Trim();
            if (IsWebUrl(u)) return u;
            string id = (r.GameBananaId ?? "").Trim();
            var m = Regex.Match(id, @"(?:(mods|wips|sounds)/)?(\d+)$", RegexOptions.IgnoreCase);
            if (id.Length > 0 && m.Success)
                return "https://gamebanana.com/" + (m.Groups[1].Success ? m.Groups[1].Value.ToLowerInvariant() : "mods") + "/" + m.Groups[2].Value;
            if (u.Length > 0)
            {
                var mu = Regex.Match(u, @"gamebanana\.com/(mods|wips|sounds)/(\d+)", RegexOptions.IgnoreCase);
                if (mu.Success) return "https://gamebanana.com/" + mu.Groups[1].Value.ToLowerInvariant() + "/" + mu.Groups[2].Value;
            }
            try
            {
                if (r.IsCosmeticMod || !string.IsNullOrEmpty(r.ModFolder))
                {
                    string folder = ModConflictDetector.ExtractModFolderName(r);
                    if (!string.IsNullOrEmpty(folder))
                    {
                        GbModMapping mp;
                        if (SourceLinkSnapshotV189.Mappings().TryGetValue(folder, out mp) && mp != null)   // v1.8.9
                        {
                            if (IsWebUrl(mp.Url)) return mp.Url.Trim();
                            if (Regex.IsMatch(mp.ModId ?? "", @"^\d+$")) return "https://gamebanana.com/mods/" + mp.ModId;
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        // Known source URL of a row, or "" when the row has no linked source.
        public static string UrlFor(ComponentRow r)
        {
            if (r == null) return "";
            try
            {
                // v1.4.18: GameBanana link (URL or id, mods/wips/sounds) for ANY row, including ARCropolis mods.
                string gb = GameBananaUrlFor(r);
                if (gb.Length > 0) return gb;
                if (r.IsCosmeticMod)
                {
                    // Fall through to a custom Link Source URL / repo if one exists.
                    var ec = SourceLinks.ResolveRow(r);
                    if (ec.FromCustom && !ec.Unlinked)
                    {
                        string cs = ec.IsDirect ? ec.DirectUrl : ec.Repo;
                        return GitHubOrUrl(cs);
                    }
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
