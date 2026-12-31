// v2.2.19: lean self-tests for scan-once rules (no 7-day expiry, scoring refresh only under 85%, missing-source flag, quick-scan-only detection).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2219
    {
        public static void Run(Action<string, bool, string> check)
        {
            const string n1 = "246. v2.2.19: saved scan results older than 7 days stay valid; after a scoring change only results under 85% are provisional";
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_v2219_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                string prev = ScanResultCacheV226.DirOverrideForTest;
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(tmp, "cache");
                var rowOld = new ComponentRow { Component = "Old Mod", ModFolder = "Old Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Old Mod" };
                ScanResultCacheV226.Put(rowOld, BulkLinkEngineV2125.Deep, 1, new List<BulkCandV2200> { new BulkCandV2200 { Title = "Old Mod", Confidence = 70 } });
                string f = Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json")[0];
                File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-30));
                string txt = File.ReadAllText(f);
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var e = ser.Deserialize<ScanResultCacheV226.Entry>(txt);
                e.SavedTicks = DateTime.UtcNow.AddDays(-30).Ticks;
                File.WriteAllText(f, ser.Serialize(e));
                bool stale;
                var hit = ScanResultCacheV226.TryGet(rowOld, BulkLinkEngineV2125.Deep, 1, out stale);
                bool oldKept = hit != null && hit.Count == 1 && !stale && !ScanResultCacheV226.LastHitProvisionalV2217;

                var rowHi = new ComponentRow { Component = "Hi Mod", ModFolder = "Hi Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Hi Mod" };
                ScanResultCacheV226.Put(rowHi, BulkLinkEngineV2125.Deep, 1, new List<BulkCandV2200> { new BulkCandV2200 { Title = "Hi Mod", Confidence = 94 } });
                string fh = Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json").First(x => x != f);
                File.WriteAllText(fh, File.ReadAllText(fh).Replace(ScanResultCacheV226.SCORING_VERSION, "2.2.11-1"));
                bool staleHi;
                var hitHi = ScanResultCacheV226.TryGet(rowHi, BulkLinkEngineV2125.Deep, 1, out staleHi);
                bool hiKept = hitHi != null && !staleHi && !ScanResultCacheV226.LastHitProvisionalV2217;

                File.WriteAllText(f, File.ReadAllText(f).Replace(ScanResultCacheV226.SCORING_VERSION, "2.2.11-1"));
                bool staleLo;
                var hitLo = ScanResultCacheV226.TryGet(rowOld, BulkLinkEngineV2125.Deep, 1, out staleLo);
                bool loProv = hitLo != null && staleLo && ScanResultCacheV226.LastHitProvisionalV2217;
                ScanResultCacheV226.DirOverrideForTest = prev;
                check(n1, oldKept && hiKept && loProv, "oldKept=" + oldKept + " hiKept=" + hiKept + " loProv=" + loProv);
            }
            catch (Exception ex) { check(n1, false, ex.ToString()); }

            const string n2 = "247. v2.2.19: missing GameBanana source flags 'Source missing – scan again' without unlinking; transient errors and 429 do not flag";
            try
            {
                var linked = new ComponentRow { Component = "Gone Mod", ModFolder = "Gone Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Gone Mod", GameBananaId = "123", Status = "Up to date (GameBanana)", StatusKind = "ok" };
                SourceMissingV2219.StateHookForTest = id => GbSourceStateV2219.Missing;
                SourceMissingV2219.ApplyAfterUpdateCheck(linked, "123", null, null);
                bool flagged = linked.Status == SourceMissingV2219.StatusText && linked.StatusKind == "error" && linked.GameBananaId == "123" && linked.SourceMissingScanVisibilityV2219 == System.Windows.Visibility.Visible;
                LinkedStatusRule.ApplyToRow(linked);
                bool kept = linked.Status == SourceMissingV2219.StatusText;

                var net = new ComponentRow { Component = "Net Mod", ModFolder = "Net Mod", IsCosmeticMod = true, GameBananaId = "124", Status = "Up to date (GameBanana)", StatusKind = "ok" };
                SourceMissingV2219.StateHookForTest = id => GbSourceStateV2219.Transient;
                SourceMissingV2219.ApplyAfterUpdateCheck(net, "124", null, null);
                bool notFlagged = net.Status == "Up to date (GameBanana)" && net.SourceMissingScanVisibilityV2219 == System.Windows.Visibility.Collapsed;

                var up = new ComponentRow { Component = "Upload Mod", ModFolder = "Upload Mod", IsCosmeticMod = true, GameBananaId = "125", Status = "Up to date (GameBanana)", StatusKind = "ok" };
                var prof = new GbModProfile { ModId = "125", Name = "Upload Mod" };
                prof.Files.Add(new GbFileInfo { FileId = "9", FileName = "other.zip" });
                var map = new GbModMapping { ModId = "125", Upload = new UploadLinkV2218 { ModId = "125", FileId = "5", FileName = "gone.zip", Status = "matched" } };
                SourceMissingV2219.ApplyAfterUpdateCheck(up, "125", prof, map);
                bool uploadFlag = up.Status == SourceMissingV2219.StatusText;
                var up2 = new ComponentRow { Component = "Upload Mod 2", ModFolder = "Upload Mod 2", IsCosmeticMod = true, GameBananaId = "125", Status = "Up to date (GameBanana)", StatusKind = "ok" };
                map.Upload.FileId = "9";
                SourceMissingV2219.ApplyAfterUpdateCheck(up2, "125", prof, map);
                bool uploadOk = up2.Status == "Up to date (GameBanana)";
                SourceMissingV2219.StateHookForTest = null;
                check(n2, flagged && kept && notFlagged && uploadFlag && uploadOk, "flagged=" + flagged + " kept=" + kept + " notFlagged=" + notFlagged + " uploadFlag=" + uploadFlag + " uploadOk=" + uploadOk);
            }
            catch (Exception ex) { SourceMissingV2219.StateHookForTest = null; check(n2, false, ex.ToString()); }

            const string n3 = "248. v2.2.19: only unlinked mods with a saved Quick Scan result and no Deep Scan result count as quick-scan-only";
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_v2219q_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                string prev = ScanResultCacheV226.DirOverrideForTest;
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(tmp, "cache");
                var q = new ComponentRow { Component = "Quick Only", ModFolder = "Quick Only", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Quick Only" };
                var d = new ComponentRow { Component = "Deep Done", ModFolder = "Deep Done", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Deep Done" };
                var l = new ComponentRow { Component = "Linked Mod", ModFolder = "Linked Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Linked Mod", GameBananaId = "77" };
                var none = new ComponentRow { Component = "Never Scanned", ModFolder = "Never Scanned", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Never Scanned" };
                foreach (var r in new[] { q, d, l }) ScanResultCacheV226.Put(r, BulkLinkEngineV2125.Quick, 1, new List<BulkCandV2200> { new BulkCandV2200 { Title = r.Component, Confidence = 70 } });
                ScanResultCacheV226.Put(d, BulkLinkEngineV2125.Deep, 1, new List<BulkCandV2200>());
                var pick = MainWindow.QuickOnlyRowsV2219(new[] { q, d, l, none });
                bool ok = pick.Count == 1 && pick[0] == q;
                ScanResultCacheV226.DirOverrideForTest = prev;
                check(n3, ok, "picked=" + string.Join(",", pick.Select(x => x.Component).ToArray()));
            }
            catch (Exception ex) { check(n3, false, ex.ToString()); }
        }
    }
}
