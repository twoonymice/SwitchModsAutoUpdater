// v2.1.1: lean self-tests for the Switch Album / Replays browser (classification, dates, filters, sorting, all 4 backends).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static void RunAlbumTestsV211(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v211_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 1. Path classification
                try
                {
                    AlbumKindV211 k; string u, tool;
                    bool shot = AlbumBrowserV211.Classify("Nintendo/Album/2026/12/20/2026122015300012-E1F771E4C7CE52C71C46A13AB61716EC.jpg", out k, out u, out tool) && k == AlbumKindV211.Screenshot;
                    bool clip = AlbumBrowserV211.Classify("/Nintendo/Album/2026/12/21/2026122109000000-00112233445566778899AABBCCDDEEFF.mp4", out k, out u, out tool) && k == AlbumKindV211.Clip;
                    bool extra = AlbumBrowserV211.Classify("Nintendo/Album/Extra/1a2b3c/2026/12/22/replay01.mp4", out k, out u, out tool) && k == AlbumKindV211.SmashReplayVideo;
                    bool jksv = AlbumBrowserV211.Classify("JKSV/Super Smash Bros. Ultimate/MoonySB/backup1/replay", out k, out u, out tool) && k == AlbumKindV211.DumpedSave && u == "MoonySB" && tool == "JKSV";
                    bool ckpt = AlbumBrowserV211.Classify("switch/Checkpoint/saves/Super Smash Bros. Ultimate/King Bob 2026/replay", out k, out u, out tool) && k == AlbumKindV211.DumpedSave && u == "King Bob 2026" && tool == "Checkpoint";
                    bool other = !AlbumBrowserV211.Classify("JKSV/Mario Kart 8 Deluxe/MoonySB/b/save", out k, out u, out tool)
                        && !AlbumBrowserV211.Classify("switch/Checkpoint/saves/Animal Crossing/x/y", out k, out u, out tool)
                        && !AlbumBrowserV211.Classify("Nintendo/Album/2026/12/20/notes.txt", out k, out u, out tool)
                        && !AlbumBrowserV211.Classify("atmosphere/config/a.jpg", out k, out u, out tool);
                    check("Album 1. Album / Extra / JKSV / Checkpoint path classification", shot && clip && extra && jksv && ckpt && other,
                        "shot=" + shot + " clip=" + clip + " extra=" + extra + " jksv=" + jksv + " ckpt=" + ckpt + " other=" + other);
                }
                catch (Exception ex) { check("Album 1. classification", false, ex.ToString()); }

                // 2. Date / extension parsing + filters + sorting + user filter
                try
                {
                    DateTime d; string h;
                    bool named = AlbumBrowserV211.ParseTaken("Nintendo/Album/2026/12/20/2026122015300012-E1F771E4C7CE52C71C46A13AB61716EC.jpg", DateTime.MinValue, out d, out h)
                        && d == new DateTime(2026, 12, 20, 15, 30, 0) && h == AlbumBrowserV211.SmashHash;
                    bool folder = AlbumBrowserV211.ParseTaken("Nintendo/Album/Extra/abc/2025/03/04/replay.mp4", DateTime.MinValue, out d, out h) && d == new DateTime(2025, 3, 4) && h == "";
                    bool ext = AlbumBrowserV211.Ext("A.JPG") == ".jpg" && AlbumBrowserV211.Ext("b.MP4") == ".mp4";

                    Directory.CreateDirectory(tmp);
                    Action<string, string> w = (rel, text) => { string p = Path.Combine(tmp, rel.Replace('/', '\\')); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); };
                    w("Nintendo/Album/2026/12/28/2026122810000000-E1F771E4C7CE52C71C46A13AB61716EC.jpg", "jpg-today");
                    w("Nintendo/Album/2026/12/20/2026122015300012-00112233445566778899AABBCCDDEEFF.mp4", "mp4-clip");
                    w("Nintendo/Album/Extra/1a2b3c/2026/12/22/replay01.mp4", "replay-video");
                    w("JKSV/Super Smash Bros. Ultimate/MoonySB/backup1/replay", "save-moony");
                    w("JKSV/Super Smash Bros. Ultimate/King Bob/backup2/replay", "save-king");
                    w("switch/Checkpoint/saves/Super Smash Bros. Ultimate/MoonySB/replay", "save-ckpt");
                    w("JKSV/Mario Kart 8 Deluxe/MoonySB/b/save", "not-smash");
                    var fs = new LocalSdFs(tmp);
                    var all = AlbumBrowserV211.Scan(fs, null);
                    bool scan = all.Count == 6 && all.Count(x => x.IsAlbumTab) == 2 && all.Count(x => x.Kind == AlbumKindV211.SmashReplayVideo) == 1 && all.Count(x => x.Kind == AlbumKindV211.DumpedSave) == 3
                        && all.Any(x => x.Kind == AlbumKindV211.Screenshot && x.IsSmashMedia);
                    var today = new DateTime(2026, 12, 28);
                    var pics = AlbumBrowserV211.Filter(all, false, "Pictures", "", "All Dates", "", today);
                    var vids = AlbumBrowserV211.Filter(all, false, "Videos", "", "All Dates", "", today);
                    var week = AlbumBrowserV211.Filter(all, false, "All", "", "Last 7 Days", "", today);
                    var search = AlbumBrowserV211.Filter(all, true, "All", "moony", "All Dates", "", today);
                    var users = AlbumBrowserV211.SaveUsers(all);
                    var king = AlbumBrowserV211.Filter(all, true, "All", "", "All Dates", "King Bob", today);
                    bool filters = pics.Count == 1 && vids.Count == 1 && week.Count == 1 && search.Count == 2
                        && users.Count == 2 && king.Count == 2 && king.Count(x => x.Kind == AlbumKindV211.DumpedSave) == 1;
                    var sorted = AlbumBrowserV211.Sort(all, "Date", false);
                    bool sort = sorted.Count == 6 && sorted[0].Taken >= sorted[sorted.Count - 1].Taken && AlbumBrowserV211.Sort(all, "Name", true)[0].Name.Length > 0;
                    string dl = Path.Combine(tmp, "out", "copy.mp4"); string err;
                    bool copy = AlbumBrowserV211.DownloadTo(fs, "Nintendo/Album/Extra/1a2b3c/2026/12/22/replay01.mp4", dl, out err) && File.ReadAllText(dl) == "replay-video";
                    bool labels = AlbumBrowserV211.ConnectionLabel(fs, "sd") == "SD Card" && AlbumBrowserV211.ConnectionLabel(null, "usb") == "USB Bridge"
                        && AlbumBrowserV211.ConnectionLabel(null, "mtp") == "MTP" && AlbumBrowserV211.ConnectionLabel(null, "ftp") == "Wi-Fi FTP";
                    check("Album 2. Date/extension parsing, scan, media/date/search/user filters, sorting, SD copy", named && folder && ext && scan && filters && sort && copy && labels,
                        "named=" + named + " folder=" + folder + " ext=" + ext + " scan=" + scan + "(" + all.Count + ") filters=" + filters + " pics=" + pics.Count + " vids=" + vids.Count + " week=" + week.Count + " search=" + search.Count + " users=" + users.Count + " king=" + king.Count + " sort=" + sort + " copy=" + copy + " labels=" + labels);
                }
                catch (Exception ex) { check("Album 2. parsing/filters", false, ex.ToString()); }

                // 3. Button on both Hardware Mode pages, hidden in Emulator Mode, window builds
                MainWindow win = null;
                AlbumBrowserWindowV211 browser = null;
                try
                {
                    win = new MainWindow(true);
                    var b = win.AlbumButtonForTestV211;
                    win.SwitchPageForTest(false);
                    bool switchPage = b != null && b.Visibility == Visibility.Visible && MainWindow.AlbumButtonLabelTextV215(b) == "Switch Album / Replays";
                    win.SwitchPageForTest(true);
                    bool smashPage = b != null && b.Visibility == Visibility.Visible;
                    win.SwitchPageForTest(false);
                    browser = new AlbumBrowserWindowV211(null, delegate(out string k) { k = "sd"; return new LocalSdFs(tmp); }, "Main", "MoonySB", null);
                    browser.StartScan();
                    var deadline = DateTime.UtcNow.AddSeconds(10);
                    while (browser.AllForTest.Count == 0 && DateTime.UtcNow < deadline) { System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(delegate { }, System.Windows.Threading.DispatcherPriority.Background); System.Threading.Thread.Sleep(20); }
                    bool scanned = browser.AllForTest.Count == 6;
                    bool cols = browser.GridForTest.Columns.Count == 7 bool cols = browser.GridForTest.Columns.Count == 6 &&bool cols = browser.GridForTest.Columns.Count == 6 &&   // v2.1.11: Thumb + Name, Date, Type, Size, Source, Location Convert.ToString(browser.GridForTest.Columns[2].Header).Contains("▼");
                    var rows = browser.GridForTest.ItemsSource as List<AlbumEntryV211>;
                    bool newestFirst = rows != null && rows.Count == 2 && rows[0].Kind == AlbumKindV211.Screenshot;
                    check("Album 3. Switch Album / Replays button on both Hardware pages and browser window (tabs, Date Taken newest first)", switchPage && smashPage && scanned && cols && newestFirst,
                        "switch=" + switchPage + " smash=" + smashPage + " scanned=" + scanned + " cols=" + cols + " newest=" + newestFirst + " status=" + browser.StatusForTest);
                }
                catch (Exception ex) { check("Album 3. button/window", false, ex.ToString()); }
                finally
                {
                    if (browser != null) try { browser.Close(); } catch { }
                    if (win != null) try { win.Close(); } catch { }
                }
            }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
        }


        // v2.1.2: Emulator Mode Switch Album / Replays (button on both pages, .png support, emulator screenshots + NAND Smash saves).
        static void RunAlbumEmulatorTestsV212(Action<string, bool, string> check)
        {
            string root = Path.Combine(Path.GetTempPath(), "sua_v212_" + Guid.NewGuid().ToString("N"));
            string pics = Path.Combine(root, "Pictures");
            string oldPics = EmulatorAlbumFsV212.PicturesOverrideForTest;
            bool wasOn = EmulatorModeV200.On;
            var oldActive = EmulatorModeV200.Active;
            Action<string, string> w = (rel, text) => { string p = Path.Combine(root, rel.Replace('/', '\\')); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); };
            try
            {
                EmulatorAlbumFsV212.PicturesOverrideForTest = pics;
                // Yuzu-family (Citron) layout
                string cd = Path.Combine(root, "citron");
                w("citron/screenshots/citron_2026-12-27_10-00-00.png", "png-shot");
                w("citron/screenshots/notes.txt", "ignore");
                w("citron/sdmc/Nintendo/Album/2026/12/20/2026122015300012-E1F771E4C7CE52C71C46A13AB61716EC.jpg", "sd-jpg");
                w("citron/sdmc/Nintendo/Album/Extra/1a2b3c/2026/12/22/replay01.mp4", "extra-video");
                w("citron/sdmc/JKSV/Super Smash Bros. Ultimate/MoonySB/backup1/replay", "jksv");
                string uid = "0123456789ABCDEF0123456789ABCDEF";
                w("citron/nand/user/save/0000000000000000/" + uid + "/01006A800016E000/replay/replay_0001.bin", "nand-replay");
                w("citron/nand/user/save/0000000000000000/" + uid + "/0100000000010000/save.dat", "other-game");
                var citron = new EmulatorTargetV200 { Name = "Citron", Family = "yuzu", DataRoot = cd, SdRoot = Path.Combine(cd, "sdmc"), ModsRoot = Path.Combine(cd, "load", "01006A800016E000") };

                // Ryujinx portable layout
                string rd = Path.Combine(root, "ryu", "portable");
                w("ryu/portable/screenshots/ryujinx_capture_2026-12-26_09-00-00.png", "ryu-png");
                w("Pictures/Ryujinx/ryujinx_capture_2026-12-25_09-00-00.png", "ryu-pics-png");
                string save = Path.Combine(rd, "bis", "user", "save", "00000000000000a1");
                Directory.CreateDirectory(Path.Combine(save, "0", "replay"));
                var extra = new byte[16];
                BitConverter.GetBytes(0x01006A800016E000UL).CopyTo(extra, 0);
                File.WriteAllBytes(Path.Combine(save, "ExtraData0"), extra);
                File.WriteAllText(Path.Combine(save, "0", "replay", "replay_1"), "ryu-replay");
                string other = Path.Combine(rd, "bis", "user", "save", "00000000000000b2");
                Directory.CreateDirectory(other);
                BitConverter.GetBytes(0x0100000000010000UL).CopyTo(extra, 0);
                File.WriteAllBytes(Path.Combine(other, "ExtraData0"), extra);
                File.WriteAllText(Path.Combine(other, "save.dat"), "other");
                var ryu = new EmulatorTargetV200 { Name = "Ryujinx", Family = "ryujinx", DataRoot = rd, SdRoot = Path.Combine(rd, "sdcard"), ModsRoot = Path.Combine(rd, "mods") };

                // 4. .png / .bmp classification, Pictures Only filter and header dimensions
                try
                {
                    AlbumKindV211 k; string u, tool;
                    bool pngShot = AlbumBrowserV211.Classify("emu-screenshots/0/citron_2026-12-27_10-00-00.png", out k, out u, out tool) && k == AlbumKindV211.Screenshot;
                    bool bmpShot = AlbumBrowserV211.Classify("emu-screenshots/0/shot.bmp", out k, out u, out tool) && k == AlbumKindV211.Screenshot;
                    bool webm = AlbumBrowserV211.Classify("emu-screenshots/0/clip.webm", out k, out u, out tool) && k == AlbumKindV211.Clip;
                    bool txt = !AlbumBrowserV211.Classify("emu-screenshots/0/notes.txt", out k, out u, out tool);
                    bool saveFile = AlbumBrowserV211.Classify("emu-saves/0/replay/replay_0001.bin", out k, out u, out tool) && k == AlbumKindV211.DumpedSave && tool == AlbumBrowserV211.EmulatorSaveTool;
                    bool meta = !AlbumBrowserV211.Classify("emu-saves/0/ExtraData0", out k, out u, out tool);
                    var png = new AlbumEntryV211 { Name = "a.png", Kind = AlbumKindV211.Screenshot };
                    var jpg = new AlbumEntryV211 { Name = "b.jpg", Kind = AlbumKindV211.Screenshot };
                    var mp4 = new AlbumEntryV211 { Name = "c.mp4", Kind = AlbumKindV211.Clip };
                    var picsOnly = AlbumBrowserV211.Filter(new[] { png, jpg, mp4 }, false, "Pictures", "", "All Dates", "", DateTime.Today);
                    byte[] pngHeader = new byte[24];
                    new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(pngHeader, 0);
                    pngHeader[18] = 0x05; pngHeader[19] = 0x00; pngHeader[22] = 0x02; pngHeader[23] = 0xD0;
                    int pw, ph;
                    bool pngDims = AlbumBrowserV211.ImageSize(pngHeader, out pw, out ph) && pw == 1280 && ph == 720;
                    byte[] bmp = new byte[26]; bmp[0] = (byte)'B'; bmp[1] = (byte)'M'; bmp[18] = 0x20; bmp[19] = 0x03; bmp[22] = 0xC2; bmp[23] = 0x01;
                    int bw, bh;
                    bool bmpDims = AlbumBrowserV211.ImageSize(bmp, out bw, out bh) && bw == 800 && bh == 450;
                    check("Album 4. .png / .bmp screenshots classified, included by Pictures Only, PNG/BMP dimensions read",
                        pngShot && bmpShot && webm && txt && saveFile && meta && picsOnly.Count == 2 && png.IsPicture && !mp4.IsPicture && pngDims && bmpDims,
                        "png=" + pngShot + " bmp=" + bmpShot + " webm=" + webm + " txt=" + txt + " save=" + saveFile + " meta=" + meta + " picsOnly=" + picsOnly.Count + " pngDims=" + pngDims + " bmpDims=" + bmpDims);
                }
                catch (Exception ex) { check("Album 4. png support", false, ex.ToString()); }

                // 5. Emulator screenshots + virtual SD + local NAND Smash replay discovery (Citron layout and Ryujinx layout)
                try
                {
                    var efs = new EmulatorAlbumFsV212(citron);
                    var all = AlbumBrowserV211.Scan(efs, null);
                    var shot = all.FirstOrDefault(x => x.Name == "citron_2026-12-27_10-00-00.png");
                    var sdShot = all.FirstOrDefault(x => x.Name.EndsWith(".jpg"));
                    var extraV = all.FirstOrDefault(x => x.Kind == AlbumKindV211.SmashReplayVideo);
                    var nand = all.FirstOrDefault(x => x.SaveTool == AlbumBrowserV211.EmulatorSaveTool);
                    var jksv = all.FirstOrDefault(x => x.SaveTool == "JKSV");
                    bool citronOk = all.Count == 5 && shot != null && shot.IsAlbumTab && shot.IsPicture && shot.SourceLabel == "Emulator Screenshots"
                        && sdShot != null && sdShot.SourceLabel == "Virtual SD Album"
                        && extraV != null && extraV.SourceLabel == "Virtual SD Extra"
                        && nand != null && nand.Name == "replay_0001.bin" && nand.IsReplayTab && nand.SourceLabel == "Emulator NAND Save" && nand.User.StartsWith("User 01234567")
                        && jksv != null && jksv.SourceLabel.StartsWith("Virtual SD Backup")
                        && efs.ConnectionLabel == "Emulator Mode (Citron)";
                    string dl = Path.Combine(root, "out", "shot.png"); string err;
                    bool copy = shot != null && AlbumBrowserV211.DownloadTo(efs, shot.RelPath, dl, out err) && File.ReadAllText(dl) == "png-shot";
                    bool local = shot != null && nand != null && EmulatorModeV200.Same(AlbumBrowserV211.LocalFilePath(efs, shot.RelPath), Path.Combine(cd, "screenshots", shot.Name))
                        && AlbumBrowserV211.LocalFilePath(efs, nand.RelPath).Replace('\\', '/').EndsWith("/01006A800016E000/replay/replay_0001.bin");
                    var rfs = new EmulatorAlbumFsV212(ryu);
                    var rall = AlbumBrowserV211.Scan(rfs, null);
                    int rshots = rall.Count(x => x.SourceLabel == "Emulator Screenshots" && x.IsPicture);
                    var rnand = rall.Where(x => x.SaveTool == AlbumBrowserV211.EmulatorSaveTool).ToList();
                    bool ryuOk = rshots == 2 && rnand.Count == 1 && rnand[0].Name == "replay_1" && rnand[0].User == "Slot 0" && rfs.ConnectionLabel == "Emulator Mode (Ryujinx)";
                    check("Album 5. Emulator Mode discovery: emulator screenshots, virtual SD Album/Extra, JKSV backups, Citron + Ryujinx NAND Smash saves",
                        citronOk && copy && local && ryuOk,
                        "citron=" + citronOk + " (" + all.Count + ": " + string.Join(", ", all.Select(x => x.Name + "@" + x.SourceLabel).ToArray()) + ") copy=" + copy + " local=" + local
                        + " ryujinx=" + ryuOk + " (" + rall.Count + ": " + string.Join(", ", rall.Select(x => x.Name + "@" + x.SourceLabel + "[" + x.User + "]").ToArray()) + ")");
                }
                catch (Exception ex) { check("Album 5. emulator discovery", false, ex.ToString()); }

                // 6. Button visible + enabled on both pages in Emulator Mode, emulator browser window scans; Hardware Mode regression
                MainWindow win = null;
                AlbumBrowserWindowV211 browser = null;
                try
                {
                    win = new MainWindow(true);
                    var b = win.AlbumButtonForTestV211;
                    EmulatorModeV200.Enter(citron);
                    win.SwitchPageForTest(false); win.SyncAlbumButtonV211();
                    bool emuSwitch = b != null && b.Visibility == Visibility.Visible && b.IsEnabled;
                    win.SwitchPageForTest(true); win.SyncAlbumButtonV211();
                    bool emuSmash = b != null && b.Visibility == Visibility.Visible && b.IsEnabled;
                    win.SwitchPageForTest(false);
                    browser = new AlbumBrowserWindowV211(null, delegate(out string kk) { kk = "emulator"; return new EmulatorAlbumFsV212(citron); }, "Main", "", null);
                    browser.StartScan();
                    var deadline = DateTime.UtcNow.AddSeconds(10);
                    while (browser.AllForTest.Count == 0 && DateTime.UtcNow < deadline) { System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(delegate { }, System.Windows.Threading.DispatcherPriority.Background); System.Threading.Thread.Sleep(20); }
                    bool emuScan = browser.AllForTest.Count == 5 && browser.StatusForTest.Contains("Emulator Mode (Citron)");
                    if (browser != null) try { browser.Close(); } catch { }
                    browser = null;
                    EmulatorModeV200.Leave();
                    win.SwitchPageForTest(false); win.SyncAlbumButtonV211();
                    bool hwSwitch = b != null && b.Visibility == Visibility.Visible && b.IsEnabled;
                    win.SwitchPageForTest(true); win.SyncAlbumButtonV211();
                    bool hwSmash = b != null && b.Visibility == Visibility.Visible && b.IsEnabled;
                    win.SwitchPageForTest(false);
                    string hw = Path.Combine(root, "hw");
                    Directory.CreateDirectory(hw);
                    string srcAlbum = Path.Combine(cd, "sdmc");
                    foreach (var f in Directory.GetFiles(srcAlbum, "*", SearchOption.AllDirectories))
                    {
                        string dst = Path.Combine(hw, f.Substring(srcAlbum.Length).TrimStart('\\', '/'));
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Copy(f, dst, true);
                    }
                    var hwAll = AlbumBrowserV211.Scan(new LocalSdFs(hw), null);
                    bool hwScan = hwAll.Count == 3 && hwAll.All(x => x.SourceLabel.Length == 0 && x.LocationText.StartsWith("/"));
                    check("Album 6. Switch Album / Replays button visible on both pages in Emulator Mode, emulator browser scan, Hardware Mode regression",
                        emuSwitch && emuSmash && emuScan && hwSwitch && hwSmash && hwScan,
                        "emuSwitch=" + emuSwitch + " emuSmash=" + emuSmash + " emuScan=" + emuScan + " status=" + (browser != null ? browser.StatusForTest : "") + " hwSwitch=" + hwSwitch + " hwSmash=" + hwSmash + " hwScan=" + hwScan + " (" + hwAll.Count + ")");
                }
                catch (Exception ex) { check("Album 6. emulator button/window", false, ex.ToString()); }
                finally
                {
                    if (browser != null) try { browser.Close(); } catch { }
                    if (win != null) try { win.Close(); } catch { }
                    EmulatorModeV200.Leave();
                    if (wasOn && oldActive != null) EmulatorModeV200.Enter(oldActive);
                }
            }
            finally
            {
                EmulatorAlbumFsV212.PicturesOverrideForTest = oldPics;
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }
    }
}
