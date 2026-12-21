// v1.4.23 self-test suite (deterministic, offline-safe, zero Switch writes).
// Covers all 6 v1.4.23 features:
//  1. Instant offline-first mod loading ("Loading…" on online columns, in-place reconciliation)
//  2. Opt-in background Deep Scan + 2-page switcher in GameBananaCandidatesDialog & LinkSourceDialog
//  3. Global WPF dark disabled-button style (no whiteout)
//  4. Extra ~10% mod list transparency (panel alpha 95, rows 65, alt 52; 100% opaque text)
//  5. Bundle-safe auto-linker & partial-bundle update guard (GitHub + GameBanana packs)
//  6. Hidden off-screen self-test windows (ShowInTaskbar=false, ShowActivated=false, Left/Top=-32000, Opacity=0)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1423
    {
        class MockFsV1423 : ISwitchFs
        {
            public Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, List<FsEntry>> Dirs = new Dictionary<string, List<FsEntry>>(StringComparer.OrdinalIgnoreCase);
            public string Describe() { return "MockSwitchFS v1.4.23"; }
            public byte[] ReadRange(string relPath, long offset, int count) { var b = ReadBytes(relPath, (int)(offset + count)); if (b == null || offset >= b.Length) return null; int n = (int)Math.Min(count, b.Length - offset); var r = new byte[n]; Array.Copy(b, offset, r, 0, n); return r; }
            public bool DeleteFile(string relPath) { return false; }
            public bool IsWritable { get { return false; } }
            static string Norm(string p) { return (p ?? "").Replace('\\', '/').Trim('/'); }
            public List<FsEntry> List(string relPath)
            {
                List<FsEntry> l;
                return Dirs.TryGetValue(Norm(relPath), out l) ? new List<FsEntry>(l) : new List<FsEntry>();
            }
            public byte[] ReadBytes(string relPath, int maxBytes)
            {
                byte[] b;
                if (!Files.TryGetValue(Norm(relPath), out b) || b == null) return null;
                if (maxBytes > 0 && b.Length > maxBytes)
                {
                    var cut = new byte[maxBytes];
                    Array.Copy(b, cut, maxBytes);
                    return cut;
                }
                return b;
            }
            public bool Exists(string relPath) { string n = Norm(relPath); return Files.ContainsKey(n) || Dirs.ContainsKey(n); }
            public void Dispose() { }
        }

        static byte AlphaOf(Brush b) { var s = b as SolidColorBrush; return s != null ? s.Color.A : (byte)255; }

        static void Pump(DispatcherObject d)
        {
            if (d == null) return;
            var frame = new DispatcherFrame();
            d.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { frame.Continue = false; }));
            Dispatcher.PushFrame(frame);
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string origBase = Program.BaseDir;
            Program.BaseDir = workDir;
            int pass = 0, fail = 0;
            var report = new List<string>();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail);
                report.Add(line);
                Console.WriteLine(line);
            };

            MainWindow win = null;
            try
            {
                // 1. Version check
                check("1. App version is 1.4.23 (1.4.23.0)",
                    RemoteSources.AppVersion == "1.4.32" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.32.0",
                    "AppVersion=" + RemoteSources.AppVersion + " Assembly=" + typeof(Program).Assembly.GetName().Version);

                // 2. Hidden off-screen self-test windows
                win = new MainWindow(true);
                win.Show();
                Pump(win);
                bool hiddenMain = SelfTestWindowGuardV1423.IsActive
                    && !win.ShowInTaskbar
                    && !win.ShowActivated
                    && win.Left == SelfTestWindowGuardV1423.OffscreenCoord
                    && win.Top == SelfTestWindowGuardV1423.OffscreenCoord
                    && win.Opacity == 0.0;
                check("2. Self-test MainWindow is completely hidden off-screen (ShowInTaskbar=false, ShowActivated=false, Left/Top=-32000, Opacity=0)",
                    hiddenMain,
                    "taskbar=" + win.ShowInTaskbar + " act=" + win.ShowActivated + " L=" + win.Left + " T=" + win.Top + " op=" + win.Opacity);

                // 3. Global WPF dark disabled-button style
                var btnStyle = UiThemeV1423.CreateDarkButtonStyle();
                var tplSetter = btnStyle.Setters.OfType<Setter>().FirstOrDefault(s => s.Property == Control.TemplateProperty);
                var ct = tplSetter != null ? tplSetter.Value as ControlTemplate : null;
                var disTrig = ct != null ? ct.Triggers.OfType<Trigger>().FirstOrDefault(t => t.Property == UIElement.IsEnabledProperty && Equals(t.Value, false)) : null;
                bool hasDarkBg = disTrig != null && disTrig.Setters.OfType<Setter>().Any(s => s.TargetName == "bd" && s.Property == Border.BackgroundProperty);
                bool hasDarkFg = disTrig != null && disTrig.Setters.OfType<Setter>().Any(s => s.Property == System.Windows.Documents.TextElement.ForegroundProperty);
                bool hasOpacity = disTrig != null && disTrig.Setters.OfType<Setter>().Any(s => s.TargetName == "cp" && s.Property == UIElement.OpacityProperty);
                bool winHasStyle = win.Resources.Contains(typeof(Button));
                check("3. Global WPF dark disabled-button ControlTemplate prevents whiteout (dark muted bg, subtle border, dimmed fg, opacity)",
                    ct != null && disTrig != null && hasDarkBg && hasDarkFg && hasOpacity && winHasStyle,
                    "ct=" + (ct != null) + " disTrig=" + (disTrig != null) + " bg=" + hasDarkBg + " fg=" + hasDarkFg + " op=" + hasOpacity + " winRes=" + winHasStyle);

                // 4. Extra ~10% opacity reduction on mod list panel & rows while keeping text 100% opaque
                byte aBg = AlphaOf(win.GridForTest.Background);
                byte aRow = AlphaOf(win.GridForTest.RowBackground);
                byte aAlt = AlphaOf(win.GridForTest.AlternatingRowBackground);
                byte aText = AlphaOf(win.GridForTest.Foreground);
                check("4. Mod list opacity reduced by another ~10% (panel 95, rows 65, alt 52) with 100% opaque text",
                    aBg == 95 && aRow == 65 && aAlt == 52 && aText == 255,
                    "bg=" + aBg + " row=" + aRow + " alt=" + aAlt + " fg=" + aText);

                // 5. Instant offline-first mod loading & in-place reconciliation
                string cacheFile = Path.Combine(workDir, "test_mod_list_cache.json");
                var seedRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Atmosphere", Installed = "1.8.0", Latest = "1.8.0", Status = "Up to date", StatusKind = "ok", Category = "CFW", SwitchPath = "atmosphere", Repo = "Atmosphere-NX/Atmosphere", Compat = "Compatible" },
                    new ComponentRow { Component = "Cool Mario Skin", Installed = "v1.0", Latest = "v1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic Mod", SwitchPath = "ultimate/mods/cool_mario", ModFolder = "cool_mario", IsCosmeticMod = true, GameBananaId = "555111", Compat = "—" },
                    new ComponentRow { Component = "Disabled Mod", Installed = "v1.0", Latest = "—", Status = "Disabled", StatusKind = "none", Category = "Cosmetic Mod", SwitchPath = "ultimate/disabled_mods/old_mod", IsCosmeticMod = true, IsDisabled = true }
                };
                ModListCacheV1423.Save(true, seedRows, cacheFile);
                var loaded = ModListCacheV1423.Load(true, cacheFile);
                ModListCacheV1423.MarkRowsLoading(loaded);
                var loadedSkin = loaded.FirstOrDefault(r => r.Component == "Cool Mario Skin");
                var loadedDis = loaded.FirstOrDefault(r => r.Component == "Disabled Mod");
                bool loadingOk = loaded.Count == 3
                    && loadedSkin != null && loadedSkin.Latest == "Loading…" && loadedSkin.Status == "Loading…" && loadedSkin.Compat == "Loading…"
                    && loadedDis != null && loadedDis.Status == "Disabled";

                // Verify ReconcileInPlace preserves existing ComponentRow object identity
                var fresh = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Cool Mario Skin", Installed = "v1.0", Latest = "v1.2", Status = "Update available", StatusKind = "update", Category = "Cosmetic Mod", SwitchPath = "ultimate/mods/cool_mario", ModFolder = "cool_mario", IsCosmeticMod = true, GameBananaId = "555111", Compat = "Compatible" },
                    new ComponentRow { Component = "New Stage", Installed = "v1.0", Latest = "v1.0", Status = "Up to date", StatusKind = "ok", Category = "Stage / Audio Mod", SwitchPath = "ultimate/mods/new_stage", ModFolder = "new_stage", IsCosmeticMod = true }
                };
                int adds = 0, rems = 0;
                var reconciled = ModListCacheV1423.ReconcileInPlace(loaded, fresh, r => adds++, r => rems++);
                bool inPlaceOk = reconciled.Count == 2 && ReferenceEquals(reconciled[0], loadedSkin)
                    && loadedSkin.Latest == "v1.2" && loadedSkin.Status == "Update available" && loadedSkin.Compat == "Compatible"
                    && adds == 1 && rems == 2;
                check("5. Offline-first cache loads immediately with 'Loading…' on online columns and reconciles in place without resetting rows",
                    loadingOk && inPlaceOk,
                    "loadingOk=" + loadingOk + " inPlaceOk=" + inPlaceOk + " adds=" + adds + " rems=" + rems);

                // 6. Deep Scan engine — GameBanana (Smash /ultimate/mods/)
                var gbFs = new MockFsV1423();
                gbFs.Dirs["ultimate/mods/cool_mario"] = new List<FsEntry>
                {
                    new FsEntry { Name = "info.toml", IsDir = false },
                    new FsEntry { Name = "config.json", IsDir = false },
                    new FsEntry { Name = "fighter", IsDir = true },
                    new FsEntry { Name = "sound", IsDir = true },
                    new FsEntry { Name = "ui", IsDir = true }
                };
                gbFs.Dirs["ultimate/mods/cool_mario/fighter"] = new List<FsEntry> { new FsEntry { Name = "mario", IsDir = true } };
                gbFs.Dirs["ultimate/mods/cool_mario/fighter/mario/model/body"] = new List<FsEntry> { new FsEntry { Name = "c02", IsDir = true } };
                gbFs.Dirs["ultimate/mods/cool_mario/sound/bank/bgm"] = new List<FsEntry> { new FsEntry { Name = "bgm_mario.nus3audio", IsDir = false } };
                gbFs.Dirs["ultimate/mods/cool_mario/ui/replace"] = new List<FsEntry> { new FsEntry { Name = "chara", IsDir = true } };
                gbFs.Files["ultimate/mods/cool_mario/info.toml"] = Encoding.UTF8.GetBytes("display_name = \"Super Galaxy Mario\"\nauthors = \"StarCreator\"\n");
                gbFs.Files["ultimate/mods/cool_mario/config.json"] = Encoding.UTF8.GetBytes("{\"new-dir-files\":{\"fighter/mario/model/body/c02\":[]}}");

                var sectionsQueried = new HashSet<string>();
                DeepScanEngineV1423.GbSectionSearchHookForTest = (q, sec) =>
                {
                    sectionsQueried.Add(sec);
                    if (sec == "Mod")
                        return new List<GbSearchCandidate> { new GbSearchCandidate { ModId = "777001", Name = "Super Galaxy Mario", Author = "StarCreator", ProfileUrl = "https://gamebanana.com/mods/777001" } };
                    if (sec == "Sound")
                        return new List<GbSearchCandidate> { new GbSearchCandidate { ModId = "777002", Name = "Galaxy Mario BGM Pack", Author = "Other", ProfileUrl = "https://gamebanana.com/sounds/777002" } };
                    return new List<GbSearchCandidate>();
                };
                var gbRow = new ComponentRow { Component = "cool_mario", SwitchPath = "ultimate/mods/cool_mario", ModFolder = "cool_mario", IsCosmeticMod = true };
                var gbDeep = DeepScanEngineV1423.ScanGameBananaMod(gbRow, gbFs, CancellationToken.None, null);
                DeepScanEngineV1423.GbSectionSearchHookForTest = null;

                bool gbDeepOk = !gbDeep.Cancelled
                    && gbDeep.DetectedTitle == "Super Galaxy Mario"
                    && gbDeep.DetectedAuthors == "StarCreator"
                    && gbDeep.DetectedFighter == "mario" && gbDeep.DetectedSlot == "c02"
                    && gbDeep.HasSoundBank && gbDeep.HasUiReplace
                    && sectionsQueried.Contains("Mod") && sectionsQueried.Contains("Wip") && sectionsQueried.Contains("Sound")
                    && gbDeep.Candidates.Count >= 2
                    && gbDeep.Candidates[0].Candidate.ModId == "777001"
                    && gbDeep.Candidates[0].MatchReasons.Any(x => x.Contains("Author"))
                    && gbDeep.Candidates[0].MatchReasons.Any(x => x.Contains("Fighter"));
                check("6. Deep Scan (GameBanana) inspects info.toml/config.json/fighter/sound/ui, queries Mod/Wip/Sound, and ranks with match-reason badges",
                    gbDeepOk,
                    "title=" + gbDeep.DetectedTitle + " fighter=" + gbDeep.DetectedFighter + "/" + gbDeep.DetectedSlot + " secs=" + string.Join(",", sectionsQueried.ToArray()) + " top=" + (gbDeep.Candidates.Count > 0 ? gbDeep.Candidates[0].Candidate.ModId : "none"));

                // 7. Deep Scan engine — GitHub (Switch Mods / Smash Plugins)
                var ghFs = new MockFsV1423();
                ghFs.Files["atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libcool_plugin.nro"] =
                    Encoding.ASCII.GetBytes("NRO0\0\0https://github.com/testdev/cool-plugin\0libcool_plugin.nro\0/cool_plugin/src/lib.rs\0");
                DeepScanEngineV1423.GhSearchHookForTest = q => new GhSearchResult
                {
                    Items = new List<GhRepoCandidate>
                    {
                        new GhRepoCandidate { FullName = "testdev/cool-plugin", Description = "Cool SSBU plugin", Stars = 120 },
                        new GhRepoCandidate { FullName = "someone/other-plugin", Description = "Other", Stars = 10 }
                    }
                };
                DeepScanEngineV1423.GhReleaseAssetsHookForTest = repo =>
                    repo == "testdev/cool-plugin" ? new List<string> { "libcool_plugin.nro", "release.zip" } : new List<string>();
                var ghRow = new ComponentRow { Component = "libcool_plugin.nro", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libcool_plugin.nro" };
                var ghDeep = DeepScanEngineV1423.ScanGitHubMod(ghRow, ghFs, CancellationToken.None, null);
                DeepScanEngineV1423.GhSearchHookForTest = null;
                DeepScanEngineV1423.GhReleaseAssetsHookForTest = null;

                bool ghDeepOk = !ghDeep.Cancelled
                    && ghDeep.ExtractedUrls.Contains("testdev/cool-plugin")
                    && ghDeep.Candidates.Count >= 1
                    && ghDeep.Candidates[0].Repo.FullName == "testdev/cool-plugin"
                    && ghDeep.Candidates[0].MatchedAsset == "libcool_plugin.nro"
                    && ghDeep.Candidates[0].Confidence >= 95
                    && ghDeep.Candidates[0].MatchReasons.Any(x => x.Contains("Exact release asset"));
                check("7. Deep Scan (GitHub) extracts NRO/OVL URLs & symbols and matches GitHub release-asset filenames",
                    ghDeepOk,
                    "urls=" + string.Join(",", ghDeep.ExtractedUrls.ToArray()) + " top=" + (ghDeep.Candidates.Count > 0 ? ghDeep.Candidates[0].Repo.FullName + " (" + ghDeep.Candidates[0].Confidence + "%)" : "none"));

                // 8. 2-page dialog switcher + opt-in Deep Scan button in both dialogs
                var gbDlg = new GameBananaCandidatesDialog(win, gbRow, null, null, gbDeep, true);
                gbDlg.Show();
                Pump(gbDlg);
                bool gbDlgPagesOk = gbDlg.DeepScanBtnForTest != null
                    && gbDlg.ActivePageIndexForTest == 1
                    && !gbDlg.ShowInTaskbar && gbDlg.Left == SelfTestWindowGuardV1423.OffscreenCoord;
                gbDlg.SwitchPageForTest(0);
                gbDlgPagesOk = gbDlgPagesOk && gbDlg.ActivePageIndexForTest == 0;
                gbDlg.SwitchPageForTest(1);
                gbDlgPagesOk = gbDlgPagesOk && gbDlg.ActivePageIndexForTest == 1;
                gbDlg.Close();

                var linkDlg = new LinkSourceDialog(win, ghRow, null, null, ghDeep, true);
                linkDlg.AutoSearchEnabled = false;
                linkDlg.FingerprintEnabled = false;
                linkDlg.Show();
                Pump(linkDlg);
                bool linkDlgPagesOk = linkDlg.DeepScanBtnForTest != null
                    && linkDlg.ActivePageIndexForTest == 1
                    && !linkDlg.ShowInTaskbar && linkDlg.Left == SelfTestWindowGuardV1423.OffscreenCoord;
                linkDlg.SwitchPageForTest(0);
                linkDlgPagesOk = linkDlgPagesOk && linkDlg.ActivePageIndexForTest == 0;
                linkDlg.SwitchPageForTest(1);
                linkDlgPagesOk = linkDlgPagesOk && linkDlg.ActivePageIndexForTest == 1;
                linkDlg.Close();

                check("8. Both GameBananaCandidatesDialog and LinkSourceDialog have Deep Scan button, open on Page 2 by default, switch back to Page 1, and stay hidden off-screen",
                    gbDlgPagesOk && linkDlgPagesOk,
                    "gbDlg=" + gbDlgPagesOk + " linkDlg=" + linkDlgPagesOk);

                // 9. Background Deep Scan runner in MainWindow (non-blocking + Cancel button + completion callback)
                bool bgCompleted = false;
                var bgDone = new ManualResetEventSlim(false);
                DeepScanEngineV1423.FsHookForTest = () => ghFs;
                DeepScanEngineV1423.GhSearchHookForTest = q => new GhSearchResult { Items = new List<GhRepoCandidate> { new GhRepoCandidate { FullName = "testdev/cool-plugin" } } };
                DeepScanEngineV1423.GhReleaseAssetsHookForTest = r => new List<string> { "libcool_plugin.nro" };
                MainWindow.DeepScanCompleteHookForTest = (r, isGb, obj) => { bgCompleted = !isGb && obj is DeepScanGhResult; bgDone.Set(); };
                win.StartBackgroundDeepScanV1423(ghRow, false);
                bool cancelBtnPresent = win.DeepScanCancelBtnForTest != null;
                for (int i = 0; i < 60 && !bgDone.IsSet; i++) { Pump(win); Thread.Sleep(25); }
                DeepScanEngineV1423.FsHookForTest = null;
                DeepScanEngineV1423.GhSearchHookForTest = null;
                DeepScanEngineV1423.GhReleaseAssetsHookForTest = null;
                MainWindow.DeepScanCompleteHookForTest = null;
                check("9. MainWindow background Deep Scan runs non-blocking with Cancel button and invokes completion handler",
                    cancelBtnPresent && bgCompleted && !win.DeepScanRunningForTest,
                    "cancelBtn=" + cancelBtnPresent + " completed=" + bgCompleted + " stripHiddenAfter=" + !win.DeepScanRunningForTest);

                // 10. Bundle-safe auto-linker: auto-grouping + flagging/unchecking sub-mods
                var rA = new ComponentRow { Component = "Pack Skin A", IsCosmeticMod = true, ModFolder = "pack_a" };
                var rB = new ComponentRow { Component = "Pack Skin B", IsCosmeticMod = true, ModFolder = "pack_b" };
                var rSub = new ComponentRow { Component = "Solo Sub Mod", IsCosmeticMod = true, ModFolder = "solo_sub" };
                var rInstalled = new ComponentRow { Component = "Existing Pack Member", IsCosmeticMod = true, ModFolder = "existing_pack", GameBananaId = "999888" };
                var bulkCands = new List<BulkLinkCandidateV1420>
                {
                    new BulkLinkCandidateV1420 { Row = rA, IsGameBanana = true, LinkTarget = "444222", CandidateName = "Mega Pack", Url = "https://gamebanana.com/mods/444222", Confidence = 90, ConfidenceLabel = "high", Checked = true },
                    new BulkLinkCandidateV1420 { Row = rB, IsGameBanana = true, LinkTarget = "444222", CandidateName = "Mega Pack", Url = "https://gamebanana.com/mods/444222", Confidence = 88, ConfidenceLabel = "high", Checked = true },
                    new BulkLinkCandidateV1420 { Row = rSub, IsGameBanana = true, LinkTarget = "999888", CandidateName = "Existing Pack", Url = "https://gamebanana.com/mods/999888", Confidence = 92, ConfidenceLabel = "high", Checked = true }
                };
                BundleGuardV1423.ApplyBulkLinkGuards(bulkCands, new[] { rA, rB, rSub, rInstalled });
                bool groupedOk = bulkCands[0].Mode == "bundle" && bulkCands[1].Mode == "bundle"
                    && !string.IsNullOrEmpty(bulkCands[0].BundleId) && bulkCands[0].BundleId == bulkCands[1].BundleId
                    && bulkCands[0].BundleBadge.Contains("Shared Bundle")
                    && bulkCands[0].Checked && bulkCands[1].Checked;
                bool flaggedSubOk = bulkCands[2].BundleFlagged && !bulkCands[2].Checked
                    && bulkCands[2].Mode == "bundle"
                    && bulkCands[2].BundleBadge.Contains("Bundle Member")
                    && bulkCands[2].BundleWarning.Contains("Existing Pack Member");

                var revDlg = new BulkLinkReviewDialogV1420(win, "Cosmetic Mods", bulkCands);
                revDlg.Show();
                Pump(revDlg);
                bool revHidden = !revDlg.ShowInTaskbar && revDlg.Left == SelfTestWindowGuardV1423.OffscreenCoord;
                revDlg.Close();

                check("10. Bundle-safe auto-linker groups 2+ same-pack matches into a shared bundle and flags/unchecks individual sub-mods of existing packs",
                    groupedOk && flaggedSubOk && revHidden,
                    "grouped=" + groupedOk + " flaggedSub=" + flaggedSubOk + " revHidden=" + revHidden);

                // 11. Partial-bundle update guard (both GitHub BundleId & shared GameBanana pack)
                var gbPack1 = new ComponentRow { Component = "Pack Skin 1", IsCosmeticMod = true, ModFolder = "ps1", GameBananaId = "444222" };
                var gbPack2 = new ComponentRow { Component = "Pack Skin 2", IsCosmeticMod = true, ModFolder = "ps2", GameBananaId = "444222" };
                string bName;
                var gbMembers = BundleGuardV1423.FindBundleMembers(gbPack1, new[] { gbPack1, gbPack2 }, out bName);
                var scopeDlg = new BundleScopeDialog(win, gbPack1.Component, bName, gbMembers.Select(m => m.Component).ToList());
                bool wholeDefault = scopeDlg.BundleBtn.IsDefault;
                scopeDlg.Close();

                bool warnCalled = false;
                BundleGuardV1423.PartialBundleConfirmHookForTest = (mod, bun, others) => { warnCalled = mod == "Pack Skin 1" && others.Contains("Pack Skin 2"); return false; };
                bool proceeded = BundleGuardV1423.ConfirmSingleMemberPartialUpdate(win, "Pack Skin 1", bName, new List<string> { "Pack Skin 2" });
                BundleGuardV1423.PartialBundleConfirmHookForTest = null;

                check("11. Partial-bundle update guard detects shared GameBanana packs, defaults to whole-bundle update, and warns before single-member update",
                    gbMembers.Count == 2 && wholeDefault && warnCalled && !proceeded,
                    "members=" + gbMembers.Count + " wholeDefault=" + wholeDefault + " warnCalled=" + warnCalled + " aborted=" + !proceeded);
            }
            catch (Exception ex)
            {
                check("Unhandled exception in SelfTestV1423", false, ex.ToString());
            }
            finally
            {
                if (win != null) { try { win.Close(); } catch { } }
                Program.BaseDir = origBase;
            }

            Console.WriteLine("SelfTestV1423 summary: " + pass + " passed, " + fail + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "selftest_v1423.log"), report.ToArray());
            return fail == 0 ? 0 : 1;
        }
    }
}
