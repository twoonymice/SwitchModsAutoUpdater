// v2.2.24: lean offline tests for archived/older upload CRC matching, modpack >=80% CRC scoring,
// and CSS/UI visual texture matching (with lookalike anti-false-positive cap).
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2224
    {
        public static void Run(Action<string, bool, string> check)
        {
            // Test 262: archived/older upload CRC match -> 100% with "matches older upload ...",
            // and modpack >= 80% CRC file-share -> >= 90% with "files match pack".
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sma_v2224_t1_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                try
                {
                    // Case A: 1-file UI mod matching an archived older upload by CRC32
                    string modDir = Path.Combine(tmp, "OldCssMod");
                    string sub = Path.Combine(modDir, "ui", "layout", "menu", "chara_select", "chara_select");
                    Directory.CreateDirectory(sub);
                    byte[] payload = new byte[4096];
                    for (int i = 0; i < payload.Length; i++) payload[i] = (byte)((i * 37 + 11) & 0xFF);
                    string fpath = Path.Combine(sub, "layout.arc");
                    File.WriteAllBytes(fpath, payload);
                    uint crc = DeepFileMatchV2211.Crc32Bytes(payload, 0, payload.Length);

                    var h = new ScanHintsV2200 { Folder = "OldCssMod", Dir = modDir, Kind = "ui", TreeV226 = new LocalModTreeV221(modDir) };
                    var cand = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "990001", Name = "Old CSS Mod" }, Confidence = 65, Order = 65 };
                    var prevHook = DeepFileMatchV2211.UploadsHookForTest;
                    try
                    {
                        DeepFileMatchV2211.UploadsHookForTest = id => new List<DeepFileMatchV2211.UploadIndex>
                        {
                            new DeepFileMatchV2211.UploadIndex
                            {
                                UploadId = "1", FileName = "new:v2?.zip", FileSize = 5000, IsArchived = false,
                                Entries = new List<DeepFileMatchV2211.ArcEntry> { new DeepFileMatchV2211.ArcEntry { Path = "ui/layout/menu/chara_select/chara_select/layout.arc", Size = 5000, Crc32 = 0x11111111u, HasCrc = true } }
                            },
                            new DeepFileMatchV2211.UploadIndex
                            {
                                UploadId = "2", FileName = "old_v1.zip", FileSize = payload.Length, IsArchived = true,
                                Entries = new List<DeepFileMatchV2211.ArcEntry> { new DeepFileMatchV2211.ArcEntry { Path = "ui/layout/menu/chara_select/chara_select/layout.arc", Size = payload.Length, Crc32 = crc, HasCrc = true } }
                            }
                        };
                        var resA = DeepFileMatchV2211.RunForNonSkin(h, new List<RankedCandidateV2200> { cand }, "6550", CancellationToken.None, null);
                        bool okArch = resA.Count == 1 && resA[0].Confidence == 100 && resA[0].HintText.Contains("matches older upload old_v1.zip");

                        // Case B: 5-file modpack where 4/5 (80%) CRC-match a pack archive (1 extra local file)
                        string packDir = Path.Combine(tmp, "MiniPack");
                        Directory.CreateDirectory(Path.Combine(packDir, "stage", "battlefield"));
                        var packEntries = new List<DeepFileMatchV2211.ArcEntry>();
                        for (int i = 0; i < 5; i++)
                        {
                            byte[] b = new byte[2048];
                            for (int j = 0; j < b.Length; j++) b[j] = (byte)((i * 53 + j * 13) & 0xFF);
                            string rel = "stage/battlefield/file_" + i + ".nutexb";
                            File.WriteAllBytes(Path.Combine(packDir, rel.Replace('/', Path.DirectorySeparatorChar)), b);
                            if (i < 4)
                                packEntries.Add(new DeepFileMatchV2211.ArcEntry { Path = rel, Size = b.Length, Crc32 = DeepFileMatchV2211.Crc32Bytes(b, 0, b.Length), HasCrc = true });
                        }
                        var hp = new ScanHintsV2200 { Folder = "MiniPack", Dir = packDir, Kind = "stage", TreeV226 = new LocalModTreeV221(packDir) };
                        var cp = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "990002", Name = "Mini Pack" }, Confidence = 60, Order = 60 };
                        DeepFileMatchV2211.UploadsHookForTest = id => new List<DeepFileMatchV2211.UploadIndex>
                        {
                            new DeepFileMatchV2211.UploadIndex { UploadId = "3", FileName = "minipack.zip", FileSize = 10000, Entries = packEntries }
                        };
                        var resB = DeepFileMatchV2211.RunForNonSkin(hp, new List<RankedCandidateV2200> { cp }, "6550", CancellationToken.None, null);
                        bool okPack = resB.Count == 1 && resB[0].Confidence >= 90 && resB[0].Confidence <= 96 && resB[0].HintText.Contains("4/5 files match pack");

                        check("262. v2.2.24: archived older upload CRC hits 100% with filename hint; >=80% modpack CRC hits 90-96% with pack hint",
                            okArch && okPack,
                            "arch=" + resA[0].Confidence + " (" + resA[0].HintText + ") pack=" + resB[0].Confidence + " (" + resB[0].HintText + ")");
                    }
                    finally { DeepFileMatchV2211.UploadsHookForTest = prevHook; }
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            }
            catch (Exception ex) { check("262. v2.2.24: archived upload & modpack CRC", false, ex.ToString()); }

            // Test 263: CSS texture visual match lifts confidence to 85-90% and bypasses 70% cap;
            // visually different CSS lookalike stays <= 70%.
            try
            {
                var local = new LayoutContentMatchV2211.LayoutSig();
                local.Textures.Add(new LayoutContentMatchV2211.TextureSig { Name = "com_mode_bg00_melee_06^s", Width = 1920, Height = 632, DHash = 0x955AADB1B256EE79UL, HasDHash = true });
                var good = new LayoutContentMatchV2211.LayoutSig();
                good.Textures.Add(new LayoutContentMatchV2211.TextureSig { Name = "com_mode_bg00_melee_06^s", Width = 1920, Height = 632, DHash = 0x955AADB1B256EE7BUL, HasDHash = true }); // dist = 1 bit
                var diff = new LayoutContentMatchV2211.LayoutSig();
                diff.Textures.Add(new LayoutContentMatchV2211.TextureSig { Name = "com_mode_bg00_melee_06^s", Width = 1920, Height = 632, DHash = 0xB4B854AA8132D44AUL, HasDHash = true }); // dist = 31 bits
                for (int si = 0; si < 5; si++) { local.SarcEntryCrc["anim/v" + si + ".bflan"] = (uint)(100 + si); diff.SarcEntryCrc["anim/v" + si + ".bflan"] = (uint)(100 + si); }
                for (int ti = 0; ti < 4; ti++) { var vt = new LayoutContentMatchV2211.TextureSig { Name = "com_charaselect_bg_0" + ti + "^u", Width = 512, Height = 512, DHash = 0xA8D9B49AD89A1628UL + (ulong)ti, HasDHash = true }; local.Textures.Add(vt); diff.Textures.Add(vt); }

                var cmpGood = LayoutContentMatchV2211.Compare(local, good, new List<LayoutContentMatchV2211.LayoutSig> { diff });
                var cmpDiff = LayoutContentMatchV2211.Compare(local, diff, new List<LayoutContentMatchV2211.LayoutSig> { good });

                var hCss = new ScanHintsV2200 { Folder = "Ocean-CSS-Bar", Kind = "ui" };
                var cGood = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "1", Name = "Ocean CSS" }, Confidence = cmpGood.Score, Order = cmpGood.Score };
                cGood.Hints.Add(cmpGood.Hint);
                var cDiff = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "2", Name = "Wrong CSS" }, Confidence = 80, Order = 80 };
                cDiff.Hints.Add(cmpDiff.Hint);

                var capped = SourceRankerV2200.CapUnverifiedCssUiV2222(hCss, new List<RankedCandidateV2200> { cGood, cDiff });
                bool okGood = cmpGood.VisualVerifiedV2224 && cmpGood.Score >= 85 && cmpGood.Score <= 90 && cmpGood.Hint.Contains("textures match visually") && cGood.Confidence >= 85;
                var bulkDiff = new BulkCandV2200 { MatchType = BulkLinkEngineV2125.Deep, Confidence = 35, Hints = cmpDiff.Hint };
                bool okDiff = !cmpDiff.VisualVerifiedV2224 && cmpDiff.VisualMismatchV2224 && cDiff.Confidence <= 70
                    && BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { bulkDiff });
                check("263. v2.2.24: CSS visual texture match lifts to 85-90% and bypasses 70% cap; active visual mismatch demotes to No reliable match",
                    okGood && okDiff,
                    "good=" + cmpGood.Score + "/postCap=" + cGood.Confidence + " (" + cmpGood.Hint + ") diff=" + cmpDiff.Score + "/mismatch=" + cmpDiff.VisualMismatchV2224);
            }
            catch (Exception ex) { check("263. v2.2.24: CSS visual texture match", false, ex.ToString()); }
        }
    }
}
