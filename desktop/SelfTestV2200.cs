// v2.2.0 lean self-tests: link filters, default-checked rule, link profiles, Unlink mode, ranking, lightbox bounds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2200
    {
        static ComponentRow Mod(string name, string id)
        {
            return new ComponentRow { Component = name, ModFolder = name, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + name, GameBananaId = id ?? "" };
        }

        static void Map(params string[] pairs)
        {
            var d = new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i + 2 < pairs.Length; i += 3) d[pairs[i]] = new GbModMapping { Folder = pairs[i], ModId = pairs[i + 1], Name = pairs[i + 2], Url = "https://gamebanana.com/mods/" + pairs[i + 1] };
            GameBananaClient.SaveMappings(d);
            SourceLinkSnapshotV189.Invalidate();
        }

        static string Rec(int id, string name)
        {
            return "{\"_idRow\":" + id + ",\"_sModelName\":\"Mod\",\"_sName\":\"" + name + "\",\"_aSubmitter\":{\"_sName\":\"Someone\"}}";
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2200_test_" + Guid.NewGuid().ToString("N"));
            string prevBase = Program.BaseDir, prevPrefs = UiPrefsV166.OverridePathForTest;
            bool prevThumbs = GbThumbnails.DisableLoading;
            MainWindow w = null;
            var wins = new List<Window>();
            try
            {
                Directory.CreateDirectory(tmp);
                Program.BaseDir = tmp;
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");
                SourceLinks.CustomPathOverride = Path.Combine(tmp, "custom_sources.json");
                SourceRankerV2200.RootOverride = tmp;
                GbThumbnails.DisableLoading = true;
                Map("Crimson Harbor", "11", "Crimson Harbor", "Velvet Comet", "12", "Totally Different Thing");
                LinkProfilesV2200.EnsureBaseline();

                var strong = Mod("Strong 2200", ""); var weak = Mod("Weak 2200", "");
                var good = Mod("Crimson Harbor", "11"); var bad = Mod("Velvet Comet", "12");
                var sw = new ComponentRow { Component = "Loose Homebrew 2200", ActionLabel = "Link Source…", SourceLinked = false };
                w = new MainWindow(true);
                w.SetPageRowsForTestV1425(false, new List<ComponentRow> { sw });
                bool swOpts = w.StatusFilterItemsForTest.Contains("Linked sources") && w.StatusFilterItemsForTest.Contains("Unlinked sources");
                w.SetSearchForTest("", RowSearch.Unlinked);
                bool swOk = w.PassingRowsForTestV2200() == 1;
                w.ClearSearchForTest();
                w.SetPageRowsForTestV1425(true, new List<ComponentRow> { strong, weak, good, bad });
                bool smOpts = w.StatusFilterItemsForTest.Contains("Linked sources") && w.StatusFilterItemsForTest.Contains("Unlinked sources");
                w.SetSearchForTest("", RowSearch.Linked);
                int linkedN = w.PassingRowsForTestV2200();
                w.SetSearchForTest("Strong", RowSearch.Linked);
                int noneN = w.PassingRowsForTestV2200();
                w.ClearSearchForTest();
                check("172. Linked / Unlinked sources filters on both pages", swOpts && swOk && smOpts && linkedN == 2 && noneN == 0,
                    "sw=" + swOpts + "/" + swOk + " sm=" + smOpts + " linked=" + linkedN + " none=" + noneN);

                BulkLinkEngineV2125.Threshold = 85;
                BulkLinkEngineV2125.ScanHookForTestV2200 = (r, mode, pg) => new List<BulkCandV2200> {
                    BulkLinkEngineV2125.FromGb(r, new GbSearchCandidate { ModId = "20", Name = r.Component }, r == weak ? 70 : 95, mode, ""),
                    BulkLinkEngineV2125.FromGb(r, new GbSearchCandidate { ModId = "2" + (pg + 1), Name = "Other" }, 60, mode, "") };
                var picker = w.OpenBulkScopePickerV2200(false); wins.Add(picker);
                var dlg = w.OpenBulkScopeV2200(BulkScopePickerV2200.SmashScope, false); wins.Add(dlg);
                dlg.StartScan(BulkLinkEngineV2125.Quick);
                var s = dlg.ItemsForTest.First(i => i.Row == strong); var k = dlg.ItemsForTest.First(i => i.Row == weak);
                bool first = s.Checked && !k.Checked && dlg.ShownForTest.Count == 1;
                dlg.SetThresholdForTest(60);
                bool shownK = k.Checked;
                k.Checked = false;
                dlg.SetThresholdForTest(65);
                bool kept = !k.Checked;
                dlg.SetThresholdForTest(90);
                bool hidden = !k.Checked && !dlg.ShownForTest.Contains(k);
                dlg.SetThresholdForTest(60);
                bool back = k.Checked;
                dlg.FetchPage(k, BulkLinkEngineV2125.Deep);
                bool more = k.Candidates.Count == 3 && k.Expanded;
                check("173. Shown mods are checked by default and come back checked after being hidden", picker.Buttons.Count == 3 && first && shownK && kept && hidden && back && more,
                    first + " " + shownK + " " + kept + " " + hidden + " " + back + " " + more);

                dlg.SetUnlinkMode(true);
                var g = dlg.ItemsForTest.First(i => i.Row == good); var b = dlg.ItemsForTest.First(i => i.Row == bad);
                bool title = dlg.Title == "Unlink Sources – Smash Mods" && dlg.ShownForTest.Count == 2 && g.Checked && b.Checked;
                dlg.SetThresholdForTest(50);
                bool below = g.Confidence > 50 && b.Confidence <= 50 && dlg.ShownForTest.Count == 1 && b.Checked && !g.Checked;
                dlg.DoApply();
                var after = GameBananaClient.LoadMappings();
                bool unlinked = !after.ContainsKey("Velvet Comet") && after.ContainsKey("Crimson Harbor") && LinkProfilesV2200.List().Count == 2;
                dlg.SetUnlinkMode(false);
                bool ret = dlg.Title == "Link Sources — Smash Mods";
                check("174. Unlink mode changes the title, shows links at or below the threshold and unlinks them", title && below && unlinked && ret,
                    title + " " + below + " " + unlinked + " " + ret + " g=" + g.Confidence + " b=" + b.Confidence);

                for (int i = 0; i < 12; i++) LinkProfilesV2200.Take("t" + i);
                var list = LinkProfilesV2200.List();
                bool ring = list.Count == 11 && list[10].Baseline && list[0].Label == "t11" && list[9].Label == "t2";
                bool restored = LinkProfilesV2200.Restore(list[10]) && GameBananaClient.LoadMappings().Count == 2;
                var again = LinkProfilesV2200.List();
                bool reversible = again.Count == 11 && LinkProfilesV2200.Restore(again[0]) && GameBananaClient.LoadMappings().Count == 1;
                check("175. Link profiles keep 10 snapshots plus the original, and restoring is reversible", ring && restored && reversible, ring + " " + restored + " " + reversible);

                var urls = new List<string>();
                SourceRankerV2200.ClearCache();
                SourceRankerV2200.HttpHookForTest = u =>
                {
                    urls.Add(u);
                    if (u.Contains("ProfilePage")) return "";
                    return u.Contains("Util/Search/Results") ? "{\"_aRecords\":[" + Rec(900, "Neon Lagoon") + "," + Rec(100, "Neon Lagoon") + "]}" : "{\"_aRecords\":[]}";
                };
                var h = SourceRankerV2200.Inspect(Mod("Neon Lagoon", ""), false, "");
                var ranked = SourceRankerV2200.Scan(h, false, 1, CancellationToken.None);
                bool same = urls.Count > 0 && urls[0] == PopularSearchV1427.GbSearchUrl(SourceRankerV2200.Queries(h, false)[0], 1) && !urls.Any(u => u.Contains("ProfilePage"));
                bool top = ranked.Count == 2 && ranked[0].Gb.ModId == "900" && ranked[0].HintText.Contains("Browse search #1");
                check("176. Ranking uses the Browse Mods search and prefers its top result", same && top, "same=" + same + " top=" + top + " n=" + ranked.Count);

                var lb = new ImageLightboxDialog(null, "x", "", null); wins.Add(lb);
                lb.Width = 1280; lb.Height = 720;
                lb.ApplyEnclosureSizing(BitmapSource.Create(1280, 720, 96, 96, PixelFormats.Gray8, null, new byte[1280 * 720], 1280));
                check("177. Expanded image viewer stays within 85% of its owner", lb.FrameForTest.Width <= 1280 * 0.85 && lb.FrameForTest.Height <= 720 * 0.85,
                    lb.FrameForTest.Width + "x" + lb.FrameForTest.Height);
            }
            catch (Exception ex) { check("172. v2.2.0 Link Sources", false, ex.ToString()); }
            finally
            {
                foreach (var x in wins) try { x.Close(); } catch { }
                if (w != null) try { w.Close(); } catch { }
                BulkLinkEngineV2125.ScanHookForTestV2200 = null;
                SourceRankerV2200.HttpHookForTest = null; SourceRankerV2200.RootOverride = null; SourceRankerV2200.ClearCache();
                GbThumbnails.DisableLoading = prevThumbs;
                SourceLinks.CustomPathOverride = null;
                UiPrefsV166.OverridePathForTest = prevPrefs;
                Program.BaseDir = prevBase;
                SourceLinkSnapshotV189.Invalidate();
            }
        }
    }
}
