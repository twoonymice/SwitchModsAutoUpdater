// v2.2.22 (Eric): lean self-tests for Deep Scan tuning (mismatch gate, normalization/fuzzy, variant uploads, CSS cap, 120 s budget).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2222
    {
        public static void Run(Action<string, bool, string> check)
        {
            // 1. Mismatch gate: fighter/type/stage/files-differ mismatch without strong proof -> No reliable match found.
            try
            {
                var row = new ComponentRow { Component = "Goth Palutena", ModFolder = "Goth Palutena", IsCosmeticMod = true };
                var cFighter = BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = "474967", Name = "Goth Peach" }, 54, BulkLinkEngineV2125.Deep, "title ✓ · type: skin ✓ · fighter: Peach ✗");
                var cType = BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = "665497", Name = "Palutena Skin" }, 45, BulkLinkEngineV2125.Deep, "title ✓ · type: Skins ✗");
                var cFiles = BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = "325577", Name = "Add Jiggle" }, 25, BulkLinkEngineV2125.Deep, "title ✓ · type: param ✓ · files differ ✗");
                var cVerified = BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = "174132", Name = "Swole Luigi" }, 100, BulkLinkEngineV2125.Deep, "14/14 files match (4/4 checksums ✓) · fighter: Peach ✗");
                bool ok = BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { cFighter })
                    && BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { cType })
                    && BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { cFiles })
                    && !BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { cVerified });
                check("255. v2.2.22: fighter/type/files-differ mismatch gates Deep Scan pick to No reliable match unless CRC-verified", ok, "");
            }
            catch (Exception ex) { check("255. v2.2.22: mismatch gate", false, ex.ToString()); }

            // 2. Abbreviation expansion, CamelCase/digit splitting and edit-distance-1 fuzzy matching.
            try
            {
                string p5 = SourceRankerV2200.ExpandAbbrevV2222("P5Stadium");
                string dk = SourceRankerV2200.ExpandAbbrevV2222("DkBananza SmashStyle");
                bool fz = SourceRankerV2200.EditDist1V2222("mementoes", "mementos")
                    && SourceRankerV2200.EditDist1V2222("vaporwave", "vaporware")
                    && !SourceRankerV2200.EditDist1V2222("stage", "arena");
                bool ok = p5.Equals("persona 5 Stadium", StringComparison.OrdinalIgnoreCase)
                    && dk.IndexOf("donkey kong", StringComparison.OrdinalIgnoreCase) >= 0
                    && dk.IndexOf("Bananza", StringComparison.OrdinalIgnoreCase) >= 0
                    && fz;
                check("256. v2.2.22: CamelCase/abbreviation expansion (P5Stadium, DkBananza) and edit-distance-1 fuzzy matching", ok, "p5=" + p5 + " dk=" + dk + " fz=" + fz);
            }
            catch (Exception ex) { check("256. v2.2.22: normalization and fuzzy", false, ex.ToString()); }

            // 3. VariantTokensV226: (Ver. 2), (over Mario Galaxy), (Dragon Ball) and upload filenames.
            try
            {
                var mTok = VariantTokensV226.Of("Tournament of Power V2", new[] { "Northern Cave" });
                var cTok = VariantTokensV226.Of("Tournament of Power Arena (Ver. 2) (Dragon Ball)", new[] { "Northern Cave" });
                int cmp1 = VariantTokensV226.Compare(mTok, cTok);
                var kkMod = VariantTokensV226.Of("King Kai's Planet V2 (over Mario Galaxy)", new[] { "Mario Galaxy" });
                var prof = new GbModProfile { Files = new List<GbFileInfo> { new GbFileInfo { FileName = "king_kai_s_planet_v2_over_mario_galaxy_.rar" } } };
                var upTok = VariantTokensV226.OfUploads(prof, new[] { "Mario Galaxy" });
                bool ok = cmp1 == 0 && kkMod.Contains("v2") && !kkMod.Contains("mario") && upTok.Contains("v2");
                check("257. v2.2.22: VariantTokens normalizes (Ver. 2), ignores (over target)/(series) and reads upload filenames", ok, "cmp1=" + cmp1);
            }
            catch (Exception ex) { check("257. v2.2.22: VariantTokens", false, ex.ToString()); }

            // 4. CSS single-layout cap at 70% when unverified; CRC-verified stays 100%.
            try
            {
                var h = new ScanHintsV2200 { Kind = "ui", Folder = "Ocean-CSS-Bar" };
                var unv = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "27818", Name = "Ocean CSS" }, Confidence = 78, Order = 78, Hints = new List<string> { "title ✓", "type: ui ✓" } };
                var ver = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "27637", Name = "Vaporware CSS" }, Confidence = 100, Order = 100.5, Hints = new List<string> { "2/2 files match (CRC32 verified) ✓" } };
                var res = SourceRankerV2200.CapUnverifiedCssUiV2222(h, new List<RankedCandidateV2200> { unv, ver });
                bool ok = unv.Confidence == 70 && ver.Confidence == 100;
                check("258. v2.2.22: unverified CSS/SSS layout matches cap at 70% while CRC-verified stays 100%", ok, "unv=" + unv.Confidence + " ver=" + ver.Confidence);
            }
            catch (Exception ex) { check("258. v2.2.22: CSS layout cap", false, ex.ToString()); }

            // 5. 120 s per-mod Deep Scan budget and 4 min (240 s) retry wall cap.
            try
            {
                bool ok = DeepFileMatchV2211.MaxScanSeconds == 120 && RateLimitRetryV2221.MaxWallSecondsPerRetry == 240;
                check("259. v2.2.22: per-mod Deep Scan budget is 120 s and rate-limit retry wall cap is 240 s", ok,
                    "MaxScan=" + DeepFileMatchV2211.MaxScanSeconds + " MaxWall=" + RateLimitRetryV2221.MaxWallSecondsPerRetry);
            }
            catch (Exception ex) { check("259. v2.2.22: 120 s budget", false, ex.ToString()); }

            // 6. Switch detection: Unicode catalog names and binary CFW version headers.
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "sma-switch-detect-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(Path.Combine(dir, "atmosphere"));
                    byte[] pk = new byte[0x40];
                    Array.Copy(System.Text.Encoding.ASCII.GetBytes("PK31"), 0, pk, 0, 4);
                    Array.Copy(System.Text.Encoding.ASCII.GetBytes("FSS0"), 0, pk, 0x20, 4);
                    pk[0x39] = 3; pk[0x3A] = 12; pk[0x3B] = 1;
                    File.WriteAllBytes(Path.Combine(dir, "atmosphere", "package3"), pk);
                    string bs = new string((char)92, 1);
                    string name = JsonLite.Str("{\"name\":\"Atmosph" + bs + "u00e8re\"}", "name");
                    string literal = JsonLite.Str("{\"name\":\"Atmosph" + bs + bs + "u00e8re\"}", "name");
                    var method = typeof(SwitchScanner).GetMethod("AtmosphereVersion", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    string ver = method == null ? "" : (string)method.Invoke(null, new object[] { new LocalSdFs(dir) });
                    bool ok = name == "Atmosph\u00e8re" && literal == "Atmosph" + bs + "u00e8re" && ver == "1.12.3";
                    check("260. v2.2.22: catalog Unicode names and Atmosphère package3 header version", ok, "name=" + name + " version=" + ver);
                }
                finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
            }
            catch (Exception ex) { check("260. v2.2.22: Switch detection", false, ex.ToString()); }
        }
    }
}
