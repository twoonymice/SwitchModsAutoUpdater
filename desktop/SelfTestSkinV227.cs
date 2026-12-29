using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SwitchAutoUpdater
{
    // v2.2.7: offline test for fighter skin Deep Scan file-content matching (Galacta Knight, Dark Meta Knight).
    public static class SelfTestSkinV227
    {
        static List<KeyValuePair<string, long>> ParseList(string s)
        {
            var res = new List<KeyValuePair<string, long>>();
            foreach (var line in s.Split('\n'))
            {
                int t = line.IndexOf('\t');
                if (t <= 0 || line.StartsWith("##FILE")) continue;
                res.Add(new KeyValuePair<string, long>(line.Substring(t + 1).Trim(), long.Parse(line.Substring(0, t))));
            }
            return res;
        }

        static List<List<KeyValuePair<string, long>>> ParseArcs(string s)
        {
            var res = new List<List<KeyValuePair<string, long>>>();
            List<KeyValuePair<string, long>> cur = null;
            foreach (var line in s.Split('\n'))
            {
                if (line.StartsWith("##FILE")) { cur = new List<KeyValuePair<string, long>>(); res.Add(cur); continue; }
                int t = line.IndexOf('\t');
                if (cur == null || t <= 0) continue;
                cur.Add(new KeyValuePair<string, long>(line.Substring(t + 1).Trim(), long.Parse(line.Substring(0, t))));
            }
            return res;
        }

        static void WriteMod(string dir, string list)
        {
            foreach (var kv in ParseList(list))
            {
                string p = Path.Combine(dir, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                using (var fs = File.Create(p)) fs.SetLength(kv.Value);   // sparse file with the real size
            }
        }

        static string Rec(string id, string name)
        {
            return "{\"_idRow\":" + id + ",\"_sModelName\":\"Mod\",\"_sName\":\"" + name + "\",\"_aRootCategory\":{\"_sName\":\"Skins\"},\"_aSubCategory\":{\"_sName\":\"Meta Knight\",\"_sProfileUrl\":\"https://gamebanana.com/mods/cats/7543\"},\"_aSubmitter\":{\"_sName\":\"someone\"}}";
        }

        static string Records(params string[] recs) { return "{\"_aRecords\":[" + string.Join(",", recs) + "]}"; }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_skin227_" + Guid.NewGuid().ToString("N"));
            var prevHttp = SourceRankerV2200.HttpHookForTest;
            var prevLists = SkinFileMatchV226.ListsHookForTest;
            var prevArc = ArchiveMatchV226.ListHookForTest;
            string prevRoot = SourceRankerV2200.RootOverride;
            string prevBase = Program.BaseDir;
            try
            {
                string root = Path.Combine(tmp, "sd");
                string gk = Path.Combine(root, "ultimate", "mods", "galactaknightc06");
                string dmk = Path.Combine(root, "ultimate", "mods", "DarkMetaKnight(c01)");
                WriteMod(gk, SkinFixturesV227.GkLocal);
                WriteMod(dmk, SkinFixturesV227.DmkLocal);
                Program.BaseDir = tmp;
                SourceRankerV2200.RootOverride = root;

                var lists = new Dictionary<string, List<List<KeyValuePair<string, long>>>>
                {
                    { "333956", ParseArcs(SkinFixturesV227.Gb333956) }, { "434162", ParseArcs(SkinFixturesV227.Gb434162) },
                    { "310011", ParseArcs(SkinFixturesV227.Gb310011) }, { "174496", ParseArcs(SkinFixturesV227.Gb174496) },
                    { "360169", ParseArcs(SkinFixturesV227.Gb360169) }, { "580876", ParseArcs(SkinFixturesV227.Gb580876) },
                    { "364221", new List<List<KeyValuePair<string, long>>> { new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>("fighter/metaknight/model/body/c00/model.numdlb", 900) } } }
                };
                SkinFileMatchV226.ListsHookForTest = id => { List<List<KeyValuePair<string, long>>> v; return lists.TryGetValue(id, out v) ? v : new List<List<KeyValuePair<string, long>>>(); };
                ArchiveMatchV226.ListHookForTest = id => null;

                // Search results imitate 2.2.6: the glued folder name finds other Meta Knight skins, not the real source.
                var others = new[] { Rec("364221", "Meta Knight (Omega Recolors)"), Rec("174496", "Morpho Knight"), Rec("360169", "Morpho Knight") };
                var category = Records(Rec("364221", "Meta Knight (Omega Recolors)"), Rec("174496", "Morpho Knight"), Rec("360169", "Morpho Knight"),
                    Rec("580876", "Emerald Air Meta Knight"), Rec("434162", "Galacta Knight (Smash Ultimate Style)"), Rec("333956", "Galacta Knight"), Rec("310011", "Dark Meta Knight (Kirby Star Allies)"));
                SourceRankerV2200.HttpHookForTest = url =>
                {
                    if (url.Contains("/Mod/Categories")) return "[{\"_idRow\":7543,\"_sName\":\"Meta Knight\"}]";
                    if (url.Contains("/Mod/Index") && url.Contains("Generic_Category]=7543") && !url.Contains("Generic_Name")) return url.Contains("_nPage=1") ? category : Records();
                    if (url.Contains("/ProfilePage")) return "";
                    if (url.Contains("/Mod/Index")) return Records();
                    return Records(others);
                };

                var gkRow = new ComponentRow { Component = "galactaknightc06", ModFolder = "galactaknightc06", IsCosmeticMod = true, SwitchPath = "ultimate/mods/galactaknightc06" };
                var hGk = SourceRankerV2200.Inspect(gkRow, true);
                var gkAll = SourceRankerV2200.Scan(hGk, true, 1, CancellationToken.None);
                var gkTop = gkAll.FirstOrDefault();
                var gk434 = gkAll.FirstOrDefault(c => c.Gb.ModId == "434162");
                bool gkOk = hGk.Kind == "skin" && gkTop != null && gkTop.Gb.ModId == "333956" && gkTop.Confidence == 100 && gkTop.HintText.Contains("43/43 files match archive");
                bool gk434Ok = gk434 == null || (gk434.Confidence < 100 && gkAll.IndexOf(gk434) > 0);

                var dmkRow = new ComponentRow { Component = "DarkMetaKnight(c01)", ModFolder = "DarkMetaKnight(c01)", IsCosmeticMod = true, SwitchPath = "ultimate/mods/DarkMetaKnight(c01)" };
                var hDmk = SourceRankerV2200.Inspect(dmkRow, true);
                var dmkAll = SourceRankerV2200.Scan(hDmk, true, 1, CancellationToken.None);
                var dmkTop = dmkAll.FirstOrDefault();
                bool dmkOk = dmkTop != null && dmkTop.Gb.ModId == "310011" && dmkTop.Confidence >= 97 && dmkTop.HintText.Contains("36/36 files match archive");

                // Quick Scan never uses file contents, so it stays at or below the 90% name cap.
                var hQuick = SourceRankerV2200.Inspect(gkRow, false);
                var qAll = SourceRankerV2200.Scan(hQuick, false, 1, CancellationToken.None);
                bool quickOk = qAll.All(c => c.Confidence <= 90);

                check("196. Skin Deep Scan: renamed Galacta Knight (galactaknightc06) matches GameBanana 333956 at 100% (43/43 files) and not 434162, Dark Meta Knight matches 310011 (36/36 files, slot-agnostic), Quick Scan stays at or below 90%",
                    gkOk && gk434Ok && dmkOk && quickOk,
                    "gk=" + (gkTop == null ? "-" : gkTop.Gb.ModId + " " + gkTop.Confidence + " [" + gkTop.HintText + "]") +
                    " 434162=" + (gk434 == null ? "not in pool" : gk434.Confidence + " rank " + (gkAll.IndexOf(gk434) + 1)) +
                    " dmk=" + (dmkTop == null ? "-" : dmkTop.Gb.ModId + " " + dmkTop.Confidence + " [" + dmkTop.HintText + "]") +
                    " quickMax=" + (qAll.Count == 0 ? 0 : qAll.Max(c => c.Confidence)) + " kind=" + hGk.Kind + "/" + hGk.Fighter);
            }
            catch (Exception ex) { check("196. skin Deep Scan", false, ex.ToString()); }
            finally
            {
                SourceRankerV2200.HttpHookForTest = prevHttp;
                SkinFileMatchV226.ListsHookForTest = prevLists;
                ArchiveMatchV226.ListHookForTest = prevArc;
                SourceRankerV2200.RootOverride = prevRoot;
                Program.BaseDir = prevBase;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
