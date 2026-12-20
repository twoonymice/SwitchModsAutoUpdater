// v1.4.6: Self-tests (--test-v146) for Switch Mods "Install from Link", GitHub repo/release links,
// standalone .nro / .ovl support, and cross-page safety warnings. Strictly local: temp folders & dummy SD roots only.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class SelfTestV146
    {
        static void W(string root, string rel, string text)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text, new UTF8Encoding(false));
        }
        static string R(string root, string rel)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
        }
        static bool E(string root, string rel)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            return File.Exists(p) || Directory.Exists(p);
        }

        const string ReleaseJson = "{\"html_url\":\"https://github.com/octo/sys/releases/tag/v2.1.0\",\"tag_name\":\"v2.1.0\",\"name\":\"Sysmodule v2.1.0\",\"prerelease\":false,"
            + "\"author\":{\"login\":\"octo\",\"id\":1},\"assets\":["
            + "{\"name\":\"checksums.txt\",\"size\":120,\"browser_download_url\":\"https://github.com/octo/sys/releases/download/v2.1.0/checksums.txt\"},"
            + "{\"name\":\"sysmodule.zip\",\"size\":204800,\"browser_download_url\":\"https://github.com/octo/sys/releases/download/v2.1.0/sysmodule.zip\"},"
            + "{\"name\":\"tool.nro\",\"size\":1024,\"browser_download_url\":\"https://github.com/octo/sys/releases/download/v2.1.0/tool.nro\"}],"
            + "\"body\":\"Line one\\nLine two \\\"quoted\\\"\"}";

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            BackupManager.RootOverride = Path.Combine(workDir, "backups");
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail);
            };

            // 1. Version & buttons on both pages
            try
            {
                bool verOk = RemoteSources.AppVersion == "1.4.15" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.15.0";
                var win = new MainWindow(true);
                win.SwitchPageForTest(false);
                bool swOnSwitch = win.InstallFromLinkSwitchVisibleForTest;
                bool smashOnSwitch = win.InstallModFromLinkVisibleForTest;
                win.SwitchPageForTest(true);
                bool swOnSmash = win.InstallFromLinkSwitchVisibleForTest;
                bool smashOnSmash = win.InstallModFromLinkVisibleForTest;
                win.Close();
                check("1. v1.4.7 version & Install from Link buttons on both pages (Switch: Install from Link, Smash: Install Mod from Link)",
                    verOk && swOnSwitch && !smashOnSwitch && !swOnSmash && smashOnSmash,
                    "verOk=" + verOk + " swOnSwitch=" + swOnSwitch + " smashOnSwitch=" + smashOnSwitch + " swOnSmash=" + swOnSmash + " smashOnSmash=" + smashOnSmash);
            }
            catch (Exception ex) { check("1. Version & buttons", false, ex.ToString()); }

            // 2. GitHub URL parsing
            try
            {
                var g1 = GitHubLinkEngine.ParseGitHubUrl("https://github.com/Atmosphere-NX/Atmosphere");
                var g2 = GitHubLinkEngine.ParseGitHubUrl("https://github.com/octo/repo/releases");
                var g3 = GitHubLinkEngine.ParseGitHubUrl("https://github.com/octo/repo/releases/latest");
                var g4 = GitHubLinkEngine.ParseGitHubUrl("https://github.com/octo/repo/releases/tag/v1.2.3");
                var g5 = GitHubLinkEngine.ParseGitHubUrl("https://github.com/octo/repo/releases/download/v1.2.3/pkg.zip");
                var g6 = GitHubLinkEngine.ParseGitHubUrl("github.com/octo/repo.git/");
                var g7 = GitHubLinkEngine.ParseGitHubUrl("https://github.com/octo/repo/tree/main");
                var g8 = GitHubLinkEngine.ParseGitHubUrl("https://example.com/octo/repo");
                var p1 = ModLinkEngine.ParseInputUrl("https://github.com/octo/repo/releases/latest");
                var p2 = ModLinkEngine.ParseInputUrl("https://github.com/octo/repo/releases/download/v1/libplugin.nro");
                var p3 = ModLinkEngine.ParseInputUrl("https://github.com/octo/repo/releases/download/v1/ovlmenu.ovl");
                var p4 = ModLinkEngine.ParseInputUrl("https://github.com/octo/repo/releases/download/v1/pkg.zip");
                var p5 = ModLinkEngine.ParseInputUrl("https://gamebanana.com/mods/123456");
                bool ok = g1.Kind == GitHubLinkKind.LatestRelease && g1.Owner == "Atmosphere-NX" && g1.Repo == "Atmosphere"
                    && g2.Kind == GitHubLinkKind.LatestRelease && g3.Kind == GitHubLinkKind.LatestRelease
                    && g4.Kind == GitHubLinkKind.TaggedRelease && g4.Tag == "v1.2.3"
                    && g5.Kind == GitHubLinkKind.DirectAsset && g5.FileName == "pkg.zip" && g5.Tag == "v1.2.3"
                    && g6.Kind == GitHubLinkKind.LatestRelease && g6.Repo == "repo"
                    && g7.Kind == GitHubLinkKind.None && g8.Kind == GitHubLinkKind.None
                    && p1.Kind == ModLinkKind.GitHubRelease && p1.GitHub != null && p1.GitHub.Repo == "repo"
                    && p2.Kind == ModLinkKind.DirectFile && p2.SuggestedFileName == "libplugin.nro"
                    && p3.Kind == ModLinkKind.DirectFile && p3.SuggestedFileName == "ovlmenu.ovl"
                    && p4.Kind == ModLinkKind.DirectArchive
                    && p5.Kind == ModLinkKind.GameBanana;
                check("2. GitHub URL parsing (repo root, /releases, /releases/latest, /releases/tag/<tag>, direct /releases/download/...) + .nro/.ovl direct links", ok,
                    "g1=" + g1.Kind + " g4=" + g4.Kind + "/" + g4.Tag + " g5=" + g5.Kind + "/" + g5.FileName + " p1=" + p1.Kind + " p2=" + p2.Kind + " p4=" + p4.Kind);
            }
            catch (Exception ex) { check("2. GitHub URL parsing", false, ex.ToString()); }

            // 3. GitHub release JSON parsing + latest 404 -> prerelease list fallback + tag lookup
            try
            {
                var rel = new GitHubReleaseInfo { Repo = "octo/sys" };
                GitHubLinkEngine.ParseReleaseJson(ReleaseJson, rel);
                int prefSw = GitHubLinkEngine.PreferredAssetIndex(rel.Assets, true);
                var calls = new List<string>();
                GitHubLinkEngine.HttpGetHook = url =>
                {
                    calls.Add(url);
                    if (url.EndsWith("/releases/latest")) throw new GitHubHttpException(404);
                    if (url.Contains("/releases?per_page=1")) return "[" + ReleaseJson.Replace("\"prerelease\":false", "\"prerelease\":true") + "]";
                    if (url.Contains("/releases/tags/v2.1.0")) return ReleaseJson;
                    throw new GitHubHttpException(404);
                };
                var fb = GitHubLinkEngine.FetchRelease(GitHubLinkEngine.ParseGitHubUrl("https://github.com/octo/sys"));
                int callsAfterFb = calls.Count;
                var tg = GitHubLinkEngine.FetchRelease(GitHubLinkEngine.ParseGitHubUrl("https://github.com/octo/sys/releases/tag/v2.1.0"));
                GitHubLinkEngine.HttpGetHook = null;
                bool ok = rel.Tag == "v2.1.0" && rel.Name == "Sysmodule v2.1.0" && rel.Author == "octo"
                    && rel.Assets.Count == 3 && rel.Assets[1].Name == "sysmodule.zip" && rel.Assets[1].Size == 204800
                    && rel.Assets[1].DownloadUrl.EndsWith("/sysmodule.zip") && rel.Body.Contains("Line one\nLine two \"quoted\"")
                    && prefSw == 1
                    && fb.Ok && fb.Prerelease && fb.Assets.Count == 3 && callsAfterFb == 2 && calls[1].EndsWith("/releases?per_page=1")
                    && tg.Ok && tg.Tag == "v2.1.0" && calls[2].EndsWith("/releases/tags/v2.1.0");
                check("3. GitHub release metadata (name, tag, author, notes, assets + sizes), .zip preferred, /latest 404 falls back to prereleases, tag lookup", ok,
                    "tag=" + rel.Tag + " author=" + rel.Author + " assets=" + rel.Assets.Count + " pref=" + prefSw + " fb=" + fb.Ok + "/" + fb.Prerelease + " calls=" + string.Join(" | ", calls.ToArray()));
            }
            catch (Exception ex) { GitHubLinkEngine.HttpGetHook = null; check("3. GitHub release metadata", false, ex.ToString()); }

            // 4. Sysmodule classification
            SwitchPackageAnalysis aSys = null;
            try
            {
                string d = Path.Combine(workDir, "sys_dl");
                string staged = Path.Combine(d, "extracted");
                string zip = Path.Combine(d, "sys-tune.zip");
                Directory.CreateDirectory(d);
                using (var za = ZipFile.Open(zip, ZipArchiveMode.Create))
                {
                    Action<string, string> add = (n, t) => { var e = za.CreateEntry(n); using (var w = new StreamWriter(e.Open())) w.Write(t); };
                    add("sys-tune/atmosphere/contents/4200000000000000/exefs.nsp", "NSP");
                    add("sys-tune/atmosphere/contents/4200000000000000/flags/boot2.flag", "");
                    add("sys-tune/atmosphere/contents/4200000000000000/toolbox.json", "{}");
                    add("sys-tune/config/sys-tune/config.ini", "cfg");
                    add("__MACOSX/._sys-tune", "junk");
                    add("sys-tune/../evil.txt", "slip");
                }
                string err;
                bool stagedOk = SwitchLinkEngine.StageDownload(zip, staged, out err);
                aSys = SwitchLinkEngine.Analyze(staged, "sys-tune.zip");
                bool ok = stagedOk && aSys.Kind == SwitchPackageKind.Sysmodule
                    && aSys.SysmoduleTitleIds.Count == 1 && aSys.SysmoduleTitleIds[0] == "4200000000000000"
                    && aSys.AutoBootTitleIds.Contains("4200000000000000")
                    && aSys.Files.Count == 4 && !aSys.Files.Any(f => f.Contains("MACOSX") || f.Contains("evil"))
                    && !aSys.LooksLikeSmash && SwitchLinkEngine.SmashPageSwitchWarning(staged).Length > 0;
                check("4. Switch classification: sysmodule (wrapper folder unwrapped, atmosphere/contents/<tid>/exefs.nsp + boot2.flag, __MACOSX ignored, zip-slip skipped)", ok,
                    "kind=" + aSys.Kind + " tids=" + string.Join(",", aSys.SysmoduleTitleIds.ToArray()) + " boot2=" + string.Join(",", aSys.AutoBootTitleIds.ToArray()) + " files=" + aSys.Files.Count);
            }
            catch (Exception ex) { check("4. Sysmodule classification", false, ex.ToString()); }

            // 5. SD-root pack, overlay, homebrew classification
            try
            {
                string sd = Path.Combine(workDir, "sdroot_pkg");
                W(sd, "bootloader/payloads/TegraExplorer.bin", "BIN");
                W(sd, "bootloader/hekate_ipl.ini", "ini");
                var aSd = SwitchLinkEngine.Analyze(sd, "TegraExplorer.zip");

                string ov = Path.Combine(workDir, "ovl_pkg");
                W(ov, "ovlEdiZon.ovl", "OVL");
                var aOv = SwitchLinkEngine.Analyze(ov, "ovlEdiZon.ovl");
                string ov2 = Path.Combine(workDir, "ovl_pkg2");
                W(ov2, "Status-Monitor-Overlay/Status-Monitor-Overlay.ovl", "OVL");
                W(ov2, "Status-Monitor-Overlay/README.md", "readme");
                var aOv2 = SwitchLinkEngine.Analyze(ov2, "Status-Monitor-Overlay.zip");

                string hb = Path.Combine(workDir, "hb_pkg");
                W(hb, "JKSV.nro", "NRO");
                var aHb = SwitchLinkEngine.Analyze(hb, "JKSV.nro");
                string hb2 = Path.Combine(workDir, "hb_pkg2");
                W(hb2, "NX-Shell/NX-Shell.nro", "NRO");
                W(hb2, "NX-Shell/config.json", "{}");
                var aHb2 = SwitchLinkEngine.Analyze(hb2, "NX-Shell.zip");

                bool ok = aSd.Kind == SwitchPackageKind.SdRootPack
                    && aOv.Kind == SwitchPackageKind.Overlay && aOv2.Kind == SwitchPackageKind.Overlay
                    && aHb.Kind == SwitchPackageKind.HomebrewApp && !aHb.LooksLikeSmash
                    && aHb2.Kind == SwitchPackageKind.HomebrewApp && aHb2.SuggestedName == "NX-Shell";
                check("5. Switch classification: SD-root pack (bootloader/), standalone .ovl overlay, wrapped .ovl archive, standalone & wrapped .nro homebrew app", ok,
                    "sd=" + aSd.Kind + " ov=" + aOv.Kind + " ov2=" + aOv2.Kind + " hb=" + aHb.Kind + " hb2=" + aHb2.Kind + "/" + aHb2.SuggestedName);
            }
            catch (Exception ex) { check("5. SD-root/overlay/homebrew classification", false, ex.ToString()); }

            // 6. Routing + FAT32 sanitization
            try
            {
                string ov = Path.Combine(workDir, "ovl_pkg");
                var aOv = SwitchLinkEngine.Analyze(ov, "ovlEdiZon.ovl");
                var pOv = SwitchLinkEngine.BuildPlan(aOv, "", false, false);
                string hb = Path.Combine(workDir, "hb_pkg");
                var aHb = SwitchLinkEngine.Analyze(hb, "JKSV.nro");
                var pHb = SwitchLinkEngine.BuildPlan(aHb, "JKSV", false, false);
                var pHbFlat = SwitchLinkEngine.BuildPlan(aHb, "JKSV", true, false);
                var pHbBad = SwitchLinkEngine.BuildPlan(aHb, "My:App?<1>", false, false);
                string hb2 = Path.Combine(workDir, "hb_pkg2");
                var aHb2 = SwitchLinkEngine.Analyze(hb2, "NX-Shell.zip");
                var pHb2 = SwitchLinkEngine.BuildPlan(aHb2, "NX-Shell", false, false);
                var pSys = SwitchLinkEngine.BuildPlan(aSys, "", false, false);
                string s1 = SwitchLinkEngine.SanitizeFat32Name("CON", "x");
                string s2 = SwitchLinkEngine.SanitizeFat32Name("a/b\\c|d", "x");
                string s3 = SwitchLinkEngine.SanitizeFat32Name("  ...  ", "Homebrew");
                bool ok = pOv.Count == 1 && pOv[0].RemoteRel == "switch/.overlays/ovlEdiZon.ovl"
                    && pHb.Count == 1 && pHb[0].RemoteRel == "switch/JKSV/JKSV.nro"
                    && pHbFlat.Count == 1 && pHbFlat[0].RemoteRel == "switch/JKSV.nro"
                    && pHbBad.Count == 1 && pHbBad[0].RemoteRel == "switch/My_App_1/JKSV.nro"
                    && pHb2.Count == 2 && pHb2.Any(x => x.RemoteRel == "switch/NX-Shell/NX-Shell.nro") && pHb2.Any(x => x.RemoteRel == "switch/NX-Shell/config.json")
                    && pSys.Count == 4 && pSys.Any(x => x.RemoteRel == "atmosphere/contents/4200000000000000/exefs.nsp") && pSys.Any(x => x.RemoteRel == "config/sys-tune/config.ini")
                    && s1 == "CON_app" && s2 == "a_b_c_d" && s3 == "Homebrew";
                check("6. Routing: .ovl -> sd:/switch/.overlays/, .nro -> sd:/switch/<folder>/ (or flat sd:/switch/), assets kept, sysmodule exact SD paths, FAT32 sanitization", ok,
                    "ov=" + (pOv.Count > 0 ? pOv[0].RemoteRel : "-") + " hb=" + (pHb.Count > 0 ? pHb[0].RemoteRel : "-") + " flat=" + (pHbFlat.Count > 0 ? pHbFlat[0].RemoteRel : "-")
                    + " bad=" + (pHbBad.Count > 0 ? pHbBad[0].RemoteRel : "-") + " hb2=" + string.Join(",", pHb2.Select(x => x.RemoteRel).ToArray()) + " s=" + s1 + "/" + s2 + "/" + s3);
            }
            catch (Exception ex) { check("6. Routing", false, ex.ToString()); }

            // 7. Cross-page warnings
            try
            {
                string sm = Path.Combine(workDir, "smash_arc_pkg");
                W(sm, "CyberMario/fighter/mario/model/body/c03/x.numdlb", "M");
                W(sm, "CyberMario/ui/replace/chara/chara_2/chara_2_mario_03.bntx", "U");
                var aSm = SwitchLinkEngine.Analyze(sm, "CyberMario.zip");
                string sp = Path.Combine(workDir, "smash_plugin_pkg");
                W(sp, "libexample_plugin.nro", "NRO");
                var aSp = SwitchLinkEngine.Analyze(sp, "libexample_plugin.nro");
                var pSp = SwitchLinkEngine.BuildPlan(aSp, "", false, true);
                var pSm = SwitchLinkEngine.BuildPlan(aSm, "CyberMario", false, true);

                string sys = Path.Combine(workDir, "sys_dl", "extracted");
                string wSys = SwitchLinkEngine.SmashPageSwitchWarning(sys);
                string ov = Path.Combine(workDir, "ovl_pkg");
                string wOv = SwitchLinkEngine.SmashPageSwitchWarning(ov);
                string smashOk = Path.Combine(workDir, "smash_ok_pkg");
                W(smashOk, "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libarcropolis.nro", "NRO");
                string wSmashOk = SwitchLinkEngine.SmashPageSwitchWarning(smashOk);
                string arcOk = Path.Combine(workDir, "smash_arc_pkg");
                string wArc = SwitchLinkEngine.SmashPageSwitchWarning(arcOk);

                bool ok = aSm.LooksLikeSmash && aSm.Kind == SwitchPackageKind.SmashMod
                    && aSp.LooksLikeSmash
                    && pSp.Count == 1 && pSp[0].RemoteRel == ModLinkEngine.SkylinePluginsRelPath + "/libexample_plugin.nro"
                    && pSm.Count == 2 && pSm.All(x => x.RemoteRel.StartsWith("ultimate/mods/CyberMario/"))
                    && wSys.Length > 0 && wOv.Contains(".ovl") && wSmashOk.Length == 0 && wArc.Length == 0;
                check("7. Cross-page warnings: Smash ARCropolis mod / lib*.nro plugin on Switch page; Switch sysmodule / .ovl on Smash page (Smash title id & ARCropolis mods not flagged)", ok,
                    "arc=" + aSm.LooksLikeSmash + " plug=" + aSp.LooksLikeSmash + " pSp=" + (pSp.Count > 0 ? pSp[0].RemoteRel : "-") + " wSys=" + (wSys.Length > 0) + " wOv=" + (wOv.Length > 0) + " wSmashOk='" + wSmashOk + "' wArc='" + wArc + "'");
            }
            catch (Exception ex) { check("7. Cross-page warnings", false, ex.ToString()); }

            // 8. Smash standalone .nro direct plugin + Switch installs to dummy SD (backup, verify, heartbeat refusal)
            try
            {
                string plugDir = Path.Combine(workDir, "smash_direct_nro");
                string dl = Path.Combine(plugDir, "download", "libstandalone_plugin.nro");
                Directory.CreateDirectory(Path.GetDirectoryName(dl));
                File.WriteAllText(dl, "STANDALONE_NRO");
                string ext = Path.Combine(plugDir, "extracted");
                string err;
                SwitchLinkEngine.StageDownload(dl, ext, out err);
                string root = ModLinkEngine.FindModRoot(ext);
                var an = ModLinkEngine.AnalyzeMod(root);

                string sdRoot = Path.Combine(workDir, "dummy_sd_v146");
                Directory.CreateDirectory(sdRoot);
                var target = new SdPushTarget(sdRoot);
                ModLinkEngine.HeartbeatCheckHook = t => 0;
                SwitchLinkEngine.HeartbeatCheckHook = t => 0;
                var rPlug = ModLinkEngine.InstallStagedMod(root, "", an.IsPureSkylinePlugin, target, null);

                // pre-existing overlay gets backed up before overwrite
                W(sdRoot, "switch/.overlays/ovlEdiZon.ovl", "OLD_OVL");
                string ov = Path.Combine(workDir, "ovl_pkg");
                var aOv = SwitchLinkEngine.Analyze(ov, "ovlEdiZon.ovl");
                var rOv = SwitchLinkEngine.InstallPlan(aOv.Root, SwitchLinkEngine.BuildPlan(aOv, "", false, false), target, "overlay", null);
                var rSys = SwitchLinkEngine.InstallPlan(aSys.Root, SwitchLinkEngine.BuildPlan(aSys, "", false, false), target, "sysmodule", null);
                string hb = Path.Combine(workDir, "hb_pkg");
                var aHb = SwitchLinkEngine.Analyze(hb, "JKSV.nro");
                var rHb = SwitchLinkEngine.InstallPlan(aHb.Root, SwitchLinkEngine.BuildPlan(aHb, "JKSV", false, false), target, "homebrew", null);

                SwitchLinkEngine.HeartbeatCheckHook = t => 1;
                W(hb, "other.nro", "X");
                var rRef = SwitchLinkEngine.InstallPlan(aHb.Root, SwitchLinkEngine.BuildPlan(aHb, "Refused", true, false), target, "homebrew", null);
                SwitchLinkEngine.HeartbeatCheckHook = null;
                ModLinkEngine.HeartbeatCheckHook = null;

                bool backupHasOld = Directory.Exists(BackupManager.Root) && Directory.GetFiles(BackupManager.Root, "*", SearchOption.AllDirectories)
                    .Any(f => { try { return File.ReadAllText(f) == "OLD_OVL"; } catch { return false; } });

                bool ok = an.IsPureSkylinePlugin && rPlug.Ok
                    && R(sdRoot, ModLinkEngine.SkylinePluginsRelPath + "/libstandalone_plugin.nro") == "STANDALONE_NRO"
                    && rOv.Ok && R(sdRoot, "switch/.overlays/ovlEdiZon.ovl") == "OVL" && backupHasOld
                    && rSys.Ok && rSys.VerifiedFiles == 4 && R(sdRoot, "atmosphere/contents/4200000000000000/exefs.nsp") == "NSP"
                    && E(sdRoot, "atmosphere/contents/4200000000000000/flags/boot2.flag")
                    && rHb.Ok && R(sdRoot, "switch/JKSV/JKSV.nro") == "NRO"
                    && rRef.Refused && !E(sdRoot, "switch/other.nro");
                check("8. Smash standalone .nro direct plugin -> skyline/plugins/; Switch .ovl/sysmodule/homebrew SD installs with pre-overwrite backup, size verify & heartbeat refusal", ok,
                    "pure=" + an.IsPureSkylinePlugin + " plug=" + rPlug.Ok + " ov=" + rOv.Ok + " backup=" + backupHasOld + " sys=" + rSys.Ok + "/" + rSys.VerifiedFiles + " hb=" + rHb.Ok + " refused=" + rRef.Refused);
            }
            catch (Exception ex) { SwitchLinkEngine.HeartbeatCheckHook = null; ModLinkEngine.HeartbeatCheckHook = null; check("8. Installs", false, ex.ToString()); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v146_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
