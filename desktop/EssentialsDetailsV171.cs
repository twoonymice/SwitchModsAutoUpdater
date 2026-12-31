// v1.7.1: Essentials kit source links + Details modal.
// Adds, on every Starter Essentials Kit and Smasher Essentials Kit row (Recommended and Optional), the installed mod list's
// open-in-browser icon immediately right of the mod name and a compact "Details" button right of that icon.
// Details opens a dark-theme modal: name, Recommended/Optional, built-in summary, Open Source Page, and live details fetched
// asynchronously (GitHub repo metadata + latest release, or GameBanana ProfilePage) with an in-memory session cache.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class EssentialsSourceV171
    {
        // Source page for a kit item: its GitHub repo (owner/repo or URL) or a GameBanana URL. "" when none is known.
        public static string UrlFor(StarterEssential e)
        {
            if (e == null) return "";
            string s = (e.Repo ?? "").Trim();
            if (s.Length == 0) return e.PageUrlV200 ?? "";
            if (Regex.IsMatch(s, @"^(www\.)?github\.com/", RegexOptions.IgnoreCase)) s = "https://" + s;
            if (Regex.IsMatch(s, @"^https?://", RegexOptions.IgnoreCase)) return BrowserLinks.IsWebUrl(s) ? s : "";
            var m = Regex.Match(s, @"^([A-Za-z0-9_.\-]+)/([A-Za-z0-9_.\-]+?)(?:\.git)?/?$");
            return m.Success ? "https://github.com/" + m.Groups[1].Value + "/" + m.Groups[2].Value : "";
        }

        public static bool IsGameBanana(string url) { return Regex.IsMatch(url ?? "", @"^https?://(www\.)?gamebanana\.com/", RegexOptions.IgnoreCase); }
        public static string SiteName(string url) { return IsGameBanana(url) ? "GameBanana" : (Regex.IsMatch(url ?? "", @"github\.com/", RegexOptions.IgnoreCase) ? "GitHub" : "the web"); }

        static readonly Dictionary<string, string> Summaries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "atmosphere", "Atmosphère is the custom firmware (CFW) that the rest of this setup runs on. It loads sysmodules, patches, and mods from the SD card." },
            { "hekate", "Hekate is the bootloader and boot menu (with the Nyx graphical interface) used to launch Atmosphère / CFW and manage the SD card over USB." },
            { "sys-patch", "sys-patch applies runtime patches so homebrew and mods keep working on current firmware." },
            { "ftpsrv", "ftpsrv is an FTP server sysmodule that lets this app reach the Switch SD card over Wi-Fi (port 5000)." },
            { "nx-ovlloader", "nx-ovlloader is the sysmodule that loads overlay menus such as Ultrahand when you open the overlay combo." },
            { "ultrahand", "Ultrahand Overlay is the overlay menu that hosts .ovl overlays such as SwitchUpdater.ovl." },
            { "switchupdater-ovl", "SwitchUpdater.ovl is the companion overlay for Switch Mods Auto-Updater, showing update status on the Switch." },
            { "ozone", "Ozone / Skyline is the plugin loader for Super Smash Bros. Ultimate that loads Skyline plugins (.nro) such as ARCropolis and Smashline." },
            { "arcropolis", "ARCropolis is the Smash Ultimate mod manager plugin that loads cosmetic and gameplay mods from the SD card." },
            { "nro-hook", "NRO Hook is a shared Skyline library plugin used by other Smash plugins." },
            { "param-hook", "Param Hook is a shared Skyline library plugin that lets plugins read and modify game parameters." },
            { "smashline", "Smashline is a Skyline plugin framework used by moveset and gameplay plugins." },
            { "online-deluxe", "SSBU Online Deluxe (Delay Mod bundle) is a Skyline plugin that adds online-focused options for Smash Ultimate, including the latency/delay controls (official saad-script release). It replaces the old Ultimate Latency / latency slider mod — remove that plugin if it is still installed." },
            { "pia-manager", "SSBU PIA Manager (libssbu_pia_manager.nro) is a shared network library plugin used by online Smash plugins." },
            { "imgui-smash", "imgui-smash (libimgui_smash.nro) is a shared UI library plugin used by Smash plugins that draw in-game menus." },
            { "training-modpack", "Training Modpack adds training-mode tools and practice features to Smash Ultimate." },
            { "moonydetect", "MoonyDetect is a Smash plugin that shows opponent info using a bundled GeoIP database." },
            { "switchupdater-hud", "Switch Updater HUD is the in-game Smash plugin companion for Switch Mods Auto-Updater." },
        };

        public static string SummaryFor(StarterEssential e)
        {
            if (e == null) return "";
            string s;
            if (Summaries.TryGetValue(e.Id ?? "", out s)) return s;
            if (!string.IsNullOrEmpty(e.ManualNote)) return e.ManualNote;
            return (e.Name ?? "") + " (" + (e.Category ?? "") + ").";
        }

        // Same external-link icon as the installed mod list (Component column): transparent button, slate stroke, sky-blue on hover.
        static ControlTemplate browserIconTemplateV189;
        public static Button MakeBrowserIcon(string url, string id)
        {
            Button b;
            if (browserIconTemplateV189 != null)
            {
                // v1.8.9: reuse the parsed template instead of parsing XAML for every gallery card.
                b = new Button { Tag = "EssentialsBrowserLinkV171", Cursor = System.Windows.Input.Cursors.Hand, Focusable = false, Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0), Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), Width = 16, Height = 18,
                    VerticalAlignment = VerticalAlignment.Center, Template = browserIconTemplateV189 };
                return WireBrowserIconV189(b, url, id);
            }
            string xaml =
                "<Button xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Tag='EssentialsBrowserLinkV171' Cursor='Hand' Focusable='False' Background='Transparent' BorderThickness='0' Padding='0' Margin='6,0,0,0' Width='16' Height='18' VerticalAlignment='Center'>" +
                "<Button.Template><ControlTemplate TargetType='Button'>" +
                "<Border Background='Transparent'><Viewbox Width='13' Height='13'><Canvas Width='24' Height='24'>" +
                "<Path x:Name='extIcon' Stroke='#94A3B8' StrokeThickness='2.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Data='M18,13 V19 A2,2 0 0 1 16,21 H5 A2,2 0 0 1 3,19 V8 A2,2 0 0 1 5,6 H11 M15,3 H21 V9 M10,14 L21,3'/>" +
                "</Canvas></Viewbox></Border>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='extIcon' Property='Stroke' Value='#38BDF8'/></Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></Button.Template></Button>";
            b = (Button)XamlReader.Parse(xaml);
            browserIconTemplateV189 = b.Template;
            return WireBrowserIconV189(b, url, id);
        }
        static Button WireBrowserIconV189(Button b, string url, string id)
        {
            b.ToolTip = "Open on " + SiteName(url) + ": " + url;
            System.Windows.Automation.AutomationProperties.SetAutomationId(b, "EssentialsBrowserLinkV171:" + id);
            b.Click += (s, e) => { e.Handled = true; BrowserLinks.Open(url); };
            return b;
        }

        // Same compact "Details" button style as the installed mod list's Installed column.
        public static Button MakeDetailsButton(string id)
        {
            string xaml =
                "<Button xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Tag='EssentialsDetailsV171' Content='Details' VerticalAlignment='Center' Margin='6,0,0,0' Padding='7,0,7,0' Height='20' MinWidth='48' FontSize='10.5' FontWeight='SemiBold' Cursor='Hand' BorderThickness='1' Focusable='False' Background='#1B2A4A' BorderBrush='#3B5BDB' Foreground='#CFE0FF'>" +
                "<Button.Template><ControlTemplate TargetType='Button'>" +
                "<Border CornerRadius='7' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></Button.Template>" +
                "<Button.Style><Style TargetType='Button'>" +
                "<Style.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='#253B66'/><Setter Property='BorderBrush' Value='#6E9BFF'/></Trigger></Style.Triggers>" +
                "</Style></Button.Style></Button>";
            var b = (Button)XamlReader.Parse(xaml);
            b.ToolTip = "Show details for this essential from its source page";
            System.Windows.Automation.AutomationProperties.SetAutomationId(b, "EssentialsDetailsV171:" + id);
            return b;
        }
    }

    public sealed class EssentialsLiveDetailsV171
    {
        public string Site = "";
        public string Title = "";
        public string Description = "";
        public string Author = "";
        public string Stars = "";
        public string License = "";
        public string Homepage = "";
        public string LatestTag = "";
        public string LatestDate = "";
        public string ReleaseNotes = "";
        public string Version = "";
        public string Updated = "";
        public string PreviewUrl = "";
        public List<string> ImageUrls = new List<string>();   // v1.7.63: gallery images (GB preview media / GitHub README)
        public byte[] PreviewBytes;
        public string AvatarUrl = "";   // v1.8.6: owner/author avatar, final thumbnail fallback only (never a gallery image)
        public string Note = "";
        public bool Ok;
    }

    public static class EssentialsDetailsFetcherV171
    {
        static readonly object Gate = new object();
        static readonly Dictionary<string, EssentialsLiveDetailsV171> Cache = new Dictionary<string, EssentialsLiveDetailsV171>(StringComparer.OrdinalIgnoreCase);
        public static Func<string, string> HttpHookForTest = null;   // tests only

        internal static EssentialsLiveDetailsV171 SwapForTestV2218(string url, EssentialsLiveDetailsV171 value)
        {
            lock (Gate)
            {
                EssentialsLiveDetailsV171 old;
                Cache.TryGetValue(url, out old);
                if (value == null) Cache.Remove(url); else Cache[url] = value;
                return old;
            }
        }

        public static EssentialsLiveDetailsV171 Cached(string url)
        {
            lock (Gate) { EssentialsLiveDetailsV171 d; return Cache.TryGetValue(url ?? "", out d) ? d : null; }
        }

        static string Get(string url)
        {
            if (HttpHookForTest != null) return HttpHookForTest(url);
            if (url.StartsWith("https://api.github.com/", StringComparison.OrdinalIgnoreCase)) return GitHubApiCacheV169.GetString(url, 15000);
            return GameBananaClient.HttpGet(url);
        }

        static Dictionary<string, object> Parse(string json)
        {
            try { return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }.DeserializeObject(json ?? "") as Dictionary<string, object>; }
            catch { return null; }
        }
        static string S(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }

        static string Date(string iso)
        {
            DateTime dt;
            if (DateTime.TryParse(iso ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
                return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return "";
        }

        public static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string s = html;
            s = Regex.Replace(s, @"<\s*(br|/p|/div|/li|/h[1-6])\s*/?>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<\s*li[^>]*>", "• ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", "");
            s = WebUtility.HtmlDecode(s);
            s = s.Replace("\r\n", "\n").Replace("\r", "\n");
            s = Regex.Replace(s, @"[ \t]+\n", "\n");
            s = Regex.Replace(s, @"\n{3,}", "\n\n");
            return s.Trim();
        }

        static string Trim(string s, int max) { s = s ?? ""; return s.Length <= max ? s : s.Substring(0, max).TrimEnd() + " …"; }

        // Runs on a background thread. Never throws.
        public static EssentialsLiveDetailsV171 Fetch(string url)
        {
            var hit = Cached(url);
            if (hit != null) return hit;
            var d = new EssentialsLiveDetailsV171();
            bool cacheable = false;
            try
            {
                if (EssentialsSourceV171.IsGameBanana(url))
                {
                    d.Site = "GameBanana";
                    var m = Regex.Match(url, @"gamebanana\.com/(mods|wips|sounds)/(\d+)", RegexOptions.IgnoreCase);
                    if (!m.Success) { d.Note = "This GameBanana link could not be read."; }
                    else
                    {
                        string model = m.Groups[1].Value.ToLowerInvariant() == "wips" ? "Wip" : m.Groups[1].Value.ToLowerInvariant() == "sounds" ? "Sound" : "Mod";
                        string gbJson186 = Get("https://gamebanana.com/apiv11/" + model + "/" + m.Groups[2].Value + "/ProfilePage");
                        var p = GameBananaClient.ParseProfilePageJson(gbJson186, m.Groups[2].Value);
                        d.AvatarUrl = AvatarThumbFallbackV186.GameBananaSubmitterAvatar(gbJson186);   // v1.8.6 last-layer fallback
                        if (p == null) d.Note = "GameBanana returned no details. The built-in summary is shown instead.";
                        else
                        {
                            d.Title = p.Name; d.Author = p.Author; d.Version = p.Version;
                            if (p.DateUpdated > 0) d.Updated = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(p.DateUpdated).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                            d.Description = Trim(StripHtml(p.Description), 6000);
                            d.PreviewUrl = p.ThumbnailUrl ?? "";
                            d.ImageUrls = PopularGalleryV1763.Merge(d.PreviewUrl, p.PreviewImageUrls);   // v1.7.63
                            if (d.PreviewUrl.Length > 0) d.PreviewBytes = DownloadImage(d.PreviewUrl);
                            d.Ok = true; cacheable = true;
                        }
                    }
                }
                else
                {
                    d.Site = "GitHub";
                    var m = Regex.Match(url ?? "", @"github\.com/([A-Za-z0-9_.\-]+)/([A-Za-z0-9_.\-]+)", RegexOptions.IgnoreCase);
                    if (!m.Success) { d.Note = "No GitHub or GameBanana source page is known for this item."; }
                    else
                    {
                        string repo = m.Groups[1].Value + "/" + m.Groups[2].Value.Replace(".git", "");
                        d.AvatarUrl = AvatarThumbFallbackV186.GitHubOwnerAvatarUrl(url);   // v1.8.6 last-layer fallback (no API call)
                        string metaErr = "";
                        try
                        {
                            var meta = Parse(Get("https://api.github.com/repos/" + repo));
                            if (meta != null)
                            {
                                d.Title = S(meta, "full_name"); d.Description = S(meta, "description"); d.Stars = S(meta, "stargazers_count"); d.Homepage = S(meta, "homepage");
                                object lic; if (meta.TryGetValue("license", out lic)) d.License = S(lic as Dictionary<string, object>, "spdx_id");
                                if (d.License == "NOASSERTION") d.License = "See repository";
                                d.Ok = true;
                            }
                        }
                        catch (Exception ex) { metaErr = ex.Message; }
                        try
                        {
                            var rel = Parse(Get("https://api.github.com/repos/" + repo + "/releases/latest"));
                            if (rel != null)
                            {
                                d.LatestTag = S(rel, "tag_name");
                                d.LatestDate = Date(S(rel, "published_at"));
                                d.ReleaseNotes = Trim(S(rel, "body").Replace("\r\n", "\n"), 6000);
                                d.Ok = true;
                            }
                        }
                        catch { if (d.Ok && d.LatestTag.Length == 0) d.Note = "No published latest release was found for this repository."; }
                        try   // v1.7.63: README images for the gallery
                        {
                            string readme = Get("https://raw.githubusercontent.com/" + repo + "/HEAD/README.md");
                            if (!string.IsNullOrWhiteSpace(readme))
                            {
                                d.ImageUrls = PopularGalleryV1763.ParseReadmeImages(readme, repo);
                                if (!d.Ok) { d.ReleaseNotes = Trim(readme.Replace("\r\n", "\n"), 4000); d.Note = "GitHub API details were unavailable, so the repository README is shown instead."; d.Ok = true; }
                            }
                        }
                        catch { }
                        if (d.Ok) cacheable = true;
                        else
                        {
                            bool limited = metaErr.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0 || metaErr.Contains("403") || metaErr.Contains("429");
                            d.Note = (limited ? "GitHub is rate-limiting requests right now." : "Could not load live details from GitHub (offline or unavailable).") + " The built-in summary is shown instead; use Open Source Page to view the repository.";
                            if (!limited)
                            {
                                try
                                {
                                    string readme = Get("https://raw.githubusercontent.com/" + repo + "/HEAD/README.md");
                                    if (!string.IsNullOrWhiteSpace(readme)) { d.ReleaseNotes = Trim(readme.Replace("\r\n", "\n"), 4000); d.Note = "GitHub API details were unavailable, so the repository README is shown instead."; d.Ok = true; }
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch { d.Note = "Could not load live details. The built-in summary is shown instead."; }
            if (cacheable) lock (Gate) Cache[url] = d;
            return d;
        }

        static byte[] DownloadImage(string url)
        {
            try
            {
                if (!BrowserLinks.IsWebUrl(url)) return null;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = 10000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
            }
            catch { return null; }
        }
    }

    public class EssentialsDetailsDialogV171 : Window
    {
        static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        static readonly Brush Muted = B(0x9A, 0xA6, 0xBC);
        readonly StarterEssential item;
        readonly string url;
        TextBlock liveStatus, metaText, descText, notesHeader, notesText;
        Image preview;
        bool closed;
        public string LiveStatusForTest { get { return liveStatus.Text; } }

        public EssentialsDetailsDialogV171(Window owner, StarterEssential item)
        {
            this.item = item;
            url = EssentialsSourceV171.UrlFor(item);
            string site = EssentialsSourceV171.SiteName(url);
            Title = "Details — " + item.Name;
            Width = 680; Height = 620; MinWidth = 520; MinHeight = 380;
            Background = B(0x10, 0x15, 0x22); Foreground = Brushes.White; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            try { UiThemeV1423.ApplyToWindow(this); } catch { }
            var wa = SystemParameters.WorkArea; if (Height > wa.Height) Height = wa.Height;
            ShowInTaskbar = false;   // v1.7.69: owned dialog must not own the taskbar slot (closing it minimized the app)
            Closed += (s, e) => { closed = true; try { if (Owner != null && Owner.IsVisible) { if (Owner.WindowState == WindowState.Minimized) Owner.WindowState = WindowState.Normal; Owner.Activate(); } } catch { } };

            var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };

            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = item.Name, FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Tag = "EssentialsDetailsNameV171" });
            var cat = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
            cat.Children.Add(new Border
            {
                Background = item.Core ? B(0x1E, 0x3A, 0x2C) : B(0x33, 0x2E, 0x1E), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1),
                Child = new TextBlock { Text = item.Core ? "Recommended" : "Optional", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = item.Core ? B(0x3D, 0xD6, 0x8C) : B(0xFF, 0xB8, 0x4D) }
            });
            cat.Children.Add(new TextBlock { Text = (item.Smash ? "Smasher Essentials Kit" : "Starter Essentials Kit") + "  •  " + (item.Category ?? ""), Foreground = Muted, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(cat);
            head.Children.Add(new TextBlock { Text = EssentialsSourceV171.SummaryFor(item), Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Tag = "EssentialsDetailsSummaryV171" });
            var srcRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var open = new Button { Content = "Open Source Page", Padding = new Thickness(12, 4, 12, 4), Cursor = System.Windows.Input.Cursors.Hand, IsEnabled = url.Length > 0, ToolTip = url.Length > 0 ? "Open on " + site + ": " + url : "No source page known", Tag = "EssentialsDetailsOpenSourceV171" };
            open.Click += (s, e) => BrowserLinks.Open(url);
            srcRow.Children.Add(open);
            if (url.Length > 0) srcRow.Children.Add(EssentialsSourceV171.MakeBrowserIcon(url, item.Id));
            srcRow.Children.Add(new TextBlock { Text = url, Foreground = Muted, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(srcRow);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var close = new Button { Content = "Close", Padding = new Thickness(16, 4, 16, 4), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom); root.Children.Add(close);

            var body = new StackPanel();
            liveStatus = new TextBlock { Text = url.Length > 0 ? "Loading details from " + site + "…" : "No source page is known for this item.", Foreground = B(0x4C, 0x8D, 0xFF), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6), Tag = "EssentialsDetailsLiveStatusV171" };
            body.Children.Add(liveStatus);
            preview = new Image { MaxHeight = 220, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
            body.Children.Add(preview);
            metaText = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            body.Children.Add(metaText);
            descText = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            body.Children.Add(descText);
            notesHeader = new TextBlock { Foreground = Muted, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
            body.Children.Add(notesHeader);
            notesText = new TextBlock { Foreground = B(0xD6, 0xDB, 0xE6), TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas, Segoe UI") };
            body.Children.Add(notesText);
            root.Children.Add(new Border { Background = B(0x17, 0x1C, 0x2A), CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            Content = root;

            if (url.Length == 0) return;
            var cached = EssentialsDetailsFetcherV171.Cached(url);
            if (cached != null) { Apply(cached); return; }
            var th = new Thread(() =>
            {
                EssentialsLiveDetailsV171 d;
                try { d = EssentialsDetailsFetcherV171.Fetch(url); } catch { d = new EssentialsLiveDetailsV171 { Note = "Could not load live details." }; }
                try { Dispatcher.BeginInvoke(new Action(() => { if (!closed) Apply(d); })); } catch { }
            });
            th.IsBackground = true; th.Start();
        }

        void Apply(EssentialsLiveDetailsV171 d)
        {
            bool gb = d.Site == "GameBanana";
            liveStatus.Text = d.Ok ? "Live details from " + d.Site : (d.Note.Length > 0 ? d.Note : "Live details unavailable.");
            liveStatus.Foreground = d.Ok ? B(0x3D, 0xD6, 0x8C) : B(0xFF, 0xB8, 0x4D);
            var meta = new StringBuilder();
            if (d.Title.Length > 0) meta.AppendLine((gb ? "GameBanana page: " : "Repository: ") + d.Title);
            if (d.Author.Length > 0) meta.AppendLine("Author: " + d.Author);
            if (d.Stars.Length > 0) meta.AppendLine("Stars: " + d.Stars);
            if (d.License.Length > 0) meta.AppendLine("License: " + d.License);
            if (d.Homepage.Length > 0 && BrowserLinks.IsWebUrl(d.Homepage)) meta.AppendLine("Homepage: " + d.Homepage);
            if (d.LatestTag.Length > 0) meta.AppendLine("Latest release: " + d.LatestTag + (d.LatestDate.Length > 0 ? "  (" + d.LatestDate + ")" : ""));
            if (d.Version.Length > 0) meta.AppendLine("Version: " + d.Version);
            if (d.Updated.Length > 0) meta.AppendLine("Updated: " + d.Updated);
            metaText.Text = meta.ToString().TrimEnd();
            descText.Text = d.Description;
            if (d.Ok && d.Note.Length > 0) descText.Text = (descText.Text.Length > 0 ? descText.Text + "\n\n" : "") + d.Note;
            if (d.ReleaseNotes.Trim().Length > 0)
            {
                notesHeader.Text = gb ? "Description" : (d.LatestTag.Length > 0 ? "Release notes (" + d.LatestTag + ")" : "README");
                notesHeader.Visibility = Visibility.Visible;
                notesText.Text = d.ReleaseNotes;
            }
            if (d.PreviewBytes != null && d.PreviewBytes.Length > 0)
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = new MemoryStream(d.PreviewBytes); bmp.EndInit(); bmp.Freeze();
                    preview.Source = bmp; preview.Visibility = Visibility.Visible;
                }
                catch { }
            }
        }
    }
}
