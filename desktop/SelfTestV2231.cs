// v2.2.31: lean self-tests for PPSSPP direct archive links, matching member files, and fighter-mismatch quick picks.
using System;
using System.Collections.Generic;
using System.IO;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2231
    {
        public static void Run(Action<string, bool, string> check)
        {
            try
            {
                var page = SourceLinks.Normalize("https://www.ppsspp.org/legacybuilds/");
                var archive = SourceLinks.Normalize("https://www.ppsspp.org/files/Switch/Release_PPSSPP_Standalone_11.09.2024.7z");
                var html = SourceLinks.Normalize("https://example.com/downloads/");
                bool ok = page.Ok && page.DirectUrl.EndsWith("Release_PPSSPP_Standalone_11.09.2024.7z", StringComparison.OrdinalIgnoreCase)
                    && archive.Ok && archive.DirectUrl.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)
                    && !html.Ok;
                check("v2.2.31 PPSSPP legacy builds page maps to the official Switch .7z and other web pages are not direct downloads", ok,
                    (page.DirectUrl ?? page.Error) + " | " + (html.Error ?? ""));
            }
            catch (Exception ex) { check("v2.2.31 PPSSPP link normalize", false, ex.ToString()); }

            string prev = SourceLinks.CustomPathOverride;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2231_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                SourceLinks.CustomPathOverride = tmp;
                var row = new ComponentRow { Component = "ppsspp", CatalogId = "hb-ppsspp", SwitchPath = "switch/ppsspp_gl.nro, switch/ppsspp/ppsspp_gl.nro, switch/ppsspp/ppsspp_gles2.nro (3 copies)" };
                var cand = new BulkLinkCandidateV1420 { Row = row, LinkTarget = "https://www.ppsspp.org/legacybuilds/", CandidateName = "PPSSPP", Mode = "single" };
                bool saved = CategoryBulkLinkV1420.Save(cand);
                string text = File.Exists(tmp) ? File.ReadAllText(tmp) : "";
                bool ok = saved && text.IndexOf("Release_PPSSPP_Standalone_11.09.2024.7z", StringComparison.OrdinalIgnoreCase) >= 0
                    && text.IndexOf("legacybuilds", StringComparison.OrdinalIgnoreCase) < 0;
                var member = SourceLinks.DefaultMember(row);
                ok = ok && member.Equals("ppsspp_gl.nro", StringComparison.OrdinalIgnoreCase);
                check("v2.2.31 saving the PPSSPP match stores the official Switch .7z, not the HTML page", ok, text + " member=" + member);
            }
            catch (Exception ex) { check("v2.2.31 PPSSPP save path", false, ex.ToString()); }
            finally
            {
                SourceLinks.CustomPathOverride = prev;
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }

            try
            {
                var row = new ComponentRow { Component = "ppsspp", CatalogId = "hb-ppsspp", SwitchPath = "switch/ppsspp_gl.nro, switch/ppsspp/ppsspp_gl.nro, switch/ppsspp/ppsspp_gles2.nro (3 copies)" };
                string member = BulkLinkEngineV2125.MatchingMemberForRowV2231(row, "https://www.ppsspp.org/files/Switch/Release_PPSSPP_Standalone_11.09.2024.7z", "PPSSPP.nro");
                bool ok = member.Equals("PPSSPP_GL.nro", StringComparison.OrdinalIgnoreCase) || member.Equals("PPSSPP_GLES2.nro", StringComparison.OrdinalIgnoreCase);
                check("v2.2.31 merged suggestion keeps the member file that matches the row", ok, member);
            }
            catch (Exception ex) { check("v2.2.31 matching member", false, ex.ToString()); }
        }
    }
}
