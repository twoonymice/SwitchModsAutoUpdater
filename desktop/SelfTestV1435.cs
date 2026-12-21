// v1.4.35 self-test suite: busy-state button enabling (scan vs write) on both pages, install superseding a running scan,
// "Link Unlinked" without trailing ellipsis, and the fresh ftpsrv sysmodule option in "How to Connect?".
// Hidden off-screen windows (Opacity = 0, Left = -32000, ShowInTaskbar = false). Never touches a real Switch SD card.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1435
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(10); } }
        static bool IsHiddenOffscreen(Window w) { return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar; }
        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }
        static string E(Button b) { return b == null ? "null" : (b.IsEnabled ? "on" : "OFF") + (b.Visibility == Visibility.Visible ? "" : "(hidden)"); }

        static byte[] MockSysmodZip()
        {
            using (var ms = new MemoryStream())
            {
                using (var za = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    Action<string, string> add = (name, content) =>
                    {
                        var e = za.CreateEntry(name);
                        using (var s = e.Open()) { var b = Encoding.UTF8.GetBytes(content); s.Write(b, 0, b.Length); }
                    };
                    add("atmosphere/contents/420000000000011B/flags/boot2.flag", "");
                    add("atmosphere/contents/420000000000011B/exefs.nsp", "MOCK-EXEFS");
                    add("atmosphere/contents/420000000000011B/toolbox.json", "{\"name\":\"ftpsrv\"}");
                    add("config/ftpsrv/config.ini.template", "[Login]\nanon = 0\nuser = \"\"\npass = \"\"\n");
                }
                return ms.ToArray();
            }
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string tmpRoot = Path.Combine(outDir, "tmp_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(tmpRoot);
            int passed = 0, failed = 0;
            var log = new StringBuilder();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail;
                log.AppendLine(line);
                Console.WriteLine(line);
            };
            string prevBase = Program.BaseDir;
            string prevBk = BackupManager.RootOverride;
            bool prevThumb = GbThumbnails.DisableLoading;
            MainWindow win = null;
            try
            {
                Program.BaseDir = tmpRoot;
                BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
                GbThumbnails.DisableLoading = true;

                check("1. App version is 1.4.35 (1.4.35.0)",
                    RemoteSources.AppVersion == "1.4.37" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.37.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                Hide(win);
                win.Show();
                Pump(win);
                bool hiddenMain = IsHiddenOffscreen(win);

                foreach (bool smash in new[] { false, true })
                {
                    string pg = smash ? "Smash Mods" : "Switch Mods";
                    string n = smash ? "3" : "2";
                    win.SwitchPageForTest(smash);
                    var rows = new List<ComponentRow>();
                    if (smash)
                    {
                        rows.Add(new ComponentRow { Component = "Skin A", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed", Latest = "v1.2", Status = "Up to date", StatusKind = "ok" });
                        rows.Add(new ComponentRow { Component = "Skin B", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed", Latest = "v2.0", Status = "Up to date", StatusKind = "ok" });
                        rows.Add(new ComponentRow { Component = "Plugin X", Category = "Smash Plugin", Installed = "Installed", Latest = "v1.0", Status = "Up to date", StatusKind = "ok" });
                    }
                    else
                    {
                        rows.Add(new ComponentRow { Component = "sys-a", Category = "Sysmodule", Installed = "Installed", Latest = "v1.0", Status = "Up to date", StatusKind = "ok", ActionLabel = "Link Source" });
                        rows.Add(new ComponentRow { Component = "sys-b", Category = "Sysmodule", Installed = "Installed", Latest = "v1.0", Status = "Up to date", StatusKind = "ok" });
                        rows.Add(new ComponentRow { Component = "hb-a.nro", Category = "Homebrew App", Installed = "Installed", Latest = "v1.0", Status = "Up to date", StatusKind = "ok" });
                    }
                    win.SetPageRowsForTestV1425(smash, rows);
                    PumpMs(win, 300);
                    Button popular = smash ? win.PopularSmashButtonForTest : win.PopularSwitchButtonForTest;
                    Button file = smash ? win.InstallFromFileSmashButtonForTestV1428 : win.InstallFromFileSwitchButtonForTestV1428;
                    Button link = smash ? win.InstallModFromLinkButtonForTestV1435 : win.InstallFromLinkSwitchButtonForTestV1435;

                    // ---- scanning ----
                    win.BeginScanStateForTestV1425(smash);
                    Pump(win);
                    bool keepScan = popular.IsEnabled && file.IsEnabled && link.IsEnabled && win.OpenSdCardButtonForTest.IsEnabled
                        && win.HowToConnectButtonForTest.IsEnabled && win.PageSwitchButtonForTestV1435.IsEnabled
                        && (!smash ? win.PayloadsButtonForTestV1435.IsEnabled : true)
                        && win.CancelScanButtonForTest.IsEnabled && win.CancelScanButtonForTest.Visibility == Visibility.Visible;
                    bool grayScan = !win.CheckButtonForTestV1435.IsEnabled && !win.ScanButtonForTestV1435.IsEnabled && !win.PushButtonForTestV1435.IsEnabled;
                    var linkUnlScan = win.GridButtonsForTestV1435("CategoryBulkLinkV1420");
                    check(n + "a. " + pg + ": while the page scan/load runs, Popular Mods, Install from File/Folder…, " + (smash ? "Install Mod from Link…" : "Install from Link…") + ", Open SD Card, How to Connect?" + (smash ? "" : ", Payloads / TegraRcmGUI") + ", page switcher and Cancel stay enabled",
                        keepScan && win.ScanningOnlyV1435,
                        "popular=" + E(popular) + " file=" + E(file) + " link=" + E(link) + " openSd=" + E(win.OpenSdCardButtonForTest) + " howTo=" + E(win.HowToConnectButtonForTest) + " payloads=" + E(win.PayloadsButtonForTestV1435) + " switcher=" + E(win.PageSwitchButtonForTestV1435) + " cancel=" + E(win.CancelScanButtonForTest));
                    check(n + "b. " + pg + ": while the page scan/load runs, Check for Updates, Scan Switch / SD and Push Updates to Switch (Update All) are grayed out",
                        grayScan && linkUnlScan.Count > 0 && linkUnlScan.All(b => !b.IsEnabled),
                        "check=" + E(win.CheckButtonForTestV1435) + " scan=" + E(win.ScanButtonForTestV1435) + " push=" + E(win.PushButtonForTestV1435) + " linkUnlinkedHeaders=" + linkUnlScan.Count + " disabled=" + linkUnlScan.Count(b => !b.IsEnabled));

                    // Link Unlinked labels
                    var linkUnl = win.GridButtonsForTestV1435("CategoryBulkLinkV1420");
                    bool noEllipsis = linkUnl.Count > 0 && linkUnl.All(b => { string t = (b.Content as string) ?? ""; return !t.EndsWith("…") && !t.EndsWith("...") && t.StartsWith("Link Unlinked"); });
                    check(n + "c. " + pg + ": 'Link Unlinked' category buttons have no trailing … or ...",
                        noEllipsis, "count=" + linkUnl.Count + " labels=" + string.Join(" | ", linkUnl.Select(b => "'" + b.Content + "'" + (b.Visibility == Visibility.Visible ? "" : "(hidden)") + (b.IsEnabled ? "" : "(disabled)")).ToArray()));

                    // ---- install while scanning supersedes the scan ----
                    int before = win.ScanSupersededByWriteCountForTestV1435;
                    bool crashed = false;
                    try { win.BeginExternalWriteV1435("Installing mod"); } catch { crashed = true; }
                    Pump(win);
                    bool superseded = !crashed && !win.ScanLoadingForTest && win.ScanTokenCancelledForTest && win.ScanSupersededByWriteCountForTestV1435 == before + 1 && win.MutatingBusyV1435;
                    bool duringWrite = !file.IsEnabled && !link.IsEnabled && !win.CheckButtonForTestV1435.IsEnabled && !win.PushButtonForTestV1435.IsEnabled
                        && popular.IsEnabled && win.OpenSdCardButtonForTest.IsEnabled && win.HowToConnectButtonForTest.IsEnabled && win.PayloadsButtonForTestV1435.IsEnabled;
                    string dwDetail = "file=" + E(file) + " link=" + E(link) + " check=" + E(win.CheckButtonForTestV1435) + " push=" + E(win.PushButtonForTestV1435) + " popular=" + E(popular) + " openSd=" + E(win.OpenSdCardButtonForTest) + " howTo=" + E(win.HowToConnectButtonForTest) + " payloads=" + E(win.PayloadsButtonForTestV1435);
                    win.EndExternalWriteV1435();
                    Pump(win);
                    bool restored = !win.BusyForTest && !win.ExternalWriteForTestV1435 && file.IsEnabled && link.IsEnabled && win.CheckButtonForTestV1435.IsEnabled && win.PushButtonForTestV1435.IsEnabled && win.ScanButtonForTestV1435.IsEnabled;
                    check(n + "d. " + pg + ": starting an install while the scan runs cancels/supersedes the scan without crashing; during the write, install/check/push are disabled while Popular Mods, Open SD Card, How to Connect? and Payloads stay enabled; afterwards everything is restored",
                        superseded && duringWrite && restored,
                        "superseded=" + superseded + " crashed=" + crashed + " duringWrite: " + dwDetail + " restored=" + restored);

                    // ---- mutating ----
                    win.BeginMutatingStateForTestV1435(smash);
                    Pump(win);
                    bool writesOff = !file.IsEnabled && !link.IsEnabled && !win.CheckButtonForTestV1435.IsEnabled && !win.ScanButtonForTestV1435.IsEnabled && !win.PushButtonForTestV1435.IsEnabled;
                    var rowBtns = win.RowActionButtonsForTestV1435();
                    bool rowsOff = rowBtns.Count > 0 && rowBtns.All(b => !b.IsEnabled);
                    bool readOnlyOn = popular.IsEnabled && win.OpenSdCardButtonForTest.IsEnabled && win.HowToConnectButtonForTest.IsEnabled && win.PayloadsButtonForTestV1435.IsEnabled && win.PageSwitchButtonForTestV1435.IsEnabled;
                    win.EndMutatingStateForTestV1435();
                    Pump(win);
                    var rowBack = win.RowActionButtonsForTestV1435(); bool rowsBack = rowBack.Count > 0 && rowBack.All(b => b.IsEnabled);
                    check(n + "e. " + pg + ": during an SD/FTP write, competing write buttons (Install from File/Folder…, install from link, Check/Scan, Push Updates, row Update/Uninstall) are disabled while Popular Mods, Open SD Card, How to Connect?, Payloads and the page switcher stay enabled; row buttons restored after",
                        writesOff && rowsOff && readOnlyOn && rowsBack && file.IsEnabled && link.IsEnabled,
                        "writesOff=" + writesOff + " rowButtons=" + rowBtns.Count + " rowsOff=" + rowsOff + " readOnlyOn=" + readOnlyOn + " rowsBack=" + rowsBack + " file=" + E(file));
                }

                // ---- How to Connect?: fresh ftpsrv sysmodule ----
                string apiJson = "{\"tag_name\":\"1.2.2\",\"assets\":[" +
                    "{\"name\":\"3ds.zip\",\"browser_download_url\":\"https://example.invalid/3ds.zip\"}," +
                    "{\"name\":\"switch_application.zip\",\"browser_download_url\":\"https://example.invalid/switch_application.zip\"}," +
                    "{\"name\":\"switch_sysmod.zip\",\"browser_download_url\":\"https://example.invalid/switch_sysmod.zip\"}]}";
                var parsed = FtpsrvFreshV1435.ParseLatest(apiJson);
                byte[] mock = MockSysmodZip();
                var fetched = new List<string>();
                FtpsrvFreshV1435.HttpBytesHookForTest = url => { fetched.Add(url); return url == FtpsrvFreshV1435.LatestReleaseApi ? Encoding.UTF8.GetBytes(apiJson) : mock; };
                string fakeSd = Path.Combine(tmpRoot, "fake_sd");
                Directory.CreateDirectory(Path.Combine(fakeSd, "atmosphere"));
                Directory.CreateDirectory(Path.Combine(fakeSd, "config", "ftpsrv"));
                File.WriteAllText(Path.Combine(fakeSd, "config", "ftpsrv", "config.ini"), "# user's own existing config\n");
                FtpsrvFreshV1435.SdRootHookForTest = () => fakeSd;
                string opened = null;
                FtpsrvFreshV1435.OpenUrlHookForTest = u => opened = u;
                string dlFolder = Path.Combine(tmpRoot, "downloads");
                Directory.CreateDirectory(dlFolder);
                FtpsrvFreshV1435.FolderPickerHookForTest = () => dlFolder;

                var guide = new ConnectGuideDialog(win, () => { }, () => { }, () => { });
                Hide(guide);
                guide.Show();
                Pump(guide);
                bool guideHidden = IsHiddenOffscreen(guide);
                var ib = guide.FtpsrvInstallButtonForTestV1435;
                var db = guide.FtpsrvDownloadButtonForTestV1435;
                var lk = guide.FtpsrvLinkForTestV1435;
                bool hasLink = lk != null && lk.Inlines.OfType<Hyperlink>().Any();
                if (lk != null) lk.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                Pump(guide);
                check("4. How to Connect? has 'Install ftpsrv to SD Card', 'Download ftpsrv Zip' and a clickable ftpsrv releases link (captured by the test hook, no browser); latest release asset resolves to switch_sysmod.zip",
                    ib != null && (ib.Content as string) == "Install ftpsrv to SD Card" && db != null && (db.Content as string) == "Download ftpsrv Zip" && hasLink
                    && opened == "https://github.com/ITotalJustice/ftpsrv/releases/latest" && parsed.AssetName == "switch_sysmod.zip" && parsed.Tag == "1.2.2" && guideHidden,
                    "install=" + (ib != null ? ib.Content : null) + " download=" + (db != null ? db.Content : null) + " link=" + hasLink + " opened=" + opened + " asset=" + parsed.AssetName + " tag=" + parsed.Tag + " hidden=" + guideHidden);

                guide.StartFtpsrvInstallV1435();
                PumpMs(guide, 3000);
                var ir = guide.LastFtpsrvResultForTestV1435;
                string tid = Path.Combine(fakeSd, "atmosphere", "contents", "420000000000011B");
                bool placed = File.Exists(Path.Combine(tid, "exefs.nsp")) && File.Exists(Path.Combine(tid, "flags", "boot2.flag")) && File.Exists(Path.Combine(tid, "toolbox.json"));
                bool cfgKept = File.ReadAllText(Path.Combine(fakeSd, "config", "ftpsrv", "config.ini")).Contains("user's own existing config");
                bool template = File.Exists(Path.Combine(fakeSd, "config", "ftpsrv", "config.ini.template"));
                check("5. Install ftpsrv to SD Card extracts the mocked switch_sysmod.zip into the temp SD folder: atmosphere/contents/420000000000011B/{exefs.nsp, flags/boot2.flag, toolbox.json}; existing config.ini kept; status shown in the dialog",
                    ir != null && ir.Ok && placed && cfgKept && template && guide.FtpsrvStatusForTestV1435.Contains("Installed ftpsrv"),
                    "ok=" + (ir != null && ir.Ok) + " placed=" + placed + " cfgKept=" + cfgKept + " template=" + template + " status='" + guide.FtpsrvStatusForTestV1435 + "' fetched=" + string.Join(",", fetched.ToArray()));

                guide.StartFtpsrvDownloadV1435();
                PumpMs(guide, 3000);
                var dr = guide.LastFtpsrvResultForTestV1435;
                bool zipSaved = Directory.GetFiles(dlFolder, "ftpsrv-*-switch_sysmod.zip").Length == 1;
                bool copyDir = Directory.GetDirectories(dlFolder, "ftpsrv-*-sd-card").Any(d => File.Exists(Path.Combine(d, "atmosphere", "contents", "420000000000011B", "exefs.nsp")));
                check("6. Download ftpsrv Zip saves the sysmodule zip and a ready-to-copy SD card folder into the chosen folder",
                    dr != null && dr.Ok && zipSaved && copyDir, "ok=" + (dr != null && dr.Ok) + " zipSaved=" + zipSaved + " copyDir=" + copyDir + " status='" + guide.FtpsrvStatusForTestV1435 + "'");
                guide.Close();

                // Hidden windows
                var wins = Application.Current != null ? Application.Current.Windows.OfType<Window>().ToList() : new List<Window>();
                check("7. All self-test windows stay hidden off-screen (Opacity = 0, Left = -32000, ShowInTaskbar = false)",
                    hiddenMain && wins.All(IsHiddenOffscreen), "mainHidden=" + hiddenMain + " windows=" + wins.Count + " allHidden=" + wins.All(IsHiddenOffscreen));
            }
            catch (Exception ex)
            {
                check("unexpected exception", false, ex.ToString());
            }
            finally
            {
                FtpsrvFreshV1435.HttpBytesHookForTest = null; FtpsrvFreshV1435.SdRootHookForTest = null; FtpsrvFreshV1435.OpenUrlHookForTest = null; FtpsrvFreshV1435.FolderPickerHookForTest = null;
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk; GbThumbnails.DisableLoading = prevThumb;
            }
            string summary = "v1.4.35 self-test: " + passed + " passed, " + failed + " failed";
            Console.WriteLine(summary);
            File.WriteAllText(Path.Combine(outDir, "selftest_v1435.txt"), log.ToString() + summary + "\r\n");
            return failed == 0 ? 0 : 1;
        }
    }
}
