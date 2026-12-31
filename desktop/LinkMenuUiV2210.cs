using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SwitchAutoUpdater
{
    // v2.2.10: per-mod Deep Scan progress reported from the scan thread.
    public static class ScanProgressV2210
    {
        [ThreadStatic] public static Action<int, int, string> Current;

        public static void Report(int done, int total, string stage)
        {
            var p = Current;
            if (p == null) return;
            try { p(done, total, stage ?? ""); } catch { }
        }
    }

    // v2.2.10: duplicate-source conflicts in the Link Sources menus.
    public class SourceConflictGroupV2210
    {
        public string Key = "";
        public string Title = "";
        public List<BulkLinkItemV2125> Mods = new List<BulkLinkItemV2125>();
        public List<string> OutsideMods = new List<string>();   // installed mods already linked to this source, not in the selection
    }

    public static class SourceConflictsV2210
    {
        public const string Pick = "pick", Skip = "skip", KeepAll = "keepall";

        public static string KeyOf(BulkLinkItemV2125 it)
        {
            if (it == null || !it.HasMatch) return "";
            if (it.IsGameBanana && it.Gb != null && !string.IsNullOrEmpty(it.Gb.ModId)) return "gb:" + it.Gb.ModId.Trim();
            string t = it.Save != null ? it.Save.LinkTarget ?? "" : "";
            if (t.Length == 0) t = it.Url ?? "";
            t = t.Trim().TrimEnd('/').ToLowerInvariant();
            if (t.EndsWith(".git")) t = t.Substring(0, t.Length - 4);
            if (t.Length == 0) return "";
            if (it.IsGameBanana) return "gb:" + t;
            return "src:" + t;
        }

        // Every listed mod that shares its source with another listed mod -> names of the other mods.
        public static Dictionary<BulkLinkItemV2125, List<string>> PanelConflicts(IEnumerable<BulkLinkItemV2125> items)
        {
            var res = new Dictionary<BulkLinkItemV2125, List<string>>();
            var groups = new Dictionary<string, List<BulkLinkItemV2125>>();
            foreach (var it in items)
            {
                string k = KeyOf(it);
                if (k.Length == 0) continue;
                List<BulkLinkItemV2125> g;
                if (!groups.TryGetValue(k, out g)) { g = new List<BulkLinkItemV2125>(); groups[k] = g; }
                g.Add(it);
            }
            foreach (var g in groups.Values)
            {
                if (g.Count < 2) continue;
                // v2.2.18: parts of the same mod that share a source are grouped, not flagged as a duplicate-source conflict.
                foreach (var it in g)
                {
                    var others = g.Where(o => o != it).ToList();
                    if (others.All(o => RelatedFilesV2218.Related(it, o))) { PartsV2218[it] = others.Select(o => o.ModName).ToList(); continue; }
                    res[it] = others.Select(o => o.ModName).ToList();
                }
            }
            return res;
        }

        public static Dictionary<BulkLinkItemV2125, List<string>> PartsV2218 = new Dictionary<BulkLinkItemV2125, List<string>>();

        public static int GroupCount(IEnumerable<BulkLinkItemV2125> items)
        {
            return items.Select(KeyOf).Where(k => k.Length > 0).GroupBy(k => k).Count(g => g.Count() > 1);
        }

        // Test hook: source key -> installed mod names already linked to it.
        public static Func<string, List<string>> OutsideHookForTest;

        public static List<string> OutsideLinked(string key, HashSet<ComponentRow> selection)
        {
            var res = new List<string>();
            if (string.IsNullOrEmpty(key)) return res;
            if (OutsideHookForTest != null) return OutsideHookForTest(key) ?? res;
            var selFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var selKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in selection ?? new HashSet<ComponentRow>())
            {
                if (r == null) continue;
                try { selFolders.Add(GbLinkHelper.FolderOf(r) ?? ""); } catch { }
                try { selKeys.Add(SourceLinks.RowKey(r) ?? ""); } catch { }
                if (!string.IsNullOrEmpty(r.Component)) selFolders.Add(r.Component);
            }
            try
            {
                if (key.StartsWith("gb:"))
                {
                    string id = key.Substring(3);
                    foreach (var kv in GameBananaClient.LoadMappings())
                    {
                        if (kv.Value == null || (kv.Value.ModId ?? "").Trim() != id) continue;
                        if (selFolders.Contains(kv.Key)) continue;
                        res.Add(kv.Key);
                    }
                }
                else if (key.StartsWith("src:"))
                {
                    string t = key.Substring(4);
                    foreach (var kv in SourceLinks.LoadCustom())
                    {
                        if (kv.Value == null) continue;
                        string repo = (kv.Value.Repo ?? "").Trim().TrimEnd('/').ToLowerInvariant();
                        if (repo.EndsWith(".git")) repo = repo.Substring(0, repo.Length - 4);
                        if (repo != t) continue;
                        if (selKeys.Contains(kv.Key)) continue;
                        res.Add(kv.Key);
                    }
                }
            }
            catch { }
            return res.Distinct().ToList();
        }

        // Conflict groups among the mods that are about to be linked.
        public static List<SourceConflictGroupV2210> ApplyGroups(List<BulkLinkItemV2125> chosen)
        {
            var res = new List<SourceConflictGroupV2210>();
            var sel = new HashSet<ComponentRow>(chosen.Where(i => i.Row != null).Select(i => i.Row));
            foreach (var g in chosen.GroupBy(KeyOf))
            {
                if (g.Key.Length == 0) continue;
                var mods = g.OrderByDescending(i => i.Confidence).ToList();
                var outside = OutsideLinked(g.Key, sel);
                if (mods.Count < 2 && outside.Count == 0) continue;
                if (mods.Count >= 2 && outside.Count == 0 && mods.All(m => mods.All(o => o == m || RelatedFilesV2218.Related(m, o)))) continue;   // v2.2.18 parts of the same mod
                if (mods.Count >= 1 && outside.Count > 0 && outside.All(o => mods.All(m => AddonPartV2218.RelatedNames(m.ModName, o) || (g.Key.StartsWith("gb:") && RelatedFilesV2218.FolderRelation(m, o, g.Key.Substring(3)).Length > 0)))) continue;   // v2.2.18
                res.Add(new SourceConflictGroupV2210 { Key = g.Key, Title = mods[0].Title, Mods = mods, OutsideMods = outside });
            }
            return res;
        }

        // decisions: group index -> Pick / Skip / KeepAll. pickIndex: group index -> chosen mod index (Pick).
        public static List<BulkLinkItemV2125> Resolve(List<BulkLinkItemV2125> chosen, List<SourceConflictGroupV2210> groups, Dictionary<int, string> decisions, Dictionary<int, int> pickIndex)
        {
            var drop = new HashSet<BulkLinkItemV2125>();
            for (int gi = 0; gi < groups.Count; gi++)
            {
                string d; if (!decisions.TryGetValue(gi, out d)) d = Pick;
                var g = groups[gi];
                if (g.Mods.Count < 2) continue;   // outside-only warning: nothing to drop
                if (d == KeepAll) continue;
                if (d == Skip) { foreach (var m in g.Mods) drop.Add(m); continue; }
                int pi; if (!pickIndex.TryGetValue(gi, out pi) || pi < 0 || pi >= g.Mods.Count) pi = 0;
                for (int i = 0; i < g.Mods.Count; i++) if (i != pi) drop.Add(g.Mods[i]);
            }
            return chosen.Where(i => !drop.Contains(i)).ToList();
        }
    }
}
