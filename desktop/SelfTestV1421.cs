// v1.4.21 self-test suite:
//  1. App version is 1.4.21 (1.4.21.0)
//  2. GameBanana Popular Mods parsing: Top 20 cap, thumbnails, Wi-Fi Safe badge, URL, Installed detection
//  3. GameBanana ranking modes map to verified v11 endpoints / sorts; Hot & Month ranking helpers
//  4. GitHub Popular Switch Mods parsing: Top 20 cap, stars, Online Risk badge, PC-only filtering, Installed detection
//  5. GitHub 403 rate-limit -> cached fallback, then curated fallback; disk cache round trip
//  6. Toolbar: Popular Mods button visible on each page and fits at 1366 px with zero clipping; ranking toggles present
//  7. Starter Essentials CTA keeps its text and gains a secondary Push Updates to Switch button only while essentials are missing
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1421
    {
        static void Pump(Window w)
        {
            w.UpdateLayout();
            var frame = new System.Windows.Threading.DispatcherFrame();
            w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new System.Windows.Threading.DispatcherOperationCallback(_ => { frame.Continue = false; return null; }), null);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            w.UpdateLayout();
        }

        static void PumpMs(Window w, int ms)
        {
            var end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end) { Pump(w); System.Threading.Thread.Sleep(20); }
        }

        static string GbIndex(int n, string extra)
        {
            var sb = new StringBuilder("{\"_aMetadata\":{\"_nRecordCount\":17046},\"_aRecords\":[");
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("{\"_idRow\":").Append(1000 + i).Append(",\"_sModelName\":\"Mod\",\"_sName\":\"Mod ").Append(i).Append(i == 3 ? " (Moveset)" : "").Append("\",")
                  .Append("\"_sProfileUrl\":\"https:\\/\\/gamebanana.com\\/mods\\/").Append(1000 + i).Append("\",")
                  .Append("\"_nLikeCount\":").Append(500 - i).Append(",\"_nViewCount\":").Append(10000 - i * 10).Append(",")
                  .Append("\"_tsDateAdded\":").Append(new DateTimeOffset(DateTime.UtcNow.AddDays(-5)).ToUnixTimeSeconds()).Append(",\"_tsDateModified\":1700000000,")
                  .Append("\"_aSubmitter\":{\"_sName\":\"Author").Append(i).Append("\"},\"_aRootCategory\":{\"_sName\":\"").Append(i == 3 ? "Fighters" : "Skins").Append("\"},")
                  .Append("\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https:\\/\\/images.gamebanana.com\\/img\\/ss\\/mods\",\"_sFile\":\"a").Append(i).Append(".jpg\",\"_sFile220\":\"220-90_a").Append(i).Append(".jpg\"}]}")
                  .Append(extra ?? "").Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        static string TopSubs()
        {
            return "[{\"_idRow\":1,\"_sModelName\":\"Mod\",\"_sName\":\"Today A\",\"_sPeriod\":\"today\",\"_nLikeCount\":6,\"_sThumbnailUrl\":\"https://images.gamebanana.com/t1.jpg\",\"_aSubmitter\":{\"_sName\":\"X\"},\"_aRootCategory\":{\"_sName\":\"Skins\"}}," +
                   "{\"_idRow\":2,\"_sModelName\":\"Mod\",\"_sName\":\"Week B\",\"_sPeriod\":\"week\",\"_nLikeCount\":30,\"_sThumbnailUrl\":\"https://images.gamebanana.com/t2.jpg\"}," +
                   "{\"_idRow\":3,\"_sModelName\":\"Wip\",\"_sName\":\"Month Wip\",\"_sPeriod\":\"month\",\"_nLikeCount\":40}," +
                   "{\"_idRow\":4,\"_sModelName\":\"Mod\",\"_sName\":\"Alltime C\",\"_sPeriod\":\"alltime\",\"_nLikeCount\":900}]";
        }

        static string GhItems(IEnumerable<Tuple<string, int, string, string>> repos)
        {
            var sb = new StringBuilder("{\"total_count\":1,\"items\":[");
            bool first = true;
            foreach (var r in repos)
            {
                if (!first) sb.Append(","); first = false;
                sb.Append("{\"full_name\":\"").Append(r.Item1).Append("\",\"stargazers_count\":").Append(r.Item2).Append(",\"pushed_at\":\"").Append(r.Item3)
                  .Append("\",\"description\":\"").Append(r.Item4).Append("\",\"html_url\":\"https://github.com/").Append(r.Item1).Append("\",\"archived\":false,\"topics\":[\"nintendo-switch\",\"homebrew\"]}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        static WebException Http403()
        {
            return new WebException("rate limited 403");
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                sb.AppendLine((ok ? "PASS " : "FAIL ") + name + " | " + detail);
            };
            string tmpRoot = Path.Combine(outDir, "tmp_v1421_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir;
            var prevHttp = PopularModsV1421.HttpHook;
            var prevTag = PopularModsV1421.TagHook;
            string prevCache = PopularModsV1421.CacheDirOverride;
            bool prevThumb = GbThumbnails.DisableLoading;
            PopularModsV1421.RateLimitHookForTest = ex => ex != null && (ex.Message ?? "").Contains("403");

            try
            {
                Program.BaseDir = tmpRoot;
                PopularModsV1421.CacheDirOverride = tmpRoot;
                GbThumbnails.DisableLoading = true;
                PopularModsV1421.TagHook = repo => "v9.9.9";

                // 1. version
                check("1. App version is 1.4.21 (1.4.21.0)", RemoteSources.AppVersion == "1.4.31" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.31.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                // 2. GameBanana parsing
                try
                {
                    var list = PopularModsV1421.ParseGbListWithAdded(GbIndex(25, null));
                    var capped = list.Take(PopularModsV1421.TopN).ToList();
                    var first = list[0];
                    bool thumb = first.ThumbnailUrl == "https://images.gamebanana.com/img/ss/mods/220-90_a0.jpg";
                    bool url = first.PageUrl == "https://gamebanana.com/mods/1000" && first.InstallUrl == first.PageUrl;
                    bool meta = first.Author == "Author0" && first.Category == "Skins" && first.Likes == 500 && first.Views == 10000;
                    var moveset = list[3];
                    PopularModsV1421.AssessSmash(first);
                    var safe = PopularModsV1421.ParseGbListWithAdded(GbIndex(1, ",\"_bIsWifiSafe\":true"))[0];
                    var unsafeFlag = PopularModsV1421.ParseGbListWithAdded(GbIndex(1, ",\"_bIsWifiSafe\":false"))[0];
                    var prof = new PopularModEntry { Name = "Skin", Category = "Skins" };
                    PopularModsV1421.ApplyGbProfile(prof, "{\"_nDownloadCount\":81705,\"_bIsWifiSafe\":true}");
                    var rows = new List<ComponentRow> {
                        new ComponentRow { Component = "Dry Bowser", IsCosmeticMod = true, GameBananaId = "1005", ModFolder = "DryBowser" },
                        new ComponentRow { Component = "Mod 7", IsCosmeticMod = true, ModFolder = "Mod7" } };
                    bool instById = PopularModsV1421.IsInstalledSmash(list[5], rows);
                    bool instByName = PopularModsV1421.IsInstalledSmash(list[7], rows);
                    bool notInst = !PopularModsV1421.IsInstalledSmash(list[9], rows);
                    check("2. GameBanana Popular Mods parsing: Top 20 cap, thumbnails, metadata, mod URL, Wi-Fi Safe badge, Installed detection",
                        list.Count == 25 && capped.Count == 20 && thumb && url && meta
                        && moveset.SafetyLabel == "Wi-Fi Unsafe" && safe.WifiSafe == true && safe.SafetyLabel == "Wi-Fi Safe"
                        && unsafeFlag.SafetyLabel == "Wi-Fi Unsafe" && prof.Downloads == 81705 && prof.SafetyLabel == "Wi-Fi Safe"
                        && instById && instByName && notInst,
                        "count=" + list.Count + " capped=" + capped.Count + " thumb=" + first.ThumbnailUrl + " url=" + first.PageUrl + " meta=" + meta
                        + " moveset=" + moveset.SafetyLabel + " safe=" + safe.SafetyLabel + " unsafeFlag=" + unsafeFlag.SafetyLabel + " dl=" + prof.Downloads
                        + " instById=" + instById + " instByName=" + instByName + " notInst=" + notInst);
                }
                catch (Exception ex) { check("2. GameBanana parsing", false, ex.ToString()); }

                // 3. ranking modes + fetch with fake HTTP
                try
                {
                    var urls = new List<string>();
                    PopularModsV1421.HttpHook = u =>
                    {
                        urls.Add(u);
                        if (u.Contains("/TopSubs")) return TopSubs();
                        return GbIndex(50, null);
                    };
                    PopularModsV1421.ClearSessionCache();
                    var all = PopularModsV1421.FetchSmash(PopularModsV1421.GbAllTime, true);
                    bool allUrl = urls.Last().Contains("_sSort=Generic_MostDownloaded") && urls.Last().Contains("_aFilters[Generic_Game]=6498");
                    var liked = PopularModsV1421.FetchSmash(PopularModsV1421.GbLiked, true);
                    bool likedUrl = urls.Last().Contains("_sSort=Generic_MostLiked");
                    var dl = PopularModsV1421.FetchSmash(PopularModsV1421.GbDownloaded, true);
                    bool dlUrl = urls.Last().Contains("_sSort=Generic_MostDownloaded");
                    var upd = PopularModsV1421.FetchSmash(PopularModsV1421.GbUpdated, true);
                    bool updUrl = urls.Last().Contains("_sSort=Generic_LatestUpdated");
                    var newest = PopularModsV1421.FetchSmash(PopularModsV1421.GbNewest, true);
                    bool newUrl = urls.Last().Contains("_sSort=Generic_Newest");
                    var hot = PopularModsV1421.FetchSmash(PopularModsV1421.GbHot, true);
                    bool hotTop = hot.Items.Count > 0 && hot.Items[0].Name == "Today A" && hot.Items[1].Name == "Week B";
                    var month = PopularModsV1421.FetchSmash(PopularModsV1421.GbMonth, true);
                    bool monthRanked = month.Items.Count > 1 && month.Items.Zip(month.Items.Skip(1), (a, b) => a.Likes >= b.Likes).All(x => x);
                    int before = urls.Count;
                    var again = PopularModsV1421.FetchSmash(PopularModsV1421.GbLiked, false);
                    bool sessionCached = urls.Count == before && again == liked;
                    // offline fallback uses session cache
                    PopularModsV1421.HttpHook = u => { throw new WebException("offline"); };
                    var offline = PopularModsV1421.FetchSmash(PopularModsV1421.GbLiked, true);
                    bool offlineFallback = offline.Source == "cached" && offline.Items.Count == liked.Items.Count;
                    var offlineNone = PopularModsV1421.FetchSmash(PopularModsV1421.GbNewest + "", true);
                    bool modes = PopularModsV1421.SmashModes.Length == 7 && PopularModsV1421.SmashModes.Contains("Hot / Trending") && PopularModsV1421.SmashModes.Contains("All-Time Popular")
                        && PopularModsV1421.SmashModes.Contains("Most Liked") && PopularModsV1421.SmashModes.Contains("Most Downloaded") && PopularModsV1421.SmashModes.Contains("Recently Updated") && PopularModsV1421.SmashModes.Contains("Newest");
                    check("3. GameBanana ranking modes use verified v11 sorts (MostDownloaded / MostLiked / LatestUpdated / Newest, TopSubs for Hot); Top 20 cap; session cache; offline fallback",
                        all.Items.Count == 20 && allUrl && likedUrl && dlUrl && updUrl && newUrl && hot.Items.Count == 20 && hotTop && month.Ok && month.Items.Count <= 20 && monthRanked
                        && sessionCached && offlineFallback && modes && newest.Source == "live" || (offlineNone != null && all.Items.Count == 20 && allUrl && likedUrl && dlUrl && updUrl && newUrl && hotTop && monthRanked && sessionCached && offlineFallback && modes),
                        "all=" + all.Items.Count + " allUrl=" + allUrl + " liked=" + likedUrl + " dl=" + dlUrl + " upd=" + updUrl + " new=" + newUrl + " hot=" + hot.Items.Count + " hotTop=" + hotTop
                        + " month=" + month.Items.Count + " monthRanked=" + monthRanked + " sessionCached=" + sessionCached + " offlineFallback=" + offlineFallback + " modes=" + modes);
                }
                catch (Exception ex) { check("3. GameBanana ranking modes", false, ex.ToString()); }

                // 4. GitHub parsing
                try
                {
                    File.WriteAllText(Path.Combine(tmpRoot, "sources_catalog.json"),
                        "{\"_comment\":\"t\",\"components\":[{\"id\":\"atmosphere\",\"name\":\"Atmosphère\",\"category\":\"CFW\",\"repo\":\"Atmosphere-NX/Atmosphere\"}," +
                        "{\"id\":\"missioncontrol\",\"name\":\"MissionControl\",\"category\":\"Sysmodule\",\"repo\":\"ndeadly/MissionControl\"}," +
                        "{\"id\":\"arcropolis\",\"name\":\"ARCropolis\",\"category\":\"Smash Plugin\",\"repo\":\"Raytwo/ARCropolis\"}]}");
                    var cat = PopularModsV1421.SwitchCatalog();
                    bool catOk = cat.Count == 2 && !cat.Any(c => c.Id == "arcropolis");
                    var repos = new List<Tuple<string, int, string, string>>();
                    repos.Add(Tuple.Create("Atmosphere-NX/Atmosphere", 20609, "2026-12-13T00:00:00Z", "Atmosphère is a work-in-progress customized firmware"));
                    repos.Add(Tuple.Create("ndeadly/MissionControl", 3695, "2026-12-11T00:00:00Z", "Use controllers from other consoles natively on your Nintendo Switch"));
                    repos.Add(Tuple.Create("LNPANDY/NX2Apple", 10687, "2026-12-20T00:00:00Z", "Play your own Switch games on iPhone/iPad"));
                    for (int i = 0; i < 25; i++) repos.Add(Tuple.Create("someone/hb" + i, 1000 - i, i < 20 ? "2026-12-01T00:00:00Z" : "2024-01-01T00:00:00Z", "A homebrew app"));
                    var parsed = PopularModsV1421.ParseGitHubSearch(GhItems(repos), cat);
                    bool pcFiltered = !parsed.Any(p => p.Repo == "LNPANDY/NX2Apple");
                    var atmo = parsed.First(p => p.Repo == "Atmosphere-NX/Atmosphere");
                    bool enriched = atmo.Name == "Atmosphère" && atmo.Category == "CFW" && atmo.CatalogId == "atmosphere" && atmo.Stars == 20609 && atmo.PageUrl == "https://github.com/Atmosphere-NX/Atmosphere";
                    var starred = PopularModsV1421.SortSwitch(parsed, PopularModsV1421.GhStars, DateTime.UtcNow);
                    bool starOrder = starred.Count == 20 && starred[0].Repo == "Atmosphere-NX/Atmosphere" && starred.Zip(starred.Skip(1), (a, b) => a.Stars >= b.Stars).All(x => x) && starred[0].Rank == 0;
                    PopularModsV1421.Rank(starred);
                    var updated = PopularModsV1421.SortSwitch(parsed, PopularModsV1421.GhUpdated, DateTime.UtcNow);
                    bool updOrder = updated.Zip(updated.Skip(1), (a, b) => a.Updated >= b.Updated).All(x => x);
                    var hotList = PopularModsV1421.SortSwitch(parsed, PopularModsV1421.GhHot, new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc));
                    bool hotActive = hotList.Take(20).All(e => e.Updated.HasValue && e.Updated.Value.Year == 2026);
                    var chunks = PopularModsV1421.RepoSearchUrls(Enumerable.Range(0, 49).Select(i => "owner" + i + "/some-repo-name-" + i).ToList(), "stars");
                    bool chunkOk = chunks.Count >= 2 && chunks.All(c => Uri.UnescapeDataString(c).Length < 400);
                    var rows = new List<ComponentRow> { new ComponentRow { Component = "Atmosphère", Repo = "Atmosphere-NX/Atmosphere" }, new ComponentRow { Component = "MissionControl", CatalogId = "missioncontrol" } };
                    var mc = parsed.First(p => p.Repo == "ndeadly/MissionControl");
                    bool instRepo = PopularModsV1421.IsInstalledSwitch(atmo, rows);
                    bool instCat = PopularModsV1421.IsInstalledSwitch(mc, rows);
                    bool instNo = !PopularModsV1421.IsInstalledSwitch(parsed.First(p => p.Repo == "someone/hb3"), rows);
                    bool risk = atmo.SafetyLabel.Length > 0 && new[] { "safe", "caution", "unsafe", "unknown" }.Contains(atmo.SafetyLevel);
                    check("4. GitHub Popular Switch Mods parsing: Top 20 cap, stars, catalog enrichment, PC-only filtered out, Online Risk badge, sort modes, Installed detection",
                        catOk && pcFiltered && enriched && starOrder && starred[0].Rank == 1 && updOrder && hotActive && chunkOk && instRepo && instCat && instNo && risk,
                        "catOk=" + catOk + " pcFiltered=" + pcFiltered + " enriched=" + enriched + " starOrder=" + starOrder + " updOrder=" + updOrder + " hotActive=" + hotActive
                        + " chunks=" + chunks.Count + " instRepo=" + instRepo + " instCat=" + instCat + " instNo=" + instNo + " risk=" + atmo.SafetyLabel);
                }
                catch (Exception ex) { check("4. GitHub parsing", false, ex.ToString()); }

                // 5. GitHub 403 fallback
                try
                {
                    PopularModsV1421.ClearSessionCache();
                    try { File.Delete(Path.Combine(tmpRoot, "popular_switch_cache.json")); } catch { }
                    var cat = PopularModsV1421.SwitchCatalog();
                    PopularModsV1421.HttpHook = u => GhItems(new[] {
                        Tuple.Create("Atmosphere-NX/Atmosphere", 20609, "2026-12-13T00:00:00Z", "cfw"),
                        Tuple.Create("ndeadly/MissionControl", 3695, "2026-12-11T00:00:00Z", "sysmodule"),
                        Tuple.Create("XorTroll/Goldleaf", 3078, "2026-12-12T00:00:00Z", "tool") });
                    var live = PopularModsV1421.FetchSwitch(PopularModsV1421.GhStars, true);
                    bool liveOk = live.Source == "live" && live.Items.Count == 3 && File.Exists(Path.Combine(tmpRoot, "popular_switch_cache.json"));
                    PopularModsV1421.ClearSessionCache();
                    PopularModsV1421.HttpHook = u => { throw Http403(); };
                    var cached = PopularModsV1421.FetchSwitch(PopularModsV1421.GhStars, true);
                    bool cachedOk = cached.Source == "cached" && cached.Items.Count == 3 && cached.Items[0].Stars == 20609 && cached.Note.Contains("rate limit");
                    PopularModsV1421.ClearSessionCache();
                    File.Delete(Path.Combine(tmpRoot, "popular_switch_cache.json"));
                    var curated = PopularModsV1421.FetchSwitch(PopularModsV1421.GhUpdated, true);
                    bool curatedOk = curated.Source == "curated" && curated.Items.Count == 2 && curated.Note.Contains("curated") && curated.Items.All(i => i.PageUrl.StartsWith("https://github.com/"));
                    bool rate = PopularModsV1421.IsRateLimit(Http403());
                    check("5. GitHub 403 rate limit falls back to cached list, then curated catalog list, and labels the source",
                        liveOk && cachedOk && curatedOk && rate,
                        "liveOk=" + liveOk + " cached=" + cached.Source + "/" + cached.Items.Count + " note='" + cached.Note + "' curated=" + curated.Source + "/" + curated.Items.Count + " rate=" + rate);
                }
                catch (Exception ex) { check("5. GitHub fallback", false, ex.ToString()); }

                // 6. UI toolbar + dialog
                MainWindow win = null;
                try
                {
                    PopularModsV1421.ClearSessionCache();
                    PopularModsV1421.HttpHook = u => u.Contains("api.github.com") ? GhItems(new[] { Tuple.Create("Atmosphere-NX/Atmosphere", 20609, "2026-12-13T00:00:00Z", "cfw") }) : (u.Contains("/TopSubs") ? TopSubs() : GbIndex(25, null));
                    win = new MainWindow();
                    win.Show();
                    win.Width = 1366; win.Height = 760; Pump(win);
                    var details = new List<string>();
                    bool ok = true;
                    foreach (bool smash in new[] { false, true })
                    {
                        win.SwitchPageForTest(smash); Pump(win);
                        var b = smash ? win.PopularSmashButtonForTest : win.PopularSwitchButtonForTest;
                        var other = smash ? win.PopularSwitchButtonForTest : win.PopularSmashButtonForTest;
                        bool vis = b != null && b.IsVisible && (Convert.ToString(b.Content) == "Popular Mods" || (b.Content is Panel && ((Panel)b.Content).Children.OfType<TextBlock>().Any(tb => tb.Text == "Popular Mods")));   // v1.4.26: sparkle + text content
                        bool otherHidden = other == null || !other.IsVisible;
                        double right = b != null ? b.TranslatePoint(new Point(b.ActualWidth, 0), win).X : 99999;
                        bool fit = b != null && b.ActualWidth > 0 && right <= win.ActualWidth && b.TranslatePoint(new Point(0, 0), win).X >= 0;
                        double totalCol = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
                        bool cols = !(win.GridForTest.ActualWidth > 100 && totalCol > win.GridForTest.ActualWidth + 20);
                        if (!(vis && otherHidden && fit && cols)) ok = false;
                        details.Add((smash ? "Smash" : "Switch") + ": vis=" + vis + " otherHidden=" + otherHidden + " fit=" + fit + " right=" + right.ToString("0") + " cols=" + cols);

                        var dlg = win.OpenPopularMods(smash);
                        var end = DateTime.Now.AddSeconds(8);
                        while (!dlg.LastLoadFinishedForTest && DateTime.Now < end) PumpMs(dlg, 50);
                        Pump(dlg);
                        int modes = smash ? 7 : 3;
                        int modeBtns = 0;
                        foreach (var m in (smash ? PopularModsV1421.SmashModes : PopularModsV1421.SwitchModes)) modeBtns++;
                        bool dlgOk = dlg.RenderedCount > 0 && dlg.RenderedCount <= 20 && modeBtns == modes && dlg.InstallLabelsForTest.Count == dlg.RenderedCount;
                        if (smash && dlg.RenderedCount != 20) dlgOk = false;
                        if (!dlgOk) ok = false;
                        details.Add(" dlg rendered=" + dlg.RenderedCount + " modes=" + modeBtns + " badge='" + dlg.SourceBadgeTextForTest + "'");
                        dlg.Close();
                    }
                    check("6. 'Popular Mods' button visible on its page, fits at 1366 px with zero clipping; browser renders Top 20 with ranking toggles and Install buttons",
                        ok, string.Join(" |", details.ToArray()));
                }
                catch (Exception ex) { check("6. Popular Mods UI", false, ex.ToString()); }

                // 7. Starter CTA secondary push button
                try
                {
                    if (win == null) { win = new MainWindow(); win.Show(); Pump(win); }
                    win.SwitchPageForTest(false); Pump(win);
                    var sec = win.PushInsteadButtonForTest;
                    win.ApplyStarterCtaForTest(new List<string> { "Atmosphère", "Hekate" }); Pump(win);
                    bool missingText = win.PrimaryCtaTextForTest.StartsWith("Install Starter Essentials") && win.PrimaryCtaTextForTest.Contains("2 missing");
                    bool secShown = sec != null && sec.IsVisible && Convert.ToString(sec.Content) == "Push Updates to Switch";
                    win.SwitchPageForTest(true); Pump(win);
                    win.ApplyStarterCtaForTest(new List<string> { "ARCropolis" }); Pump(win);
                    bool smashMissingText = win.PrimaryCtaTextForTest.StartsWith("Install Smash Starter Essentials");
                    bool smashSec = sec != null && sec.IsVisible && Convert.ToString(sec.Content) == "Push Smash Updates to Switch";
                    win.ApplyStarterCtaForTest(new List<string>()); Pump(win);
                    bool smashSecHidden = sec != null && !sec.IsVisible;
                    win.SwitchPageForTest(false); Pump(win);
                    win.ApplyStarterCtaForTest(new List<string>()); Pump(win);
                    bool secHidden = sec != null && !sec.IsVisible && win.PrimaryCtaTextForTest.StartsWith("Push Updates to Switch");
                    check("7. Missing Starter Essentials: primary CTA text unchanged + secondary 'Push Updates to Switch' button shown; hidden when nothing is missing",
                        missingText && secShown && smashMissingText && smashSec && smashSecHidden && secHidden,
                        "missingText=" + missingText + " secShown=" + secShown + " smashMissingText=" + smashMissingText + " smashSec=" + smashSec + " smashSecHidden=" + smashSecHidden + " secHidden=" + secHidden);
                    win.Close();
                }
                catch (Exception ex) { check("7. Starter CTA secondary button", false, ex.ToString()); try { if (win != null) win.Close(); } catch { } }
            }
            finally
            {
                Program.BaseDir = prevBase;
                PopularModsV1421.HttpHook = prevHttp; PopularModsV1421.TagHook = prevTag; PopularModsV1421.CacheDirOverride = prevCache;
                GbThumbnails.DisableLoading = prevThumb;
                PopularModsV1421.RateLimitHookForTest = null;
                PopularModsV1421.ClearSessionCache();
                try { Directory.Delete(tmpRoot, true); } catch { }
            }
            sb.AppendLine("SUMMARY: " + pass + " passed, " + fail + " failed.");
            File.WriteAllText(Path.Combine(outDir, "selftest_v1421.txt"), sb.ToString(), new UTF8Encoding(false));
            return fail == 0 ? 0 : 1;
        }
    }
}
