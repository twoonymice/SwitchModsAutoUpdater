// v1.4.28: Google Drive-style full-window blue-glowing Drag-and-Drop Mod Installer +
// light-blue "Install from File/Folder…" toolbar button + auto-detection, conflict checks,
// dark confirmation preview dialog, preset enablement, and in-place list refresh.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SwitchAutoUpdater
{
    public enum DetectedLocalModKindV1428
    {
        Unknown = 0,
        ArcropolisMod = 1,
        SkylinePlugin = 2,
        TeslaOverlay = 3,
        HomebrewApp = 4,
        SdRootPackage = 5
    }

    public class LocalModInstallPreviewV1428
    {
        public string SourcePath = "";
        public string StagedDir = "";
        public string ModRoot = "";
        public DetectedLocalModKindV1428 Kind = DetectedLocalModKindV1428.Unknown;
        public string KindLabel = "Unknown";
        public string DisplayName = "";
        public string DestFolderName = "";
        public string DestinationPreview = "";
        public int FileCount = 0;
        public List<LinkInstallPlanItem> Plan = new List<LinkInstallPlanItem>();
        public HashSet<string> LocalFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<string>> ConflictsByMod = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public List<string> Warnings = new List<string>();
        public ModAnalysis ArcAnalysis = null;
        public SwitchPackageAnalysis SwitchAnalysis = null;
        public bool CanEnableInArcPreset = false;
        public bool DefaultEnableInArcPreset = false;
        public bool IsMultiArcPackV152 = false;
        public List<string> MultiArcModNamesV152 = new List<string>();
        public string Error = "";

        public bool HasConflicts { get { return ConflictsByMod != null && ConflictsByMod.Count > 0; } }
        public bool HasWarnings { get { return HasConflicts || (Warnings != null && Warnings.Count > 0); } }
    }

    public class LocalModConfirmResultV1428
    {
        public bool Confirmed = false;
        public bool EnableInArcPreset = false;
    }

    public static class LocalModDetectorV1428
    {
        static readonly string[] SdRootDirs = { "atmosphere", "switch", "ultimate", "bootloader", "config", "sept" };
        static readonly string[] ArcMarkerDirs = { "fighter", "stage", "ui", "sound", "effect", "camera", "param", "assist", "item", "pokemon", "append", "stream;", "prebuilt:" };

        static bool IsJunkName(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            return string.Equals(name, "__MACOSX", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, ".DS_Store", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Thumbs.db", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("._", StringComparison.Ordinal);
        }

        public static bool IsSkylinePluginFileName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            string low = System.IO.Path.GetFileName(fileName).ToLowerInvariant();
            if (!low.EndsWith(".nro", StringComparison.Ordinal)) return false;
            if (low.StartsWith("lib", StringComparison.Ordinal)) return true;
            if (low.Contains("skyline") || low.Contains("arcropolis") || low.Contains("smashline") || low.Contains("moony") || low.Contains("hdr")) return true;
            return false;
        }

        static List<string> PresentSdRootDirs(string dir)
        {
            var found = new List<string>();
            if (!Directory.Exists(dir)) return found;
            foreach (var d in SdRootDirs)
                if (Directory.Exists(System.IO.Path.Combine(dir, d))) found.Add(d + "/");
            return found;
        }

        static bool HasArcMarker(string dir)
        {
            if (!Directory.Exists(dir)) return false;
            if (File.Exists(System.IO.Path.Combine(dir, "config.json")) || File.Exists(System.IO.Path.Combine(dir, "info.toml"))) return true;
            foreach (var m in ArcMarkerDirs)
                if (Directory.Exists(System.IO.Path.Combine(dir, m))) return true;
            return false;
        }

        static string UnwrapRoot(string startDir)
        {
            string cur = startDir;
            for (int depth = 0; depth < 6; depth++)
            {
                if (!Directory.Exists(cur)) break;
                if (PresentSdRootDirs(cur).Count > 0 || HasArcMarker(cur)) break;
                var dirs = Directory.GetDirectories(cur).Where(d => !IsJunkName(System.IO.Path.GetFileName(d))).ToList();
                var files = Directory.GetFiles(cur).Where(f => !IsJunkName(System.IO.Path.GetFileName(f))).ToList();
                if (dirs.Count == 1 && files.Count == 0) { cur = dirs[0]; continue; }
                if (dirs.Count == 1 && (PresentSdRootDirs(dirs[0]).Count > 0 || HasArcMarker(dirs[0]))) { cur = dirs[0]; continue; }
                break;
            }
            return cur;
        }

        static List<string> ListRelativeFiles(string root)
        {
            var list = new List<string>();
            if (!Directory.Exists(root)) return list;
            string fullRoot = System.IO.Path.GetFullPath(root).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string full = System.IO.Path.GetFullPath(f);
                if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) continue;
                string rel = full.Substring(fullRoot.Length).Replace('\\', '/');
                var parts = rel.Split('/');
                if (parts.Any(p => IsJunkName(p))) continue;
                list.Add(rel);
            }
            return list;
        }

        public static LocalModInstallPreviewV1428 Inspect(string path, ISwitchFs fs, CancellationToken cancel)
        {
            var prev = new LocalModInstallPreviewV1428 { SourcePath = path ?? "" };
            if (string.IsNullOrWhiteSpace(path))
            {
                prev.Error = "No file or folder was provided.";
                return prev;
            }

            bool isFile = File.Exists(path);
            bool isDir = Directory.Exists(path);
            if (!isFile && !isDir)
            {
                prev.Error = "File or folder does not exist: " + path;
                return prev;
            }

            string rawName = isDir
                ? new DirectoryInfo(path).Name
                : System.IO.Path.GetFileNameWithoutExtension(path);
            string inspectDir = "";

            if (isFile)
            {
                string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
                string fileName = System.IO.Path.GetFileName(path);

                if (ext == ".ovl")
                {
                    prev.Kind = DetectedLocalModKindV1428.TeslaOverlay;
                    prev.KindLabel = "Tesla Overlay (.ovl)";
                    prev.DisplayName = rawName;
                    prev.DestFolderName = fileName;
                    prev.ModRoot = System.IO.Path.GetDirectoryName(path) ?? "";
                    prev.DestinationPreview = "sd:/" + SwitchLinkEngine.OverlaysRelPath + "/" + fileName;
                    prev.FileCount = 1;
                    prev.Plan.Add(new LinkInstallPlanItem { LocalRel = fileName, RemoteRel = SwitchLinkEngine.OverlaysRelPath + "/" + fileName });
                    prev.SwitchAnalysis = new SwitchPackageAnalysis { Kind = SwitchPackageKind.Overlay, Root = prev.ModRoot, SuggestedName = rawName, OvlFiles = new List<string> { fileName }, Files = new List<string> { fileName } };
                    CheckOverwriteWarnings(prev, fs);
                    return prev;
                }

                if (ext == ".nro")
                {
                    prev.ModRoot = System.IO.Path.GetDirectoryName(path) ?? "";
                    prev.FileCount = 1;
                    if (IsSkylinePluginFileName(fileName))
                    {
                        prev.Kind = DetectedLocalModKindV1428.SkylinePlugin;
                        prev.KindLabel = "Skyline Plugin (.nro)";
                        prev.DisplayName = rawName;
                        prev.DestFolderName = fileName;
                        string remote = ModLinkEngine.SkylinePluginsRelPath + "/" + fileName;
                        prev.DestinationPreview = "sd:/" + remote;
                        prev.Plan.Add(new LinkInstallPlanItem { LocalRel = fileName, RemoteRel = remote });
                        prev.ArcAnalysis = new ModAnalysis { ModRoot = prev.ModRoot, IsPureSkylinePlugin = true, ModType = ModContentType.SkylinePlugin, ModTypeLabel = "Skyline Plugin", NroFiles = new List<string> { fileName } };
                    }
                    else
                    {
                        string appFolder = SwitchLinkEngine.SanitizeFat32Name(rawName, "homebrew_app");
                        prev.Kind = DetectedLocalModKindV1428.HomebrewApp;
                        prev.KindLabel = "Switch Homebrew App (.nro)";
                        prev.DisplayName = rawName;
                        prev.DestFolderName = appFolder;
                        string remote = "switch/" + appFolder + "/" + fileName;
                        prev.DestinationPreview = "sd:/" + remote;
                        prev.Plan.Add(new LinkInstallPlanItem { LocalRel = fileName, RemoteRel = remote });
                        prev.SwitchAnalysis = new SwitchPackageAnalysis { Kind = SwitchPackageKind.HomebrewApp, Root = prev.ModRoot, SuggestedName = appFolder, NroFiles = new List<string> { fileName }, Files = new List<string> { fileName } };
                    }
                    CheckOverwriteWarnings(prev, fs);
                    return prev;
                }

                if (ext == ".zip" || ext == ".7z" || ext == ".rar" || ext == ".tar" || ext == ".gz" || ext == ".tgz" || ext == ".xz" || ext == ".bz2" || ArchiveExtractV1761.IsSupportedArchive(path))
                {
                    string stage = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "switch_updater_drop_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Directory.CreateDirectory(stage);
                    prev.StagedDir = stage;
                    string err;
                    if (!ModLinkEngine.ExtractArchive(path, stage, out err))
                    {
                        prev.Error = string.IsNullOrEmpty(err) ? ("Could not extract archive " + fileName) : err;
                        return prev;
                    }
                    inspectDir = stage;
                }
                else
                {
                    prev.Error = "Unsupported file type (" + ext + "). Drop an ARCropolis mod folder/.zip/.7z/.rar, Skyline .nro, Tesla .ovl, Homebrew .nro, or SD-root archive.";
                    return prev;
                }
            }
            else
            {
                inspectDir = path;
            }

            // v1.5.2: smart unwrapping & multi-mod / nested ultimate/mods/<Mod> normalization
            var normV152 = LocalModNormalizerV152.AnalyzeArcOrMultiPackV152(inspectDir, rawName);
            if (!normV152.Valid)
            {
                prev.Error = normV152.Error;
                return prev;
            }

            if (normV152.IsMultiArcPack)
            {
                prev.Kind = DetectedLocalModKindV1428.SdRootPackage;
                prev.KindLabel = "ARCropolis Multi-Mod Pack (" + normV152.MultiArcModNames.Count + " mods)";
                prev.DisplayName = rawName;
                prev.DestFolderName = ModLinkEngine.SanitizeFat32FolderName(rawName, null);
                prev.ModRoot = normV152.NormalizedRoot;
                prev.IsMultiArcPackV152 = true;
                prev.MultiArcModNamesV152 = new List<string>(normV152.MultiArcModNames);
                prev.Plan = normV152.MultiArcPlan;
                prev.FileCount = prev.Plan.Count;
                prev.DestinationPreview = "sd:/ultimate/mods/ (" + string.Join(", ", normV152.MultiArcModNames.ToArray()) + ")";
                prev.SwitchAnalysis = new SwitchPackageAnalysis { Kind = SwitchPackageKind.SdRootPack, Root = prev.ModRoot, SuggestedName = rawName, Files = prev.Plan.Select(p => p.RemoteRel).ToList() };
                CheckOverwriteWarnings(prev, fs);
                string multiValErr;
                if (!LocalModNormalizerV152.ValidatePreInstallV152(prev, out multiValErr)) prev.Error = multiValErr;
                return prev;
            }

            string root = normV152.NormalizedRoot;
            prev.ModRoot = root;
            var allRels = ListRelativeFiles(root);
            prev.FileCount = allRels.Count;
            if (allRels.Count == 0)
            {
                prev.Error = "No installable files were found inside \"" + rawName + "\".";
                return prev;
            }

            // 1. SD-root package (atmosphere/, switch/, ultimate/, bootloader/, config/, sept/)
            var sdDirs = PresentSdRootDirs(root);
            if (sdDirs.Count > 0)
            {
                prev.Kind = DetectedLocalModKindV1428.SdRootPackage;
                prev.KindLabel = "SD-Root Package";
                prev.DisplayName = rawName;
                prev.DestFolderName = SwitchLinkEngine.SanitizeFat32Name(rawName, "sd_package");
                prev.DestinationPreview = "sd:/ (" + string.Join(", ", sdDirs.ToArray()) + ")";
                foreach (var rel in allRels)
                {
                    string low = rel.ToLowerInvariant();
                    if (low.StartsWith("atmosphere/") || low.StartsWith("switch/") || low.StartsWith("ultimate/") || low.StartsWith("bootloader/") || low.StartsWith("config/") || low.StartsWith("sept/") || low == "hbmenu.nro")
                        prev.Plan.Add(new LinkInstallPlanItem { LocalRel = rel, RemoteRel = rel });
                }
                if (prev.Plan.Count == 0)
                {
                    prev.Error = "No recognized Switch CFW or SD-root files were found under atmosphere/, bootloader/, switch/, ultimate/, or config/ inside \"" + rawName + "\".";
                    return prev;
                }
                prev.FileCount = prev.Plan.Count;
                prev.SwitchAnalysis = new SwitchPackageAnalysis { Kind = SwitchPackageKind.SdRootPack, Root = root, SuggestedName = rawName, Files = allRels };
                CheckOverwriteWarnings(prev, fs);
                string sdValErr;
                if (!LocalModNormalizerV152.ValidatePreInstallV152(prev, out sdValErr)) prev.Error = sdValErr;
                return prev;
            }

            // 2. ARCropolis Smash mod (fighter/, stage/, ui/, sound/, effect/, camera/, config.json, info.toml, etc.)
            if (LocalModNormalizerV152.HasArcMarkerV152(root))
            {
                var analysis = ModLinkEngine.AnalyzeMod(root);
                prev.ArcAnalysis = analysis;
                prev.Kind = DetectedLocalModKindV1428.ArcropolisMod;
                prev.KindLabel = "ARCropolis Smash Mod";
                string inferredName = !string.IsNullOrEmpty(normV152.InferredSingleArcName) ? normV152.InferredSingleArcName : rawName;
                if (analysis != null && analysis.InfoToml != null && !string.IsNullOrEmpty(analysis.InfoToml.DisplayName))
                    inferredName = analysis.InfoToml.DisplayName;
                else if (string.IsNullOrEmpty(normV152.InferredSingleArcName) && root != inspectDir && !string.IsNullOrEmpty(new DirectoryInfo(root).Name))
                    inferredName = new DirectoryInfo(root).Name;
                prev.DisplayName = inferredName;
                prev.DestFolderName = ModLinkEngine.SanitizeFat32FolderName(inferredName, null);
                prev.DestinationPreview = "sd:/ultimate/mods/" + prev.DestFolderName + "/";
                prev.LocalFiles = ModConflictDetector.ScanLocalDirectory(root, cancel);
                prev.CanEnableInArcPreset = true;
                var arcState = ArcPresetToggleV1422.ActiveState();
                prev.DefaultEnableInArcPreset = arcState != null && (arcState.HasPreset || arcState.LegacyDiscovery);

                if (fs != null)
                {
                    try
                    {
                        if (fs.Exists("ultimate/mods/" + prev.DestFolderName))
                            prev.Warnings.Add("A mod folder named \"" + prev.DestFolderName + "\" already exists in sd:/ultimate/mods/ and will be overwritten.");
                    }
                    catch { }
                    try
                    {
                        var cr = ModConflictDetector.CheckIncomingAgainstEnabled(prev.DestFolderName, prev.LocalFiles, fs, false, null, cancel);
                        if (cr != null && cr.HasConflicts)
                        {
                            foreach (var kv in cr.ConflictsByMod)
                                prev.ConflictsByMod[kv.Key] = new List<string>(kv.Value);
                        }
                    }
                    catch { }
                }
                string arcValErr;
                if (!LocalModNormalizerV152.ValidatePreInstallV152(prev, out arcValErr)) prev.Error = arcValErr;
                return prev;
            }

            // 3. Tesla overlay (.ovl)
            var ovls = allRels.Where(r => r.EndsWith(".ovl", StringComparison.OrdinalIgnoreCase)).ToList();
            if (ovls.Count > 0)
            {
                prev.Kind = DetectedLocalModKindV1428.TeslaOverlay;
                prev.KindLabel = "Tesla Overlay (.ovl)";
                prev.DisplayName = rawName;
                prev.DestFolderName = System.IO.Path.GetFileName(ovls[0]);
                foreach (var ovl in ovls)
                    prev.Plan.Add(new LinkInstallPlanItem { LocalRel = ovl, RemoteRel = SwitchLinkEngine.OverlaysRelPath + "/" + System.IO.Path.GetFileName(ovl) });
                prev.FileCount = prev.Plan.Count;
                prev.DestinationPreview = prev.Plan.Count == 1
                    ? ("sd:/" + prev.Plan[0].RemoteRel)
                    : ("sd:/" + SwitchLinkEngine.OverlaysRelPath + "/ (" + prev.Plan.Count + " overlays)");
                prev.SwitchAnalysis = new SwitchPackageAnalysis { Kind = SwitchPackageKind.Overlay, Root = root, SuggestedName = rawName, OvlFiles = ovls, Files = allRels };
                CheckOverwriteWarnings(prev, fs);
                return prev;
            }

            // 4. .nro files (Skyline plugin vs Switch Homebrew app)
            var nros = allRels.Where(r => r.EndsWith(".nro", StringComparison.OrdinalIgnoreCase)).ToList();
            if (nros.Count > 0)
            {
                bool isSkyline = nros.Any(n => n.ToLowerInvariant().Contains("skyline/plugins/") || IsSkylinePluginFileName(n));
                if (isSkyline)
                {
                    prev.Kind = DetectedLocalModKindV1428.SkylinePlugin;
                    prev.KindLabel = "Skyline Plugin (.nro)";
                    prev.DisplayName = rawName;
                    prev.DestFolderName = System.IO.Path.GetFileName(nros[0]);
                    foreach (var nro in nros)
                        prev.Plan.Add(new LinkInstallPlanItem { LocalRel = nro, RemoteRel = ModLinkEngine.SkylinePluginsRelPath + "/" + System.IO.Path.GetFileName(nro) });
                    prev.FileCount = prev.Plan.Count;
                    prev.DestinationPreview = prev.Plan.Count == 1
                        ? ("sd:/" + prev.Plan[0].RemoteRel)
                        : ("sd:/" + ModLinkEngine.SkylinePluginsRelPath + "/ (" + prev.Plan.Count + " plugins)");
                    prev.ArcAnalysis = new ModAnalysis { ModRoot = root, IsPureSkylinePlugin = true, ModType = ModContentType.SkylinePlugin, ModTypeLabel = "Skyline Plugin", NroFiles = nros };
                }
                else
                {
                    string appFolder = SwitchLinkEngine.SanitizeFat32Name(rawName, "homebrew_app");
                    prev.Kind = DetectedLocalModKindV1428.HomebrewApp;
                    prev.KindLabel = "Switch Homebrew App (.nro)";
                    prev.DisplayName = rawName;
                    prev.DestFolderName = appFolder;
                    foreach (var rel in allRels)
                        prev.Plan.Add(new LinkInstallPlanItem { LocalRel = rel, RemoteRel = "switch/" + appFolder + "/" + rel });
                    prev.FileCount = prev.Plan.Count;
                    prev.DestinationPreview = "sd:/switch/" + appFolder + "/";
                    prev.SwitchAnalysis = new SwitchPackageAnalysis { Kind = SwitchPackageKind.HomebrewApp, Root = root, SuggestedName = appFolder, NroFiles = nros, Files = allRels };
                }
                CheckOverwriteWarnings(prev, fs);
                return prev;
            }

            prev.Error = "Could not detect a supported Switch or Smash mod type inside \"" + rawName + "\".";
            return prev;
        }

        static void CheckOverwriteWarnings(LocalModInstallPreviewV1428 prev, ISwitchFs fs)
        {
            if (fs == null || prev == null || prev.Plan == null) return;
            int existingCount = 0;
            string firstExisting = "";
            foreach (var item in prev.Plan)
            {
                try
                {
                    if (fs.Exists(item.RemoteRel))
                    {
                        existingCount++;
                        if (firstExisting.Length == 0) firstExisting = "sd:/" + item.RemoteRel;
                    }
                }
                catch { }
            }
            if (existingCount == 1)
                prev.Warnings.Add("Target file already exists and will be overwritten: " + firstExisting);
            else if (existingCount > 1)
                prev.Warnings.Add(existingCount + " target files already exist on the SD card (starting with " + firstExisting + ") and will be overwritten.");
        }

        public static void CleanupStage(LocalModInstallPreviewV1428 prev)
        {
            if (prev == null || string.IsNullOrEmpty(prev.StagedDir)) return;
            try { if (Directory.Exists(prev.StagedDir)) Directory.Delete(prev.StagedDir, true); } catch { }
        }

        public static ModInstallResult ExecuteInstall(LocalModInstallPreviewV1428 preview, bool enableInArcPreset, ISwitchFs fs, IPushTarget target, Action<string> progress)
        {
            if (preview == null || target == null)
                return new ModInstallResult { Ok = false, Message = "No Switch or SD card target is connected." };
            string valErr;
            if (!LocalModNormalizerV152.ValidatePreInstallV152(preview, out valErr))
                return new ModInstallResult { Ok = false, Message = valErr };

            ModInstallResult res;
            if (preview.Kind == DetectedLocalModKindV1428.ArcropolisMod)
            {
                res = ModLinkEngine.InstallStagedMod(preview.ModRoot, preview.DestFolderName, false, target, progress);
                if (res.Ok)
                {
                    try { ModConflictDetector.Cache.UpsertMod(preview.DestFolderName, preview.LocalFiles); } catch { }
                    if (enableInArcPreset && fs != null)
                    {
                        try
                        {
                            var synth = new ComponentRow
                            {
                                Component = preview.DisplayName,
                                ModFolder = preview.DestFolderName,
                                Category = "Cosmetic Mod",
                                IsCosmeticMod = true,
                                IsDisabled = true,
                                OnSwitch = "yes",
                                SwitchPath = "ultimate/mods/" + preview.DestFolderName
                            };
                            if (ArcPresetToggleV1422.ActiveState() != null)
                            {
                                var batch = ArcPresetToggleV1422.RunBatchV1426(new[] { synth }, false, fs, target);
                                if (batch != null && batch.Ok && progress != null)
                                    progress("Enabled \"" + preview.DestFolderName + "\" in the active ARCropolis profile.");
                            }
                        }
                        catch { }
                    }
                }
                return res;
            }

            return SwitchLinkEngine.InstallPlan(preview.ModRoot, preview.Plan, target, preview.DisplayName, progress);
        }
    }

    public class LocalModInstallConfirmDialogV1428 : Window
    {
        public static Func<LocalModInstallPreviewV1428, LocalModConfirmResultV1428> DecisionHookForTest = null;

        CheckBox enableArcCheck;
        bool confirmed;

        public LocalModInstallConfirmDialogV1428(Window owner, LocalModInstallPreviewV1428 preview)
        {
            Title = "Confirm Mod Install";
            Width = 580;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 640;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null) Owner = owner;
            Background = new SolidColorBrush(Color.FromRgb(0x16, 0x1A, 0x24));
            Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
            SelfTestWindowGuardV1423.Apply(this);

            var fg = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
            var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xC2));
            var cardBg = new SolidColorBrush(Color.FromRgb(0x1E, 0x24, 0x33));
            var borderClr = new SolidColorBrush(Color.FromRgb(0x32, 0x3D, 0x54));

            var root = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };

            // Header
            root.Children.Add(new TextBlock
            {
                Text = "Install Local Mod — Confirmation Preview",
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = fg,
                Margin = new Thickness(0, 0, 0, 10)
            });

            // Metadata card
            var metaCard = new Border
            {
                Background = cardBg,
                BorderBrush = borderClr,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var metaGrid = new Grid();
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Action<string, string, Brush> addRow = (lbl, val, valBrush) =>
            {
                int r = metaGrid.RowDefinitions.Count;
                metaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var t1 = new TextBlock { Text = lbl, FontSize = 12, Foreground = muted, Margin = new Thickness(0, 2, 8, 2) };
                var t2 = new TextBlock { Text = val ?? "", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = valBrush ?? fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
                Grid.SetRow(t1, r); Grid.SetColumn(t1, 0);
                Grid.SetRow(t2, r); Grid.SetColumn(t2, 1);
                metaGrid.Children.Add(t1); metaGrid.Children.Add(t2);
            };

            addRow("Mod Name:", preview != null ? preview.DisplayName : "", fg);
            addRow("Detected Type:", preview != null ? preview.KindLabel : "", new SolidColorBrush(Color.FromRgb(0x6D, 0xC4, 0xFF)));
            addRow("Destination:", preview != null ? preview.DestinationPreview : "", new SolidColorBrush(Color.FromRgb(0xA7, 0xF3, 0xD0)));
            addRow("Files:", preview != null ? (preview.FileCount + (preview.FileCount == 1 ? " file" : " files")) : "0", muted);
            metaCard.Child = metaGrid;
            root.Children.Add(metaCard);

            // Conflicts / Warnings section
            bool hasWarn = preview != null && preview.HasWarnings;
            var warnCard = new Border
            {
                Tag = "LocalInstallWarningsCardV1428",
                Background = hasWarn ? new SolidColorBrush(Color.FromArgb(0x45, 0xB9, 0x1C, 0x1C)) : new SolidColorBrush(Color.FromArgb(0x35, 0x15, 0x80, 0x3D)),
                BorderBrush = hasWarn ? new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)) : new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var warnStack = new StackPanel();
            if (!hasWarn)
            {
                warnStack.Children.Add(new TextBlock
                {
                    Text = "No conflicts or overwrites detected.",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC))
                });
            }
            else
            {
                warnStack.Children.Add(new TextBlock
                {
                    Text = preview.HasConflicts ? "Conflicts / Warnings Detected" : "Warnings",
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)),
                    Margin = new Thickness(0, 0, 0, 4)
                });
                var scroll = new ScrollViewer { MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                var list = new StackPanel();
                if (preview.ConflictsByMod != null)
                {
                    foreach (var kv in preview.ConflictsByMod)
                    {
                        string sample = kv.Value != null && kv.Value.Count > 0 ? (" — " + string.Join(", ", kv.Value.Take(3).ToArray()) + (kv.Value.Count > 3 ? " (+" + (kv.Value.Count - 3) + " more)" : "")) : "";
                        list.Children.Add(new TextBlock
                        {
                            Text = "• Conflicts with \"" + kv.Key + "\" (" + (kv.Value != null ? kv.Value.Count : 0) + " file(s))" + sample,
                            FontSize = 11.5,
                            Foreground = fg,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 1, 0, 2)
                        });
                    }
                }
                if (preview.Warnings != null)
                {
                    foreach (var w in preview.Warnings)
                    {
                        list.Children.Add(new TextBlock
                        {
                            Text = "• " + w,
                            FontSize = 11.5,
                            Foreground = new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A)),
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 1, 0, 2)
                        });
                    }
                }
                scroll.Content = list;
                warnStack.Children.Add(scroll);
            }
            warnCard.Child = warnStack;
            root.Children.Add(warnCard);

            // Optional ARCropolis profile enable checkbox
            if (preview != null && preview.CanEnableInArcPreset)
            {
                enableArcCheck = new CheckBox
                {
                    Tag = "EnableInArcPresetCheckV1428",
                    Content = "Enable mod in the active ARCropolis profile right away",
                    IsChecked = preview.DefaultEnableInArcPreset,
                    Foreground = fg,
                    FontSize = 12,
                    Margin = new Thickness(2, 0, 0, 12)
                };
                root.Children.Add(enableArcCheck);
            }

            // Action buttons
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancelBtn = new Button
            {
                Tag = "LocalInstallCancelV1428",
                Content = "Cancel",
                Padding = new Thickness(16, 6, 16, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x28, 0x30, 0x42)),
                Foreground = fg,
                BorderBrush = borderClr,
                BorderThickness = new Thickness(1),
                IsCancel = true,
                Cursor = Cursors.Hand
            };
            cancelBtn.Click += (s, e) => { confirmed = false; DialogResult = false; Close(); };

            var installBtn = new Button
            {
                Tag = "LocalInstallConfirmV1428",
                Content = "Install",
                Padding = new Thickness(20, 6, 20, 6),
                Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x74, 0xB8)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x5C, 0xB8, 0xFF)),
                BorderThickness = new Thickness(1),
                FontWeight = FontWeights.SemiBold,
                IsDefault = true,
                Cursor = Cursors.Hand
            };
            installBtn.Click += (s, e) => { confirmed = true; DialogResult = true; Close(); };

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(installBtn);
            root.Children.Add(btnRow);

            Content = root;
        }

        public bool ConfirmedResult { get { return confirmed; } }
        public bool EnableInArcPresetResult { get { return enableArcCheck != null && enableArcCheck.IsChecked == true; } }

        public static LocalModConfirmResultV1428 Prompt(Window owner, LocalModInstallPreviewV1428 preview)
        {
            if (DecisionHookForTest != null)
            {
                var r = DecisionHookForTest(preview);
                return r ?? new LocalModConfirmResultV1428 { Confirmed = false };
            }
            var dlg = new LocalModInstallConfirmDialogV1428(owner, preview);
            bool ok = dlg.ShowDialog() == true && dlg.ConfirmedResult;
            return new LocalModConfirmResultV1428
            {
                Confirmed = ok,
                EnableInArcPreset = ok && dlg.EnableInArcPresetResult
            };
        }
    }

    public class PickLocalModSourceDialogV1428 : Window
    {
        public string ChosenPath = "";

        public PickLocalModSourceDialogV1428(Window owner)
        {
            Title = "Install from File or Folder";
            Width = 440;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null) Owner = owner;
            Background = new SolidColorBrush(Color.FromRgb(0x16, 0x1A, 0x24));
            Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
            SelfTestWindowGuardV1423.Apply(this);

            var fg = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
            var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xC2));
            var sp = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
            sp.Children.Add(new TextBlock { Text = "Choose a mod file or folder to install", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = fg, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(new TextBlock
            {
                Text = "Supports ARCropolis Smash mod folders/archives (.zip, .7z, .rar), Skyline .nro plugins, Tesla .ovl overlays, Switch homebrew .nro apps, and SD-root .zip packages.",
                FontSize = 12,
                Foreground = muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14)
            });

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var fileBtn = new Button
            {
                Content = "Choose File…",
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x74, 0xB8)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x5C, 0xB8, 0xFF)),
                BorderThickness = new Thickness(1),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            fileBtn.Click += (s, e) =>
            {
                var ofd = new OpenFileDialog
                {
                    Title = "Select a Switch or Smash mod file",
                    Filter = "Mod files (*.zip;*.7z;*.rar;*.tar;*.gz;*.xz;*.bz2;*.nro;*.ovl)|*.zip;*.7z;*.rar;*.tar;*.gz;*.xz;*.bz2;*.nro;*.ovl|All files (*.*)|*.*"
                };
                if (ofd.ShowDialog(this) == true && !string.IsNullOrEmpty(ofd.FileName))
                {
                    ChosenPath = ofd.FileName;
                    DialogResult = true;
                    Close();
                }
            };

            var folderBtn = new Button
            {
                Content = "Choose Folder…",
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x5B, 0x8E)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x5C, 0xB8, 0xFF)),
                BorderThickness = new Thickness(1),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            folderBtn.Click += (s, e) =>
            {
                using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Select a Switch or Smash mod folder to install" })
                {
                    if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(fb.SelectedPath))
                    {
                        ChosenPath = fb.SelectedPath;
                        DialogResult = true;
                        Close();
                    }
                }
            };

            var cancelBtn = new Button
            {
                Content = "Cancel",
                Padding = new Thickness(14, 6, 14, 6),
                Background = new SolidColorBrush(Color.FromRgb(0x28, 0x30, 0x42)),
                Foreground = fg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x45, 0x5C)),
                BorderThickness = new Thickness(1),
                IsCancel = true,
                Cursor = Cursors.Hand
            };
            cancelBtn.Click += (s, e) => { DialogResult = false; Close(); };

            row.Children.Add(fileBtn);
            row.Children.Add(folderBtn);
            row.Children.Add(cancelBtn);
            sp.Children.Add(row);
            Content = sp;
        }
    }

    public partial class MainWindow
    {
        Button installFromFileSmashBtnV1428, installFromFileSwitchBtnV1428;
        Border dragDropOverlayV1428;
        Button dragDropOverlayCloseBtnV152;
        DateTime lastDragOverUtcV152 = DateTime.MinValue;
        DispatcherTimer dragOverlayWatchdogV152;

        public Button InstallFromFileSmashButtonForTestV1428 { get { return installFromFileSmashBtnV1428; } }
        public Button InstallFromFileSwitchButtonForTestV1428 { get { return installFromFileSwitchBtnV1428; } }
        public Border DragDropOverlayForTestV1428 { get { return dragDropOverlayV1428; } }
        public Button DragDropOverlayCloseBtnForTestV152 { get { return dragDropOverlayCloseBtnV152; } }
        public WrapPanel ToolbarBarForTestV1428 { get { return toolbarBarV1424; } }
        public bool DragDropOverlayVisibleForTestV1428 { get { return dragDropOverlayV1428 != null && dragDropOverlayV1428.Visibility == Visibility.Visible; } }

        public Func<ISwitchFs> LocalInstallSourceHookForTestV1428 = null;
        public bool LocalInstallDoneForTestV1428 = true;
        public ModInstallResult LastLocalInstallResultForTestV1428 = null;
        public LocalModInstallPreviewV1428 LastLocalInstallPreviewForTestV1428 = null;

        Button MakeInstallFromFileButtonV1428()
        {
            var normalBg = new SolidColorBrush(Color.FromRgb(0x2A, 0x74, 0xB8));
            var hoverBg = new SolidColorBrush(Color.FromRgb(0x3B, 0x8F, 0xD6));
            var borderBrush = new SolidColorBrush(Color.FromRgb(0x5C, 0xB8, 0xFF));
            var b = MakeButton("Install from File/Folder…", true, (s, e) => OpenInstallFromFilePickerV1428());
            b.Tag = "InstallFromFileV1428";
            b.ToolTip = "Install a local ARCropolis mod folder/archive, Skyline .nro plugin, Tesla .ovl overlay, Switch homebrew .nro app, or SD-root .zip package (or drag & drop anywhere onto this window).";
            b.Padding = new Thickness(11, 5, 11, 5);
            b.BorderThickness = new Thickness(1);
            Action apply = () =>
            {
                if (!b.IsEnabled)
                {
                    b.Background = new SolidColorBrush(UiThemeV1423.DisabledBgColor);
                    b.BorderBrush = new SolidColorBrush(UiThemeV1423.DisabledBorderColor);
                    b.Foreground = new SolidColorBrush(UiThemeV1423.DisabledFgColor);
                }
                else
                {
                    b.Background = b.IsMouseOver ? hoverBg : normalBg;
                    b.BorderBrush = borderBrush;
                    b.Foreground = Brushes.White;
                }
            };
            b.MouseEnter += (s, e) => apply();
            b.MouseLeave += (s, e) => apply();
            b.IsEnabledChanged += (s, e) => apply();
            apply();
            return b;
        }

        void SetupDragDropV1428(Grid bgRoot)
        {
            AllowDrop = true;

            var overlayBg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            overlayBg.GradientStops.Add(new GradientStop(Color.FromArgb(0x9A, 0x0A, 0x26, 0x52), 0.0));
            overlayBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xA8, 0x10, 0x3D, 0x7A), 0.5));
            overlayBg.GradientStops.Add(new GradientStop(Color.FromArgb(0x9A, 0x0A, 0x26, 0x52), 1.0));
            overlayBg.Freeze();

            var glowFrame = new Border
            {
                Tag = "DragDropGlowBorderV1428",
                Margin = new Thickness(14),
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(3),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x52, 0xC4, 0xFF)),
                Background = new SolidColorBrush(Color.FromArgb(0x28, 0x38, 0xBD, 0xF8)),
                Effect = new DropShadowEffect { Color = Color.FromRgb(0x38, 0xBD, 0xF8), BlurRadius = 28, ShadowDepth = 0, Opacity = 0.95 }
            };

            var centerCard = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x0E, 0x22, 0x42)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x6D, 0xC4, 0xFF)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(34, 24, 34, 24)
            };
            var centerStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var uploadIcon = new System.Windows.Shapes.Path
            {
                Tag = "DragDropIconV1428",
                Data = Geometry.Parse("M20,4 L20,24 M12,12 L20,4 L28,12 M6,24 L6,30 C6,32.2 7.8,34 10,34 L30,34 C32.2,34 34,32.2 34,30 L34,24"),
                Stroke = new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC)),
                StrokeThickness = 3.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 44,
                Height = 40,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            };
            centerStack.Children.Add(uploadIcon);
            var ddTitleV166 = new TextBlock
            {
                Tag = "DragDropTitleV166",
                Text = "Drop mod or file here to install",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            var ddSubV166 = new TextBlock
            {
                Tag = "DragDropSubtitleV166",
                Text = "ARCropolis Smash mod · Skyline .nro · Tesla .ovl · Homebrew .nro · SD-root .zip/.rar/.7z",
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0xBA, 0xE6, 0xFD)),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            centerStack.Children.Add(ddTitleV166);
            centerStack.Children.Add(ddSubV166);
            // v1.5.2: visible × close button in top-right of the overlay card so the user can never be trapped.
            dragDropOverlayCloseBtnV152 = new Button
            {
                Tag = "DragDropOverlayCloseBtnV152",
                Content = "×",
                Width = 28,
                Height = 28,
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromArgb(0x99, 0x1E, 0x3A, 0x5F)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x6D, 0xC4, 0xFF)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -14, -22, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Dismiss drop overlay (Esc)"
            };
            dragDropOverlayCloseBtnV152.Click += (s, e) => { SetDragDropOverlayVisibleV1428(false); e.Handled = true; };
            var cardHost = new Grid();
            cardHost.Children.Add(centerStack);
            cardHost.Children.Add(dragDropOverlayCloseBtnV152);
            centerCard.Child = cardHost;
            glowFrame.Child = centerCard;

            dragDropOverlayV1428 = new Border
            {
                Tag = "DragDropOverlayV1428",
                Background = overlayBg,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = true,
                AllowDrop = true,
                Child = glowFrame
            };
            dragDropOverlayV1428.MouseLeftButtonDown += (s, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, dragDropOverlayV1428) || ReferenceEquals(e.OriginalSource, glowFrame))
                {
                    SetDragDropOverlayVisibleV1428(false);
                    e.Handled = true;
                }
            };
            System.Windows.Controls.Panel.SetZIndex(dragDropOverlayV1428, 999);
            bgRoot.Children.Add(dragDropOverlayV1428);

            dragOverlayWatchdogV152 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            dragOverlayWatchdogV152.Tick += (s, e) =>
            {
                if (!DragDropOverlayVisibleForTestV1428) { dragOverlayWatchdogV152.Stop(); return; }
                if (lastDragOverUtcV152 != DateTime.MinValue && (DateTime.UtcNow - lastDragOverUtcV152).TotalMilliseconds > 850)
                    SetDragDropOverlayVisibleV1428(false);
            };

            Action<DragEventArgs> updateOverlayCopyV166 = de =>
            {
                bool payloadMode = false;
                try
                {
                    if (IsDisconnectedForPayloadDropV166() && de != null && de.Data != null)
                    {
                        var ps = de.Data.GetData(DataFormats.FileDrop) as string[];
                        if (ps != null && ps.Length > 0 && (ps[0] ?? "").EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) payloadMode = true;
                    }
                }
                catch { }
                if (payloadMode)
                {
                    ddTitleV166.Text = "Drop RCM payload (.bin) to inspect";
                    ddSubV166.Text = "Checks size (≤ 126 KB), identifies Hekate / Fusee / Lockpick / TegraExplorer, checks for updates — never auto-injects";
                }
                else
                {
                    ddTitleV166.Text = "Drop mod or file here to install";
                    ddSubV166.Text = "ARCropolis Smash mod · Skyline .nro · Tesla .ovl · Homebrew .nro · SD-root .zip/.rar/.7z";
                }
            };
            PreviewDragEnter += (s, e) =>
            {
                if (!WriteBlockedV1435 && e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    updateOverlayCopyV166(e);
                    e.Effects = DragDropEffects.Copy;
                    try { if (dragDropOverlayV1428 != null) dragDropOverlayV1428.Cursor = DragCursorHelperV170.GetDraggingCursor(); } catch { }
                    e.Handled = true;
                    lastDragOverUtcV152 = DateTime.UtcNow;
                    SetDragDropOverlayVisibleV1428(true);
                    if (!dragOverlayWatchdogV152.IsEnabled) dragOverlayWatchdogV152.Start();
                }
            };
            PreviewDragOver += (s, e) =>
            {
                if (!WriteBlockedV1435 && e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    e.Handled = true;
                    lastDragOverUtcV152 = DateTime.UtcNow;
                    SetDragDropOverlayVisibleV1428(true);
                    if (!dragOverlayWatchdogV152.IsEnabled) dragOverlayWatchdogV152.Start();
                }
                else
                {
                    e.Effects = DragDropEffects.None;
                    e.Handled = true;
                }
            };
            PreviewDragLeave += (s, e) =>
            {
                Point p = e.GetPosition(this);
                if (p.X <= 12 || p.Y <= 12 || p.X >= ActualWidth - 12 || p.Y >= ActualHeight - 12)
                    SetDragDropOverlayVisibleV1428(false);
                else if (DragDropOverlayVisibleForTestV1428 && !dragOverlayWatchdogV152.IsEnabled)
                {
                    lastDragOverUtcV152 = DateTime.UtcNow;
                    dragOverlayWatchdogV152.Start();
                }
            };
            PreviewDrop += (s, e) =>
            {
                SetDragDropOverlayVisibleV1428(false);
                if (WriteBlockedV1435 || e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;   // v1.4.35
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths == null || paths.Length == 0 || string.IsNullOrEmpty(paths[0])) return;
                e.Handled = true;
                if (IsDisconnectedForPayloadDropV166() && paths[0].EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                    HandleOfflinePayloadDropV166(paths[0]);
                else
                    HandleLocalModPathV1428(paths[0]);
            };
            Deactivated += (s, e) =>
            {
                if (DragDropOverlayVisibleForTestV1428 && (lastDragOverUtcV152 == DateTime.MinValue || (DateTime.UtcNow - lastDragOverUtcV152).TotalMilliseconds > 250))
                    SetDragDropOverlayVisibleV1428(false);
            };
            Activated += (s, e) =>
            {
                if (DragDropOverlayVisibleForTestV1428 && (lastDragOverUtcV152 == DateTime.MinValue || (DateTime.UtcNow - lastDragOverUtcV152).TotalMilliseconds > 250))
                    SetDragDropOverlayVisibleV1428(false);
            };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && DragDropOverlayVisibleForTestV1428)
                {
                    SetDragDropOverlayVisibleV1428(false);
                    e.Handled = true;
                }
            };
            PreviewMouseMove += (s, e) =>
            {
                if (DragDropOverlayVisibleForTestV1428 && e.LeftButton == MouseButtonState.Released && e.RightButton == MouseButtonState.Released)
                    SetDragDropOverlayVisibleV1428(false);
            };
        }

        public void SetDragDropOverlayVisibleV1428(bool visible)
        {
            if (dragDropOverlayV1428 != null)
                dragDropOverlayV1428.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible)
            {
                lastDragOverUtcV152 = DateTime.MinValue;
                if (dragOverlayWatchdogV152 != null) dragOverlayWatchdogV152.Stop();
            }
        }

        void OpenInstallFromFilePickerV1428()
        {
            if (WriteBlockedV1435) return;   // v1.4.35: allowed while a page scan is loading
            var picker = new PickLocalModSourceDialogV1428(this);
            if (picker.ShowDialog() == true && !string.IsNullOrEmpty(picker.ChosenPath))
                HandleLocalModPathV1428(picker.ChosenPath);
        }

        public void HandleLocalModPathV1428(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            LocalInstallDoneForTestV1428 = false;
            LastLocalInstallResultForTestV1428 = null;
            LastLocalInstallPreviewForTestV1428 = null;

            string mode = scanModeOverride;
            SupersedeScanForWriteV1435("local mod install");   // v1.4.35: inspection reads the SD/FTP, so a running page scan is cancelled first
            SetRowStatusMessage("Inspecting dropped mod…");
            var t = new Thread(() =>
            {
                ISwitchFs fs = null;
                LocalModInstallPreviewV1428 preview = null;
                try
                {
                    fs = LocalInstallSourceHookForTestV1428 != null ? LocalInstallSourceHookForTestV1428() : null;
                    if (fs == null)
                    {
                        var l = new List<string>();
                        string kind;
                        fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind);
                    }
                    preview = LocalModDetectorV1428.Inspect(path, fs, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    preview = new LocalModInstallPreviewV1428 { SourcePath = path, Error = "Failed to inspect mod: " + ex.Message };
                }

                if (EmulatorModeV200.On && preview != null && string.IsNullOrEmpty(preview.Error)
                    && (preview.Kind == DetectedLocalModKindV1428.TeslaOverlay || preview.Kind == DetectedLocalModKindV1428.HomebrewApp))   // v2.0.0
                    preview.Error = "Switch overlays and homebrew apps can't be installed in Emulator Mode. Switch to Hardware Mode to install this on your Switch.";
                if (EmulatorModeV200.On && preview != null && string.IsNullOrEmpty(preview.Error) && preview.Kind == DetectedLocalModKindV1428.SdRootPackage && !preview.IsMultiArcPackV152)
                {
                    preview.Plan = preview.Plan.Where(i => EmulatorModeV200.IsSmashPath(i.RemoteRel)).ToList();
                    preview.FileCount = preview.Plan.Count;
                    if (preview.Plan.Count == 0) preview.Error = "This package has no Smash mod files to install in Emulator Mode.";
                }
                LastLocalInstallPreviewForTestV1428 = preview;
                if (preview == null || !string.IsNullOrEmpty(preview.Error))
                {
                    LocalModDetectorV1428.CleanupStage(preview);
                    string err = preview != null ? preview.Error : "Inspection failed.";
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        AppendLog("Local mod install: " + err);
                        SetRowStatusMessage(err);
                        if (!Program.SelfTestRunV1422)
                            MessageBox.Show(this, err, "Cannot Install Mod", MessageBoxButton.OK, MessageBoxImage.Warning);
                        LocalInstallDoneForTestV1428 = true;
                    }));
                    return;
                }

                LocalModConfirmResultV1428 confirm = null;
                Dispatcher.Invoke(new Action(() => { confirm = LocalModInstallConfirmDialogV1428.Prompt(this, preview); }));
                if (confirm != null && confirm.Confirmed)
                {   // v1.5.9: exFAT / low free-space pre-flight check for SD card installs
                    string sdRootV159 = ActiveSdRootV154();
                    long estV159 = SdPreflightV159.DirectorySize(!string.IsNullOrEmpty(preview.ModRoot) ? preview.ModRoot : preview.StagedDir);
                    if (!string.IsNullOrEmpty(sdRootV159))
                    {
                        bool goV159 = true;
                        Dispatcher.Invoke(new Action(() => { goV159 = SdPreflightV159.ConfirmIfNeeded(this, sdRootV159, estV159, "installing this mod"); }));
                        if (!goV159) confirm.Confirmed = false;
                    }
                }
                if (confirm == null || !confirm.Confirmed)
                {
                    LocalModDetectorV1428.CleanupStage(preview);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        AppendLog("Cancelled local mod install for \"" + preview.DisplayName + "\".");
                        SetRowStatusMessage("Install cancelled.");
                        LocalInstallDoneForTestV1428 = true;
                    }));
                    return;
                }

                ModInstallResult res;
                Dispatcher.Invoke(new Action(() => BeginExternalWriteV1435("Installing local mod")));   // v1.4.35
                try
                {
                    var target = fs != null ? PushEngine.Wrap(fs, null) : null;
                    res = LocalModDetectorV1428.ExecuteInstall(preview, confirm.EnableInArcPreset, fs, target, msg =>
                    {
                        Dispatcher.BeginInvoke(new Action(() => AppendLog(msg)));
                    });
                }
                catch (Exception ex)
                {
                    res = new ModInstallResult { Ok = false, Message = "Install failed: " + ex.Message };
                }
                finally
                {
                    LocalModDetectorV1428.CleanupStage(preview);
                    Dispatcher.Invoke(new Action(() => EndExternalWriteV1435()));   // v1.4.35
                }

                LastLocalInstallResultForTestV1428 = res;
                bool enabledPreset = confirm.EnableInArcPreset;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    AppendLog(res != null ? res.Message : "Install finished.");
                    if (res != null && res.Ok)
                    {
                        UpsertLocalInstalledModInPlaceV1428(preview, enabledPreset);
                        SetRowStatusMessage("Installed " + preview.DisplayName + ".");
                    }
                    else
                    {
                        SetRowStatusMessage(res != null ? res.Message : "Install failed.");
                    }
                    LocalInstallDoneForTestV1428 = true;
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        void UpsertLocalInstalledModInPlaceV1428(LocalModInstallPreviewV1428 preview, bool enabledInArcPreset)
        {
            if (preview == null) return;
            if (preview.Kind == DetectedLocalModKindV1428.ArcropolisMod)
            {
                string folder = preview.DestFolderName ?? preview.DisplayName;
                var existing = smashRows.FirstOrDefault(r => string.Equals(r.ModFolder ?? "", folder, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    existing = new ComponentRow
                    {
                        Component = preview.DisplayName,
                        Category = "Cosmetic Mod",
                        ModSubType = preview.ArcAnalysis != null ? preview.ArcAnalysis.ModTypeLabel : "Cosmetic Mod",
                        ModFolder = folder,
                        SwitchPath = "ultimate/mods/" + folder,
                        IsCosmeticMod = true,
                        OnSwitch = "Yes",
                        UpdateType = "Wi-Fi Push"
                    };
                    smashRows.Add(existing);
                }
                existing.Component = preview.DisplayName;
                existing.Installed = "Installed";
                existing.Latest = "n/a";
                existing.Status = "Installed (local)";
                existing.StatusKind = "ok";
                existing.OnSwitch = "Yes";
                existing.IsDisabled = !enabledInArcPreset && (ArcPresetToggleV1422.ActiveState() != null && ArcPresetToggleV1422.ActiveState().HasPreset);
                if (activePage == AppPage.Smash)
                {
                    if (!allRows.Contains(existing)) allRows.Add(existing);
                    ShowRows(allRows.ToList());
                }
            }
            else if (preview.Kind == DetectedLocalModKindV1428.SkylinePlugin)
            {
                var nros = preview.Plan.Select(p => System.IO.Path.GetFileName(p.RemoteRel)).ToList();
                UpsertInstalledSkylinePluginsInPlace(nros, "", "Installed", null);
            }
            else
            {
                UpsertInstalledSwitchRowInPlace(
                    preview.SwitchAnalysis,
                    preview.Plan,
                    preview.DisplayName,
                    "",
                    "Installed",
                    preview.DestinationPreview);
            }
            BuildFilterPills();
            UpdateSummary();
            QueueCategoryRefreshV1420();
        }
    }
}
