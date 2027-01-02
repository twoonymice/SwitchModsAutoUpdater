// v2.2.29: lean self-tests for renderer-suffix search queries, bundled member scoring, and weak image-rescued path-only picks.
using System;
using System.Collections.Generic;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2229
    {
        public static void Run(Action<string, bool, string> check)
        {
            try
            {
                string qGl = GitHubRepoSearch.NormalizeQuery("PPSSPP_GL.nro");
                string qGles = GitHubRepoSearch.NormalizeQuery("PPSSPP_GLES2.nro");
                string qTitle = GitHubRepoSearch.NormalizeQuery("PPSSPP GL");
                string qKeep = GitHubRepoSearch.NormalizeQuery("libnx_over.nro");
                bool ok = qGl.Equals("ppsspp switch", StringComparison.OrdinalIgnoreCase) && qGles.Equals("ppsspp switch", StringComparison.OrdinalIgnoreCase) && qTitle.Equals("ppsspp switch", StringComparison.OrdinalIgnoreCase)
                    && qKeep.IndexOf("nx", StringComparison.OrdinalIgnoreCase) >= 0
                    && qKeep.IndexOf("over", StringComparison.OrdinalIgnoreCase) >= 0;
                check("v2.2.29 renderer suffix is dropped from GitHub search queries", ok, qGl + " | " + qGles + " | " + qTitle + " | " + qKeep);
            }
            catch (Exception ex) { check("v2.2.29 renderer suffix query", false, ex.ToString()); }

            try
            {
                var multi = new ComponentRow { SwitchPath = "switch/ppsspp_gl.nro, switch/ppsspp/ppsspp_gl.nro, switch/ppsspp/ppsspp_gles2.nro (3 copies)", Component = "ppsspp" };
                var nx = new ComponentRow { SwitchPath = "atmosphere/contents/01006a800016e000/romfs/skyline/plugins/libnx_over.nro", Component = "nx-over" };
                var other = new ComponentRow { SwitchPath = "switch/other.nro", Component = "other" };
                bool ok = BulkLinkEngineV2125.MemberFileMatchesRowV2229(multi, "PPSSPP_GL.nro")
                    && BulkLinkEngineV2125.MemberFileMatchesRowV2229(multi, "PPSSPP_GLES2.nro")
                    && BulkLinkEngineV2125.MemberFileMatchesRowV2229(nx, "libnx_over.nro")
                    && !BulkLinkEngineV2125.MemberFileMatchesRowV2229(other, "libnx_over.nro")
                    && !BulkLinkEngineV2125.MemberFileMatchesRowV2229(nx, "");
                string bin = BinaryFingerprint.BinaryPathForRow(multi);
                ok = ok && bin == "switch/ppsspp_gl.nro";
                check("v2.2.29 bundled/published member filename matches multi-copy and single rows", ok, bin);
            }
            catch (Exception ex) { check("v2.2.29 member filename match", false, ex.ToString()); }

            try
            {
                var row = new ComponentRow { Component = "Graffiti Wario", ModFolder = "Graffiti Wario", IsCosmeticMod = true };
                var weak = BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = "685984", Name = "Wario's Slot Swap" }, 57, BulkLinkEngineV2125.Deep,
                    "9/9 files match archive (paths only, weak) · type: skin ✓ · fighter: Wario ✓ · image match (84%)");
                var strongImg = BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = "1", Name = "Real" }, 57, BulkLinkEngineV2125.Deep,
                    "9/9 files match archive (paths only, weak) · image match (97%) ✓");
                var titled = BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = "2", Name = "Real" }, 57, BulkLinkEngineV2125.Deep,
                    "9/9 files match archive (paths only, weak) · title ✓ · image match (84%)");
                var high = BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = "3", Name = "Real" }, 72, BulkLinkEngineV2125.Deep,
                    "9/9 files match archive (paths only, weak) · image match (84%)");
                bool ok = BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { weak })
                    && !BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { strongImg })
                    && !BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { titled })
                    && !BulkLinkEngineV2125.IsNoReliableMatchV2218(new List<BulkCandV2200> { high });
                check("v2.2.29 weak path-only pick is hidden when image match is not strong and title does not agree", ok, "");
            }
            catch (Exception ex) { check("v2.2.29 weak image rescue", false, ex.ToString()); }
        }
    }
}
