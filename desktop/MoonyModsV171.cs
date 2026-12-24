// v1.7.1: hidden "MoonyMods.com" placeholder button in the top-right Moony corner column, below the GitHub: MoonyTwice and
// Discord: MoonySB badges. Collapsed by default (the column looks exactly as before). A non-blocking background check on startup
// shows it only when https://moonymods.com answers HTTP 200 AND the page is verified as Eric's / MoonyMods' own site.
// When shown, the GitHub / Discord / MoonyMods.com badges switch to a compact style (smaller avatar/icon, tighter padding and
// margins) and the corner column gets a fixed height equal to its previous height, so the column never grows.
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class MoonyModsSiteCheckV171
    {
        public const string SiteUrl = "https://moonymods.com";
        public const string WellKnownUrl = "https://moonymods.com/.well-known/moonymods.txt";
        public const int TimeoutMs = 6000;

        static readonly string[] ParkingPhrases = new string[]
        {
            "domain is for sale", "buy this domain", "sedoparking", "parked free", "godaddy", "namecheap parking",
            "afternic", "hugedomains", "this domain may be for sale", "domain parking", "parked domain"
        };
        static readonly string[] OwnerMarkers = new string[] { "moonymods", "moonytwice", "twoonymice" };

        public static bool HostOk(string finalHost)
        {
            string h = (finalHost ?? "").Trim().ToLowerInvariant();
            return h == "moonymods.com" || h == "www.moonymods.com";
        }

        public static bool HasParkingPhrase(string body)
        {
            string b = (body ?? "").ToLowerInvariant();
            foreach (var p in ParkingPhrases) if (b.Contains(p)) return true;
            return false;
        }

        public static bool HasOwnerMarker(string body)
        {
            string b = (body ?? "").ToLowerInvariant();
            foreach (var m in OwnerMarkers) if (b.Contains(m)) return true;
            return false;
        }

        // Homepage check: HTTP 200, final host is moonymods.com / www.moonymods.com, no parking phrases, and a MoonyMods owner marker.
        public static bool IsVerifiedMoonyModsSite(int statusCode, string body, string finalHost)
        {
            if (statusCode != 200) return false;
            if (!HostOk(finalHost)) return false;
            if (string.IsNullOrEmpty(body)) return false;
            if (HasParkingPhrase(body)) return false;
            return HasOwnerMarker(body);
        }

        // Alternate proof: /.well-known/moonymods.txt returns 200 on the MoonyMods host and contains twoonymice or MoonyMods.
        public static bool IsVerifiedWellKnown(int statusCode, string body, string finalHost)
        {
            if (statusCode != 200 || !HostOk(finalHost) || string.IsNullOrEmpty(body)) return false;
            if (HasParkingPhrase(body)) return false;
            string b = body.ToLowerInvariant();
            return b.Contains("twoonymice") || b.Contains("moonymods");
        }

        public sealed class FetchResult
        {
            public int Status = 0;
            public string Body = "";
            public string FinalHost = "";
        }

        public static FetchResult Fetch(string url)
        {
            var r = new FetchResult();
            try
            {
                try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = TimeoutMs;
                req.ReadWriteTimeout = TimeoutMs;
                req.AllowAutoRedirect = true;
                req.MaximumAutomaticRedirections = 5;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    r.Status = (int)resp.StatusCode;
                    try { r.FinalHost = resp.ResponseUri != null ? resp.ResponseUri.Host : ""; } catch { }
                    using (var s = resp.GetResponseStream())
                    using (var ms = new MemoryStream())
                    {
                        var buf = new byte[8192];
                        int n;
                        while (s != null && (n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            ms.Write(buf, 0, n);
                            if (ms.Length > 512 * 1024) break;
                        }
                        r.Body = Encoding.UTF8.GetString(ms.ToArray());
                    }
                }
            }
            catch (WebException wex)
            {
                try
                {
                    var hr = wex.Response as HttpWebResponse;
                    if (hr != null) { r.Status = (int)hr.StatusCode; r.FinalHost = hr.ResponseUri != null ? hr.ResponseUri.Host : ""; hr.Close(); }
                }
                catch { }
            }
            catch { }
            return r;
        }

        // Full background check. Never throws.
        public static bool CheckSiteVerified()
        {
            try
            {
                var home = Fetch(SiteUrl);
                if (IsVerifiedMoonyModsSite(home.Status, home.Body, home.FinalHost)) return true;
                if (home.Status == 200 && HostOk(home.FinalHost) && !HasParkingPhrase(home.Body))
                {
                    var wk = Fetch(WellKnownUrl);
                    if (IsVerifiedWellKnown(wk.Status, wk.Body, wk.FinalHost)) return true;
                }
                return false;
            }
            catch { return false; }
        }
    }

    public partial class MainWindow
    {
        public const string MoonyModsButtonTextV171 = "MoonyMods.com";
        Border moonyModsBtnV171;
        StackPanel headerRightColV171;
        double headerRightColBaselineV171 = double.NaN;   // column height with MoonyMods.com collapsed
        int moonyModsOpenCountV171;
        public static Func<bool> MoonyModsCheckHookForTestV171;   // tests: replaces the network check

        public Border MoonyModsButtonForTestV171 { get { return moonyModsBtnV171; } }
        public StackPanel HeaderRightColumnForTestV171 { get { return headerRightColV171; } }
        public double HeaderRightColumnBaselineForTestV171 { get { return headerRightColBaselineV171; } }
        public int MoonyModsOpenCountForTestV171 { get { return moonyModsOpenCountV171; } }

        internal void AddMoonyModsButtonV171(StackPanel col)
        {
            try
            {
                if (col == null || moonyModsBtnV171 != null) return;
                headerRightColV171 = col;
                var label = new TextBlock
                {
                    Text = MoonyModsButtonTextV171,
                    Tag = "MoonyModsLabelV171",
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xEE, 0xFF)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                };
                var normalBg = new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00));
                var hoverBg = new SolidColorBrush(Color.FromArgb(0x66, 0x3A, 0x46, 0x7A));
                var btn = new Border
                {
                    Tag = "MoonyModsButtonV171",
                    Child = label,
                    Background = normalBg,
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(3, 0, 8, 0),
                    Margin = new Thickness(10, 2, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Cursor = Cursors.Hand,
                    ToolTip = "Open moonymods.com",
                    Visibility = Visibility.Collapsed   // hidden placeholder until the site is live and verified
                };
                btn.MouseEnter += (s, e) => { btn.Background = hoverBg; };
                btn.MouseLeave += (s, e) => { btn.Background = normalBg; };
                btn.MouseLeftButtonUp += (s, e) => { OpenMoonyModsSiteV171(); e.Handled = true; };
                moonyModsBtnV171 = btn;
                col.Children.Add(btn);
            }
            catch { }
        }

        public bool OpenMoonyModsSiteV171()
        {
            moonyModsOpenCountV171++;
            if (isTestMode || Program.SelfTestRunV1422) return true;
            bool ok = BrowserLinks.Open(MoonyModsSiteCheckV171.SiteUrl);
            AppendLog(ok ? "Opened " + MoonyModsSiteCheckV171.SiteUrl + " in the browser." : "Could not open " + MoonyModsSiteCheckV171.SiteUrl + " in the browser.");
            return ok;
        }

        internal void StartMoonyModsSiteCheckV171()
        {
            try
            {
                if (moonyModsBtnV171 == null) return;
                if (headerRightColV171 != null && double.IsNaN(headerRightColBaselineV171) && headerRightColV171.ActualHeight > 0)
                    headerRightColBaselineV171 = headerRightColV171.ActualHeight;
                if (isTestMode || Program.SelfTestRunV1422) return;   // self-tests drive the visibility explicitly
                var t = new Thread(() =>
                {
                    bool ok = false;
                    try { ok = MoonyModsCheckHookForTestV171 != null ? MoonyModsCheckHookForTestV171() : MoonyModsSiteCheckV171.CheckSiteVerified(); }
                    catch { ok = false; }
                    if (!ok) return;
                    try { Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => SetMoonyModsButtonVisibleV171(true))); } catch { }
                });
                t.IsBackground = true;
                t.Name = "MoonyModsSiteCheckV171";
                t.Start();
            }
            catch { }
        }

        // Shows / hides the MoonyMods.com button. Showing switches the three badges to the compact style and pins the corner
        // column to its baseline height so the panel never expands.
        public void SetMoonyModsButtonVisibleV171(bool visible)
        {
            try
            {
                if (moonyModsBtnV171 == null || headerRightColV171 == null) return;
                if (visible)
                {
                    if (double.IsNaN(headerRightColBaselineV171) && headerRightColV171.ActualHeight > 0)
                        headerRightColBaselineV171 = headerRightColV171.ActualHeight;
                    ApplyMoonyCornerCompactV171(true);
                    moonyModsBtnV171.Visibility = Visibility.Visible;
                    if (!double.IsNaN(headerRightColBaselineV171)) headerRightColV171.Height = headerRightColBaselineV171;
                }
                else
                {
                    moonyModsBtnV171.Visibility = Visibility.Collapsed;
                    ApplyMoonyCornerCompactV171(false);
                    headerRightColV171.Height = double.NaN;
                }
            }
            catch { }
        }

        void ApplyMoonyCornerCompactV171(bool compact)
        {
            if (githubBadgeV1433 != null)
            {
                githubBadgeV1433.Padding = compact ? new Thickness(3, 0, 8, 0) : new Thickness(3, 2, 8, 2);
                githubBadgeV1433.Margin = compact ? new Thickness(10, 2, 0, 0) : new Thickness(10, 4, 0, 0);
            }
            if (githubIconV1433 != null)
            {
                double sz = compact ? 16 : GitHubIconSizeV1433;
                githubIconV1433.Width = sz; githubIconV1433.Height = sz;
                githubIconV1433.Margin = compact ? new Thickness(2, 1, 2, 1) : new Thickness(3, 3, 3, 3);
            }
            if (discordBadgeV1432 != null)
            {
                discordBadgeV1432.Padding = compact ? new Thickness(3, 0, 8, 0) : new Thickness(3, 2, 8, 2);
                discordBadgeV1432.Margin = compact ? new Thickness(10, 2, 0, 0) : new Thickness(10, 4, 0, 0);
            }
            if (discordAvatarImgV1432 != null)
            {
                double sz = compact ? 16 : DiscordAvatarSizeV1432;
                discordAvatarImgV1432.Width = sz; discordAvatarImgV1432.Height = sz;
                discordAvatarImgV1432.Clip = new EllipseGeometry(new Point(sz / 2, sz / 2), sz / 2, sz / 2);
                var host = discordAvatarImgV1432.Parent as Grid;
                if (host != null)
                {
                    host.Width = sz + 2; host.Height = sz + 2;
                    foreach (UIElement c in host.Children)
                    {
                        var ring = c as System.Windows.Shapes.Ellipse;
                        if (ring != null) { ring.Width = sz + 2; ring.Height = sz + 2; }
                    }
                }
            }
        }
    }
}
