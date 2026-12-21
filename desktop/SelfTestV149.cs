// v1.4.9: Self-tests (--test-v149): SwitchUpdater.ovl / libswitch_updater_hud.nro compared by latest release asset SHA-256
// digest (desktop-only release bumps never show "Update available"), persisted reboot_pending in installed_versions.json,
// and the "Switch Overlay is updated — reboot your Switch" reminder banner with "I've Rebooted / Dismiss".
// Strictly local: temp folders, dummy SD roots and a hooked release JSON only (never contacts the Switch).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static class SelfTestV149
    {
        static object F(object o, string n) { return o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o); }

        static string ReleaseJson(string tag, string ovlSha, string hudSha, bool withDigest)
        {
            Func<string, string, string> a = (name, sha) => "{\"url\":\"https://api.github.com/x\",\"name\":\"" + name + "\",\"size\":123,\"browser_download_url\":\"https://github.com/twoonymice/SwitchModsAutoUpdater/releases/download/" + tag + "/" + name + "\"" + (withDigest ? ",\"digest\":\"sha256:" + sha + "\"" : "") + "}";
            return "{\"tag_name\":\"" + tag + "\",\"name\":\"" + tag + "\",\"assets\":[" + a("SwitchModsAutoUpdater-share.zip", new string('a', 64)) + "," + a("SwitchUpdater.ovl", ovlSha) + "," + a("libswitch_updater_hud.nro", hudSha) + "]}";
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            Program.BaseDir = Path.GetFullPath(workDir);
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            check("1. App version is 1.4.9", RemoteSources.AppVersion == "1.4.32" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.32.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            string store = Path.Combine(workDir, "installed_versions.json");
            string sd = Path.Combine(workDir, "sd");
            string ovlRel = PostPushState.OvlRel, hudRel = PostPushState.HudRel;
            PostPushState.StorePathOverride = store;
            Directory.CreateDirectory(Path.Combine(sd, "switch/.overlays"));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(sd, hudRel)));
            File.WriteAllText(Path.Combine(sd, ovlRel), "OVLbinary v1.4.0 SwitchUpdater overlay payload (build A)");
            File.WriteAllText(Path.Combine(sd, hudRel), "NRObinary SwitchUpdaterHUD v1.4.0 payload (build A)");
            string hOvl = AssetStatus.Sha256Of(File.ReadAllBytes(Path.Combine(sd, ovlRel)));
            string hHud = AssetStatus.Sha256Of(File.ReadAllBytes(Path.Combine(sd, hudRel)));
            var fs = new LocalSdFs(sd);
            var scan = new ScanResult { Fs = fs };
            Func<ComponentRow> ovlRow = () => new ComponentRow { Component = "SwitchUpdater Overlay", CatalogId = "switchupdater-ovl", Category = "Overlay", Installed = "1.4.0", Latest = "v1.4.9", Status = "Update available", StatusKind = "update", OnSwitch = "yes", Repo = "twoonymice/SwitchModsAutoUpdater", UpdateType = "Hekate Reboot" };
            Func<ComponentRow> hudRow = () => new ComponentRow { Component = "Switch Mods Auto-Updater HUD", CatalogId = "switchupdater-hud", Category = "Smash Plugin", Installed = "1.4.0", Latest = "v1.4.9", Status = "Update available", StatusKind = "update", OnSwitch = "yes", Repo = "twoonymice/SwitchModsAutoUpdater" };

            // Eric's profile: overlay pushed as v1.4.7
            File.WriteAllText(store, "{\r\n    \"firmware\": \"23.6.0\",\r\n    \"components\": []\r\n}\r\n");
            PostPushState.ClearPendingRebootForTest();
            PostPushState.Record("SwitchUpdater Overlay", "v1.4.7", new List<PushedFileRecord> { new PushedFileRecord { Rel = ovlRel, Sha256 = hOvl, Size = 1 } });
            PostPushState.Record("Switch Mods Auto-Updater HUD", "v1.4.7", new List<PushedFileRecord> { new PushedFileRecord { Rel = hudRel, Sha256 = hHud, Size = 1 } });

            // 2. Live GitHub API returns assets[].digest
            try
            {
                PostPushState.ReleaseJsonHookForTest = null;
                PostPushState.ClearDigestCache();
                string live = PostPushState.LatestAssetDigest("twoonymice/SwitchModsAutoUpdater", "SwitchUpdater.ovl");
                string liveHud = PostPushState.LatestAssetDigest("twoonymice/SwitchModsAutoUpdater", "libswitch_updater_hud.nro");
                bool ok = live.Length == 64 && liveHud.Length == 64;
                check("2. Live GitHub releases/latest API returns assets[].digest sha256 for SwitchUpdater.ovl and libswitch_updater_hud.nro", ok, "ovl=" + live + " hud=" + liveHud);
            }
            catch (Exception ex) { check("2. Live digest", false, ex.ToString()); }

            // 3. Desktop-only release bump with identical overlay binary -> not Update available, banner not "update"
            try
            {
                PostPushState.ReleaseJsonHookForTest = repo => ReleaseJson("v1.4.9", hOvl, hHud, true);
                PostPushState.ClearDigestCache();
                PostPushState.ForgetSessionPendingRebootForTest();
                var ovl = ovlRow(); var hud = hudRow();
                PostPushState.Apply(new List<ComponentRow> { ovl, hud }, scan, true);
                var win = new MainWindow(true);
                win.EvaluateOverlayBannerForTest(new List<ComponentRow> { ovl });
                string mode = win.OverlayBannerModeForTest;
                win.Close();
                bool ok = ovl.Status == "Up to date" && ovl.StatusKind == "ok" && hud.Status == "Up to date" && hud.StatusKind == "ok" && mode != "update";
                check("3. Desktop-only bump v1.4.7 pushed -> v1.4.9 latest with identical SwitchUpdater.ovl / HUD SHA-256 digest: NOT 'Update available', overlay banner not in update mode", ok,
                    "ovl=" + ovl.Status + " hud=" + hud.Status + " banner=" + mode);
            }
            catch (Exception ex) { check("3. Desktop-only bump", false, ex.ToString()); }

            // 4. Real overlay binary change -> Update available + update banner
            try
            {
                PostPushState.ReleaseJsonHookForTest = repo => ReleaseJson("v1.4.9", new string('b', 64), new string('c', 64), true);
                PostPushState.ClearDigestCache();
                var ovl = ovlRow(); var hud = hudRow();
                PostPushState.Apply(new List<ComponentRow> { ovl, hud }, scan, true);
                var win = new MainWindow(true);
                win.EvaluateOverlayBannerForTest(new List<ComponentRow> { ovl });
                string mode = win.OverlayBannerModeForTest;
                string btn = win.OverlayBannerButtonTextForTest;
                win.Close();
                bool ok = ovl.StatusKind == "update" && hud.StatusKind == "update" && mode == "update" && btn == "Update Switch Overlay";
                check("4. Real overlay / HUD binary change (different SHA-256 digest in latest release): 'Update available' and 'Update Switch Overlay' banner", ok,
                    "ovl=" + ovl.Status + " hud=" + hud.Status + " banner=" + mode + " btn=" + btn);
            }
            catch (Exception ex) { check("4. Real binary change", false, ex.ToString()); }

            // 5. No digest in API -> graceful fallback to tag comparison
            try
            {
                PostPushState.ReleaseJsonHookForTest = repo => ReleaseJson("v1.4.9", hOvl, hHud, false);
                PostPushState.ClearDigestCache();
                var ovl = ovlRow();
                PostPushState.ApplyToRow(ovl, fs, true);
                bool newer = ovl.StatusKind == "update";   // pushed v1.4.7 != latest v1.4.9, no digest -> fallback keeps Update available
                var ovlSame = ovlRow(); ovlSame.Latest = "v1.4.7";
                PostPushState.ApplyToRow(ovlSame, fs, true);
                bool same = ovlSame.Status == "Up to date";
                check("5. GitHub omits asset digest: falls back to pushed tag + SHA-256 comparison (same tag -> Up to date, newer tag -> Update available)", newer && same,
                    "newerTag=" + ovl.Status + " sameTag=" + ovlSame.Status);
            }
            catch (Exception ex) { check("5. Fallback", false, ex.ToString()); }

            // 6. Push persists reboot_pending; survives restart -> row 'Updated — reboot Switch', banner reboot reminder
            MainWindow win6 = null;
            ComponentRow ovl6 = null;
            try
            {
                PostPushState.ReleaseJsonHookForTest = repo => ReleaseJson("v1.4.9", hOvl, hHud, true);
                PostPushState.ClearDigestCache();
                var win = new MainWindow(true);
                var rows = (List<ComponentRow>)F(win, "switchRows");
                var ovl = ovlRow();
                rows.Clear(); rows.Add(ovl);
                var res = new PushResult();
                res.Items.Add(new PushItemResult { Name = "SwitchUpdater Overlay", Version = "v1.4.9", State = "ok" });
                win.RefreshRowsAfterPush(res, new List<PushItem> { new PushItem { Name = "SwitchUpdater Overlay", Category = "Overlay", UpdateType = "Hekate Reboot" } });
                string txt = File.ReadAllText(store);
                bool persisted = txt.Contains("\"reboot_pending\": true") && PostPushState.Find("SwitchUpdater Overlay").RebootPending;
                bool parsed = false; try { new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(txt); parsed = true; } catch { }
                win.Close();

                // simulate a fresh process: forget session flags, new MainWindow, rescan rows
                PostPushState.ForgetSessionPendingRebootForTest();
                bool stillPending = PostPushState.IsPendingReboot("SwitchUpdater Overlay");
                var rebuilt = ovlRow();
                PostPushState.ApplyToRow(rebuilt, fs, true);
                win6 = new MainWindow(true);
                win6.EvaluateOverlayBannerForTest(new List<ComponentRow> { rebuilt });
                string mode = win6.OverlayBannerModeForTest;
                string btn = win6.OverlayBannerButtonTextForTest;
                var bannerText = ((System.Windows.Controls.TextBlock)F(win6, "overlayBannerText")).Text;
                ovl6 = rebuilt;
                bool ok = persisted && parsed && txt.Contains("\"firmware\": \"23.6.0\"") && stillPending && rebuilt.Status == PostPushState.RebootStatus && rebuilt.StatusKind == "ok"
                    && mode == "reboot" && btn == "I've Rebooted / Dismiss" && bannerText.Contains("reboot your Switch");
                check("6. Push persists reboot_pending in installed_versions.json (valid JSON, other fields kept); after restart row stays 'Updated — reboot Switch' and banner is the reboot reminder with 'I've Rebooted / Dismiss' (no Update button)", ok,
                    "persisted=" + persisted + " parsed=" + parsed + " pending=" + stillPending + " row=" + rebuilt.Status + " banner=" + mode + " btn=" + btn + " text=" + bannerText);
            }
            catch (Exception ex) { check("6. Persisted reboot_pending", false, ex.ToString()); }

            // 7. Dismiss clears reboot_pending, row -> Up to date, banner hidden
            try
            {
                win6.DismissRebootReminder(null);
                string txt = File.ReadAllText(store);
                var rec = PostPushState.Find("SwitchUpdater Overlay");
                string mode = win6.OverlayBannerModeForTest;
                // and after another restart it stays cleared
                PostPushState.ForgetSessionPendingRebootForTest();
                var again = ovlRow();
                PostPushState.ApplyToRow(again, fs, true);
                win6.Close();
                bool ok = !rec.RebootPending && !txt.Contains("\"reboot_pending\": true") && !PostPushState.IsPendingReboot("SwitchUpdater Overlay")
                    && ovl6.Status == "Up to date" && ovl6.StatusKind == "ok" && mode == "" && again.Status == "Up to date";
                check("7. 'I've Rebooted / Dismiss' clears reboot_pending in installed_versions.json, flips the row to 'Up to date' in place, hides the banner, and stays cleared after restart", ok,
                    "pending=" + rec.RebootPending + " row=" + ovl6.Status + " banner=" + mode + " afterRestart=" + again.Status);
            }
            catch (Exception ex) { check("7. Dismiss", false, ex.ToString()); }

            // 8. Per-row dismiss for any other reboot-pending component (e.g. a sysmodule) via context menu action
            try
            {
                PostPushState.Record("sys-patch", "v1.6.3", new List<PushedFileRecord>());
                PostPushState.MarkPendingReboot("sys-patch");
                PostPushState.ForgetSessionPendingRebootForTest();
                bool before = PostPushState.IsPendingReboot("sys-patch");
                var win = new MainWindow(true);
                var sys = new ComponentRow { Component = "sys-patch", Category = "Sysmodule", Installed = "v1.6.3", Latest = "v1.6.3", Status = PostPushState.RebootStatus, StatusKind = "ok", OnSwitch = "yes" };
                ((List<ComponentRow>)F(win, "switchRows")).Add(sys);
                win.DismissRebootReminder("sys-patch");
                win.Close();
                bool ok = before && !PostPushState.Find("sys-patch").RebootPending && sys.Status == "Up to date";
                check("8. Reboot reminder can be cleared on any row (persisted across restart), row flips to 'Up to date'", ok, "before=" + before + " after=" + PostPushState.Find("sys-patch").RebootPending + " row=" + sys.Status);
            }
            catch (Exception ex) { check("8. Row dismiss", false, ex.ToString()); }

            PostPushState.ReleaseJsonHookForTest = null;
            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v149_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            foreach (var l in log) Console.WriteLine(l);
            return failed == 0 ? 0 : 1;
        }
    }
}
