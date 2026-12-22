// v1.5.2: Smart folder organization & pre-install structure validation for drag-and-drop / file imports
// (.zip, .rar, .7z, and local folders). Normalizes ARCropolis single mods, nested ultimate/mods/<Mod>/,
// multi-mod ARCropolis packs, Skyline .nro plugins, Tesla .ovl overlays, and Switch CFW / SD-root archives,
// stripping __MACOSX/junk and validating the exact target structure before any file is copied to the Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{
    public sealed class NormalizedModLayoutV152
    {
        public bool Valid;
        public string Error = "";
        public string NormalizedRoot = "";
        public bool IsMultiArcPack;
        public List<string> MultiArcModNames = new List<string>();
        public List<LinkInstallPlanItem> MultiArcPlan = new List<LinkInstallPlanItem>();
        public string InferredSingleArcName = "";
        public bool UnwrappedFromUltimateMods;
    }

    public static class LocalModNormalizerV152
    {
        static readonly string[] SdRootDirsV152 = { "atmosphere", "bootloader", "switch", "ultimate", "config", "sept" };
        static readonly string[] ArcMarkerDirsV152 = { "fighter", "stage", "ui", "sound", "effect", "camera", "param", "assist", "item", "pokemon", "append", "stream;", "prebuilt:", "prebuilt", "stream" };
        static readonly HashSet<string> HarmlessMetaExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".url", ".lnk", ".pdf", ".html", ".htm"
        };

        public static bool IsJunkNameV152(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            return string.Equals(name, "__MACOSX", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, ".DS_Store", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Thumbs.db", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("._", StringComparison.Ordinal);
        }

        static bool IsHarmlessMetaFile(string filePath)
        {
            string name = Path.GetFileName(filePath) ?? "";
            if (IsJunkNameV152(name)) return true;
            string ext = Path.GetExtension(name) ?? "";
            return HarmlessMetaExts.Contains(ext);
        }

        public static List<string> PresentSdRootDirsV152(string dir)
        {
            var found = new List<string>();
            if (!Directory.Exists(dir)) return found;
            foreach (var d in SdRootDirsV152)
                if (Directory.Exists(Path.Combine(dir, d))) found.Add(d + "/");
            return found;
        }

        public static bool HasArcMarkerV152(string dir)
        {
            if (!Directory.Exists(dir)) return false;
            if (File.Exists(Path.Combine(dir, "config.json")) || File.Exists(Path.Combine(dir, "info.toml"))) return true;
            foreach (var m in ArcMarkerDirsV152)
                if (Directory.Exists(Path.Combine(dir, m))) return true;
            return false;
        }

        static List<string> NonJunkDirs(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.GetDirectories(dir)
                .Where(d => !IsJunkNameV152(Path.GetFileName(d)))
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static List<string> NonJunkFiles(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.GetFiles(dir)
                .Where(f => !IsJunkNameV152(Path.GetFileName(f)))
                .ToList();
        }

        static List<string> ListRelativeFilesV152(string root)
        {
            var list = new List<string>();
            if (!Directory.Exists(root)) return list;
            string fullRoot = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string full = Path.GetFullPath(f);
                if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) continue;
                string rel = full.Substring(fullRoot.Length).Replace('\\', '/');
                var parts = rel.Split('/');
                if (parts.Any(p => IsJunkNameV152(p))) continue;
                list.Add(rel);
            }
            return list;
        }

        // Unwraps outer wrapper folders up to depth 8, even when harmless metadata files
        // (e.g. readme.txt, preview.png) sit alongside a single real subfolder.
        public static string UnwrapSmartV152(string startDir)
        {
            string cur = startDir;
            for (int depth = 0; depth < 8; depth++)
            {
                if (!Directory.Exists(cur)) break;
                if (PresentSdRootDirsV152(cur).Count > 0 || HasArcMarkerV152(cur)) break;
                var dirs = NonJunkDirs(cur);
                var files = NonJunkFiles(cur);
                if (dirs.Count == 1 && (files.Count == 0 || files.All(IsHarmlessMetaFile)))
                {
                    cur = dirs[0];
                    continue;
                }
                break;
            }
            return cur;
        }

        // Detects and normalizes:
        // 1) Pure ultimate/mods/<SingleMod>/ -> unwraps directly to <SingleMod> as a single ARCropolis mod
        // 2) Pure ultimate/mods/<ModA>/, <ModB>/ -> multi-mod ARCropolis pack
        // 3) Multiple sibling ARCropolis mod folders at root (e.g. Pack/ModA/fighter, Pack/ModB/ui) -> multi-mod ARCropolis pack
        public static NormalizedModLayoutV152 AnalyzeArcOrMultiPackV152(string startDir, string rawName)
        {
            var res = new NormalizedModLayoutV152();
            string root = UnwrapSmartV152(startDir);
            res.NormalizedRoot = root;

            // Case A: pure ultimate/mods/... archive (no atmosphere/, bootloader/, switch/, config/, sept/)
            var sdDirs = PresentSdRootDirsV152(root);
            if (sdDirs.Count == 1 && string.Equals(sdDirs[0], "ultimate/", StringComparison.OrdinalIgnoreCase))
            {
                string modsDir = Path.Combine(root, "ultimate", "mods");
                if (Directory.Exists(modsDir))
                {
                    var childMods = NonJunkDirs(modsDir);
                    var validMods = new List<string>();
                    foreach (var cm in childMods)
                    {
                        string unwrappedChild = UnwrapSmartV152(cm);
                        if (HasArcMarkerV152(unwrappedChild)) validMods.Add(cm);
                    }
                    if (validMods.Count == 1)
                    {
                        string single = UnwrapSmartV152(validMods[0]);
                        res.Valid = true;
                        res.NormalizedRoot = single;
                        res.InferredSingleArcName = Path.GetFileName(validMods[0]);
                        res.UnwrappedFromUltimateMods = true;
                        return res;
                    }
                    if (validMods.Count > 1)
                    {
                        return BuildMultiArcPack(root, validMods);
                    }
                }
            }

            // Case B: multiple sibling ARCropolis mod folders directly under root (no SD-root dirs and root itself has no ARC markers)
            if (sdDirs.Count == 0 && !HasArcMarkerV152(root))
            {
                var subdirs = NonJunkDirs(root);
                if (subdirs.Count >= 2)
                {
                    var arcSubs = new List<string>();
                    foreach (var sd in subdirs)
                    {
                        string u = UnwrapSmartV152(sd);
                        if (HasArcMarkerV152(u)) arcSubs.Add(sd);
                    }
                    if (arcSubs.Count >= 2)
                    {
                        return BuildMultiArcPack(root, arcSubs);
                    }
                }
            }

            res.Valid = true;
            return res;
        }

        static NormalizedModLayoutV152 BuildMultiArcPack(string baseRoot, List<string> modDirs)
        {
            var res = new NormalizedModLayoutV152
            {
                Valid = true,
                NormalizedRoot = baseRoot,
                IsMultiArcPack = true
            };
            string fullBase = Path.GetFullPath(baseRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var md in modDirs)
            {
                string modRoot = UnwrapSmartV152(md);
                string folderName = ModLinkEngine.SanitizeFat32FolderName(Path.GetFileName(md), null);
                if (string.IsNullOrWhiteSpace(folderName)) folderName = "mod";
                string uniqueName = folderName;
                int suffix = 2;
                while (!usedNames.Add(uniqueName)) { uniqueName = folderName + "_" + (suffix++); }
                res.MultiArcModNames.Add(uniqueName);

                var rels = ListRelativeFilesV152(modRoot);
                string fullMod = Path.GetFullPath(modRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                foreach (var rel in rels)
                {
                    string abs = Path.Combine(modRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    string fullAbs = Path.GetFullPath(abs);
                    if (!fullAbs.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase)) continue;
                    string localFromBase = fullAbs.Substring(fullBase.Length).Replace('\\', '/');
                    res.MultiArcPlan.Add(new LinkInstallPlanItem
                    {
                        LocalRel = localFromBase,
                        RemoteRel = "ultimate/mods/" + uniqueName + "/" + rel
                    });
                }
            }

            if (res.MultiArcPlan.Count == 0)
            {
                res.Valid = false;
                res.Error = "Multi-mod ARCropolis pack contained no installable files.";
            }
            return res;
        }

        // Pre-install structure validation: verifies that the normalized staging layout is safe and
        // matches the exact expected Switch / CFW / ARCropolis structure BEFORE any file is copied.
        public static bool ValidatePreInstallV152(LocalModInstallPreviewV1428 prev, out string error)
        {
            error = "";
            if (prev == null) { error = "No mod preview was generated."; return false; }
            if (!string.IsNullOrEmpty(prev.Error)) { error = prev.Error; return false; }
            if (prev.FileCount <= 0) { error = "No installable files were found in \"" + prev.DisplayName + "\". Nothing will be copied."; return false; }

            if (prev.Kind == DetectedLocalModKindV1428.Unknown)
            {
                error = "Unrecognized mod folder structure in \"" + prev.DisplayName + "\". Expected an ARCropolis Smash mod (fighter/, ui/, stage/, sound/, etc.), a Skyline .nro plugin, a Tesla .ovl overlay, or a Switch CFW/SD-root folder (atmosphere/, bootloader/, switch/, config/). Nothing will be copied.";
                return false;
            }

            if (prev.Kind == DetectedLocalModKindV1428.ArcropolisMod)
            {
                if (string.IsNullOrWhiteSpace(prev.DestFolderName) || prev.DestFolderName.Contains("..") || prev.DestFolderName.Contains("/") || prev.DestFolderName.Contains("\\"))
                {
                    error = "Invalid ARCropolis destination mod folder name: \"" + prev.DestFolderName + "\".";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(prev.ModRoot) || !Directory.Exists(prev.ModRoot) || !HasArcMarkerV152(prev.ModRoot))
                {
                    error = "ARCropolis mod structure check failed for \"" + prev.DisplayName + "\": normalized mod root does not contain a recognized Smash mod folder (fighter/, ui/, stage/, sound/, effect/, param/, info.toml, or config.json).";
                    return false;
                }
                return true;
            }

            if (prev.Plan == null || prev.Plan.Count == 0)
            {
                error = "Install plan is empty for \"" + prev.DisplayName + "\". Nothing will be copied.";
                return false;
            }

            foreach (var item in prev.Plan)
            {
                string rem = (item.RemoteRel ?? "").Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(rem) || rem.StartsWith("/") || rem.Contains(".."))
                {
                    error = "Blocked unsafe target path \"" + rem + "\".";
                    return false;
                }
                var segs = rem.Split('/');
                if (segs.Any(s => string.IsNullOrEmpty(s) || IsJunkNameV152(s)))
                {
                    error = "Blocked invalid or junk path \"" + rem + "\".";
                    return false;
                }

                string low = rem.ToLowerInvariant();
                if (prev.Kind == DetectedLocalModKindV1428.SkylinePlugin)
                {
                    if (!low.StartsWith(ModLinkEngine.SkylinePluginsRelPath.ToLowerInvariant() + "/") || !low.EndsWith(".nro"))
                    {
                        error = "Skyline plugin structure check failed: expected target under sd:/" + ModLinkEngine.SkylinePluginsRelPath + "/ ending in .nro (got " + rem + ").";
                        return false;
                    }
                }
                else if (prev.Kind == DetectedLocalModKindV1428.TeslaOverlay)
                {
                    if (!low.StartsWith(SwitchLinkEngine.OverlaysRelPath.ToLowerInvariant() + "/") || !low.EndsWith(".ovl"))
                    {
                        error = "Tesla overlay structure check failed: expected target under sd:/" + SwitchLinkEngine.OverlaysRelPath + "/ ending in .ovl (got " + rem + ").";
                        return false;
                    }
                }
                else if (prev.Kind == DetectedLocalModKindV1428.SdRootPackage)
                {
                    bool validSdPrefix = low.StartsWith("atmosphere/") || low.StartsWith("bootloader/") || low.StartsWith("switch/")
                        || low.StartsWith("ultimate/") || low.StartsWith("config/") || low.StartsWith("sept/") || low == "hbmenu.nro";
                    if (!validSdPrefix)
                    {
                        error = "SD-root structure check failed: unexpected root file \"" + rem + "\" outside atmosphere/, bootloader/, switch/, ultimate/, or config/.";
                        return false;
                    }
                }
            }
            return true;
        }
    }
}
