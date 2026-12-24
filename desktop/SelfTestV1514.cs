// v1.5.14 self-tests: crash log decoder, fighter slot grid, loadout export/import, SD storage & junk cleaner,
// SD health check, RCM dongle sync, plus the Tools menu. Uses isolated temp mock folders only.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1514
    {
        static List<string> log = new List<string>();
        static int pass, fail;
        static void check(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.Add((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " | " + detail));
        }
        static void Pump(System.Windows.Threading.DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { })); }
        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }
        static void W(string p, string t) { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, t); }
        static void WB(string p, int n) { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, new byte[n]); }

        public static int Run(string outDir)
        {
            try { Directory.CreateDirectory(outDir); } catch { }
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v1514_" + Guid.NewGuid().ToString("N"));
            string sd = Path.Combine(tmp, "sd");
            try
            {
                Directory.CreateDirectory(sd);
                TestCrash(sd, tmp);
                TestSlots(Path.Combine(tmp, "slotsd"));
                TestLoadout(Path.Combine(tmp, "loadsd"), tmp);
                TestStorage(Path.Combine(tmp, "storesd"));
                TestHealth(Path.Combine(tmp, "healthsd"));
                TestDongle(Path.Combine(tmp, "dongle"), tmp);
                TestUi();
                TestMusic(Path.Combine(tmp, "musicsd"), tmp);
                TestSysmodules(Path.Combine(tmp, "syssd"));
                TestHekate(Path.Combine(tmp, "hekatesd"));
                TestWifiSafe(Path.Combine(tmp, "wifisd"));
                TestAlbum(Path.Combine(tmp, "albumsd"), tmp);
                TestTray(tmp);
            }
            catch (Exception ex) { check("v1.5.14 self-test crashed", false, ex.ToString()); }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            log.Add("SUMMARY: " + pass + " passed, " + fail + " failed");
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v1514.log"), log.ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }

        static void TestCrash(string sd, string tmp)
        {
            try
            {
                string cr = Path.Combine(sd, "atmosphere", "crash_reports");
                string fr = Path.Combine(sd, "atmosphere", "fatal_reports");
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere", "contents", "420000000000000B", "flags"));
                W(Path.Combine(sd, "atmosphere", "contents", "420000000000000B", "flags", "boot2.flag"), "");
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere", "contents", "420000000007E51A"));
                string a = Path.Combine(cr, "01006a800016e000_001.log");
                W(a, "Atmosphère Crash Report\nProgram ID:  01006a800016e000\nError Description:  2168-0002 (0x4a8)\nResult:      0x4a8\n");
                string b = Path.Combine(cr, "420000000000000b_002.log");
                W(b, "Program ID: 420000000000000b\nProcess Name: sys-patch\nError Description: 2168-0006 (0x6a8)\n");
                string c = Path.Combine(fr, "fatal_003.log");
                W(c, "Title ID: 420000000007e51a\nError Code: 2002-0257\n");
                File.SetLastWriteTime(a, new DateTime(2026, 12, 20, 10, 0, 0));
                File.SetLastWriteTime(b, new DateTime(2026, 12, 21, 10, 0, 0));
                File.SetLastWriteTime(c, new DateTime(2026, 12, 19, 10, 0, 0));
                var list = CrashLogDecoderV1514.Scan(sd);
                bool count = list.Count == 3;
                bool newestFirst = count && list[0].FileName == "420000000000000b_002.log";
                var smash = list.FirstOrDefault(x => x.TitleId == "01006A800016E000");
                var sysp = list.FirstOrDefault(x => x.TitleId == "420000000000000B");
                var ovl = list.FirstOrDefault(x => x.TitleId == "420000000007E51A");
                bool names = smash != null && smash.CulpritName == "Super Smash Bros. Ultimate" && sysp != null && sysp.CulpritName.StartsWith("sys-patch")
                    && ovl != null && ovl.CulpritName == "nx-ovlloader"
                    && CrashLogDecoderV1514.ResolveTitleName(sd, "420000000000011B") == "ftpsrv" && CrashLogDecoderV1514.ResolveTitleName(sd, "00FF0000A11CE0FF") == "Horizon-OC";
                bool errs = smash != null && smash.ErrorCode == "2168-0002" && smash.ErrorText.IndexOf("data abort", StringComparison.Ordinal) >= 0
                    && sysp != null && sysp.ErrorText.IndexOf("trap", StringComparison.Ordinal) >= 0
                    && ovl != null && ovl.ErrorCode == "2002-0257" && ovl.ErrorText.StartsWith("Kernel");
                bool srcs = smash != null && smash.Source == "atmosphere/crash_reports" && ovl != null && ovl.Source == "atmosphere/fatal_reports";
                bool kind = sysp != null && sysp.CulpritKind == "sysmodule" && smash != null && smash.CulpritKind == "game";
                string dis = sysp != null ? CrashLogDecoderV1514.DisableCulpritLocal(sd, sysp) : "";
                bool disabled = !File.Exists(Path.Combine(sd, "atmosphere", "contents", "420000000000000B", "flags", "boot2.flag"))
                    && File.Exists(Path.Combine(sd, "atmosphere", "contents", "420000000000000B", "flags", "boot2.flag.disabled"));
                string sum = smash != null ? smash.Summary() : "";
                bool summary = sum.IndexOf("Super Smash Bros. Ultimate", StringComparison.Ordinal) >= 0 && sum.IndexOf("2168-0002", StringComparison.Ordinal) >= 0;
                check("1. Crash Log Decoder: reads atmosphere/crash_reports + fatal_reports, newest first, maps Program IDs (Smash, sys-patch, nx-ovlloader, ftpsrv, Horizon-OC) and error codes (2168-0002 data abort, 2002-0257 kernel) to plain English, identifies sysmodule culprits, Disable Culprit renames boot2.flag -> boot2.flag.disabled, summary text includes culprit + code",
                    count && newestFirst && names && errs && srcs && kind && disabled && summary,
                    "count=" + list.Count + " newestFirst=" + newestFirst + " names=" + names + " errs=" + errs + " srcs=" + srcs + " kind=" + kind + " disabled=" + disabled + " summary=" + summary + " dis='" + dis + "' smashErr='" + (smash != null ? smash.ErrorText : "-") + "'");
            }
            catch (Exception ex) { check("1. crash decoder", false, ex.ToString()); }
        }

        static void MakeSlot(string sd, string mod, string fighter, string slot, bool disabled)
        {
            string d = Path.Combine(sd, "ultimate", disabled ? "disabled_mods" : "mods", mod, "fighter", fighter, "model", "body", slot);
            Directory.CreateDirectory(d);
            File.WriteAllBytes(Path.Combine(d, "model.numatb"), new byte[10]);
        }

        static void TestSlots(string sd)
        {
            try
            {
                MakeSlot(sd, "MarioRed", "mario", "c00", false);
                MakeSlot(sd, "MarioBlue", "mario", "c01", false);
                MakeSlot(sd, "MarioExtra", "mario", "c08", true);
                MakeSlot(sd, "KirbyHat", "kirby", "c03", false);
                var fighters = FighterSlotsV1514.Fighters(sd);
                bool f = fighters.Count == 2 && fighters.Contains("mario") && fighters.Contains("kirby");
                bool names = FighterSlotsV1514.DisplayName("mario") == "Mario" && FighterSlotsV1514.DisplayName("samusd") == "Dark Samus" && FighterSlotsV1514.DisplayName("ptrainer").StartsWith("Pok");
                var all = FighterSlotsV1514.ScanAll(sd);
                var slots = FighterSlotsV1514.SlotsFor(all, "mario");
                bool eight = Enumerable.Range(0, 8).All(i => slots.Contains("c0" + i)) && slots.Contains("c08");
                string sw = FighterSlotsV1514.SwapSlots(sd, "mario", "c00", "c01");
                var after = FighterSlotsV1514.ScanAll(sd);
                bool swapped = after.Any(e => e.ModName == "MarioRed" && e.Slot == "c01") && after.Any(e => e.ModName == "MarioBlue" && e.Slot == "c00")
                    && !after.Any(e => e.ModName == "MarioRed" && e.Slot == "c00");
                var red = after.First(e => e.ModName == "MarioRed");
                string dmsg = FighterSlotsV1514.SetEnabled(red, false, sd);
                bool dis = Directory.Exists(Path.Combine(sd, "ultimate", "disabled_mods", "MarioRed")) && !Directory.Exists(Path.Combine(sd, "ultimate", "mods", "MarioRed"));
                var red2 = FighterSlotsV1514.ScanAll(sd).First(e => e.ModName == "MarioRed");
                FighterSlotsV1514.SetEnabled(red2, true, sd);
                bool en = Directory.Exists(Path.Combine(sd, "ultimate", "mods", "MarioRed"));
                var kirby = FighterSlotsV1514.ScanAll(sd).First(e => e.ModName == "KirbyHat");
                string un = FighterSlotsV1514.Uninstall(kirby, sd);
                bool uninst = !Directory.Exists(Path.Combine(sd, "ultimate", "mods", "KirbyHat")) && un.IndexOf("backup", StringComparison.Ordinal) >= 0;
                var extra = all.First(e => e.ModName == "MarioExtra");
                bool extraDisabled = !extra.Enabled;
                check("2. Fighter Slot Grid: lists fighters from installed mods with readable names, shows c00-c07 plus extra c08+ slots, Swap/Move uses the two-phase remapper (c00 <-> c01 across mods), per-slot Enable/Disable moves between ultimate/mods and disabled_mods, Uninstall moves the mod to a backup",
                    f && names && eight && swapped && dis && en && uninst && extraDisabled,
                    "fighters=" + string.Join(",", fighters.ToArray()) + " names=" + names + " eight=" + eight + " swapped=" + swapped + " sw='" + sw + "' dis=" + dis + " en=" + en + " uninst=" + uninst + " extraDisabled=" + extraDisabled);
            }
            catch (Exception ex) { check("2. fighter slots", false, ex.ToString()); }
        }

        static void TestLoadout(string sd, string tmp)
        {
            try
            {
                MakeSlot(sd, "MarioRed", "mario", "c02", false);
                W(Path.Combine(sd, "ultimate", "mods", "MarioRed", "info.toml"), "name = \"Mario Red\"\nurl = \"https://gamebanana.com/mods/12345\"\n");
                MakeSlot(sd, "KirbyOff", "kirby", "c00", true);
                WB(Path.Combine(sd, "skyline", "plugins", "libplugin.nro"), 100);
                WB(Path.Combine(sd, "skyline", "plugins", "temporarily disabled", "off.nro"), 100);
                WB(Path.Combine(sd, "switch", ".overlays", "ovlmenu.ovl"), 100);
                var items = LoadoutV1514.Collect(sd);
                var red = items.FirstOrDefault(i => i.Name == "MarioRed");
                bool collected = items.Count == 5 && red != null && red.Enabled && red.SourceUrl == "https://gamebanana.com/mods/12345" && red.Slots == "mario:c02"
                    && items.Any(i => i.Name == "KirbyOff" && !i.Enabled) && items.Any(i => i.Name == "off.nro" && i.Kind == "plugin" && !i.Enabled) && items.Any(i => i.Name == "ovlmenu.ovl" && i.Kind == "overlay");
                string json = Path.Combine(tmp, "loadout.json");
                LoadoutV1514.ExportJson(sd, json);
                string zip = Path.Combine(tmp, "loadout.zip");
                LoadoutV1514.ExportZip(sd, json, zip);
                bool zipOk = false;
                using (var z = ZipFile.OpenRead(zip)) zipOk = z.GetEntry("loadout.json") != null && z.Entries.Any(e => e.FullName.StartsWith("sd/ultimate/mods/MarioRed/"));
                var parsed = LoadoutV1514.ParseJson(File.ReadAllText(json));
                bool roundtrip = parsed.Count == 5 && parsed.Any(p => p.Name == "MarioRed" && p.SourceUrl == "https://gamebanana.com/mods/12345" && p.Slots == "mario:c02");

                // target SD missing MarioRed and libplugin
                string sd2 = Path.Combine(tmp, "loadsd2");
                MakeSlot(sd2, "KirbyOff", "kirby", "c00", true);
                var prev = LoadoutV1514.Preview(sd2, parsed);
                bool previewOk = prev.Count == 5 && prev.Count(p => p.Installed) == 1 && prev.Any(p => p.Item.Name == "MarioRed" && !p.Installed && p.Status.StartsWith("Will download"));
                // fake downloader writes a zip containing the mod / plugin file
                LoadoutV1514.DownloaderForTest = (url, dest) =>
                {
                    using (var z = ZipFile.Open(dest, ZipArchiveMode.Create)) { var e = z.CreateEntry("fighter/mario/model/body/c02/x.bin"); using (var s = e.Open()) s.WriteByte(1); }
                    return true;
                };
                string inst = LoadoutV1514.InstallMissing(sd2, prev);
                LoadoutV1514.DownloaderForTest = null;
                bool installed = Directory.Exists(Path.Combine(sd2, "ultimate", "mods", "MarioRed", "fighter", "mario"));
                check("3. Loadout Export/Import: export records Smash mods (enabled state, GameBanana source URL, slot assignments), plugins and overlays to .json plus optional .zip backup; import parses the manifest, preview marks already-installed items as skipped, one-click install adds only missing items",
                    collected && zipOk && roundtrip && previewOk && installed,
                    "collected=" + collected + " n=" + items.Count + " zip=" + zipOk + " roundtrip=" + roundtrip + " preview=" + previewOk + " installed=" + installed + " inst='" + inst + "'");
            }
            catch (Exception ex) { check("3. loadout", false, ex.ToString()); }
        }

        static void TestStorage(string sd)
        {
            try
            {
                WB(Path.Combine(sd, "ultimate", "mods", "BigMod", "a.bin"), 50000);
                WB(Path.Combine(sd, "ultimate", "mods", "SmallMod", "a.bin"), 1000);
                WB(Path.Combine(sd, "atmosphere", "package3"), 20000);
                WB(Path.Combine(sd, "Nintendo", "Contents", "x.nca"), 30000);
                WB(Path.Combine(sd, "misc", "other.bin"), 5000);
                WB(Path.Combine(sd, "atmosphere", "crash_reports", "c.log"), 100);
                WB(Path.Combine(sd, "atmosphere", "fatal_reports", "f.bin"), 100);
                WB(Path.Combine(sd, "switch", "leftover.tmp"), 100);
                WB(Path.Combine(sd, "bootloader", "old.bak"), 100);
                WB(Path.Combine(sd, "switch", "._hidden"), 100);
                WB(Path.Combine(sd, "__MACOSX", "switch", "._x"), 100);
                WB(Path.Combine(sd, "Nintendo", "._save"), 100);
                WB(Path.Combine(sd, "ultimate", "mods", "BigMod", "keep.tmp"), 100);
                var rep = SdStorageV1514.Scan(sd);
                bool cats = rep.SmashMods >= 51000 && rep.CfwHomebrew >= 20000 && rep.Nintendo >= 30000 && rep.Other >= 5000;
                bool top = rep.TopMods.Count >= 2 && rep.TopMods[0].Key == "BigMod";
                var junk = SdStorageV1514.FindJunk(sd);
                var names = junk.Select(j => Path.GetFileName(j)).ToList();
                bool junkFound = names.Contains("c.log") && names.Contains("f.bin") && names.Contains("leftover.tmp") && names.Contains("old.bak") && names.Contains("._hidden")
                    && !names.Contains("._save") && !names.Contains("keep.tmp") && !names.Contains("x.nca");
                string clean = SdStorageV1514.CleanJunk(sd, junk);
                bool cleaned = !File.Exists(Path.Combine(sd, "atmosphere", "crash_reports", "c.log")) && !File.Exists(Path.Combine(sd, "switch", "leftover.tmp"))
                    && !Directory.Exists(Path.Combine(sd, "__MACOSX"))
                    && File.Exists(Path.Combine(sd, "Nintendo", "._save")) && File.Exists(Path.Combine(sd, "ultimate", "mods", "BigMod", "keep.tmp")) && File.Exists(Path.Combine(sd, "Nintendo", "Contents", "x.nca"));
                check("4. SD Storage & Cleanup: breakdown by Smash Mods / CFW & Homebrew / Nintendo / Other plus top space-using mods; junk scan finds crash/fatal reports, .tmp/.bak, ._* and __MACOSX but never Nintendo/ or mods; cleanup deletes only junk",
                    cats && top && junkFound && cleaned,
                    "cats=" + cats + " smash=" + rep.SmashMods + " cfw=" + rep.CfwHomebrew + " nin=" + rep.Nintendo + " other=" + rep.Other + " top=" + top + " junkFound=" + junkFound + " junk=[" + string.Join(",", names.ToArray()) + "] cleaned=" + cleaned + " '" + clean + "'");
            }
            catch (Exception ex) { check("4. storage", false, ex.ToString()); }
        }

        static void TestHealth(string sd)
        {
            try
            {
                W(Path.Combine(sd, "bootloader", "hekate_ipl.ini"), "[config]\nautoboot=0\n\n[Atmosphere]\npayload=bootloader/payloads/fusee.bin\n\n[Broken\nbad line\n");
                WB(Path.Combine(sd, "bootloader", "sys", "nyx.bin"), 10);
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                File.SetAttributes(Path.Combine(sd, "atmosphere"), File.GetAttributes(Path.Combine(sd, "atmosphere")) | FileAttributes.Archive);
                SdHealthV1514.FormatOverrideForTest = "exFAT";
                var h1 = SdHealthV1514.Check(sd);
                var fs1 = h1.First(x => x.Name == "Filesystem");
                var ab1 = h1.First(x => x.Name == "Archive bits");
                var ini = h1.First(x => x.Name == "hekate_ipl.ini");
                var nyx = h1.First(x => x.Name == "nyx.bin");
                var db = h1.First(x => x.Name == "Daybreak");
                bool exfat = fs1.Level == "warn" && fs1.Detail.IndexOf("exFAT", StringComparison.Ordinal) >= 0;
                bool arch = ab1.Level == "warn";
                bool iniBad = ini.Level == "warn" && ini.Detail.IndexOf("missing closing", StringComparison.Ordinal) >= 0 && ini.Detail.IndexOf("not a key=value", StringComparison.Ordinal) >= 0 && ini.Detail.IndexOf("missing bootloader/payloads/fusee.bin", StringComparison.Ordinal) >= 0;
                bool nyxOk = nyx.Level == "ok";
                bool dbMissing = db.Level == "warn";
                ArchiveBitFixerV159.Fix(sd);
                W(Path.Combine(sd, "bootloader", "hekate_ipl.ini"), "[config]\nautoboot=0\n\n[Atmosphere]\npayload=bootloader/payloads/fusee.bin\n");
                WB(Path.Combine(sd, "bootloader", "payloads", "fusee.bin"), 10);
                WB(Path.Combine(sd, "switch", "daybreak.nro"), 10);
                File.Delete(Path.Combine(sd, "bootloader", "sys", "nyx.bin"));
                ArchiveBitFixerV159.Fix(sd);   // newly written files carry the Archive bit on Windows; fix again after writing
                SdHealthV1514.FormatOverrideForTest = "FAT32";
                var h2 = SdHealthV1514.Check(sd);
                bool fat = h2.First(x => x.Name == "Filesystem").Level == "ok";
                bool archFixed = h2.First(x => x.Name == "Archive bits").Level == "ok";
                bool iniOk = h2.First(x => x.Name == "hekate_ipl.ini").Level == "ok";
                bool nyxMissing = h2.First(x => x.Name == "nyx.bin").Level == "bad";
                bool dbOk = h2.First(x => x.Name == "Daybreak").Level == "ok";
                SdHealthV1514.FormatOverrideForTest = null;
                check("5. SD Health Check: FAT32 OK vs exFAT warning, archive-bit detection with Fix Archive Bits clearing them, hekate_ipl.ini syntax/boot-entry validation (bad section, bad line, missing payload), nyx.bin and daybreak.nro presence",
                    exfat && arch && iniBad && nyxOk && dbMissing && fat && archFixed && iniOk && nyxMissing && dbOk,
                    "exfat=" + exfat + " arch=" + arch + " iniBad=" + iniBad + " iniDetail='" + ini.Detail + "' nyxOk=" + nyxOk + " dbMissing=" + dbMissing + " fat=" + fat + " archFixed=" + archFixed + " iniOk=" + iniOk + " ini2='" + h2.First(x => x.Name == "hekate_ipl.ini").Detail + "' nyxMissing=" + nyxMissing + " dbOk=" + dbOk);
            }
            catch (Exception ex) { check("5. health", false, ex.ToString()); SdHealthV1514.FormatOverrideForTest = null; }
        }

        static void TestDongle(string dg, string tmp)
        {
            try
            {
                WB(Path.Combine(dg, "USER1", "payload.bin"), 100);
                WB(Path.Combine(dg, "ATMOSPHERE_HEKATE", "payload.bin"), 100);
                WB(Path.Combine(dg, "USER2", "payload.bin"), 100);
                string notDongle = Path.Combine(tmp, "usb_stick");
                WB(Path.Combine(notDongle, "notes.txt"), 10);
                RcmDongleSyncV1514.RootsOverrideForTest = new List<string> { dg, notDongle };
                var found = RcmDongleSyncV1514.Detect();
                bool det = found.Count == 1 && found[0].Slots.Count == 3 && found[0].Slots.Contains("USER1/payload.bin") && found[0].Slots.Contains("ATMOSPHERE_HEKATE/payload.bin");
                string hek = Path.Combine(tmp, "hekate_ctcaer_9.9.9.bin");
                var hb = new byte[2048]; for (int i = 0; i < hb.Length; i++) hb[i] = (byte)(i % 253);
                File.WriteAllBytes(hek, hb);
                string msg = det ? RcmDongleSyncV1514.UpdateToHekate(found[0], hek) : "";
                bool updated = File.ReadAllBytes(Path.Combine(dg, "USER1", "payload.bin")).SequenceEqual(hb) && File.ReadAllBytes(Path.Combine(dg, "ATMOSPHERE_HEKATE", "payload.bin")).SequenceEqual(hb) && File.ReadAllBytes(Path.Combine(dg, "USER2", "payload.bin")).SequenceEqual(hb);
                bool backup = Directory.GetDirectories(dg, "payload_backup_*").Length == 1 && Directory.GetFiles(Directory.GetDirectories(dg, "payload_backup_*")[0], "*.bak").Length == 3;
                RcmDongleSyncV1514.RootsOverrideForTest = null;
                check("6. RCM Dongle Auto-Sync: detects dongle layout (USER1 / ATMOSPHERE_HEKATE payload.bin), ignoresother USB sticks, backs up existing payloads and copies the latest Hekate to every payload slot",
                    det && updated && backup,
                    "det=" + det + " n=" + found.Count + " updated=" + updated + " backup=" + backup + " msg='" + msg + "'");
            }
            catch (Exception ex) { check("6. dongle", false, ex.ToString()); RcmDongleSyncV1514.RootsOverrideForTest = null; }
        }

        static void TestUi()
        {
            MainWindow win = null;
            try
            {
                win = new MainWindow(true);
                Hide(win);
                win.Show(); Pump(win);
                var tb = win.ToolsButtonForTestV1514;
                var hbV171 = win.HelpButtonForTestV171;
                bool tools = tb != null && Convert.ToString(tb.Content) == "Tools ▾" && hbV171 != null && Convert.ToString(hbV171.Content) == "Help ▾";   // v1.7.1: separate "Tools ▾" and "Help ▾" buttons
                var hdr = win.HeaderBorderForTestV1437;
                bool inHeader = tb != null && hdr != null && IsDescendant(tb, hdr);
                win.Width = 1366; Pump(win); win.UpdateLayout();
                double hh = hdr != null ? hdr.ActualHeight : -1;
                bool compact = hh > 50 && hh <= 112.5;
                var dlgs = new List<Window>();
                dlgs.Add(win.BuildCrashLogsDialogV1514());
                dlgs.Add(win.BuildFighterSlotsDialogV1514());
                dlgs.Add(win.BuildLoadoutDialogV1514());
                dlgs.Add(win.BuildStorageDialogV1514());
                dlgs.Add(win.BuildHealthDialogV1514());
                dlgs.Add(win.BuildDongleDialogV1514());
                bool built = dlgs.All(d => d != null && d.Content != null);
                foreach (var d in dlgs) { Hide(d); d.Show(); Pump(d); }
                bool hidden = dlgs.All(d => d.Opacity == 0 && d.Left <= -30000 && !d.ShowInTaskbar);
                foreach (var d in dlgs) { try { d.Close(); } catch { } }
                check("7. Tools menu: single 'Tools ▾' toolbar button (not in the top header) opens Crash Logs, Fighter Slots, Export / Import Loadout, SD Storage & Cleanup, SD Health Check and RCM Dongle dialogs; header stays compact (<= 112px at 1366px); dialogs stay hidden off-screen in self-tests",
                    tools && !inHeader && compact && built && hidden,
                    "tools=" + tools + " inHeader=" + inHeader + " hdr=" + hh.ToString("0.#") + " built=" + built + " hidden=" + hidden);
            }
            catch (Exception ex) { check("7. tools menu", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }
        }


        static byte[] Nus3Sample()
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("NUS3")); w.Write((uint)0x40); w.Write((uint)0); w.Write(Encoding.ASCII.GetBytes("AUDI"));
            w.Write(Encoding.ASCII.GetBytes("PROP")); w.Write((uint)8); w.Write(new byte[8]);
            w.Write(Encoding.ASCII.GetBytes("AUDI")); w.Write((uint)4); w.Write(new byte[4]);
            return ms.ToArray();
        }

        static void TestMusic(string sd, string tmp)
        {
            try
            {
                BgmCatalogV1514.CustomOverridePathForTest = Path.Combine(tmp, "bgm_catalog_custom.json");
                W(BgmCatalogV1514.CustomOverridePathForTest, "{ \"tracks\": [ { \"id\": \"a01_smb_chijyou\", \"name\": \"Ground Theme (Custom)\", \"series\": \"Super Mario\", \"stage\": \"Mushroom Kingdom\" } ] }");
                BgmCatalogV1514.ResetCache();
                int catCount = BgmCatalogV1514.All().Count;
                var c = BgmCatalogV1514.Lookup("bgm_a01_smb_chijyou.nus3audio");
                bool catalog = catCount > 1000 && c != null && c.Name == "Ground Theme (Custom)" && BgmCatalogV1514.Lookup("c01_zld_title") != null;
                string m1 = Path.Combine(sd, "ultimate", "mods", "aaa_music"), m2 = Path.Combine(sd, "ultimate", "mods", "zzz_music");
                string b1 = Path.Combine(m1, "stream;", "sound", "bgm"), b2 = Path.Combine(m2, "stream;", "sound", "bgm");
                Directory.CreateDirectory(b1); Directory.CreateDirectory(b2);
                File.WriteAllBytes(Path.Combine(b1, "bgm_a01_smb_chijyou.nus3audio"), Nus3Sample());
                File.WriteAllBytes(Path.Combine(b1, "bgm_a01_smb_chijyou.nus3bank"), new byte[4]);
                File.WriteAllBytes(Path.Combine(b1, "bgm_c01_zld_title.nus3audio"), Nus3Sample());
                File.WriteAllBytes(Path.Combine(b2, "bgm_a01_smb_chijyou.nus3audio"), Nus3Sample());
                W(Path.Combine(m1, "ui", "message", "msg_bgm+us_en.msbt"), "MsgStdBn");
                W(Path.Combine(m2, "ui", "message", "msg_bgm+us_en.msbt"), "MsgStdBn");
                var tracks = MusicManagerV1514.Scan(sd);
                var conf = MusicManagerV1514.Conflicts(tracks);
                var winner = tracks.FirstOrDefault(t => t.TrackId == "a01_smb_chijyou" && t.Winner);
                bool indexed = tracks.Count == 3 && tracks.All(t => t.FilePath.Contains("stream;"));
                bool conflict = conf.Count == 1 && conf[0].Contains("winner: zzz_music") && winner != null && winner.ModName == "zzz_music";
                bool binColl = MusicManagerV1514.BinaryCollisions(sd).Any(x => x.Contains("msg_bgm+us_en.msbt"));
                bool named = tracks.Any(t => t.TrackId == "c01_zld_title" && t.Series.Length > 0 && t.SongName.Length > 0);
                // titles
                W(MusicManagerV1514.XmsbtPath(m1), "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<xmsbt>\n\t<entry label=\"bgm_title_other\">\n\t\t<text>Keep Me</text>\n\t</entry>\n</xmsbt>\n");
                MusicManagerV1514.WriteTitle(m1, "a01_smb_chijyou", "My <Theme> & \"Song\"");
                string back = MusicManagerV1514.ReadTitle(m1, "a01_smb_chijyou");
                string xml = File.ReadAllText(MusicManagerV1514.XmsbtPath(m1));
                bool title = back == "My <Theme> & \"Song\"" && xml.Contains("&lt;Theme&gt; &amp;") && xml.Contains("Keep Me") && !File.Exists(MusicManagerV1514.XmsbtPath(m1) + ".tmp_autoupdater");
                // swap a01 <-> c01 inside m1, bank and title follow
                string sw = MusicManagerV1514.SwapSlot(m1, "stream;/sound/bgm", "a01_smb_chijyou", "c01_zld_title");
                bool swapped = File.Exists(Path.Combine(b1, "bgm_c01_zld_title.nus3bank")) && !File.Exists(Path.Combine(b1, "bgm_a01_smb_chijyou.nus3bank"))
                    && MusicManagerV1514.ReadTitle(m1, "c01_zld_title") == "My <Theme> & \"Song\"" && MusicManagerV1514.ReadTitle(m1, "a01_smb_chijyou") == null
                    && Directory.GetFiles(b1, "*.tmp_swap").Length == 0;
                var info = Nus3ParserV1514.Parse(Nus3Sample());
                bool meta = info.Valid && info.Version == "AUDI" && !Nus3ParserV1514.Parse(new byte[] { 1, 2, 3 }).Valid;
                VgmstreamV1514.ToolsDirOverrideForTest = Path.Combine(tmp, "tools_vgm");
                bool vgm = !VgmstreamV1514.Installed && VgmstreamV1514.DecodeArgs("a.nus3audio", "b.wav") == "-l 1 -f 3 -o \"b.wav\" \"a.nus3audio\""
                    && VgmstreamV1514.FindWin64Asset("{ \"assets\": [ { \"browser_download_url\": \"https://github.com/vgmstream/vgmstream/releases/download/r1/vgmstream-linux.zip\" }, { \"browser_download_url\": \"https://github.com/vgmstream/vgmstream/releases/download/r1/vgmstream-win64.zip\" } ] }") == "https://github.com/vgmstream/vgmstream/releases/download/r1/vgmstream-win64.zip";
                VgmstreamV1514.ToolsDirOverrideForTest = null;
                check("8. Smash Music Track Manager: embedded ssbu_bgm_catalog.json (+ bgm_catalog_custom.json override) maps track IDs to song/series, indexes enabled mods' stream;/sound/bgm/*.nus3audio, flags duplicate IDs with the load-order winner and binary msbt collisions, swaps tracks two-phase with .nus3bank and xmsbt title following, edits only one xmsbt entry (escaped, atomic), parses NUS3 headers, and uses on-demand vgmstream-cli (-l 1 -f 3)",
                    catalog && indexed && conflict && binColl && named && title && swapped && meta && vgm,
                    "catalog=" + catalog + " n=" + catCount + " indexed=" + indexed + " conflict=" + conflict + " binColl=" + binColl + " named=" + named + " title=" + title + " swapped=" + swapped + " sw='" + sw + "' meta=" + meta + " vgm=" + vgm);
            }
            catch (Exception ex) { check("8. music", false, ex.ToString()); }
        }

        static void Sys(string sd, string tid, bool enabled, string toolbox)
        {
            string d = Path.Combine(sd, "atmosphere", "contents", tid);
            WB(Path.Combine(d, "exefs.nsp"), 1024);
            Directory.CreateDirectory(Path.Combine(d, "flags"));
            if (enabled) File.WriteAllBytes(Path.Combine(d, "flags", "boot2.flag"), new byte[0]);
            if (toolbox != null) W(Path.Combine(d, "toolbox.json"), toolbox);
        }

        static void TestSysmodules(string sd)
        {
            try
            {
                Sys(sd, "420000000000011B", true, null);
                Sys(sd, "420000000000000B", true, null);
                Sys(sd, "420000000007E51A", false, null);
                Sys(sd, "00FF0000A11CE0FF", true, null);
                Sys(sd, "4200000000074412", true, null);
                Sys(sd, "4200000000001234", true, "{ \"name\": \"My Custom Module\", \"version\": \"1.2\" }");
                WB(Path.Combine(sd, "atmosphere", "contents", "01006A800016E000", "romfs", "x.bin"), 5);
                var list = SysmoduleManagerV1514.List(sd);
                bool names = list.Count == 6 && list.Any(s => s.Name == "ftpsrv") && list.Any(s => s.Name == "sys-patch") && list.Any(s => s.Name == "nx-ovlloader" && !s.Enabled)
                    && list.Any(s => s.Name == "Horizon-OC") && list.Any(s => s.Name == "TriPlayer") && list.Any(s => s.Name == "My Custom Module" && s.Detail == "v1.2");
                double used = SysmoduleManagerV1514.UsedMb(list);
                var ovl = list.First(s => s.Name == "nx-ovlloader");
                string warnBefore = SysmoduleManagerV1514.BudgetWarning(list, ovl);
                string dis = SysmoduleManagerV1514.SetEnabled(sd, "4200000000074412", false);
                bool disabled = !File.Exists(Path.Combine(sd, "atmosphere", "contents", "4200000000074412", "flags", "boot2.flag")) && File.Exists(Path.Combine(sd, "atmosphere", "contents", "4200000000074412", "flags", "boot2.flag.disabled"));
                double used2 = SysmoduleManagerV1514.UsedMb(SysmoduleManagerV1514.List(sd));
                SysmoduleManagerV1514.SetEnabled(sd, "420000000007E51A", true);
                bool enabled = File.Exists(Path.Combine(sd, "atmosphere", "contents", "420000000007E51A", "flags", "boot2.flag"));
                // push over budget
                var heavy = new List<SysmoduleV1514> { new SysmoduleV1514 { Enabled = true, EstRamMb = 17 }, new SysmoduleV1514 { Enabled = false, EstRamMb = 3 } };
                bool warn = SysmoduleManagerV1514.BudgetWarning(heavy, heavy[1]).Contains("safe sysmodule RAM budget") && SysmoduleManagerV1514.BudgetWarning(heavy, null) == "";
                check("9. Sysmodule RAM Budget & boot2.flag Manager: lists atmosphere/contents sysmodules with known names (ftpsrv, sys-patch, nx-ovlloader, Horizon-OC, TriPlayer) and toolbox.json names, toggles boot2.flag <-> boot2.flag.disabled, estimates RAM against the ~18 MB safe ceiling and warns before enabling too many",
                    names && disabled && enabled && used2 < used && warn,
                    "names=" + names + " count=" + list.Count + " used=" + used + " used2=" + used2 + " disabled=" + disabled + " enabled=" + enabled + " warn=" + warn + " warnBefore='" + warnBefore + "' dis='" + dis + "'");
            }
            catch (Exception ex) { check("9. sysmodules", false, ex.ToString()); }
        }

        static void TestHekate(string sd)
        {
            try
            {
                string orig = "#global comment\n[config]\nautoboot=0\nbootwait=3\nupdater2p=1\n\n[Atmosphere CFW]\npayload=bootloader/payloads/fusee.bin\n{}Custom Label\n\n[Stock]\nfss0=atmosphere/package3\nstock=1\n\n[Lakka]\nl4t=1\nboot_prefixes=/lakka/\n";
                W(HekateEditorV1514.IniPath(sd), orig);
                var ini = HekateEditorV1514.Load(sd);
                bool parsed = ini.BootEntries.Count == 3 && ini.Autoboot == 0 && ini.Bootwait == 3 && ini.BootEntries[0].Label == "Custom Label" && ini.Serialize() == orig;
                ini.MoveEntry(2, -1);
                bool moved = ini.BootEntries[1].Header == "Lakka" && ini.BootEntries[2].Header == "Stock";
                ini.RenameEntry(0, "Atmos Main");
                bool renamed = ini.BootEntries[0].Label == "Atmos Main" && ini.BootEntries[0].Header == "Atmosphere CFW";
                ini.Autoboot = 2; ini.Bootwait = 5;
                string msg = HekateEditorV1514.Save(sd, ini);
                string saved = File.ReadAllText(HekateEditorV1514.IniPath(sd));
                bool savedOk = saved.Contains("#global comment") && saved.Contains("updater2p=1") && saved.Contains("autoboot=2") && saved.Contains("bootwait=5") && saved.Contains("{}Atmos Main")
                    && saved.IndexOf("[Lakka]") < saved.IndexOf("[Stock]") && saved.Contains("[config]");
                bool bak = File.Exists(HekateEditorV1514.IniPath(sd) + ".bak") && File.ReadAllText(HekateEditorV1514.IniPath(sd) + ".bak") == orig;
                check("10. Visual Hekate Boot Menu Editor: parses hekate_ipl.ini preserving [config], comments and keys exactly, lists boot entries with labels, reorders (Up/Down), renames labels, sets autoboot and bootwait, and saves with a hekate_ipl.ini.bak backup",
                    parsed && moved && renamed && savedOk && bak,
                    "parsed=" + parsed + " moved=" + moved + " renamed=" + renamed + " savedOk=" + savedOk + " bak=" + bak + " msg='" + msg + "'");
            }
            catch (Exception ex) { check("10. hekate", false, ex.ToString()); }
        }

        static void TestWifiSafe(string sd)
        {
            try
            {
                string mods = Path.Combine(sd, "ultimate", "mods");
                WB(Path.Combine(mods, "Mario Skin", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 10);
                WB(Path.Combine(mods, "Song Pack", "stream;", "sound", "bgm", "bgm_a02_smb_chika.nus3audio"), 10);
                WB(Path.Combine(mods, "Kirby Moveset", "fighter", "kirby", "param", "vl_kirby.prc"), 10);
                WB(Path.Combine(mods, "Training Modpack", "fighter", "mario", "param", "x.prc"), 10);
                string plug = Path.Combine(sd, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins");
                WB(Path.Combine(plug, "training_modpack.nro"), 10);
                WB(Path.Combine(plug, "smashline_hook.nro"), 10);
                var found = WifiSafeModeV1514.FindUnsafe(sd).Select(x => x.Name).ToList();
                bool detect = found.Contains("Kirby Moveset") && found.Contains("Training Modpack") && found.Contains("training_modpack.nro") && !found.Contains("Mario Skin") && !found.Contains("Song Pack");
                string on = WifiSafeModeV1514.Enable(sd);
                bool disabled = WifiSafeModeV1514.IsActive(sd) && Directory.Exists(Path.Combine(mods, "Mario Skin")) && Directory.Exists(Path.Combine(mods, "Song Pack"))
                    && !Directory.Exists(Path.Combine(mods, "Kirby Moveset")) && Directory.Exists(Path.Combine(sd, "ultimate", "disabled_mods", "Kirby Moveset"))
                    && !File.Exists(Path.Combine(plug, "training_modpack.nro")) && File.Exists(Path.Combine(plug, "training_modpack.nro.disabled"));
                string off = WifiSafeModeV1514.Restore(sd);
                bool restored = !WifiSafeModeV1514.IsActive(sd) && Directory.Exists(Path.Combine(mods, "Kirby Moveset")) && Directory.Exists(Path.Combine(mods, "Training Modpack"))
                    && File.Exists(Path.Combine(plug, "training_modpack.nro")) && File.Exists(Path.Combine(plug, "smashline_hook.nro")) && !File.Exists(Path.Combine(plug, "training_modpack.nro.disabled"));
                check("11. Wi-Fi Safe Mode: finds enabled gameplay-altering mods (moveset / Training Modpack) and non-Wi-Fi-safe plugins, snapshots and disables them in one click while cosmetics and music stay enabled, and Restore Previous Loadout re-enables exactly the snapshot",
                    detect && disabled && restored, "detect=" + detect + " found=[" + string.Join(",", found) + "] disabled=" + disabled + " restored=" + restored + " on='" + on + "' off='" + off + "'");
            }
            catch (Exception ex) { check("11. wifi safe", false, ex.ToString()); }
        }

        static void TestAlbum(string sd, string tmp)
        {
            try
            {
                string alb = Path.Combine(sd, "Nintendo", "Album", "2026", "12", "20");
                WB(Path.Combine(alb, "2026122015300012-E1F771E4C7CE52C71C46A13AB61716EC.jpg"), 100);
                WB(Path.Combine(alb, "2026122016000000-E1F771E4C7CE52C71C46A13AB61716EC.mp4"), 200);
                WB(Path.Combine(alb, "2026122017000000-0123456789ABCDEF0123456789ABCDEF.jpg"), 50);
                WB(Path.Combine(alb, "desktop.ini"), 5);
                string dest = Path.Combine(tmp, "album_pc");
                var items = AlbumImporterV1514.Scan(sd, dest);
                bool scan = items.Count == 3 && items.Count(i => i.Kind == "clip") == 1 && items.Any(i => i.GameName == "Super Smash Bros. Ultimate" && i.Date == "2026-12-20") && items.Any(i => i.GameName.StartsWith("Game 0123"));
                string r1 = AlbumImporterV1514.Import(dest, items);
                bool copied = File.Exists(Path.Combine(dest, "Super Smash Bros. Ultimate", "2026-12-20", "2026122015300012-E1F771E4C7CE52C71C46A13AB61716EC.jpg"))
                    && File.Exists(Path.Combine(dest, "Super Smash Bros. Ultimate", "2026-12-20", "2026122016000000-E1F771E4C7CE52C71C46A13AB61716EC.mp4"));
                var again = AlbumImporterV1514.Scan(sd, dest);
                bool marked = again.All(i => i.AlreadyImported);
                string r2 = AlbumImporterV1514.Import(dest, again);
                bool skipped = r2.StartsWith("Imported 0") && r2.Contains("skipped 3");
                bool sourceIntact = Directory.GetFiles(alb).Length == 4;
                check("12. Screenshot & Clip Album Importer: scans Nintendo/Album, maps the 32-char game ID to game names and the YYYY/MM/DD date, copies .jpg screenshots and .mp4 clips into <GameName>/<YYYY-MM-DD>/, skips already-imported files and never modifies the SD album",
                    scan && copied && marked && skipped && sourceIntact, "scan=" + scan + " copied=" + copied + " marked=" + marked + " skipped=" + skipped + " intact=" + sourceIntact + " r1='" + r1 + "' r2='" + r2 + "'");
            }
            catch (Exception ex) { check("12. album", false, ex.ToString()); }
        }

        static void TestTray(string tmp)
        {
            MainWindow win = null;
            try
            {
                TraySettingV1514.OverridePathForTest = Path.Combine(tmp, "tray_mode.json");
                bool defaultOff = !TraySettingV1514.Load();
                TraySettingV1514.Save(true);
                bool persisted = TraySettingV1514.Load() && Math.Abs(TraySettingV1514.IntervalHours() - 24) < 0.01;
                var none = TrayAlertsV1514.Evaluate(new List<ComponentRow> { new ComponentRow { Component = "Atmosphère", StatusKind = "ok" } }, "");
                var upd = TrayAlertsV1514.Evaluate(new List<ComponentRow> { new ComponentRow { Component = "Atmosphère", StatusKind = "update" }, new ComponentRow { Component = "Hekate", StatusKind = "update" }, new ComponentRow { Component = "Skin", StatusKind = "ok" } }, "");
                var fw = TrayAlertsV1514.Evaluate(new List<ComponentRow>(), "Firmware hold-off warning");
                bool logic = !none.HasAlert && !TrayAlertsV1514.ShouldNotify(none, "") && upd.Updates.Count == 2 && TrayAlertsV1514.ShouldNotify(upd, "")
                    && !TrayAlertsV1514.ShouldNotify(upd, upd.Signature) && fw.HasAlert && fw.Message().Contains("Firmware");
                win = new MainWindow(true); Hide(win); win.Show(); Pump(win);
                win.SetTrayModeV1514(true);
                bool visible = win.TrayVisibleForTestV1514;
                var a1 = win.RunTrayCheckV1514(true);
                int n1 = win.TrayNotificationsForTestV1514;
                win.RunTrayCheckV1514(false);
                bool noDup = win.TrayNotificationsForTestV1514 == n1;
                win.SetTrayModeV1514(false);
                bool off = !win.TrayVisibleForTestV1514 && !TraySettingV1514.Load();
                TraySettingV1514.OverridePathForTest = null;
                check("13. System Tray Mode & alerts: 'Minimize to System Tray & Check for Updates' setting persists (daily default), tray icon uses the app icon with Open / Check Now / Exit, and notifications fire only for real updates or a firmware hold-off warning, without repeating the same alert",
                    defaultOff && persisted && logic && visible && noDup && off && (!a1.HasAlert ? n1 == 0 : n1 == 1),
                    "defaultOff=" + defaultOff + " persisted=" + persisted + " logic=" + logic + " visible=" + visible + " n1=" + n1 + " noDup=" + noDup + " off=" + off);
            }
            catch (Exception ex) { check("13. tray", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }
        }

        static bool IsDescendant(DependencyObject d, DependencyObject root)
        {
            while (d != null) { if (ReferenceEquals(d, root)) return true; d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d); }
            return false;
        }
    }
}
