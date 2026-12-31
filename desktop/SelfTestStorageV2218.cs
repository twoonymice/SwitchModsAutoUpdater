using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{

    // v2.2.18: lean storage retention tests.
    public static class SelfTestStorageV2218
    {
        static string Mk(string root, string rel, int bytes, DateTime utc)
        {
            string p = Path.Combine(root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllBytes(p, new byte[bytes]);
            File.SetLastWriteTimeUtc(p, utc);
            return p;
        }

        static string Snap(string root, string stamp, string action, string modPath, int bytes, DateTime utc)
        {
            string d = Path.Combine(root, stamp + "_" + action);
            Mk(d, modPath, bytes, utc);
            File.WriteAllText(Path.Combine(d, "manifest.txt"), "Switch Mods Auto-Updater backup\r\naction=" + action + "\r\nbackup " + modPath.Replace('\\', '/') + "\r\n");
            Directory.SetLastWriteTimeUtc(d, utc);
            return d;
        }

        public static void Run(Action<string, bool, string> check)
        {
            string root = Path.Combine(Path.GetTempPath(), "sua_storage_test_" + Guid.NewGuid().ToString("N"));
            string app = Path.Combine(root, "app"), tmp = Path.Combine(root, "temp"), la = Path.Combine(root, "local"), outside = Path.Combine(root, "mods_outside");
            DateTime now = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
            try
            {
                Directory.CreateDirectory(app); Directory.CreateDirectory(tmp); Directory.CreateDirectory(la); Directory.CreateDirectory(outside);
                StorageJanitorV2218.BaseDirOverrideForTest = app;
                StorageJanitorV2218.TempDirOverrideForTest = tmp;
                StorageJanitorV2218.LocalAppDataOverrideForTest = la;
                StorageJanitorV2218.BackupRootOverrideForTest = Path.Combine(app, "backups");
                StorageJanitorV2218.NoPrefsForTest = true;
                StorageJanitorV2218.NowOverrideForTest = now;
                StorageJanitorV2218.FreeBytesOverrideForTest = 50L * 1024 * 1024 * 1024;

                string bk = Path.Combine(app, "backups");
                // Black Yoshi: 4 backups, newest first b1..b4. Mario: 1 backup that is 90 days old.
                string b1 = Snap(bk, "2026-12-30_100000", "update_mod_Black Yoshi", "ultimate\\mods\\Black Yoshi\\a.bin", 1000, now.AddDays(-1));
                string b2 = Snap(bk, "2026-12-28_100000", "update_mod_Black Yoshi", "ultimate\\mods\\Black Yoshi\\a.bin", 1000, now.AddDays(-3));
                string b3 = Snap(bk, "2026-12-26_100000", "update_mod_Black Yoshi", "ultimate\\mods\\Black Yoshi\\a.bin", 1000, now.AddDays(-5));
                string b4 = Snap(bk, "2026-11-01_100000", "update_mod_Black Yoshi", "ultimate\\mods\\Black Yoshi\\a.bin", 1000, now.AddDays(-60));
                string m1 = Snap(bk, "2026-10-01_100000", "update_mod_Mario", "ultimate\\mods\\Mario\\a.bin", 1000, now.AddDays(-91));
                // Age: Luigi has 2 backups, the second is 40 days old.
                string l1 = Snap(bk, "2026-12-29_100000", "update_mod_Luigi", "ultimate\\mods\\Luigi\\a.bin", 1000, now.AddDays(-2));
                string l2 = Snap(bk, "2026-11-21_100000", "update_mod_Luigi", "ultimate\\mods\\Luigi\\a.bin", 1000, now.AddDays(-40));
                string uninst = Mk(bk, "uninstalled_mods\\20260101_Old\\x.bin", 10, now.AddDays(-300));
                Mk(app, "custom_sources.json", 10, now);
                Mk(app, "ui_prefs.json", 10, now);
                Mk(app, "settings.json", 10, now);
                string build = Mk(app, "_build_v150\\SwitchModsAutoUpdater.exe", 10, now.AddDays(-100));
                string outsideMod = Mk(outside, "ultimate\\mods\\Kirby\\a.bin", 10, now.AddDays(-100));
                Mk(outside, "emuMMC\\raw.bin", 10, now.AddDays(-100));

                // temp: old and recent
                string tOld = Mk(tmp, "sua_app_update_old\\SwitchModsAutoUpdater-share.zip", 100, now.AddDays(-3));
                string tNew = Mk(tmp, "sua_gb_dl_new\\mod.zip", 100, now.AddHours(-2));
                string tOther = Mk(tmp, "unrelated_folder\\x.bin", 100, now.AddDays(-30));
                string stg = Mk(app, "_staging_startunmodded\\x.bin", 100, now.AddDays(-9));

                // backup_before_*: version kind has 4, fw kind has 1 old
                string bb1 = Mk(app, "backup_before_v139\\a.json", 10, now.AddDays(-1));
                string bb2 = Mk(app, "backup_before_v138\\a.json", 10, now.AddDays(-2));
                string bb3 = Mk(app, "backup_before_v137\\a.json", 10, now.AddDays(-3));
                string bb4 = Mk(app, "backup_before_v136\\a.json", 10, now.AddDays(-4));
                string fw1 = Mk(app, "backup_before_fw_20261219\\a.json", 10, now.AddDays(-12));
                foreach (var d in new[] { "backup_before_v139", "backup_before_v138", "backup_before_v137", "backup_before_v136", "backup_before_fw_20261219" })
                    Directory.SetLastWriteTimeUtc(Path.Combine(app, d), File.GetLastWriteTimeUtc(Directory.GetFiles(Path.Combine(app, d))[0]));

                // old exe copies
                string exeCur = Mk(app, "SwitchModsAutoUpdater.exe", 10, now);
                string r1 = Mk(app, "SwitchModsAutoUpdater_1.6.3.0_running.exe", 10, now.AddDays(-9));
                string r2 = Mk(app, "SwitchModsAutoUpdater_1.6.2.0_running.exe", 10, now.AddDays(-9).AddHours(-1));
                string r3 = Mk(app, "SwitchModsAutoUpdater.pre-v135-running.exe", 10, now.AddDays(-12));
                string r4 = Mk(app, "SwitchModsAutoUpdater.old.v1312.exe", 10, now.AddDays(-11));
                string share = Mk(app, "SwitchModsAutoUpdater-share-v1.3.2.zip", 10, now.AddDays(-12));

                // emulator backups
                string eb = Path.Combine(app, "emulator_state", "ryujinx", "sync_backups");
                string e1 = Mk(eb, "20261230-100000\\a.bin", 10, now.AddDays(-1));
                string e2 = Mk(eb, "20261229-100000\\a.bin", 10, now.AddDays(-2));
                string e3 = Mk(eb, "20261228-100000\\a.bin", 10, now.AddDays(-3));
                string emuMod = Mk(Path.Combine(app, "emulator_state", "ryujinx"), "mods_note.txt", 10, now);

                // caches: skin index kept, expired scan cache removed
                string skin = Mk(app, "scan_cache_v226\\skinindex_v228\\idx.txt", 10, now.AddDays(-100));
                string expired = Mk(app, "scan_cache_v226\\filelists\\old.txt", 10, now.AddDays(-8));
                string fresh = Mk(app, "scan_cache_v226\\filelists\\new.txt", 10, now.AddDays(-1));

                var res = StorageJanitorV2218.Run("test", true);

                bool newestKept = Directory.Exists(b1) && Directory.Exists(m1);
                bool perMod = Directory.Exists(b2) && !Directory.Exists(b3) && !Directory.Exists(b4);
                check("236. v2.2.18 storage: backups keep the latest 2 per mod and always keep the newest backup of each mod (even when older than 30 days)",
                    newestKept && perMod, "b1=" + Directory.Exists(b1) + " b2=" + Directory.Exists(b2) + " b3=" + Directory.Exists(b3) + " b4=" + Directory.Exists(b4) + " mario=" + Directory.Exists(m1));
                check("237. v2.2.18 storage: a backup older than 30 days is removed unless it is the newest of its mod",
                    Directory.Exists(l1) && !Directory.Exists(l2), "l1=" + Directory.Exists(l1) + " l2=" + Directory.Exists(l2));

                // Total cap: pure plan. 3 mods x 2 backups of 400 MB, cap 1000 MB -> oldest non-newest removed, newest of each kept.
                var snaps = new List<StorageJanitorV2218.BackupSnapV2218>();
                string[] mods = { "a", "b", "c" };
                for (int i = 0; i < 3; i++)
                    for (int k = 0; k < 2; k++)
                    {
                        var sn = new StorageJanitorV2218.BackupSnapV2218 { Dir = mods[i] + k, CreatedUtc = now.AddDays(-(i * 2 + k)), Size = 400L * 1024 * 1024 };
                        sn.Mods.Add(mods[i]);
                        snaps.Add(sn);
                    }
                var plan = StorageJanitorV2218.PlanBackupRetention(snaps, 2, 30, 1000L * 1024 * 1024, now);
                bool capOk = plan.Count == 3 && !plan.Contains("a0") && !plan.Contains("b0") && !plan.Contains("c0");
                var planTiny = StorageJanitorV2218.PlanBackupRetention(snaps, 2, 30, 1, now);
                capOk = capOk && planTiny.Contains("a1") && planTiny.Contains("b1") && planTiny.Contains("c1") && !planTiny.Contains("a0") && !planTiny.Contains("b0") && !planTiny.Contains("c0");
                check("238. v2.2.18 storage: the backup total cap removes the oldest first and never the newest backup of a mod", capOk, string.Join(",", plan.ToArray()) + " / " + string.Join(",", planTiny.ToArray()));

                check("239. v2.2.18 storage: temp and staging folders older than 1 day are removed, recent ones and unrelated temp folders stay",
                    !Directory.Exists(Path.GetDirectoryName(tOld)) && File.Exists(tNew) && File.Exists(tOther) && !Directory.Exists(Path.GetDirectoryName(stg)),
                    "old=" + Directory.Exists(Path.GetDirectoryName(tOld)) + " new=" + File.Exists(tNew) + " other=" + File.Exists(tOther) + " staging=" + Directory.Exists(Path.GetDirectoryName(stg)));

                bool before = File.Exists(bb1) && File.Exists(bb2) && !File.Exists(bb3) && !File.Exists(bb4) && File.Exists(fw1);
                bool exe = File.Exists(exeCur) && File.Exists(r1) && !File.Exists(r2) && !File.Exists(r3) && !File.Exists(r4) && !File.Exists(share);
                bool emu = File.Exists(e1) && File.Exists(e2) && !File.Exists(e3) && File.Exists(emuMod);
                bool caches = File.Exists(skin) && !File.Exists(expired) && File.Exists(fresh);
                check("240. v2.2.18 storage: backup_before_* keeps the latest 2 per kind, old _running/old exe copies keep only the previous one, old share zips go, emulator sync backups keep latest 2, expired scan cache goes and the skin index stays",
                    before && exe && emu && caches, "before=" + before + " exe=" + exe + " cur=" + File.Exists(exeCur) + " r1=" + File.Exists(r1) + " r2=" + File.Exists(r2) + " r3=" + File.Exists(r3) + " r4=" + File.Exists(r4) + " share=" + File.Exists(share) + " remaining=" + string.Join(",", Directory.GetFiles(app).Select(Path.GetFileName).ToArray()) + " emu=" + emu + " caches=" + caches);

                var allowed = new List<string> { app, tmp };
                bool prot = !StorageJanitorV2218.CanDelete(Path.Combine(app, "custom_sources.json"), allowed)
                    && !StorageJanitorV2218.CanDelete(Path.Combine(app, "ui_prefs.json"), allowed)
                    && !StorageJanitorV2218.CanDelete(Path.Combine(app, "settings.json"), allowed)
                    && !StorageJanitorV2218.CanDelete(Path.Combine(app, "SwitchModsAutoUpdater.exe"), allowed)
                    && !StorageJanitorV2218.CanDelete(Path.Combine(bk, "uninstalled_mods"), allowed)
                    && !StorageJanitorV2218.CanDelete(outsideMod, allowed)
                    && !StorageJanitorV2218.CanDelete(Path.Combine(outside, "emuMMC"), allowed)
                    && !StorageJanitorV2218.CanDelete(app, allowed)
                    && File.Exists(outsideMod) && File.Exists(uninst) && File.Exists(build) && File.Exists(Path.Combine(app, "custom_sources.json")) && File.Exists(Path.Combine(app, "ui_prefs.json"));
                check("241. v2.2.18 storage: protected files, uninstalled mods, _build_* dev folders, folders outside the app and emuMMC are never deleted", prot, "");

                // Low disk: aggressive cleanup keeps newest per mod, drops the second backup, warns.
                string b2b = Snap(bk, "2026-12-28_110000", "update_mod_Black Yoshi", "ultimate\\mods\\Black Yoshi\\a.bin", 1000, now.AddDays(-3));
                string warned = "";
                Action<string> h = delegate(string w) { warned = w; };
                StorageJanitorV2218.Warning += h;
                StorageJanitorV2218.FreeBytesOverrideForTest = 1L * 1024 * 1024 * 1024;
                var res2 = StorageJanitorV2218.Run("test low disk", false);
                bool skip = StorageJanitorV2218.SkipOptionalCaching;
                StorageJanitorV2218.Warning -= h;
                check("242. v2.2.18 storage: under 2 GB free triggers aggressive cleanup to the newest backup per mod, a non-blocking warning, and pauses optional caching",
                    res2.LowDisk && Directory.Exists(b1) && !Directory.Exists(b2b) && Directory.Exists(m1) && warned.IndexOf("Low disk space", StringComparison.Ordinal) >= 0 && skip,
                    "low=" + res2.LowDisk + " b1=" + Directory.Exists(b1) + " b2=" + Directory.Exists(b2b) + " warn=" + warned + " skip=" + skip);
            }
            catch (Exception ex)
            {
                check("236. v2.2.18 storage tests ran", false, ex.ToString());
            }
            finally
            {
                StorageJanitorV2218.BaseDirOverrideForTest = null;
                StorageJanitorV2218.TempDirOverrideForTest = null;
                StorageJanitorV2218.LocalAppDataOverrideForTest = null;
                StorageJanitorV2218.BackupRootOverrideForTest = null;
                StorageJanitorV2218.NoPrefsForTest = false;
                StorageJanitorV2218.NowOverrideForTest = DateTime.MinValue;
                StorageJanitorV2218.FreeBytesOverrideForTest = -1;
                try { Directory.Delete(root, true); } catch { }
            }
        }
    }
}
