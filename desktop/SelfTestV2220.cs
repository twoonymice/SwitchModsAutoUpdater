// v2.2.20: lean self-tests for the plugin missing-source flag, the durable saved-results store and its migration.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2220
    {
        public static void Run(Action<string, bool, string> check)
        {
            const string n1 = "249. v2.2.20: Smash plugins linked to GameBanana are flagged 'Source missing – scan again' when the page is gone; transient errors and 429 do not flag";
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_v2220p_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                var plugin = new ComponentRow { Component = "libexample_plugin.nro", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libexample_plugin.nro", GameBananaId = "555", Status = "Up to date", StatusKind = "ok" };
                var skin = new ComponentRow { Component = "Skin", ModFolder = "Skin", IsCosmeticMod = true, GameBananaId = "556", Status = "Up to date (GameBanana)", StatusKind = "ok" };
                bool isPlugin = SourceMissingV2219.IsPluginRowV2220(plugin) && !SourceMissingV2219.IsPluginRowV2220(skin);
                var prevHook = GameBananaClient.ProfileFetchHook;
                GameBananaClient.ProfileFetchHook = id => null;   // page not returned; state decided by StateHookForTest
                SourceMissingV2219.StateHookForTest = id => GbSourceStateV2219.Missing;
                SourceMissingV2219.ApplyToPluginRowsV2220(new List<ComponentRow> { plugin, skin });
                bool flagged = plugin.Status == SourceMissingV2219.StatusText && plugin.StatusKind == "error" && plugin.GameBananaId == "555"
                    && plugin.SourceMissingScanVisibilityV2219 == System.Windows.Visibility.Visible && plugin.SourceMissingActionTextV2220 == "Link Sources";
                bool skinUntouched = skin.Status == "Up to date (GameBanana)";
                LinkedStatusRule.ApplyToRow(plugin);
                bool kept = plugin.Status == SourceMissingV2219.StatusText;

                var p2 = new ComponentRow { Component = "libother.nro", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libother.nro", GameBananaId = "557", Status = "Up to date", StatusKind = "ok" };
                SourceMissingV2219.StateHookForTest = id => GbSourceStateV2219.Transient;
                SourceMissingV2219.ApplyToPluginRowsV2220(new List<ComponentRow> { p2 });
                bool transientOk = p2.Status == "Up to date";
                SourceMissingV2219.StateHookForTest = null;
                GameBananaClient.ProfileFetchHook = prevHook;
                check(n1, isPlugin && flagged && skinUntouched && kept && transientOk, "isPlugin=" + isPlugin + " flagged=" + flagged + " skinUntouched=" + skinUntouched + " kept=" + kept + " transientOk=" + transientOk);
            }
            catch (Exception ex) { SourceMissingV2219.StateHookForTest = null; check(n1, false, ex.ToString()); }

            const string n2 = "250. v2.2.20: storage cleanup, the cache size cap and low-disk mode never delete saved scan results, and low disk still saves them";
            string prevDir = ScanResultCacheV226.DirOverrideForTest;
            long prevFree = StorageJanitorV2218.FreeBytesOverrideForTest;
            string prevBase = StorageJanitorV2218.BaseDirOverrideForTest;
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_v2220s_" + Guid.NewGuid().ToString("N"));
                string app = Path.Combine(tmp, "app");
                Directory.CreateDirectory(Path.Combine(app, "scan_cache_v226"));
                Directory.CreateDirectory(Path.Combine(app, "scan_results"));
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(app, "scan_results");
                StorageJanitorV2218.BaseDirOverrideForTest = app;
                StorageJanitorV2218.TempDirOverrideForTest = Path.Combine(tmp, "temp");
                var row = new ComponentRow { Component = "Keep Mod", ModFolder = "Keep Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Keep Mod" };
                ScanResultCacheV226.Put(row, BulkLinkEngineV2125.Deep, 1, new List<BulkCandV2200> { new BulkCandV2200 { Title = "Keep Mod", Confidence = 95 } });
                var saved = Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json");
                foreach (var f in saved) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-90));
                // Fill the cache folder well past a tiny cap.
                for (int i = 0; i < 5; i++) File.WriteAllBytes(Path.Combine(app, "scan_cache_v226", "junk" + i + ".bin"), new byte[200 * 1024]);
                StorageJanitorV2218.Run("test v2220", true);
                StorageJanitorV2218.FreeBytesOverrideForTest = 512L * 1024 * 1024;
                StorageJanitorV2218.Run("test v2220 low disk", false);
                bool kept = saved.Length == 1 && File.Exists(saved[0]);
                bool low = StorageJanitorV2218.SkipOptionalCaching;
                var row2 = new ComponentRow { Component = "Low Disk Mod", ModFolder = "Low Disk Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Low Disk Mod" };
                ScanResultCacheV226.Put(row2, BulkLinkEngineV2125.Quick, 1, new List<BulkCandV2200> { new BulkCandV2200 { Title = "Low Disk Mod", Confidence = 80 } });
                bool wroteLow = Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json").Length == 2;
                bool outside = !ScanResultCacheV226.StoreDirV2220.Replace('/', '\\').Contains("scan_cache_v226");
                check(n2, kept && wroteLow && outside, "kept=" + kept + " low=" + low + " wroteLow=" + wroteLow + " outside=" + outside);
            }
            catch (Exception ex) { check(n2, false, ex.ToString()); }
            finally
            {
                ScanResultCacheV226.DirOverrideForTest = prevDir;
                StorageJanitorV2218.FreeBytesOverrideForTest = prevFree;
                StorageJanitorV2218.BaseDirOverrideForTest = prevBase;
                StorageJanitorV2218.TempDirOverrideForTest = null;
            }

            const string n3 = "251. v2.2.20: old cached results migrate into scan_results (top 5 candidates, old copies deleted), and uninstalling a mod removes its saved results";
            prevDir = ScanResultCacheV226.DirOverrideForTest;
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_v2220m_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(tmp, "scan_results");
                var row = new ComponentRow { Component = "Many", ModFolder = "Many", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Many" };
                var items = new List<BulkCandV2200>();
                for (int i = 0; i < 8; i++) items.Add(new BulkCandV2200 { Title = "C" + i, Confidence = 50 + i * 5, Save = new BulkLinkCandidateV1420 { Row = row, LinkTarget = (100 + i).ToString(), IsGameBanana = true } });
                // Simulate a 2.2.19 cache file in the legacy folder, then migrate it.
                string legacy = ScanResultCacheV226.LegacyDirV2220;
                Directory.CreateDirectory(legacy);
                var legacyBefore = new HashSet<string>(Directory.GetFiles(legacy, "*.json"));
                ScanResultCacheV226.Put(row, BulkLinkEngineV2125.Deep, 1, items);
                string written = Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json")[0];
                string legacyFile = Path.Combine(legacy, Path.GetFileName(written));
                var full = new ScanResultCacheV226.Entry { Key = ScanResultCacheV226.ModKey(row), Fingerprint = ScanResultCacheV226.Fingerprint(row), Scoring = ScanResultCacheV226.SCORING_VERSION, SavedTicks = DateTime.UtcNow.Ticks, Items = items };
                File.WriteAllText(legacyFile, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(full));
                File.Delete(written);
                ScanResultCacheV226.ResetMigrationForTestV2220();
                int moved = ScanResultCacheV226.MigrateV2220(ScanResultCacheV226.DirOverrideForTest);
                bool migrated = moved >= 1 && !File.Exists(legacyFile) && Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json").Length >= 1;
                bool stale;
                var hit = ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Deep, 1, out stale);
                bool compact = hit != null && hit.Count == 5 && hit[0].Confidence == 85 && hit.All(c => c.Save == null || c.Save.Row == null) && hit.All(c => c.Save != null && c.Save.LinkTarget.Length > 0);
                int removed = ScanResultCacheV226.RemoveModV2220(row);
                bool gone = removed == 1 && ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Deep, 1, out stale) == null;
                check(n3, compact && gone && migrated, "migrated=" + migrated + " compact=" + compact + " count=" + (hit != null ? hit.Count : -1) + " removed=" + removed + " gone=" + gone);
            }
            catch (Exception ex) { check(n3, false, ex.ToString()); }
            finally { ScanResultCacheV226.DirOverrideForTest = prevDir; }
        }
    }
}
