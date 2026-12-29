// v2.1.25 lean self-test: shared bulk Link Sources dialog (all mods / one category), threshold, skip linked, undo.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2125
    {
        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2125_test_" + Guid.NewGuid().ToString("N"));
            string prevBase = Program.BaseDir, prevPrefs = UiPrefsV166.OverridePathForTest;
            var prevLookup = BulkLinkEngineV2125.LookupHookForTest;
            var prevGbLink = CategoryBulkLinkV1420.GbLinkHookForTest;
            MainWindow w = null;
            try
            {
                string app = Path.Combine(tmp, "app");
                Directory.CreateDirectory(app);
                Program.BaseDir = app;
                UiPrefsV166.OverridePathForTest = Path.Combine(app, "ui_prefs_2125.json");
                SourceLinks.CustomPathOverride = Path.Combine(app, "custom_sources.json");
                string mapPath = GameBananaClient.MappingPath;
                File.WriteAllText(mapPath, "{\"mods\":[{\"folder\":\"Already Linked 2125\",\"mod_id\":\"1\",\"url\":\"https://gamebanana.com/mods/1\"}]}");
                string before = File.ReadAllText(mapPath);

                Func<string, string, bool, ComponentRow> mk = (name, section, isLinked) => new ComponentRow
                {
                    Component = name, ModFolder = name, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + name,
                    GameBananaId = isLinked ? "1" : ""
                };
                var strong = mk("Strong Match 2125", "Stages", false);
                var weak = mk("Weak Match 2125", "Stages", false);
                var none = mk("No Match 2125", "Music", false);
                var linked = mk("Already Linked 2125", "Stages", true);
                none.Category = "Smash Plugin";
                var all = new List<ComponentRow> { strong, weak, none, linked };

                BulkLinkEngineV2125.LookupHookForTest = r =>
                {
                    var it = new BulkLinkItemV2125 { Row = r, IsGameBanana = true, MatchType = r == weak ? "Deep Scan" : "Quick Match" };
                    if (r == none) { it.Note = "No GameBanana match"; return it; }
                    it.Confidence = r == weak ? 70 : 93;
                    it.Title = r.Component + " page"; it.Author = "Author";
                    it.Url = "https://gamebanana.com/mods/2";
                    it.Gb = new GbSearchCandidate { ModId = "2", Name = it.Title, ProfileUrl = it.Url };
                    it.Save = new BulkLinkCandidateV1420 { Row = r, IsGameBanana = true, Gb = it.Gb, CandidateName = it.Title, LinkTarget = "2", Url = it.Url, Confidence = it.Confidence };
                    return it;
                };
                CategoryBulkLinkV1420.GbLinkHookForTest = (folder, c) =>
                {
                    var map = GameBananaClient.LoadMappings();
                    map[folder] = new GbModMapping { Folder = folder, ModId = c != null ? c.ModId : "2", Url = "https://gamebanana.com/mods/2" };
                    var sb = new System.Text.StringBuilder("{\"mods\":[");
                    int i = 0;
                    foreach (var m in map.Values) { if (i++ > 0) sb.Append(","); sb.Append("{\"folder\":\"" + m.Folder + "\",\"mod_id\":\"" + m.ModId + "\",\"url\":\"" + m.Url + "\"}"); }
                    sb.Append("]}");
                    File.WriteAllText(GameBananaClient.MappingPath, sb.ToString());
                    return new GbModProfile { ModId = c != null ? c.ModId : "2", ProfileUrl = "https://gamebanana.com/mods/2" };
                };

                var scopeAll = BulkLinkEngineV2125.Scope(all, null);
                string sec = strong.Section;
                var scopeCat = BulkLinkEngineV2125.Scope(all, sec);
                bool skipLinked = !scopeAll.Contains(linked) && scopeAll.Count == 3;
                bool catScoped = scopeCat.Count == 2 && scopeCat.Contains(strong) && scopeCat.All(x => x.Section == sec) && scopeCat.Contains(weak);

                BulkLinkEngineV2125.Threshold = 85;
                bool remembered = BulkLinkEngineV2125.Threshold == 85;
                var items = scopeAll.Select(r => BulkLinkEngineV2125.Lookup(r, System.Threading.CancellationToken.None)).ToList();
                BulkLinkEngineV2125.ApplyThreshold(items, 85, true);
                var s = items.First(i => i.Row == strong); var wk = items.First(i => i.Row == weak); var nm = items.First(i => i.Row == none);
                bool thresh = s.Checked && !wk.Checked && !nm.Checked;
                BulkLinkEngineV2125.ApplyThreshold(items, 60, true);
                bool lower = s.Checked && wk.Checked && !nm.Checked;
                BulkLinkEngineV2125.ApplyThreshold(items, 85, true);
                string sum = BulkLinkEngineV2125.Summary(items, 85);
                bool sumOk = sum.StartsWith("1 matched · 1 below threshold · 1 no match", StringComparison.Ordinal);

                w = new MainWindow(true);
                w.SetPageRowsForTestV1425(true, all);
                var dlgAll = new BulkLinkSourcesDialogV2125(w, null, scopeAll);
                var dlgCat = new BulkLinkSourcesDialogV2125(w, sec, scopeCat);
                bool shared = dlgAll.GetType() == dlgCat.GetType() && dlgAll.Title == "Link Sources for All Mods" && dlgCat.Title == "Link Sources — " + sec;

                // Apply only the checked (at/above threshold) match, then undo restores the previous link file.
                BulkLinkEngineV2125.SnapshotForUndo();
                int saved = w.ApplyBulkLinksV1420(items.Where(i => i.Checked).Select(i => i.Save).ToList());
                var afterMap = GameBananaClient.LoadMappings();
                bool applied = saved == 1 && afterMap.ContainsKey("Strong Match 2125") && !afterMap.ContainsKey("Weak Match 2125");
                bool undo = BulkLinkEngineV2125.UndoLast() && File.ReadAllText(mapPath) == before && !BulkLinkEngineV2125.CanUndo;

                check("171. Shared bulk Link Sources dialog (All mods / one category): threshold checks only confident matches, already-linked mods skipped, Apply links checked rows, Undo restores",
                    skipLinked && catScoped && remembered && thresh && lower && sumOk && shared && applied && undo,
                    "skipLinked=" + skipLinked + " catScoped=" + catScoped + " remembered=" + remembered + " thresh=" + thresh + " lower=" + lower + " summary=" + sum + " shared=" + shared + " applied=" + applied + " saved=" + saved + " undo=" + undo);
            }
            catch (Exception ex) { check("171. v2.1.25 bulk Link Sources", false, ex.ToString()); }
            finally
            {
                if (w != null) try { w.Close(); } catch { }
                BulkLinkEngineV2125.LookupHookForTest = prevLookup;
                CategoryBulkLinkV1420.GbLinkHookForTest = prevGbLink;
                SourceLinks.CustomPathOverride = null;
                UiPrefsV166.OverridePathForTest = prevPrefs;
                Program.BaseDir = prevBase;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}

