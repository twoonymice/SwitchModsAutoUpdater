// v1.3.0: Automated CLI self-test suite (--test-v130 <workDir>).
// Strictly local: uses dummy SD directories, a 127.0.0.1 loopback FTP server, and %TEMP%. NEVER touches a real Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SwitchAutoUpdater
{
    // Minimal RFC-959 loopback FTP server on 127.0.0.1 for testing FtpFs + FtpPushTarget (LIST, RETR, STOR, SIZE, MKD, DELE, RMD, PASV, CWD, PWD, TYPE, USER, PASS, QUIT).
    public class LoopbackFtpServer : IDisposable
    {
        readonly string root;
        readonly TcpListener listener;
        volatile bool running = true;
        public int Port { get; private set; }

        public LoopbackFtpServer(string rootDir)
        {
            root = Path.GetFullPath(rootDir).TrimEnd('\\', '/');
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var t = new Thread(AcceptLoop) { IsBackground = true };
            t.Start();
        }

        void AcceptLoop()
        {
            while (running)
            {
                try
                {
                    var client = listener.AcceptTcpClient();
                    var th = new Thread(() => HandleClient(client)) { IsBackground = true };
                    th.Start();
                }
                catch { if (!running) break; }
            }
        }

        string Resolve(string cwd, string arg)
        {
            string rel = (arg ?? "").Replace('\\', '/').Trim();
            if (!rel.StartsWith("/")) rel = (cwd.TrimEnd('/') + "/" + rel);
            var parts = new List<string>();
            foreach (var p in rel.Split('/'))
            {
                if (p.Length == 0 || p == ".") continue;
                if (p == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
                else parts.Add(p);
            }
            return Path.Combine(root, string.Join(Path.DirectorySeparatorChar.ToString(), parts.ToArray()));
        }

        void HandleClient(TcpClient ctrl)
        {
            TcpListener dataListener = null;
            string cwd = "/";
            try
            {
                using (ctrl)
                using (var ns = ctrl.GetStream())
                using (var reader = new StreamReader(ns, Encoding.ASCII))
                using (var writer = new StreamWriter(ns, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true })
                {
                    writer.WriteLine("220 Loopback test FTP ready");
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        int sp = line.IndexOf(' ');
                        string cmd = (sp < 0 ? line : line.Substring(0, sp)).ToUpperInvariant();
                        string arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();

                        if (cmd == "USER") writer.WriteLine("331 OK");
                        else if (cmd == "PASS") writer.WriteLine("230 Logged in");
                        else if (cmd == "SYST") writer.WriteLine("215 UNIX Type: L8");
                        else if (cmd == "FEAT") { writer.WriteLine("211-Features:"); writer.WriteLine(" SIZE"); writer.WriteLine("211 End"); }
                        else if (cmd == "OPTS") writer.WriteLine("200 OK");
                        else if (cmd == "TYPE") writer.WriteLine("200 Type set");
                        else if (cmd == "PWD") writer.WriteLine("257 \"" + cwd + "\"");
                        else if (cmd == "CWD")
                        {
                            string p = Resolve(cwd, arg);
                            if (Directory.Exists(p))
                            {
                                string rel = p.Length <= root.Length ? "/" : "/" + p.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
                                cwd = rel;
                                writer.WriteLine("250 OK");
                            }
                            else writer.WriteLine("550 Not found");
                        }
                        else if (cmd == "PASV")
                        {
                            if (dataListener != null) try { dataListener.Stop(); } catch { }
                            dataListener = new TcpListener(IPAddress.Loopback, 0);
                            dataListener.Start();
                            int dp = ((IPEndPoint)dataListener.LocalEndpoint).Port;
                            writer.WriteLine("227 Entering Passive Mode (127,0,0,1," + (dp / 256) + "," + (dp % 256) + ")");
                        }
                        else if (cmd == "LIST")
                        {
                            string p = Resolve(cwd, arg);
                            if (dataListener == null) { writer.WriteLine("425 No PASV"); continue; }
                            writer.WriteLine("150 Opening data");
                            using (var dc = dataListener.AcceptTcpClient())
                            using (var ds = dc.GetStream())
                            using (var dw = new StreamWriter(ds, Encoding.UTF8) { NewLine = "\r\n", AutoFlush = true })
                            {
                                if (Directory.Exists(p))
                                {
                                    foreach (var d in Directory.GetDirectories(p))
                                        dw.WriteLine("drwxr-xr-x 1 user group 0 Jan 01 00:00 " + Path.GetFileName(d));
                                    foreach (var f in Directory.GetFiles(p))
                                        dw.WriteLine("-rw-r--r-- 1 user group " + new FileInfo(f).Length + " Jan 01 00:00 " + Path.GetFileName(f));
                                }
                            }
                            dataListener.Stop(); dataListener = null;
                            writer.WriteLine("226 Transfer complete");
                        }
                        else if (cmd == "RETR")
                        {
                            string p = Resolve(cwd, arg);
                            if (!File.Exists(p) || dataListener == null) { writer.WriteLine("550 Not found"); continue; }
                            writer.WriteLine("150 Opening binary data");
                            using (var dc = dataListener.AcceptTcpClient())
                            using (var ds = dc.GetStream())
                            using (var fs = File.OpenRead(p))
                                fs.CopyTo(ds);
                            dataListener.Stop(); dataListener = null;
                            writer.WriteLine("226 Transfer complete");
                        }
                        else if (cmd == "STOR")
                        {
                            string p = Resolve(cwd, arg);
                            if (dataListener == null) { writer.WriteLine("425 No PASV"); continue; }
                            Directory.CreateDirectory(Path.GetDirectoryName(p));
                            writer.WriteLine("150 Ready to receive");
                            using (var dc = dataListener.AcceptTcpClient())
                            using (var ds = dc.GetStream())
                            using (var fs = File.Create(p))
                                ds.CopyTo(fs);
                            dataListener.Stop(); dataListener = null;
                            writer.WriteLine("226 Transfer complete");
                        }
                        else if (cmd == "SIZE")
                        {
                            string p = Resolve(cwd, arg);
                            if (File.Exists(p)) writer.WriteLine("213 " + new FileInfo(p).Length);
                            else writer.WriteLine("550 Not found");
                        }
                        else if (cmd == "MKD")
                        {
                            string p = Resolve(cwd, arg);
                            Directory.CreateDirectory(p);
                            writer.WriteLine("257 Created");
                        }
                        else if (cmd == "DELE")
                        {
                            string p = Resolve(cwd, arg);
                            if (File.Exists(p)) { File.Delete(p); writer.WriteLine("250 Deleted"); }
                            else writer.WriteLine("550 Not found");
                        }
                        else if (cmd == "RMD")
                        {
                            string p = Resolve(cwd, arg);
                            if (Directory.Exists(p)) { Directory.Delete(p, false); writer.WriteLine("250 Removed"); }
                            else writer.WriteLine("550 Not found");
                        }
                        else if (cmd == "QUIT") { writer.WriteLine("221 Bye"); break; }
                        else writer.WriteLine("502 Not implemented");
                    }
                }
            }
            catch { }
            finally { if (dataListener != null) try { dataListener.Stop(); } catch { } }
        }

        public void Dispose()
        {
            running = false;
            try { listener.Stop(); } catch { }
        }
    }

    public static class SelfTestV130
    {
        static void WriteBytes(string root, string rel, string content)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content, new UTF8Encoding(false));
        }

        static void BuildDummySd(string root)
        {
            WriteBytes(root, "atmosphere/package3", "Atmosphere v1.8.0 dummy binary");
            WriteBytes(root, "atmosphere/contents/420000000000011B/toolbox.json", "{\"name\":\"ftpsrv\",\"version\":\"1.0.0\"}");
            WriteBytes(root, "config/ftpsrv/config.ini", "user=dummy\npass=dummy\n");
            WriteBytes(root, "bootloader/hekate_ipl.ini", "[config]\nautoboot=0\n");
            WriteBytes(root, "switch/.overlays/SwitchUpdater.ovl", "dummy overlay");
            WriteBytes(root, "switch/.overlays/test_remove.ovl", "removable overlay");
            WriteBytes(root, "switch/jksv/JKSV.nro", "dummy nro");
            // Smash items
            string plugDir = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";
            WriteBytes(root, plugDir + "/libmoonydetect.nro", "dummy moony plugin");
            WriteBytes(root, plugDir + "/temporarily disabled/libold_plugin.nro", "disabled plugin");
            WriteBytes(root, "ultimate/moonydetect/geoip.bin", "OLD_GEOIP");
            WriteBytes(root, "ultimate/mods/TestSkin/fighter/mario/model.numdlb", "skin_v1");
            WriteBytes(root, "ultimate/mods/TestSkin/info.toml", "display_name = \"Test Mario Skin\"\nversion = \"1.0.0\"\nurl = \"https://gamebanana.com/mods/57503\"\n");
            WriteBytes(root, "ultimate/mods/test_skin/stage/battlefield/model.bin", "to_be_deleted");
            WriteBytes(root, "ultimate/mods/test_skin/sub/extra.txt", "nested_file");
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            BackupManager.RootOverride = Path.Combine(workDir, "backups");   // keep test backups out of the real backups folder
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                log.Add((ok ? "PASS " : "FAIL ") + name + " — " + detail);
            };

            string sdRoot = Path.Combine(workDir, "dummy_sd");
            string ftpRoot = Path.Combine(workDir, "dummy_ftp_sd");
            BuildDummySd(sdRoot);
            BuildDummySd(ftpRoot);

            // 1. Page-scoped scanning test (SwitchOnly vs SmashOnly)
            try
            {
                var sdFs = new LocalSdFs(sdRoot);
                var swScan = SwitchScanner.Scan(sdFs, ScanScope.SwitchOnly);
                var swRows = ReleaseChecker.BuildRows(swScan, null, false, new List<string>());
                bool swNoSmash = swScan.ScannedSwitchPaths && !swScan.ScannedSmashPaths
                    && !swRows.Any(r => r.Category == "Smash Plugin" || r.Category == "Smash Data" || r.Category == "Cosmetic Mod");
                bool swHasSwitch = swRows.Any(r => r.Category == "CFW" || r.Category == "Sysmodule" || r.Category == "Overlay" || r.Category == "Homebrew App");
                check("1a. SwitchOnly scan excludes Smash", swNoSmash && swHasSwitch, "rows=" + swRows.Count + ", ScannedSwitch=" + swScan.ScannedSwitchPaths + ", ScannedSmash=" + swScan.ScannedSmashPaths);

                var smScan = SwitchScanner.Scan(sdFs, ScanScope.SmashOnly);
                var smRows = ReleaseChecker.BuildRows(smScan, null, false, new List<string>());
                bool smNoSwitch = smScan.ScannedSmashPaths && !smScan.ScannedSwitchPaths
                    && !smRows.Any(r => r.Category == "CFW" || r.Category == "Sysmodule" || r.Category == "Overlay" || r.Category == "Homebrew App");
                bool smHasAll = smRows.Any(r => r.Category == "Smash Plugin" && !r.IsDisabled)
                    && smRows.Any(r => r.Category == "Smash Plugin" && r.IsDisabled)
                    && smRows.Count(r => r.Component == "MoonyDetect") == 1 && !smRows.Any(r => r.Component == "MoonyDetect GeoIP DB")   // v1.3.5: geoip.bin bundled into the MoonyDetect row
                    && smRows.Any(r => r.Category == "Cosmetic Mod" && r.Component == "Test Mario Skin" && r.GameBananaId == "57503");
                check("1b. SmashOnly scan excludes Switch & finds plugins/disabled/data/cosmetics", smNoSwitch && smHasAll, "rows=" + smRows.Count + ", ScannedSwitch=" + smScan.ScannedSwitchPaths + ", ScannedSmash=" + smScan.ScannedSmashPaths);
            }
            catch (Exception ex) { check("1. Page-scoped scanning", false, ex.Message); }

            // Start loopback FTP server on 127.0.0.1 for tests 2-5
            using (var ftpSrv = new LoopbackFtpServer(ftpRoot))
            {
                var cred = new NetworkCredential("test", "test");
                var ftpFs = new FtpFs("127.0.0.1", ftpSrv.Port, cred);
                var sdTarget = new SdPushTarget(sdRoot);
                var ftpTarget = new FtpPushTarget(ftpFs, cred);

                // 2. Per-item Update on dummy SD AND loopback FTP (127.0.0.1)
                try
                {
                    var cat = Catalog.Load();
                    var geo = cat.FirstOrDefault(c => c.Id == "moonydetect-geoip") ?? cat.FirstOrDefault(c => c.Id == "switchupdater-ovl");
                    var item = new PushItem { Name = geo.Name, Category = geo.Category, Repo = geo.Repo, UpdateType = geo.UpdateType, Asset = geo.Asset, TargetPath = geo.TargetPath };
                    var rSd = PushEngine.Run(new List<PushItem> { item }, sdTarget, Path.Combine(workDir, "stage_sd"), null, null, false);
                    var rFtp = PushEngine.Run(new List<PushItem> { item }, ftpTarget, Path.Combine(workDir, "stage_ftp"), null, null, false);
                    bool sdOk = rSd.Ok == 1 && !rSd.Refused && File.Exists(Path.Combine(sdRoot, geo.TargetPath.Replace('/', Path.DirectorySeparatorChar))) && new FileInfo(Path.Combine(sdRoot, geo.TargetPath.Replace('/', Path.DirectorySeparatorChar))).Length > 100;
                    bool ftpOk = rFtp.Ok == 1 && !rFtp.Refused && File.Exists(Path.Combine(ftpRoot, geo.TargetPath.Replace('/', Path.DirectorySeparatorChar))) && new FileInfo(Path.Combine(ftpRoot, geo.TargetPath.Replace('/', Path.DirectorySeparatorChar))).Length > 100;
                    check("2a. Single-item Update (dummy SD)", sdOk, rSd.Message);
                    check("2b. Single-item Update (loopback FTP 127.0.0.1:" + ftpSrv.Port + ")", ftpOk, rFtp.Message);
                }
                catch (Exception ex) { check("2. Single-item Update", false, ex.Message); }

                // 3. Per-item Uninstall (single file + recursive cosmetic mod + personal config preservation) on SD & FTP
                try
                {
                    var reqFile = new UninstallRequest { Name = "test_remove.ovl" }; reqFile.TargetPaths.Add("switch/.overlays/test_remove.ovl");
                    var reqDir = new UninstallRequest { Name = "test_skin" }; reqDir.TargetPaths.Add("ultimate/mods/test_skin");
                    var reqProt = new UninstallRequest { Name = "config_test" }; reqProt.TargetPaths.Add("config/ftpsrv/config.ini"); reqProt.TargetPaths.Add("bootloader/hekate_ipl.ini");

                    var uSd1 = UninstallEngine.Run(reqFile, sdTarget, null);
                    var uSd2 = UninstallEngine.Run(reqDir, sdTarget, null);
                    var uSd3 = UninstallEngine.Run(reqProt, sdTarget, null);
                    bool sdClean = uSd1.Ok && !File.Exists(Path.Combine(sdRoot, "switch", ".overlays", "test_remove.ovl"))
                        && uSd2.Ok && !Directory.Exists(Path.Combine(sdRoot, "ultimate", "mods", "test_skin"))
                        && File.Exists(Path.Combine(sdRoot, "config", "ftpsrv", "config.ini"))
                        && File.Exists(Path.Combine(sdRoot, "bootloader", "hekate_ipl.ini"))
                        && uSd3.ProtectedSkipped.Count == 2;
                    check("3a. Per-item Uninstall + config protection (dummy SD)", sdClean, "fileDel=" + uSd1.DeletedFiles + ", dirFilesDel=" + uSd2.DeletedFiles + ", protSkipped=" + uSd3.ProtectedSkipped.Count);

                    var uFtp1 = UninstallEngine.Run(reqFile, ftpTarget, null);
                    var uFtp2 = UninstallEngine.Run(reqDir, ftpTarget, null);
                    var uFtp3 = UninstallEngine.Run(reqProt, ftpTarget, null);
                    bool ftpClean = uFtp1.Ok && !File.Exists(Path.Combine(ftpRoot, "switch", ".overlays", "test_remove.ovl"))
                        && uFtp2.Ok && !Directory.Exists(Path.Combine(ftpRoot, "ultimate", "mods", "test_skin"))
                        && File.Exists(Path.Combine(ftpRoot, "config", "ftpsrv", "config.ini"))
                        && File.Exists(Path.Combine(ftpRoot, "bootloader", "hekate_ipl.ini"))
                        && uFtp3.ProtectedSkipped.Count == 2;
                    check("3b. Per-item Uninstall + config protection (loopback FTP)", ftpClean, "fileDel=" + uFtp1.DeletedFiles + ", dirFilesDel=" + uFtp2.DeletedFiles + ", protSkipped=" + uFtp3.ProtectedSkipped.Count);
                }
                catch (Exception ex) { check("3. Per-item Uninstall", false, ex.Message); }

                // 4. Smash heartbeat guard blocks BOTH per-item Update AND per-item Uninstall
                try
                {
                    WriteBytes(sdRoot, "switch/.overlays/hb_guard.ovl", "must_survive");
                    string hbFile = Path.Combine(sdRoot, "ultimate", "autoupdater", "smash_heartbeat.txt");
                    Directory.CreateDirectory(Path.GetDirectoryName(hbFile));
                    volatile_stop = false;
                    var hbThread = new Thread(() =>
                    {
                        int n = 1;
                        while (!volatile_stop) { try { File.WriteAllText(hbFile, "tick=" + (n++)); } catch { } Thread.Sleep(400); }
                    }) { IsBackground = true };
                    hbThread.Start();
                    Thread.Sleep(500);

                    var cat = Catalog.Load();
                    var geo = cat.FirstOrDefault(c => c.Id == "moonydetect-geoip");
                    var pushRefused = PushEngine.Run(new List<PushItem> { new PushItem { Name = geo.Name, Category = geo.Category, Repo = geo.Repo, Asset = geo.Asset, TargetPath = geo.TargetPath } }, sdTarget, Path.Combine(workDir, "stage_hb"), null, null, false);
                    var uninstReq = new UninstallRequest { Name = "hb_guard.ovl" }; uninstReq.TargetPaths.Add("switch/.overlays/hb_guard.ovl");
                    var uninstRefused = UninstallEngine.Run(uninstReq, sdTarget, null);

                    volatile_stop = true;
                    hbThread.Join(2000);
                    try { File.Delete(hbFile); } catch { }

                    bool hbOk = pushRefused.Refused && uninstRefused.Refused && File.Exists(Path.Combine(sdRoot, "switch", ".overlays", "hb_guard.ovl"));
                    check("4. Smash heartbeat guard blocks Update & Uninstall", hbOk, "pushRefused=" + pushRefused.Refused + ", uninstRefused=" + uninstRefused.Refused);
                }
                catch (Exception ex) { volatile_stop = true; check("4. Smash heartbeat guard", false, ex.Message); }

                // 5. Cosmetic mod scanner (FTP) + replacement via .zip (SD) and local folder (FTP)
                try
                {
                    var ftpScan = SwitchScanner.Scan(ftpFs, ScanScope.SmashOnly);
                    bool ftpModFound = ftpScan.Components.Any(c => c.IsCosmeticMod && c.Name == "Test Mario Skin" && c.ModSubType == "Fighter");

                    // Create replacement .zip with a single top-level wrapper folder
                    string repSrc = Path.Combine(workDir, "mod_v2_src");
                    WriteBytes(repSrc, "WrappedMod/fighter/mario/model.numdlb", "skin_v2_from_zip");
                    WriteBytes(repSrc, "WrappedMod/info.toml", "display_name = \"Test Mario Skin\"\nversion = \"2.0.0\"\n");
                    string repZip = Path.Combine(workDir, "TestSkin_v2.zip");
                    if (File.Exists(repZip)) File.Delete(repZip);
                    ZipFile.CreateFromDirectory(repSrc, repZip);

                    var rZip = CosmeticModUpdater.ReplaceMod("TestSkin", repZip, sdTarget, null);
                    bool zipOk = rZip.Ok && File.ReadAllText(Path.Combine(sdRoot, "ultimate", "mods", "TestSkin", "fighter", "mario", "model.numdlb")) == "skin_v2_from_zip";

                    // Replacement via local folder on loopback FTP
                    string repDir = Path.Combine(workDir, "mod_v2_dir");
                    WriteBytes(repDir, "fighter/mario/model.numdlb", "skin_v2_from_folder");
                    var rDir = CosmeticModUpdater.ReplaceMod("TestSkin", repDir, ftpTarget, null);
                    bool dirOk = rDir.Ok && File.ReadAllText(Path.Combine(ftpRoot, "ultimate", "mods", "TestSkin", "fighter", "mario", "model.numdlb")) == "skin_v2_from_folder";

                    check("5. Cosmetic mod scan (FTP) + .zip (SD) & folder (FTP) replacement", ftpModFound && zipOk && dirOk, "ftpScan=" + ftpModFound + ", zipOk=" + zipOk + ", dirOk=" + dirOk);
                }
                catch (Exception ex) { check("5. Cosmetic mod scan & replacement", false, ex.Message); }
            }

            // 6. GameBanana API v11 parser, info.toml, update comparison, mapping persistence, live check
            try
            {
                string sampleJson = "{\"_idRow\":123456,\"_sName\":\"HD Battlefield\",\"_sVersion\":\"2.1.0\",\"_tsDateUpdated\":1760000000,\"_sProfileUrl\":\"https://gamebanana.com/mods/123456\",\"_aFiles\":[{\"_sFile\":\"hd_bf_v210.zip\",\"_sDownloadUrl\":\"https://gamebanana.com/dl/999999\",\"_sMd5Checksum\":\"abcdef123456\",\"_nFilesize\":102400}]}";
                var prof = GameBananaClient.ParseProfilePageJson(sampleJson, "123456");
                var toml = GameBananaClient.ParseInfoToml("display_name = \"HD Battlefield\"\nversion = \"1.5.0\"\nurl = \"https://gamebanana.com/mods/123456\"\n");
                string i1, l1, s1, k1, i2, l2, s2, k2;
                GameBananaClient.EvaluateStatus(prof, toml, null, out i1, out l1, out s1, out k1);
                var upToDateToml = GameBananaClient.ParseInfoToml("display_name = \"HD Battlefield\"\nversion = \"2.1.0\"\n");
                GameBananaClient.EvaluateStatus(prof, upToDateToml, null, out i2, out l2, out s2, out k2);

                string mapFile = Path.Combine(workDir, "gb_test_map.json");
                GameBananaClient.SaveSingleMapping(new GbModMapping { Folder = "HD_BF", ModId = "123456", Url = prof.ProfileUrl, Name = prof.Name, InstalledVersion = "2.1.0", InstalledDateUpdated = 1760000000, InstalledMd5 = "abcdef123456" }, mapFile);
                var loaded = GameBananaClient.LoadMappings(mapFile);

                var live = GameBananaClient.FetchProfile("57503", false);
                bool gbOk = prof != null && prof.PrimaryFile != null && prof.PrimaryFile.DownloadUrl == "https://gamebanana.com/dl/999999"
                    && toml.GameBananaId == "123456" && k1 == "update" && k2 == "ok" && loaded.ContainsKey("HD_BF") && loaded["HD_BF"].ModId == "123456";
                check("6. GameBanana API v11 parser + comparison + mapping + live check", gbOk, "k1=" + k1 + ", k2=" + k2 + ", liveProfile=" + (live != null ? live.Name : "offline"));
            }
            catch (Exception ex) { check("6. GameBanana API v11", false, ex.Message); }

            // 7. App self-update staging & swap test in %TEMP%
            try
            {
                string swapDetail;
                bool swapOk = SelfUpdater.StageAndSwapTest(out swapDetail);
                check("7. App self-update staging & swap script", swapOk, swapDetail);
            }
            catch (Exception ex) { check("7. App self-update", false, ex.Message); }

            // 8. Page switching UI state test (MainWindow Switch <-> Smash title & tabs)
            try
            {
                var win = new MainWindow(true); // testMode = true (does not auto-scan on load)
                string t1 = win.Title;
                string h1 = win.CurrentHeaderTitle;
                win.SwitchPageForTest(true);
                string t2 = win.Title;
                string h2 = win.CurrentHeaderTitle;
                win.SwitchPageForTest(false);
                string t3 = win.Title;
                bool pageOk = t1 == "Switch Mods Auto-Updater" && h1 == "Switch Mods Auto-Updater"
                    && t2 == "Smash Mods Auto-Updater" && h2 == "Smash Mods Auto-Updater"
                    && t3 == "Switch Mods Auto-Updater";
                check("8. Page switching updates Window & Header titles", pageOk, "t1=" + t1 + ", t2=" + t2 + ", t3=" + t3);
            }
            catch (Exception ex) { check("8. Page switching UI", false, ex.Message); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v130_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }

        static volatile bool volatile_stop = false;
    }
}
