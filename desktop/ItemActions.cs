// v1.3.0: Per-item Update and Uninstall engines + dark WPF confirmation dialogs.
// Supports tracked GitHub/catalog items, single files (.nro/.ovl/.bin), recursive folders (sysmodules, homebrew, cosmetic mods),
// and GameBanana or local .zip/folder updates for /ultimate/mods/ cosmetic mods.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace SwitchAutoUpdater
{
    public class UninstallRequest
    {
        public string Name = "";
        public string Category = "";
        public List<string> TargetPaths = new List<string>();
        public List<string> ExcludePaths = new List<string>();   // v1.4.17: preserved subpaths (e.g. atmosphere/exefs_patches/NxThemesInstaller)
        public string Warning = "";
    }

    public class UninstallResult
    {
        public bool Ok, Refused;
        public string Message = "";
        public int DeletedFiles, DeletedDirs;
        public List<string> ProtectedSkipped = new List<string>();
        public List<string> Log = new List<string>();
    }

    public static class UninstallEngine
    {
        // Personal configs / credentials are NEVER deleted during uninstall.
        // Note: unlike OfflineBundle.IsProtected, this intentionally allows deleting a specific user-selected
        // cosmetic mod under ultimate/mods/<mod>/ while still protecting all system/user config files.
        public static bool IsProtectedConfig(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return true;
            string p = rel.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
            string file = p.Substring(p.LastIndexOf('/') + 1);
            if (file == "config.ini" || file == "ftpsrv_config.ini" || file == "hekate_ipl.ini" ||
                file == "override_config.ini" || file == "settings.ini" || file == "system_settings.ini" ||
                file == "exosphere.ini" || file == "emummc.txt" || file == "default.txt") return true;
            if (file == "prod.keys" || file == "title.keys" || file.EndsWith(".keys")) return true;
            if (p.StartsWith("config/ftpsrv/")) return true;
            if (p.StartsWith("atmosphere/config/") && !p.StartsWith("atmosphere/config_templates/")) return true;
            if (p.StartsWith("atmosphere/hosts/")) return true;
            if (p.StartsWith("bootloader/ini/")) return true;
            if (p.StartsWith("ultimate/autoupdater/")) return true;
            return false;
        }

        public static string CriticalWarning(ComponentRow row)
        {
            if (row == null) return "";
            string n = (row.Component ?? "").ToLowerInvariant();
            string id = (row.CatalogId ?? "").ToLowerInvariant();
            if (id == "atmosphere" || n.StartsWith("atmosph"))
                return "CRITICAL CFW WARNING: Removing Atmosphère binaries will prevent your Switch from booting into CFW until you reinstall Atmosphère on the SD card. Personal configs (exosphere.ini, hosts/, config/, contents/) will be preserved.";
            if (id == "hekate" || n.StartsWith("hekate"))
                return "CRITICAL BOOTLOADER WARNING: Removing Hekate files will prevent Hekate from loading until reinstalled on the SD card. Your bootloader/hekate_ipl.ini and bootloader/ini/ configs will be preserved.";
            if (id == "ftpsrv" || n.Contains("ftpsrv"))
                return "WARNING: Removing ftpsrv will immediately disable Wi-Fi FTP access on your Switch after reboot. You will need to plug the SD card into your PC to reinstall it.";
            if (id == "arcropolis" || n.Contains("arcropolis"))
                return "WARNING: Removing ARCropolis will disable all Smash Ultimate cosmetic mods in /ultimate/mods/ until reinstalled.";
            if (id == "skyline" || id == "ozone" || n.Contains("skyline") || n.Contains("ozone"))
                return "WARNING: Removing Skyline / Ozone will stop all Smash Ultimate plugins in skyline/plugins/ from loading.";
            return "";
        }

        public static UninstallRequest BuildRequest(ComponentRow row, List<CatalogEntry> catalog)
        {
            var req = new UninstallRequest
            {
                Name = row != null ? (row.Component ?? "") : "",
                Category = row != null ? (row.Category ?? "") : "",
                Warning = CriticalWarning(row)
            };
            if (row == null) return req;

            string id = (row.CatalogId ?? "").ToLowerInvariant();
            string n = (row.Component ?? "").ToLowerInvariant();
            if (id == "atmosphere" || n.StartsWith("atmosph"))
            {
                req.TargetPaths.AddRange(new[] { "atmosphere/package3", "atmosphere/reboot_payload.bin", "atmosphere/stratosphere.romfs", "atmosphere/hbl.nsp" });
                return req;
            }
            if (id == "hekate" || n.StartsWith("hekate"))
            {
                req.TargetPaths.AddRange(new[] { "bootloader/sys", "bootloader/res", "bootloader/update.bin" });
                return req;
            }
            // v1.4.17: sigpatches spans three locations; preserve NxThemesInstaller inside atmosphere/exefs_patches.
            if (id == "sigpatches" || n.Contains("sigpatches"))
            {
                req.TargetPaths.AddRange(new[] { "atmosphere/exefs_patches", "atmosphere/kip_patches", "bootloader/patches.ini" });
                req.ExcludePaths.Add("atmosphere/exefs_patches/NxThemesInstaller");
                return req;
            }

            if (!string.IsNullOrEmpty(row.SwitchPath))
            {
                AddSplitPaths(req.TargetPaths, row.SwitchPath);
                AddCompanionPaths(req, row, catalog);
                return req;
            }
            if (!string.IsNullOrEmpty(row.TargetPath))
            {
                AddSplitPaths(req.TargetPaths, row.TargetPath);
                return req;
            }
            if (catalog != null)
            {
                var e = catalog.FirstOrDefault(c => c.Name.Equals(row.Component ?? "", StringComparison.OrdinalIgnoreCase) || c.Id.Equals(row.CatalogId ?? "", StringComparison.OrdinalIgnoreCase));
                if (e != null)
                {
                    if (!string.IsNullOrEmpty(e.TargetPath)) AddSplitPaths(req.TargetPaths, e.TargetPath);
                    else if (!string.IsNullOrEmpty(e.TitleId)) req.TargetPaths.Add("atmosphere/contents/" + e.TitleId);
                    else if (e.Category == "Overlay" && e.Files.Count > 0) req.TargetPaths.Add("switch/.overlays/" + e.Files[0]);
                    else if (e.Category == "Smash Plugin" && e.Files.Count > 0) req.TargetPaths.Add("atmosphere/contents/" + Catalog.SmashTitleId() + "/romfs/skyline/plugins/" + e.Files[0]);
                }
            }
            return req;
        }

        // v1.3.5: uninstalling a parent mod also removes its bundled companion/data files (e.g. MoonyDetect -> /ultimate/moonydetect/geoip.bin),
        // and an orphan companion row shown under the parent's name also removes the parent's plugin file.
        static void AddCompanionPaths(UninstallRequest req, ComponentRow row, List<CatalogEntry> catalog)
        {
            if (catalog == null) catalog = Catalog.Load();
            string id = row.CatalogId ?? "";
            foreach (var ce in CompanionBundling.CompanionsOf(id, catalog))
            {
                string tp = (ce.TargetPath ?? "").Trim('/');
                if (tp.Length > 0 && !req.TargetPaths.Contains(tp, StringComparer.OrdinalIgnoreCase)) req.TargetPaths.Add(tp);
            }
            foreach (var tp in (row.CompanionPaths ?? "").Split(';'))
            {
                string t = tp.Trim().Trim('/');
                if (t.Length > 0 && !req.TargetPaths.Contains(t, StringComparer.OrdinalIgnoreCase)) req.TargetPaths.Add(t);
            }
            var self = catalog.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
            if (self != null)
            {
                // Orphan companion row: include the parent plugin file.
                var comp = catalog.FirstOrDefault(c => CompanionBundling.IsCompanion(c) && req.TargetPaths.Contains((c.TargetPath ?? "").Trim('/'), StringComparer.OrdinalIgnoreCase) && string.Equals(c.CompanionOf, id, StringComparison.OrdinalIgnoreCase));
                if (comp != null && self.Category == "Smash Plugin")
                {
                    string plugDir = "atmosphere/contents/" + Catalog.SmashTitleId() + "/romfs/skyline/plugins/";
                    foreach (var f in self.Files) if (!req.TargetPaths.Contains(plugDir + f, StringComparer.OrdinalIgnoreCase)) req.TargetPaths.Add(plugDir + f);
                    if (self.Patterns.Count > 0 && self.Id == "moonydetect" && !req.TargetPaths.Contains(plugDir + "libmoonydetect.nro", StringComparer.OrdinalIgnoreCase)) req.TargetPaths.Add(plugDir + "libmoonydetect.nro");
                    if (self.Files.Count == 0 && self.Id == "moonydetect") req.TargetPaths.Add(plugDir + "libmoonydetect.nro");
                }
            }
        }

        // v1.4.17: split comma-separated multi-path strings (e.g. "a/b, c/d") into trimmed relative paths.
        public static void AddSplitPaths(List<string> dest, string raw)
        {
            if (dest == null || string.IsNullOrEmpty(raw)) return;
            foreach (var part in raw.Split(','))
            {
                string p = part.Trim().Replace('\\', '/').Trim('/');
                if (p.Length > 0 && !dest.Contains(p, StringComparer.OrdinalIgnoreCase))
                    dest.Add(p);
            }
        }

        static bool IsExcludedPath(UninstallRequest req, string rel)
        {
            if (req == null || req.ExcludePaths == null || req.ExcludePaths.Count == 0 || string.IsNullOrEmpty(rel)) return false;
            string p = rel.Replace('\\', '/').Trim('/');
            foreach (var ex in req.ExcludePaths)
            {
                if (string.IsNullOrEmpty(ex)) continue;
                string e = ex.Replace('\\', '/').Trim('/');
                if (e.Length == 0) continue;
                if (p.Equals(e, StringComparison.OrdinalIgnoreCase) ||
                    p.StartsWith(e + "/", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static bool SafePath(string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.Contains(":")) return false;
            string p = rel.Replace('\\', '/').Trim('/');
            if (p.Length == 0 || p.Split('/').Any(s => s == "..")) return false;
            // Never allow deleting top-level root folders like "atmosphere", "bootloader", "switch", "ultimate", "ultimate/mods"
            string lo = p.ToLowerInvariant();
            if (lo == "atmosphere" || lo == "bootloader" || lo == "switch" || lo == "ultimate" || lo == "ultimate/mods" || lo == "config" || lo == "atmosphere/contents")
                return false;
            return true;
        }

        static bool DeleteRecursive(IPushTarget target, string rel, UninstallRequest req, UninstallResult res, Action<string> log)
        {
            rel = rel.Replace('\\', '/').Trim('/');
            if (!SafePath(rel)) { log("Skipped unsafe path: " + rel); return false; }
            if (IsExcludedPath(req, rel))
            {
                log("Preserved excluded path: " + rel);
                return false;
            }
            if (IsProtectedConfig(rel))
            {
                res.ProtectedSkipped.Add(rel);
                log("Protected config preserved: " + rel);
                return false;
            }
            if (!target.Exists(rel)) { log("Not present (already gone): " + rel); return true; }

            if (!target.IsDir(rel))
            {
                BackupManager.BeforeChange(target, rel);   // v1.3.1: automatic backup before deleting
                target.DeleteFile(rel);
                res.DeletedFiles++;
                log("Deleted file: " + rel);
                return true;
            }

            bool allChildrenRemoved = true;
            var entries = target.List(rel);
            foreach (var entry in entries)
            {
                if (entry.Name == "." || entry.Name == "..") continue;
                string child = rel + "/" + entry.Name;
                if (!DeleteRecursive(target, child, req, res, log)) allChildrenRemoved = false;
            }
            if (allChildrenRemoved)
            {
                try
                {
                    target.DeleteDir(rel);
                    res.DeletedDirs++;
                    log("Deleted folder: " + rel + "/");
                    return true;
                }
                catch (Exception ex)
                {
                    log("Could not remove folder " + rel + ": " + ex.Message);
                    return false;
                }
            }
            log("Kept folder " + rel + "/ because it contains preserved personal config files.");
            return false;
        }

        public static UninstallResult Run(UninstallRequest req, IPushTarget target, Action<string> progress)
        {
            var res = new UninstallResult();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };
            if (target == null) { res.Message = "Could not connect to the Switch over Wi-Fi FTP or find a Switch SD card."; return res; }
            if (req == null || req.TargetPaths.Count == 0) { res.Message = "No Switch file or folder path is known for this component."; return res; }

            log("Checking the Smash heartbeat guard (two reads, 3 s apart)…");
            int hb = PushEngine.HeartbeatState(target);
            if (hb == 1)
            {
                res.Refused = true;
                res.Message = "Uninstall refused: Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was deleted.";
                log("REFUSED: Smash heartbeat is changing — Smash is running.");
                return res;
            }
            log(hb == 0 ? "Smash heartbeat guard: Smash not running." : "Smash heartbeat guard: state unknown.");

            var bkU = BackupManager.Begin("uninstall_" + req.Name);
            if (bkU != null) { bkU.Target = target.Describe(); log("Automatic backup: files being removed will be saved to " + bkU.Dir); }
            try
            {
                // v1.4.17: expand any comma-separated paths even if a caller built UninstallRequest directly.
                var expandedPaths = new List<string>();
                foreach (var raw in req.TargetPaths) AddSplitPaths(expandedPaths, raw);
                foreach (var path in expandedPaths)
                {
                    DeleteRecursive(target, path, req, res, log);
                }
                if (res.DeletedFiles == 0 && res.DeletedDirs == 0)
                {
                    res.Ok = false;
                    res.Message = "Nothing was removed for " + req.Name + ": no matching files or folders were found at " +
                                  string.Join(", ", expandedPaths.ToArray()) + "." +
                                  (res.ProtectedSkipped.Count > 0 ? " (" + res.ProtectedSkipped.Count + " protected config file(s) were preserved.)" : "");
                    log("FAILED: " + res.Message);
                }
                else
                {
                    res.Ok = true;
                    res.Message = "Uninstalled " + req.Name + ": removed " + res.DeletedFiles + " file(s) and " + res.DeletedDirs + " folder(s)." +
                                  (res.ProtectedSkipped.Count > 0 ? " Preserved " + res.ProtectedSkipped.Count + " protected config file(s)." : "");
                    log(res.Message);
                }
                string bkMsgU = BackupManager.End();
                if (bkMsgU.Length > 0) { log(bkMsgU); res.Message += " " + bkMsgU; }
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Message = "Uninstall failed: " + ex.Message;
                log(res.Message);
                string bkMsgF = BackupManager.End();
                if (bkMsgF.Length > 0) log(bkMsgF);
            }
            return res;
        }
    }

    public class CosmeticUpdateResult
    {
        public bool Ok, Refused;
        public string Message = "";
        public int UploadedFiles, VerifiedFiles;
        public List<string> Log = new List<string>();
    }

    public static class CosmeticModUpdater
    {
        // Extracts a .zip (stripping a single redundant top-level wrapper folder if present) or uses a local folder,
        // runs the Smash heartbeat guard, clears the existing /ultimate/mods/<modFolder>/ and pushes the new files with size verification.
        public static CosmeticUpdateResult ReplaceMod(string modFolder, string localZipOrDir, IPushTarget target, Action<string> progress, Func<SafetyWarningContext, SafetyUpdateDecision> safetyPrompt = null, SafetyAssessment beforeSafety = null)
        {
            return ReplaceModV2218(modFolder, localZipOrDir, target, progress, safetyPrompt, beforeSafety, null);
        }

        public static CosmeticUpdateResult ReplaceModV2218(string modFolder, string localZipOrDir, IPushTarget target, Action<string> progress, Func<SafetyWarningContext, SafetyUpdateDecision> safetyPrompt, SafetyAssessment beforeSafety, UploadLinkV2218 upload)
        {
            var res = new CosmeticUpdateResult();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };
            if (target == null) { res.Message = "Could not connect to the Switch over Wi-Fi FTP or find a Switch SD card."; return res; }
            if (string.IsNullOrEmpty(modFolder) || modFolder.Contains("/") || modFolder.Contains("\\") || modFolder.Contains(".."))
            {
                res.Message = "Invalid mod folder name.";
                return res;
            }
            if (string.IsNullOrEmpty(localZipOrDir) || (!File.Exists(localZipOrDir) && !Directory.Exists(localZipOrDir)))
            {
                res.Message = "Selected replacement file or folder does not exist.";
                return res;
            }

            string tempExtract = null;
            try
            {
                string srcRoot = localZipOrDir;
                if (File.Exists(localZipOrDir))
                {
                    if (!ArchiveExtractV1761.IsSupportedArchive(localZipOrDir))
                    {
                        res.Message = "Only .zip/.7z/.rar/.tar archives or extracted mod folders are supported (" + Path.GetFileName(localZipOrDir) + ").";
                        return res;
                    }
                    tempExtract = Path.Combine(Path.GetTempPath(), "sua_mod_extract_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tempExtract);
                    log("Extracting " + Path.GetFileName(localZipOrDir) + "…");
                    string extractErr;
                    if (!ArchiveExtractV1761.TryExtract(localZipOrDir, tempExtract, out extractErr))
                    {
                        res.Message = extractErr;
                        return res;
                    }
                    if (upload != null)
                    {
                        srcRoot = UploadMatchV2218.SelectExtracted(tempExtract, upload);
                        if (!string.IsNullOrEmpty(upload.Subfolder)) log("Using saved archive subfolder: " + upload.Subfolder.TrimEnd('/'));
                    }
                    else srcRoot = UnwrapSingleModFolder(tempExtract);
                }

                var files = Directory.GetFiles(srcRoot, "*", SearchOption.AllDirectories)
                    .Select(f => f.Substring(srcRoot.Length).TrimStart('\\', '/').Replace('\\', '/'))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (files.Count == 0)
                {
                    res.Message = "No files found inside the selected mod source.";
                    return res;
                }

                // v1.4.15: inspect incoming mod files for Wi-Fi safety BEFORE touching the Switch
                bool installDisabled = false;
                var incoming = SafetyClassifier.AssessArcMod(files, null, "", modFolder);
                string warnSum;
                List<string> riskyFiles;
                if (SafetyClassifier.ShouldWarn(beforeSafety, incoming, out warnSum, out riskyFiles))
                {
                    var prompt = safetyPrompt ?? SafetyWarningDialog.DecisionHookForTest;
                    if (prompt != null)
                    {
                        var ctx = new SafetyWarningContext
                        {
                            ItemName = modFolder,
                            Category = ArcModSections.CosmeticCategory,
                            IsSmash = true,
                            Before = beforeSafety,
                            Incoming = incoming,
                            Summary = warnSum,
                            RiskyFiles = riskyFiles,
                            CanInstallDisabled = true,
                            DisabledTargetHint = DisableToggle.CosmeticDisabledDir + "/" + modFolder + "/"
                        };
                        var dec = prompt(ctx);
                        if (dec == SafetyUpdateDecision.Cancel)
                        {
                            res.Ok = false;
                            res.Message = "Cancelled after Wi-Fi safety warning. Nothing was written.";
                            log("CANCELLED (Wi-Fi safety warning): " + warnSum);
                            return res;
                        }
                        if (dec == SafetyUpdateDecision.InstallDisabled)
                        {
                            installDisabled = true;
                            log("INSTALL DISABLED (offline): staging into /" + DisableToggle.CosmeticDisabledDir + "/" + modFolder + "/");
                        }
                    }
                }

                log("Checking the Smash heartbeat guard (two reads, 3 s apart)…");
                int hb = PushEngine.HeartbeatState(target);
                if (hb == 1)
                {
                    res.Refused = true;
                    res.Message = "Mod update refused: Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was written.";
                    log("REFUSED: Smash heartbeat is changing — Smash is running.");
                    return res;
                }
                log("Smash heartbeat guard: OK.");

                // v2.2.1: review changes made in the app before anything is written.
                ModUpdateChoiceV221 choiceV221; string reviewMsgV221;
                if (!ModUpdateProtectV221.BeforeUpdate(modFolder, srcRoot, target, log, out choiceV221, out reviewMsgV221))
                {
                    res.Ok = false;
                    res.Message = reviewMsgV221;
                    log(reviewMsgV221);
                    return res;
                }

                bool parkedV2223 = false;
                try { parkedV2223 = target.Exists("ultimate/disabled_mods/" + modFolder) && !target.Exists("ultimate/mods/" + modFolder); } catch { }
                if (parkedV2223 && !DisabledModsV2223.UpdateDisabledToo && !installDisabled)
                {
                    res.Ok = false;
                    res.Message = "Update disabled mods too is off, so this disabled mod was not updated.";
                    log(res.Message);
                    return res;
                }
                string remoteBase = (installDisabled || (parkedV2223 && DisabledModsV2223.UpdateDisabledToo) ? DisableToggle.CosmeticDisabledDir : "ultimate/mods") + "/" + modFolder;
                if (target.Exists(remoteBase))
                {
                    log("Clearing existing files in " + remoteBase + "/…");
                    var clearReq = new UninstallRequest { Name = modFolder, Category = "Cosmetic Mod" };
                    clearReq.TargetPaths.Add(remoteBase);
                    // Already passed heartbeat guard above; delete recursively directly via helper
                    var bkC = BackupManager.Begin("update_mod_" + modFolder);
                    if (bkC != null) bkC.Target = target.Describe();
                    ClearModDir(target, remoteBase, log);
                }

                target.MakeDir(remoteBase);
                log("Uploading " + files.Count + " file(s) to " + remoteBase + "/…");
                foreach (var rel in files)
                {
                    string localFile = Path.Combine(srcRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    string remoteFile = remoteBase + "/" + rel;
                    int slash = remoteFile.LastIndexOf('/');
                    if (slash > 0) target.MakeDir(remoteFile.Substring(0, slash));
                    BackupManager.BeforeChange(target, remoteFile);
                    target.Put(remoteFile, localFile);
                    res.UploadedFiles++;
                    long expected = new FileInfo(localFile).Length;
                    long actual = target.Size(remoteFile);
                    if (actual == expected) res.VerifiedFiles++;
                    else log("Size mismatch on " + remoteFile + " (expected " + expected + ", got " + actual + ")");
                }

                if (choiceV221 != null && res.UploadedFiles == files.Count)
                {
                    string noteV221 = ModUpdateProtectV221.AfterUpdate(modFolder, remoteBase, target, choiceV221, log);
                    if (noteV221.Length > 0) log(noteV221);
                }

                res.Ok = res.UploadedFiles == files.Count && res.VerifiedFiles == files.Count;
                res.Message = res.Ok
                    ? "Updated cosmetic mod \"" + modFolder + "\" (" + res.VerifiedFiles + " file(s) uploaded and size-verified)."
                    : "Uploaded " + res.UploadedFiles + " file(s), verified " + res.VerifiedFiles + " of " + files.Count + ".";
                log(res.Message);
                string bkMsgC = BackupManager.End();
                if (bkMsgC.Length > 0) { log(bkMsgC); res.Message += " " + bkMsgC; }
                return res;
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Message = "Cosmetic mod update failed: " + ex.Message;
                BackupManager.End();
                log(res.Message);
                return res;
            }
            finally
            {
                if (tempExtract != null) try { Directory.Delete(tempExtract, true); } catch { }
            }
        }

        static void ClearModDir(IPushTarget target, string rel, Action<string> log)
        {
            if (!target.Exists(rel)) return;
            if (!target.IsDir(rel)) { BackupManager.BeforeChange(target, rel); target.DeleteFile(rel); return; }
            foreach (var e in target.List(rel))
            {
                if (e.Name == "." || e.Name == "..") continue;
                ClearModDir(target, rel + "/" + e.Name, log);
            }
            try { target.DeleteDir(rel); } catch { }
        }

        static string UnwrapSingleModFolder(string dir)
        {
            // If zip has a single top-level folder (and no top-level files like info.toml or config.json), unwrap it
            // unless that single folder is itself an ARCropolis content folder (fighter, stage, ui, sound, effect, camera, param, assist, item, pokemon).
            var arcFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { "fighter", "stage", "ui", "sound", "effect", "camera", "param", "assist", "item", "pokemon", "prebuilt", "stream;" };
            string cur = dir;
            for (int depth = 0; depth < 3; depth++)
            {
                var files = Directory.GetFiles(cur);
                var dirs = Directory.GetDirectories(cur);
                if (files.Length == 0 && dirs.Length == 1)
                {
                    string name = Path.GetFileName(dirs[0]);
                    if (arcFolders.Contains(name)) break;
                    cur = dirs[0];
                }
                else break;
            }
            return cur;
        }
    }

    // Dark WPF confirmation dialog for uninstalling a single component or cosmetic mod.
    public class UninstallDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush RedBg = new SolidColorBrush(Color.FromRgb(0x8C, 0x26, 0x2E));
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));

        readonly UninstallRequest req;
        readonly Func<ISwitchFs> openTarget;
        readonly Action<string> log;
        readonly Action onDone;
        TextBlock statusText;
        Button confirmBtn, closeBtn;

        public UninstallDialog(Window owner, UninstallRequest req, Func<ISwitchFs> openTarget, Action<string> log, Action onDone)
        {
            this.req = req; this.openTarget = openTarget; this.log = log; this.onDone = onDone;
            Title = "Uninstall — " + req.Name;
            Width = 560; SizeToContent = SizeToContent.Height;
            Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "Uninstall " + req.Name + "?", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Fg });

            if (!string.IsNullOrEmpty(req.Warning))
            {
                var warnBorder = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x1D, 0x22)),
                    BorderBrush = Red, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 10, 0, 0)
                };
                warnBorder.Child = new TextBlock { Text = req.Warning, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB4, 0xB4)), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
                root.Children.Add(warnBorder);
            }

            root.Children.Add(new TextBlock { Text = "The following path(s) on the Switch will be deleted:", Foreground = Muted, Margin = new Thickness(0, 10, 0, 4) });
            var pathBox = new Border { Background = Panel, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8, 10, 8) };
            pathBox.Child = new TextBlock
            {
                Text = req.TargetPaths.Count > 0 ? string.Join("\n", req.TargetPaths.Select(p => "/" + p.Trim('/')).ToArray()) : "(No path detected)",
                Foreground = Fg, FontFamily = new FontFamily("Consolas"), FontSize = 12, TextWrapping = TextWrapping.Wrap
            };
            root.Children.Add(pathBox);

            root.Children.Add(new TextBlock
            {
                Text = "Personal config files (ftpsrv_config.ini, hekate_ipl.ini, exosphere.ini, hosts/) are protected and will NOT be deleted. The 3-second Smash heartbeat guard runs first.",
                Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 8, 0, 10), TextWrapping = TextWrapping.Wrap
            });

            statusText = new TextBlock { Text = "", Foreground = Amber, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
            root.Children.Add(statusText);

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            confirmBtn = MakeBtn("Confirm Uninstall", true);
            confirmBtn.IsEnabled = req.TargetPaths.Count > 0;
            confirmBtn.Click += (s, e) => RunUninstall();
            closeBtn = MakeBtn("Cancel", false);
            closeBtn.IsCancel = true;
            closeBtn.Click += (s, e) => Close();
            row.Children.Add(confirmBtn);
            row.Children.Add(closeBtn);
            root.Children.Add(row);

            Content = root;
        }

        Button MakeBtn(string text, bool danger)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0),
                Foreground = Fg, Background = danger ? RedBg : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        void RunUninstall()
        {
            if (EmulatorModeV200.On && !EmulatorModeV200.ConfirmWrite(this, "uninstalling")) return;   // v2.0.0
            confirmBtn.IsEnabled = false;
            closeBtn.IsEnabled = false;
            statusText.Text = "Connecting to Switch and checking Smash heartbeat…";
            statusText.Foreground = Amber;
            var t = new Thread(() =>
            {
                ISwitchFs fs = null;
                try { fs = openTarget(); } catch { }
                var target = fs != null ? PushEngine.Wrap(fs, null) : null;
                var res = UninstallEngine.Run(req, target, m => { if (log != null) log(m); Dispatcher.BeginInvoke(new Action(() => statusText.Text = m)); });
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    closeBtn.IsEnabled = true;
                    closeBtn.Content = "Close";
                    statusText.Text = res.Message;
                    statusText.Foreground = res.Refused ? Amber : (res.Ok ? Green : Red);
                    if (res.Ok && onDone != null) onDone();
                }));
            });
            t.IsBackground = true; t.Start();
        }
    }

    // Dark WPF dialog for updating a cosmetic mod in /ultimate/mods/<folder> via GameBanana or local .zip / folder.
    public class CosmeticModUpdateDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));

        readonly ComponentRow row;
        readonly string modFolder;
        readonly Func<ISwitchFs> openTarget;
        readonly Action<string> log;
        readonly Action onDone;

        TextBox gbUrlBox;
        TextBlock gbInfoText, statusText;
        Button gbResolveBtn, gbUpdateBtn, localZipBtn, localFolderBtn, closeBtn;
        GbModProfile currentProfile;
        GbCandidatesPanel candPanel;   // v1.3.5
        bool linkedHere = false;       // v1.3.5
        bool installedHere = false;    // v1.3.10

        readonly Action onLinked;
        public CosmeticModUpdateDialog(Window owner, ComponentRow row, Func<ISwitchFs> openTarget, Action<string> log, Action onDone) : this(owner, row, openTarget, log, onDone, null) { }
        // v1.3.10: onLinkedOnly runs on close when a GameBanana link was saved but no files were installed (single-row reload).
        public CosmeticModUpdateDialog(Window owner, ComponentRow row, Func<ISwitchFs> openTarget, Action<string> log, Action onDone, Action onLinkedOnly)
        {
            onLinked = onLinkedOnly;
            this.row = row;
            this.modFolder = ExtractModFolder(row);
            this.openTarget = openTarget;
            this.log = log;
            this.onDone = onDone;

            Title = "Update Cosmetic Mod — " + row.Component;
            Width = 660; SizeToContent = SizeToContent.Height;
            Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "Update Cosmetic Mod: " + row.Component, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "Switch path: /ultimate/mods/" + modFolder + "/", Foreground = Muted, FontFamily = new FontFamily("Consolas"), FontSize = 12, Margin = new Thickness(0, 4, 0, 12) });

            // GameBanana section
            var gbBorder = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 12) };
            var gbSp = new StackPanel();
            gbSp.Children.Add(new TextBlock { Text = "Option 1: Update from GameBanana (SSBU)", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
            var urlRow = new DockPanel { LastChildFill = true };
            gbResolveBtn = MakeBtn("Link / Check", false);
            gbResolveBtn.Margin = new Thickness(8, 0, 0, 0);
            gbResolveBtn.Click += (s, e) => ResolveGbUrlAsync();
            DockPanel.SetDock(gbResolveBtn, Dock.Right);
            urlRow.Children.Add(gbResolveBtn);
            gbUrlBox = new TextBox
            {
                Text = !string.IsNullOrEmpty(row.GameBananaUrl) ? row.GameBananaUrl : "",
                Background = Panel2, Foreground = Fg, CaretBrush = Fg, BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x42, 0x54)), Padding = new Thickness(8, 5, 8, 5),
                ToolTip = "Paste a GameBanana mod URL, e.g. https://gamebanana.com/mods/123456"
            };
            urlRow.Children.Add(gbUrlBox);
            gbSp.Children.Add(urlRow);

            gbInfoText = new TextBlock { Text = string.IsNullOrEmpty(row.GameBananaId) ? "Not linked to GameBanana yet. Paste a GameBanana mod URL above and click Link / Check." : "Loading GameBanana mod #" + row.GameBananaId + "…", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 6, 0, 8), TextWrapping = TextWrapping.Wrap };
            gbSp.Children.Add(gbInfoText);

            gbUpdateBtn = MakeBtn("Download & Push from GameBanana", true);
            gbUpdateBtn.HorizontalAlignment = HorizontalAlignment.Left;
            gbUpdateBtn.IsEnabled = false;
            gbUpdateBtn.Click += (s, e) => UpdateFromGameBanana();
            gbSp.Children.Add(gbUpdateBtn);
            uploadChooseV2218 = MakeBtn("Choose upload…", false);
            uploadChooseV2218.HorizontalAlignment = HorizontalAlignment.Left;
            uploadChooseV2218.Margin = new Thickness(0, 6, 0, 0);
            uploadChooseV2218.Visibility = Visibility.Collapsed;
            uploadChooseV2218.Click += (s, e) =>
            {
                if (currentProfile == null) return;
                var m = UploadMatchV2218.GetMapping(modFolder) ?? new GbModMapping { Folder = modFolder, ModId = currentProfile.ModId, Name = currentProfile.Name };
                var r = UploadMatchV2218.Resolve(m, currentProfile, false);
                var chosen = UploadMatchV2218.Prompt(this, modFolder, currentProfile.ModId, currentProfile.Name, r);
                if (chosen != null)
                {
                    UploadMatchV2218.SaveLink(modFolder, currentProfile.ModId, chosen);
                    ShowUploadV2218(currentProfile, "Latest: " + currentProfile.LatestDisplay);
                }
            };
            gbSp.Children.Add(uploadChooseV2218);
            // v1.3.5: ranked GameBanana candidates with Search / Link / Open Page.
            gbSp.Children.Add(new TextBlock { Text = "Likely GameBanana matches", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 4, 0, 6) });
            candPanel = new GbCandidatesPanel(row, log, (c, p) =>
            {
                linkedHere = true;
                currentProfile = p;
                gbUrlBox.Text = p != null ? p.ProfileUrl : c.ProfileUrl;
                if (p != null) ShowUploadV2218(p, "Linked  ·  Latest: " + p.LatestDisplay);
                else
                {
                    gbInfoText.Text = c.Name + "  ·  Linked";
                    gbInfoText.Foreground = Green;
                    gbUpdateBtn.IsEnabled = false;
                }
            });
            gbSp.Children.Add(candPanel);

            gbBorder.Child = gbSp;
            root.Children.Add(gbBorder);

            // Local file/folder section
            var locBorder = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
            var locSp = new StackPanel();
            locSp.Children.Add(new TextBlock { Text = "Option 2: Replace from Local PC (.zip or Folder)", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
            var locBtns = new StackPanel { Orientation = Orientation.Horizontal };
            localZipBtn = MakeBtn("Select Replacement .zip…", false);
            localZipBtn.Margin = new Thickness(0, 0, 8, 0);
            localZipBtn.Click += (s, e) => PickLocalZip();
            localFolderBtn = MakeBtn("Select Replacement Folder…", false);
            localFolderBtn.Click += (s, e) => PickLocalFolder();
            locBtns.Children.Add(localZipBtn);
            locBtns.Children.Add(localFolderBtn);
            locSp.Children.Add(locBtns);
            locBorder.Child = locSp;
            root.Children.Add(locBorder);

            statusText = new TextBlock { Text = "The 3-second Smash heartbeat safety guard runs before any files are replaced.", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
            root.Children.Add(statusText);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            closeBtn = MakeBtn("Close", false);
            closeBtn.IsCancel = true;
            closeBtn.Click += (s, e) => Close();
            bottom.Children.Add(closeBtn);
            root.Children.Add(bottom);

            Content = root;
            Loaded += (s, e) => { if (!string.IsNullOrEmpty(row.GameBananaId)) ResolveGbUrlAsync(); };
            Closed += (s, e) =>
            {
                if (!linkedHere) return;
                if (installedHere || onLinked == null) { if (onDone != null) onDone(); }   // files changed on the Switch: keep the normal refresh
                else onLinked();                                                        // v1.3.10: link only -> reload just this row
            };
        }

        static string ExtractModFolder(ComponentRow r)
        {
            string p = (r.SwitchPath ?? "").Replace('\\', '/').Trim('/');
            if (p.StartsWith("ultimate/mods/", StringComparison.OrdinalIgnoreCase))
                return p.Substring("ultimate/mods/".Length).Trim('/');
            return (r.Component ?? "").Trim();
        }

        Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(14, 6, 14, 6),
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        void SetWorking(bool on)
        {
            gbResolveBtn.IsEnabled = !on;
            gbUpdateBtn.IsEnabled = !on && currentProfile != null && currentProfile.PrimaryFile != null;
            localZipBtn.IsEnabled = !on;
            localFolderBtn.IsEnabled = !on;
            closeBtn.IsEnabled = !on;
        }

        void ResolveGbUrlAsync()
        {
            string input = gbUrlBox.Text.Trim();
            string id = GameBananaClient.ExtractModId(input);
            if (string.IsNullOrEmpty(id)) id = row.GameBananaId ?? "";
            if (string.IsNullOrEmpty(id))
            {
                gbInfoText.Text = "Please enter a valid GameBanana mod URL (e.g. https://gamebanana.com/mods/123456) or numeric mod ID.";
                gbInfoText.Foreground = Red;
                return;
            }
            gbResolveBtn.IsEnabled = false;
            gbInfoText.Text = "Querying GameBanana API v11 for mod #" + id + "…";
            gbInfoText.Foreground = Amber;

            var t = new Thread(() =>
            {
                var prof = GameBananaClient.FetchProfile(id, false);
                if (prof != null)
                {
                    var map = GameBananaClient.LoadMappings();
                    GbModMapping existing;
                    map.TryGetValue(modFolder, out existing);
                    var entry = existing ?? new GbModMapping { Folder = modFolder };
                    entry.ModId = prof.ModId;
                    entry.Url = prof.ProfileUrl;
                    entry.Name = prof.Name;
                    UploadMatchV2218.PrepareSave(entry, prof, true);
                    GameBananaClient.SaveSingleMapping(entry);
                    linkedHere = true;   // v1.3.10: manual URL link -> single-row reload on close
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    gbResolveBtn.IsEnabled = true;
                    currentProfile = prof;
                    if (prof == null)
                    {
                        gbInfoText.Text = "Could not load GameBanana mod #" + id + ". Check the URL and your internet connection.";
                        gbInfoText.Foreground = Red;
                        gbUpdateBtn.IsEnabled = false;
                        return;
                    }
                    gbUrlBox.Text = prof.ProfileUrl;
                    ShowUploadV2218(prof, "Latest: " + prof.LatestDisplay);
                }));
            });
            t.IsBackground = true; t.Start();
        }

        Button uploadChooseV2218;

        void ShowUploadV2218(GbModProfile prof, string prefix)
        {
            var m = UploadMatchV2218.GetMapping(modFolder);
            UploadLinkV2218 link = m != null && m.ModId == prof.ModId ? m.Upload : null;
            string shown = link != null ? UploadMatchV2218.DisplayLink(prof.Name, link)
                : prof.Name + (prof.PrimaryFile != null ? "  ·  File: " + prof.PrimaryFile.FileName : "  ·  No downloadable file found");
            gbInfoText.Text = shown + "  ·  " + prefix;
            bool ambiguous = link != null && link.Ambiguous;
            gbInfoText.Foreground = (link != null && link.ShowWarningV2225) || prof.Files == null || prof.Files.Count == 0 ? Amber : Green;
            gbUpdateBtn.IsEnabled = prof.Files != null && prof.Files.Count > 0;
            if (uploadChooseV2218 != null)
                uploadChooseV2218.Visibility = prof.Files != null && (prof.Files.Count > 1 || ambiguous || (link != null && link.Subfolder.Length > 0)) ? Visibility.Visible : Visibility.Collapsed;
        }

        void UpdateFromGameBanana()
        {
            if (currentProfile == null || currentProfile.Files == null || currentProfile.Files.Count == 0) return;
            var initialLinkV2218 = UploadMatchV2218.ChooseForExisting(this, modFolder, currentProfile);
            if (initialLinkV2218 == null) return;
            var pf = UploadMatchV2218.FileFor(currentProfile, initialLinkV2218);
            if (pf == null) return;
            ShowUploadV2218(currentProfile, "Latest: " + currentProfile.LatestDisplay);
            if (MessageBox.Show(this,
                "Download \"" + pf.FileName + "\" from GameBanana and replace /ultimate/mods/" + modFolder + "/ on your Switch?\n\nThe 3-second Smash heartbeat safety guard will run first.",
                "Update Cosmetic Mod from GameBanana", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            SetWorking(true);
            statusText.Text = "Downloading " + pf.FileName + " from GameBanana…";
            statusText.Foreground = Amber;
            var prof = currentProfile;
            var uploadV2218 = initialLinkV2218;

            var t = new Thread(() =>
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "sua_gb_dl_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmpDir);
                CosmeticUpdateResult res;
                try
                {
                    // Check the page again in case the saved upload was renamed or replaced since this window opened.
                    GbModProfile fresh = null;
                    try { fresh = GameBananaClient.FetchProfile(prof.ModId, false); } catch { }
                    if (fresh == null) throw new InvalidOperationException("Could not recheck the GameBanana uploads. Nothing was installed.");
                    var currentMap = UploadMatchV2218.GetMapping(modFolder) ?? new GbModMapping { Folder = modFolder, ModId = prof.ModId, Name = prof.Name, Upload = uploadV2218 };
                    if (currentMap.Upload == null) currentMap.Upload = uploadV2218;
                    var resolved = UploadMatchV2218.Resolve(currentMap, fresh, true);
                    UploadLinkV2218 selected = resolved.Link;
                    if (selected == null || !selected.Resolved)
                    {
                        selected = (UploadLinkV2218)Dispatcher.Invoke(new Func<UploadLinkV2218>(() => UploadMatchV2218.Prompt(this, modFolder, fresh.ModId, fresh.Name, resolved)));
                    }
                    if (selected == null) throw new InvalidOperationException("No GameBanana upload was selected. Nothing was installed.");
                    pf = UploadMatchV2218.FileFor(fresh, selected);
                    if (pf == null) throw new InvalidOperationException("The selected GameBanana upload is no longer available. Nothing was installed.");
                    prof = fresh;
                    uploadV2218 = selected;
                    UploadMatchV2218.SaveLink(modFolder, fresh.ModId, selected);
                    string dlPath = Path.Combine(tmpDir, Path.GetFileName(pf.FileName));
                    GameBananaClient.DownloadFile(pf.DownloadUrl, dlPath);
                    ISwitchFs fs = openTarget();
                    var target = fs != null ? PushEngine.Wrap(fs, null) : null;
                    res = CosmeticModUpdater.ReplaceModV2218(modFolder, dlPath, target, m => { if (log != null) log(m); Dispatcher.BeginInvoke(new Action(() => statusText.Text = m)); }, ctx => SafetyWarningDialog.Prompt(this, ctx), SafetyClassifier.AssessRow(row), uploadV2218);
                    if (res.Ok)
                    {
                        GameBananaClient.SaveSingleMapping(new GbModMapping
                        {
                            Folder = modFolder,
                            ModId = prof.ModId,
                            Url = prof.ProfileUrl,
                            Name = prof.Name,
                            InstalledVersion = prof.Version,
                            InstalledDateUpdated = prof.DateUpdated,
                            InstalledMd5 = pf.Md5,
                            BundleId = currentMap.BundleId ?? "",
                            Upload = uploadV2218
                        });
                    }
                }
                catch (Exception ex)
                {
                    res = new CosmeticUpdateResult { Ok = false, Message = "Download failed: " + ex.Message };
                }
                finally { try { Directory.Delete(tmpDir, true); } catch { } }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetWorking(false);
                    statusText.Text = res.Message;
                    statusText.Foreground = res.Refused ? Amber : (res.Ok ? Green : Red);
                    if (res.Ok) installedHere = true;
                    if (res.Ok && onDone != null) onDone();
                }));
            });
            t.IsBackground = true; t.Start();
        }

        void PickLocalZip()
        {
            var od = new OpenFileDialog { Title = "Select replacement mod archive for " + modFolder, Filter = "Mod archives (*.zip;*.7z;*.rar;*.tar;*.gz;*.xz;*.bz2)|*.zip;*.7z;*.rar;*.tar;*.gz;*.xz;*.bz2|All files (*.*)|*.*" };
            if (od.ShowDialog(this) != true) return;
            PushLocalSource(od.FileName);
        }

        void PickLocalFolder()
        {
            using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Select replacement mod folder for " + modFolder })
            {
                if (fb.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                PushLocalSource(fb.SelectedPath);
            }
        }

        void PushLocalSource(string srcPath)
        {
            if (MessageBox.Show(this,
                "Replace /ultimate/mods/" + modFolder + "/ on your Switch with:\n" + srcPath + "\n\nThe 3-second Smash heartbeat safety guard will run first.",
                "Replace Cosmetic Mod", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            SetWorking(true);
            statusText.Text = "Preparing replacement…";
            statusText.Foreground = Amber;
            var t = new Thread(() =>
            {
                ISwitchFs fs = null;
                try { fs = openTarget(); } catch { }
                var target = fs != null ? PushEngine.Wrap(fs, null) : null;
                var res = CosmeticModUpdater.ReplaceMod(modFolder, srcPath, target, m => { if (log != null) log(m); Dispatcher.BeginInvoke(new Action(() => statusText.Text = m)); }, ctx => SafetyWarningDialog.Prompt(this, ctx), SafetyClassifier.AssessRow(row));
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetWorking(false);
                    statusText.Text = res.Message;
                    statusText.Foreground = res.Refused ? Amber : (res.Ok ? Green : Red);
                    if (res.Ok) installedHere = true;
                    if (res.Ok && onDone != null) onDone();
                }));
            });
            t.IsBackground = true; t.Start();
        }
    }
}
