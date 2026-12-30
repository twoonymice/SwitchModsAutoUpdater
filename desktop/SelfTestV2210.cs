using System;
using System.Collections.Generic;
using System.Linq;

namespace SwitchAutoUpdater
{
    // v2.2.10: lean offline test for the index version fix, sibling-variant scoring, slider range,
    // duplicate-source conflicts, search, scan-type filters and list numbers.
    public static class SelfTestV2210
    {
        public static void Run(Action<string, bool, string> check)
        {
            var prevLookup = BulkLinkEngineV2125.LookupHookForTest;
            var prevOutside = SourceConflictsV2210.OutsideHookForTest;
            BulkLinkSourcesDialogV2125 dlg = null;
            MainWindow w = null;
            try
            {
                bool idx = SkinIndexV228.IndexVersionOkV2210("2.2.7-1") && SkinIndexV228.IndexVersionOkV2210("2.2.8-1") && SkinIndexV228.IndexVersionOkV2210(ScanResultCacheV226.SCORING_VERSION)
                    && !SkinIndexV228.IndexVersionOkV2210("") && !SkinIndexV228.IndexVersionOkV2210("junk");

                var hO = new ScanHintsV2200 { Display = "Dark Transparent Menu (Omega Mode)", Folder = "Dark Transparent Menu Blue Wifi Glow", Kind = "ui" };
                var alpha = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "27762", Name = "Dark Transparent Menu (Alpha Mode)" } };
                var omega = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "27760", Name = "Dark Transparent Menu (Omega Mode)" } };
                SourceRankerV2200.Score(hO, alpha);
                SourceRankerV2200.Score(hO, omega);
                bool variant = alpha.Confidence <= VariantTokensV226.ConflictCap && omega.Confidence > alpha.Confidence && omega.Order > alpha.Order;

                bool slider = BulkLinkEngineV2125.MinThreshold == 0 && BulkLinkEngineV2125.MaxThreshold == 100 && BulkLinkEngineV2125.DefaultThreshold == 85;

                Func<string, string, string, int, string, BulkLinkItemV2125> mk = (name, id, title, conf, type) =>
                {
                    var row = new ComponentRow { Component = name, ModFolder = name, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + name };
                    var gb = new GbSearchCandidate { ModId = id, Name = title, ProfileUrl = "https://gamebanana.com/mods/" + id };
                    var it = new BulkLinkItemV2125 { Row = row, ModName = name, IsGameBanana = true, MatchType = type, Confidence = conf, Title = title, Author = id == "27651" ? "Xeddy" : "Someone", Url = gb.ProfileUrl, Gb = gb };
                    it.Save = new BulkLinkCandidateV1420 { Row = row, IsGameBanana = true, Gb = gb, CandidateName = title, LinkTarget = id, Url = gb.ProfileUrl, Confidence = conf };
                    it.Checked = true;
                    return it;
                };
                var bar = mk("Space-CSS-Bar", "27651", "Ultimate Universe CSS Organized", 50, "Deep Scan");
                var nobar = mk("Space-CSS-NoBar", "27651", "Ultimate Universe CSS Organized", 50, "Deep Scan");
                var other = mk("Cool Menu", "111", "Cool Menu", 90, "Quick Scan");
                var pc = SourceConflictsV2210.PanelConflicts(new[] { bar, nobar, other });
                bool panel = pc.Count == 2 && pc[bar].Contains("Space-CSS-NoBar") && pc[nobar].Contains("Space-CSS-Bar") && SourceConflictsV2210.GroupCount(new[] { bar, nobar, other }) == 1;

                SourceConflictsV2210.OutsideHookForTest = k => k == "gb:111" ? new List<string> { "Old Cool Menu" } : new List<string>();
                var chosen = new List<BulkLinkItemV2125> { bar, nobar, other };
                var groups = SourceConflictsV2210.ApplyGroups(chosen);
                bool grp = groups.Count == 2 && groups.Any(g => g.Mods.Count == 2) && groups.Any(g => g.OutsideMods.Contains("Old Cool Menu"));
                var dec = new Dictionary<int, string>(); var pk = new Dictionary<int, int>();
                for (int i = 0; i < groups.Count; i++) { dec[i] = SourceConflictsV2210.Skip; }
                var skipped = SourceConflictsV2210.Resolve(chosen, groups, dec, pk);
                for (int i = 0; i < groups.Count; i++) dec[i] = SourceConflictsV2210.Pick;
                var picked = SourceConflictsV2210.Resolve(chosen, groups, dec, pk);
                for (int i = 0; i < groups.Count; i++) dec[i] = SourceConflictsV2210.KeepAll;
                var kept = SourceConflictsV2210.Resolve(chosen, groups, dec, pk);
                bool resolve = skipped.Count == 1 && skipped[0] == other && picked.Count == 2 && picked.Contains(other) && kept.Count == 3;

                BulkLinkEngineV2125.LookupHookForTest = r =>
                {
                    var src = new[] { bar, nobar, other }.FirstOrDefault(x => x.ModName == r.Component);
                    return src;
                };
                w = new MainWindow(true);
                var rows = new List<ComponentRow> { bar.Row, nobar.Row, other.Row };
                w.SetPageRowsForTestV1425(true, rows);
                dlg = new BulkLinkSourcesDialogV2125(w, null, rows);
                dlg.StartScan(BulkLinkEngineV2125.Auto);
                dlg.SetShowAllForTestV2210();
                foreach (var it in dlg.ItemsForTest) it.Checked = true;
                int all = dlg.ShownForTest.Count;
                dlg.SetViewFilterForTestV2210("xeddy", "All");
                var s1 = dlg.ShownForTest;
                var labels = dlg.OrderLabelsForTestV2210();
                bool search = s1.Count == 2 && labels.Count == 2 && labels[0] == "#1 of 2" && labels[1] == "#2 of 2";
                dlg.SetViewFilterForTestV2210("", "Show only Quick Scanned");
                var s2 = dlg.ShownForTest;
                bool quick = s2.Count == 1 && s2[0].ModName == "Cool Menu";
                dlg.SetViewFilterForTestV2210("nobar", "Show only Deep Scanned");
                var s3 = dlg.ShownForTest;
                bool combo = s3.Count == 1 && s3[0].ModName == "Space-CSS-NoBar";
                bool checksKept = dlg.ItemsForTest.All(i => i.Checked);
                string foot = dlg.SummaryForTest;
                bool footOk = foot.Contains("Showing 1 of") && foot.Contains("hidden by the filter") && foot.Contains("duplicate-source conflict");
                dlg.SetViewFilterForTestV2210("", "All");
                var l4 = dlg.OrderLabelsForTestV2210();
                bool restored = dlg.ShownForTest.Count == all && l4.Count > 0 && l4[l4.Count - 1] == "#" + l4.Count + " of " + l4.Count;

                check("199. v2.2.10: saved skin index from older scoring versions is reused, Omega vs Alpha sibling variant is kept apart, slider minimum is 0, duplicate sources are flagged and resolved, search and Deep/Quick filters combine without changing checks, list numbers follow the filtered view",
                    idx && variant && slider && panel && grp && resolve && search && quick && combo && checksKept && footOk && restored,
                    "idx=" + idx + " variant=" + variant + " (alpha " + alpha.Confidence + ", omega " + omega.Confidence + ") slider=" + slider + " panel=" + panel + " groups=" + grp + " resolve=" + resolve
                    + " search=" + search + " [" + string.Join(",", labels.ToArray()) + "] quick=" + quick + " combo=" + combo + " checksKept=" + checksKept + " footer=" + foot + " restored=" + restored);
            }
            catch (Exception ex) { check("199. v2.2.10 link menu", false, ex.ToString()); }
            finally
            {
                if (dlg != null) try { dlg.Close(); } catch { }
                if (w != null) try { w.Close(); } catch { }
                BulkLinkEngineV2125.LookupHookForTest = prevLookup;
                SourceConflictsV2210.OutsideHookForTest = prevOutside;
            }
        }
    }
}
