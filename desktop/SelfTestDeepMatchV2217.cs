using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SwitchAutoUpdater
{
    // v2.2.17: offline tests for Deep Scan false-match prevention (path-only / same-size skin demotion,
    // CRC32 content proof, CRC32 mismatch demotion, Deadpool/Grinch regression, and visual mismatch penalty).
    public static class SelfTestDeepMatchV2217
    {
        static string Rec(string id, string name, string fighter, string catId)
        {
            return "{\"_idRow\":" + id + ",\"_sModelName\":\"Mod\",\"_sName\":\"" + name + "\",\"_aRootCategory\":{\"_sName\":\"Skins\"},\"_aSubCategory\":{\"_sName\":\"" + fighter + "\",\"_sProfileUrl\":\"https://gamebanana.com/mods/cats/" + catId + "\"},\"_aSubmitter\":{\"_sName\":\"author\"}}";
        }

        static string Records(params string[] recs) { return "{\"_aRecords\":[" + string.Join(",", recs) + "]}"; }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_deep2217_" + Guid.NewGuid().ToString("N"));
            var prevHttp = SourceRankerV2200.HttpHookForTest;
            var prevLists = SkinFileMatchV226.ListsHookForTest;
            var prevArc = ArchiveMatchV226.ListHookForTest;
            var prevCrcHook = SkinCrcVerifyV2217.UploadsHookForTest;
            string prevRoot = SourceRankerV2200.RootOverride;
            string prevBase = Program.BaseDir;

            try
            {
                string root = Path.Combine(tmp, "sd");
                Program.BaseDir = tmp;
                SourceRankerV2200.RootOverride = root;
                ArchiveMatchV226.ListHookForTest = id => null;

                string byDir = Path.Combine(root, "ultimate", "mods", "Black Yoshi");
                byte[] colBytes = new byte[4096];
                byte[] eggBytes = new byte[4096];
                byte[] matBytes = new byte[2048];
                for (int i = 0; i < colBytes.Length; i++) colBytes[i] = (byte)((i * 31 + 7) & 0xFF);
                for (int i = 0; i < eggBytes.Length; i++) eggBytes[i] = (byte)((i * 17 + 3) & 0xFF);
                for (int i = 0; i < matBytes.Length; i++) matBytes[i] = (byte)((i * 13 + 5) & 0xFF);

                string f1 = "fighter/yoshi/model/body/c02/body_yoshi_001_col.nutexb";
                string f2 = "fighter/yoshi/model/body/c02/egg_yoshi_001_col.nutexb";
                string f3 = "fighter/yoshi/model/body/c02/model.numatb";
                Action<string, byte[]> writeRel = delegate(string rel, byte[] data)
                {
                    string p = Path.Combine(byDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    File.WriteAllBytes(p, data);
                };
                writeRel(f1, colBytes);
                writeRel(f2, eggBytes);
                writeRel(f3, matBytes);

                uint crc1 = DeepFileMatchV2211.Crc32Bytes(colBytes, 0, colBytes.Length);
                uint crc2 = DeepFileMatchV2211.Crc32Bytes(eggBytes, 0, eggBytes.Length);
                uint crc3 = DeepFileMatchV2211.Crc32Bytes(matBytes, 0, matBytes.Length);

                var samePathsOnly = new List<List<KeyValuePair<string, long>>>
                {
                    new List<KeyValuePair<string, long>>
                    {
                        new KeyValuePair<string, long>(f1, -1),
                        new KeyValuePair<string, long>(f2, -1),
                        new KeyValuePair<string, long>(f3, -1)
                    }
                };
                var samePathAndSize = new List<List<KeyValuePair<string, long>>>
                {
                    new List<KeyValuePair<string, long>>
                    {
                        new KeyValuePair<string, long>(f1, colBytes.Length),
                        new KeyValuePair<string, long>(f2, eggBytes.Length),
                        new KeyValuePair<string, long>(f3, matBytes.Length)
                    }
                };

                // 217: Path-only (Birdo vs Black Yoshi) -> Black Yoshi (#174236) beats Birdo (#434760), Birdo <= 80%
                SkinFileMatchV226.ListsHookForTest = id => (id == "434760" || id == "174236") ? samePathsOnly : new List<List<KeyValuePair<string, long>>>();
                SkinCrcVerifyV2217.UploadsHookForTest = null;
                SourceRankerV2200.HttpHookForTest = url =>
                {
                    if (url.Contains("/Mod/Categories")) return "[{\"_idRow\":7539,\"_sName\":\"Yoshi\"}]";
                    if (url.Contains("/ProfilePage")) return "";
                    return Records(Rec("434760", "Birdo (8 Slots)", "Yoshi", "7539"), Rec("174236", "Black Yoshi", "Yoshi", "7539"));
                };

                var byRow = new ComponentRow { Component = "Black Yoshi", ModFolder = "Black Yoshi", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Black Yoshi" };
                var hBy = SourceRankerV2200.Inspect(byRow, true);
                var byPathRes = SourceRankerV2200.Scan(hBy, true, 1, CancellationToken.None);
                var byTop = byPathRes.FirstOrDefault();
                var birdoCand = byPathRes.FirstOrDefault(c => c.Gb.ModId == "434760");
                bool ok1a = byTop != null && byTop.Gb.ModId == "174236"
                    && byTop.Confidence >= 92 && byTop.Confidence <= 95
                    && birdoCand != null && birdoCand.Confidence <= 80
                    && birdoCand.HintText.Contains("paths only, weak");
                check("217. v2.2.17: path-only same-fighter skin (Birdo) stays weak (<=80%) and cannot beat Black Yoshi",
                    ok1a,
                    "top=" + (byTop == null ? "null" : byTop.Gb.ModId + "@" + byTop.Confidence)
                    + " birdo=" + (birdoCand == null ? "null" : birdoCand.Confidence + " " + birdoCand.HintText));

                // 218: Same-size + CRC32 verification -> Black Yoshi hits 100% (checksums ✓) AND separately a wrong-CRC same-size skin is demoted <= 55% (checksums differ)
                SkinFileMatchV226.ListsHookForTest = id => (id == "434760" || id == "174236") ? samePathAndSize : new List<List<KeyValuePair<string, long>>>();
                SkinCrcVerifyV2217.UploadsHookForTest = id =>
                {
                    var u = new DeepFileMatchV2211.UploadIndex { FileName = "mod.zip" };
                    bool right = id == "174236";
                    u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = f1, Size = colBytes.Length, HasCrc = true, Crc32 = right ? crc1 : (crc1 ^ 0x12345678u) });
                    u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = f2, Size = eggBytes.Length, HasCrc = true, Crc32 = right ? crc2 : (crc2 ^ 0x87654321u) });
                    u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = f3, Size = matBytes.Length, HasCrc = true, Crc32 = right ? crc3 : (crc3 ^ 0xCAFEBABEu) });
                    return new List<DeepFileMatchV2211.UploadIndex> { u };
                };

                var byCrcRes = SourceRankerV2200.Scan(SourceRankerV2200.Inspect(byRow, true), true, 1, CancellationToken.None);
                var byCrcTop = byCrcRes.FirstOrDefault();
                bool okMatch = byCrcTop != null && byCrcTop.Gb.ModId == "174236" && byCrcTop.Confidence == 100 && byCrcTop.HintText.Contains("checksums ✓");

                // Now scan a fresh mod (Deadpool over Snake) where The Grinch (#405831) has identical paths+sizes but wrong CRCs
                string dpDir = Path.Combine(root, "ultimate", "mods", "Deadpool (Snake)");
                string s1 = "fighter/snake/model/body/c01/def_snake_001_col.nutexb";
                string s2 = "fighter/snake/model/body/c01/def_snake_001_nor.nutexb";
                string s3 = "fighter/snake/model/body/c01/model.numdlb";
                foreach (var kv in new[] { new KeyValuePair<string, byte[]>(s1, colBytes), new KeyValuePair<string, byte[]>(s2, eggBytes), new KeyValuePair<string, byte[]>(s3, matBytes) })
                {
                    string p = Path.Combine(dpDir, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    File.WriteAllBytes(p, kv.Value);
                }
                var snakeSizes = new List<List<KeyValuePair<string, long>>>
                {
                    new List<KeyValuePair<string, long>>
                    {
                        new KeyValuePair<string, long>(s1, colBytes.Length),
                        new KeyValuePair<string, long>(s2, eggBytes.Length),
                        new KeyValuePair<string, long>(s3, matBytes.Length)
                    }
                };
                SkinFileMatchV226.ListsHookForTest = id => id == "405831" ? snakeSizes : new List<List<KeyValuePair<string, long>>>();
                SkinCrcVerifyV2217.UploadsHookForTest = id =>
                {
                    var u = new DeepFileMatchV2211.UploadIndex { FileName = "grinch.zip" };
                    u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = s1, Size = colBytes.Length, HasCrc = true, Crc32 = crc1 ^ 0x11111111u });
                    u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = s2, Size = eggBytes.Length, HasCrc = true, Crc32 = crc2 ^ 0x22222222u });
                    u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = s3, Size = matBytes.Length, HasCrc = true, Crc32 = crc3 ^ 0x33333333u });
                    return new List<DeepFileMatchV2211.UploadIndex> { u };
                };
                SourceRankerV2200.HttpHookForTest = url =>
                {
                    if (url.Contains("/Mod/Categories")) return "[{\"_idRow\":7545,\"_sName\":\"Snake\"}]";
                    if (url.Contains("/ProfilePage")) return "";
                    return Records(Rec("405831", "The Grinch", "Snake", "7545"));
                };
                var dpRow = new ComponentRow { Component = "Deadpool (Snake)", ModFolder = "Deadpool (Snake)", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Deadpool (Snake)" };
                var mismatchRes = SourceRankerV2200.Scan(SourceRankerV2200.Inspect(dpRow, true), true, 1, CancellationToken.None);
                var birdoMis = mismatchRes.FirstOrDefault(c => c.Gb.ModId == "405831");
                bool okMismatch = birdoMis != null && birdoMis.Confidence <= 55 && birdoMis.HintText.Contains("checksums differ");
                check("218. v2.2.17: CRC32 match hits 100% (checksums ✓) and CRC32 mismatch demotes same-size false skin (<=55%)",
                    okMatch && okMismatch,
                    "top=" + (byCrcTop == null ? "null" : byCrcTop.Gb.ModId + "@" + byCrcTop.Confidence)
                    + " birdoMis=" + (birdoMis == null ? "null" : birdoMis.Confidence + " " + birdoMis.HintText));

                // 219: Visual mismatch penalty lowers confidence on clear art mismatch, never touches CRC-verified
                int pen1, pen2, pen3;
                int m1 = ImageMatchV2215.ApplyMismatchPenalty(82, 32, 3, false, out pen1);
                int m2 = ImageMatchV2215.ApplyMismatchPenalty(100, 32, 3, true, out pen2);
                int m3 = ImageMatchV2215.ApplyMismatchPenalty(82, 18, 3, false, out pen3);
                bool ok2 = m1 == 68 && pen1 == 14 && m2 == 100 && pen2 == 0 && m3 == 82 && pen3 == 0;
                check("219. v2.2.17: visual mismatch applies moderate penalty (-14) and skips CRC-verified matches",
                    ok2,
                    "m1=" + m1 + " pen1=" + pen1 + " m2=" + m2 + " m3=" + m3);
            }
            catch (Exception ex)
            {
                check("217. v2.2.17: Deep Scan false-match self-test", false, ex.Message);
            }
            finally
            {
                SourceRankerV2200.HttpHookForTest = prevHttp;
                SkinFileMatchV226.ListsHookForTest = prevLists;
                ArchiveMatchV226.ListHookForTest = prevArc;
                SkinCrcVerifyV2217.UploadsHookForTest = prevCrcHook;
                SourceRankerV2200.RootOverride = prevRoot;
                Program.BaseDir = prevBase;
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
