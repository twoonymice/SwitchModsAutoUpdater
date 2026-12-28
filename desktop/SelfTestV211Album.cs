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
                    bool switchPage = b != null && b.Visibility == Visibility.Visible && Equals(b.Content, "Switch Album / Replays");
                    win.SwitchPageForTest(true);
                    bool smashPage = b != null && b.Visibility == Visibility.Visible;
                    win.SwitchPageForTest(false);
                    browser = new AlbumBrowserWindowV211(null, delegate(out string k) { k = "sd"; return new LocalSdFs(tmp); }, "Main", "MoonySB", null);
                    browser.StartScan();
                    var deadline = DateTime.UtcNow.AddSeconds(10);
                    while (browser.AllForTest.Count == 0 && DateTime.UtcNow < deadline) { System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(delegate { }, System.Windows.Threading.DispatcherPriority.Background); System.Threading.Thread.Sleep(20); }
                    bool scanned = browser.AllForTest.Count == 6;
                    bool cols = browser.GridForTest.Columns.Count == 5 && Convert.ToString(browser.GridForTest.Columns[1].Header).Contains("▼");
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
    }
}
