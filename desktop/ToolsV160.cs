// v1.6.0 core logic for 10 new utilities:
// 1. Mod-Crash Bisect Wizard (binary search enabled Smash mods + persistent JSON state)
// 2. Guided SD-to-SD Card Migration Assistant (FAT32 check, copy, verify, archive bits, boot-ready)
// 3. Smash Stage Mod Manager (~90 SSBU stage mappings, tournament legal tags, collision detection, safe swap)
// 4. JKSV & Checkpoint Save-Backup Auto-Sync to PC (incremental skip-unchanged + N-snapshot retention)
// 5. Hekate Boot Logo Converter (720x1280 32-bit BMP rotated 90 deg CCW) & Home Menu Theme Guard (0100000000001000)
// 6. Visual ARCropolis & Plugin Config Editor (config.toml + plugin configs, .bak backup, reset to defaults)
// 7. Privacy-Redacted Support Report (redacts user paths, usernames, FTP passwords, IPs, console serials)
// 8. Hekate NAND Backup Archiver (detects backup/<eMMC_ID>/, SHA-256 copy & post-copy verify, optional SD cleanup)
// 9. Multi-Switch Profiles (CRUD, switch active profile, Sync Master Loadout to Profile)
// 10. emuMMC exosphere.ini & DNS MITM (hosts/default.txt & emummc.txt) Safety Auditor & Repair
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SwitchAutoUpdater
{
    // =========================================================================
    // 1. Mod-Crash Bisect Wizard
    // =========================================================================
    public sealed class BisectSessionV160
    {
        public bool Active;
        public int Step;
        public string Root = "";
        public string StartedUtc = "";
        public string Culprit = "";
        public List<string> StartingEnabled = new List<string>();
        public List<string> Suspects = new List<string>();
        public List<string> ActiveTestHalf = new List<string>();
        public List<string> DisabledHalf = new List<string>();
    }

    public static class ModBisectV160
    {
        public static string StatePathOverrideForTest;

        public static string StatePath()
        {
            if (!string.IsNullOrEmpty(StatePathOverrideForTest)) return StatePathOverrideForTest;
            return EmulatorModeV200.StatePath("bisect_session.json", Path.Combine(Program.BaseDir, "bisect_session.json"));   // v2.0.0
        }

        public static BisectSessionV160 Load()
        {
            try
            {
                string p = StatePath();
                if (!File.Exists(p)) return null;
                var js = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
                var s = js.Deserialize<BisectSessionV160>(File.ReadAllText(p, Encoding.UTF8));
                if (s == null) return null;
                if (s.StartingEnabled == null) s.StartingEnabled = new List<string>();
                if (s.Suspects == null) s.Suspects = new List<string>();
                if (s.ActiveTestHalf == null) s.ActiveTestHalf = new List<string>();
                if (s.DisabledHalf == null) s.DisabledHalf = new List<string>();
                return s;
            }
            catch { return null; }
        }

        public static void Save(BisectSessionV160 session)
        {
            if (session == null) return;
            var js = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            FsSafeV1514.AtomicWriteText(StatePath(), js.Serialize(session));
        }

        public static void ClearState()
        {
            try { string p = StatePath(); if (File.Exists(p)) File.Delete(p); } catch { }
        }

        public static int EstimatedRemainingSteps(int suspectCount)
        {
            if (suspectCount <= 1) return 0;
            int steps = 0; int n = suspectCount;
            while (n > 1) { n = (n + 1) / 2; steps++; }
            return steps;
        }

        static void MoveMod(string root, string modName, bool enable)
        {
            string modsDir = Path.Combine(root, "ultimate", "mods");
            string disDir = Path.Combine(root, "ultimate", "disabled_mods");
            Directory.CreateDirectory(modsDir);
            Directory.CreateDirectory(disDir);
            string enPath = Path.Combine(modsDir, modName);
            string disPath = Path.Combine(disDir, modName);
            if (enable)
            {
                if (!Directory.Exists(enPath) && Directory.Exists(disPath)) Directory.Move(disPath, enPath);
            }
            else
            {
                if (Directory.Exists(enPath) && !Directory.Exists(disPath)) Directory.Move(enPath, disPath);
            }
        }

        static void ApplySplit(BisectSessionV160 s)
        {
            int mid = s.Suspects.Count / 2;
            if (mid < 1) mid = 1;
            s.ActiveTestHalf = s.Suspects.Take(mid).ToList();
            s.DisabledHalf = s.Suspects.Skip(mid).ToList();
            var enabledSet = new HashSet<string>(s.ActiveTestHalf, StringComparer.OrdinalIgnoreCase);
            foreach (var mod in s.StartingEnabled)
            {
                MoveMod(s.Root, mod, enabledSet.Contains(mod));
            }
        }

        public static BisectSessionV160 Start(string root, out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) { message = "SD root not found."; return null; }
            var enabledDirs = MusicManagerV1514.EnabledModDirs(root);
            var names = enabledDirs.Select(d => Path.GetFileName(d)).Where(n => !string.IsNullOrEmpty(n))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count == 0) { message = "No enabled Smash mods found in ultimate/mods/."; return null; }
            if (names.Count == 1)
            {
                var single = new BisectSessionV160
                {
                    Active = false, Step = 1, Root = root, StartedUtc = DateTime.UtcNow.ToString("o"),
                    Culprit = names[0], StartingEnabled = names, Suspects = new List<string>(names)
                };
                Save(single);
                message = "Only 1 enabled mod found: " + names[0] + ".";
                return single;
            }
            var s = new BisectSessionV160
            {
                Active = true,
                Step = 1,
                Root = root,
                StartedUtc = DateTime.UtcNow.ToString("o"),
                StartingEnabled = new List<string>(names),
                Suspects = new List<string>(names)
            };
            ApplySplit(s);
            Save(s);
            message = "Step 1: " + s.ActiveTestHalf.Count + " mod(s) enabled, " + s.DisabledHalf.Count + " suspect(s) disabled (~" + EstimatedRemainingSteps(s.Suspects.Count) + " steps remaining). Boot Smash and report whether it still crashes.";
            return s;
        }

        public static string RecordResult(BisectSessionV160 s, bool stillCrashed)
        {
            if (s == null || !s.Active) return "No active bisect session.";
            s.Suspects = stillCrashed ? new List<string>(s.ActiveTestHalf) : new List<string>(s.DisabledHalf);
            if (s.Suspects.Count <= 1)
            {
                s.Active = false;
                s.Culprit = s.Suspects.Count == 1 ? s.Suspects[0] : "";
                int restored = RestoreHealthyMods(s);
                Save(s);
                return s.Culprit.Length > 0
                    ? "Found broken mod: " + s.Culprit + " (left disabled). Automatically restored " + restored + " healthy mod(s)."
                    : "Bisect complete — no single mod isolated. Restored " + restored + " mod(s).";
            }
            s.Step++;
            ApplySplit(s);
            Save(s);
            return "Step " + s.Step + ": narrowed to " + s.Suspects.Count + " suspect(s) — " + s.ActiveTestHalf.Count + " enabled, " + s.DisabledHalf.Count + " disabled (~" + EstimatedRemainingSteps(s.Suspects.Count) + " steps left).";
        }

        public static int RestoreHealthyMods(BisectSessionV160 s)
        {
            if (s == null || string.IsNullOrEmpty(s.Root)) return 0;
            int restored = 0;
            foreach (var mod in s.StartingEnabled)
            {
                bool isCulprit = !string.IsNullOrEmpty(s.Culprit) && mod.Equals(s.Culprit, StringComparison.OrdinalIgnoreCase);
                MoveMod(s.Root, mod, !isCulprit);
                if (!isCulprit) restored++;
            }
            return restored;
        }

        public static string CancelAndRestoreAll(BisectSessionV160 s)
        {
            if (s == null) { ClearState(); return "No active bisect session."; }
            int count = 0;
            foreach (var mod in s.StartingEnabled)
            {
                MoveMod(s.Root, mod, true);
                count++;
            }
            s.Active = false;
            ClearState();
            return "Bisect canceled. Restored all " + count + " mod(s) to ultimate/mods/.";
        }
    }

    // =========================================================================
    // 2. Guided SD-to-SD Card Migration Assistant
    // =========================================================================
    public sealed class MigrationPreflightV160
    {
        public string SourceRoot = "", TargetRoot = "", TargetFormat = "";
        public bool IsFat32, HasEnoughSpace, CanProceed;
        public string FormatWarning = "";
        public long RequiredBytes, TargetFreeBytes;
        public int FileCount;
        public List<string> FoldersFound = new List<string>();
        public List<string> RootFilesFound = new List<string>();
        public List<string> Issues = new List<string>();
    }

    public sealed class MigrationResultV160
    {
        public bool Ok, Verified, BootReady;
        public int FilesCopied, ArchiveBitsFixed;
        public long BytesCopied;
        public string Summary = "";
    }

    public static class SdMigrationV160
    {
        public static string FormatOverrideForTest;
        public static long? FreeBytesOverrideForTest;

        public static readonly string[] CoreFolders = new[]
        {
            "atmosphere", "bootloader", "Nintendo", "ultimate", "switch", "emuMMC", "config", "themes", "JKSV", "backup"
        };

        public static readonly string[] RootBootFiles = new[]
        {
            "payload.bin", "hbmenu.nro", "exosphere.ini", "boot.dat", "boot.ini", "hekate_ipl.ini"
        };

        static string DetectFormat(string root)
        {
            if (FormatOverrideForTest != null) return FormatOverrideForTest;
            try { var di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))); return di.IsReady ? (di.DriveFormat ?? "") : ""; }
            catch { return ""; }
        }

        static long DetectFreeBytes(string root)
        {
            if (FreeBytesOverrideForTest.HasValue) return FreeBytesOverrideForTest.Value;
            try { var di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))); return di.IsReady ? di.AvailableFreeSpace : 0; }
            catch { return 0; }
        }

        public static MigrationPreflightV160 Preflight(string sourceRoot, string targetRoot)
        {
            var pf = new MigrationPreflightV160 { SourceRoot = sourceRoot ?? "", TargetRoot = targetRoot ?? "" };
            if (string.IsNullOrEmpty(sourceRoot) || !Directory.Exists(sourceRoot)) pf.Issues.Add("Source SD card folder does not exist.");
            if (string.IsNullOrEmpty(targetRoot) || !Directory.Exists(targetRoot)) pf.Issues.Add("Target SD card folder does not exist.");
            if (pf.Issues.Count == 0)
            {
                string sFull = Path.GetFullPath(sourceRoot).TrimEnd('\\') + "\\";
                string tFull = Path.GetFullPath(targetRoot).TrimEnd('\\') + "\\";
                if (sFull.Equals(tFull, StringComparison.OrdinalIgnoreCase) || tFull.StartsWith(sFull, StringComparison.OrdinalIgnoreCase) || sFull.StartsWith(tFull, StringComparison.OrdinalIgnoreCase))
                    pf.Issues.Add("Source and target cannot be the same drive or nested inside each other.");
            }
            if (pf.Issues.Count > 0) return pf;

            pf.TargetFormat = DetectFormat(targetRoot);
            pf.IsFat32 = pf.TargetFormat.Equals("FAT32", StringComparison.OrdinalIgnoreCase);
            if (pf.TargetFormat.Equals("exFAT", StringComparison.OrdinalIgnoreCase))
                pf.FormatWarning = "WARNING: Target card is exFAT. Switch homebrew frequently corrupts exFAT cards — format as FAT32 (32 KB clusters) before migrating.";
            else if (!pf.IsFat32 && pf.TargetFormat.Length > 0)
                pf.FormatWarning = "Target filesystem is " + pf.TargetFormat + ". Nintendo Switch requires FAT32 (32 KB clusters).";

            foreach (var dirName in CoreFolders)
            {
                string p = Path.Combine(sourceRoot, dirName);
                if (!Directory.Exists(p)) continue;
                pf.FoldersFound.Add(dirName);
                foreach (var f in Directory.GetFiles(p, "*", SearchOption.AllDirectories))
                {
                    try { pf.FileCount++; pf.RequiredBytes += new FileInfo(f).Length; } catch { }
                }
            }
            foreach (var rf in RootBootFiles)
            {
                string p = Path.Combine(sourceRoot, rf);
                if (!File.Exists(p)) continue;
                pf.RootFilesFound.Add(rf);
                try { pf.FileCount++; pf.RequiredBytes += new FileInfo(p).Length; } catch { }
            }
            if (pf.FileCount == 0) pf.Issues.Add("No Switch folders (atmosphere, bootloader, Nintendo, ultimate, switch) found on source card.");

            pf.TargetFreeBytes = DetectFreeBytes(targetRoot);
            pf.HasEnoughSpace = pf.TargetFreeBytes >= pf.RequiredBytes;
            if (!pf.HasEnoughSpace)
                pf.Issues.Add("Not enough free space on target card: need " + StorageReportV1514.Fmt(pf.RequiredBytes) + ", available " + StorageReportV1514.Fmt(pf.TargetFreeBytes) + ".");

            pf.CanProceed = pf.Issues.Count == 0;
            return pf;
        }

        public static MigrationResultV160 Migrate(string sourceRoot, string targetRoot, Action<int, int, string> onProgress, Func<bool> isCancelled)
        {
            var res = new MigrationResultV160();
            var pf = Preflight(sourceRoot, targetRoot);
            if (!pf.CanProceed) { res.Summary = "Preflight failed: " + string.Join(" ", pf.Issues.ToArray()); return res; }

            var files = new List<string>();
            foreach (var dirName in pf.FoldersFound)
            {
                string p = Path.Combine(sourceRoot, dirName);
                if (Directory.Exists(p)) files.AddRange(Directory.GetFiles(p, "*", SearchOption.AllDirectories));
            }
            foreach (var rf in pf.RootFilesFound)
            {
                string p = Path.Combine(sourceRoot, rf);
                if (File.Exists(p)) files.Add(p);
            }

            string srcBase = Path.GetFullPath(sourceRoot).TrimEnd('\\') + "\\";
            int total = files.Count;
            int done = 0;
            long copiedBytes = 0;

            foreach (var srcFile in files)
            {
                if (isCancelled != null && isCancelled()) { res.Summary = "Migration canceled after " + done + " / " + total + " files."; return res; }
                string rel = srcFile.Substring(srcBase.Length);
                string dstFile = Path.Combine(targetRoot, rel);
                string dstDir = Path.GetDirectoryName(dstFile);
                if (!string.IsNullOrEmpty(dstDir)) Directory.CreateDirectory(dstDir);
                File.Copy(srcFile, dstFile, true);
                copiedBytes += new FileInfo(dstFile).Length;
                done++;
                if (onProgress != null && (done % 25 == 0 || done == total)) onProgress(done, total, rel);
            }

            // Verify file count and total bytes on target
            int verifiedFiles = 0; long verifiedBytes = 0;
            foreach (var srcFile in files)
            {
                string rel = srcFile.Substring(srcBase.Length);
                string dstFile = Path.Combine(targetRoot, rel);
                if (!File.Exists(dstFile)) continue;
                var sFi = new FileInfo(srcFile);
                var dFi = new FileInfo(dstFile);
                if (sFi.Length == dFi.Length) { verifiedFiles++; verifiedBytes += dFi.Length; }
            }

            // Fix archive bits on target card only (never touches source)
            var archRes = ArchiveBitFixerV159.Fix(targetRoot);
            int extraArch = 0;
            string ninDir = Path.Combine(targetRoot, "Nintendo");
            if (Directory.Exists(ninDir))
            {
                foreach (var f in Directory.GetFiles(ninDir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var a = File.GetAttributes(f);
                        if ((a & FileAttributes.Archive) != 0) { File.SetAttributes(f, a & ~FileAttributes.Archive); extraArch++; }
                    }
                    catch { }
                }
            }

            res.FilesCopied = done;
            res.BytesCopied = copiedBytes;
            res.Verified = (verifiedFiles == total && verifiedBytes == pf.RequiredBytes);
            res.ArchiveBitsFixed = archRes.Repaired + extraArch;
            res.BootReady = File.Exists(Path.Combine(targetRoot, "bootloader", "hekate_ipl.ini"))
                         || File.Exists(Path.Combine(targetRoot, "atmosphere", "package3"))
                         || File.Exists(Path.Combine(targetRoot, "payload.bin"));
            res.Ok = res.Verified;
            res.Summary = (res.Ok ? "Migration verified: " : "Migration mismatch: ")
                + res.FilesCopied + " file(s) (" + StorageReportV1514.Fmt(res.BytesCopied) + "), "
                + res.ArchiveBitsFixed + " archive bit(s) cleared, "
                + (res.BootReady ? "new card is boot-ready." : "warning: boot files not detected.");
            return res;
        }
    }

    // =========================================================================
    // 3. Smash Stage Mod Manager
    // =========================================================================
    public sealed class StageMetaV160
    {
        public string InternalName = "", DisplayName = "";
        public bool TournamentLegal;
    }

    public sealed class StageModEntryV160
    {
        public string ModName = "", ModPath = "", StageFolder = "", StageDisplayName = "", RelPath = "";
        public bool TournamentLegal, Enabled, InConflict, Winner;

        public string Display()
        {
            return StageDisplayName + " [" + StageFolder + "]"
                + (TournamentLegal ? " [LEGAL]" : "")
                + "  —  " + ModName
                + (Enabled ? "" : " (disabled)")
                + (InConflict ? (Winner ? "  [CONFLICT: wins load order]" : "  [CONFLICT: overridden]") : "");
        }
    }

    public static class StageModManagerV160
    {
        static readonly Dictionary<string, StageMetaV160> Catalog = BuildCatalog();

        static Dictionary<string, StageMetaV160> BuildCatalog()
        {
            var d = new Dictionary<string, StageMetaV160>(StringComparer.OrdinalIgnoreCase);
            Action<string, string, bool> a = (id, name, legal) => d[id] = new StageMetaV160 { InternalName = id, DisplayName = name, TournamentLegal = legal };
            // Tournament legal & common counterpicks
            a("battlefield", "Battlefield", true);
            a("battlefield_s", "Small Battlefield", true);
            a("battlefield_l", "Big Battlefield", false);
            a("end", "Final Destination", true);
            a("final", "Final Destination", true);
            a("poke_stadium2", "Pokémon Stadium 2", true);
            a("animal_village", "Smashville", true);
            a("town_and_city", "Town and City", true);
            a("kalos", "Kalos Pokémon League", true);
            a("trail_castle", "Hollow Bastion", true);
            a("yoshi_story", "Yoshi's Story", true);
            a("lylat_cruise", "Lylat Cruise", true);
            a("yoshi_island", "Yoshi's Island (Brawl)", false);
            a("poke_unova", "Unova Pokémon League", false);
            a("sf_suzaku", "Suzaku Castle", false);
            a("streetfighter_suzaku", "Suzaku Castle", false);
            a("metroid_norfair", "Norfair", false);
            a("fzero_porttown", "Port Town Aero Dive", false);
            a("fe_siege", "Castle Siege", false);
            a("zelda_tower", "Great Plateau Tower", false);
            a("pickel_world", "Minecraft World", false);
            a("xenoblade_cloudsea", "Cloud Sea of Alrest", false);
            a("garreg_mach", "Garreg Mach Monastery", false);
            // Standard SSBU stages
            a("mario_castle64", "Peach's Castle (64)", false);
            a("mario_castledx", "Princess Peach's Castle (Melee)", false);
            a("mario_rainbow", "Rainbow Cruise", false);
            a("mario_past64", "Mushroom Kingdom (64)", false);
            a("mario_pastusa", "Mushroom Kingdom II", false);
            a("mario_pastx", "Mushroomy Kingdom", false);
            a("mario_dolpic", "Delfino Plaza", false);
            a("mario_galaxy", "Mario Galaxy", false);
            a("mario_3dland", "3D Land", false);
            a("mario_newbros2", "Golden Plains", false);
            a("mario_paper", "Paper Mario", false);
            a("mario_maker", "Super Mario Maker", false);
            a("mario_odyssey", "New Donk City Hall", false);
            a("mario_uworld", "Mushroom Kingdom U", false);
            a("mariokart_circuit", "Figure-8 Circuit", false);
            a("mariokart_circuitx", "Mario Circuit (Brawl)", false);
            a("mariokart_8", "Mario Circuit (Wii U)", false);
            a("dk_jungle", "Kongo Jungle (64)", false);
            a("dk_waterfall", "Kongo Falls", false);
            a("dk_lodge", "Jungle Japes", false);
            a("dk_returns", "Jungle Hijinxs", false);
            a("zelda_hyrule", "Hyrule Castle (64)", false);
            a("zelda_greatbay", "Great Bay", false);
            a("zelda_temple", "Temple", false);
            a("zelda_oldin", "Bridge of Eldin", false);
            a("zelda_pirates", "Pirate Ship", false);
            a("zelda_gerudo", "Gerudo Valley", false);
            a("zelda_train", "Spirit Train", false);
            a("zelda_skyward", "Skyloft", false);
            a("metroid_zebes", "Brinstar", false);
            a("metroid_brinstar", "Brinstar", false);
            a("metroid_kraid", "Brinstar Depths", false);
            a("metroid_orpheon", "Frigate Orpheon", false);
            a("yoshi_cartboard", "Super Happy Tree", false);
            a("yoshi_wool", "Woolly World", false);
            a("kirby_pupupu64", "Dream Land (64)", false);
            a("kirby_greens", "Green Greens", false);
            a("kirby_fountain", "Fountain of Dreams", false);
            a("kirby_halberd", "Halberd", false);
            a("kirby_gameboy", "Dream Land GB", false);
            a("kirby_cave", "The Great Cave Offensive", false);
            a("fox_corneria", "Corneria", false);
            a("fox_venom", "Venom", false);
            a("fox_lylat", "Lylat Cruise", true);
            a("poke_yamabuki", "Saffron City", false);
            a("poke_stadium", "Pokémon Stadium", false);
            a("poke_tengam", "Spear Pillar", false);
            a("poke_prism", "Prism Tower", false);
            a("fzero_mutecity3ds", "Mute City SNES", false);
            a("fzero_bigblue", "Big Blue", false);
            a("mother_onett", "Onett", false);
            a("mother_fourside", "Fourside", false);
            a("mother_newpork", "New Pork City", false);
            a("mother_magicant", "Magicant", false);
            a("ice_top", "Summit", false);
            a("fe_arena", "Arena Ferox", false);
            a("fe_colloseum", "Coliseum", false);
            a("gw_flatzone", "Flat Zone X", false);
            a("icarus_skyworld", "Skyworld", false);
            a("icarus_uprising", "Reset Bomb Forest", false);
            a("icarus_angeland", "Palutena's Temple", false);
            a("wario_madein", "WarioWare, Inc.", false);
            a("wario_gamer", "Gamer", false);
            a("mg_shadowmoses", "Shadow Moses Island", false);
            a("sonic_greenhill", "Green Hill Zone", false);
            a("sonic_windyhill", "Windy Hill Zone", false);
            a("pikmin_planet", "Distant Planet", false);
            a("pikmin_garden", "Garden of Hope", false);
            a("animal_island", "Tortimer Island", false);
            a("animal_city", "Town and City", true);
            a("rock_wily", "Wily Castle", false);
            a("wiifit_studio", "Wii Fit Studio", false);
            a("punchout_ring", "Boxing Ring", false);
            a("xeno_gaur", "Gaur Plain", false);
            a("duckhunt_field", "Duck Hunt", false);
            a("pac_land", "Pac-Land", false);
            a("ff_midgar", "Midgar", false);
            a("ff_cave", "Northern Cave", false);
            a("bayo_clock", "Umbra Clock Tower", false);
            a("spla_parking", "Moray Towers", false);
            a("dracula_castle", "Dracula's Castle", false);
            a("jack_mementoes", "Mementos", false);
            a("persona_mementos", "Mementos", false);
            a("brave_altar", "Yggdrasil's Altar", false);
            a("dq_altar", "Yggdrasil's Altar", false);
            a("buddy_spiral", "Spiral Mountain", false);
            a("banjo_spiral", "Spiral Mountain", false);
            a("dolly_stadium", "King of Fighters Stadium", false);
            a("fatal_fury_stadium", "King of Fighters Stadium", false);
            a("tantan_spring", "Spring Stadium", false);
            a("arms_spring", "Spring Stadium", false);
            a("demon_dojo", "Mishima Dojo", false);
            a("tekken_dojo", "Mishima Dojo", false);
            a("training", "Training", false);
            return d;
        }

        public static StageMetaV160 Lookup(string internalName)
        {
            StageMetaV160 m;
            if (!string.IsNullOrEmpty(internalName) && Catalog.TryGetValue(internalName.Trim(), out m)) return m;
            return new StageMetaV160 { InternalName = internalName ?? "", DisplayName = internalName ?? "Unknown Stage", TournamentLegal = false };
        }

        public static List<StageMetaV160> AllKnownStages()
        {
            return Catalog.Values.OrderByDescending(x => x.TournamentLegal).ThenBy(x => x.DisplayName).ToList();
        }

        public static List<StageModEntryV160> Scan(string root, string choiceKey = null)
        {
            var list = new List<StageModEntryV160>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;
            var scopeV2123 = SoundsScanCacheV2123.Scope;
            var enabledDirs = scopeV2123 != null ? new List<string>() : MusicManagerV1514.EnabledModDirs(root, choiceKey);
            var enabledSet = new HashSet<string>(enabledDirs, StringComparer.OrdinalIgnoreCase);

            Action<string, bool> scanModDir = (modDir, isEnabled) =>
            {
                if (scopeV2123 != null)   // v2.1.23: per-mod cached contents
                {
                    foreach (string cf in scopeV2123.Mod(modDir).Stages)
                    {
                        var cm = Lookup(cf);
                        list.Add(new StageModEntryV160 { ModName = Path.GetFileName(modDir), ModPath = modDir, StageFolder = cf, StageDisplayName = cm.DisplayName, TournamentLegal = cm.TournamentLegal, Enabled = false, RelPath = "stage/" + cf });
                    }
                    return;
                }
                string stDir = Path.Combine(modDir, "stage");
                if (!Directory.Exists(stDir)) return;
                string modName = Path.GetFileName(modDir);
                foreach (var sub in Directory.GetDirectories(stDir))
                {
                    string folder = Path.GetFileName(sub);
                    if (string.IsNullOrEmpty(folder) || folder.EndsWith(".__swap_tmp__", StringComparison.OrdinalIgnoreCase)) continue;
                    var meta = Lookup(folder);
                    list.Add(new StageModEntryV160
                    {
                        ModName = modName,
                        ModPath = modDir,
                        StageFolder = folder,
                        StageDisplayName = meta.DisplayName,
                        TournamentLegal = meta.TournamentLegal,
                        Enabled = isEnabled,
                        RelPath = "stage/" + folder
                    });
                }
            };

            string enRoot = Path.Combine(root, "ultimate", "mods");
            if (Directory.Exists(enRoot))
                foreach (var d in Directory.GetDirectories(enRoot).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    scanModDir(d, enabledSet.Contains(d));

            string disRoot = Path.Combine(root, "ultimate", "disabled_mods");
            if (Directory.Exists(disRoot))
                foreach (var d in Directory.GetDirectories(disRoot).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    scanModDir(d, false);

            // v2.1.7: effective enabled state = main Smash Mods list logic (disabled_mods + selected ARCropolis workspace preset).
            var wsV217 = WorkspaceStateV217.Read(root, choiceKey);
            foreach (var it in list) it.Enabled = wsV217.IsEnabled(it.ModPath);

            // Detect collisions among enabled stage mods (only mods effectively enabled in the active workspace)
            foreach (var grp in list.Where(x => x.Enabled).GroupBy(x => x.StageFolder, StringComparer.OrdinalIgnoreCase))
            {
                var items = grp.OrderBy(x => x.ModName, StringComparer.OrdinalIgnoreCase).ToList();
                if (items.Count > 1)
                {
                    foreach (var it in items) it.InConflict = true;
                    items[items.Count - 1].Winner = true;
                }
            }
            return list;
        }

        public static string SetEnabled(StageModEntryV160 entry, bool enable, string root)
        {
            if (entry == null || string.IsNullOrEmpty(root)) return "Invalid stage mod entry.";
            string enDir = Path.Combine(root, "ultimate", "mods");
            string disDir = Path.Combine(root, "ultimate", "disabled_mods");
            Directory.CreateDirectory(enDir);
            Directory.CreateDirectory(disDir);
            string target = Path.Combine(enable ? enDir : disDir, entry.ModName);
            if (string.Equals(entry.ModPath, target, StringComparison.OrdinalIgnoreCase)) return "Already " + (enable ? "enabled" : "disabled") + ".";
            if (Directory.Exists(target)) return "Destination folder already exists: " + target;
            Directory.Move(entry.ModPath, target);
            return (enable ? "Enabled " : "Disabled ") + entry.ModName + ".";
        }

        // Two-phase safe rename inside <modPath>/stage/ so nothing is ever clobbered.
        public static string SwapStageFolder(string modPath, string fromStage, string toStage)
        {
            if (string.IsNullOrEmpty(modPath) || string.IsNullOrEmpty(fromStage) || string.IsNullOrEmpty(toStage))
                return "Invalid stage swap arguments.";
            if (fromStage.Equals(toStage, StringComparison.OrdinalIgnoreCase)) return "Source and target stage are identical.";
            string stageDir = Path.Combine(modPath, "stage");
            string fromPath = Path.Combine(stageDir, fromStage);
            string toPath = Path.Combine(stageDir, toStage);
            if (!Directory.Exists(fromPath)) return "Stage folder not found: " + fromStage;

            string tmpPath = Path.Combine(stageDir, fromStage + ".__swap_tmp__");
            if (Directory.Exists(tmpPath)) Directory.Delete(tmpPath, true);

            if (Directory.Exists(toPath))
            {
                Directory.Move(fromPath, tmpPath);
                Directory.Move(toPath, fromPath);
                Directory.Move(tmpPath, toPath);
                return "Swapped stage folders " + fromStage + " <-> " + toStage + ".";
            }
            else
            {
                Directory.Move(fromPath, tmpPath);
                Directory.Move(tmpPath, toPath);
                return "Moved stage folder " + fromStage + " -> " + toStage + ".";
            }
        }
    }

    // =========================================================================
    // 4. JKSV & Checkpoint Save-Backup Auto-Sync to PC
    // =========================================================================
    public sealed class SaveSourceV160
    {
        public string Tool = "", TitleName = "", FullPath = "";
        public int FileCount;
        public long TotalBytes;
        public DateTime LatestWriteUtc;
    }

    public sealed class SaveSyncResultV160
    {
        public int CopiedFiles, SkippedUnchangedFiles, PrunedSnapshots;
        public long CopiedBytes;
        public string SnapshotDir = "", Summary = "";
    }

    public static class SaveBackupSyncV160
    {
        public static string DefaultDestRoot()
        {
            return Directory.Exists(@"C:\SwitchModding") ? @"C:\SwitchModding\SaveBackups" : Path.Combine(Program.BaseDir, "SaveBackups");
        }

        public static List<SaveSourceV160> ScanSources(string sdRoot)
        {
            var list = new List<SaveSourceV160>();
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) return list;
            var roots = new[]
            {
                new[] { "JKSV", Path.Combine(sdRoot, "JKSV") },
                new[] { "Checkpoint", Path.Combine(sdRoot, "switch", "Checkpoint", "saves") }
            };
            foreach (var pair in roots)
            {
                if (!Directory.Exists(pair[1])) continue;
                foreach (var dir in Directory.GetDirectories(pair[1]).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
                    if (files.Length == 0) continue;
                    long bytes = 0; DateTime latest = DateTime.MinValue;
                    foreach (var f in files)
                    {
                        try { var fi = new FileInfo(f); bytes += fi.Length; if (fi.LastWriteTimeUtc > latest) latest = fi.LastWriteTimeUtc; } catch { }
                    }
                    list.Add(new SaveSourceV160
                    {
                        Tool = pair[0],
                        TitleName = Path.GetFileName(dir),
                        FullPath = dir,
                        FileCount = files.Length,
                        TotalBytes = bytes,
                        LatestWriteUtc = latest
                    });
                }
            }
            return list;
        }

        public static SaveSyncResultV160 SyncToPc(string sdRoot, string destRoot, int keepSnapshots = 5, string snapshotTagOverride = null)
        {
            var res = new SaveSyncResultV160();
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) { res.Summary = "SD card not connected."; return res; }
            if (string.IsNullOrEmpty(destRoot)) destRoot = DefaultDestRoot();
            if (keepSnapshots < 1) keepSnapshots = 1;
            Directory.CreateDirectory(destRoot);

            var sources = ScanSources(sdRoot);
            if (sources.Count == 0) { res.Summary = "No JKSV or Checkpoint save backups found on SD card."; return res; }

            string mirrorRoot = Path.Combine(destRoot, "_latest_mirror");
            Directory.CreateDirectory(mirrorRoot);

            var changed = new List<string[]>(); // [srcFile, relPath]
            foreach (var src in sources)
            {
                string srcBase = Path.GetFullPath(src.FullPath).TrimEnd('\\') + "\\";
                foreach (var f in Directory.GetFiles(src.FullPath, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.Combine(src.Tool, src.TitleName, f.Substring(srcBase.Length));
                    string mirrorFile = Path.Combine(mirrorRoot, rel);
                    bool same = false;
                    if (File.Exists(mirrorFile))
                    {
                        var sFi = new FileInfo(f);
                        var mFi = new FileInfo(mirrorFile);
                        if (sFi.Length == mFi.Length && Math.Abs((sFi.LastWriteTimeUtc - mFi.LastWriteTimeUtc).TotalSeconds) < 2.0)
                            same = true;
                    }
                    if (same) res.SkippedUnchangedFiles++;
                    else changed.Add(new[] { f, rel });
                }
            }

            if (changed.Count == 0)
            {
                res.Summary = "All saves already up to date (" + res.SkippedUnchangedFiles + " unchanged file(s) skipped).";
                return res;
            }

            string snapsRoot = Path.Combine(destRoot, "snapshots");
            Directory.CreateDirectory(snapsRoot);
            string tag = !string.IsNullOrEmpty(snapshotTagOverride) ? snapshotTagOverride : DateTime.Now.ToString("yyyy-MM-dd_HHmmss_fff");
            string snapDir = Path.Combine(snapsRoot, tag);
            Directory.CreateDirectory(snapDir);
            res.SnapshotDir = snapDir;

            foreach (var pair in changed)
            {
                string srcFile = pair[0];
                string rel = pair[1];
                DateTime mtime = File.GetLastWriteTimeUtc(srcFile);

                string mDst = Path.Combine(mirrorRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(mDst));
                File.Copy(srcFile, mDst, true);
                File.SetLastWriteTimeUtc(mDst, mtime);

                string sDst = Path.Combine(snapDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(sDst));
                File.Copy(srcFile, sDst, true);
                File.SetLastWriteTimeUtc(sDst, mtime);

                res.CopiedFiles++;
                res.CopiedBytes += new FileInfo(sDst).Length;
            }

            // Retention: keep last N snapshots
            var allSnaps = Directory.GetDirectories(snapsRoot).OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = keepSnapshots; i < allSnaps.Count; i++)
            {
                try { Directory.Delete(allSnaps[i], true); res.PrunedSnapshots++; } catch { }
            }

            res.Summary = "Synced " + res.CopiedFiles + " new/changed save file(s) (" + StorageReportV1514.Fmt(res.CopiedBytes)
                + "), skipped " + res.SkippedUnchangedFiles + " unchanged"
                + (res.PrunedSnapshots > 0 ? ", pruned " + res.PrunedSnapshots + " old snapshot(s)." : ".");
            return res;
        }
    }

    // =========================================================================
    // 5. Hekate Boot Logo Converter & Home Menu Theme Guard (NXThemes)
    // =========================================================================
    public static class BootLogoAndThemeV160
    {
        public const string HomeMenuTitleId = "0100000000001000";

        // Converts PNG/JPG/BMP -> 1280x720 letterboxed landscape -> rotated 90 deg CCW -> 720x1280 32-bit BMP.
        public static bool ConvertBootLogo(string sourceImagePath, string outputBmpPath, out string info)
        {
            info = "";
            if (string.IsNullOrEmpty(sourceImagePath) || !File.Exists(sourceImagePath)) { info = "Source image not found."; return false; }
            try
            {
                using (var src = Image.FromFile(sourceImagePath))
                using (var landscape = new Bitmap(1280, 720, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(landscape))
                    {
                        g.Clear(Color.Black);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        double scale = Math.Min(1280.0 / src.Width, 720.0 / src.Height);
                        int w = Math.Max(1, (int)Math.Round(src.Width * scale));
                        int h = Math.Max(1, (int)Math.Round(src.Height * scale));
                        int x = (1280 - w) / 2;
                        int y = (720 - h) / 2;
                        g.DrawImage(src, x, y, w, h);
                    }
                    // Hekate expects 720x1280 rotated 90 degrees counter-clockwise
                    landscape.RotateFlip(RotateFlipType.Rotate270FlipNone);

                    string outDir = Path.GetDirectoryName(outputBmpPath);
                    if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
                    if (File.Exists(outputBmpPath))
                    {
                        string bak = outputBmpPath + ".bak";
                        File.Copy(outputBmpPath, bak, true);
                    }
                    string tmp = outputBmpPath + ".tmp_bmp";
                    landscape.Save(tmp, ImageFormat.Bmp);
                    if (File.Exists(outputBmpPath)) File.Delete(outputBmpPath);
                    File.Move(tmp, outputBmpPath);
                    info = "Saved 720x1280 32-bit BMP (rotated 90° CCW for Hekate): " + outputBmpPath;
                    return true;
                }
            }
            catch (Exception ex) { info = "Conversion failed: " + ex.Message; return false; }
        }

        public static List<string> ListThemePacks(string sdRoot)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(sdRoot)) return list;
            string td = Path.Combine(sdRoot, "themes");
            if (!Directory.Exists(td)) return list;
            try
            {
                foreach (var f in Directory.GetFiles(td, "*.nxtheme", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    list.Add(f.Substring(sdRoot.TrimEnd('\\').Length + 1).Replace('\\', '/'));
            }
            catch { }
            return list;
        }

        public static bool HasCustomHomeMenuTheme(string sdRoot)
        {
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) return false;
            string dir = Path.Combine(sdRoot, "atmosphere", "contents", HomeMenuTitleId);
            if (!Directory.Exists(dir)) return false;
            try { return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length > 0; }
            catch { return false; }
        }

        public static bool HasCustomHomeMenuTheme(IPushTarget target)
        {
            if (target == null) return false;
            try
            {
                if (target.Exists("atmosphere/contents/" + HomeMenuTitleId + "/romfs/lyt/ResidentMenu.szs")) return true;
                if (target.Exists("atmosphere/contents/" + HomeMenuTitleId + "/romfs/lyt/Entrance.szs")) return true;
                if (target.Exists("atmosphere/contents/" + HomeMenuTitleId + "/romfs/lyt/Flaunch.szs")) return true;
                if (target.Exists("atmosphere/contents/" + HomeMenuTitleId + "/romfs")) return true;
                if (target.Exists("atmosphere/contents/" + HomeMenuTitleId)) return true;
            }
            catch { }
            return false;
        }

        public static string ClearCustomHomeMenuTheme(string sdRoot, out string backupDir)
        {
            backupDir = "";
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) return "SD card not connected.";
            string src = Path.Combine(sdRoot, "atmosphere", "contents", HomeMenuTitleId);
            if (!Directory.Exists(src)) return "No custom Home Menu theme (" + HomeMenuTitleId + ") is installed.";

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            backupDir = Path.Combine(sdRoot, "themes", "cleared_backup_" + stamp, HomeMenuTitleId);
            Directory.CreateDirectory(backupDir);
            string srcBase = Path.GetFullPath(src).TrimEnd('\\') + "\\";
            int count = 0;
            foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(srcBase.Length);
                string dst = Path.Combine(backupDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(f, dst, true);
                count++;
            }
            Directory.Delete(src, true);
            return "Cleared custom Home Menu theme (" + count + " file(s) backed up to themes/cleared_backup_" + stamp + "/). Safe to update firmware.";
        }
    }

    // =========================================================================
    // 6. Visual ARCropolis & Plugin Config Editor
    // =========================================================================
    public sealed class ArcConfigModelV160
    {
        public bool AutoUpdate = true;
        public bool BetaUpdates = false;
        public bool Debug = false;
        public bool LogToFile = false;
        public string LoggingLevel = "Info";
        public bool LegacyDiscovery = true;
        public string Region = "us_en";
        public bool SkipTitleScene = false;
        public List<string> RawLines = new List<string>();
    }

    public static class ArcConfigEditorV160
    {
        public static string ConfigPath(string sdRoot)
        {
            return Path.Combine(sdRoot, "ultimate", "arcropolis", "config.toml");
        }

        public static ArcConfigModelV160 Load(string sdRoot)
        {
            var m = new ArcConfigModelV160();
            string p = ConfigPath(sdRoot);
            if (!File.Exists(p)) return m;
            m.RawLines = File.ReadAllLines(p, Encoding.UTF8).ToList();
            foreach (var raw in m.RawLines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                string v = line.Substring(eq + 1).Trim();
                int hash = v.IndexOf('#');
                if (hash >= 0 && !v.StartsWith("\"")) v = v.Substring(0, hash).Trim();
                v = v.Trim('"');
                if (k == "auto_update") m.AutoUpdate = v.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (k == "beta_updates") m.BetaUpdates = v.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (k == "debug") m.Debug = v.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (k == "log_to_file") m.LogToFile = v.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (k == "logging_level" || k == "logger_level") m.LoggingLevel = v;
                else if (k == "legacy_discovery") m.LegacyDiscovery = v.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (k == "region") m.Region = v;
                else if (k == "skip_title_scene") m.SkipTitleScene = v.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            return m;
        }

        static string DefaultToml(ArcConfigModelV160 m)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# ARCropolis configuration (managed by Switch Mods Auto-Updater)");
            sb.AppendLine("[updater]");
            sb.AppendLine("auto_update = " + (m.AutoUpdate ? "true" : "false"));
            sb.AppendLine("beta_updates = " + (m.BetaUpdates ? "true" : "false"));
            sb.AppendLine();
            sb.AppendLine("[logger]");
            sb.AppendLine("log_to_file = " + (m.LogToFile ? "true" : "false"));
            sb.AppendLine("logging_level = \"" + (m.LoggingLevel ?? "Info") + "\"");
            sb.AppendLine();
            sb.AppendLine("[misc]");
            sb.AppendLine("debug = " + (m.Debug ? "true" : "false"));
            sb.AppendLine("legacy_discovery = " + (m.LegacyDiscovery ? "true" : "false"));
            sb.AppendLine("region = \"" + (m.Region ?? "us_en") + "\"");
            sb.AppendLine("skip_title_scene = " + (m.SkipTitleScene ? "true" : "false"));
            return sb.ToString();
        }

        public static string Save(string sdRoot, ArcConfigModelV160 m)
        {
            string p = ConfigPath(sdRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            if (File.Exists(p)) File.Copy(p, p + ".bak", true);

            if (m.RawLines == null || m.RawLines.Count == 0)
            {
                string txt = DefaultToml(m);
                FsSafeV1514.AtomicWriteText(p, txt);
                m.RawLines = txt.Replace("\r\n", "\n").Split('\n').ToList();
                return "Saved ARCropolis config.toml.";
            }

            var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "auto_update", m.AutoUpdate ? "true" : "false" },
                { "beta_updates", m.BetaUpdates ? "true" : "false" },
                { "debug", m.Debug ? "true" : "false" },
                { "log_to_file", m.LogToFile ? "true" : "false" },
                { "logging_level", "\"" + (m.LoggingLevel ?? "Info") + "\"" },
                { "legacy_discovery", m.LegacyDiscovery ? "true" : "false" },
                { "region", "\"" + (m.Region ?? "us_en") + "\"" },
                { "skip_title_scene", m.SkipTitleScene ? "true" : "false" }
            };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var outLines = new List<string>();
            foreach (var raw in m.RawLines)
            {
                string trimmed = raw.Trim();
                int eq = trimmed.IndexOf('=');
                if (!trimmed.StartsWith("#") && !trimmed.StartsWith("[") && eq > 0)
                {
                    string k = trimmed.Substring(0, eq).Trim();
                    string newVal;
                    if (updates.TryGetValue(k, out newVal))
                    {
                        outLines.Add(k + " = " + newVal);
                        seen.Add(k);
                        continue;
                    }
                }
                outLines.Add(raw);
            }
            foreach (var kv in updates)
                if (!seen.Contains(kv.Key)) outLines.Add(kv.Key + " = " + kv.Value);

            FsSafeV1514.AtomicWriteText(p, string.Join("\n", outLines.ToArray()) + "\n");
            m.RawLines = outLines;
            return "Saved ARCropolis config.toml (backup at config.toml.bak).";
        }

        public static string ResetToDefaults(string sdRoot)
        {
            string p = ConfigPath(sdRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            if (File.Exists(p)) File.Copy(p, p + ".bak", true);
            var def = new ArcConfigModelV160();
            FsSafeV1514.AtomicWriteText(p, DefaultToml(def));
            return "Reset ARCropolis config.toml to defaults (previous file backed up to config.toml.bak).";
        }

        public static List<string> FindPluginConfigs(string sdRoot)
        {
            var found = new List<string>();
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) return found;
            var searchDirs = new[]
            {
                Path.Combine(sdRoot, "ultimate", "arcropolis"),
                Path.Combine(sdRoot, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins"),
                Path.Combine(sdRoot, "config")
            };
            var exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".toml", ".ini", ".json" };
            foreach (var dir in searchDirs)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        if (!exts.Contains(Path.GetExtension(f))) continue;
                        if (f.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) continue;
                        found.Add(f);
                    }
                }
                catch { }
            }
            return found.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool ValidateConfigText(string filePath, string text, out string error)
        {
            error = "";
            string ext = Path.GetExtension(filePath ?? "").ToLowerInvariant();
            if (ext == ".json")
            {
                try { new JavaScriptSerializer().DeserializeObject(text ?? ""); return true; }
                catch (Exception ex) { error = "Invalid JSON: " + ex.Message; return false; }
            }
            // Basic INI/TOML validation
            var lines = (text ?? "").Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                if (l.Length == 0 || l.StartsWith("#") || l.StartsWith(";")) continue;
                if (l.StartsWith("["))
                {
                    if (!l.EndsWith("]")) { error = "Line " + (i + 1) + ": unclosed section header."; return false; }
                    continue;
                }
                if (!l.Contains("=")) { error = "Line " + (i + 1) + ": expected 'key = value'."; return false; }
            }
            return true;
        }

        public static string SavePluginConfig(string filePath, string text)
        {
            string err;
            if (!ValidateConfigText(filePath, text, out err)) return "Validation failed: " + err;
            if (File.Exists(filePath)) File.Copy(filePath, filePath + ".bak", true);
            FsSafeV1514.AtomicWriteText(filePath, text ?? "");
            return "Saved " + Path.GetFileName(filePath) + " (backup created).";
        }
    }

    // =========================================================================
    // 7. Privacy-Redacted Support Report
    // =========================================================================
    public static class SupportReportV160
    {
        public static string Redact(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            string s = input;
            // 1. Windows user paths: C:\Users\<name> or C:/Users/<name>
            s = Regex.Replace(s, @"([A-Za-z]:\\Users\\)[^\\\r\n""']+", "$1<USER>", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"([A-Za-z]:/Users/)[^/\r\n""']+", "$1<USER>", RegexOptions.IgnoreCase);
            // 2. Current OS username if non-trivial
            try
            {
                string u = Environment.UserName ?? "";
                if (u.Length >= 3) s = Regex.Replace(s, Regex.Escape(u), "<USER>", RegexOptions.IgnoreCase);
            }
            catch { }
            // 3. FTP passwords & credentials
            s = Regex.Replace(s, @"(""ftp_pass""\s*:\s*"")[^""]*("")", "$1<REDACTED>$2", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"((?:password|pass|passwd|ftp_pass|token)\s*[=:]\s*)[^\s,;""'\r\n]+", "$1<REDACTED>", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(ftp://[^:\s/@]+:)[^@\s/]+(@)", "$1<REDACTED>$2", RegexOptions.IgnoreCase);
            // 4. Switch console serial numbers (XAW, XAJ, XKW, XKJ, XTJ, XTW, XAK + 7-11 digits/chars)
            s = Regex.Replace(s, @"\b(X(?:AW|AJ|KW|KJ|TJ|TW|AK|BW)[0-9A-Z]{7,11})\b", "<REDACTED_SERIAL>", RegexOptions.IgnoreCase);
            // 5. Private / LAN IPv4 addresses (192.168.x.x, 10.x.x.x, 172.16-31.x.x) and ftp_host IPs
            s = Regex.Replace(s, @"\b(?:192\.168|10\.\d{1,3}|172\.(?:1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}\b", "<REDACTED_IP>");
            s = Regex.Replace(s, @"(""ftp_host""\s*:\s*"")\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}("")", "$1<REDACTED_IP>$2", RegexOptions.IgnoreCase);
            return s;
        }

        public static string Generate(string sdRoot, string appVersion, string switchFw, string ssbuVer, AppSettings settings, string extraLog = "")
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Switch Mods Auto-Updater Support Report (Privacy-Redacted) ===");
            sb.AppendLine("Generated (UTC): " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("App Version: " + (appVersion ?? RemoteSources.AppVersion));
            sb.AppendLine("Switch Firmware: " + (string.IsNullOrEmpty(switchFw) ? "Unknown" : switchFw));
            sb.AppendLine("SSBU Version: " + (string.IsNullOrEmpty(ssbuVer) ? "Unknown" : ssbuVer));
            if (settings != null)
            {
                sb.AppendLine("Connection Mode: " + settings.ConnectionMode + " | FTP Host: " + (string.IsNullOrEmpty(settings.FtpHost) ? "(auto)" : settings.FtpHost) + ":" + settings.FtpPort);
                if (!string.IsNullOrEmpty(settings.FtpPass)) sb.AppendLine("ftp_pass = " + settings.FtpPass); // will be redacted below
            }

            if (!string.IsNullOrEmpty(sdRoot) && Directory.Exists(sdRoot))
            {
                sb.AppendLine();
                sb.AppendLine("--- Core Files ---");
                sb.AppendLine("atmosphere/package3: " + (File.Exists(Path.Combine(sdRoot, "atmosphere", "package3")) ? "Present" : "Missing"));
                sb.AppendLine("bootloader/nyx.bin: " + (File.Exists(Path.Combine(sdRoot, "bootloader", "nyx.bin")) ? "Present" : "Missing"));
                sb.AppendLine("switch/daybreak.nro: " + (File.Exists(Path.Combine(sdRoot, "switch", "daybreak.nro")) ? "Present" : "Missing"));
                sb.AppendLine("Home Menu Theme (0100000000001000): " + (BootLogoAndThemeV160.HasCustomHomeMenuTheme(sdRoot) ? "Installed" : "None"));

                sb.AppendLine();
                sb.AppendLine("--- Enabled Sysmodules ---");
                var sysmods = SysmoduleManagerV1514.List(sdRoot).Where(x => x.Enabled).ToList();
                if (sysmods.Count == 0) sb.AppendLine("(none)");
                else foreach (var sm in sysmods) sb.AppendLine("- " + sm.Name + " (" + sm.Tid + ")");

                sb.AppendLine();
                sb.AppendLine("--- Skyline Plugins ---");
                string plugDir = Path.Combine(sdRoot, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins");
                if (Directory.Exists(plugDir))
                {
                    var plugs = Directory.GetFiles(plugDir, "*.nro").Select(Path.GetFileName).OrderBy(x => x).ToList();
                    if (plugs.Count == 0) sb.AppendLine("(none)");
                    else foreach (var pl in plugs) sb.AppendLine("- " + pl);
                }
                else sb.AppendLine("(folder not present)");

                sb.AppendLine();
                sb.AppendLine("--- Overlays ---");
                string ovlDir = Path.Combine(sdRoot, "switch", ".overlays");
                if (Directory.Exists(ovlDir))
                {
                    var ovls = Directory.GetFiles(ovlDir, "*.ovl").Select(Path.GetFileName).OrderBy(x => x).ToList();
                    if (ovls.Count == 0) sb.AppendLine("(none)");
                    else foreach (var ov in ovls) sb.AppendLine("- " + ov);
                }
                else sb.AppendLine("(folder not present)");

                sb.AppendLine();
                sb.AppendLine("--- hekate_ipl.ini Summary ---");
                string iniPath = HekateEditorV1514.IniPath(sdRoot);
                if (File.Exists(iniPath))
                {
                    var ini = HekateIniV1514.Parse(File.ReadAllText(iniPath));
                    sb.AppendLine("autoboot=" + ini.Autoboot + ", bootwait=" + ini.Bootwait + ", entries=" + ini.BootEntries.Count);
                    foreach (var sec in ini.BootEntries) sb.AppendLine("- [" + sec.Header + "]");
                }
                else sb.AppendLine("(missing)");

                sb.AppendLine();
                sb.AppendLine("--- Latest Crash Log ---");
                var crashes = CrashLogDecoderV1514.Scan(sdRoot, 3);
                if (crashes.Count == 0) sb.AppendLine("(no crash reports)");
                else foreach (var c in crashes) sb.AppendLine("- " + c.Summary());

                sb.AppendLine();
                sb.AppendLine("--- SD Health Summary ---");
                foreach (var h in SdHealthV1514.Check(sdRoot)) sb.AppendLine("- [" + h.Level.ToUpperInvariant() + "] " + h.Name + ": " + h.Detail);
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("(SD card not connected — local SD details omitted)");
            }

            if (!string.IsNullOrEmpty(extraLog))
            {
                sb.AppendLine();
                sb.AppendLine("--- Recent Log Excerpt ---");
                sb.AppendLine(extraLog);
            }

            return Redact(sb.ToString());
        }
    }

    // =========================================================================
    // 8. Hekate NAND Backup Archiver
    // =========================================================================
    public sealed class NandBackupV160
    {
        public string EmmcId = "", SourceDir = "", Notes = "";
        public bool HasBoot0, HasBoot1, IsComplete;
        public List<string> RawnandFiles = new List<string>();
        public long TotalBytes;
    }

    public sealed class NandArchiveResultV160
    {
        public bool Ok, Verified, RemovedFromSd;
        public int FilesArchived;
        public long TotalBytes;
        public string DestDir = "", Summary = "";
    }

    public static class NandArchiverV160
    {
        public static long MinExpectedBytesForTest = -1; // -1 = production warning threshold (~28 GB note only)

        public static List<NandBackupV160> Detect(string sdRoot)
        {
            var list = new List<NandBackupV160>();
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) return list;
            string backupRoot = Path.Combine(sdRoot, "backup");
            if (!Directory.Exists(backupRoot)) return list;

            foreach (var dir in Directory.GetDirectories(backupRoot))
            {
                var nb = new NandBackupV160
                {
                    EmmcId = Path.GetFileName(dir),
                    SourceDir = dir
                };
                var files = Directory.GetFiles(dir, "*", SearchOption.TopDirectoryOnly);
                foreach (var f in files)
                {
                    string name = Path.GetFileName(f);
                    long len = new FileInfo(f).Length;
                    nb.TotalBytes += len;
                    if (name.Equals("BOOT0", StringComparison.OrdinalIgnoreCase)) nb.HasBoot0 = true;
                    else if (name.Equals("BOOT1", StringComparison.OrdinalIgnoreCase)) nb.HasBoot1 = true;
                    else if (name.StartsWith("rawnand.bin", StringComparison.OrdinalIgnoreCase)) nb.RawnandFiles.Add(name);
                }
                nb.RawnandFiles.Sort(StringComparer.OrdinalIgnoreCase);
                nb.IsComplete = nb.HasBoot0 && nb.HasBoot1 && nb.RawnandFiles.Count > 0;
                if (!nb.IsComplete) nb.Notes = "Incomplete backup (missing BOOT0, BOOT1, or rawnand.bin parts).";
                else if (MinExpectedBytesForTest < 0 && nb.TotalBytes < 28L * 1024 * 1024 * 1024)
                    nb.Notes = "All expected filenames present (" + StorageReportV1514.Fmt(nb.TotalBytes) + "; standard full eMMC is ~29.1 GB).";
                else nb.Notes = "Complete Hekate NAND backup (" + StorageReportV1514.Fmt(nb.TotalBytes) + ").";
                list.Add(nb);
            }
            return list;
        }

        public static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static NandArchiveResultV160 ArchiveToPc(NandBackupV160 backup, string destRoot, bool removeFromSdAfterVerify, Action<int, int, string> progress)
        {
            var res = new NandArchiveResultV160();
            if (backup == null || !Directory.Exists(backup.SourceDir)) { res.Summary = "NAND backup folder not found."; return res; }
            if (string.IsNullOrEmpty(destRoot)) { res.Summary = "Destination folder is required."; return res; }

            string destDir = Path.Combine(destRoot, "NAND_" + backup.EmmcId);
            Directory.CreateDirectory(destDir);
            res.DestDir = destDir;

            var files = Directory.GetFiles(backup.SourceDir, "*", SearchOption.AllDirectories);
            string srcBase = Path.GetFullPath(backup.SourceDir).TrimEnd('\\') + "\\";
            var sums = new List<string>();
            bool allMatch = true;
            int idx = 0;

            foreach (var srcFile in files)
            {
                idx++;
                string rel = srcFile.Substring(srcBase.Length);
                string dstFile = Path.Combine(destDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dstFile));
                if (progress != null) progress(idx, files.Length, "Copying & hashing " + rel);

                string srcHash = Sha256File(srcFile);
                File.Copy(srcFile, dstFile, true);
                string dstHash = Sha256File(dstFile);
                if (!srcHash.Equals(dstHash, StringComparison.OrdinalIgnoreCase))
                {
                    allMatch = false;
                    break;
                }
                sums.Add(dstHash + "  " + rel.Replace('\\', '/'));
                res.FilesArchived++;
                res.TotalBytes += new FileInfo(dstFile).Length;
            }

            res.Verified = allMatch && res.FilesArchived == files.Length;
            if (res.Verified)
            {
                FsSafeV1514.AtomicWriteText(Path.Combine(destDir, "SHA256SUMS.txt"), string.Join("\n", sums.ToArray()) + "\n");
                if (removeFromSdAfterVerify)
                {
                    Directory.Delete(backup.SourceDir, true);
                    res.RemovedFromSd = true;
                }
            }
            res.Ok = res.Verified;
            res.Summary = res.Verified
                ? "Verified SHA-256 for " + res.FilesArchived + " file(s) (" + StorageReportV1514.Fmt(res.TotalBytes) + ")." + (res.RemovedFromSd ? " Removed original from SD card." : " Original kept on SD card.")
                : "Verification FAILED — original NAND backup on SD card was NOT deleted.";
            return res;
        }
    }

    // =========================================================================
    // 9. Multi-Switch Profiles (for TOs & Multi-Console Setups)
    // =========================================================================
    public sealed class SwitchProfileV160
    {
        public string Id = "";
        public string Name = "";
        public string ConnectionMode = "auto";
        public string FtpHost = "";
        public int FtpPort = 5000;
        public string SdVolumeLabel = "";
        public string SdDrive = "";
        public string LinkedLoadoutPath = "";
        public string LinkedArcPreset = "";
        public string Notes = "";
    }

    public sealed class SwitchProfilesStoreV160
    {
        public string ActiveId = "";
        public List<SwitchProfileV160> Profiles = new List<SwitchProfileV160>();
    }

    public static class MultiSwitchProfilesV160
    {
        public static string ProfilesPathOverrideForTest;

        public static string StorePath()
        {
            if (!string.IsNullOrEmpty(ProfilesPathOverrideForTest)) return ProfilesPathOverrideForTest;
            return Path.Combine(Program.BaseDir, "switch_profiles.json");
        }

        public static SwitchProfilesStoreV160 LoadStore()
        {
            try
            {
                string p = StorePath();
                if (!File.Exists(p)) return new SwitchProfilesStoreV160();
                var js = new JavaScriptSerializer();
                var st = js.Deserialize<SwitchProfilesStoreV160>(File.ReadAllText(p, Encoding.UTF8));
                if (st == null) st = new SwitchProfilesStoreV160();
                if (st.Profiles == null) st.Profiles = new List<SwitchProfileV160>();
                return st;
            }
            catch { return new SwitchProfilesStoreV160(); }
        }

        public static void SaveStore(SwitchProfilesStoreV160 st)
        {
            if (st == null) return;
            var js = new JavaScriptSerializer();
            FsSafeV1514.AtomicWriteText(StorePath(), js.Serialize(st));
        }

        public static SwitchProfileV160 AddOrUpdate(SwitchProfileV160 profile)
        {
            var st = LoadStore();
            if (string.IsNullOrEmpty(profile.Id)) profile.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            int idx = st.Profiles.FindIndex(x => x.Id == profile.Id);
            if (idx >= 0) st.Profiles[idx] = profile;
            else st.Profiles.Add(profile);
            if (string.IsNullOrEmpty(st.ActiveId)) st.ActiveId = profile.Id;
            SaveStore(st);
            return profile;
        }

        public static bool Rename(string id, string newName)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(newName)) return false;
            var st = LoadStore();
            var p = st.Profiles.FirstOrDefault(x => x.Id == id);
            if (p == null) return false;
            p.Name = newName.Trim();
            SaveStore(st);
            return true;
        }

        public static bool Delete(string id)
        {
            var st = LoadStore();
            int removed = st.Profiles.RemoveAll(x => x.Id == id);
            if (removed == 0) return false;
            if (st.ActiveId == id) st.ActiveId = st.Profiles.Count > 0 ? st.Profiles[0].Id : "";
            SaveStore(st);
            return true;
        }

        public static bool SetActive(string id, bool applyToAppSettings)
        {
            var st = LoadStore();
            var p = st.Profiles.FirstOrDefault(x => x.Id == id);
            if (p == null) return false;
            st.ActiveId = p.Id;
            SaveStore(st);
            if (applyToAppSettings)
            {
                var s = AppSettings.Load();
                s.ConnectionMode = string.IsNullOrEmpty(p.ConnectionMode) ? "auto" : p.ConnectionMode;
                s.FtpHost = p.FtpHost ?? "";
                s.FtpPort = p.FtpPort > 0 ? p.FtpPort : 5000;
                s.SdDrive = p.SdDrive ?? "";
                s.Save();
            }
            return true;
        }

        public static string SyncMasterLoadoutToProfile(string masterLoadoutJsonPath, string targetSdRoot)
        {
            if (string.IsNullOrEmpty(masterLoadoutJsonPath) || !File.Exists(masterLoadoutJsonPath))
                return "Master loadout JSON file not found.";
            if (string.IsNullOrEmpty(targetSdRoot) || !Directory.Exists(targetSdRoot))
                return "Target Switch SD card not connected.";

            var items = LoadoutV1514.ParseJson(File.ReadAllText(masterLoadoutJsonPath, Encoding.UTF8));
            if (items.Count == 0) return "Master loadout contains no mod entries.";

            string enDir = Path.Combine(targetSdRoot, "ultimate", "mods");
            string disDir = Path.Combine(targetSdRoot, "ultimate", "disabled_mods");
            Directory.CreateDirectory(enDir);
            Directory.CreateDirectory(disDir);

            int enabledCount = 0, disabledCount = 0, missingCount = 0;
            foreach (var it in items)
            {
                if (string.IsNullOrEmpty(it.Name)) continue;
                string enPath = Path.Combine(enDir, it.Name);
                string disPath = Path.Combine(disDir, it.Name);
                bool hasEn = Directory.Exists(enPath);
                bool hasDis = Directory.Exists(disPath);
                if (!hasEn && !hasDis) { missingCount++; continue; }
                if (it.Enabled)
                {
                    if (!hasEn && hasDis) Directory.Move(disPath, enPath);
                    enabledCount++;
                }
                else
                {
                    if (hasEn && !hasDis) Directory.Move(enPath, disPath);
                    disabledCount++;
                }
            }

            return "Synced master loadout: " + enabledCount + " enabled, " + disabledCount + " disabled, " + missingCount + " not installed on this Switch.";
        }
    }

    // =========================================================================
    // 10. emuMMC exosphere.ini & DNS MITM Safety Auditor
    // =========================================================================
    public sealed class EmummcAuditItemV160
    {
        public string File = "", Scope = "", Level = "", Title = "", Detail = "";
        public string Display() { return "[" + Level.ToUpperInvariant() + "] (" + Scope + ") " + Title + " — " + Detail; }
    }

    public static class EmummcAuditorV160
    {
        static readonly string[] RequiredNintendoHosts = new[]
        {
            "*nintendo.net",
            "*nintendo.com",
            "*nintendowifi.net"
        };

        public static List<EmummcAuditItemV160> Audit(string sdRoot)
        {
            var items = new List<EmummcAuditItemV160>();
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot))
            {
                items.Add(new EmummcAuditItemV160 { File = "SD", Scope = "Both", Level = "error", Title = "SD card missing", Detail = "Connect the Switch SD card to audit emuMMC safety configs." });
                return items;
            }

            string exoPath = Path.Combine(sdRoot, "exosphere.ini");
            if (!File.Exists(exoPath))
            {
                items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "emuMMC", Level = "error", Title = "exosphere.ini missing", Detail = "No exosphere.ini at SD root — emuMMC prodinfo is NOT blanked." });
            }
            else
            {
                var lines = File.ReadAllLines(exoPath, Encoding.UTF8);
                bool hasSection = false;
                string blankEmu = "", blankSys = "", allowCalSys = "";
                var typos = new List<string>();
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i].Trim();
                    if (l.Length == 0 || l.StartsWith(";") || l.StartsWith("#")) continue;
                    if (l.Equals("[exosphere]", StringComparison.OrdinalIgnoreCase)) { hasSection = true; continue; }
                    if (l.StartsWith("[")) continue;
                    int eq = l.IndexOf('=');
                    if (eq <= 0) { typos.Add("line " + (i + 1) + ": '" + l + "'"); continue; }
                    string k = l.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = l.Substring(eq + 1).Trim();
                    if (k == "blank_prodinfo_emummc") blankEmu = v;
                    else if (k == "blank_prodinfo_sysmmc") blankSys = v;
                    else if (k == "allow_writing_to_cal_sysmmc") allowCalSys = v;
                    else if (k.Contains("emumc") || k.Contains("prodinf") || k.Contains("sysmc")) typos.Add("possible typo '" + k + "' on line " + (i + 1));
                }
                if (!hasSection)
                    items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "Both", Level = "error", Title = "Missing [exosphere] header", Detail = "Settings will be ignored without [exosphere]." });
                if (typos.Count > 0)
                    items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "Both", Level = "warn", Title = "Syntax / typo warning", Detail = string.Join("; ", typos.ToArray()) });

                if (blankEmu == "1")
                    items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "emuMMC", Level = "ok", Title = "emuMMC prodinfo blanked", Detail = "blank_prodinfo_emummc=1 is active." });
                else
                    items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "emuMMC", Level = "error", Title = "emuMMC prodinfo NOT blanked", Detail = "Set blank_prodinfo_emummc=1 to protect emuMMC." });

                if (allowCalSys == "1")
                    items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "sysCFW", Level = "warn", Title = "CAL0 write enabled on sysMMC", Detail = "allow_writing_to_cal_sysmmc=1 is risky; recommended value is 0." });
                else
                    items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "sysCFW", Level = "ok", Title = "sysMMC CAL0 write-protected", Detail = "allow_writing_to_cal_sysmmc=0 (safe)." });

                if (blankSys == "1")
                    items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "sysCFW", Level = "warn", Title = "sysCFW prodinfo blanked", Detail = "blank_prodinfo_sysmmc=1 blocks Nintendo Online on sysCFW." });
                else
                    items.Add(new EmummcAuditItemV160 { File = "exosphere.ini", Scope = "sysCFW", Level = "ok", Title = "sysCFW prodinfo normal", Detail = "blank_prodinfo_sysmmc=0 (safe for clean sysCFW online play)." });
            }

            string hostsDir = Path.Combine(sdRoot, "atmosphere", "hosts");
            string emuHosts = Path.Combine(hostsDir, "emummc.txt");
            string defHosts = Path.Combine(hostsDir, "default.txt");
            bool hasEmu = File.Exists(emuHosts);
            bool hasDef = File.Exists(defHosts);

            if (!hasEmu && !hasDef)
            {
                items.Add(new EmummcAuditItemV160 { File = "atmosphere/hosts/", Scope = "emuMMC", Level = "error", Title = "No DNS MITM hosts file", Detail = "Neither atmosphere/hosts/emummc.txt nor default.txt exists — Nintendo telemetry is not blocked." });
            }
            else
            {
                if (hasEmu) AuditHostsFile(emuHosts, "atmosphere/hosts/emummc.txt", "emuMMC", items);
                if (hasDef) AuditHostsFile(defHosts, "atmosphere/hosts/default.txt", hasEmu ? "sysCFW" : "Both", items);
            }
            return items;
        }

        static void AuditHostsFile(string path, string label, string scope, List<EmummcAuditItemV160> items)
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            var badLines = new List<string>();
            string joined = string.Join("\n", lines);
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                if (l.Length == 0 || l.StartsWith("#")) continue;
                var parts = Regex.Split(l, @"\s+");
                if (parts.Length < 2 || (!parts[0].Equals("127.0.0.1") && !parts[0].Equals("0.0.0.0")))
                    badLines.Add("line " + (i + 1));
            }
            var missing = RequiredNintendoHosts.Where(h => joined.IndexOf(h, StringComparison.OrdinalIgnoreCase) < 0).ToList();
            if (badLines.Count > 0)
                items.Add(new EmummcAuditItemV160 { File = label, Scope = scope, Level = "warn", Title = label + " syntax issues", Detail = "Check " + string.Join(", ", badLines.ToArray()) + " (expected '127.0.0.1 <host>')." });
            if (missing.Count > 0)
                items.Add(new EmummcAuditItemV160 { File = label, Scope = scope, Level = "warn", Title = label + " incomplete blocking", Detail = "Missing rules: " + string.Join(", ", missing.ToArray()) });
            else if (badLines.Count == 0)
                items.Add(new EmummcAuditItemV160 { File = label, Scope = scope, Level = "ok", Title = label + " valid", Detail = "Nintendo telemetry/server blocking rules are present and syntactically valid." });
        }

        public static string ApplyRecommendedBlocking(string sdRoot, bool emummcOnlyHosts = true)
        {
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) return "SD card not connected.";

            string exoPath = Path.Combine(sdRoot, "exosphere.ini");
            if (File.Exists(exoPath)) File.Copy(exoPath, exoPath + ".bak", true);
            string exoContent =
                "[exosphere]\n" +
                "debugmode=1\n" +
                "debugmode_user=1\n" +
                "disable_user_exception_handlers=0\n" +
                "enable_user_pmu_access=0\n" +
                "blank_prodinfo_sysmmc=0\n" +
                "blank_prodinfo_emummc=1\n" +
                "allow_writing_to_cal_sysmmc=0\n";
            FsSafeV1514.AtomicWriteText(exoPath, exoContent);

            string hostsDir = Path.Combine(sdRoot, "atmosphere", "hosts");
            Directory.CreateDirectory(hostsDir);
            string hostsFile = Path.Combine(hostsDir, emummcOnlyHosts ? "emummc.txt" : "default.txt");
            if (File.Exists(hostsFile)) File.Copy(hostsFile, hostsFile + ".bak", true);
            string hostsContent =
                "# Switch Mods Auto-Updater recommended Nintendo DNS MITM blocking\n" +
                "127.0.0.1 *nintendo.*\n" +
                "127.0.0.1 *nintendo.net\n" +
                "127.0.0.1 *nintendo.com\n" +
                "127.0.0.1 *nintendowifi.net\n" +
                "127.0.0.1 *nintendo-europe.com\n" +
                "127.0.0.1 *nintendoswitch.*\n" +
                "127.0.0.1 *nintendoswitch.com\n" +
                "127.0.0.1 *nintendoswitch.net\n" +
                "127.0.0.1 *nintendoswitch.cn\n" +
                "127.0.0.1 *nintendoswitch.co.jp\n" +
                "127.0.0.1 *nintendoswitch.eu\n" +
                "127.0.0.1 receive-lp1.dg.srv.nintendo.net\n" +
                "127.0.0.1 receive-lp1.er.srv.nintendo.net\n";
            FsSafeV1514.AtomicWriteText(hostsFile, hostsContent);

            return "Applied recommended emuMMC blocking (exosphere.ini + atmosphere/hosts/" + Path.GetFileName(hostsFile) + "). Previous files backed up to .bak.";
        }
    }
}
