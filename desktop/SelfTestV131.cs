// v1.3.1: CLI self-test (--test-v131). Dummy SD folders, 127.0.0.1 loopback FTP and %TEMP% only. Never touches a real Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class SelfTestV131
    {
        static void W(string root, string rel, string content)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content, new UTF8Encoding(false));
        }
        static string R(string root, string rel) { string f = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)); return File.Exists(f) ? File.ReadAllText(f) : null; }

        static void Full(string root)
        {
            W(root, "atmosphere/package3", "Atmosphere v1.12.0");
            W(root, "bootloader/hekate_ipl.ini", "[config]\nautoboot=1\n");
            W(root, "bootloader/update.bin", "hekate");
            W(root, "atmosphere/contents/420000000000000B/exefs.nsp", "sys-patch");
            W(root, "atmosphere/contents/420000000000011B/exefs.nsp", "ftpsrv");
            W(root, "atmosphere/contents/420000000007E51A/exefs.nsp", "nx-ovlloader");
            W(root, "switch/.overlays/ovlmenu.ovl", "Ultrahand");
            W(root, "switch/.overlays/SwitchUpdater.ovl", "SwitchUpdater");
            W(root, "config/ftpsrv/config.ini", "dummy");
        }

        static Dictionary<string, string> FakeStages(string work)
        {
            var d = new Dictionary<string, string>();
            Action<string, string, string> add = (id, rel, content) =>
            {
                string dir = Path.Combine(work, "fake_" + id);
                W(dir, rel, content);
                d[id] = dir;
            };
            add("atmosphere", "atmosphere/package3", "NEW atmosphere");
            add("hekate", "bootloader/update.bin", "NEW hekate");
            W(d["hekate"], "bootloader/hekate_ipl.ini", "RELEASE DEFAULT INI - must not overwrite");
            add("sys-patch", "atmosphere/contents/420000000000000B/exefs.nsp", "NEW sys-patch");
            add("ftpsrv", "atmosphere/contents/420000000000011B/exefs.nsp", "NEW ftpsrv");
            W(d["ftpsrv"], "config/ftpsrv/config.ini", "RELEASE CONFIG - must not overwrite");
            add("nx-ovlloader", "atmosphere/contents/420000000007E51A/exefs.nsp", "NEW nx-ovlloader");
            add("ultrahand", "switch/.overlays/ovlmenu.ovl", "NEW ultrahand");
            add("switchupdater-ovl", "switch/.overlays/SwitchUpdater.ovl", "NEW switchupdater");
            return d;
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            BackupManager.RootOverride = Path.Combine(workDir, "backups");
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };
            var stages = FakeStages(workDir);

            // 1a blank
            try
            {
                string blank = Path.Combine(workDir, "blank_sd"); Directory.CreateDirectory(blank);
                var det = StarterEssentials.Detect(new SdPushTarget(blank));
                bool ok = det.Count == 7 && det.All(e => !e.Installed && e.PreChecked);
                var res = StarterEssentials.Install(new SdPushTarget(blank), det.Where(e => e.PreChecked).ToList(), false, true, null, stages);
                bool wrote = res.Installed.Count == 7 && R(blank, "atmosphere/package3") == "NEW atmosphere" && R(blank, "switch/.overlays/SwitchUpdater.ovl") == "NEW switchupdater" && R(blank, "bootloader/hekate_ipl.ini") != null && !R(blank, "bootloader/hekate_ipl.ini").Contains("RELEASE DEFAULT");
                check("1a. Blank SD: all 7 missing & pre-checked; install writes all 7 + starter hekate_ipl.ini", ok && wrote, "missing=" + det.Count(e => !e.Installed) + ", installed=" + res.Installed.Count);
            }
            catch (Exception ex) { check("1a. Blank SD", false, ex.ToString()); }

            // 1b partial: Atmosphère only
            try
            {
                string part = Path.Combine(workDir, "partial_sd");
                W(part, "atmosphere/package3", "EXISTING atmosphere");
                W(part, "Nintendo/dummy", "stock");
                var det = StarterEssentials.Detect(new SdPushTarget(part));
                var atmo = det.First(e => e.Id == "atmosphere");
                bool detOk = atmo.Installed && !atmo.PreChecked && det.Where(e => e.Id != "atmosphere").All(e => !e.Installed && e.PreChecked);
                var res = StarterEssentials.Install(new SdPushTarget(part), det.Where(e => e.PreChecked).ToList(), false, false, null, stages);
                bool kept = R(part, "atmosphere/package3") == "EXISTING atmosphere";
                bool rest = R(part, "bootloader/update.bin") == "NEW hekate" && R(part, "switch/.overlays/ovlmenu.ovl") == "NEW ultrahand";
                check("1b. Partial SD (Atmosphère only): Atmosphère installed & unchecked, rest missing & pre-checked; existing Atmosphère untouched", detOk && kept && rest && res.Installed.Count == 6, "detOk=" + detOk + ", kept=" + kept + ", installed=" + res.Installed.Count);
            }
            catch (Exception ex) { check("1b. Partial SD", false, ex.ToString()); }

            // 1c full + config protection on reinstall
            try
            {
                string full = Path.Combine(workDir, "full_sd"); Full(full);
                var det = StarterEssentials.Detect(new SdPushTarget(full));
                bool ok = det.Count == 7 && det.All(e => e.Installed && !e.PreChecked);
                StarterEssentials.Install(new SdPushTarget(full), det, false, true, null, stages);   // manual reinstall of all
                bool prot = R(full, "bootloader/hekate_ipl.ini") == "[config]\nautoboot=1\n" && R(full, "config/ftpsrv/config.ini") == "dummy";
                check("1c. Fully-modded SD: all 7 installed & unchecked; reinstall preserves hekate_ipl.ini and ftpsrv config", ok && prot, "installed=" + det.Count(e => e.Installed) + ", protected=" + prot);
            }
            catch (Exception ex) { check("1c. Full SD", false, ex.ToString()); }

            // 2 backups + restore, SD and loopback FTP
            string ftpRoot = Path.Combine(workDir, "ftp_sd"); Full(ftpRoot);
            using (var srv = new LoopbackFtpServer(ftpRoot))
            {
                var cred = new NetworkCredential("test", "test");
                var targets = new List<KeyValuePair<string, IPushTarget>> {
                    new KeyValuePair<string, IPushTarget>("dummy SD", new SdPushTarget(Path.Combine(workDir, "full_sd"))),
                    new KeyValuePair<string, IPushTarget>("loopback FTP 127.0.0.1:" + srv.Port, new FtpPushTarget(new FtpFs("127.0.0.1", srv.Port, cred), cred)) };
                string sdRoot = Path.Combine(workDir, "full_sd");
                W(sdRoot, "switch/jksv/JKSV.nro", "ORIGINAL jksv");
                W(ftpRoot, "switch/jksv/JKSV.nro", "ORIGINAL jksv");
                foreach (var kv in targets)
                {
                    try
                    {
                        string root = kv.Key.StartsWith("dummy") ? sdRoot : ftpRoot;
                        // overwrite via starter reinstall of nx? use direct Put path through uninstall + update
                        var before = BackupManager.List().Select(x => x.Name).ToList();
                        var req = new UninstallRequest { Name = "JKSV" }; req.TargetPaths.Add("switch/jksv/JKSV.nro");
                        var ur = UninstallEngine.Run(req, kv.Value, null);
                        var snaps = BackupManager.List().Where(x => !before.Contains(x.Name)).ToList();
                        bool deleted = R(root, "switch/jksv/JKSV.nro") == null;
                        bool backed = snaps.Count == 1 && File.Exists(Path.Combine(snaps[0].Dir, "switch", "jksv", "JKSV.nro")) && File.ReadAllText(Path.Combine(snaps[0].Dir, "switch", "jksv", "JKSV.nro")) == "ORIGINAL jksv" && File.Exists(Path.Combine(snaps[0].Dir, "manifest.txt"));
                        BackupManager.RestoreResult rr = snaps.Count == 1 ? BackupManager.Restore(snaps[0].Dir, kv.Value, null) : null;
                        bool restored = R(root, "switch/jksv/JKSV.nro") == "ORIGINAL jksv";
                        check("2. Backup on uninstall + byte-for-byte restore (" + kv.Key + ")", ur.Ok && deleted && backed && restored, "deleted=" + deleted + ", backed=" + backed + ", restored=" + restored + (rr != null ? ", " + rr.Message : ""));
                    }
                    catch (Exception ex) { check("2. Backup/restore " + kv.Key, false, ex.ToString()); }
                }

                // 3 preflight
                try
                {
                    var good = Preflight.Run(new SdPushTarget(sdRoot), 1024, "", true);
                    var none = Preflight.Run(null, 0, "", false);
                    string hbRoot = Path.Combine(workDir, "hb_sd"); Full(hbRoot);
                    string hbFile = Path.Combine(hbRoot, "ultimate", "autoupdater", "smash_heartbeat.txt");
                    Directory.CreateDirectory(Path.GetDirectoryName(hbFile));
                    bool stop = false;
                    var th = new System.Threading.Thread(() => { int n = 0; while (!stop) { try { File.WriteAllText(hbFile, "t" + (n++)); } catch { } System.Threading.Thread.Sleep(400); } }) { IsBackground = true };
                    th.Start(); System.Threading.Thread.Sleep(500);
                    var hb = Preflight.Run(new SdPushTarget(hbRoot), 0, "", true);
                    stop = true; th.Join(2000);
                    bool goodOk = !good.Blocked && good.Items.Any(i => i.Name == "Target Reachable & Writable" && i.Level == "ok") && good.Items.Any(i => i.Name == "Smash Heartbeat Guard" && i.Level == "ok") && good.Items.Any(i => i.Name == "Personal Config Protection");
                    bool noneBad = none.Blocked;
                    bool hbBad = hb.Blocked && hb.Items.Any(i => i.Name == "Smash Heartbeat Guard" && i.Level == "bad");
                    check("3. Pre-Flight: passes healthy target, blocks unreachable target and active Smash heartbeat", goodOk && noneBad && hbBad, "good=" + goodOk + ", unreachableBlocked=" + noneBad + ", heartbeatBlocked=" + hbBad);
                }
                catch (Exception ex) { check("3. Pre-Flight", false, ex.ToString()); }
            }

            // 4 overlay banner
            try
            {
                var win = new MainWindow(true);
                var missing = new List<ComponentRow> { new ComponentRow { Component = "Atmosphère", Category = "CFW", StatusKind = "ok" } };
                win.EvaluateOverlayBannerForTest(missing);
                string m1 = win.OverlayBannerModeForTest;
                var present = new List<ComponentRow> { new ComponentRow { Component = "SwitchUpdater Overlay", CatalogId = "switchupdater-ovl", Category = "Overlay", StatusKind = "ok", Installed = "1.3.1", OnSwitch = "yes" } };
                win.EvaluateOverlayBannerForTest(present);
                string m2 = win.OverlayBannerModeForTest;
                var old = new List<ComponentRow> { new ComponentRow { Component = "SwitchUpdater Overlay", CatalogId = "switchupdater-ovl", Category = "Overlay", StatusKind = "update", Status = "Update available", Installed = "1.2.0", OnSwitch = "yes" } };
                win.EvaluateOverlayBannerForTest(old);
                string m3 = win.OverlayBannerModeForTest;
                check("4. Overlay suggestion banner: install when missing, hidden when up to date, update when outdated", m1 == "install" && m2 == "" && m3 == "update", "missing=" + m1 + ", present=" + m2 + ", outdated=" + m3);
            }
            catch (Exception ex) { check("4. Overlay banner", false, ex.ToString()); }

            // 5 direct USB / SD card path of the offline bundle
            try
            {
                string usb = Path.Combine(workDir, "usb_sd"); Full(usb);
                W(usb, "switch/.overlays/SwitchUpdater.ovl", "OLD overlay");
                var cat = Catalog.Load();
                var e = cat.First(c => c.Id == "switchupdater-ovl");
                var items = new List<BundleItem> { new BundleItem { Name = e.Name, Category = e.Category, Repo = e.Repo, Asset = "SwitchUpdater.ovl", TargetPath = "switch/.overlays/SwitchUpdater.ovl" } };
                var before = BackupManager.List().Select(x => x.Name).ToList();
                var pr = OfflineBundle.PushDirectToSd(items, usb, null, null);
                var snaps = BackupManager.List().Where(x => !before.Contains(x.Name)).ToList();
                string now = R(usb, "switch/.overlays/SwitchUpdater.ovl");
                bool backed = snaps.Count == 1 && File.ReadAllText(Path.Combine(snaps[0].Dir, "switch", ".overlays", "SwitchUpdater.ovl")) == "OLD overlay";
                bool cfg = R(usb, "bootloader/hekate_ipl.ini") == "[config]\nautoboot=1\n" && R(usb, "config/ftpsrv/config.ini") == "dummy";
                var refused = OfflineBundle.PushDirectToSd(items, "C:\\", null, null);
                check("5. Offline bundle direct USB/SD path writes to dummy SD, backs up replaced file, protects configs, refuses C:\\", pr.Ok && now != "OLD overlay" && backed && cfg && pr.Preflight != null && refused.Blocked, pr.Message + " backed=" + backed + " cfg=" + cfg + " refuseC=" + refused.Blocked);
            }
            catch (Exception ex) { check("5. USB/SD direct path", false, ex.ToString()); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v131_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
