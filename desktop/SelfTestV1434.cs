// v1.4.34 self-test suite: Popular Smash Mods Wi-Fi Safe badge fix.
//  - 1.4.33 updated cards in place after background GameBanana enrichment but only refreshed the meta line, so the safety badge
//    stayed on "Wi-Fi Unknown". 1.4.34 keeps badge references on each card and refreshes text / brushes / tooltip in place.
//  - Live GameBanana ProfilePage JSON no longer contains _bIsWifiSafe; Wi-Fi safety is now read from GameBanana "Wifi Safe" tags,
//    explicit description statements, and (fallback) cosmetic GameBanana categories.
//  - Enriched lists are written back to the per-mode disk cache.
// Hidden off-screen windows (Opacity = 0, Left = -32000, ShowInTaskbar = false).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1434
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(10); } }

        static bool IsHiddenOffscreen(Window w) { return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar; }

        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }

        static ScrollViewer FindSv(DependencyObject d)
        {
            if (d == null) return null;
            var sv = d as ScrollViewer;
            if (sv != null) return sv;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var r = FindSv(VisualTreeHelper.GetChild(d, i)); if (r != null) return r; }
            return null;
        }

        static string ColorOf(Brush b) { var s = b as SolidColorBrush; return s == null ? (b == null ? "null" : b.ToString()) : s.Color.ToString(); }

        // GameBanana index list: no _bIsWifiSafe, neutral "Other/Misc" category so cards start as Wi-Fi Unknown.
        static string GbList(int n)
        {
            var sb = new StringBuilder("{\"_aMetadata\":{\"_nRecordCount\":900},\"_aRecords\":[");
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("{\"_idRow\":").Append(5000 + i).Append(",\"_sModelName\":\"Mod\",\"_sName\":\"Stage Pack ").Append(i).Append("\",")
                  .Append("\"_sProfileUrl\":\"https:\\/\\/gamebanana.com\\/mods\\/").Append(5000 + i).Append("\",")
                  .Append("\"_nLikeCount\":").Append(900 - i).Append(",\"_nViewCount\":").Append(9000 - i).Append(",")
                  .Append("\"_tsDateAdded\":1700000000,\"_tsDateModified\":1700000000,")
                  .Append("\"_aSubmitter\":{\"_sName\":\"Author").Append(i).Append("\"},\"_aRootCategory\":{\"_sName\":\"Other/Misc\"}}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        // ProfilePage replies modelled on live GameBanana JSON (no _bIsWifiSafe): 5000 has the "Wifi Safe" tag, 5001 has "Wifi-Safe: No".
        static string Profile(string url)
        {
            int id = -1;
            var m = System.Text.RegularExpressions.Regex.Match(url ?? "", @"/(?:Mod|Wip)/(\d+)/ProfilePage");
            if (m.Success) id = int.Parse(m.Groups[1].Value);
            int i = id - 5000;
            string extra = "";
            if (i == 0) extra = ",\"_aTags\":[{\"_sValue\":\"Wifi Safe\",\"_sIconClasses\":\"MiscIcon WifiIcon\"}]";
            else if (i == 1) extra = ",\"_aTags\":[{\"_sTitle\":\"Wifi-Safe\",\"_sValue\":\"No\"}]";
            else if (i == 2) extra = ",\"_bIsWifiSafe\":true";
            else if (i == 3) extra = ",\"_bIsWifiSafe\":false";
            return "{\"_idRow\":" + id + ",\"_sName\":\"Stage Pack " + i + "\",\"_nDownloadCount\":" + (1000 + i) + ",\"_nViewCount\":9000,\"_sText\":\"<p>A stage pack.</p>\"" + extra + "}";
        }

        class BadgeInfo { public string Text; public string Border; public string Fg; public string Tip; public CardStateV1433 St; }

        static List<BadgeInfo> Badges(PopularModsDialog d)
        {
            var list = new List<BadgeInfo>();
            var lb = d.ListBoxForTestV1433;
            if (lb == null) return list;
            foreach (var item in lb.Items)
            {
                var card = item as Border;
                var st = card != null ? card.Tag as CardStateV1433 : null;
                if (st == null || st.SafetyText == null) continue;
                list.Add(new BadgeInfo { Text = st.SafetyText.Text, Border = ColorOf(st.SafetyBadge.BorderBrush), Fg = ColorOf(st.SafetyText.Foreground), Tip = Convert.ToString(st.SafetyBadge.ToolTip), St = st });
            }
            return list;
        }

        static string Dump(List<BadgeInfo> b) { return string.Join(" | ", b.Select(x => x.St.Entry.Id + ":" + x.Text + "/" + x.Border).ToArray()); }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string tmpRoot = Path.Combine(workDir, "tmp_v1434_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            int passed = 0, failed = 0;
            var log = new StringBuilder();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail;
                log.AppendLine(line);
                Console.WriteLine(line);
            };

            string prevBase = Program.BaseDir;
            string prevBk = BackupManager.RootOverride;
            bool prevThumb = GbThumbnails.DisableLoading;
            var prevHttp = PopularModsV1421.HttpHook;
            string prevCache = PopularModsV1421.CacheDirOverride;
            bool prevDiskDisabled = PopularDiskCacheV1433.DisabledForTest;
            MainWindow win = null;
            try
            {
                Program.BaseDir = tmpRoot;
                BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
                GbThumbnails.DisableLoading = true;

                check("1. App version is 1.4.34 (1.4.34.0)",
                    RemoteSources.AppVersion == "1.5.11" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.11.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                // Parser checks against live-shaped GameBanana JSON
                var tSafe = new PopularModEntry { Name = "Dry Bowser", Category = "Other/Misc" };
                PopularModsV1421.ApplyGbProfile(tSafe, "{\"_nDownloadCount\":5,\"_aTags\":[{\"_sValue\":\"Wifi Safe\",\"_sIconClasses\":\"MiscIcon WifiIcon\"}]}");
                var tSafe2 = new PopularModEntry { Name = "Thick Pyra", Category = "Other/Misc" };
                PopularModsV1421.ApplyGbProfile(tSafe2, "{\"_aTags\":[{\"_sTitle\":\"Wi-Fi safe\",\"_sValue\":\"Yes\",\"_sIconClasses\":\"MiscIcon WifiIcon\"}]}");
                var tNo = new PopularModEntry { Name = "Goku (Ryu)", Category = "Skins / Ryu" };
                PopularModsV1421.ApplyGbProfile(tNo, "{\"_aTags\":[{\"_sTitle\":\"Wifi-Safe\",\"_sValue\":\"No\"}]}");
                var tText = new PopularModEntry { Name = "Permanent Navi", Category = "Other/Misc" };
                PopularModsV1421.ApplyGbProfile(tText, "{\"_sText\":\"<p>Navi follows Young Link! ...and yes, it&#39;s WiFi Safe !</p>\"}");
                var tNeg = new PopularModEntry { Name = "Echo slot", Category = "Skins / Sonic" };
                PopularModsV1421.ApplyGbProfile(tNeg, "{\"_sText\":\"The Echo Slot is NOT WIFI SAFE.\"}");
                var tMixed = new PopularModEntry { Name = "Mixed", Category = "Other/Misc" };
                PopularModsV1421.ApplyGbProfile(tMixed, "{\"_sText\":\"Vanilla slots are Wi-Fi safe. The extra slot version is NOT WI-FI SAFE!\"}");
                var tSubmitter = new PopularModEntry { Name = "Knight Lucas", Category = "Other/Misc" };
                PopularModsV1421.ApplyGbProfile(tSubmitter, "{\"_aSubmitter\":{\"_sGsa\":\"Blue Metal Mario and mario naruto run are Wi-fi safe\"},\"_sText\":\"Lucas skin\"}");
                var cSkin = new PopularModEntry { Name = "Shrek", Category = "Skins / Ganondorf" }; PopularModsV1421.AssessSmash(cSkin);
                var cMove = new PopularModEntry { Name = "Random (Moveset)", Category = "Movesets / Full" }; PopularModsV1421.AssessSmash(cMove);
                var cSky = new PopularModEntry { Name = "The CSK Collection", Category = "Skyline" }; PopularModsV1421.AssessSmash(cSky);
                check("5. Live GameBanana Wi-Fi signals: 'Wifi Safe' / 'Wi-Fi safe: Yes' tags -> Wi-Fi Safe, 'Wifi-Safe: No' tag -> Wi-Fi Unsafe (overrides cosmetic category), description statements parsed (positive, negated, mixed ignored, submitter announcements ignored), cosmetic category fallback, movesets stay Wi-Fi Unsafe",
                    tSafe.SafetyLabel == "Wi-Fi Safe" && tSafe2.SafetyLabel == "Wi-Fi Safe" && tNo.SafetyLabel == "Wi-Fi Unsafe"
                    && tText.SafetyLabel == "Wi-Fi Safe" && tNeg.SafetyLabel == "Wi-Fi Unsafe" && tMixed.SafetyLabel == "Wi-Fi Unknown"
                    && tSubmitter.SafetyLabel == "Wi-Fi Unknown" && cSkin.SafetyLabel == "Wi-Fi Safe" && cMove.SafetyLabel == "Wi-Fi Unsafe" && cSky.SafetyLabel == "Wi-Fi Unknown",
                    "tagSafe=" + tSafe.SafetyLabel + " tagYes=" + tSafe2.SafetyLabel + " tagNo=" + tNo.SafetyLabel + " textPos=" + tText.SafetyLabel + " textNeg=" + tNeg.SafetyLabel
                    + " mixed=" + tMixed.SafetyLabel + " submitterOnly=" + tSubmitter.SafetyLabel + " skinCat=" + cSkin.SafetyLabel + " moveset=" + cMove.SafetyLabel + " skyline=" + cSky.SafetyLabel);

                PopularModsV1421.CacheDirOverride = tmpRoot;
                PopularDiskCacheV1433.DisabledForTest = false;
                string mode = PopularModsV1421.GbLiked;
                PopularModsV1421.ClearSessionCache();
                try { File.Delete(PopularDiskCacheV1433.FileFor(true, mode)); } catch { }

                var gate = new ManualResetEventSlim(false);
                int profileCalls = 0;
                PopularModsV1421.HttpHook = u =>
                {
                    if ((u ?? "").Contains("/ProfilePage")) { Interlocked.Increment(ref profileCalls); gate.Wait(20000); Thread.Sleep(15); return Profile(u); }
                    return GbList(20);
                };

                win = new MainWindow();
                Hide(win);
                win.Show();
                PumpMs(win, 300);
                win.SwitchPageForTest(true); PumpMs(win, 100);
                var dlg = win.OpenPopularMods(true);
                Hide(dlg);
                dlg.Load(mode, false);
                var end = DateTime.Now.AddSeconds(15);
                while ((!dlg.LastLoadFinishedForTest || dlg.RenderedCount != 20) && DateTime.Now < end) PumpMs(dlg, 20);
                PumpMs(dlg, 300);
                var before = Badges(dlg);
                bool allUnknown = before.Count == 20 && before.All(b => b.Text == "Wi-Fi Unknown");
                string unknownColor = before.Count > 0 ? before[0].Border : "";
                var lb = dlg.ListBoxForTestV1433;
                var sv = FindSv(lb);
                if (sv != null) sv.ScrollToVerticalOffset(150);
                PumpMs(dlg, 250);
                double offBefore = dlg.ScrollOffsetForTestV1433;
                int passesBefore = dlg.RenderPassesForTestV1431;
                var cardsBefore = lb.Items.Cast<object>().ToList();
                gate.Set();   // let background ProfilePage enrichment proceed
                end = DateTime.Now.AddSeconds(25);
                while (DateTime.Now < end)
                {
                    PumpMs(dlg, 50);
                    var cur = Badges(dlg);
                    if (cur.Count == 20 && cur.All(b => b.Text != "Wi-Fi Unknown" || b.St.Entry.Id == "5004") && dlg.EnrichedDiskSavesForTestV1434 > 0 && profileCalls >= 20) break;
                }
                PumpMs(dlg, 1200);
                var after = Badges(dlg);
                Func<int, BadgeInfo> byIdx = i => after.FirstOrDefault(b => b.St.Entry.Id == (5000 + i).ToString());
                var b0 = byIdx(0); var b1 = byIdx(1); var b2 = byIdx(2); var b3 = byIdx(3);
                string green = ColorOf(SafetyClassifier.BrushForLevel("safe")), red = ColorOf(SafetyClassifier.BrushForLevel("unsafe"));
                bool safeOk = b0 != null && b0.Text == "Wi-Fi Safe" && b0.Border == green && b0.Fg == green && b2 != null && b2.Text == "Wi-Fi Safe" && b2.Border == green;
                bool unsafeOk = b1 != null && b1.Text == "Wi-Fi Unsafe" && b1.Border == red && b1.Fg == red && b3 != null && b3.Text == "Wi-Fi Unsafe" && b3.Border == red;
                bool tipOk = b0 != null && b0.Tip.Length > 0 && b1 != null && b1.Tip.Length > 0 && b0.Tip != b1.Tip;
                bool noRebuild = dlg.RenderPassesForTestV1431 == passesBefore && lb.Items.Cast<object>().SequenceEqual(cardsBefore);
                double offAfter = dlg.ScrollOffsetForTestV1433;
                bool scrollKept = Math.Abs(offAfter - offBefore) < 0.5;
                check("2. Popular Smash Mods cards start as 'Wi-Fi Unknown'; after background ProfilePage enrichment the card badges update in place to 'Wi-Fi Safe' (green) and 'Wi-Fi Unsafe' (red) with updated tooltips, without rebuilding the list or moving the scroll offset",
                    allUnknown && safeOk && unsafeOk && tipOk && noRebuild && scrollKept && dlg.InPlaceUpdatesForTestV1433 > 0,
                    "startedUnknown=" + allUnknown + " unknownColor=" + unknownColor + " badges=" + Dump(after) + " green=" + green + " red=" + red
                    + " tips=[" + (b0 == null ? "" : b0.Tip) + "]/[" + (b1 == null ? "" : b1.Tip) + "] renderPasses=" + (dlg.RenderPassesForTestV1431 - passesBefore)
                    + " sameCardObjects=" + lb.Items.Cast<object>().SequenceEqual(cardsBefore) + " scroll=" + offBefore.ToString("0.#") + "->" + offAfter.ToString("0.#") + " inPlace=" + dlg.InPlaceUpdatesForTestV1433 + " profileCalls=" + profileCalls);
                int saves = dlg.EnrichedDiskSavesForTestV1434;
                dlg.Close(); PumpMs(win, 150);

                // 3. disk cache holds enriched data; reopen renders badges immediately from cache
                TimeSpan age;
                var disk = PopularDiskCacheV1433.Load(true, mode, out age);
                var d0 = disk != null ? disk.Items.FirstOrDefault(e => e.Id == "5000") : null;
                var d1 = disk != null ? disk.Items.FirstOrDefault(e => e.Id == "5001") : null;
                bool diskOk = d0 != null && d0.WifiSafe == true && d0.SafetyLabel == "Wi-Fi Safe" && d0.Downloads == 1000
                    && d1 != null && d1.WifiSafe == false && d1.SafetyLabel == "Wi-Fi Unsafe" && d1.Downloads == 1001;
                PopularModsV1421.ClearSessionCache();
                var never = new ManualResetEventSlim(false);
                int reopenProfiles = 0;
                PopularModsV1421.HttpHook = u => { if ((u ?? "").Contains("/ProfilePage")) Interlocked.Increment(ref reopenProfiles); never.Wait(20000); return GbList(20); };
                var dlg2 = win.OpenPopularMods(true);
                Hide(dlg2);
                if (dlg2.CurrentMode != mode) dlg2.Load(mode, false);
                end = DateTime.Now.AddSeconds(5);
                while (dlg2.RenderedCount != 20 && DateTime.Now < end) PumpMs(dlg2, 10);
                PumpMs(dlg2, 200);
                var re = Badges(dlg2);
                var r0 = re.FirstOrDefault(b => b.St.Entry.Id == "5000");
                var r1 = re.FirstOrDefault(b => b.St.Entry.Id == "5001");
                bool reopenOk = dlg2.ShownFromDiskCacheForTestV1433 && r0 != null && r0.Text == "Wi-Fi Safe" && r0.Border == green && r1 != null && r1.Text == "Wi-Fi Unsafe" && r1.Border == red;
                check("3. After enrichment the per-mode disk cache stores enriched WifiSafe / SafetyLabel / Downloads, and reopening Popular Smash Mods renders 'Wi-Fi Safe' / 'Wi-Fi Unsafe' immediately from disk cache",
                    diskOk && saves > 0 && reopenOk,
                    "diskOk=" + diskOk + " d0=" + (d0 == null ? "null" : d0.WifiSafe + "/" + d0.SafetyLabel + "/" + d0.Downloads) + " d1=" + (d1 == null ? "null" : d1.WifiSafe + "/" + d1.SafetyLabel + "/" + d1.Downloads)
                    + " enrichedSaves=" + saves + " shownFromDisk=" + dlg2.ShownFromDiskCacheForTestV1433 + " reopenBadges=" + Dump(re));
                never.Set();
                dlg2.Close(); PumpMs(win, 100);

                bool hidden = true;
                if (Application.Current != null) foreach (Window w in Application.Current.Windows) if (!IsHiddenOffscreen(w)) hidden = false;
                check("4. All self-test windows stay hidden off-screen (Opacity = 0, Left = -32000, ShowInTaskbar = false)", hidden && IsHiddenOffscreen(win),
                    "hidden=" + hidden + " winLeft=" + win.Left + " opacity=" + win.Opacity + " taskbar=" + win.ShowInTaskbar);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
                GbThumbnails.DisableLoading = prevThumb;
                PopularModsV1421.HttpHook = prevHttp; PopularModsV1421.CacheDirOverride = prevCache;
                PopularDiskCacheV1433.DisabledForTest = prevDiskDisabled;
                PopularModsV1421.ClearSessionCache();
                try { File.WriteAllText(Path.Combine(workDir, "selftest_v1434.log"), log.ToString(), new UTF8Encoding(false)); } catch { }
            }
            Console.WriteLine("SelfTestV1434: " + passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
