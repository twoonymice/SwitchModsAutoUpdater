// v1.3.1: Smart Starter Essentials Kit — installs only the missing essentials on a blank, stock or partially modded SD card.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public class StarterEssential
    {
        public string Id, Name, CatalogId, Category, Repo;
        public string[] DetectPaths;
        public bool Installed;
        public string DetectedAt = "", Version = "";
        public bool Smash = false;        // v1.3.6: part of the Smash Starter Essentials kit
        public bool Core = true;          // v1.3.6: core essential (pre-checked when missing) vs optional add-on (unchecked)
        public string[] DetectPatterns;   // v1.3.6: plugin filename patterns
        public string ManualNote = "";    // v1.3.6: shown when there is no public release source
        public string Asset = "";         // v1.3.6: release asset placed at a fixed path
        public string PageUrlV200 = "";   // v2.0.0: official page for manual add-ons
        public bool PreChecked { get { return !Installed && Core; } }
    }

    public class StarterTarget
    {
        public string Kind = "";      // sd | ftp | folder
        public string Root = "";      // local path for sd/folder
        public IPushTarget Target;
        public string Describe = "";
    }

    public class StarterInstallResult
    {
        public bool Ok, Refused;
        public string Message = "";
        public List<string> Installed = new List<string>();
        public List<string> Failed = new List<string>();
        public List<string> ProtectedSkipped = new List<string>();
        public List<string> Log = new List<string>();
        public int FilesWritten;
    }

    public static class StarterEssentials
    {
        public static List<StarterEssential> Definitions()
        {
            return new List<StarterEssential>
            {
                new StarterEssential { Id = "atmosphere", Name = "Atmosphère", CatalogId = "atmosphere", Category = "CFW", Repo = "Atmosphere-NX/Atmosphere", DetectPaths = new[] { "atmosphere/package3", "atmosphere/fusee-secondary.bin" } },
                new StarterEssential { Id = "hekate", Name = "Hekate", CatalogId = "hekate", Category = "CFW", Repo = "CTCaer/hekate", DetectPaths = new[] { "bootloader/hekate_ipl.ini", "bootloader/update.bin", "bootloader/sys/nyx.bin" } },
                new StarterEssential { Id = "sys-patch", Name = "sys-patch", CatalogId = "sys-patch", Category = "Patches", Repo = "impeeza/sys-patch", DetectPaths = new[] { "atmosphere/contents/420000000000000B/exefs.nsp", "switch/.overlays/sys-patch-overlay.ovl" } },
                new StarterEssential { Id = "ftpsrv", Name = "ftpsrv", CatalogId = "ftpsrv", Category = "Sysmodule", Repo = "ITotalJustice/ftpsrv", DetectPaths = new[] { "atmosphere/contents/420000000000011B/exefs.nsp", "switch/ftpsrv/ftpsrv.nro" } },
                new StarterEssential { Id = "nx-ovlloader", Name = "nx-ovlloader", CatalogId = "nx-ovlloader", Category = "Sysmodule", Repo = "ppkantorski/nx-ovlloader", DetectPaths = new[] { "atmosphere/contents/420000000007E51A/exefs.nsp" } },
                new StarterEssential { Id = "ultrahand", Name = "Ultrahand Overlay", CatalogId = "ultrahand", Category = "Overlay", Repo = "ppkantorski/Ultrahand-Overlay", DetectPaths = new[] { "switch/.overlays/ovlmenu.ovl" } },
                new StarterEssential { Id = "switchupdater-ovl", Name = "SwitchUpdater.ovl", CatalogId = "switchupdater-ovl", Category = "Overlay", Repo = "twoonymice/SwitchUpdaterOverlay", DetectPaths = new[] { "switch/.overlays/SwitchUpdater.ovl" } },
            };
        }

        // Removable / FAT32 / exFAT drives, never the Windows system drive.
        public static List<string> CandidateDrives()
        {
            var res = new List<string>();
            string sys = (Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\").ToUpperInvariant();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string root = d.RootDirectory.FullName;
                    if (root.ToUpperInvariant() == sys) continue;
                    string fs = ""; try { fs = d.DriveFormat ?? ""; } catch { }
                    bool fat = fs.IndexOf("FAT", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (d.DriveType == DriveType.Removable || fat) res.Add(root);
                }
                catch { }
            }
            return res;
        }

        public static string DescribeDrive(string root)
        {
            try
            {
                var d = new DriveInfo(root);
                string label = ""; try { label = d.VolumeLabel; } catch { }
                string fs = ""; try { fs = d.DriveFormat; } catch { }
                bool nintendo = Directory.Exists(Path.Combine(root, "Nintendo"));
                bool atmo = Directory.Exists(Path.Combine(root, "atmosphere"));
                string hint = atmo ? "has atmosphere/" : nintendo ? "stock Switch SD (Nintendo/ only)" : "blank / no Switch folders";
                return root + "  " + (label.Length > 0 ? "[" + label + "] " : "") + fs + "  — " + hint + "  (" + (d.AvailableFreeSpace / 1073741824.0).ToString("N1") + " GB free)";
            }
            catch { return root; }
        }

        static string TryVersion(IPushTarget t, StarterEssential e, string at)
        {
            try
            {
                if (e.Id == "atmosphere")
                {
                    string s = t.ReadText("atmosphere/package3") ?? "";
                    var m = System.Text.RegularExpressions.Regex.Match(s, @"Atmosph.re v?(\d+\.\d+\.\d+)");
                    return m.Success ? m.Groups[1].Value : "";
                }
                if (e.Id == "sys-patch" || e.Id == "ftpsrv" || e.Id == "nx-ovlloader")
                {
                    int slash = at.LastIndexOf('/');
                    string tb = (slash > 0 ? at.Substring(0, slash) : "") ;
                    if (e.Id != "sys-patch")
                    {
                        string txt = t.ReadText("atmosphere/contents/" + (e.Id == "ftpsrv" ? "420000000000011B" : "420000000007E51A") + "/toolbox.json") ?? "";
                        var m = System.Text.RegularExpressions.Regex.Match(txt, "\"version\"\\s*:\\s*\"([^\"]+)\"");
                        return m.Success ? m.Groups[1].Value : "";
                    }
                }
            }
            catch { }
            return "";
        }

        // Scans the target and marks each essential installed/missing. Works on blank SD cards (nothing exists yet).
        public static List<StarterEssential> Detect(IPushTarget t)
        {
            var list = Definitions();
            foreach (var e in list)
            {
                e.Installed = false; e.DetectedAt = ""; e.Version = "";
                if (t == null) continue;
                foreach (var p in e.DetectPaths)
                {
                    bool exists = false;
                    try { exists = t.Exists(p); } catch { }
                    if (exists) { e.Installed = true; e.DetectedAt = p; break; }
                }
                if (e.Installed) e.Version = TryVersion(t, e, e.DetectedAt);
            }
            return list;
        }

        static List<string> FilesUnder(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .Select(f => f.Substring(dir.Length).TrimStart('\\', '/').Replace('\\', '/')).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public const string HekateTemplate =
            "[config]\r\nautoboot=0\r\nautoboot_list=0\r\nbootwait=3\r\nbacklight=100\r\nautohosoff=0\r\nautonogc=1\r\nupdater2p=0\r\nbootprotect=0\r\n\r\n[Atmosphere CFW]\r\npkg3=atmosphere/package3\r\nbootwait=3\r\natmosphereload=1\r\n\r\n[Stock SysNAND]\r\nstock=1\r\nemummc_force_disable=1\r\n";

        // stageOnly: download + lay out into target only for local folder output? No: writes to target (folder output is a local folder target).
        // stageOverride: tests can supply pre-staged SD-layout folders per essential id instead of downloading.
        public static StarterInstallResult Install(IPushTarget target, List<StarterEssential> selected, bool isFtp, bool writeHekateTemplate, Action<string> progress, Dictionary<string, string> stageOverride)
        {
            var res = new StarterInstallResult();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };
            if (target == null) { res.Message = "No target selected."; return res; }
            if (selected == null || selected.Count == 0) { res.Message = "Nothing selected."; return res; }
            if ((isFtp || target is FtpPushTarget) && selected.Any(x => LiveFtpGuardV1511.IsFtpsrv(x.CatalogId ?? x.Id, x.Name)))   // v1.5.11: never overwrite the running FTP server
            {
                var fb = selected.Where(x => LiveFtpGuardV1511.IsFtpsrv(x.CatalogId ?? x.Id, x.Name)).ToList();
                selected = selected.Where(x => !fb.Contains(x)).ToList();
                foreach (var b in fb) { res.Failed.Add(b.Name + ": blocked over live Wi-Fi FTP — use " + LiveFtpGuardV1511.SdRoute); log(b.Name + ": blocked over live Wi-Fi FTP — use " + LiveFtpGuardV1511.SdRoute); }
                if (selected.Count == 0) { res.Message = "ftpsrv cannot be installed over live Wi-Fi FTP."; return res; }
            }

            string work = Path.Combine(Path.GetTempPath(), "sua_starter_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                // 1) Stage locally first.
                var staged = new List<KeyValuePair<StarterEssential, string>>();
                foreach (var e in selected)
                {
                    string dir = Path.Combine(work, e.Id);
                    Directory.CreateDirectory(dir);
                    if (stageOverride != null && stageOverride.ContainsKey(e.Id))
                    {
                        foreach (var f in FilesUnder(stageOverride[e.Id]))
                        {
                            string dst = Path.Combine(dir, f.Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            File.Copy(Path.Combine(stageOverride[e.Id], f.Replace('/', Path.DirectorySeparatorChar)), dst, true);
                        }
                    }
                    else
                    {
                        log("Downloading " + e.Name + "…");
                        if (e.Smash && string.IsNullOrEmpty(e.Repo))
                        {
                            string note = e.ManualNote.Length > 0 ? e.ManualNote : e.Name + " must be installed manually.";
                            res.Failed.Add(e.Name + ": " + note); log("  MANUAL " + e.Name + " — " + note); continue;
                        }
                        var bi = new BundleItem { Name = e.Id == "switchupdater-ovl" ? "SwitchUpdater Overlay" : e.Name, Category = e.Category, Repo = e.Repo };
                        if (e.Asset.Length > 0) { bi.Asset = e.Asset; bi.TargetPath = SmashStarterKit.PluginDir + "/" + e.Asset; }
                        if (e.Id == "switchupdater-ovl") { bi.Asset = "SwitchUpdater.ovl"; bi.TargetPath = "switch/.overlays/SwitchUpdater.ovl"; }
                        BundleOutcome o;
                        try { o = OfflineBundle.BuildOne(bi, dir, work, res.ProtectedSkipped, m => log("    " + m)); }
                        catch (Exception ex) { o = new BundleOutcome { Detail = ex.Message }; }
                        if (!o.Ok) { res.Failed.Add(e.Name + ": " + o.Detail); log("  FAILED " + e.Name + " — " + o.Detail); continue; }
                        log("  Staged " + e.Name + " " + o.Version);
                    }
                    staged.Add(new KeyValuePair<StarterEssential, string>(e, dir));
                }

                // 2) Heartbeat guard for Wi-Fi FTP targets.
                if (isFtp || target is RemoteUsbPushTargetV210)   // v2.1.0
                {
                    log("Checking the Smash heartbeat guard (two reads, 3 s apart)…");
                    if (PushEngine.HeartbeatState(target) == 1)
                    {
                        res.Refused = true;
                        res.Message = "Starter Essentials refused: Smash is running on the Switch. Close Smash and try again. Nothing was written.";
                        log(res.Message);
                        return res;
                    }
                }

                var bk = BackupManager.Begin("starter_essentials");
                if (bk != null) bk.Target = target.Describe();

                // 3) Write files, never overwriting personal configs.
                foreach (var kv in staged)
                {
                    var e = kv.Key;
                    int wrote = 0, bad = 0;
                    foreach (var rel in FilesUnder(kv.Value))
                    {
                        if (rel.Contains("..") || IsPersonalConfig(rel)) { res.ProtectedSkipped.Add(rel); continue; }
                        if (UsbBridgeBundleV210.KeepDisabled(target, rel)) continue;   // v2.1.0
                        // Never overwrite an existing hekate bootloader config or any existing personal file.
                        string local = Path.Combine(kv.Value, rel.Replace('/', Path.DirectorySeparatorChar));
                        try
                        {
                            int slash = rel.LastIndexOf('/');
                            if (slash > 0) target.MakeDir(rel.Substring(0, slash));
                            BackupManager.BeforeChange(target, rel);
                            target.Put(rel, local);
                            if (target.Size(rel) == new FileInfo(local).Length) { wrote++; res.FilesWritten++; }
                            else bad++;
                        }
                        catch (Exception ex) { bad++; log("    FAIL " + rel + ": " + ex.Message); }
                    }
                    if (wrote > 0 && bad == 0) { res.Installed.Add(e.Name); log("  INSTALLED " + e.Name + " — " + wrote + " file(s)"); }
                    else { res.Failed.Add(e.Name); log("  FAILED " + e.Name + " (" + wrote + " written, " + bad + " failed)"); }
                }

                // Optional starter hekate_ipl.ini — only when none exists.
                bool hekateWanted = selected.Any(x => x.Id == "hekate");
                bool hasIni = false; try { hasIni = target.Exists("bootloader/hekate_ipl.ini"); } catch { }
                if (hekateWanted && !hasIni && writeHekateTemplate)
                {
                    string tmp = Path.Combine(work, "hekate_ipl.ini");
                    File.WriteAllText(tmp, HekateTemplate, new UTF8Encoding(false));
                    target.MakeDir("bootloader");
                    BackupManager.BeforeChange(target, "bootloader/hekate_ipl.ini");
                    target.Put("bootloader/hekate_ipl.ini", tmp);
                    log("Wrote starter bootloader/hekate_ipl.ini (none existed).");
                }

                // STARTER_README.txt in local output folders only (not on the SD/Switch).
                string bm = BackupManager.End();
                if (bm.Length > 0) log(bm);
                res.Ok = res.Failed.Count == 0 && res.Installed.Count > 0;
                res.Message = "Starter Essentials: " + res.Installed.Count + " installed" + (res.Failed.Count > 0 ? ", " + res.Failed.Count + " failed" : "") + " (" + res.FilesWritten + " file(s) written)." +
                              (res.ProtectedSkipped.Count > 0 ? " Personal configs left untouched: " + string.Join(", ", res.ProtectedSkipped.Distinct().ToArray()) + "." : "");
                if (hekateWanted && !hasIni && !writeHekateTemplate) res.Message += " No bootloader/hekate_ipl.ini exists yet — create one (see STARTER_README notes) or boot Hekate, which creates a default.";
                log(res.Message);
                return res;
            }
            finally { try { Directory.Delete(work, true); } catch { } }
        }

        public static bool IsPersonalConfig(string rel)
        {
            string p = rel.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
            string file = p.Substring(p.LastIndexOf('/') + 1);
            if (file == "hekate_ipl.ini" || file == "exosphere.ini" || file == "emummc.txt" || file == "ftpsrv_config.ini") return true;
            if (file == "config.ini" && (p.StartsWith("config/") || p.StartsWith("atmosphere/"))) return true;
            if (p.StartsWith("config/ftpsrv/")) return true;
            if (p.StartsWith("atmosphere/config/") && !p.StartsWith("atmosphere/config_templates/")) return true;
            if (p.StartsWith("atmosphere/hosts/")) return true;
            if (p.StartsWith("bootloader/ini/")) return true;
            return false;
        }

        public static void WriteReadme(string folder, List<StarterEssential> items)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Starter Essentials — ready-to-copy SD folder");
            sb.AppendLine();
            sb.AppendLine("Copy everything inside this folder to the ROOT of your Switch SD card (merge folders when asked).");
            sb.AppendLine("Personal config files that already exist on the SD card (bootloader/hekate_ipl.ini, config/ftpsrv/..., atmosphere/config/...) should be kept.");
            sb.AppendLine("If bootloader/hekate_ipl.ini does not exist on the SD card, Hekate creates a default one on first boot, or use the starter template written by the app.");
            sb.AppendLine();
            foreach (var e in items) sb.AppendLine("- " + e.Name);
            File.WriteAllText(Path.Combine(folder, "STARTER_README.txt"), sb.ToString(), new UTF8Encoding(false));
        }
    }
}
