// Switch Mods Auto-Updater desktop app (native WPF, .NET Framework 4.x, no extra runtimes).
// Wraps C:\SwitchModding\AutoUpdater\switch_updater.ps1. Never reads or displays the FTP password.
using System;
using System.Windows.Media.Imaging;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Switch Mods Auto-Updater")]
[assembly: System.Reflection.AssemblyProduct("Switch Mods Auto-Updater")]
[assembly: System.Reflection.AssemblyVersion("2.2.29.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.2.29.0")]

namespace SwitchAutoUpdater
{
    // v1.3.6: rows notify the grid (INotifyPropertyChanged) so progressive loading can update Latest / Status /
    // Match button visibility in place without rebuilding the view (scroll position and selection are preserved).
    public partial class ComponentRow : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        void Raise(string n) { var h = PropertyChanged; if (h != null) h(this, new System.ComponentModel.PropertyChangedEventArgs(n)); }
        void Set<T>(ref T field, T value, string name, params string[] also)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value; Raise(name);
            foreach (var a in also) Raise(a);
        }

        string component, installed, latest, status, statusKind, updateType, onSwitch, compat, category, switchPath, catalogId, repo, asset, targetPath;
        string safetyLevel, safetyLabel, safetyReason;
        int conflictCount;
        string conflictLevel = "none", conflictLabel = "None", conflictTip = "";   // v1.4.17: default "None" (never "—")
        bool isCosmeticMod, isDisabled;
        string gameBananaId, gameBananaUrl, modSubType, modAuthors, modFolder, latestTip, companionPaths;
        List<GbSearchCandidate> likelyCandidates;
        List<string> candidateQueries;

        public string Component { get { return component; } set { Set(ref component, value, "Component", "Section"); } }
        // v1.4.24: the Installed column never shows "Disabled" (Status/Toggle already show the disabled state); show "Installed" instead.
        public string Installed { get { return installed; } set { Set(ref installed, value != null && value.Trim().Equals("Disabled", StringComparison.OrdinalIgnoreCase) ? "Installed" : value, "Installed", "ShowDetailsButtonV170", "ActionButtonTextV1810", "RowActionStateV1810"); } }
        public string Latest { get { return latest; } set { Set(ref latest, value, "Latest"); } }
        public string Status { get { return status; } set { Set(ref status, value, "Status", "SourceMissingScanVisibilityV2219", "SourceMissingActionTextV2220"); } }
        public string StatusKind { get { return statusKind; } set { Set(ref statusKind, value, "StatusKind", "ActionButtonTextV1810", "RowActionStateV1810"); } }   // ok | update | error | unknown | none | checking
        // v2.2.19: one-click Deep Scan button, shown only while the linked GameBanana source is missing.
        public Visibility SourceMissingScanVisibilityV2219 { get { return SourceMissingV2219.IsFlagged(this) ? Visibility.Visible : Visibility.Collapsed; } }
        // v2.2.20: plugins are re-linked through Link Sources instead of a Deep Scan.
        public string SourceMissingActionTextV2220 { get { return SourceMissingV2219.IsPluginRowV2220(this) ? "Link Sources" : "Deep Scan"; } }
        public string UpdateType { get { return updateType; } set { Set(ref updateType, value, "UpdateType", "Section"); } }
        public string OnSwitch { get { return onSwitch; } set { Set(ref onSwitch, value, "OnSwitch", "ActionButtonTextV1810", "RowActionStateV1810"); } }
        // v1.4.15: Wi-Fi Safe (Smash Mods) / Online Risk (Switch Mods)
        public string SafetyLevel { get { return safetyLevel; } set { Set(ref safetyLevel, value, "SafetyLevel", "SafetyBrush"); } }
        public string SafetyLabel { get { return safetyLabel; } set { Set(ref safetyLabel, value, "SafetyLabel"); } }
        public string SafetyReason { get { return safetyReason; } set { Set(ref safetyReason, value, "SafetyReason"); } }
        [System.Web.Script.Serialization.ScriptIgnore] public System.Windows.Media.Brush SafetyBrush { get { return SafetyClassifier.BrushForLevel(safetyLevel); } }
        // v1.4.16: ARCropolis mod conflict status (Smash Mods page)
        public int ConflictCount { get { return conflictCount; } set { Set(ref conflictCount, value, "ConflictCount"); } }
        public string ConflictLevel { get { return conflictLevel; } set { Set(ref conflictLevel, value, "ConflictLevel", "ConflictBrush", "IsConflictClickable"); } }
        public string ConflictLabel { get { try { if (ArcPresetStateV1426.ToggleOverride(this) != null) return ArcPresetStateV1426.ToggleOverride(this); } catch { } return conflictLabel; } set { Set(ref conflictLabel, value, "ConflictLabel"); } }   // v1.4.26
        public string ConflictTip { get { return conflictTip; } set { Set(ref conflictTip, value, "ConflictTip"); } }
        [System.Web.Script.Serialization.ScriptIgnore] public System.Windows.Media.Brush ConflictBrush { get { return ModConflictDetector.BrushForLevel(conflictLevel); } }
        public bool IsConflictClickable { get { return conflictLevel == "conflict"; } }
        public string Compat { get { return compat; } set { Set(ref compat, value, "Compat"); } }
        public string Category { get { return category; } set { Set(ref category, value, "Category", "Section", "ShowDetailsButtonV170"); } }     // CFW | Patches | Sysmodule | Overlay | Homebrew App | Smash Plugin | Smash Data | Cosmetic Mod
        public string SwitchPath { get { return switchPath; } set { Set(ref switchPath, value, "SwitchPath"); } }
        public string CatalogId { get { return catalogId; } set { Set(ref catalogId, value, "CatalogId"); } }
        public string Repo { get { return repo; } set { Set(ref repo, value, "Repo", "BrowserUrl", "ShowBrowserLink", "BrowserLinkTip"); } }   // v1.4.18
        public string Asset { get { return asset; } set { Set(ref asset, value, "Asset"); } }
        public string TargetPath { get { return targetPath; } set { Set(ref targetPath, value, "TargetPath"); } }
        public bool IsCosmeticMod { get { return isCosmeticMod; } set { Set(ref isCosmeticMod, value, "IsCosmeticMod", "HasLikelyCandidates", "IsUnlinkedCosmetic", "MatchButtonText", "ShowLinkSource", "ActionButtonText", "ActionButtonTextV1810", "RowActionStateV1810", "ShowDetailsButtonV170"); } }
        // v1.7.0: show the Details button to the right of the Installed status line for installed Smash mods.
        public bool ShowDetailsButtonV170
        {
            get
            {
                if (!IsCosmeticMod && !PluginDetailsLoaderV171.IsSkylinePluginRow(this)) return false;   // v1.7.1: installed Skyline plugins too
                string inst = (Installed ?? "").Trim();
                if (inst.Length == 0 || inst.Equals("Not installed", StringComparison.OrdinalIgnoreCase) || inst == "—" || inst == "-") return false;
                return true;
            }
        }
        public bool IsDisabled { get { return isDisabled; } set { Set(ref isDisabled, value, "IsDisabled", "DisableToggleText", "IsDisabledState", "ShowDisableToggle"); } }
        // v1.4.12: single Disable / Enable toggle shown to the right of the status pill.
        public bool ShowDisableToggle { get { try { return DisableToggle.CanToggle(this); } catch { return false; } } }
        public bool ToggleButtonEnabledV1426 { get { try { return !ArcPresetStateV1426.ToggleBlocked(this); } catch { return true; } } }   // v1.4.26
        public bool IsDisabledState { get { try { return DisableToggle.IsDisabledRow(this); } catch { return isDisabled; } } }
        public string DisableToggleText { get { try { string o = ArcPresetStateV1426.ToggleOverride(this); if (o != null) return o; } catch { } return IsDisabledState ? "Enable" : "Disable"; } }   // v1.4.26: Loading… until the ARCropolis preset is known
        public void RaiseArcToggleV1426() { Raise("DisableToggleText"); Raise("ToggleButtonEnabledV1426"); Raise("IsDisabledState"); Raise("ConflictLabel"); }
        public void RaiseToggleChanged()
        {
            Raise("IsDisabled"); Raise("ShowDisableToggle"); Raise("IsDisabledState"); Raise("DisableToggleText"); Raise("Status"); Raise("StatusKind");
        }
        // v1.4.18: GameBanana id/url changes also repaint the Component column open-in-browser icon immediately.
        public string GameBananaId { get { return gameBananaId; } set { Set(ref gameBananaId, value, "GameBananaId", "HasLikelyCandidates", "IsUnlinkedCosmetic", "MatchButtonText", "ShowLinkSource", "ActionButtonText", "ActionButtonTextV1810", "RowActionStateV1810", "BrowserUrl", "ShowBrowserLink", "BrowserLinkTip"); } }
        public string GameBananaUrl { get { return gameBananaUrl; } set { Set(ref gameBananaUrl, value, "GameBananaUrl", "BrowserUrl", "ShowBrowserLink", "BrowserLinkTip"); } }
        public string ModSubType { get { return modSubType; } set { Set(ref modSubType, value, "ModSubType"); } }
        public List<GbSearchCandidate> LikelyCandidates { get { return likelyCandidates; } set { likelyCandidates = value; Raise("LikelyCandidates"); Raise("HasLikelyCandidates"); Raise("MatchButtonText"); } }   // v1.3.5: ranked GameBanana candidates for unlinked cosmetic mods
        public List<string> CandidateQueries { get { return candidateQueries; } set { candidateQueries = value; } }
        public string ModAuthors { get { return modAuthors; } set { modAuthors = value; } }
        public string ModFolder { get { return modFolder; } set { modFolder = value; } }
        public string LatestTip { get { return latestTip; } set { Set(ref latestTip, value, "LatestTip"); } }
        public bool HasLikelyCandidates { get { return IsCosmeticMod && string.IsNullOrEmpty(GameBananaId) && LikelyCandidates != null && LikelyCandidates.Count > 0; } }
        public bool IsUnlinkedCosmetic { get { return IsCosmeticMod && string.IsNullOrEmpty(GameBananaId); } }
        public string MatchButtonText { get { return HasLikelyCandidates ? "Match" : "Find"; } }
        public ModInfoToml GbInfoToml = null;   // v1.3.10: info.toml snapshot so a single row can be re-evaluated after linking
        public string CompanionPaths { get { return companionPaths; } set { companionPaths = value; } }   // v1.3.5: ";"-separated SD paths of companion/data files bundled into this row
        public string Section { get { return SectionMap.SectionOf(Category, Component, UpdateType); } }
        string actionLabel = "Update";
        public string ActionLabel { get { return actionLabel; } set { Set(ref actionLabel, value, "ActionLabel", "ShowLinkSource", "ActionButtonText", "ActionButtonTextV1810", "RowActionStateV1810"); } }   // v1.4.8: "Update" or "Link Source…"
        // v1.4.11: universal orange "Link Source" button in the Action (Update) column for every unlinked row.
        public bool ShowLinkSource
        {
            get
            {
                if (IsCosmeticMod) return string.IsNullOrEmpty(GameBananaId);
                return actionLabel == "Link Source…" || actionLabel == "Link Source";
            }
        }
        public string ActionButtonText { get { return ShowLinkSource ? "Link Source" : "Update"; } }
        // v1.8.10 NSM-25: coherent slot label/state shared by Details and Gallery.
        public string ActionButtonTextV1810 { get { return RowActionV1810.LabelOf(this); } }
        public string RowActionStateV1810
        {
            get
            {
                RowActionStateV1810 st = RowActionV1810.StateOf(this);
                if (st == global::SwitchAutoUpdater.RowActionStateV1810.LinkSource) return "link";
                if (st == global::SwitchAutoUpdater.RowActionStateV1810.Install) return "install";
                if (st == global::SwitchAutoUpdater.RowActionStateV1810.UpdateAvailable) return "update";
                if (st == global::SwitchAutoUpdater.RowActionStateV1810.UpToDate) return "uptodate";
                return "unconfirmed";
            }
        }
        public bool SourceLinked = true, SourceOverridden = false;   // v1.4.8

        // v1.4.14: open-in-browser icon right of the mod name (only when the row has a known source URL).
        public string BrowserUrl { get { return BrowserLinks.UrlFor(this); } }
        public bool ShowBrowserLink { get { return BrowserUrl.Length > 0; } }
        public string BrowserLinkTip { get { string u = BrowserUrl; return u.Length > 0 ? "Open in browser: " + u : null; } }
        public void RaiseBrowserLinkChanged() { Raise("BrowserUrl"); Raise("ShowBrowserLink"); Raise("BrowserLinkTip"); }

        // v1.3.6: copies every displayed field from a freshly computed row into this row (in place, raises change notifications).
        public void CopyFrom(ComponentRow o)
        {
            if (o == null || ReferenceEquals(o, this)) return;
            Component = o.Component; Installed = o.Installed; Category = o.Category; UpdateType = o.UpdateType;
            OnSwitch = o.OnSwitch; Compat = o.Compat; SwitchPath = o.SwitchPath; CatalogId = o.CatalogId; Repo = o.Repo;
            Asset = o.Asset; TargetPath = o.TargetPath; IsCosmeticMod = o.IsCosmeticMod; IsDisabled = o.IsDisabled;
            GameBananaUrl = o.GameBananaUrl; ModSubType = o.ModSubType; CandidateQueries = o.CandidateQueries;
            ModAuthors = o.ModAuthors; ModFolder = o.ModFolder; CompanionPaths = o.CompanionPaths; GbInfoToml = o.GbInfoToml;
            LikelyCandidates = o.LikelyCandidates; GameBananaId = o.GameBananaId; LatestTip = o.LatestTip;
            Latest = o.Latest; Status = o.Status; StatusKind = o.StatusKind;
            Raise("SourceMissingScanVisibilityV2219"); Raise("SourceMissingActionTextV2220");   // v2.2.19 / v2.2.20
            ActionLabel = o.ActionLabel; SourceLinked = o.SourceLinked; SourceOverridden = o.SourceOverridden;   // v1.4.8
            RaiseToggleChanged();   // v1.4.12
            RaiseBrowserLinkChanged();   // v1.4.14
            SafetyLevel = o.SafetyLevel; SafetyLabel = o.SafetyLabel; SafetyReason = o.SafetyReason;   // v1.4.15
            ConflictCount = o.ConflictCount; ConflictLevel = o.ConflictLevel; ConflictLabel = o.ConflictLabel; ConflictTip = o.ConflictTip;   // v1.4.16
        }
    }

    // Maps rows to the section filter tabs.
    public static class SectionMap
    {
        public const string Cfw = "CFW & Patches", Sys = "Sysmodules & Overlays", Hb = "Homebrew Apps", Smash = "Smash Plugins", SmashData = "Smash Data", Cosmetic = "Cosmetic Mods", Other = "Other",
            Moveset = "Moveset & Gameplay", StagesAudio = "Stages & Audio", Exefs = "exefs Patches";   // v1.4.14, v2.0.0
        public static readonly string[] Order = { Cfw, Sys, Hb, Smash, SmashData, Cosmetic, Moveset, StagesAudio, Exefs, Other };
        // v1.4.14: older saved names still map onto the current tabs.
        public static string NormalizeSectionName(string name)
        {
            string n = (name ?? "").Trim();
            if (n.Equals("ARCropolis Mods", StringComparison.OrdinalIgnoreCase)) return Cosmetic;
            foreach (var o in Order) if (o.Equals(n, StringComparison.OrdinalIgnoreCase)) return o;
            return n;
        }
        static Dictionary<string, string> byName;

        static Dictionary<string, string> CatalogCategories()
        {
            if (byName != null) return byName;
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (var e in Catalog.Load()) if (!d.ContainsKey(ReleaseChecker.Norm(e.Name))) d[ReleaseChecker.Norm(e.Name)] = e.Category; } catch { }
            byName = d;
            return d;
        }
        public static void Reset() { byName = null; }

        public static string SectionForCategory(string cat)
        {
            switch ((cat ?? "").Trim())
            {
                case "CFW": case "Patches": return Cfw;
                case "Sysmodule": case "Overlay": return Sys;
                case "Homebrew App": return Hb;
                case "Smash Plugin": return Smash;
                case "Smash Data": return SmashData;
                case "Cosmetic Mod": return Cosmetic;
                case "Moveset Mod": return Moveset;            // v1.4.14
                case "Stage / Audio Mod": return StagesAudio;  // v1.4.14
                case EmulatorModeV200.PatchCategory: return Exefs;   // v2.0.0
                default: return null;
            }
        }

        public static string SectionOf(string category, string component, string updateType)
        {
            string s = SectionForCategory(category);
            if (s != null) return s;
            string n = ReleaseChecker.Norm(component ?? "");
            string cat;
            if (CatalogCategories().TryGetValue(n, out cat)) { s = SectionForCategory(cat); if (s != null) return s; }
            if (n.Contains("atmosph") || n.Contains("hekate") || n.Contains("patch")) return Cfw;
            if (n.EndsWith(".nro")) return Hb;
            if (n.Contains("overlay") || n.StartsWith("ovl") || n.Contains("ultrahand") || n.Contains("tesla")) return Sys;
            if ((updateType ?? "").IndexOf("Wi-Fi", StringComparison.OrdinalIgnoreCase) >= 0) return Smash;
            if ((updateType ?? "").IndexOf("Hekate", StringComparison.OrdinalIgnoreCase) >= 0) return Sys;
            return Other;
        }

        public static int OrderOf(string section) { int i = Array.IndexOf(Order, section); return i < 0 ? Order.Length : i; }
    }

    public static class Program
    {
        public static string BaseDir;
        public static bool SelfTestRunV1422 = false;   // v1.4.22
        public static string ScriptPath;

        [STAThread]
        public static int Main(string[] args)
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            BaseDir = File.Exists(Path.Combine(exeDir, "switch_updater.ps1")) ? exeDir : exeDir.TrimEnd('\\', '/');   // portable: standalone release runs from its own folder
            ScriptPath = Path.Combine(BaseDir, "switch_updater.ps1");

            if (args.Length >= 1 && (args[0].StartsWith("--test-", StringComparison.Ordinal) || args[0].StartsWith("--selftest-", StringComparison.Ordinal))) { SelfTestRunV1422 = true; SelfTestWindowGuardV1423.InstallGlobal(); }   // v1.4.22/v1.4.23: no background Switch reads & hidden off-screen windows during self-tests
            WindowWorkAreaV2214.InstallGlobal();   // v2.2.14: work-area clamp for every window (inactive for off-screen self-test windows)

            if (args.Length >= 2 && (args[0].StartsWith("--test-v20", StringComparison.Ordinal)
                || args[0].StartsWith("--selftest-v20", StringComparison.Ordinal)
                || args[0].StartsWith("--test-v19", StringComparison.Ordinal)
                || args[0].StartsWith("--selftest-v19", StringComparison.Ordinal)
                || args[0].StartsWith("--test-v18", StringComparison.Ordinal)
                || args[0].StartsWith("--selftest-v18", StringComparison.Ordinal)
                || args[0].StartsWith("--test-v17", StringComparison.Ordinal)
                || args[0].StartsWith("--selftest-v17", StringComparison.Ordinal)))
            {
                // v1.8.2: route current & workflow self-test flags to the lean SelfTestV184 suite.
                return SelfTestV200.Run(Path.GetFullPath(args[1]));
            }

            if (args.Length >= 3 && args[0] == "--bundle")
            {
                // Headless (verification only): --bundle <outDir> <catalog-id-or-name>[,...]  — downloads from GitHub only, never contacts the Switch.
                var cat = Catalog.Load();
                var items = new List<BundleItem>();
                foreach (var key in args[2].Split(','))
                {
                    var k = key.Trim();
                    var e = cat.FirstOrDefault(c => c.Id.Equals(k, StringComparison.OrdinalIgnoreCase) || c.Name.Equals(k, StringComparison.OrdinalIgnoreCase));
                    if (e != null) items.Add(new BundleItem { Name = e.Name, Category = e.Category, Repo = e.Repo, Asset = e.Asset, TargetPath = e.TargetPath });
                    else items.Add(new BundleItem { Name = k, Category = "", Repo = "" });
                }
                var lines = new List<string>();
                var res = OfflineBundle.Build(items, Path.GetFullPath(args[1]), "CLI test", l => lines.Add(l), null);
                foreach (var o in res) lines.Add((o.Ok ? "OK   " : "FAIL ") + o.Name + " | " + o.Version + " | " + o.Detail + " | " + string.Join(", ", o.Files.Distinct().ToArray()));
                File.WriteAllLines(Path.Combine(args[1], "bundle_test_log.txt"), lines.ToArray(), new UTF8Encoding(false));
                return res.All(o => o.Ok) ? 0 : 1;
            }

            if (args.Length >= 3 && args[0] == "--push-updates")
            {
                // Headless test: --push-updates <sd:root | ftp:host:port[:user:pass]> <catalog-id-or-name>[,...] [outfile] [--dry-run]
                // The target is always explicit, so this never auto-discovers the real Switch.
                var sb = new StringBuilder();
                var cat = Catalog.Load();
                var items = new List<PushItem>();
                foreach (var key in args[2].Split(','))
                {
                    var k = key.Trim();
                    if (k.Length == 0) continue;
                    var e = cat.FirstOrDefault(c => c.Id.Equals(k, StringComparison.OrdinalIgnoreCase) || c.Name.Equals(k, StringComparison.OrdinalIgnoreCase));
                    if (e != null) items.Add(new PushItem { Name = e.Name, Category = e.Category, Repo = e.Repo, UpdateType = e.UpdateType, Asset = e.Asset, TargetPath = e.TargetPath });
                    else items.Add(new PushItem { Name = k });
                }
                ISwitchFs fs = null; NetworkCredential cred = null;
                if (args[1].StartsWith("sd:")) fs = new LocalSdFs(args[1].Substring(3));
                else if (args[1].StartsWith("ftp:"))
                {
                    var parts = args[1].Substring(4).Split(':');
                    int port = parts.Length > 1 ? int.Parse(parts[1]) : 5000;
                    cred = new NetworkCredential(parts.Length > 2 ? parts[2] : "test", parts.Length > 3 ? parts[3] : "test");
                    fs = new FtpFs(parts[0], port, cred);
                }
                var target = PushEngine.Wrap(fs, cred);
                string stage = Path.Combine(Path.GetTempPath(), "sua_push_test_" + Guid.NewGuid().ToString("N"));
                var res = PushEngine.Run(items, target, stage, null, null, Array.IndexOf(args, "--dry-run") >= 0);
                foreach (var l in res.Log) sb.AppendLine(l);
                foreach (var ir in res.Items) sb.AppendLine("ITEM | " + ir.Name + " | " + ir.Version + " | " + ir.State + " | " + ir.Verified + "/" + ir.Files + " | " + ir.Detail);
                if (res.ProtectedSkipped.Count > 0) sb.AppendLine("PROTECTED SKIPPED | " + string.Join(", ", res.ProtectedSkipped.Distinct().ToArray()));
                sb.AppendLine("RESULT ok=" + res.Ok + " refused=" + res.Refused + " target=" + res.Target + " msg=" + res.Message);
                try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch { }
                sb.AppendLine("stage_cleaned=" + !Directory.Exists(stage));
                string outp = args.Length >= 4 && !args[3].StartsWith("--") ? args[3] : Path.Combine(BaseDir, "push_result.txt");
                File.WriteAllText(outp, sb.ToString(), new UTF8Encoding(false));
                return res.Refused ? 3 : 0;
            }

            if (args.Length >= 2 && args[0] == "--verify-files")
            {
                string spec = args[1];
                var log = new List<string>();
                ISwitchFs fs = null;
                if (spec.StartsWith("sd:")) fs = new LocalSdFs(spec.Substring(3));
                var sb = new StringBuilder();
                if (fs == null) sb.AppendLine("NO SOURCE");
                else
                {
                    var scan = SwitchScanner.Scan(fs, ScanScope.All);
                    var rows = ReleaseChecker.BuildRows(scan, ReleaseChecker.LoadKnownVersions(), true, log);
                    foreach (var r in VerifyFilesV2223.VerifyRows(rows, fs))
                        sb.AppendLine(r.Name + " | " + r.Result + " | " + r.Path + " | " + r.Detail);
                }
                string outp = args.Length >= 3 ? args[2] : Path.Combine(Path.GetTempPath(), "verify_files_v2223.txt");
                File.WriteAllText(outp, sb.ToString(), new UTF8Encoding(false));
                return 0;
            }

            if (args.Length >= 1 && args[0] == "--catalog-roundtrip")
            {
                // Headless test: --catalog-roundtrip [outfile] — loads and re-saves sources_catalog.json in BaseDir.
                var sb = new StringBuilder();
                var cat = Catalog.Load();
                Catalog.Save(cat);
                foreach (var e in cat) if (e.Asset.Length > 0 || e.TargetPath.Length > 0) sb.AppendLine("ASSET | " + e.Id + " | " + e.Asset + " | " + e.TargetPath);
                sb.AppendLine("entries=" + cat.Count);
                File.WriteAllText(args.Length >= 2 ? args[1] : Path.Combine(BaseDir, "catalog_roundtrip.txt"), sb.ToString(), new UTF8Encoding(false));
                return 0;
            }

            if (args.Length >= 1 && args[0] == "--payloads")
            {
                // Headless test: --payloads [outfile] — downloads payloads into BaseDir\\payloads; never launches TegraRcmGUI.
                var res = Payloads.Fetch(null);
                var sb = new StringBuilder();
                foreach (var l in res.Log) sb.AppendLine(l);
                foreach (var l in res.Problems) sb.AppendLine("PROBLEM " + l);
                foreach (var f in res.Saved) sb.AppendLine("SAVED " + f);
                sb.AppendLine("saved=" + res.Saved.Count);
                File.WriteAllText(args.Length >= 2 ? args[1] : Path.Combine(BaseDir, "payloads_result.txt"), sb.ToString(), new UTF8Encoding(false));
                return res.Problems.Count == 0 ? 0 : 1;
            }

            if (args.Length >= 2 && args[0] == "--selftest")
            {
                // Headless: parse a saved -Mode Check output and dump the rows (for verification).
                string text = File.ReadAllText(args[1]);
                var rows = CheckParser.Parse(text);
                var sb = new StringBuilder();
                foreach (var r in rows)
                    sb.AppendLine(string.Join(" | ", new[] { r.Component, r.Installed, r.Latest, r.Status, r.StatusKind, r.UpdateType, r.OnSwitch, r.Compat }));
                sb.AppendLine("rows=" + rows.Count);
                File.WriteAllText(args.Length >= 3 ? args[2] : Path.Combine(BaseDir, "selftest.txt"), sb.ToString(), new UTF8Encoding(false));
                return 0;
            }

            if (args.Length >= 1 && args[0] == "--remote-check")
            {
                // Headless: run the remote manifest + self-update step and write its log lines (for verification).
                var rr = RemoteSources.Run();
                var sb = new StringBuilder();
                foreach (var l in rr.Log) sb.AppendLine(l);
                sb.AppendLine(rr.SourcesText);
                sb.AppendLine(rr.AppText);
                File.WriteAllText(args.Length >= 2 ? args[1] : Path.Combine(BaseDir, "remote_check.txt"), sb.ToString(), new UTF8Encoding(false));
                return 0;
            }

            if (args.Length >= 2 && args[0] == "--scan")
            {
                // Headless scan: --scan sd:D:\ | ftp | auto  [outfile]
                string spec = args[1];
                var log = new List<string>();
                var settings = AppSettings.Load();
                ISwitchFs fs = null; string kind = "";
                if (spec.StartsWith("sd:")) { fs = new LocalSdFs(spec.Substring(3)); kind = "sd"; }
                else fs = SwitchScanner.OpenSource(settings, spec, log, out kind);
                var sb = new StringBuilder();
                foreach (var l in log) sb.AppendLine(l);
                if (fs != null)
                {
                    var scan = SwitchScanner.Scan(fs);
                    foreach (var l in scan.Log) sb.AppendLine(l);
                    var rows = ReleaseChecker.BuildRows(scan, ReleaseChecker.LoadKnownVersions(), (Array.IndexOf(args, "--github") >= 0), log);
                    foreach (var c in scan.Components) sb.AppendLine("DETECTED | " + c.Category + " | " + c.Name + " | " + c.Installed + " | " + c.Path + (c.Disabled ? " | disabled" : ""));
                    foreach (var r in rows) sb.AppendLine(string.Join(" | ", new[] { r.Section, r.Component, r.Installed, r.Latest, r.Status, r.StatusKind, r.UpdateType, r.Compat }));
                }
                else sb.AppendLine("NO SOURCE");
                File.WriteAllText(args.Length >= 3 && !args[2].StartsWith("--") ? args[2] : Path.Combine(BaseDir, "scan_result.txt"), sb.ToString(), new UTF8Encoding(false));
                return 0;
            }

            if (args.Length >= 2 && args[0] == "--versions")
            {
                // Headless: --versions sd:<root> | ftp | auto | none   -> prints badges + compatibility for a scan (verification only).
                string spec = args[1];
                var log = new List<string>();
                var settings = AppSettings.Load();
                ISwitchFs fs = null; string kind = "";
                if (spec.StartsWith("sd:")) { fs = new LocalSdFs(spec.Substring(3)); kind = "sd"; }
                else if (spec != "none") fs = SwitchScanner.OpenSource(settings, spec, log, out kind);
                var sb = new StringBuilder();
                var cv = ConsoleVersionDetector.Detect(fs);
                foreach (var l in cv.Log) sb.AppendLine(l);
                sb.AppendLine("BADGE | " + cv.HosBadge() + (cv.HosNewerAvailable ? " | amber" : " | normal"));
                sb.AppendLine("BADGE | " + cv.SsbuBadge() + (cv.SsbuNewerAvailable ? " | amber" : " | normal"));
                if (fs != null)
                {
                    var scan = SwitchScanner.Scan(fs);
                    bool gh = Array.IndexOf(args, "--github") >= 0;
                    var rows = ReleaseChecker.BuildRows(scan, ReleaseChecker.LoadKnownVersions(), gh, log);
                    CompatEvaluator.Apply(rows, scan, cv, gh);
                    foreach (var r in rows) sb.AppendLine(string.Join(" | ", new[] { r.Section, r.Component, r.Installed, r.Latest, r.Status, r.Compat }));
                    var pre = FirmwareStaging.PreFirmwareUpdates(rows);
                    sb.AppendLine("PRE-FIRMWARE UPDATES PENDING: " + (pre.Count == 0 ? "none" : string.Join(", ", pre.ToArray())));
                }
                File.WriteAllText(args.Length >= 3 && !args[2].StartsWith("--") ? args[2] : Path.Combine(BaseDir, "versions_result.txt"), sb.ToString(), new UTF8Encoding(false));
                return 0;
            }

            if (args.Length >= 4 && args[0] == "--stage-firmware")
            {
                // Headless test: --stage-firmware <folder|zip> <sd:root | ftp> <version> [outfile]
                var sb = new StringBuilder();
                var src = FirmwareStaging.Inspect(args[1]);
                sb.AppendLine("source ok=" + src.Ok + " zip=" + src.IsZip + " nca=" + src.NcaFiles.Count + " other=" + src.OtherFiles.Count + " bytes=" + src.TotalBytes + " inferred=" + src.InferredVersion + " error=" + src.Error);
                string version = args[3] == "auto" ? src.InferredVersion : args[3];
                sb.AppendLine("version folder=" + version + " valid=" + FirmwareStaging.ValidVersionName(version));
                if (src.Ok && FirmwareStaging.ValidVersionName(version))
                {
                    ISwitchFs target = null;
                    var log = new List<string>(); string kind = "";
                    if (args[2].StartsWith("sd:")) target = new LocalSdFs(args[2].Substring(3));
                    else target = SwitchScanner.OpenSource(AppSettings.Load(), args[2], log, out kind);
                    foreach (var l in log) sb.AppendLine(l);
                    if (target != null)
                    {
                        var r = FirmwareStaging.Stage(target, src, version, Array.IndexOf(args, "--replace") >= 0, false);
                        foreach (var l in r.Log) sb.AppendLine(l);
                        sb.AppendLine("RESULT ok=" + r.Ok + " refused=" + r.Refused + " uploaded=" + r.Uploaded + " verified=" + r.Verified + " target=" + r.TargetPath + " msg=" + r.Message);
                        if (r.Ok) sb.AppendLine(FirmwareStaging.DaybreakInstructions(version));
                    }
                    else sb.AppendLine("NO TARGET");
                }
                src.Cleanup();
                File.WriteAllText(args.Length >= 5 && !args[4].StartsWith("--") ? args[4] : Path.Combine(BaseDir, "stage_result.txt"), sb.ToString(), new UTF8Encoding(false));
                return 0;
            }

            if (args.Length >= 2 && args[0] == "--check-request")
            {
                // Headless test: --check-request sd:<root> [outfile] -> reports whether a request flag was taken.
                var log = new List<string>();
                ISwitchFs fs; string kind = "";
                if (args[1].StartsWith("sd:")) fs = new LocalSdFs(args[1].Substring(3));
                else fs = SwitchScanner.OpenSource(AppSettings.Load(), args[1], log, out kind);
                bool taken = MainWindow.TakeCheckRequest(fs, log);
                log.Add("taken=" + taken + " still_present=" + (fs != null && fs.Exists(MainWindow.CheckRequestPath)));
                File.WriteAllLines(args.Length >= 3 ? args[2] : Path.Combine(BaseDir, "check_request_result.txt"), log.ToArray(), new UTF8Encoding(false));
                return 0;
            }

            var app = new Application();
            UiThemeV1423.ApplyGlobal();
            WindowWorkAreaV2214.InstallGlobal();   // v2.2.14: keep every window inside its monitor's work area (above the taskbar)
            TabThemeV167.RegisterGlobal();   // v1.6.7: high-contrast dark tabs app-wide
            MainWindow.HookGlobalTabThemeV167();
            app.DispatcherUnhandledException += (s, e) =>
            {
                try { File.AppendAllText(Path.Combine(BaseDir, "desktop_app_error.log"), DateTime.Now + " " + e.Exception + "\r\n"); } catch { }
                ErrorDialogDedupeV2119.Show(e.Exception.Message);   // v2.1.19: no stacked identical error dialogs
                e.Handled = true;
            };
            return app.Run(new MainWindow());
        }
    }

    public static class CheckParser
    {
        static readonly Regex DashLine = new Regex(@"^-{3,}(\s+-{2,})*\s*$");

        public static string DisplayName(string name)
        {
            if (name == "Atmosphere") return "Atmosphère";
            if (name == "Hekate") return "Hekate / Nyx";
            return name;
        }

        public static List<ComponentRow> Parse(string output)
        {
            var rows = new List<ComponentRow>();
            if (string.IsNullOrEmpty(output)) return rows;
            string[] lines = output.Replace("\r\n", "\n").Split('\n');
            int sep = -1;
            for (int i = 1; i < lines.Length; i++)
            {
                if (DashLine.IsMatch(lines[i]) && lines[i - 1].TrimStart().StartsWith("Component")) { sep = i; break; }
            }
            if (sep < 0) return rows;

            // Column start offsets from the dash groups
            var starts = new List<int>();
            foreach (Match m in Regex.Matches(lines[sep], "-+")) starts.Add(m.Index);

            for (int i = sep + 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Trim().Length == 0) break;
                var cells = new List<string>();
                for (int c = 0; c < starts.Count; c++)
                {
                    int s = starts[c];
                    int e = (c + 1 < starts.Count) ? starts[c + 1] : line.Length;
                    if (s >= line.Length) { cells.Add(""); continue; }
                    if (e > line.Length) e = line.Length;
                    cells.Add(line.Substring(s, e - s).Trim());
                }
                while (cells.Count < 7) cells.Add("");

                var row = new ComponentRow();
                row.Component = DisplayName(cells[0]);
                string category = cells[1];
                row.Installed = cells[2];
                row.Latest = cells[3];
                row.Status = cells[4];
                row.OnSwitch = cells[5].Length == 0 ? "—" : cells[5];

                if (category.IndexOf("Hekate", StringComparison.OrdinalIgnoreCase) >= 0) row.UpdateType = "Hekate Reboot";
                else if (category.IndexOf("Wi-Fi", StringComparison.OrdinalIgnoreCase) >= 0) row.UpdateType = "Wi-Fi Push";
                else row.UpdateType = category;

                string st = row.Status;
                if (st.StartsWith("Update available", StringComparison.OrdinalIgnoreCase)) row.StatusKind = "update";
                else if (st.StartsWith("Up to date", StringComparison.OrdinalIgnoreCase)) row.StatusKind = "ok";
                else if (st.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 || row.Latest == "ERROR") row.StatusKind = "error";
                else if (st.StartsWith("No public release", StringComparison.OrdinalIgnoreCase)) row.StatusKind = "none";
                else row.StatusKind = "unknown";
                {
                    string il = (row.Installed ?? "").Trim().ToLowerInvariant();
                    if (il.StartsWith("unknown") || il.StartsWith("bundled") || il.StartsWith("custom") || row.StatusKind == "none" && (il.StartsWith("unknown") ))
                    {
                        string nm = row.Component ?? "";
                        if (nm.IndexOf("Horizon-OC", StringComparison.OrdinalIgnoreCase) >= 0) row.Installed = "Bundled (Online Deluxe)";
                        else if (nm.IndexOf("imgui-smash", StringComparison.OrdinalIgnoreCase) >= 0) row.Installed = "Bundled (Ultimate Latency)";
                        else row.Installed = "Custom / Bundled";
                        if (row.StatusKind == "unknown" || row.StatusKind == "none") { row.Status = "Bundled / Custom"; row.StatusKind = "bundled"; }
                    }
                }

                if (row.StatusKind == "update")
                {
                    bool smashRow = row.IsCosmeticMod || row.Category == "Smash Plugin" || row.Category == "Smash Data"
                        || row.Category == "Cosmetic Mod" || row.Category == "Moveset Mod" || row.Category == "Stage / Audio Mod";
                    row.Compat = smashRow
                        ? "SSBU 13.0.5 — verify cross-plugin ABI (PIA Manager, imgui-smash) before updating"
                        : "Check FW 23.6.0 / Atmosphère 1.12.3 before updating";
                }
                else if (row.StatusKind == "error")
                    row.Compat = "GitHub check failed — re-run Check for Updates";
                else if (row.StatusKind == "unknown")
                    row.Compat = "Installed version unknown — verify manually before any update";
                else if (row.StatusKind == "bundled" && (row.Compat == "—" || string.IsNullOrEmpty(row.Compat)))
                    row.Compat = "Bundled/custom build — no standalone version tag to compare";
                else if (row.StatusKind == "none")
                    row.Compat = "Custom/bundled build — no public release to compare";
                else
                    row.Compat = "—";
                rows.Add(row);
            }
            return rows;
        }
    }

    // Reads the Smash heartbeat file from the Switch over FTP (same double-read method as
    // switch_updater.ps1). Credentials are read from ftpsrv_config.ini and never displayed.
    public static class Heartbeat
    {
        static NetworkCredential LoadCredential()
        {
            string cfg = Path.Combine(Program.BaseDir, "ftpsrv_config.ini");
            if (!File.Exists(cfg)) return null;
            string user = null, pass = null;
            foreach (string raw in File.ReadAllLines(cfg))
            {
                var mu = Regex.Match(raw, @"^\s*user\s*=\s*(.*)$");
                var mp = Regex.Match(raw, @"^\s*pass\s*=\s*(.*)$");
                if (mu.Success && user == null) user = mu.Groups[1].Value.Trim().Trim('"');
                if (mp.Success && pass == null) pass = mp.Groups[1].Value.Trim().Trim('"');
            }
            if (user == null || pass == null) return null;
            return new NetworkCredential(user, pass);
        }

        static string DownloadText(string ip, string path, NetworkCredential cred)
        {
            try
            {
                var req = (FtpWebRequest)WebRequest.Create("ftp://" + ip + ":5000" + path);
                req.Credentials = cred;
                req.Method = WebRequestMethods.Ftp.DownloadFile;
                req.UseBinary = true; req.UsePassive = true; req.KeepAlive = false; req.Timeout = 8000;
                using (var resp = req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                    return sr.ReadToEnd();
            }
            catch { return null; }
        }

        static bool TcpOpen(string ip, int port, int timeoutMs)
        {
            try
            {
                using (var c = new TcpClient())
                {
                    var ar = c.BeginConnect(ip, port, null, null);
                    if (ar.AsyncWaitHandle.WaitOne(timeoutMs) && c.Connected) { c.EndConnect(ar); return true; }
                    return false;
                }
            }
            catch { return false; }
        }

        public static string CachedIp()
        {
            try
            {
                string st = Path.Combine(Program.BaseDir, "state.json");
                if (!File.Exists(st)) return null;
                var m = Regex.Match(File.ReadAllText(st), "\"switch_ip\"\\s*:\\s*\"([0-9.]+)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
            catch { return null; }
        }

        // Returns: 1 = Smash running, 0 = not running, -1 = unknown/unreachable
        public static int Check(string ip)
        {
            if (string.IsNullOrEmpty(ip) || !TcpOpen(ip, 5000, 1200)) return -1;
            var cred = LoadCredential();
            if (cred == null) return -1;
            const string p = "/ultimate/autoupdater/smash_heartbeat.txt";
            string a = DownloadText(ip, p, cred);
            if (a == null) return 0;
            Thread.Sleep(3000);
            string b = DownloadText(ip, p, cred);
            if (b == null) return 0;
            return a.Trim() != b.Trim() ? 1 : 0;
        }
    }


    // Remote sources manifest + app self-update check, configured in updater_config.json.
    // Both settings are optional; when blank the feature stays silent apart from one log line.
    public static class RemoteSources
    {
        public const string AppVersion = "2.2.29";
        public static string ResolveSelfUpdateRepoV1513(string configuredRepo)
        {
            return string.IsNullOrWhiteSpace(configuredRepo) ? SelfUpdater.DefaultRepo : configuredRepo.Trim();
        }

        public class Config { public string ManifestUrl = ""; public string SelfUpdateRepo = ""; }

        public class Result
        {
            public List<string> Log = new List<string>();
            public string SourcesText = "Sources: local catalog";
            public string AppText = "App version: v" + AppVersion;
            public bool AppUpdateAvailable = false;
            public bool AppUpdateKnown = false;   // v1.7.73: true once check resolves up-to-date vs update-available
            public bool SourcesChanged = false;
        }

        public static string ConfigPath { get { return Path.Combine(Program.BaseDir, "updater_config.json"); } }

        public static void EnsureConfig()
        {
            if (File.Exists(ConfigPath)) return;
            string body = "{\r\n" +
                "  \"_comment\": \"Optional. manifest_url: URL (or owner/repo) of a sources_manifest.json that can update the GitHub repos in installed_versions.json. self_update_repo: GitHub owner/repo whose latest release is compared with this app's version. Leave blank to disable.\",\r\n" +
                "  \"manifest_url\": \"\",\r\n" +
                "  \"self_update_repo\": \"\"\r\n" +
                "}\r\n";
            File.WriteAllText(ConfigPath, body, new UTF8Encoding(false));
        }

        static string JsonString(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value.Replace("\\/", "/").Trim() : "";
        }

        public static Config LoadConfig()
        {
            var c = new Config();
            try
            {
                EnsureConfig();
                string json = File.ReadAllText(ConfigPath);
                c.ManifestUrl = JsonString(json, "manifest_url");
                c.SelfUpdateRepo = JsonString(json, "self_update_repo");
            }
            catch { }
            return c;
        }

        static string HttpGet(string url)
        {
            if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                return File.ReadAllText(new Uri(url).LocalPath, Encoding.UTF8);
            if (File.Exists(url)) return File.ReadAllText(url, Encoding.UTF8);
            if (GitHubApiCacheV169.IsGitHubApi(url)) return GitHubApiCacheV169.GetString(url);   // v1.6.9: ETag / 304 + cached fallback on rate limit
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchAutoUpdater/" + AppVersion;
            req.Accept = "application/vnd.github+json, application/json, text/plain, */*";
            req.Timeout = 15000;
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static string LatestTagFromRedirect(string repo, out string url)
        {
            url = "https://github.com/" + repo + "/releases/latest";
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchAutoUpdater/" + AppVersion;
                req.AllowAutoRedirect = false;
                req.Timeout = 15000;
                string loc = null;
                try { using (var r = req.GetResponse()) loc = r.Headers["Location"]; }
                catch (WebException we) { if (we.Response != null) { loc = we.Response.Headers["Location"]; we.Response.Close(); } }
                if (string.IsNullOrEmpty(loc)) return "";
                int ti = loc.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                if (ti < 0) return "";
                string tag = Uri.UnescapeDataString(loc.Substring(ti + "/releases/tag/".Length)).Trim('/');
                if (loc.StartsWith("http")) url = loc;
                return tag;
            }
            catch { return ""; }
        }

        static bool IsRepoSlug(string s)
        {
            return Regex.IsMatch(s ?? "", @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$");
        }

        // Accepts a full URL or "owner/repo" (GitHub repo -> sources_manifest.json on main, then master).
        static List<string> ManifestCandidates(string v)
        {
            var list = new List<string>();
            if (v.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || v.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var gh = Regex.Match(v, @"^https?://github\.com/([^/]+)/([^/#?]+)/?$", RegexOptions.IgnoreCase);
                if (gh.Success) v = gh.Groups[1].Value + "/" + gh.Groups[2].Value.Replace(".git", "");
                else { list.Add(v); return list; }
            }
            if (IsRepoSlug(v))
            {
                list.Add("https://raw.githubusercontent.com/" + v + "/main/sources_manifest.json");
                list.Add("https://raw.githubusercontent.com/" + v + "/master/sources_manifest.json");
            }
            else list.Add(v);
            return list;
        }

        static string RepoFromValue(string v)
        {
            var gh = Regex.Match(v ?? "", @"github\.com/([^/]+)/([^/#?]+)", RegexOptions.IgnoreCase);
            if (gh.Success) return gh.Groups[1].Value + "/" + gh.Groups[2].Value.Replace(".git", "");
            return (v ?? "").Trim();
        }

        // Extracts top-level {...} objects inside the "components" array of a JSON document.
        static List<string> ComponentObjects(string json)
        {
            var objs = new List<string>();
            int idx = json.IndexOf("\"components\"", StringComparison.Ordinal);
            if (idx < 0) return objs;
            int start = json.IndexOf('[', idx);
            if (start < 0) return objs;
            int depth = 0, objStart = -1; bool inStr = false;
            for (int i = start + 1; i < json.Length; i++)
            {
                char ch = json[i];
                if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
                if (ch == '"') { inStr = true; continue; }
                if (ch == '{') { if (depth == 0) objStart = i; depth++; }
                else if (ch == '}') { depth--; if (depth == 0 && objStart >= 0) { objs.Add(json.Substring(objStart, i - objStart + 1)); objStart = -1; } }
                else if (ch == ']' && depth == 0) break;
            }
            return objs;
        }

        static string NormName(string n)
        {
            n = (n ?? "").Trim().ToLowerInvariant().Replace("\u00e8", "e");
            if (n == "hekate / nyx") n = "hekate";
            return n;
        }

        static string JsonEscape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        // Applies repo changes from the manifest to installed_versions.json (text-level edit that keeps all other fields).
        static int ApplyManifest(string manifestJson, Result res)
        {
            string path = Path.Combine(Program.BaseDir, "installed_versions.json");
            string installed = File.ReadAllText(path);
            var localObjs = ComponentObjects(installed);
            var manifestObjs = ComponentObjects(manifestJson);
            if (manifestObjs.Count == 0) { res.Log.Add("Sources manifest: no components list found; nothing changed."); return 0; }
            int changes = 0;
            string updated = installed;
            var localNames = new List<string>();
            foreach (var lo in localObjs) localNames.Add(NormName(JsonString(lo, "name")));

            foreach (var mo in manifestObjs)
            {
                string mName = JsonString(mo, "name");
                if (mName.Length == 0) continue;
                bool hasRepo = Regex.IsMatch(mo, "\"repo\"\\s*:");
                string mRepo = RepoFromValue(JsonString(mo, "repo"));
                int li = localNames.IndexOf(NormName(mName));
                if (li >= 0)
                {
                    if (!hasRepo) continue;
                    string lo = localObjs[li];
                    string curRepo = JsonString(lo, "repo");
                    if (string.Equals(curRepo, mRepo, StringComparison.OrdinalIgnoreCase)) continue;
                    string newLo = Regex.Replace(lo, "(\"repo\"\\s*:\\s*)\"(?:[^\"\\\\]|\\\\.)*\"", m1 => m1.Groups[1].Value + "\"" + JsonEscape(mRepo) + "\"", RegexOptions.None);
                    if (!Regex.IsMatch(lo, "\"repo\"\\s*:"))
                        newLo = lo.TrimEnd().TrimEnd('}').TrimEnd() + ", \"repo\": \"" + JsonEscape(mRepo) + "\" }";
                    if (newLo != lo && updated.Contains(lo)) { updated = updated.Replace(lo, newLo); changes++; }
                    res.Log.Add("Sources manifest: " + mName + " repo " + (curRepo.Length == 0 ? "(none)" : curRepo) + " -> " + (mRepo.Length == 0 ? "(none)" : mRepo));
                }
                else
                {
                    // New component: add it with installed=unknown so it shows up in the check.
                    string cat = JsonString(mo, "category"); if (cat.Length == 0) cat = "Plugin - Wi-Fi Push";
                    string inst = JsonString(mo, "installed"); if (inst.Length == 0) inst = "unknown";
                    string entry = "{ \"name\": \"" + JsonEscape(mName) + "\", \"category\": \"" + JsonEscape(cat) + "\", \"installed\": \"" + JsonEscape(inst) +
                                   "\", \"repo\": \"" + JsonEscape(mRepo) + "\", \"file\": \"" + JsonEscape(JsonString(mo, "file")) + "\", \"remote_dir\": \"" + JsonEscape(JsonString(mo, "remote_dir")) +
                                   "\", \"note\": \"added from remote sources manifest\" }";
                    int arr = updated.IndexOf("\"components\"", StringComparison.Ordinal);
                    int close = updated.LastIndexOf(']');
                    if (arr >= 0 && close > arr)
                    {
                        string before = updated.Substring(0, close).TrimEnd();
                        string sep = before.EndsWith("}") ? "," : "";
                        updated = before + sep + "\r\n    " + entry + "\r\n" + updated.Substring(close);
                        changes++;
                        res.Log.Add("Sources manifest: added new component " + mName + " (" + (mRepo.Length == 0 ? "no repo" : mRepo) + ")");
                    }
                }
            }
            if (changes > 0)
            {
                string bak = Path.Combine(Program.BaseDir, "installed_versions.json.bak");
                File.Copy(path, bak, true);
                File.WriteAllText(path, updated, new UTF8Encoding(false));
                res.Log.Add("Sources manifest: " + changes + " change(s) applied to installed_versions.json (backup: installed_versions.json.bak).");
            }
            return changes;
        }

        static int[] ParseVer(string v)
        {
            var m = Regex.Match(v ?? "", @"(\d+(?:\.\d+)*)");
            if (!m.Success) return null;
            var parts = m.Groups[1].Value.Split('.');
            var r = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++) int.TryParse(parts[i], out r[i]);
            return r;
        }

        static int CompareVer(string a, string b)
        {
            var pa = ParseVer(a); var pb = ParseVer(b);
            if (pa == null || pb == null) return 0;
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                int x = i < pa.Length ? pa[i] : 0, y = i < pb.Length ? pb[i] : 0;
                if (x != y) return x < y ? -1 : 1;
            }
            return 0;
        }

        public static Result Run()
        {
            var res = new Result();
            var cfg = LoadConfig();

            if (cfg.ManifestUrl.Length == 0)
            {
                res.Log.Add("Remote sources manifest: not configured (manifest_url is blank in updater_config.json) — using local installed_versions.json.");
            }
            else
            {
                string json = null, used = null, lastErr = null;
                foreach (var url in ManifestCandidates(cfg.ManifestUrl))
                {
                    try { json = HttpGet(url); used = url; break; }
                    catch (Exception ex) { lastErr = ex.Message; }
                }
                if (json == null)
                {
                    res.Log.Add("Remote sources manifest: could not fetch " + cfg.ManifestUrl + " (" + lastErr + ") — keeping local sources.");
                    res.SourcesText = "Sources: local catalog (remote manifest unreachable)";
                }
                else
                {
                    try
                    {
                        int n = ApplyManifest(json, res);
                        if (File.Exists(Catalog.Path_)) n += CatalogSync.Apply(json, res.Log);
                        res.SourcesChanged = n > 0;
                        res.Log.Add("Remote sources manifest: fetched " + used + (n == 0 ? " — sources already match." : ""));
                        res.SourcesText = n == 0 ? "Sources: remote manifest (up to date)" : "Sources: remote manifest, " + n + " update(s) applied";
                    }
                    catch (Exception ex)
                    {
                        res.Log.Add("Remote sources manifest: could not apply (" + ex.Message + ") — keeping local sources.");
                        res.SourcesText = "Sources: local catalog (remote manifest error)";
                    }
                }
            }

            string effectiveSelfRepo = ResolveSelfUpdateRepoV1513(cfg.SelfUpdateRepo);
            {
                string repo = RepoFromValue(effectiveSelfRepo);
                if (!IsRepoSlug(repo))
                {
                    res.Log.Add("App self-update: '" + cfg.SelfUpdateRepo + "' is not a GitHub owner/repo — skipped.");
                    res.AppText = "App version: v" + AppVersion + " (self-update repo invalid)";
                }
                else
                {
                    try
                    {
                        string tag = "", url = "";
                        string apiError = null;
                        try
                        {
                            string rel = HttpGet("https://api.github.com/repos/" + repo + "/releases/latest");
                            tag = JsonString(rel, "tag_name");
                            url = JsonString(rel, "html_url");
                        }
                        catch (Exception exApi) { apiError = exApi.Message; }
                        if (tag.Length == 0)
                        {
                            // v1.2.1: API unavailable or rate-limited (HTTP 403) — fall back to the public
                            // releases/latest redirect (Location ends in /releases/tag/<tag>), which is not rate-limited.
                            tag = LatestTagFromRedirect(repo, out url);
                            if (tag.Length > 0 && apiError != null)
                                res.Log.Add("App self-update: GitHub API unavailable (" + apiError + ") — used the public releases page instead.");
                        }
                        if (tag.Length == 0)
                            throw new Exception(apiError ?? "latest release tag not found");
                        // Update only when the latest release is strictly newer (numeric comparison);
                        // a local build newer than the latest published release is "up to date".
                        if (CompareVer(tag, AppVersion) > 0)
                        {
                            res.AppUpdateAvailable = true; res.AppUpdateKnown = true;
                            res.AppText = "App version: v" + AppVersion + " (update " + tag + " available)";
                            res.Log.Add("App self-update: newer Switch Mods Auto-Updater release " + tag + " is available (installed v" + AppVersion + "). " + url);
                        }
                        else
                        {
                            res.AppUpdateKnown = true;
                            res.AppText = "App version: v" + AppVersion + " (up to date)";
                            res.Log.Add("App self-update: v" + AppVersion + " is up to date (latest release " + tag + ").");
                        }
                    }
                    catch (Exception ex)
                    {
                        res.Log.Add("App self-update: check failed (" + ex.Message + ").");
                        res.AppText = "App version: v" + AppVersion + " (update check failed)";
                    }
                }
            }
            return res;
        }
    }

    public partial class MainWindow : Window
    {
        static MainWindow()
        {
            Bg.Freeze();
            Panel.Freeze();
            Panel2.Freeze();
            Fg.Freeze();
            Muted.Freeze();
            Green.Freeze();
            Red.Freeze();
            Amber.Freeze();
            Accent.Freeze();
            GallerySelectedCategoryBrush.Freeze(); GallerySelectedCategoryForegroundBrush.Freeze(); GallerySelectedCategoryBorderBrush.Freeze();
            GalleryDefaultCategoryBrush.Freeze(); GalleryDefaultCategoryForegroundBrush.Freeze(); GalleryDefaultCategoryBorderBrush.Freeze();
        }

        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        // v1.7.112: gallery category brushes, blue tint matching the
        // details list category headers (CategoryBulkV1420: bg
        // #2E7DC3FF, border #5F91D2FF, ice-white #EEF7FF title).
        // Default = exactly the details tint; Selected = same hue,
        // stronger alpha so a selected category reads brighter.
        internal static readonly Brush GalleryDefaultCategoryBrush = new SolidColorBrush(Color.FromArgb(0x2E, 0x7D, 0xC3, 0xFF));
        internal static readonly Brush GalleryDefaultCategoryForegroundBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xEE, 0xF7, 0xFF));
        internal static readonly Brush GalleryDefaultCategoryBorderBrush = new SolidColorBrush(Color.FromArgb(0x5F, 0x91, 0xD2, 0xFF));
        internal static readonly Brush GallerySelectedCategoryBrush = new SolidColorBrush(Color.FromArgb(0x59, 0x7D, 0xC3, 0xFF));
        internal static readonly Brush GallerySelectedCategoryForegroundBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
        internal static readonly Brush GallerySelectedCategoryBorderBrush = new SolidColorBrush(Color.FromArgb(0x8F, 0x91, 0xD2, 0xFF));
        // v1.4.11: orange "Link Source" button colours
        internal static readonly Brush LinkSourceOrange = new SolidColorBrush(Color.FromRgb(0xEA, 0x58, 0x0C));
        internal static readonly Brush LinkSourceOrangeBorder = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
        internal static readonly Brush LinkSourceOrangeHover = new SolidColorBrush(Color.FromRgb(0xF9, 0x73, 0x16));

        public enum AppPage { Switch, Smash }
        AppPage activePage = AppPage.Switch;
        readonly bool isTestMode = false;
        TextBlock titleText;
        Button howToConnectBtn;   // v1.4.8
        Button pageSwitchBtn, appUpdateBtn, checkBtn, scanBtn, stageFwBtn, payloadsBtn, pushLocalPluginBtn, installModFromLinkBtn, checkConflictsBtn, installFromLinkSwitchBtn;
        Button openSdCardBtn;   // v1.4.18
        Border connectBanner;
        TextBlock linkText, hbText, checkedText, pingedText, summaryText, busyText, sourcesText, appUpdateText, scanText;
        StackPanel infoPanelV1752;
        StackPanel infoRow1V1753 = null, infoRow2V1753 = null;   // v1.7.73: retired fixed rows
        WrapPanel infoWrapV1766;
        public TextBlock BusyTextForTestV1752 { get { return busyText; } }
        public StackPanel InfoPanelForTestV1752 { get { return infoPanelV1752; } }
        public StackPanel InfoRow1ForTestV1753 { get { return infoRow1V1753; } }
        public StackPanel InfoRow2ForTestV1753 { get { return infoRow2V1753; } }
        public WrapPanel InfoWrapForTestV1766 { get { return infoWrapV1766; } }
        public TextBlock HbTextForTestV1766 { get { return hbText; } }
        public Button AppUpdateButtonForTestV1766 { get { return appUpdateBtn; } }
        CheckBox autoUpdateOnStartChkV1782;   // v1.7.82
        public CheckBox AutoUpdateOnStartCheckForTestV1782 { get { return autoUpdateOnStartChkV1782; } }
        public TextBlock AppVersionBadgeForTestV1773 { get { return appUpdateText; } }
        public void ApplyAppUpdateResultForTestV1773(RemoteSources.Result rr) { ApplyAppUpdateResultV1773(rr); }
        public TextBlock CheckedTextForTestV1752 { get { return checkedText; } }
        public TextBlock SourcesTextForTestV1752 { get { return sourcesText; } }
        public TextBlock ScanTextForTestV1752 { get { return scanText; } }
        TextBlock fwBadgeText, ssbuBadgeText;
        public static ConsoleVersions LastConsoleVersions;
        ConsoleVersions consoleVersions;
        DataGrid grid;
        readonly List<ComponentRow> allRows = new List<ComponentRow>();
        readonly List<ComponentRow> switchRows = new List<ComponentRow>();
        readonly List<ComponentRow> smashRows = new List<ComponentRow>();
        bool switchScanned = false;
        bool smashScanned = false;
        string sectionFilter = "All";
        public string CurrentHeaderTitle { get { return titleText != null ? titleText.Text : ""; } }
        // v1.3.7 test hooks: layout invariants for the progress strip and table width.
        public void FitColumnsForTest() { FitColumnsToWidth(); }
        public Dock ProgressStripDockForTest { get { return DockPanel.GetDock(progressStrip); } }
        public DataGrid GridForTest { get { return grid; } }
        public FrameworkElement TableBorderForTest { get { return (FrameworkElement)(tableBorderV152 ?? grid.Parent); } }
        public FrameworkElement ProgressStripForTest { get { return progressStrip; } }

        // v1.3.6 test hooks
        public void ApplyStarterCtaForTest(List<string> missing) { if (activePage == AppPage.Smash) smashDetectedCoreCountV169 = -1; ApplyStarterCta(missing); }
        public string PrimaryCtaTextForTest { get { return pushBtn != null ? (pushBtn.Content ?? "").ToString() : ""; } }
        public string ManualPushTextForTest { get { return bundleBtnTop != null ? (bundleBtnTop.Content ?? "").ToString() : ""; } }
        public string ManualPushTipForTest { get { return bundleBtnTop != null ? (bundleBtnTop.ToolTip ?? "").ToString() : ""; } }
        public bool StarterToolbarVisibleForTest { get { return starterEssentialsBtn != null && starterEssentialsBtn.Visibility == Visibility.Visible; } }
        public bool StarterMissingForTest { get { return StarterMissing; } }
        public string ProgressDoneTextForTest { get { return busyText != null ? busyText.Text : ""; } }

        public List<string> FilterPillNamesForTest() { BuildFilterPills(); return filterPills.Select(p => Convert.ToString(p.Tag)).ToList(); }   // v1.4.14
        public void SwitchPageForTest(bool smash) { SwitchPage(smash ? AppPage.Smash : AppPage.Switch, false); }
        public void ShowRowsForTest(List<ComponentRow> rows) { ShowRows(rows); }
        public bool InstallModFromLinkVisibleForTest { get { return installModFromLinkBtn != null && installModFromLinkBtn.Visibility == Visibility.Visible; } }
        public bool CheckConflictsVisibleForTest { get { return checkConflictsBtn != null && checkConflictsBtn.Visibility == Visibility.Visible; } }
        public bool InstallFromLinkSwitchVisibleForTest { get { return installFromLinkSwitchBtn != null && installFromLinkSwitchBtn.Visibility == Visibility.Visible; } }
        WrapPanel filterBar;
        WrapPanel toolbarBarV1424;
        public const double ToolbarRowGapV1424 = 3;   // v2.1.4: tighter gap between wrapped Utilities rows (was 5)   // v1.4.24: very slight vertical gap between wrapped toolbar rows
        void ApplyToolbarRowGapV1424()
        {
            if (toolbarBarV1424 == null) return;
            foreach (FrameworkElement child in toolbarBarV1424.Children)
            {
                child.Margin = new Thickness(child.Margin.Left, child.Margin.Top, child.Margin.Right, ToolbarRowGapV1424);
                var wp = child as Panel;
                if (wp != null) foreach (FrameworkElement inner in wp.Children) inner.Margin = new Thickness(inner.Margin.Left, inner.Margin.Top, inner.Margin.Right, ToolbarRowGapV1424);
            }
        }

        public WrapPanel ToolbarBarForTest { get { return toolbarBarV1424; } }
        readonly List<Border> filterPills = new List<Border>();
        TextBox log;
        TextBlock logToggleText, logSummaryText;
        bool logExpanded = false;
        readonly List<Button> buttons = new List<Button>();
        bool busy = false;
        // v1.3.6: progressive loading state
        System.Threading.CancellationTokenSource scanCts;
        int scanGeneration = 0;
        bool scanLoading = false;
        AppPage scanPage;
        Border progressStrip;
        ProgressBar scanProgress;
        TextBlock progressCounter, progressElapsed;
        DispatcherTimer elapsedTimer;
        System.Diagnostics.Stopwatch scanWatch = new System.Diagnostics.Stopwatch();
        int progDone = 0, progTotal = 0;
        string progPhase = "";
        readonly System.Collections.ObjectModel.ObservableCollection<ComponentRow> viewRows = new System.Collections.ObjectModel.ObservableCollection<ComponentRow>();
        ListCollectionView liveView;
        string liveViewFilter = null;
        AppPage liveViewPage;
        bool liveViewInit = false;
        string lastKnownIp = null;
        bool linkOnline = false;
        string lastFtpEndpoint = "";
        DispatcherTimer hbTimer;
        DispatcherTimer checkRequestTimer;
        bool checkRequestBusy = false;
        bool hbBusy = false;
        string logFile;

        public MainWindow() : this(false) { }

        public MainWindow(bool testMode)
        {
            isTestMode = testMode;
            EnsureWorkspaceSyncHookV2117();
            startupGatePendingV1798 = !testMode && !Program.SelfTestRunV1422;   // v1.7.98: gated from construction until check resolves / 5s timeout (timer armed on Loaded)
            Title = "Switch Mods Auto-Updater";
            MinWidth = 900; MinHeight = 600;
            var wa0 = System.Windows.SystemParameters.WorkArea;
            Width = Math.Min(1400, Math.Max(980, wa0.Width * 0.86));   // v1.7.52: open at ~86% of work area
            Height = Math.Min(860, Math.Max(600, wa0.Height * 0.86));
            // v1.7.52: restore last window dimensions/position when remember-bounds is on.
            if (!testMode && UiPrefsV166.RememberWindowBounds && UiPrefsV166.SavedWindowWidth >= 900 && UiPrefsV166.SavedWindowHeight >= 560)
            {
                Width = Math.Min(UiPrefsV166.SavedWindowWidth, wa0.Width);
                Height = Math.Min(UiPrefsV166.SavedWindowHeight, wa0.Height);
                double sl = UiPrefsV166.SavedWindowLeft, st = UiPrefsV166.SavedWindowTop;
                if (!double.IsNaN(sl) && !double.IsNaN(st) && sl + Width > wa0.Left + 80 && sl < wa0.Right - 80 && st >= wa0.Top - 10 && st < wa0.Bottom - 60)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = Math.Max(wa0.Left, Math.Min(sl, wa0.Right - Width));
                    Top = Math.Max(wa0.Top, Math.Min(st, wa0.Bottom - Height));
                }
            }
            Background = Bg; Foreground = Fg;
            if (WindowStartupLocation != WindowStartupLocation.Manual) WindowStartupLocation = WindowStartupLocation.CenterScreen;   // v1.7.52: keep restored position
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;
            logFile = Path.Combine(Program.BaseDir, "desktop_app.log");
            try
            {
                // Window / taskbar icon = the icon embedded in this exe (/win32icon).
                using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location))
                {
                    if (ico != null)
                        Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                }
            }
            catch { }
            UiThemeV1423.ApplyToWindow(this);   // v1.4.23: global dark disabled-button style + off-screen self-test guard
            BuildUi();
            if (!testMode && !Program.SelfTestRunV1422)
            {
                SourceLinkSnapshotV189.WarmAsync();   // v1.8.9
                Payloads.StartHekateStartupCheckV2226(m => AppendLog(m));   // v2.2.26: background Hekate RCM payload check
                LowPriorityWorkerV189.Start("SuaPlaceholderWarmV189", () => ModThumbnailsV161.SmashBallGreyImageV1794());
                Closed += (s189, e189) => AsyncLogWriterV189.Flush();
            }
            InitArcProfileEarlyV1422();   // v1.4.22: ARCropolis dropdown from local cache immediately, then early config read
            Loaded += (s, e) =>
            {
                if (isTestMode) return;
                // v1.3.6: let the window paint first, then start the launch check (background work starts from there).
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => StartupAfterRender()));
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => CheckMultiSourceTargetsV151(true)));   // v1.5.1
            };
            Loaded += (s, e) => { try { ScheduleSwitchCyberLinesV185(); } catch { } };   // v1.8.5: lazy cyber blue-line pulse (after first frame)
            Loaded += (s, e) => { try { InitTrayV1514(); } catch { } };
            Loaded += (s, e) => { try { InstallBulkLinkAllButtonV2125(); } catch { } };
            Loaded += (s, e) => { if (!isTestMode && !Program.SelfTestRunV1422) { try { LinkProfilesV2200.EnsureBaseline(); } catch { } } };   // v2.2.0: original link profile   // v2.1.25: universal Link Sources for All Mods   // v1.5.14: optional tray mode
            Loaded += (s, e) => { try { StartMoonyModsSiteCheckV171(); } catch { } };   // v1.7.1: background MoonyMods.com live + ownership check
            Loaded += (s, e) => { if (!isTestMode) StartSdDirtyWarningV171(); };   // v1.7.1: SD card dirty-bit warning with Scan and Repair

            hbTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            hbTimer.Tick += (s, e) => RefreshHeartbeatAsync();
            StorageJanitorV2218.Warning += delegate(string w) { try { AppendLog(w); } catch { } };   // v2.2.18: non-blocking low-disk warning
            Loaded += (s, e) => { try { StorageJanitorV2218.StartAtStartup(); } catch { } };   // v2.2.18: background storage retention
            Loaded += (s, e) => { if (!isTestMode && !Program.SelfTestRunV1422) { try { ModMatchDbV2225.StartStartupV2226(this); } catch { } } };   // v2.2.26: mod database refresh + one-time sharing opt-in
            Loaded += (s, e) => RefreshVersionsAsync();
            Loaded += (s, e) => { if (!isTestMode && !Program.SelfTestRunV1422) { ArmStartupUpdateGateV1798(); AppUpdatePopupV1757.StartStartupCheck(this, () => OpenSelfUpdateDialog(), l => AppendLog(l), info => ApplyAppReleaseInfoV1781(info), info => TryAutoUpdateOnStartV1782(info), autoHandled => OnStartupGateResolvedV1798(autoHandled)); } StartAppUpdateInactivityCheckV1781(); };   // v1.7.98: update check first, mods gated up to 5s
            // v1.2.1: keep the window inside the screen work area (small laptop displays).
            SourceInitialized += (s, e) =>
            {
                if (SelfTestWindowGuardV1423.IsActive) return;   // v1.4.23: keep self-test windows off-screen at (-32000, -32000)
                var wa = System.Windows.SystemParameters.WorkArea;
                if (Width > wa.Width) Width = wa.Width;
                if (Height > wa.Height) Height = wa.Height;
                if (Left + Width > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width);
                if (Top + Height > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
            };
            hbTimer.Start();
            // v1.2.0: watch for the overlay's "Request PC Check" flag every 10 s while idle.
            checkRequestTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            checkRequestTimer.Tick += (s, e) => { PollCheckRequestAsync(); PollOverlayInstallRequestAsyncV1513(); };
            checkRequestTimer.Start();
            InitConnMonitorV1438();   // v1.4.38: live background Switch connection / offline monitor
            InitEjectSdV154();        // v1.5.4: "Eject SD" button next to the connection label
            InitGuardsV159();   // v1.5.9: sleep guard + close confirmation while busy
            InitExfatBannerV159();   // v1.5.9
            InitEmulatorModeV200();   // v2.0.0
            // v1.7.52: remember window dimensions (debounced save on resize/move, final save on close).
            if (!testMode)
            {
                var boundsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                boundsTimer.Tick += (s2, e2) => { boundsTimer.Stop(); SaveWindowBoundsV1732(); };
                SizeChanged += (s2, e2) => { boundsTimer.Stop(); boundsTimer.Start(); };
                LocationChanged += (s2, e2) => { boundsTimer.Stop(); boundsTimer.Start(); };
                Closing += (s2, e2) => SaveWindowBoundsV1732();
            }
        }

        // v1.4.23: Instant offline-first hydration from local cache (switch/smash) with "Loading…" on online columns.
        bool HydrateCachedRowsV1423(AppPage targetPage, bool markLoading, string cachePath = null)
        {
            if (isSwitchDisconnectedV152) return false;   // v1.5.10: never fill the offline list area with cached mods
            var pageRows = targetPage == AppPage.Smash ? smashRows : switchRows;
            if (pageRows.Count == 0)
            {
                var cached = ModListCacheV1423.Load(targetPage == AppPage.Smash, cachePath);
                if (cached.Count == 0) return false;
                pageRows.AddRange(cached);
            }
            if (markLoading) ModListCacheV1423.MarkRowsLoading(pageRows);
            if (targetPage == activePage)
            {
                if (!liveViewInit || liveViewPage != activePage || allRows.Count == 0) ShowRows(pageRows);
                else { UpdateSummary(); UpdatePushButton(); }
            }
            return pageRows.Count > 0;
        }

        // v1.7.52: Push Updates dialog row helpers (same buttons as the main list).
        internal ComponentRow RowForPushItemV1735(string name)
        {
            foreach (var r in switchRows) if (r.Component == name) return r;
            foreach (var r in smashRows) if (r.Component == name) return r;
            return null;
        }
        // v1.7.81: every Details button must visibly do something. Details windows are
        // owned by the window the button lives in (Push/kit/Popular dialog), shown
        // modeless and activated — previously they were owned by the main window and
        // could open BEHIND the Push dialog, looking like nothing happened.
        internal static void ShowDetailsWindowV1777(Window origin, Window dlg)
        {
            if (dlg == null) throw new InvalidOperationException("Details window was not created.");
            try { if (origin != null && origin.IsVisible && dlg.Owner != origin) dlg.Owner = origin; } catch { }
            dlg.ShowInTaskbar = false;
            if (!dlg.IsVisible) dlg.Show();
            if (dlg.WindowState == WindowState.Minimized) dlg.WindowState = WindowState.Normal;
            dlg.Activate();
            try { dlg.Topmost = true; dlg.Topmost = false; } catch { }   // bring to front of owner
        }
        internal static void NotifyDetailsErrorV1777(Window origin, string name, Exception ex)
        {
            string msg = "Could not open Details" + (string.IsNullOrEmpty(name) ? "" : " for " + name) + ".\n\n" + (ex == null ? "Unknown error." : ex.Message)
                + "\n\nIf this keeps happening, use the browser icon next to the name to open its source page instead.";
            if (Program.SelfTestRunV1422) { try { File.AppendAllText(Path.Combine(Program.BaseDir ?? ".", "selftest_details_error.log"), msg + "\r\n"); } catch { } return; }   // v2.1.13: never block a self-test on a modal
            try { MessageBox.Show(origin, msg, "Details", MessageBoxButton.OK, MessageBoxImage.Warning); }
            catch { try { MessageBox.Show(msg, "Details", MessageBoxButton.OK, MessageBoxImage.Warning); } catch { } }
        }
        internal void OpenDetailsForRowV1735(ComponentRow rr, bool needsReboot = false, Window origin = null)
        {
            if (rr == null) { NotifyDetailsErrorV1777(origin ?? this, "", new InvalidOperationException("No mod row is attached to this Details button.")); return; }
            try
            {
                string banner = needsReboot ? "⚠ Needs a Switch reboot afterwards to take effect." : null;   // v1.7.52
                if (SwitchModDetailsV171.ShowDetails(rr)) OpenSwitchModDetailsV171(rr, banner, origin);
                else if (!rr.IsCosmeticMod && PluginDetailsLoaderV171.IsSkylinePluginRow(rr)) OpenPluginDetailsV171(rr, banner, origin);
                else OpenSmashModDetailsV170(rr, null, banner, origin);
            }
            catch (Exception ex) { AppendLog("Could not open Details for " + rr.Component + ": " + ex.Message); NotifyDetailsErrorV1777(origin ?? this, rr.Component, ex); }
        }

        // v1.7.52: orange banner across the top of a details window.
        internal static void PrependBannerV1739(Window w, string text)
        {
            if (w == null || string.IsNullOrEmpty(text)) return;
            var old = w.Content as UIElement; if (old == null) return;
            var dock = new DockPanel();
            var banner = new TextBlock { Text = text, Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0x92, 0x3C)), FontWeight = FontWeights.Bold, FontSize = 13, Margin = new Thickness(12, 8, 12, 4), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(banner, Dock.Top);
            dock.Children.Add(banner); dock.Children.Add(old);
            w.Content = dock;
        }

        // v1.7.52: modeless show with focus-existing dedupe by type+title.
        internal void ShowModelessV1736(Window w)
        {
            if (Application.Current != null)   // v2.1.13: self-tests run without an Application; still show the window
                foreach (Window open in Application.Current.Windows)
                    if (open != w && open.GetType() == w.GetType() && open.Title == w.Title && open.IsVisible) { open.Activate(); return; }
            w.Show();
        }

        void SaveWindowBoundsV1732()
        {
            try
            {
                if (isTestMode || !UiPrefsV166.RememberWindowBounds || WindowState != WindowState.Normal) return;
                if (ActualWidth >= 900 && ActualHeight >= 560)
                {
                    UiPrefsV166.SavedWindowWidth = ActualWidth;
                    UiPrefsV166.SavedWindowHeight = ActualHeight;
                    UiPrefsV166.SavedWindowLeft = Left;
                    UiPrefsV166.SavedWindowTop = Top;
                }
            }
            catch { }
        }

        void StartupAfterRender()
        {
            if (startupGatePendingV1798) { startupAfterRenderDeferredV1798 = true; return; }   // v1.7.98
            if (isTestMode) return;
            LoadStatusFileIntoHeader();
            AppendLog("Switch Mods Auto-Updater v" + RemoteSources.AppVersion + " started. Folder: " + Program.BaseDir);
            try { RemoteSources.EnsureConfig(); } catch { }
            HydrateCachedRowsV1423(activePage, true);
            RunCheckWithRemoteSources("Launch: Check for Updates", "-Mode Check", false);
        }

        TextBlock MakeText(string t, double size, Brush color, FontWeight? w = null)
        {
            return new TextBlock { Text = t, FontSize = size, Foreground = color, FontWeight = w ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        }

        TextBlock MakeBadge(string t)
        {
            var tb = new TextBlock { Text = t, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center };
            var border = new Border { Child = tb, Background = Panel2, CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 0, 8, 0) };   // v1.7.52 compact
            // The WrapPanel hosts the Border; return the inner TextBlock and keep the Border reachable through Parent.
            badgeBorders.Add(border);
            return tb;
        }
        readonly List<Border> badgeBorders = new List<Border>();

        Button pushBtn;
        Button popularSmashBtn, popularSwitchBtn;   // v1.4.22
        Button pushInsteadBtn;                      // v1.4.22: secondary "Push Updates to Switch" beside the Starter Essentials CTA
        Button bundleBtnTop;            // v1.3.6: "Offline Push" (adapts to Starter Essentials when essentials are missing)

        Button starterEssentialsBtn;
        Border overlayBanner;
        TextBlock overlayBannerText;
        Button overlayBannerBtn;
        bool overlayBannerDismissed = false;
        string overlayBannerMode = "";   // install | update | reboot | ""   (v1.4.9: "reboot" = reboot reminder)
        Button overlayBannerX;   // v1.4.9
        public string OverlayBannerModeForTest { get { return overlayBanner != null && overlayBanner.Visibility == Visibility.Visible ? overlayBannerMode : ""; } }
        public string OverlayBannerButtonTextForTest { get { return overlayBannerBtn != null ? (overlayBannerBtn.Content as string ?? "") : ""; } }   // v1.4.9
        public bool OverlayBannerButtonVisibleForTest { get { return overlayBannerBtn != null && overlayBannerBtn.Visibility == Visibility.Visible; } }
        public void EvaluateOverlayBannerForTest(List<ComponentRow> rows) { switchRows.Clear(); switchRows.AddRange(rows); UpdateOverlayBanner(true); }

        static Style buttonCornerStyleV189;
        Button MakeButton(string label, bool primary, RoutedEventHandler onClick)
        {
            var b = new Button
            {
                Content = label, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(13, 3, 13, 3),   // v2.1.4: slightly tighter Utilities buttons (was 13,5,13,5)
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            if (buttonCornerStyleV189 == null)
            {
                buttonCornerStyleV189 = new Style(typeof(Border));
                buttonCornerStyleV189.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
                buttonCornerStyleV189.Seal();
            }
            b.Resources.Add(typeof(Border), buttonCornerStyleV189);   // v1.8.9: shared sealed style
            b.Click += onClick;
            buttons.Add(b);
            return b;
        }

        // v1.3.9: original trademark-safe 16x16 vector icons for the page-switcher button.
        static System.Windows.Shapes.Path IconPath(string data, string fill, string stroke = null, double thickness = 1)
        {
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Fill = fill == null ? null : (Brush)new BrushConverter().ConvertFromString(fill) };
            if (stroke != null) { p.Stroke = (Brush)new BrushConverter().ConvertFromString(stroke); p.StrokeThickness = thickness; p.StrokeLineJoin = PenLineJoin.Round; p.StrokeStartLineCap = PenLineCap.Round; p.StrokeEndLineCap = PenLineCap.Round; }
            return p;
        }

        // v1.5.13: Switch Mods page icon matches the embedded SwitchModsAutoUpdater.exe icon.
        static System.Windows.Media.Imaging.BitmapSource cachedSwitchExeIconV1513;

        public static System.Windows.Media.Imaging.BitmapSource GetSwitchExeIconSourceForTestV1513()
        {
            return GetSwitchExeIconSourceV1513();
        }

        static System.Windows.Media.Imaging.BitmapSource GetSwitchExeIconSourceV1513()
        {
            if (cachedSwitchExeIconV1513 != null) return cachedSwitchExeIconV1513;
            try
            {
                string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath))
                    {
                        if (ico != null)
                        {
                            var bmp = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                                ico.Handle,
                                Int32Rect.Empty,
                                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                            bmp.Freeze();
                            cachedSwitchExeIconV1513 = bmp;
                            return cachedSwitchExeIconV1513;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        static FrameworkElement MakeHandheldIcon(double size = 16)
        {
            var src = GetSwitchExeIconSourceV1513();
            if (src != null)
            {
                var img = new System.Windows.Controls.Image
                {
                    Source = src,
                    Width = size,
                    Height = size,
                    Stretch = Stretch.Uniform,
                    SnapsToDevicePixels = true
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                return new Viewbox
                {
                    Width = size,
                    Height = size,
                    Child = img,
                    Stretch = Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Center,
                    SnapsToDevicePixels = true
                };
            }
            var c = new Canvas { Width = 16, Height = 16 };
            c.Children.Add(IconPath("M2.5,2 L5,2 L5,14 L2.5,14 Q1,14 1,12.5 L1,3.5 Q1,2 2.5,2 Z", "#2FB6F0"));
            c.Children.Add(IconPath("M11,2 L13.5,2 Q15,2 15,3.5 L15,12.5 Q15,14 13.5,14 L11,14 Z", "#FF6B6B"));
            c.Children.Add(IconPath("M5,2.5 L11,2.5 L11,13.5 L5,13.5 Z", "#0E1117", "#8A93A8", 0.8));
            c.Children.Add(IconPath("M6,3.8 L10,3.8 L10,12.2 L6,12.2 Z", "#1E2A3F"));
            c.Children.Add(new System.Windows.Shapes.Ellipse { Width = 1.8, Height = 1.8, Fill = (Brush)new BrushConverter().ConvertFromString("#D6F3FF"), Margin = new Thickness(1.9, 5, 0, 0) });
            c.Children.Add(new System.Windows.Shapes.Ellipse { Width = 1.8, Height = 1.8, Fill = (Brush)new BrushConverter().ConvertFromString("#FFE1E1"), Margin = new Thickness(12.3, 8.6, 0, 0) });
            return new Viewbox { Width = size, Height = size, Child = c, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
        }

        // v1.4.7: flat Smash cross-circle logo — white circle cut by an off-center thick vertical bar on the left
        // and a thinner horizontal bar below center (transparent cuts show the button background).
        static FrameworkElement MakeImpactSparkIcon(double size = 16)
        {
            var circle = new EllipseGeometry(new Point(8, 8), 7.5, 7.5);
            var vbar = new RectangleGeometry(new Rect(4.1, 0, 2.3, 16));
            var hbar = new RectangleGeometry(new Rect(0, 9.3, 16, 1.5));
            Geometry g = new CombinedGeometry(GeometryCombineMode.Exclude, circle, vbar);
            g = new CombinedGeometry(GeometryCombineMode.Exclude, g, hbar);
            g.Freeze();
            var path = new System.Windows.Shapes.Path { Data = g, Fill = Brushes.White, Width = 16, Height = 16, Stretch = Stretch.None, SnapsToDevicePixels = true };
            var vb = new Viewbox { Width = size, Height = size, Child = path, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
            return vb;
        }

        // v1.7.99 (Eric): larger, more prominent page-switcher arrow.
        // Thick drawn arrow 24x16 - same height as the 16px page icon,
        // so it fits the button with no height/size changes elsewhere
        // (the old 12px text glyph was barely visible).
        static FrameworkElement MakePageSwitchArrowV1799(bool right)
        {
            var pts = right
                ? new[] { new Point(0, 5.5), new Point(13, 5.5), new Point(13, 0), new Point(24, 8), new Point(13, 16), new Point(13, 10.5), new Point(0, 10.5) }
                : new[] { new Point(24, 5.5), new Point(11, 5.5), new Point(11, 0), new Point(0, 8), new Point(11, 16), new Point(11, 10.5), new Point(24, 10.5) };
            var fig = new PathFigure { StartPoint = pts[0], IsClosed = true };
            for (int i = 1; i < pts.Length; i++) fig.Segments.Add(new LineSegment(pts[i], true));
            var geo = new PathGeometry(); geo.Figures.Add(fig); geo.Freeze();
            return new System.Windows.Shapes.Path
            {
                Data = geo, Fill = Brushes.White, Width = 24, Height = 16,
                Stretch = Stretch.None, SnapsToDevicePixels = true,
                VerticalAlignment = VerticalAlignment.Center, Tag = "PageSwitchArrowV1799"
            };
        }

        // Button label shows the page it switches TO: on the Switch page -> Smash icon + "Smash Mods" + arrow.
        object MakePageSwitchContent(bool currentlySmash)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            FrameworkElement icon;
            string text;
            if (currentlySmash)
            {
                icon = MakeHandheldIcon(); text = EmulatorModeV200.On ? "Switch to Emulator Mods" : "Switch to Switch Mods";
                var arrowL = MakePageSwitchArrowV1799(false); arrowL.Margin = new Thickness(0, 0, 6, 0);
                sp.Children.Add(arrowL);
            }
            else { icon = MakeImpactSparkIcon(); text = "Switch to Smash Mods"; }
            icon.Margin = new Thickness(0, 0, 6, 0);
            sp.Children.Add(icon);
            // v1.7.106/v1.7.116 (Eric): page-switcher text much bolder (Black), with no size or
            // position change for other content. Bold glyphs are wider, so
            // the button's horizontal padding is trimmed by exactly half
            // the measured bold-vs-normal width gain on each side - the
            // button's total width (and everything beside it) stays put.
            // Font size, margin, vertical padding and the arrow/icon are
            // unchanged.
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Black, Tag = "PageSwitchLabelV17106" });
            if (pageSwitchBtn != null)
            {
                pageSwitchBtn.FontWeight = FontWeights.Black;
                double gain = PageSwitchTextWidthV17106(text, pageSwitchBtn.FontFamily, pageSwitchBtn.FontSize, FontWeights.Black)
                    - PageSwitchTextWidthV17106(text, pageSwitchBtn.FontFamily, pageSwitchBtn.FontSize, FontWeights.Normal);
                double pad = Math.Max(4, 12 - gain / 2);
                pageSwitchBtn.Padding = new Thickness(pad, 4, pad, 4);
            }
            if (!currentlySmash)
            {
                var arrowR = MakePageSwitchArrowV1799(true); arrowR.Margin = new Thickness(6, 0, 0, 0);
                sp.Children.Add(arrowR);
            }
            return sp;
        }

        // v1.7.106: measured text width for the bold-label padding trim above.
        static double PageSwitchTextWidthV17106(string text, FontFamily family, double size, FontWeight weight)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.White, 1.0);
            return ft.WidthIncludingTrailingWhitespace;
        }

        public string PageSwitchLabelForTest
        {
            get
            {
                var sp = pageSwitchBtn != null ? pageSwitchBtn.Content as StackPanel : null;
                if (sp == null) return pageSwitchBtn == null ? "" : Convert.ToString(pageSwitchBtn.Content);
                var parts = new List<string>();
                int icons = 0;
                foreach (var ch in sp.Children) { var tb = ch as TextBlock; if (tb != null) parts.Add(tb.Text); else if (ch is Viewbox) icons++; }
                return string.Join(" ", parts.ToArray()) + " [icons=" + icons + "]";
            }
        }

        // ---------------- v1.3.9: page-specific background artwork (embedded resources) ----------------
        Image pageBgImage;
        BitmapSource bgSwitchMods, bgSmashMods;
        string activeBgName = "";
        static readonly Brush TableBg = FrozenBrush(95, 13, 18, 28);       // v1.4.23: another ~10% more transparent (alpha 120 -> 95)
        static readonly Brush TableRowBg = FrozenBrush(65, 13, 18, 28);    // v1.4.23: ~10% more transparent row background (alpha 90 -> 65)
        static readonly Brush TableAltBg = FrozenBrush(52, 16, 22, 34);    // v1.4.23: lighter alternating row stripe (alpha 90 -> 52)

        // v1.4.7: translucent dark-glass surfaces so the page artwork shows through.
        static readonly Brush GlassPanel = FrozenBrush(145, 13, 18, 28);
        static readonly Brush GlassPill = FrozenBrush(120, 22, 28, 42);
        static readonly Brush GlassText = FrozenBrush(0xFF, 0xF1, 0xF5, 0xF9);
        static Brush FrozenBrush(byte a, byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromArgb(a, r, g, b)); br.Freeze(); return br; }

        // Loads an embedded JPEG resource into a frozen BitmapImage; returns null (solid dark fallback) if missing or invalid.
        public static BitmapSource LoadEmbeddedImage(string name)
        {
            try
            {
                using (var src = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (src == null) return null;
                    var ms = new MemoryStream();
                    src.CopyTo(ms);
                    ms.Position = 0;
                    var bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = ms;
                    bi.EndInit();
                    bi.Freeze();
                    return bi.PixelWidth > 0 ? bi : null;
                }
            }
            catch { return null; }
        }

        void ApplyPageBackground()
        {
            if (pageBgImage == null) return;
            bool smash = activePage == AppPage.Smash;
            if (smash && bgSmashMods == null) bgSmashMods = LoadEmbeddedImage("bg_smash_mods.jpg");   // v1.8.5: decoded on first Smash page visit
            pageBgImage.Source = smash ? bgSmashMods : bgSwitchMods;
            activeBgName = pageBgImage.Source == null ? "" : (smash ? "bg_smash_mods.jpg" : "bg_switch_mods.jpg");
        }

        public string ActiveBackgroundForTest { get { return activeBgName; } }
        public BitmapSource SwitchBackgroundForTest { get { return bgSwitchMods; } }
        public BitmapSource SmashBackgroundForTest { get { if (bgSmashMods == null) bgSmashMods = LoadEmbeddedImage("bg_smash_mods.jpg"); return bgSmashMods; } }
        public Image PageBackgroundImageForTest { get { return pageBgImage; } }

        void BuildUi()
        {
            var root = new DockPanel { Margin = new Thickness(10, 8, 10, 8) };
            // v1.3.9: page background layers (base dark colour, faint embedded artwork, then the existing content).
            var bgBase = new Border { Background = FrozenBrush(0xFF, 0x14, 0x17, 0x1F) };
            pageBgImage = new Image { Stretch = Stretch.UniformToFill, IsHitTestVisible = false, Opacity = 0.38 };   // v1.4.7: brighter artwork behind the translucent dark-glass UI
            RenderOptions.SetBitmapScalingMode(pageBgImage, BitmapScalingMode.LowQuality);   // v1.3.11: cheaper scaling
            var bgCache = new BitmapCache { RenderAtScale = 1.0 }; bgCache.Freeze();
            pageBgImage.CacheMode = bgCache;   // v1.3.11: cache the faint artwork so scrolling/resizing doesn't re-render it
            bgSwitchMods = LoadEmbeddedImage("bg_switch_mods.jpg");
            // v1.8.5: the Smash artwork is decoded lazily on the first Smash page visit (faster startup).

            // Header (v1.2.1 compact): title on the left, connection + status info spread across the right side.
            var header = new Border { Background = GlassPanel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 1, 12, 0), Margin = new Thickness(0, 0, 0, 4) };   // v1.5.6: slightly tighter vertical padding keeps the header compact with the connection row
            // v1.4.7: Grid — left column (title + page switcher) is Auto-sized and never squeezed; the status info takes the rest and wraps.
            var hs = new Grid();
            hs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 16, 0) };   // v1.7.81: title/icon/switcher/How to Connect aligned with connection status row
            titleText = MakeText("Switch Mods Auto-Updater", 18, Fg, FontWeights.Bold);
            titleRow.Children.Add(BuildTitleIconV1429(activePage == AppPage.Smash));   // v1.4.29: larger page icon left of the title
            titleRow.Children.Add(titleText);
            pageSwitchBtn = MakeButton("", false, (s, e) => SwitchPage(activePage == AppPage.Switch ? AppPage.Smash : AppPage.Switch, true));
            pageSwitchBtn.Background = new SolidColorBrush(Color.FromRgb(0x5B, 0x4C, 0xE8));
            pageSwitchBtn.Margin = new Thickness(12, 0, 0, 0);
            pageSwitchBtn.Padding = new Thickness(12, 4, 12, 4);
            pageSwitchBtn.FontSize = 12;
            pageSwitchBtn.ToolTip = "Switch between the main Switch Mods Auto-Updater page and the dedicated Smash Mods Auto-Updater page (plugins, Smash data, and /ultimate/mods/ cosmetic mods).";
            // v1.4.7: the label used to be filled in only by SwitchPage(), so on the startup Switch Mods page the button
            // stayed an empty ~24px blue box. Always give it its icon + full "Switch to …" label, and never let it shrink.
            pageSwitchBtn.Content = MakePageSwitchContent(activePage == AppPage.Smash);
            ApplyPageSwitchStyleV214(activePage == AppPage.Smash);   // v2.1.4 (Eric): white "Switch to Smash Mods" button
            pageSwitchBtn.HorizontalAlignment = HorizontalAlignment.Left;
            pageSwitchBtn.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(pageSwitchBtn);
            // v1.4.8: "How to Connect?" sits directly to the right of the page switcher (moved from the toolbar).
            howToConnectBtn = MakeButton("How to Connect?", false, (s, e) => OpenConnectGuide());
            howToConnectBtn.Margin = new Thickness(8, 0, 0, 0);
            howToConnectBtn.FontSize = 12;
            howToConnectBtn.Padding = new Thickness(12, 4, 12, 4);
            howToConnectBtn.VerticalAlignment = VerticalAlignment.Center;
            howToConnectBtn.ToolTip = "How to connect your Switch over Wi-Fi FTP (ftpsrv) or via SD card.";
            titleRow.Children.Add(howToConnectBtn);
            // v1.2.3: big "Push Updates to Switch" button directly under the title, with the smaller
            // "Offline Push" button beside it (moved up from the Live Log bar).
            var leftCol = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 16, 0) };   // v1.7.81: top-aligned with bullet connection status (was Center, sat lower than right column)
            headerLeftColV1779 = leftCol;
            titleRow.Margin = new Thickness(0);
            // v1.7.83: Eric: title/icon (both pages)/page switcher/How to Connect up a little
            // more. RenderTransform (not negative margin) so only the title row moves — the
            // push row below and header height are unchanged.
            titleRow.RenderTransform = new TranslateTransform(0, -2);   // v1.7.92: -5 was slightly too high (Eric), eased to -2
            leftCol.Children.Add(titleRow);
            var pushRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };   // v1.7.52 compact header
            pushBtn = MakeButton("Push Updates to Switch", true, (s, e) => OnPrimaryCtaClick());
            pushBtn.FontSize = 15;
            pushBtn.FontWeight = FontWeights.Bold;
            pushBtn.Padding = new Thickness(20, 8, 20, 8);
            pushBtn.Margin = new Thickness(0, 0, 8, 0);
            pushBtn.VerticalAlignment = VerticalAlignment.Stretch;
            pushBtn.ToolTip = "Download every row marked \"Update available\" and push it to the Switch over Wi-Fi FTP (or to a plugged-in SD card), after a confirmation and the Smash heartbeat guard.";
            pushRow.Children.Add(pushBtn);
            // v1.4.22: when the primary CTA offers Starter Essentials, a small secondary button still opens Push Updates to Switch.
            pushInsteadBtn = MakeButton("Push Updates to Switch", false, (s, e) => { if (!busy) OpenPushDialog(); });
            pushInsteadBtn.FontSize = 11;
            pushInsteadBtn.Padding = new Thickness(9, 3, 9, 3);
            pushInsteadBtn.Margin = new Thickness(0, 0, 8, 0);
            pushInsteadBtn.VerticalAlignment = VerticalAlignment.Center;
            pushInsteadBtn.Visibility = Visibility.Collapsed;
            pushInsteadBtn.ToolTip = "Push Updates to Switch even though some Starter Essentials are missing: download every row marked Update available and push it to the Switch.";
            pushRow.Children.Add(pushInsteadBtn);
            // v1.5.0: compact vertical stack to the right of Push Updates to Switch — Offline Push on top, Start from Unmodded directly below it.
            // Keeps the top header at its original compact height while keeping Push Updates to Switch big.
            var sideBtnCol = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0) };   // v1.7.52: top-aligned with eject button
            bundleBtnTop = MakeButton("Offline Push", false, (s, e) => OnManualPushClick());
            bundleBtnTop.FontSize = 11;
            bundleBtnTop.Padding = new Thickness(9, 2, 9, 2);
            bundleBtnTop.Margin = new Thickness(0);
            bundleBtnTop.HorizontalAlignment = HorizontalAlignment.Stretch;
            // v1.5.8: darker blue so Offline Push reads as deeper than the brighter blue Push Updates to Switch.
            bundleBtnTop.Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x4D, 0x8C));
            bundleBtnTop.Foreground = Brushes.White;
            bundleBtnTop.ToolTip = "Offline Push: save the latest files to a ready-to-copy SD card folder on this PC, or push them directly to a Switch SD card via USB / card reader.";
            sideBtnCol.Children.Add(bundleBtnTop);
            sideBtnCol.Children.Add(BuildStartUnmoddedButton());
            sideBtnCol.SizeChanged += (s, e) => CapHeaderStatusWidthV1437();
            pushRow.Children.Add(sideBtnCol);
            InitSmasherEssentialsKitV169(pushRow, sideBtnCol);   // Smasher Essentials Kit: fixed-width CTA host
            // v1.5.1: the green loading / status text ("Loaded 45 items in 9.8s", busy notes) used to sit to the RIGHT of the
            // Offline Push + Start from Unmodded stack, where it was cut off. It now sits directly BELOW the big
            // Push Updates to Switch / Install Starter Essentials button, spanning the left header column width.
            busyText = MakeText("", 12, Amber);
            busyText.TextWrapping = TextWrapping.NoWrap;
            busyText.TextTrimming = TextTrimming.CharacterEllipsis;
            busyText.MaxWidth = double.PositiveInfinity;
            busyText.Margin = new Thickness(2, -17, 0, 0);   // v1.7.52: pulled up into SD Card Options row (pushRow bottom band: eject h + 1 + 17); saves its own 18px row
            busyText.HorizontalAlignment = HorizontalAlignment.Left;
            busyText.VerticalAlignment = VerticalAlignment.Center;
            busyText.Height = 17;   // always reserved: the header height never changes when a status message appears
            busyText.Tag = "status-below-push-v151";
            // v1.4.37: the left header column is Auto-sized, so a long status message (up to MaxWidth) widened it, squeezed the
            // middle info WrapPanel and made that wrap onto extra lines -> the whole header grew downward. Cap the status text to
            // the space left inside the title row's width so it ellipsizes instead, and keep the full text in its tooltip.
            headerBorderV1437 = header;
            headerTitleRowV1437 = titleRow;
            headerPushRowV1437 = pushRow;
            Action capStatusV1437 = () => CapHeaderStatusWidthV1437();
            titleRow.SizeChanged += (s, e) => capStatusV1437();
            pushRow.SizeChanged += (s, e) => capStatusV1437();
            pushBtn.SizeChanged += (s, e) => capStatusV1437();
            bundleBtnTop.SizeChanged += (s, e) => capStatusV1437();
            pushInsteadBtn.IsVisibleChanged += (s, e) => capStatusV1437();
            busyText.ToolTip = null;
            ToolTipService.SetShowOnDisabled(busyText, true);
            busyText.LayoutUpdated += (s, e) => SyncHeaderStatusTipV1437();   // v1.4.37: tooltip always mirrors the full status text
            leftCol.Children.Add(pushRow);
            leftCol.Children.Add(busyText);   // v1.5.1: status line below the big button
            leftCol.Children.Add(BuildProfileModeRowV201());   // v1.9.0: Active Profile right under the main action buttons; v2.0.1: mode toggle to its right
            Grid.SetColumn(leftCol, 0);
            hs.Children.Add(leftCol);

            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Stretch };   // v1.7.73: stretch in star column (Right shrink-wrap left a gap)
            Grid.SetColumn(right, 1);
            linkText = MakeText("Checking Switch Wi-Fi connection…", 13, Muted, FontWeights.SemiBold);
            linkText.HorizontalAlignment = HorizontalAlignment.Left;   // v1.7.1: left-aligned with the lines below
            linkText.TextAlignment = TextAlignment.Left;
            // v1.4.38: the connection label now also changes in the background; keep it on one line (ellipsis + full-text tooltip)
            // so a long "Not connected — ..." label can never wrap and grow the header on narrow windows (e.g. 1040px).
            // v1.5.6: wrap instead of ellipsis so the full connection message is always shown (tooltip keeps the full text too).
            linkText.TextWrapping = TextWrapping.NoWrap;
            linkText.TextTrimming = TextTrimming.None;
            linkText.LayoutUpdated += (s, e) => { try { CapLinkTextWidthV1438(); string t = linkText.Text ?? ""; if (t.Contains("(USB Bridge)")) t += "\n" + WinUsbBridgeV210.DriverHint; else if (UsbConnectionsV210.NeedsDriver && !EmulatorModeV200.On) t += "\n" + WinUsbBridgeV210.DriverHint; if (!Equals(linkText.ToolTip, t)) linkText.ToolTip = t; } catch { } };
            // v1.7.73: one stretched WrapPanel for all header details. The fixed
            // horizontal rows overflowed the star column and clipped on the right;
            // wrapping uses as many lines as necessary above the header lower bound.
            // No fixed heights, no MaxHeight clip, no MaxWidth/ellipsis caps.
            var info = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 4, 0) };   // v1.7.96: stretch further right, slight (4px) clearance before Credits column
            var infoWrap = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Stretch };   // v1.7.73
            infoWrapV1766 = infoWrap;
            hbText = MakeText("Smash heartbeat: …", 12, Amber);   // v1.5.14: unknown = orange until Smash is confirmed off hbText.Margin = new Thickness(0, 0, 16, 0);
            checkedText = MakeText("Last checked: —", 12, Muted); checkedText.Margin = new Thickness(0, 0, 16, 0);
            pingedText = MakeText("Last Pinged: —", 12, Muted); pingedText.Margin = new Thickness(0, 0, 16, 0);
            sourcesText = MakeText("Sources: local catalog", 12, Muted); sourcesText.Margin = new Thickness(0, 0, 16, 0);
            fwBadgeText = MakeBadge("Switch firmware: …");
            ssbuBadgeText = MakeBadge("SSBU version: …");
            appUpdateText = MakeBadge("App version: v" + RemoteSources.AppVersion); appUpdateText.Foreground = Muted;   // v1.7.73: badge like FW/SSBU, neutral until check resolves
            linkText.Margin = new Thickness(0, 0, 16, 0);   // v1.5.14: connection status is the top line of the right details stack; keep header compact
            info.Children.Add(linkText);
            // v1.7.52: Last Checked / Sources / Scanned restored (v1.7.52 removed too much);
            // v1.7.73: Last Pinged + App version restored with fuller labels; items wrap
            // (never clip) and the WrapPanel breaks between items.
            hbText.Margin = new Thickness(0, 1, 8, 1);
            hbText.FontSize = 11; hbText.VerticalAlignment = VerticalAlignment.Center;
            hbText.TextWrapping = TextWrapping.Wrap; hbText.TextTrimming = TextTrimming.None; hbText.MaxWidth = double.PositiveInfinity;   // v1.7.73: longest readout "Heartbeat: Smash running" wraps instead of clipping in a narrow column
            foreach (var tb in new[] { checkedText, pingedText, sourcesText }) { tb.FontSize = 11; tb.Margin = new Thickness(0, 1, 8, 1); tb.VerticalAlignment = VerticalAlignment.Center; tb.TextWrapping = TextWrapping.Wrap; tb.TextTrimming = TextTrimming.None; tb.MaxWidth = double.PositiveInfinity; }
            foreach (var bb in badgeBorders) { bb.VerticalAlignment = VerticalAlignment.Center; bb.Margin = new Thickness(0, 1, 8, 1); var bt = bb.Child as TextBlock; if (bt != null) { bt.FontSize = 11; bt.TextWrapping = TextWrapping.Wrap; bt.TextTrimming = TextTrimming.None; bt.MaxWidth = double.PositiveInfinity; } }
            infoWrap.Children.Add(hbText); infoWrap.Children.Add(badgeBorders[0]); infoWrap.Children.Add(badgeBorders[1]);
            infoWrap.Children.Add(checkedText); infoWrap.Children.Add(pingedText); infoWrap.Children.Add(sourcesText);
            info.Children.Add(infoWrap);
            infoPanelV1752 = info;
            appUpdateBtn = MakeButton("Update App", false, (s, e) => OpenSelfUpdateDialog());
            appUpdateBtn.FontSize = 11;
            appUpdateBtn.Padding = new Thickness(9, 2, 9, 2);
            appUpdateBtn.Margin = new Thickness(0, 1, 0, 1); appUpdateBtn.VerticalAlignment = VerticalAlignment.Center;
            appUpdateBtn.ToolTip = "Check GitHub for a newer version of Switch Mods Auto-Updater and update automatically.";
            scanText = MakeText("Last scanned: —", 11, Muted); scanText.Margin = new Thickness(0, 1, 8, 1); scanText.VerticalAlignment = VerticalAlignment.Center;
            scanText.TextWrapping = TextWrapping.Wrap; scanText.TextTrimming = TextTrimming.None; scanText.MaxWidth = double.PositiveInfinity;
            infoWrap.Children.Add(scanText); infoWrap.Children.Add(badgeBorders[2]); infoWrap.Children.Add(appUpdateBtn);   // v1.7.73: app version badge next to Update App
            // v1.7.82: "Auto-update on start" tick box next to Update App.
            // ON by default for everyone until unticked (ui_prefs.json).
            autoUpdateOnStartChkV1782 = new CheckBox
            {
                Content = "Auto-update on start",
                IsChecked = UiPrefsV166.AutoUpdateOnStartV1782,
                FontSize = 11, Foreground = Fg,
                Margin = new Thickness(8, 1, 0, 1), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "When ticked (default), a newer app version found at startup is downloaded and installed automatically (the app swaps the exe and relaunches). Untick to get the update popup instead."
            };
            autoUpdateOnStartChkV1782.Checked += (s, e) => { UiPrefsV166.AutoUpdateOnStartV1782 = true; AppendLog("Auto-update on start: ON."); };
            autoUpdateOnStartChkV1782.Unchecked += (s, e) => { UiPrefsV166.AutoUpdateOnStartV1782 = false; AppendLog("Auto-update on start: OFF (startup update popup instead)."); };
            infoWrap.Children.Add(autoUpdateOnStartChkV1782);
            right.Children.Add(info);
            // v2.0.1: the Emulator Mode / Hardware Mode toggle moved next to the Active Profile panel (BuildProfileModeRowV201).
            hs.Children.Add(right);
            var headerRightCol = BuildHeaderRightColumnV1432();   // v1.4.28 Support Me (Ko-fi) + v1.4.33 GitHub: MoonyTwice badge + v1.4.32 Discord: MoonySB badge
            Grid.SetColumn(headerRightCol, 2);
            hs.Children.Add(headerRightCol);
            header.Child = BuildHeaderWithConnRowV156(hs);   // v1.5.6: connection status on its own full-width row
            InitHeaderMarqueeV166();   // v1.6.6: single-line brisk marquee/panning header status
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);
            var fwHoldBanner = BuildFirmwareHoldOffBannerV150();
            DockPanel.SetDock(fwHoldBanner, Dock.Top);
            root.Children.Add(fwHoldBanner);

            // v1.3.0: unobtrusive dark banner shown only when no Switch / SD card is connected.
            connectBanner = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x33)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x45, 0x5C)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Collapsed
            };
            var cbRow = new DockPanel { LastChildFill = true };
            var cbBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var cbGuide = MakeButton("How to Connect / FTP Setup…", true, (s, e) => OpenConnectGuide());
            cbGuide.FontSize = 12; cbGuide.Padding = new Thickness(11, 3, 11, 3);
            var cbSettings = MakeButton("Open Settings…", false, (s, e) => OpenSettings());
            cbSettings.FontSize = 12; cbSettings.Padding = new Thickness(11, 3, 11, 3); cbSettings.Margin = new Thickness(0);
            var cbStarter = MakeButton("Starter Essentials…", false, (s, e) => OpenStarter());
            cbStarter.FontSize = 12; cbStarter.Padding = new Thickness(11, 3, 11, 3);
            cbBtns.Children.Add(cbGuide); cbBtns.Children.Add(cbStarter); cbBtns.Children.Add(cbSettings);
            DockPanel.SetDock(cbBtns, Dock.Right);
            cbRow.Children.Add(cbBtns);
            cbRow.Children.Add(MakeText("No Switch detected yet — connect over Wi-Fi FTP (ftpsrv) or plug in your Switch SD card to scan & push updates.", 12, Fg));
            connectBanner.Child = cbRow;
            DockPanel.SetDock(connectBanner, Dock.Top);
            root.Children.Add(connectBanner);

            // v1.3.1: suggestion banner when SwitchUpdater.ovl is missing or outdated on the connected Switch.
            overlayBanner = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x2A, 0x3F)),
                BorderBrush = Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed
            };
            var obRow = new DockPanel { LastChildFill = true };
            var obBtns = new StackPanel { Orientation = Orientation.Horizontal };
            overlayBannerBtn = MakeButton("Install Switch Overlay", true, (s, e) => { if (overlayBannerMode == "reboot") DismissRebootReminder(null); else InstallSwitchOverlay(); });   // v1.4.9
            overlayBannerBtn.FontSize = 12; overlayBannerBtn.Padding = new Thickness(11, 3, 11, 3);
            var obX = MakeButton("×", false, (s, e) => { if (overlayBannerMode == "reboot") { DismissRebootReminder(null); return; } overlayBannerDismissed = true; overlayBanner.Visibility = Visibility.Collapsed; });   // v1.4.9
            overlayBannerX = obX;
            obX.FontSize = 13; obX.Padding = new Thickness(8, 1, 8, 1); obX.Margin = new Thickness(0);
            obX.ToolTip = "Dismiss";
            obBtns.Children.Add(overlayBannerBtn); obBtns.Children.Add(obX);
            DockPanel.SetDock(obBtns, Dock.Right);
            obRow.Children.Add(obBtns);
            overlayBannerText = MakeText("", 12, Fg);
            obRow.Children.Add(overlayBannerText);
            overlayBanner.Child = obRow;
            DockPanel.SetDock(overlayBanner, Dock.Top);
            root.Children.Add(overlayBanner);
            // v1.5.11: post-connect prompt to install SwitchUpdater.ovl when it is missing on the connected Switch.
            var ovlPromptV1511 = BuildOverlayPromptV1511();
            DockPanel.SetDock(ovlPromptV1511, Dock.Top);
            root.Children.Add(ovlPromptV1511);

            // Buttons + section filter tabs share one compact row (buttons left, tabs right; wraps on narrow windows).
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };   // v2.1.4: tighter bottom margin (was 6)
            checkBtn = MakeButton("Check for Updates", true, (s, e) => { OnManualRefreshV165(); RunCheckWithRemoteSources(activePage == AppPage.Smash ? "Check Smash Updates" : "Check for Updates", "-Mode Check -PublishStatus", activePage == AppPage.Switch); });   // v1.6.5
            bar.Children.Add(checkBtn);
            // v1.7.73: Popular Mods immediately after Check for Updates / Check Smash Updates on both pages
            // (each button collapsed on the other page, so the visible one is always right after Check).
            // v2.1.4 (Eric): Browse Mods moved to right after Install from Link and right before Switch Album / Replays.
            popularSmashBtn = MakeButton(PopularModsV1421.ButtonLabel, false, (s, e) => OpenPopularMods(true));
            popularSmashBtn.ToolTip = PopularModsV1421.SmashButtonTip;
            popularSmashBtn.Visibility = Visibility.Collapsed;
            popularSwitchBtn = MakeButton(PopularModsV1421.ButtonLabel, false, (s, e) => OpenPopularMods(false));
            popularSwitchBtn.ToolTip = PopularModsV1421.SwitchButtonTip;
            StylePopularButtonV1426(popularSmashBtn);
            StylePopularButtonV1426(popularSwitchBtn);
            // v1.4.28: Light-blue Install from File/Folder… button sits right before Install Mod from Link… (Smash Mods).
            installFromFileSmashBtnV1428 = MakeInstallFromFileButtonV1428();
            installFromFileSmashBtnV1428.Visibility = Visibility.Collapsed;
            bar.Children.Add(installFromFileSmashBtnV1428);
            // v1.4.7: Install from Link buttons sit directly next to Check for Updates (Eric's request).
            installModFromLinkBtn = MakeButton("Install Mod from Link (Recommended)…", true, (s, e) => OpenInstallModFromLink());
            installModFromLinkBtn.ToolTip = "Install a Smash mod or Skyline plugin from a GameBanana URL, GitHub repo/release URL, or direct .zip/.7z/.rar/.nro link, with optional ARCropolis character slot remapping (c00–c07).";
            installModFromLinkBtn.Visibility = Visibility.Collapsed; // shown on Smash Mods page
            bar.Children.Add(installModFromLinkBtn);
            // v1.4.16: ARCropolis-style Mod Conflict Detector button (Smash Mods page).
            checkConflictsBtn = MakeButton("Check Conflicts", false, (s, e) => OpenConflictDetector(null));
            checkConflictsBtn.ToolTip = "Scan enabled mods in /ultimate/mods/ for overlapping file paths, export a .txt conflict report, and disable conflicting mods.";
            checkConflictsBtn.Visibility = Visibility.Collapsed;
            // v2.1.4 (Eric): ARCropolis group, Smash Tools and Emulator tools sit right after Check, so the flow is
            // ... -> Install from Link -> Browse Mods -> Switch Album / Replays -> Ping Switch Wi-Fi on both pages and modes.
            SetupArcProfilePickerV1420(bar);   // v1.4.20: ARCropolis profile/workspace selector (Smash Mods); v1.8.9: one grouped panel
            bar.Children.Add(BuildSmashToolsPanelV190());   // v1.9.0: direct Smash tool buttons (Smash page only)
            bar.Children.Add(BuildEmulatorToolsPanelV200());   // v2.0.0: Emulator Mode tools
            // v1.4.28: Light-blue Install from File/Folder… button sits right before Install from Link… (Switch Mods).
            installFromFileSwitchBtnV1428 = MakeInstallFromFileButtonV1428();
            bar.Children.Add(installFromFileSwitchBtnV1428);
            installFromLinkSwitchBtn = MakeButton("Install from Link (Recommended)…", true, (s, e) => OpenInstallFromLinkSwitch());
            installFromLinkSwitchBtn.ToolTip = "Install a sysmodule, SD-root package, Tesla/Ultrahand overlay (.ovl) or homebrew app (.nro) from a GitHub repo/release URL or a direct download link.";
            bar.Children.Add(installFromLinkSwitchBtn);
            AddVerifyFilesButtonV2223(bar);   // v2.2.23
            // v2.1.4 (Eric): Install from Link -> Browse Mods -> Switch Album / Replays (caramel) -> Ping Switch Wi-Fi.
            bar.Children.Add(popularSmashBtn);
            bar.Children.Add(popularSwitchBtn);
            bar.Children.Add(BuildAlbumButtonV211());   // v2.1.2: Switch Album / Replays (both pages, Hardware Mode and Emulator Mode)
            pingSwitchBtnV200 = MakeButton("Ping Switch Wi-Fi", false, (s, e) => RunScript("Ping Switch Wi-Fi", "-Mode Status -PublishStatus", false));
            bar.Children.Add(pingSwitchBtnV200);
            scanBtn = MakeButton("Scan Switch / SD", false, (s, e) => { OnManualRefreshV165(); RunUniversalScan(activePage == AppPage.Smash ? "Scan Smash / SD" : "Scan Switch / SD", null, false); });   // v1.6.5
            bar.Children.Add(scanBtn);
            // v1.4.18: Open SD Card (shown on both Switch Mods and Smash Mods pages).
            openSdCardBtn = MakeButton(OpenSdCard.ButtonLabel, false, (s, e) => OpenSwitchSdCard());
            openSdCardBtn.ToolTip = OpenSdCard.ButtonToolTip;
            openSdCardBtn.IsEnabled = false; openSdCardBtn.Opacity = 0.45;   // v1.7.52: grayed until a Switch/SD is detected
            bar.Children.Add(openSdCardBtn);
            bar.Children.Add(MakeButton("Settings…", false, (s, e) => OpenSettings()));
            pushLocalPluginBtn = MakeButton("Push Local Plugin (.nro)…", false, (s, e) => PushPlugin());
            pushLocalPluginBtn.Visibility = Visibility.Collapsed; // shown on Smash Mods page
            bar.Children.Add(pushLocalPluginBtn);
            stageFwBtn = MakeButton("Stage Firmware for Daybreak…", false, (s, e) => StageFirmware());
            bar.Children.Add(stageFwBtn);
            payloadsBtn = MakeButton("Inject Payload", false, (s, e) => OpenInjectPayloadDialog());
            payloadsBtn.ToolTip = "Download the latest official Hekate (hekate_ctcaer_*.bin) and Atmosphère (fusee.bin) payloads into the payloads folder next to this app, then inject the one you pick into a Switch in RCM — all from inside this app.";
            bar.Children.Add(payloadsBtn);
            var starterBtn = MakeButton("Starter Essentials…", false, (s, e) => OpenStarter());
            starterBtn.ToolTip = "Install missing essentials (Atmosphère, Hekate, sys-patch, ftpsrv, nx-ovlloader, Ultrahand, SwitchUpdater.ovl) on a blank, stock or partially modded SD card.";
            starterBtn.Visibility = activePage == AppPage.Smash ? Visibility.Collapsed : Visibility.Visible;
            starterEssentialsBtn = starterBtn;
            bar.Children.Add(starterBtn);
            bar.Children.Add(MakeButton("Backups…", false, (s, e) => OpenBackups()));
            AddRcmDongleButtonV1742(bar);   // v1.7.42 utility bar; v1.7.81 Fix SD Archive Bits only in SD Card Options
            AddToolsMenuV1514(bar);   // v1.5.14: Tools menu (crash logs, fighter slots, loadouts, SD storage, SD health, RCM dongle)
            var openAppFolderBtn = MakeButton("Open App Folder", false, (s, e) =>
            {
                try { Process.Start("explorer.exe", "\"" + Program.BaseDir + "\""); } catch (Exception ex) { AppendLog("Could not open folder: " + ex.Message); }
            });
            openAppFolderBtn.ToolTip = "Open the app's folder in Windows File Explorer.";
            bar.Children.Add(openAppFolderBtn);
            summaryText = MakeText("", 12, Muted);
            summaryText.Margin = new Thickness(6, 0, 6, 0);
            bar.Children.Add(summaryText);
            // v1.4.24: vertical separation between wrapped toolbar button rows so they no longer touch.
            BuildBgPreloadIndicatorV165(bar);   // v1.6.5: subtle background preload percent readout
            BackgroundEtaV2217.Install(bar);   // v2.2.17: background scan / indexing ETA readout
            Closed += (cs169, ce169) => { try { StopBgPreloadOnCloseV169(); } catch { } };   // v1.6.9
            toolbarBarV1424 = bar;
            foreach (FrameworkElement child in bar.Children) child.Margin = new Thickness(child.Margin.Left, child.Margin.Top, child.Margin.Right, ToolbarRowGapV1424);
            var emuBannerV200 = BuildEmulatorBannerV200();   // v2.0.0
            DockPanel.SetDock(emuBannerV200, Dock.Top);
            root.Children.Add(emuBannerV200);
            DockPanel.SetDock(bar, Dock.Top);
            root.Children.Add(BuildUtilitiesShellV214(bar));   // v2.1.4: collapsible Utilities section (Minimize / Show Utilities)

            // Section filter tabs (tabs/pills with live counts) — right side of the button row
            filterBar = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            BuildFilterPills();
            ApplyToolbarRowGapV1424();   // v1.4.24
            ReorderToolbarGroupsV214(bar);   // v2.1.4: ARCropolis group, Smash Tools, Emulator tools right after Check
            CompactUtilitiesRow1V215();   // v2.1.5 (Eric): Row 1 of Utilities as compact as Row 2
            InitProfileWorkspaceV190();   // v1.9.0

            // Live log (bottom): collapsed by default in v1.2.1; slim toggle bar shows the latest log line.
            var logPanel = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var logToggle = new Border { Background = GlassPanel, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 3, 10, 3), Cursor = System.Windows.Input.Cursors.Hand };
            var logToggleRow = new DockPanel { LastChildFill = true };
            logToggleText = MakeText("▸ Live Log", 12, Fg, FontWeights.SemiBold);
            logToggleText.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(logToggleText, Dock.Left);
            logToggleRow.Children.Add(logToggleText);
            logSummaryText = MakeText("", 12, Muted);
            logSummaryText.TextWrapping = TextWrapping.NoWrap;
            logSummaryText.TextTrimming = TextTrimming.CharacterEllipsis;
            logToggleRow.Children.Add(logSummaryText);
            logToggle.Child = logToggleRow;
            logToggle.MouseLeftButtonUp += (s, e) => SetLogExpanded(!logExpanded);
            DockPanel.SetDock(logToggle, Dock.Top);
            logPanel.Children.Add(logToggle);
            log = new TextBox
            {
                IsReadOnly = true, Background = FrozenBrush(170, 10, 13, 20), Foreground = FrozenBrush(0xFF, 0xE2, 0xE8, 0xF0),   // v1.4.7 glass
                BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas"), FontSize = 12,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                TextWrapping = TextWrapping.NoWrap, Height = 170, Padding = new Thickness(8), Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed
            };
            logPanel.Children.Add(log);
            DockPanel.SetDock(logPanel, Dock.Bottom);
            root.Children.Add(logPanel);

            // Table
            grid = new DataGrid
            {
                AutoGenerateColumns = false, IsReadOnly = true, Background = TableBg, Foreground = GlassText,
                BorderThickness = new Thickness(0), RowBackground = TableRowBg, AlternatingRowBackground = TableAltBg,   // v1.3.9: subtly translucent so the page artwork shows faintly
                HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.None,
                CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Extended, RowHeight = 30,
                HorizontalGridLinesBrush = Brushes.Transparent,
                // v1.3.11: grouped DataGrids disable row virtualization unless it is turned on explicitly.
                EnableRowVirtualization = true, EnableColumnVirtualization = false,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                CanUserResizeColumns = true,
                HorizontalAlignment = HorizontalAlignment.Stretch   // v1.3.7: table always fills the window width
            };
            // v1.2.1: dark-theme selection colors. The default WPF theme paints a selected row bright
            // system blue, and an unfocused selection (e.g. the auto-selected first row on launch) with
            // the light InactiveSelectionHighlight brush, which showed as a white band.
            var selBrush = new SolidColorBrush(Color.FromRgb(0x24, 0x32, 0x47)); selBrush.Freeze();
            var selText = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xF3)); selText.Freeze();
            grid.Resources.Add(SystemColors.HighlightBrushKey, selBrush);
            grid.Resources.Add(SystemColors.HighlightTextBrushKey, selText);
            grid.Resources.Add(SystemColors.InactiveSelectionHighlightBrushKey, selBrush);
            grid.Resources.Add(SystemColors.InactiveSelectionHighlightTextBrushKey, selText);
            var headerStyle = new Style(typeof(DataGridColumnHeader));
            headerStyle.Setters.Add(new Setter(Control.BackgroundProperty, Panel2));
            headerStyle.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
            headerStyle.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            headerStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 6, 8, 6)));
            headerStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            // v1.3.11: visible resize divider + 8px grab area on the right edge of every header.
            headerStyle.Setters.Add(new Setter(Control.TemplateProperty, ColumnHeaderTemplate()));
            grid.ColumnHeaderStyle = headerStyle;
            grid.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent, new System.Windows.Controls.Primitives.DragStartedEventHandler((s2, e2) =>
            {
                var th = e2.OriginalSource as System.Windows.Controls.Primitives.Thumb;
                if (th != null && (th.Name == "PART_RightHeaderGripper" || th.Name == "PART_LeftHeaderGripper")) userResizedColumns = true;
            }));
            grid.AddHandler(Control.MouseDoubleClickEvent, new System.Windows.Input.MouseButtonEventHandler((s2, e2) =>
            {
                var th = e2.OriginalSource as System.Windows.Controls.Primitives.Thumb;
                if (th != null && (th.Name == "PART_RightHeaderGripper" || th.Name == "PART_LeftHeaderGripper")) userResizedColumns = true;   // auto-fit counts as a manual width
            }));
            var cellStyle = new Style(typeof(DataGridCell));
            cellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            cellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 0, 8, 0)));
            cellStyle.Setters.Add(new Setter(Control.ForegroundProperty, Fg));
            cellStyle.Setters.Add(new Setter(Control.TemplateProperty, CellTemplate()));
            var selTrigger = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
            selTrigger.Setters.Add(new Setter(Control.BackgroundProperty, selBrush));
            selTrigger.Setters.Add(new Setter(Control.ForegroundProperty, selText));
            selTrigger.Setters.Add(new Setter(Control.BorderBrushProperty, selBrush));
            cellStyle.Triggers.Add(selTrigger);
            grid.CellStyle = cellStyle;
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler((s2, e2) =>   // v1.4.12: Disable / Enable toggle (v1.4.14: in the dedicated Toggle column)
            {
                var b = e2.OriginalSource as Button;
                if (b == null || !(b.Tag is string) || (string)b.Tag != "DisableToggle") return;
                e2.Handled = true;
                OnRowDisableToggleClick(b.DataContext as ComponentRow);
            }));
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler((s2, e2) =>   // v1.7.52: per-row Revert
            {
                var b = e2.OriginalSource as Button;
                if (b == null || !(b.Tag is string) || (string)b.Tag != "RevertMod") return;
                e2.Handled = true;
                var rr = b.DataContext as ComponentRow;
                if (rr != null) new RevertDialogV1727(this, rr, OpenSwitchFunc(), l => AppendLog(l), () => { if (!busy) RunUniversalScan("Refresh after revert", null, false); }).Show();   // v1.7.52: modeless
            }));
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler((s2, e2) =>   // v2.2.19: one-click Deep Scan for a mod whose source is missing
            {
                var b = e2.OriginalSource as Button;
                if (b == null || !(b.Tag is string) || (string)b.Tag != "SourceMissingScanV2219") return;
                e2.Handled = true;
                var rr = b.DataContext as ComponentRow;
                if (rr != null) { if (SourceMissingV2219.IsPluginRowV2220(rr)) OpenLinkSourceFor(rr); else StartBackgroundDeepScanV1423(rr, true); }   // v2.2.20: plugins -> Link Sources
            }));
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler((s2, e2) =>   // v1.4.16: click conflict badge to inspect mod conflicts
            {
                var b = e2.OriginalSource as Button;
                if (b == null || !(b.Tag is string) || (string)b.Tag != "ConflictInspect") return;
                e2.Handled = true;
                var rr = b.DataContext as ComponentRow;
                if (rr != null) OpenConflictDetector(ModConflictDetector.ExtractModFolderName(rr));
            }));
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler((s2, e2) =>   // v1.4.14: open-in-browser icon next to the mod name
            {
                var b = e2.OriginalSource as Button;
                if (b == null || !(b.Tag is string) || (string)b.Tag != "BrowserLink") return;
                e2.Handled = true;
                var rr = b.DataContext as ComponentRow;
                string url = rr != null ? BrowserLinks.UrlFor(rr) : "";
                if (url.Length == 0) return;
                if (BrowserLinks.Open(url)) AppendLog("Opened " + url + " in the browser.");
                else AppendLog("Could not open " + url + " in the browser.");
            }));
            grid.AddHandler(Button.ClickEvent, new RoutedEventHandler((s2, e2) =>   // v1.7.0: Details button on Installed column (Smash Mods page)
            {
                var b = e2.OriginalSource as Button;
                if (b == null || !(b.Tag is string) || (string)b.Tag != "ModDetails") return;
                e2.Handled = true;
                var rr = b.DataContext as ComponentRow;
                OpenDetailsForRowV1735(rr, false, this);   // v1.7.81: never silent, even if row is null
            }));
            var rowStyle = new Style(typeof(DataGridRow));
            rowStyle.Setters.Add(new Setter(Control.ForegroundProperty, Fg));
            var rowSelTrigger = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
            rowSelTrigger.Setters.Add(new Setter(Control.BackgroundProperty, selBrush));
            // v1.4.27: File Explorer-style translucent light-blue hover wash (same ~row transparency, alpha 65) with a subtle
            // light-blue accent border. Only the row background changes; cell text, badges, icons and buttons stay fully opaque.
            var rowHoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            var hoverBrush = FrozenBrush(65, 110, 185, 255);
            rowHoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, hoverBrush));
            rowHoverTrigger.Setters.Add(new Setter(Control.BorderBrushProperty, FrozenBrush(150, 140, 200, 255)));
            rowStyle.Triggers.Add(rowHoverTrigger);
            rowStyle.Triggers.Add(rowSelTrigger);
            // v1.7.126 (Eric): disabled mods fade in the details list
            // like gallery panels -- content fades, buttons do NOT.
            // A row-wide opacity trigger faded the buttons too, so
            // the fade is applied per element on LoadingRow (and on
            // IsDisabledState changes), skipping button subtrees.
            grid.LoadingRow += OnGridLoadingRowV17126;
            grid.UnloadingRow += OnGridUnloadingRowV17126;
            rowStyle.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, BuildRowContextMenu()));   // v1.4.8
            // v1.4.31: the v1.4.27 IsMouseOver trigger never changed the row background: DataGridRow.Background is coerced by
            // WPF so that DataGrid.RowBackground / AlternatingRowBackground (local values on the grid) win over Style triggers.
            // A LOCAL Background set from MouseEnter / MouseLeave has equal precedence, so the hover wash is actually painted.
            // A 1px transparent border is reserved so the light-blue hover border never shifts the row layout.
            rowStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            rowStyle.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            rowStyle.Setters.Add(new EventSetter(UIElement.MouseEnterEvent, new System.Windows.Input.MouseEventHandler(OnRowMouseEnterV1431)));
            rowStyle.Setters.Add(new EventSetter(UIElement.MouseLeaveEvent, new System.Windows.Input.MouseEventHandler(OnRowMouseLeaveV1431)));
            grid.RowStyle = rowStyle;

            var compCol = ComponentCol();   // v1.4.14: name + open-in-browser icon
            compCol.Width = new DataGridLength(1.4, DataGridLengthUnitType.Star);   // v1.3.7: share extra width
            compCol.MinWidth = 140;
            grid.Columns.Add(compCol);
            var instCol = InstalledColV170(); instCol.MinWidth = 120; grid.Columns.Add(instCol);   // v1.7.0: Installed status + Details button on the right (Smash Mods)
            var latestCol = LatestCol();
            latestCol.Width = new DataGridLength(0.8, DataGridLengthUnitType.Star);
            latestCol.MinWidth = 80;
            grid.Columns.Add(latestCol);   // v1.3.5: "Latest" (was "Latest (GitHub)") + compact Match button for unlinked cosmetic mods
            var statusCol = StatusCol();
            statusCol.Width = new DataGridLength(1.0, DataGridLengthUnitType.Star);   // v1.7.52: narrower by default
            statusCol.MinWidth = 170;   // v1.7.52: readable minimum (status text + Revert button), then h-scrollbar
            grid.Columns.Add(statusCol);
            grid.Columns.Add(ToggleCol());   // v1.4.14: dedicated Toggle column immediately right of Status
            var utCol = TextCol("Update Type", "UpdateType", 105, false); utCol.MinWidth = 78; updateTypeColV1797 = utCol; grid.Columns.Add(utCol);   // v1.7.98: Details toggle
            safetyCol = SafetyCol(); grid.Columns.Add(safetyCol);   // v1.4.15: Wi-Fi Safe (Smash) / Online Risk (Switch)
            conflictsCol = ConflictsCol(); conflictsCol.Visibility = Visibility.Collapsed; grid.Columns.Add(conflictsCol);   // v1.4.16: Conflicts (Smash Mods only)
            var compat = TextCol("Compatibility", "Compat", 1, false); compatColV1797 = compat;   // v1.7.98: Details toggle
            compat.Width = new DataGridLength(1.1, DataGridLengthUnitType.Star);
            compat.MinWidth = 110;
            grid.Columns.Add(compat);
            grid.Columns.Add(ActionButtonCol("Update", false));
            grid.Columns.Add(ActionButtonCol("Uninstall", true));
            foreach (var c in grid.Columns) if (c.Width.IsStar) starWeights[c] = c.Width.Value;
            var groupHeader = (DataTemplate)XamlReader.Parse(
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
                "<Border Background='#41101622' CornerRadius='6' Padding='10,5,10,5' Margin='0,6,0,4'>" +
                "<StackPanel Orientation='Horizontal'>" +
                "<TextBlock Text='{Binding Name}' Foreground='#4C8DFF' FontWeight='Bold' FontSize='13'/>" +
                "<TextBlock Text='{Binding ItemCount, StringFormat={} ({0})}' Foreground='#9AA1B2' FontSize='13'/>" +
                "</StackPanel></Border></DataTemplate>");
            var gs = new GroupStyle();
            gs.HeaderTemplate = groupHeader;
            // v1.3.7: group headers stretch across the full table width.
            var giStyle = new Style(typeof(GroupItem));
            giStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            gs.ContainerStyle = giStyle;
            grid.GroupStyle.Add(gs);
            // v1.3.7: keep the columns filling the whole table width at every window size.
            grid.Loaded += (s2, e2) =>
            {
                FitColumnsToWidth();
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(FitColumnsToWidth));
                // v1.7.52: late-populating buttons/statuses/conflicts column can change the
                // available width after fetches land; refit a few times as startup settles.
                foreach (var ms in new[] { 800, 2000, 4000 })
                {
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
                    t.Tick += (s3, e3) => { t.Stop(); FitColumnsToWidth(); };
                    t.Start();
                }
            };
            grid.SizeChanged += (s2, e2) => { if (e2.WidthChanged) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(FitColumnsToWidth)); };
            // v1.3.11: no LayoutUpdated hook — it ran on every layout pass. SizeChanged + Loaded are enough.
            VirtualizingPanel.SetIsVirtualizing(grid, true);
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(grid, true);
            VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(grid, ScrollUnit.Pixel);
            ScrollViewer.SetCanContentScroll(grid, true);
            BuildProgressStrip();
            // v1.3.7: dock the progress strip on top; without this WPF defaulted to Dock.Left and squeezed the table sideways while loading.
            DockPanel.SetDock(progressStrip, Dock.Top);
            // v2.1.3: progress strip kept off the layout (state holder only); mirrored into the bottom-right progress pill.
            BuildDeepScanStripV1423();
            DockPanel.SetDock(deepScanStrip, Dock.Top);
            // v2.1.3: Deep Scan strip kept off the layout (state holder only); mirrored into the bottom-right progress pill.
            // v1.3.12: search / status filter bar + Compact toggle, docked above the table.
            var sb12 = BuildSearchBar();
            RebuildStatusFilterItemsV1419();   // v1.4.19
            SetupSortAndFiltersV1419();   // v1.4.19: click-to-sort column headers
            SetupCategoryHeadersV1420();   // v1.4.20: collapsible category headers + Link Unlinked button
            DockPanel.SetDock(sb12, Dock.Top);
            root.Children.Add(sb12);
            root.Children.Add(BuildListControlsRowV214());   // v2.1.4: section filter pills (part of the mod list) now sit directly below the search bar
            SetCompactMode(LoadCompactPref(), false);   // v1.7.111: remembered Compact toggle
            string initialListViewV17111 = UiPrefsV166.InitialListViewV17111();   // v1.7.111: Gallery on first launch, else last used view
            SetListDetailsModeV1797(initialListViewV17111 == "details", false);
            tableHostV1780 = WrapTableWithDisconnectedOverlayV152(grid);
            var listHostV1780 = new Grid();   // v1.7.81: single DockPanel fill child for table + gallery
            listHostV1780.Children.Add(tableHostV1780);
            listHostV1780.Children.Add(BuildGalleryHostV1780());
            BuildProgressPillV213(listHostV1780);   // v2.1.3: unified bottom-right progress pill overlay
            root.Children.Add(listHostV1780);
            SetGalleryModeV1780(initialListViewV17111 == "gallery", false);   // v1.5.2: disconnected / null state overlay for both pages

            var bgRoot = new Grid();
            bgRoot.Children.Add(bgBase);
            bgRoot.Children.Add(pageBgImage);
            bgRoot.Children.Add(root);
            InitConsoleStatusV167(bgRoot);   // v1.6.7: big status lettering on the background console screen
            SetupDragDropV1428(bgRoot);   // v1.4.28: full-window blue-glowing drag-and-drop overlay + file drop handler
            PageLoadBarV221.Install();   // v2.2.1
            Content = bgRoot;
            ApplyPageBackground();
        }

        bool fittingColumns;
        // v1.3.7: WPF only stretches star-sized DataGrid columns while the grid has no rows (an empty grid measures
        // with infinite width once rows exist), which left dead space on the right. Distribute the spare width across
        // the star columns (Component, Latest, Status, Compatibility) in proportion to their star weights, never below
        // their MinWidth; if even the minimums don't fit, the horizontal scrollbar appears as before.
        void FitColumnsToWidth()
        {
            if (grid == null || fittingColumns || userResizedColumns) return;   // v1.3.11: never overwrite widths the user dragged
            var stars = grid.Columns.Where(c => c.Visibility == Visibility.Visible && starWeights.ContainsKey(c)).ToList();
            if (stars.Count == 0) return;
            // Use the scroll viewer's viewport (excludes the vertical scrollbar and border) when it is known.
            double avail = grid.ActualWidth - 4;
            var sv = FindScrollViewer(grid);
            if (sv != null && sv.ViewportWidth > 0 && sv.ViewportWidth <= grid.ActualWidth) avail = sv.ViewportWidth;
            // v1.7.52: always reserve the vertical scrollbar width. Rows load after the first fit,
            // the scrollbar then appears and shrinks the viewport without resizing the grid, which
            // left the right edge cut off on open.
            avail -= System.Windows.SystemParameters.VerticalScrollBarWidth;
            if (avail <= 0) return;
            double fixedW = 0;
            foreach (var c in grid.Columns)
                if (c.Visibility == Visibility.Visible && !starWeights.ContainsKey(c)) fixedW += c.ActualWidth > 0 ? c.ActualWidth : c.Width.DisplayValue;
            // v1.7.52: if even readable minimums overflow, shrink fixed columns toward their
            // MinWidth first; only past that does the horizontal scrollbar take over.
            double starMin = stars.Sum(c => c.MinWidth);
            if (avail - fixedW < starMin)
            {
                fittingColumns = true;
                try
                {
                    foreach (var c in grid.Columns)
                    {
                        if (c.Visibility != Visibility.Visible || starWeights.ContainsKey(c) || c.MinWidth <= 0) continue;
                        double cur = c.ActualWidth > 0 ? c.ActualWidth : c.Width.DisplayValue;
                        double need = (fixedW + starMin) - avail;
                        if (need <= 0) break;
                        double target = Math.Max(c.MinWidth, cur - need);
                        if (target < cur) { c.Width = new DataGridLength(Math.Floor(target)); fixedW -= (cur - target); }
                    }
                }
                finally { fittingColumns = false; }
            }
            double weightSum = stars.Sum(c => starWeights[c]);
            double spare = avail - fixedW;
            // Honor minimums: pin any star column that would fall below its MinWidth, then share the rest.
            var pinned = new HashSet<DataGridColumn>();
            bool changed = true;
            while (changed)
            {
                changed = false;
                double w = stars.Where(c => !pinned.Contains(c)).Sum(c => starWeights[c]);
                double rest = spare - pinned.Sum(c => c.MinWidth);
                foreach (var c in stars)
                    if (!pinned.Contains(c) && w > 0 && rest * starWeights[c] / w < c.MinWidth) { pinned.Add(c); changed = true; }
            }
            double freeW = stars.Where(c => !pinned.Contains(c)).Sum(c => starWeights[c]);
            double freeSpare = spare - pinned.Sum(c => c.MinWidth);
            fittingColumns = true;
            try
            {
                foreach (var c in stars)
                {
                    double target = pinned.Contains(c) ? c.MinWidth : (freeW > 0 ? Math.Max(c.MinWidth, freeSpare * starWeights[c] / freeW) : c.MinWidth);
                    target = Math.Floor(target);
                    if (Math.Abs(c.Width.DisplayValue - target) > 0.5 || !c.Width.IsAbsolute) c.Width = new DataGridLength(target);
                }
            }
            finally { fittingColumns = false; }
        }

        readonly Dictionary<DataGridColumn, double> starWeights = new Dictionary<DataGridColumn, double>();

        static ScrollViewer FindScrollViewer(DependencyObject d)
        {
            if (d == null) return null;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var ch = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
                var sv = ch as ScrollViewer;
                if (sv != null) return sv;
                sv = FindScrollViewer(ch);
                if (sv != null) return sv;
            }
            return null;
        }

        // v1.3.11: header template with a clearly visible resize divider and a generous 8px grab area.
        static ControlTemplate ColumnHeaderTemplate()
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:primitives='clr-namespace:System.Windows.Controls.Primitives;assembly=PresentationFramework' TargetType='DataGridColumnHeader'>" +
                "<Grid>" +
                "<primitives:DataGridColumnHeader x:Name='PART_FillerColumnHeaderPlaceholder' IsHitTestVisible='False' Visibility='Collapsed'/>" +
                "<Border x:Name='bg' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>" +
                "<ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center' SnapsToDevicePixels='{TemplateBinding SnapsToDevicePixels}'/>" +
                "</Border>" +
                "<Border x:Name='divider' Width='1' HorizontalAlignment='Right' Margin='0,6,0,6' Background='#4A5266' IsHitTestVisible='False'/>" +
                "<Thumb x:Name='PART_RightHeaderGripper' Width='8' HorizontalAlignment='Right' Cursor='SizeWE' Background='Transparent' ToolTip='Drag to resize this column · double-click to auto-fit'>" +
                "<Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='{TemplateBinding Background}'/></ControlTemplate></Thumb.Template>" +
                "<Thumb.Style><Style TargetType='Thumb'>" +
                "<Style.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='#334C8DFF'/></Trigger></Style.Triggers>" +
                "</Style></Thumb.Style>" +
                "</Thumb>" +
                "</Grid></ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        bool userResizedColumns;   // v1.3.11: set once the user drags or auto-fits a column header
        public bool UserResizedColumnsForTest { get { return userResizedColumns; } }
        public void MarkUserResizedColumnsForTest() { userResizedColumns = true; }

        static ControlTemplate CellTemplate()
        {
            string xaml = "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='DataGridCell'>" +
                          "<Border Padding='{TemplateBinding Padding}' Background='{TemplateBinding Background}' SnapsToDevicePixels='True'>" +
                          "<ContentPresenter VerticalAlignment='Center' SnapsToDevicePixels='{TemplateBinding SnapsToDevicePixels}'/></Border></ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        DataGridTextColumn TextCol(string header, string path, double width, bool bold)
        {
            var col = new DataGridTextColumn { Header = header, Binding = new Binding(path), Width = width };
            var st = new Style(typeof(TextBlock));
            st.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            st.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            if (bold) st.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
            st.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(path)));   // v1.3.11: full text on hover
            col.ElementStyle = st;
            return col;
        }

        // v1.4.11: "Latest" column is plain text. The old compact "Match" button moved to the Action (Update) column as the
        // universal orange "Link Source" button, so the Latest column stays clean on every row.
        // v1.7.0: Installed column shows the installed version/status text on the left and a compact "Details" button
        // to the right of the status line for installed Smash mods (opens SmashModDetailsDialogV170).
        DataGridTemplateColumn InstalledColV170()
        {
            string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<DockPanel LastChildFill='True'>" +
                "<Button x:Name='detailsBtn' DockPanel.Dock='Right' Tag='ModDetails' Content='Details' ToolTip='View ARCropolis metadata, description, and mod sounds' VerticalAlignment='Center' Margin='6,0,0,0' Padding='7,0,7,0' Height='20' MinWidth='48' FontSize='10.5' FontWeight='SemiBold' Cursor='Hand' BorderThickness='1' Focusable='False'>" +
                "<Button.Style><Style TargetType='Button'>" +
                "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>" +
                "<Border CornerRadius='7' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></Setter.Value></Setter>" +
                "<Setter Property='Visibility' Value='Collapsed'/>" +
                "<Setter Property='Background' Value='#1B2A4A'/><Setter Property='BorderBrush' Value='#3B5BDB'/><Setter Property='Foreground' Value='#CFE0FF'/>" +
                "<Style.Triggers>" +
                "<DataTrigger Binding='{Binding ShowDetailsButtonV170}' Value='True'><Setter Property='Visibility' Value='Visible'/></DataTrigger>" +
                "<DataTrigger Binding='{Binding ShowSwitchDetailsV171}' Value='True'><Setter Property='Visibility' Value='Visible'/></DataTrigger>" +   // v1.7.1: every Switch Mods page row
                "<Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='#253B66'/><Setter Property='BorderBrush' Value='#6E9BFF'/></Trigger>" +
                "</Style.Triggers>" +
                "</Style></Button.Style></Button>" +
                "<TextBlock Text='{Binding Installed}' ToolTip='{Binding Installed}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>" +
                "</DockPanel></DataTemplate>";
            var col = new DataGridTemplateColumn { Header = "Installed", SortMemberPath = "Installed", CellTemplate = (DataTemplate)XamlReader.Parse(xaml), Width = 176 };
            return col;
        }

        DataGridTemplateColumn LatestCol()
        {
            string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<TextBlock Text='{Binding Latest}' ToolTip='{Binding LatestTip}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>" +
                "</DataTemplate>";
            var col = new DataGridTemplateColumn { Header = "Latest", CellTemplate = (DataTemplate)XamlReader.Parse(xaml), Width = 124 };
            return col;
        }

        DataGridTemplateColumn StatusCol()
        {
            // v1.4.14: status text only. The Disable/Enable toggle moved to its own dedicated "Toggle" column right of Status.
            string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<DockPanel LastChildFill='True'>" +
                "<Button DockPanel.Dock='Right' Tag='SourceMissingScanV2219' Content='{Binding SourceMissingActionTextV2220}' ToolTip='The linked GameBanana source is missing. Deep Scan this mod to find its source again. The link is kept.' Visibility='{Binding SourceMissingScanVisibilityV2219}' VerticalAlignment='Center' Margin='6,0,0,0' Padding='7,0,7,0' Height='20' FontSize='10.5' FontWeight='SemiBold' Cursor='Hand' BorderThickness='1' Focusable='False' Background='#4A1E1E' BorderBrush='#FF6B6B' Foreground='#FFB2B2'/>" +
                "<Button DockPanel.Dock='Right' Tag='RevertMod' Content='Revert' ToolTip='Revert to a previous version (local backup or online release)' VerticalAlignment='Center' Margin='6,0,0,0' Padding='7,0,7,0' Height='20' MinWidth='54' FontSize='10.5' FontWeight='SemiBold' Cursor='Hand' BorderThickness='1' Focusable='False' Background='#4A2A0E' BorderBrush='#E07B1F' Foreground='#FFB25E'/>" +
                "<TextBlock Text='{Binding Status}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis' ToolTip='{Binding Status}' FontWeight='SemiBold'>" +
                "<TextBlock.Style><Style TargetType='TextBlock'><Setter Property='Foreground' Value='#9AA1B2'/>" +
                "<Style.Triggers>" +
                "<DataTrigger Binding='{Binding StatusKind}' Value='ok'><Setter Property='Foreground' Value='#3DD68C'/></DataTrigger>" +
                "<DataTrigger Binding='{Binding StatusKind}' Value='update'><Setter Property='Foreground' Value='#FFB84D'/></DataTrigger>" +
                "<DataTrigger Binding='{Binding StatusKind}' Value='error'><Setter Property='Foreground' Value='#FF6B6B'/></DataTrigger>" +
                "<DataTrigger Binding='{Binding StatusKind}' Value='bundled'><Setter Property='Foreground' Value='#7EB6FF'/></DataTrigger>" +
                "<DataTrigger Binding='{Binding StatusKind}' Value='disabled'><Setter Property='Foreground' Value='#8C93A6'/></DataTrigger>" +
                "</Style.Triggers></Style></TextBlock.Style></TextBlock></DockPanel></DataTemplate>";
            var col = new DataGridTemplateColumn { Header = "Status", CellTemplate = (DataTemplate)XamlReader.Parse(xaml), Width = 230 };
            return col;
        }

        // v1.4.14: Component column = mod name + compact external-link icon (box with arrow out the top-right) right next to the name,
        // shown only when the row has a known source URL. Clicking opens the URL in the default browser.
        DataGridTemplateColumn ComponentCol()
        {
            string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:sua='clr-namespace:SwitchAutoUpdater;assembly=SwitchModsAutoUpdater'>" +
                "<sua:NameWithIconPanel>" +
                "<TextBlock Text='{Binding Component}' ToolTip='{Binding Component}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis' FontWeight='SemiBold'/>" +
                "<Button x:Name='browserLinkBtn' Tag='BrowserLink' ToolTip='{Binding BrowserLinkTip}' Cursor='Hand' Focusable='False' Background='Transparent' BorderThickness='0' Padding='0' Margin='6,0,0,0' Width='16' Height='18' VerticalAlignment='Center'>" +
                "<Button.Style><Style TargetType='Button'>" +
                "<Setter Property='Visibility' Value='Collapsed'/>" +
                "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>" +
                "<Border Background='Transparent'><Viewbox Width='13' Height='13'><Canvas Width='24' Height='24'>" +
                "<Path x:Name='extIcon' Stroke='#94A3B8' StrokeThickness='2.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Data='M18,13 V19 A2,2 0 0 1 16,21 H5 A2,2 0 0 1 3,19 V8 A2,2 0 0 1 5,6 H11 M15,3 H21 V9 M10,14 L21,3'/>" +
                "</Canvas></Viewbox></Border>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='extIcon' Property='Stroke' Value='#38BDF8'/></Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></Setter.Value></Setter>" +
                "<Style.Triggers><DataTrigger Binding='{Binding ShowBrowserLink}' Value='True'><Setter Property='Visibility' Value='Visible'/></DataTrigger></Style.Triggers>" +
                "</Style></Button.Style></Button>" +
                "</sua:NameWithIconPanel></DataTemplate>";
            var col = new DataGridTemplateColumn { Header = "Component", CellTemplate = (DataTemplate)XamlReader.Parse(xaml), Width = 230 };
            return col;
        }

        // v1.4.31: live row hover highlight (see RowStyle comment). Local values beat the DataGrid row-background coercion.
        internal static readonly Brush RowHoverBgV1431 = FrozenBrush(95, 110, 185, 255);
        internal static readonly Brush RowHoverBorderV1431 = FrozenBrush(190, 130, 200, 255);

        static void OnRowMouseEnterV1431(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var row = sender as DataGridRow;
            if (row == null) return;
            if (row.IsSelected) return;   // selected rows keep their selection color (cells paint it)
            row.SetValue(Control.BackgroundProperty, RowHoverBgV1431);
            row.SetValue(Control.BorderBrushProperty, RowHoverBorderV1431);
        }

        static void OnRowMouseLeaveV1431(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var row = sender as DataGridRow;
            if (row == null) return;
            if (Equals(row.ReadLocalValue(Control.BackgroundProperty), RowHoverBgV1431))
                row.ClearValue(Control.BackgroundProperty);
            row.ClearValue(Control.BorderBrushProperty);
        }

        /// <summary>v1.4.31 test hook: simulates the pointer entering / leaving a realized row.</summary>
        public static void SimulateRowHoverForTestV1431(DataGridRow row, bool enter)
        {
            if (row == null) return;
            if (enter) OnRowMouseEnterV1431(row, null); else OnRowMouseLeaveV1431(row, null);
        }

        // v1.7.126: disabled-row fade that leaves buttons normal.
        void OnGridLoadingRowV17126(object sender, DataGridRowEventArgs e)
        {
            var item = e.Row.Item as ComponentRow;
            if (item != null)
            {
                item.PropertyChanged -= OnRowDisabledChangedV17126;
                item.PropertyChanged += OnRowDisabledChangedV17126;
            }
            // Cells may not be realized yet at LoadingRow; apply after
            // layout at Background priority (headroom for input).
            var row = e.Row;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => ApplyDisabledFadeV17126(row)));
        }
        void OnGridUnloadingRowV17126(object sender, DataGridRowEventArgs e)
        {
            var item = e.Row.Item as ComponentRow;
            if (item != null) item.PropertyChanged -= OnRowDisabledChangedV17126;
            ClearDisabledFadeV17126(e.Row);
        }
        void OnRowDisabledChangedV17126(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != "IsDisabledState" && e.PropertyName != "IsDisabled") return;
            if (grid == null) return;
            var item = sender as ComponentRow;
            if (item == null) return;
            var row = grid.ItemContainerGenerator.ContainerFromItem(item) as DataGridRow;
            if (row != null) ApplyDisabledFadeV17126(row);
        }
        public void ApplyDisabledFadeForTestV17126(DataGridRow row) { ApplyDisabledFadeV17126(row); }
        void ApplyDisabledFadeV17126(DataGridRow row)
        {
            if (row == null) return;
            ClearDisabledFadeV17126(row);
            var item = row.Item as ComponentRow;
            if (item == null || !item.IsDisabledState) return;
            FadeNonButtonContentV17126(row);
        }
        static void ClearDisabledFadeV17126(DependencyObject root)
        {
            var el = root as UIElement;
            if (el != null && !(el is Button)
                && el.ReadLocalValue(UIElement.OpacityProperty) is double
                && (double)el.ReadLocalValue(UIElement.OpacityProperty) == 0.55)
                el.ClearValue(UIElement.OpacityProperty);
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) ClearDisabledFadeV17126(VisualTreeHelper.GetChild(root, i));
        }
        static bool SubtreeHasButtonV17126(DependencyObject root)
        {
            if (root is Button) return true;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
                if (SubtreeHasButtonV17126(VisualTreeHelper.GetChild(root, i))) return true;
            return false;
        }
        static void FadeNonButtonContentV17126(DependencyObject root)
        {
            if (root is Button) return;   // buttons stay normal
            if (!SubtreeHasButtonV17126(root))
            {
                var el = root as UIElement;
                if (el != null) el.Opacity = 0.55;
                return;   // fade this subtree once, no compounding
            }
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) FadeNonButtonContentV17126(VisualTreeHelper.GetChild(root, i));
        }

        DataGridTemplateColumn safetyCol;   // v1.4.15: header switches between "Online Risk" (Switch) and "Wi-Fi Safe" (Smash)
        public DataGridColumn SafetyColumnForTest { get { return safetyCol; } }
        DataGridTemplateColumn conflictsCol;   // v1.4.16: visible on Smash Mods page immediately between Wi-Fi Safe and Compatibility
        public DataGridColumn ConflictsColumnForTest { get { return conflictsCol; } }

        // v1.4.16: ARCropolis mod conflict status column (clickable when conflicts exist).
        DataGridTemplateColumn ConflictsCol()
        {
            string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<Grid VerticalAlignment='Center'>" +
                "<TextBlock Text='{Binding ConflictLabel}' Foreground='{Binding ConflictBrush}' ToolTip='{Binding ConflictTip}' FontSize='11.5' FontWeight='SemiBold' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'>" +
                "<TextBlock.Style><Style TargetType='TextBlock'><Setter Property='Visibility' Value='Visible'/>" +
                "<Style.Triggers><DataTrigger Binding='{Binding IsConflictClickable}' Value='True'><Setter Property='Visibility' Value='Collapsed'/></DataTrigger></Style.Triggers>" +
                "</Style></TextBlock.Style></TextBlock>" +
                "<Button Tag='ConflictInspect' Content='{Binding ConflictLabel}' ToolTip='{Binding ConflictTip}' HorizontalAlignment='Left' VerticalAlignment='Center' Padding='6,1,6,1' FontSize='11' FontWeight='SemiBold' Cursor='Hand' Focusable='False' Background='#3A2A14' Foreground='#FBBF24' BorderBrush='#92400E' BorderThickness='1'>" +
                "<Button.Style><Style TargetType='Button'>" +
                "<Setter Property='Visibility' Value='Collapsed'/>" +
                "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>" +
                "<Border CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></Setter.Value></Setter>" +
                "<Style.Triggers><DataTrigger Binding='{Binding IsConflictClickable}' Value='True'><Setter Property='Visibility' Value='Visible'/></DataTrigger></Style.Triggers>" +
                "</Style></Button.Style></Button>" +
                "</Grid></DataTemplate>";
            var col = new DataGridTemplateColumn { Header = "Conflicts", CellTemplate = (DataTemplate)XamlReader.Parse(xaml), Width = 88, MinWidth = 65 };
            return col;
        }

        // v1.4.15: color-coded Wi-Fi Safe (Smash Mods) / Online Risk (Switch Mods) column with informative tooltip.
        DataGridTemplateColumn SafetyCol()
        {
            string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<TextBlock Text='{Binding SafetyLabel}' Foreground='{Binding SafetyBrush}' ToolTip='{Binding SafetyReason}' FontSize='11.5' FontWeight='SemiBold' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>" +
                "</DataTemplate>";
            var col = new DataGridTemplateColumn { Header = "Online Risk", CellTemplate = (DataTemplate)XamlReader.Parse(xaml), Width = 94, MinWidth = 65 };
            return col;
        }

        // v1.4.14: dedicated Toggle column holding the ONE Disable/Enable button, so every toggle lines up vertically.
        DataGridTemplateColumn ToggleCol()
        {
            string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<Button x:Name='toggleBtn' Tag='DisableToggle' IsEnabled='{Binding ToggleButtonEnabledV1426}' Content='{Binding DisableToggleText}' HorizontalAlignment='Center' VerticalAlignment='Center' Margin='1' Padding='7,0,7,0' Height='20' MinWidth='54' FontSize='10.5' FontWeight='SemiBold' Cursor='Hand' BorderThickness='1' Focusable='False'>" +
                "<Button.Style><Style TargetType='Button'>" +
                "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>" +
                "<Border CornerRadius='9' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></Setter.Value></Setter>" +
                "<Setter Property='Visibility' Value='Collapsed'/>" +
                "<Setter Property='Background' Value='#2A2230'/><Setter Property='BorderBrush' Value='#5A3A44'/><Setter Property='Foreground' Value='#E3A3AE'/>" +
                "<Style.Triggers>" +
                "<DataTrigger Binding='{Binding ShowDisableToggle}' Value='True'><Setter Property='Visibility' Value='Visible'/></DataTrigger>" +
                "<DataTrigger Binding='{Binding IsDisabledState}' Value='True'><Setter Property='Background' Value='#17332B'/><Setter Property='BorderBrush' Value='#2F6B57'/><Setter Property='Foreground' Value='#7FE0B8'/></DataTrigger>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter Property='BorderBrush' Value='#9AA6BF'/></Trigger>" +
                "</Style.Triggers>" +
                "</Style></Button.Style></Button></DataTemplate>";
            var col = new DataGridTemplateColumn { Header = "Toggle", CellTemplate = (DataTemplate)XamlReader.Parse(xaml), Width = 72, MinWidth = 64 };
            return col;
        }

        // v1.3.0: Styled dark-mode per-row Update and Uninstall button columns (zero bright white default buttons).
        DataGridTemplateColumn ActionButtonCol(string label, bool isDanger)
        {
            var col = new DataGridTemplateColumn { Header = label, Width = isDanger ? 88 : 104, MinWidth = isDanger ? 84 : 96, CanUserResize = false };   // v1.4.8: fits "Link Source…"
            var tpl = new DataTemplate();
            var fef = new FrameworkElementFactory(typeof(Button));
            if (isDanger) fef.SetValue(Button.ContentProperty, label);
            else fef.SetBinding(Button.ContentProperty, new Binding("ActionButtonTextV1810"));   // v1.8.10 NSM-25: "Update", "Install" or "Link Source"
            if (!isDanger)
            {
                fef.AddHandler(UIElement.MouseEnterEvent, new System.Windows.Input.MouseEventHandler((s, e) =>
                {
                    var bb = s as Button; var rr = bb != null ? bb.DataContext as ComponentRow : null;
                    if (bb != null && rr != null && rr.ShowLinkSource) { bb.Background = LinkSourceOrangeHover; bb.BorderBrush = LinkSourceOrangeHover; }
                }));
                fef.AddHandler(UIElement.MouseLeaveEvent, new System.Windows.Input.MouseEventHandler((s, e) =>
                {
                    var bb = s as Button; if (bb == null) return;
                    bb.ClearValue(Control.BackgroundProperty); bb.ClearValue(Control.BorderBrushProperty);
                }));
            }
            fef.SetValue(Button.FontSizeProperty, 11.5);
            fef.SetValue(Button.FontWeightProperty, FontWeights.SemiBold);
            fef.SetValue(Button.PaddingProperty, new Thickness(8, 2, 8, 2));
            fef.SetValue(Button.MarginProperty, new Thickness(0, 2, 0, 2));
            fef.SetValue(Button.HeightProperty, 23.0);
            fef.SetValue(Button.CursorProperty, System.Windows.Input.Cursors.Hand);
            fef.SetValue(Button.BorderThicknessProperty, new Thickness(1));

            var btnStyle = new Style(typeof(Button));
            var bdrTpl = new ControlTemplate(typeof(Button));
            var bdrFactory = new FrameworkElementFactory(typeof(Border));
            bdrFactory.Name = "bd";
            bdrFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bdrFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bdrFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bdrFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bdrFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bdrFactory.AppendChild(cp);
            bdrTpl.VisualTree = bdrFactory;

            if (isDanger)
            {
                btnStyle.Setters.Add(new Setter(Button.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x36, 0x1E, 0x22))));
                btnStyle.Setters.Add(new Setter(Button.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(0x6E, 0x33, 0x3B))));
                btnStyle.Setters.Add(new Setter(Button.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0xFF, 0x94, 0x94))));
                var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Button.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x5A, 0x26, 0x2E))));
                hover.Setters.Add(new Setter(Button.ForegroundProperty, Brushes.White));
                btnStyle.Triggers.Add(hover);
            }
            else
            {
                btnStyle.Setters.Add(new Setter(Button.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3A))));
                btnStyle.Setters.Add(new Setter(Button.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(0x3D, 0x47, 0x5C))));
                btnStyle.Setters.Add(new Setter(Button.ForegroundProperty, Fg));
                var updTrig = new DataTrigger { Binding = new Binding("StatusKind"), Value = "update" };
                updTrig.Setters.Add(new Setter(Button.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x2B, 0x5D, 0xB8))));
                updTrig.Setters.Add(new Setter(Button.BorderBrushProperty, Accent));
                updTrig.Setters.Add(new Setter(Button.ForegroundProperty, Brushes.White));
                btnStyle.Triggers.Add(updTrig);
                var instTrigV1810 = new DataTrigger { Binding = new Binding("RowActionStateV1810"), Value = "install" };   // v1.8.10 NSM-25: not installed stays bright active
                instTrigV1810.Setters.Add(new Setter(Button.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x2B, 0x5D, 0xB8))));
                instTrigV1810.Setters.Add(new Setter(Button.BorderBrushProperty, Accent));
                instTrigV1810.Setters.Add(new Setter(Button.ForegroundProperty, Brushes.White));
                btnStyle.Triggers.Add(instTrigV1810);
                var okTrigV1810 = new DataTrigger { Binding = new Binding("RowActionStateV1810"), Value = "uptodate" };   // v1.8.10 NSM-25: confirmed up to date = grayed, still clickable
                okTrigV1810.Setters.Add(new Setter(Button.BackgroundProperty, new SolidColorBrush(UiThemeV1423.DisabledBgColor)));
                okTrigV1810.Setters.Add(new Setter(Button.BorderBrushProperty, new SolidColorBrush(UiThemeV1423.DisabledBorderColor)));
                okTrigV1810.Setters.Add(new Setter(Button.ForegroundProperty, new SolidColorBrush(UiThemeV1423.DisabledFgColor)));
                btnStyle.Triggers.Add(okTrigV1810);
                var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Button.BackgroundProperty, Accent));
                hover.Setters.Add(new Setter(Button.ForegroundProperty, Brushes.White));
                btnStyle.Triggers.Add(hover);
                // v1.4.11: unlinked rows show an orange "Link Source" button (distinct from the blue Update).
                var linkTrig = new DataTrigger { Binding = new Binding("ShowLinkSource"), Value = true };
                linkTrig.Setters.Add(new Setter(Button.BackgroundProperty, LinkSourceOrange));
                linkTrig.Setters.Add(new Setter(Button.BorderBrushProperty, LinkSourceOrangeBorder));
                linkTrig.Setters.Add(new Setter(Button.ForegroundProperty, Brushes.White));
                btnStyle.Triggers.Add(linkTrig);
                // (hover for the orange button is handled by MouseEnter/MouseLeave below: MultiDataTrigger cannot mix a
                // property condition with a binding condition)
            }
            var disTrig = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disTrig.Setters.Add(new Setter(Button.BackgroundProperty, new SolidColorBrush(UiThemeV1423.DisabledBgColor)));
            disTrig.Setters.Add(new Setter(Button.BorderBrushProperty, new SolidColorBrush(UiThemeV1423.DisabledBorderColor)));
            disTrig.Setters.Add(new Setter(Button.ForegroundProperty, new SolidColorBrush(UiThemeV1423.DisabledFgColor)));
            disTrig.Setters.Add(new Setter(UIElement.OpacityProperty, UiThemeV1423.DisabledContentOpacity));
            btnStyle.Triggers.Add(disTrig);
            btnStyle.Setters.Add(new Setter(Button.TemplateProperty, bdrTpl));
            fef.SetValue(Button.StyleProperty, btnStyle);

            if (isDanger)
                fef.AddHandler(Button.ClickEvent, new RoutedEventHandler((s, e) => OnRowUninstallClick(((FrameworkElement)s).DataContext as ComponentRow)));
            else
                fef.AddHandler(Button.ClickEvent, new RoutedEventHandler((s, e) =>
                {
                    var rr = ((FrameworkElement)s).DataContext as ComponentRow;
                    if (rr != null && rr.ShowLinkSource) OpenLinkSourceFor(rr);   // v1.4.8; v1.4.14: route cosmetic mods to GameBanana matching
                    else if (RowActionV1810.OpensUpToDatePrompt(rr)) ShowAlreadyUpToDateV1810(rr, null);   // v1.8.10 NSM-25
                    else OnRowUpdateClick(rr);
                }));

            tpl.VisualTree = fef;
            col.CellTemplate = tpl;
            return col;
        }

        // ---------------- logging ----------------
        void SetLogExpanded(bool on)
        {
            logExpanded = on;
            log.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            logToggleText.Text = on ? "▾ Live Log" : "▸ Live Log";
            if (on) log.ScrollToEnd();
        }

        // v1.4.18: Open SD Card — local SD / USB drive first, then Wi-Fi FTP via explorer.exe, else helpful message.
        public static Func<bool> OpenSdNotConnectedHookForTest = null;   // returns true if the dialog would be shown
        public Button OpenSdCardButtonForTest { get { return openSdCardBtn; } }

        void OpenSwitchSdCard()
        {
            if (EmulatorModeV200.On) { OpenEmulatorFolderV200(EmulatorModeV200.Active.SdRoot); return; }   // v2.0.0
            if (openSdCardBtn != null) openSdCardBtn.IsEnabled = false;
            var settings = AppSettings.Load();
            System.Threading.Tasks.Task.Run(() =>
            {
                OpenSdTarget t;
                try { t = OpenSdCard.Detect(settings, null, null, new List<string>()); }
                catch { t = new OpenSdTarget(); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (openSdCardBtn != null) openSdCardBtn.IsEnabled = true;
                    UpdateOfflineDisabledControlsV1510();   // v1.5.10: stay grayed out if still offline
                    if (!t.Found)
                    {
                        AppendLog("Open SD Card: no connected Switch detected.");
                        if (OpenSdNotConnectedHookForTest != null) { OpenSdNotConnectedHookForTest(); return; }
                        ShowOpenDrivePickerV1749();   // v1.7.52: offer other removable drives
                        return;
                    }
                    bool ok = OpenSdCard.Launch(t);
                    // Never log t.ExplorerArgument (it can contain the FTP login).
                    AppendLog(ok ? "Opened the Switch SD card root in File Explorer (" + t.DisplayDescription + ")."
                                 : "Could not open the Switch SD card in File Explorer (" + t.DisplayDescription + ").");
                }));
            });
        }

        void AppendLog(string text)
        {
            if (text == null) return;
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => AppendLog(text))); return; }
            string stamp = DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
            foreach (string l in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (l.TrimEnd().Length == 0) continue;
                log.AppendText("[" + stamp + "] " + l.TrimEnd() + "\r\n");
            }
            log.ScrollToEnd();
            if (logSummaryText != null)
            {
                string last = null;
                foreach (string l in text.Replace("\r\n", "\n").Split('\n')) if (l.Trim().Length > 0) last = l.Trim();
                if (last != null) { logSummaryText.Text = stamp + "  " + last; logSummaryText.ToolTip = last; }
            }
            WriteLogFileV189("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + text.TrimEnd() + "\r\n");   // v1.8.9: off the UI thread
        }

        void SetBusy(bool on, string what)
        {
            busy = on;
            busyText.Text = on ? ("⏳ " + what + "…") : "";
            UpdateEjectSdButtonV154();   // v1.5.4: never allow ejecting mid-operation
            ApplyBusyButtonStatesV1435();   // v1.4.35: only gray out the buttons that actually conflict with the current scan / write
            UpdateSleepGuardV159();   // v1.5.9
            UpdateFixArchiveButtonV159();
            SyncProgressPillV213();   // v2.1.3: installs / updates / syncs show in the bottom-right pill
        }

        // v1.7.73: app version badge green when up to date, orange when an
        // update is available, neutral while unknown/failed (like FW/SSBU badges).
        void ApplyAppUpdateResultV1773(RemoteSources.Result rr)
        {
            if (rr == null) return;
            if (appUpdateText != null)
            {
                appUpdateText.Text = rr.AppText;
                appUpdateText.Foreground = !rr.AppUpdateKnown ? Muted : (rr.AppUpdateAvailable ? Amber : Green);
            }
            if (appUpdateBtn != null)
            {
                appUpdateBtn.Background = rr.AppUpdateAvailable ? Accent : Panel2;
                appUpdateBtn.Content = rr.AppUpdateAvailable ? "Update App!" : "Update App";
            }
        }

        // v1.7.81: ONE refresh path for app-version status. Utilities
        // Check for Updates (RemoteSources), Update App / Check Again
        // (SelfUpdateDialog), startup popup check, and the inactivity
        // check all land here so badge + button never go stale.
        public void ApplyAppReleaseInfoV1781(AppReleaseInfo info)
        {
            if (info == null) return;
            var rr = new RemoteSources.Result();
            if (!string.IsNullOrEmpty(info.Error))
            {
                rr.AppText = "App version: v" + RemoteSources.AppVersion + " (update check failed)";
            }
            else if (info.UpdateAvailable)
            {
                rr.AppUpdateAvailable = true; rr.AppUpdateKnown = true;
                rr.AppText = "App version: v" + RemoteSources.AppVersion + " (update " + info.LatestTag + " available)";
            }
            else
            {
                rr.AppUpdateKnown = true;
                rr.AppText = "App version: v" + RemoteSources.AppVersion + " (up to date)";
            }
            ApplyAppUpdateResultV1773(rr);
        }
        public void ApplyAppReleaseInfoForTestV1781(AppReleaseInfo info) { ApplyAppReleaseInfoV1781(info); }


        // v1.7.98: startup update gate. Eric: check for an app update and
        // restart right away BEFORE loading mods; if nothing is found
        // within 5 seconds, resume startup. Mod loading (launch hydration
        // + scan, plus any scan triggered meanwhile) is deferred while
        // the gate is pending. Auto-update taking over keeps the gate
        // closed until the swap/relaunch or a failure (then popup +
        // release); popup/no-update/error release immediately; a check
        // still running at 5s releases on timeout (a late auto-update
        // then falls back to the existing busy-wait).
        public const int StartupGateTimeoutMsV1798 = 5000;
        bool startupGatePendingV1798 = false;
        bool startupAfterRenderDeferredV1798 = false;
        string deferredScanLabelV1798 = null;
        string deferredScanModeV1798 = null;
        bool deferredScanPublishV1798 = false;
        string deferredScanArgsV1798 = "-Mode Check";
        System.Windows.Threading.DispatcherTimer startupGateTimerV1798;
        public static bool ShouldReleaseStartupGateV1798(long elapsedMs, bool checkResolved, bool autoUpdateHandled)
        {
            if (autoUpdateHandled) return false;   // installing/restarts first
            return checkResolved || elapsedMs >= StartupGateTimeoutMsV1798;
        }
        public bool StartupGatePendingForTestV1798 { get { return startupGatePendingV1798; } }
        public bool StartupAfterRenderDeferredForTestV1798 { get { return startupAfterRenderDeferredV1798; } }
        public string DeferredScanLabelForTestV1798 { get { return deferredScanLabelV1798; } }
        public void ArmStartupGateForTestV1798() { startupGatePendingV1798 = true; }
        public void StartupAfterRenderForTestV1798() { StartupAfterRender(); }
        public string ReleaseStartupGateForTestV1798() { return ReleaseStartupGateV1798("test", false); }
        public void DeferScanForTestV1798() { RunUniversalScan("Gate test scan", null, false); }
        void ArmStartupUpdateGateV1798()
        {
            startupGatePendingV1798 = true;
            AppendLog("Checking for app update before loading mods (up to 5 seconds)...");
            if (startupGateTimerV1798 != null) startupGateTimerV1798.Stop();
            startupGateTimerV1798 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(StartupGateTimeoutMsV1798) };
            startupGateTimerV1798.Tick += (s, e) =>
            {
                startupGateTimerV1798.Stop();
                if (ShouldReleaseStartupGateV1798(StartupGateTimeoutMsV1798, false, autoUpdateOnStartRunningV1782))
                    ReleaseStartupGateV1798("no update found within 5 seconds", true);
            };
            startupGateTimerV1798.Start();
        }
        // Returns the deferred scan label (or "startup") for tests/logging.
        string ReleaseStartupGateV1798(string reason, bool executeDeferred)
        {
            if (!startupGatePendingV1798) return null;
            startupGatePendingV1798 = false;
            if (startupGateTimerV1798 != null) startupGateTimerV1798.Stop();
            bool runStartup = startupAfterRenderDeferredV1798;
            startupAfterRenderDeferredV1798 = false;
            string label = deferredScanLabelV1798;
            string mode = deferredScanModeV1798;
            bool publish = deferredScanPublishV1798;
            string args = deferredScanArgsV1798;
            deferredScanLabelV1798 = null; deferredScanModeV1798 = null;
            AppendLog("Startup update gate released (" + reason + "); loading mods.");
            if (executeDeferred)
            {
                if (runStartup) StartupAfterRender();
                else if (label != null) RunUniversalScan(label, mode, publish, args);
            }
            return runStartup ? "startup" : label;
        }
        void OnStartupGateResolvedV1798(bool autoUpdateHandled)
        {
            if (autoUpdateHandled)
            {
                if (startupGateTimerV1798 != null) startupGateTimerV1798.Stop();
                AppendLog("App update found; installing before loading mods.");
                return;   // gate stays closed until swap or failure release
            }
            ReleaseStartupGateV1798("update check finished", true);
        }

        // v1.7.82: auto-update on start (tick box next to Update App, ON by
        // default). Pure decision for tests: install only when ticked, an
        // update is available, a package exists, and the check did not error.
        public static bool ShouldAutoUpdateV1782(bool prefOn, bool updateAvailable, bool hasPackage, string error)
        {
            return prefOn && updateAvailable && hasPackage && string.IsNullOrEmpty(error);
        }
        bool autoUpdateOnStartRunningV1782 = false;
        // Returns true when auto-update takes over (popup suppressed). Waits
        // out a busy state (startup scan / writes) instead of swapping the
        // exe mid-operation; if still busy after ~5 minutes, or staging
        // fails, falls back to the popup + log — never silent.
        bool TryAutoUpdateOnStartV1782(AppReleaseInfo info)
        {
            if (info == null || !ShouldAutoUpdateV1782(UiPrefsV166.AutoUpdateOnStartV1782, info.UpdateAvailable, info.HasInstallPackage, info.Error)) return false;
            // v1.7.92: loop guard - same tag already attempted within 24h
            // (swap evidently did not take); popup + log instead of looping.
            try
            {
                if (SelfUpdater.AutoUpdateLoopBlockedV1792(UiPrefsV166.AutoUpdateAttemptTagV1792, UiPrefsV166.AutoUpdateAttemptUtcV1792, info.LatestTag, DateTime.UtcNow))
                {
                    AppendLog("Auto-update on start: " + info.LatestTag + " was already attempted recently but the app is still v" + RemoteSources.AppVersion + " (swap may be blocked - locked/not-writable exe? see %TEMP%\\sua_selfupdate_error.log). Not auto-retrying; showing update popup for manual install.");
                    return false;
                }
            }
            catch { }
            if (autoUpdateOnStartRunningV1782) return true;
            autoUpdateOnStartRunningV1782 = true;
            AppendLog("Auto-update on start: " + info.LatestTag + " available (installed v" + RemoteSources.AppVersion + "); will download and install automatically.");
            int waits = 0;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            Action attemptV1798 = null;
            attemptV1798 = () =>
            {
                if (busy || MutatingBusyV1435)
                {
                    if (++waits < 60) return;   // ~5 minutes max
                    timer.Stop();
                    autoUpdateOnStartRunningV1782 = false;
                    AppendLog("Auto-update on start: app still busy, not installing automatically; showing update popup instead.");
                    ReleaseStartupGateV1798("auto-update gave up (busy)", true);   // v1.7.98
                    try { AppUpdatePopupV1757.ShowUpdatePopupV182(this, info.LatestTag, () => OpenSelfUpdateDialog()); } catch { }
                    return;
                }
                timer.Stop();
                var target1791 = info;
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    string tempDir = ""; string stagedExe = "", stagedCat = "", err = ""; bool ok = false;
                    // v1.7.92: fresh no-cache re-check right before staging
                    // (after any busy wait) and again after download; if a
                    // newer release appeared, re-target and stage that
                    // instead — one restart, straight to latest. Cap loops.
                    for (int attempt1791 = 0; attempt1791 < 3; attempt1791++)
                    {
                        try
                        {
                            var fresh1791 = SelfUpdater.CheckLatest();
                            var best1791 = SelfUpdater.FreshestV1791(target1791, fresh1791);
                            if (!object.ReferenceEquals(best1791, target1791))
                            {
                                AppendLog("Auto-update on start: newer release " + best1791.LatestTag + " found on fresh re-check (was " + target1791.LatestTag + "); installing latest directly.");
                                target1791 = best1791;
                                Dispatcher.BeginInvoke(new Action(() => ApplyAppReleaseInfoV1781(target1791)));
                            }
                        }
                        catch { }
                        AppendLog("Auto-update on start: downloading " + target1791.DownloadUrl + (target1791.UsesExeFallback ? " (standalone exe fallback)" : "") + " …");
                        tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sua_app_update_" + Guid.NewGuid().ToString("N"));
                        ok = false;
                        try { ok = SelfUpdater.StageRelease(target1791, tempDir, out stagedExe, out stagedCat, out err); }
                        catch (Exception ex) { stagedExe = ""; stagedCat = ""; err = ex.Message; }
                        if (!ok) break;
                        bool superseded1791 = false;
                        try
                        {
                            var after1791 = SelfUpdater.CheckLatest();
                            var bestAfter1791 = SelfUpdater.FreshestV1791(target1791, after1791);
                            if (!object.ReferenceEquals(bestAfter1791, target1791))
                            {
                                AppendLog("Auto-update on start: " + bestAfter1791.LatestTag + " published during download of " + target1791.LatestTag + "; discarding intermediate and installing latest instead.");
                                target1791 = bestAfter1791; superseded1791 = true;
                            }
                        }
                        catch { }
                        if (!superseded1791) break;
                    }
                    var finalInfo1791 = target1791;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!ok)
                        {
                            autoUpdateOnStartRunningV1782 = false;
                            AppendLog("Auto-update on start failed: " + err + " Showing update popup instead.");
                            ReleaseStartupGateV1798("auto-update failed", true);   // v1.7.98: mods load now
                            try { AppUpdatePopupV1757.ShowUpdatePopupV182(this, finalInfo1791.LatestTag, () => OpenSelfUpdateDialog()); } catch { }
                            return;
                        }
                        AppendLog("Auto-update on start: downloaded " + finalInfo1791.LatestTag + "; swapping executable and relaunching…");
                        SelfUpdater.LaunchSwapAndExit(stagedExe, stagedCat, tempDir, finalInfo1791.LatestTag);   // v1.7.92
                    }));
                });
            };
            timer.Tick += (s, e) => attemptV1798();
            timer.Start();
            attemptV1798();   // v1.7.98: right away, no initial 5s timer wait
            return true;
        }

        // v1.7.81: automatic silent app-update check after 30 minutes of
        // inactivity (did not exist before; only startup + manual checks).
        public static readonly TimeSpan AppUpdateInactivityIntervalV1781 = TimeSpan.FromMinutes(30);
        DateTime lastInteractionV1781 = DateTime.UtcNow;
        bool appUpdateIdleCheckRunningV1781 = false;
        System.Windows.Threading.DispatcherTimer appUpdateIdleTimerV1781;
        public static bool ShouldIdleCheckV1781(DateTime lastInteractionUtc, DateTime nowUtc, bool busy, bool alreadyRunning)
        {
            return !busy && !alreadyRunning && (nowUtc - lastInteractionUtc) >= AppUpdateInactivityIntervalV1781;
        }
        void StartAppUpdateInactivityCheckV1781()
        {
            if (isTestMode || Program.SelfTestRunV1422 || appUpdateIdleTimerV1781 != null) return;
            lastInteractionV1781 = DateTime.UtcNow;
            PreviewMouseDown += (s, e) => lastInteractionV1781 = DateTime.UtcNow;
            PreviewKeyDown += (s, e) => lastInteractionV1781 = DateTime.UtcNow;
            MouseMove += (s, e) => lastInteractionV1781 = DateTime.UtcNow;
            Activated += (s, e) => lastInteractionV1781 = DateTime.UtcNow;
            appUpdateIdleTimerV1781 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            appUpdateIdleTimerV1781.Tick += (s, e) =>
            {
                if (!ShouldIdleCheckV1781(lastInteractionV1781, DateTime.UtcNow, busy, appUpdateIdleCheckRunningV1781)) return;
                appUpdateIdleCheckRunningV1781 = true;
                lastInteractionV1781 = DateTime.UtcNow;   // next check after another 30 idle minutes
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    AppReleaseInfo info = null;
                    try { info = SelfUpdater.CheckLatest(); } catch { }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        appUpdateIdleCheckRunningV1781 = false;
                        if (info == null) return;
                        ApplyAppReleaseInfoV1781(info);
                        // Popup per existing rules (dismissed tag respected).
                        try
                        {
                            string dismissed = "";
                            try { dismissed = AppSettings.Load().DismissedAppUpdateTag ?? ""; } catch { }
                            if (AppUpdatePopupV1757.ShouldShow(info.LatestTag, dismissed, info.UpdateAvailable) && string.IsNullOrEmpty(info.Error))
                            {
                                AppendLog("App update available: " + info.LatestTag + " (installed v" + RemoteSources.AppVersion + ").");
                                AppUpdatePopupV1757.ShowUpdatePopupV182(this, info.LatestTag, () => OpenSelfUpdateDialog());
                            }
                        }
                        catch { }
                    }));
                });
            };
            appUpdateIdleTimerV1781.Start();
        }

        // v1.4.23: Start the offline-first scan immediately without waiting on RemoteSources; run RemoteSources in parallel.
        void RunCheckWithRemoteSources(string label, string args, bool publish)
        {
            if (externalWriteV1435) return;   // v1.4.35
            if (busy && !scanLoading) return;
            Task.Factory.StartNew(() =>
            {
                RemoteSources.Result rr;
                try { rr = RemoteSources.Run(); }
                catch (Exception ex) { rr = new RemoteSources.Result(); rr.Log.Add("Remote sources/self-update check skipped: " + ex.Message); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    foreach (var l in rr.Log) AppendLog(l);
                    sourcesText.Text = rr.SourcesText;
                    ApplyAppUpdateResultV1773(rr);
                }));
            });
            RunUniversalScan(label, null, publish, args);
        }

        string scanModeOverride = null;
        public int FullScanCountForTest { get; private set; }   // v1.4.17: tracks full RunUniversalScan invocations

        // Scans the Switch (Wi-Fi FTP or SD drive), detects installed components from sources_catalog.json,
        // compares with GitHub / GameBanana, and streams rows into the table progressively (v1.3.6).
        // Falls back to switch_updater.ps1 if no source is reachable.
        void RunUniversalScan(string label, string modeOverride, bool publish, string fallbackArgs = "-Mode Check")
        {
            if (startupGatePendingV1798)
            {
                // v1.7.98: defer (latest wins) until the startup update
                // gate releases; dropped if launch startup also deferred.
                deferredScanLabelV1798 = label; deferredScanModeV1798 = modeOverride;
                deferredScanPublishV1798 = publish; deferredScanArgsV1798 = fallbackArgs;
                AppendLog("Mod scan deferred until startup update check finishes: " + label);
                return;
            }
            if (externalWriteV1435) return;            // v1.4.35: an install is writing to the Switch / SD card
            if (busy && !scanLoading) return;          // another non-scan operation is running
            FullScanCountForTest++;
            if (scanLoading) CancelActiveScan("restarted");
            if (bgRunningV165) CancelBgPreloadV165(bgPageV165 == activePage ? "foreground scan of the same page" : "active page scan has priority", false);   // v1.6.5: never compete with the active page for SD / FTP I/O
            AppPage targetPage = activePage;
            scanPage = targetPage;
            var cts = new System.Threading.CancellationTokenSource();
            scanCts = cts;
            int gen = ++scanGeneration;
            var token = cts.Token;
            scanLoading = true;
            UpdateDisconnectedListUiV152();   // v1.7.52: refresh empty/no-mods overlay
            if ((!isTestMode && !Program.SelfTestRunV1422) || ArcEarlySourceHookForTest != null) StartEarlyArcProfileFetchV1422("scan");   // v1.4.22: read ARCropolis config before crawling mods
            SetBusy(true, label);
            EnableDuringScan();
            StartProgress(targetPage);
            AppendLog("=== " + label + " (" + (targetPage == AppPage.Smash ? "Smash Mods" : "Switch Mods") + ") ===");
            var pageRows = targetPage == AppPage.Smash ? smashRows : switchRows;
            SnapshotOnlineColumnsV1425(pageRows);   // v1.4.25: remember values so Cancel can restore them
            if (pageRows.Count == 0)
            {
                HydrateCachedRowsV1423(targetPage, false);
                SnapshotOnlineColumnsV1425(pageRows);   // v1.4.25
                ModListCacheV1423.MarkRowsLoading(pageRows);
            }
            else ModListCacheV1423.MarkRowsLoading(pageRows);
            bool hadCachedRows = pageRows.Count > 0;
            if (!hadCachedRows && targetPage == activePage) { allRows.Clear(); ResetLiveView(); UpdateSummary(); }
            if (isSwitchDisconnectedV152) UpdateDisconnectedListUiV152();   // v1.5.13: offline panel stays continuously visible during background refresh

            var scanUi189 = NewScanUiQueueV189();   // v1.8.9: ordered, coalesced Background-priority UI updates
            LowPriorityWorkerV189.Start("SuaScanV189", () =>
            {
                var log = new List<string>();
                string hkCombo = "", hkSrc = "";
                ScanResult scan = null;
                string kind = "";
                ConsoleVersions cv = null;
                ISwitchFs fs = null;
                List<string> missingEssentials = null;
                int smashDetectedCore = -1;   // Smasher Essentials Kit: detected core Smash essentials (-1 = unknown)
                try
                {
                    var settings = AppSettings.Load();
                    if (BgSourceHookForTestV165 != null) { fs = BgSourceHookForTestV165(); kind = "sd"; }   // v1.6.5 test hook (isolated temp SD)
                    else fs = SwitchScanner.OpenSource(settings, modeOverride ?? scanModeOverride, log, out kind);
                    if (token.IsCancellationRequested) return;
                    try { cv = ConsoleVersionDetector.Detect(fs); log.AddRange(cv.Log); } catch (Exception ex) { log.Add("Version detection failed: " + ex.Message); }
                    if (fs != null)
                    {
                        // v1.3.6: Starter Essentials check (same definitions as the Smart Starter Essentials wizard).
                        try
                        {
                            var tgt = PushEngine.Wrap(fs, null);
                            if (tgt != null && EmulatorModeV200.On) missingEssentials = EmulatorKitsV200.MissingCore(tgt, targetPage == AppPage.Smash);   // v2.0.0
                            else if (tgt != null) missingEssentials = targetPage == AppPage.Smash ? SmashStarterKit.MissingCore(tgt) : StarterEssentials.Detect(tgt).Where(e => !e.Installed).Select(e => e.Name).ToList();
                                if (targetPage == AppPage.Smash && tgt != null) smashDetectedCore = SmashStarterKitDetectV169.DetectedCoreCount(tgt);
                        }
                        catch { }
                        ScanScope pageScope = targetPage == AppPage.Smash ? ScanScope.SmashOnly : ScanScope.SwitchOnly;
                        ProfileSync.SyncProfileFromSwitch(fs, null, log);
                        scan = SwitchScanner.Scan(fs, pageScope);
                        if (BgAfterLocalScanHookForTestV165 != null) BgAfterLocalScanHookForTestV165(scan);   // v1.6.5 test hook
                        log.AddRange(scan.Log);
                        var ftp = fs as FtpFs;
                        if (ftp != null) { scan.FtpIp = ftp.Ip; }
                        foreach (var cfg in new[] { "config/ultrahand/config.ini", "config/tesla/config.ini" })
                        {
                            try
                            {
                                var cb = fs.ReadBytes(cfg, 65536);
                                if (cb == null) continue;
                                var hm = Regex.Match(Encoding.UTF8.GetString(cb), @"(?im)^\s*key_combo\s*=\s*(\S+)");
                                if (hm.Success) { hkCombo = hm.Groups[1].Value.Trim(); hkSrc = "/" + cfg; break; }
                            }
                            catch { }
                        }
                    }
                }
                catch (Exception ex) { log.Add("Scan failed: " + ex.Message); }

                if (token.IsCancellationRequested) return;

                if (scan == null || !scan.Ok)
                {
                    scanUi189.Post(new Action(() =>
                    {
                        if (gen != scanGeneration) return;
                        AppendLogsV189(log);
                        StopProgress(null);
                        scanText.Text = "Last scanned: nothing reachable"; scanText.ToolTip = NotConnectedMsg;
                        NoteConnOfflineV1438();   // v1.4.38
                        EnterDisconnectedListStateV152();   // v1.5.2
                        scanLoading = false;   // v1.6.7: clear before SetBusy so buttons are re-enabled correctly
                        UpdateDisconnectedListUiV152();   // v1.7.52: refresh empty/no-mods overlay
                        SetBusy(false, null);
                        if (targetPage == AppPage.Switch && File.Exists(Program.ScriptPath)) RunScript(label + " (backend fallback)", fallbackArgs, true);
                        else { SetLink(false, null); AppendLog(NotConnectedMsg + ", or insert the Switch SD card into this PC."); }
                    }));
                    return;
                }

                // Connected: show header info and switch the progress bar to determinate.
                var scanRef = scan; var cvRef = cv; string kindRef = kind; var missingRef = missingEssentials; var smashDetectedRef = smashDetectedCore;
                scanUi189.Post(new Action(() =>
                {
                    if (gen != scanGeneration) return;
                    AppendLogsV189(log);
                    log.Clear();
                    overlayHotkey = hkCombo; overlayHotkeySource = hkSrc;
                    if (connectBanner != null) connectBanner.Visibility = Visibility.Collapsed;
                    scanText.Text = "Last scanned: " + (kindRef == "ftp" ? "Wi-Fi FTP (" + scanRef.SourceDescription + ")" : kindRef == "sd" ? "SD card (" + scanRef.SourceDescription + ")" : scanRef.SourceDescription) + (targetPage == AppPage.Switch ? " · patches: " + scanRef.PatchStyle : " · Smash Mods"); scanText.ToolTip = scanRef.SourceDescription + (targetPage == AppPage.Switch ? (" · patches: " + scanRef.PatchStyle) : " · Smash Mods");
                    if (kindRef == "ftp") { lastFtpEndpoint = scanRef.FtpIp + ":5000"; SetLink(true, lastFtpEndpoint); }
                    else if (kindRef == "sd") { linkText.Text = "● " + SwitchTargetV151.Sd(SwitchTargetPickerV151.NormRoot(scanRef.SourceDescription.StartsWith("SD card drive ", StringComparison.Ordinal) ? scanRef.SourceDescription.Substring(14) : scanRef.SourceDescription)).Label + " — connected (" + scanRef.SourceDescription + ")"; linkText.Foreground = Green; linkOnline = false; ExitDisconnectedListStateV152(false); }
                    NoteConnSourceV1438(kindRef, scanRef.SourceDescription, lastFtpEndpoint);   // v1.4.38
                    if (EmulatorModeV200.On) { scanText.Text = "Last scanned: " + EmulatorModeV200.Active.Name + " emulator"; ApplyEmulatorLinkV200(); }   // v2.0.0
                    ReconcileConnectedUiAfterScanV167(kindRef);   // v1.6.7: SD/FTP found by the scan => leave the disconnected state even if the monitor had marked Offline
                    // v1.7.81: badges AFTER Exit/Reconcile. UpdateVersionBadges early-returns
                    // "Not detected" while disconnected, so applying cv before leaving that
                    // state (the old order) left FW/SSBU stuck on Not detected with SD connected.
                    if (cvRef != null) UpdateVersionBadges(cvRef);
                    if (targetPage == AppPage.Smash) smashDetectedCoreCountV169 = smashDetectedRef;
                    ApplyStarterCta(missingRef, targetPage);
                }));

                var known = ReleaseChecker.LoadKnownVersions();
                var opt = new ProgressiveBuildOptions { Cancel = token, Parallelism = 6, QueryRemote = true };
                if (BgBeforeResolveHookForTestV165 != null) opt.BeforeResolveForTest = BgBeforeResolveHookForTestV165;   // v1.6.5 test hook
                opt.OnTotal = total => scanUi189.Post(new Action(() => { if (gen == scanGeneration) SetProgressTotal(total); }));
                var rowMapV1423 = new Dictionary<ComponentRow, ComponentRow>();
                Dictionary<string, ComponentRow> rowIndex189 = null;
                opt.OnLocalRow = (row, idx, total) => scanUi189.Post(new Action(() =>
                {
                    if (gen != scanGeneration || token.IsCancellationRequested) return;
                    string rkey = ModListCacheV1423.RowIdentityKey(row);
                    ComponentRow existing = null;
                    if (hadCachedRows && rkey.Length > 0)
                    {
                        if (rowIndex189 == null) rowIndex189 = RowIndexV189(pageRows);
                        rowIndex189.TryGetValue(rkey, out existing);
                        if (existing == null) rowIndex189[rkey] = row;
                    }
                    if (existing != null) { existing.CopyFrom(row); rowMapV1423[row] = existing; }
                    else
                    {
                        pageRows.Add(row);
                        rowMapV1423[row] = row;
                        if (targetPage == activePage) { allRows.Add(row); AddToLiveView(row); }
                    }
                    progDone = idx; progTotal = total; progPhase = "local";
                    scanChromeProgressV189 = true;
                    if (targetPage == activePage) { scanChromePillsV189 = true; scanChromeSummaryV189 = true; scanChromeGalleryV189 = true; }
                }));
                opt.OnResolvedRow = (row, done, total) => scanUi189.Post(new Action(() =>
                {
                    if (gen != scanGeneration || token.IsCancellationRequested) return;
                    ComponentRow bound;
                    if (rowMapV1423.TryGetValue(row, out bound) && !ReferenceEquals(bound, row)) bound.CopyFrom(row);
                    progDone = done; progTotal = total; progPhase = "remote";
                    scanChromeProgressV189 = true;
                    if (targetPage == activePage) { scanChromeSummaryV189 = true; scanChromePushV189 = true; }
                }));

                ProgressiveBuildResult pr;
                try { pr = ProgressiveRowBuilder.Build(scan, known, log, opt); }
                catch (Exception ex) { log.Add("Progressive load failed: " + ex.Message); pr = new ProgressiveBuildResult { Rows = ReleaseChecker.BuildRows(scan, known, true, log) }; }

                if (token.IsCancellationRequested || pr.Cancelled) return;

                try { if (cvRef != null) CompatEvaluator.Apply(pr.Rows, scan, cvRef, true); } catch (Exception ex) { log.Add("Compatibility check failed: " + ex.Message); }
                var finalRows = pr.Rows;
                scanUi189.Post(new Action(() =>
                {
                    if (gen != scanGeneration || token.IsCancellationRequested) return;
                    FlushScanChromeV189();
                    AppendLogsV189(log);
                    var reconciled = ModListCacheV1423.ReconcileInPlace(pageRows, finalRows,
                        added => { if (targetPage == activePage) { allRows.Add(added); AddToLiveView(added); } },
                        removed => { if (targetPage == activePage) { allRows.Remove(removed); viewRows.Remove(removed); } });
                    if (targetPage == AppPage.Smash) smashScanned = true; else switchScanned = true;
                    ModListCacheV1423.Save(targetPage == AppPage.Smash, reconciled);
                    if (targetPage == activePage)
                    {
                        if (!liveViewInit || liveViewPage != activePage) { allRows.Clear(); allRows.AddRange(reconciled); SyncLiveView(); }
                        else { allRows.Clear(); allRows.AddRange(reconciled); RefreshRowFilterIfActive(); }
                        BuildFilterPills();
                        UpdateSummary();
                        UpdatePushButton();
                    }
                    UpdateOverlayBanner(true);
                    RecheckOverlayPresenceV1511();   // v1.5.11
                    scanText.Text = scanText.Text + " · " + finalRows.Count + " item" + (finalRows.Count == 1 ? "" : "s") + " loaded";
                    checkedText.Text = "Last checked: " + DateTime.Now.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture); checkedText.ToolTip = "Last checked " + DateTime.Now.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture);
                    double secs = scanWatch.Elapsed.TotalSeconds;
                    scanLoading = false;   // v1.6.7: clear BEFORE SetBusy so the button refresh sees the finished scan
                    UpdateDisconnectedListUiV152();   // v1.7.52: refresh empty/no-mods overlay (v1.7.89: also rebuilds gallery)
                    if (targetPage == activePage) RefreshGalleryV1780();   // v1.7.89: gallery must show landed rows
                    SetBusy(false, null);   // re-evaluates scan-dependent buttons (Check / Scan / Push / Offline Push / Ping) + Fix SD Archive Bits
                    StopProgress("Loaded " + finalRows.Count + " item" + (finalRows.Count == 1 ? "" : "s") + " in " + secs.ToString("0.0", CultureInfo.InvariantCulture) + "s");
                    if (targetPage == AppPage.Smash) StartBackgroundConflictScan();
                    if (targetPage == AppPage.Smash) StartQuickOnlyDeepScansV2219();   // v2.2.19
                    MaybeVerifyAfterCheckV2223(targetPage == AppPage.Switch);   // v2.2.23
                    ProfileSync.SyncAsync(OpenSwitchFunc(), new List<ComponentRow>(switchRows), new List<ComponentRow>(smashRows), lastFtpEndpoint);
                    RefreshHeartbeatAsync();
                    if (publish && File.Exists(Program.ScriptPath))
                        RunScript("Publish status to Switch overlay", "-Mode Check -PublishStatus", false);
                    OnForegroundScanFinishedV165(targetPage, true);   // v1.6.5: then quietly preload the other page
                    QueueProfileSyncV190();   // v1.9.0
                    if (EmulatorModeV200.On) UpdateEmulatorBannerV200();   // v2.0.0
                }));
            });
        }

        // ---------------- v1.3.6: progressive loading helpers ----------------
        void CancelActiveScan(string why)
        {
            if (scanCts != null) { try { scanCts.Cancel(); } catch { } }
            scanGeneration++;
            if (scanLoading) AppendLog("Scan " + why + " — previous background scan cancelled.");
            scanLoading = false;
            UpdateDisconnectedListUiV152();   // v1.7.52: refresh empty/no-mods overlay
            if (why != "restarted") RestoreLoadingRowsV1425();   // v1.4.25
        }

        // ---------------- v1.4.25: Cancel button for in-progress scans / update checks / conflict scans ----------------
        Button cancelScanBtnV1425;
        System.Threading.CancellationTokenSource conflictCtsV1425;
        readonly Dictionary<ComponentRow, string[]> preLoadingSnapshotV1425 = new Dictionary<ComponentRow, string[]>();
        public int UserCancelCountForTestV1425 { get; private set; }
        public Button CancelScanButtonForTest { get { return cancelScanBtnV1425; } }
        public bool ScanLoadingForTest { get { return scanLoading; } }
        public bool BusyForTest { get { return busy; } }
        public bool ScanTokenCancelledForTest { get { return scanCts != null && scanCts.IsCancellationRequested; } }
        public bool ToolbarButtonsEnabledForTest { get { return buttons.Where(b => b != null && b.Visibility == Visibility.Visible).All(b => b.IsEnabled); } }
        public System.Threading.CancellationToken ConflictTokenForTest { get { return conflictCtsV1425 != null ? conflictCtsV1425.Token : System.Threading.CancellationToken.None; } }

        void SnapshotOnlineColumnsV1425(IEnumerable<ComponentRow> rows)
        {
            preLoadingSnapshotV1425.Clear();
            if (rows == null) return;
            foreach (var r in rows)
            {
                if (r == null) continue;
                if (r.Latest == ModListCacheV1423.LoadingText || r.Status == ModListCacheV1423.LoadingText) continue;
                preLoadingSnapshotV1425[r] = new[] { r.Latest, r.Status, r.StatusKind, r.Compat };
            }
        }

        int RestoreLoadingRowsV1425()
        {
            int restored = 0;
            string L = ModListCacheV1423.LoadingText;
            foreach (var r in switchRows.Concat(smashRows).Concat(allRows).Distinct().ToList())
            {
                if (r == null) continue;
                bool loading = r.Latest == L || r.Status == L || r.Compat == L || r.StatusKind == "checking";
                if (!loading) continue;
                string[] snap;
                preLoadingSnapshotV1425.TryGetValue(r, out snap);
                if (r.Latest == L) r.Latest = snap != null && snap[0] != L && !string.IsNullOrEmpty(snap[0]) ? snap[0] : "—";
                if (r.Status == L || r.StatusKind == "checking")
                {
                    if (snap != null && snap[1] != L && !string.IsNullOrEmpty(snap[1])) { r.Status = snap[1]; r.StatusKind = snap[2]; }
                    else { r.Status = "Cancelled"; r.StatusKind = "none"; }
                }
                if (r.Compat == L) r.Compat = snap != null && snap[3] != L && !string.IsNullOrEmpty(snap[3]) ? snap[3] : "—";
                restored++;
            }
            preLoadingSnapshotV1425.Clear();
            return restored;
        }

        void CancelScanByUserV1425()
        {
            bool any = scanLoading || busy || (progressStrip != null && progressStrip.Visibility == Visibility.Visible);
            if (!any) return;
            UserCancelCountForTestV1425++;
            string pageName = scanPage == AppPage.Smash ? "Smash Mods" : "Switch Mods";
            if (scanCts != null) { try { scanCts.Cancel(); } catch { } }
            if (conflictCtsV1425 != null) { try { conflictCtsV1425.Cancel(); } catch { } }
            scanGeneration++;
            scanLoading = false;
            UpdateDisconnectedListUiV152();   // v1.7.52: refresh empty/no-mods overlay
            int restored = RestoreLoadingRowsV1425();
            SetBusy(false, null);
            StopProgress("Cancelled");
            if (busyText != null) { busyText.Text = "Cancelled"; busyText.Foreground = Amber; }
            try { BuildFilterPills(); UpdateSummary(); } catch { }
            CancelArcPresetLoadingV1426();   // v1.4.26
            CancelBgPreloadV165("cancelled by user", false);   // v1.6.5
            AppendLog("Scan / update check cancelled by user (" + pageName + ") — background checks stopped, " + restored + " row(s) restored from cache.");
        }

        public void EndScanStateForTestV1510() { SetBusy(false, null); scanLoading = false; StopProgress(null); UpdateEjectSdButtonV154(); }
        public void BeginScanStateForTestV1425(bool smash)
        {
            SwitchPageForTest(smash);
            AppPage targetPage = activePage;
            scanPage = targetPage;
            scanCts = new System.Threading.CancellationTokenSource();
            scanGeneration++;
            scanLoading = true;
            SetBusy(true, smash ? "Check Smash Updates" : "Check for Updates");
            EnableDuringScan();
            StartProgress(targetPage);
            var pageRows = targetPage == AppPage.Smash ? smashRows : switchRows;
            SnapshotOnlineColumnsV1425(pageRows);
            ModListCacheV1423.MarkRowsLoading(pageRows);
        }

        public void SetPageRowsForTestV1425(bool smash, List<ComponentRow> rows)
        {
            var pageRows = smash ? smashRows : switchRows;
            pageRows.Clear(); pageRows.AddRange(rows);
            SwitchPageForTest(smash);
            ShowRows(pageRows);
        }

        public List<ComponentRow> PageRowsForTestV1425(bool smash) { return smash ? smashRows : switchRows; }

        void EnableDuringScan()
        {
            // v1.4.35: button states are decided centrally (scanning vs mutating) instead of re-enabling Check / Scan.
            ApplyBusyButtonStatesV1435();
        }

        // ---------------- v1.4.23: non-blocking background Deep Scan strip & runner ----------------
        Border deepScanStrip;
        ProgressBar deepScanProgress;
        TextBlock deepScanStatus;
        Button deepScanCancelBtn;
        System.Threading.CancellationTokenSource deepScanCts;
        public bool DeepScanRunningForTest { get { return deepScanStrip != null && deepScanStrip.Visibility == Visibility.Visible; } }
        public Button DeepScanCancelBtnForTest { get { return deepScanCancelBtn; } }
        public static Action<ComponentRow, bool, object> DeepScanCompleteHookForTest = null;

        void BuildDeepScanStripV1423()
        {
            var dp = new DockPanel { LastChildFill = true };
            deepScanCancelBtn = new Button
            {
                Content = "Cancel", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(10, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x36, 0x1E, 0x22)), Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x6E, 0x33, 0x3B)), BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center
            };
            deepScanCancelBtn.Click += (s, e) => CancelDeepScanV1423();
            DockPanel.SetDock(deepScanCancelBtn, Dock.Right);
            dp.Children.Add(deepScanCancelBtn);

            deepScanStatus = new TextBlock { Text = "Deep Scan…", Foreground = Fg, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), MinWidth = 240 };
            DockPanel.SetDock(deepScanStatus, Dock.Left);
            dp.Children.Add(deepScanStatus);

            deepScanProgress = new ProgressBar { Height = 8, Minimum = 0, Maximum = 1, IsIndeterminate = true, Foreground = new SolidColorBrush(Color.FromRgb(0x7C, 0x3A, 0xED)), Background = Panel2, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
            dp.Children.Add(deepScanProgress);

            deepScanStrip = new Border { Background = GlassPanel, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 6), Child = dp, Visibility = Visibility.Collapsed };
        }

        public void CancelDeepScanV1423()
        {
            if (deepScanCts != null) { try { deepScanCts.Cancel(); } catch { } }
            if (deepScanStrip != null) deepScanStrip.Visibility = Visibility.Collapsed;
            if (deepEtaV2217 != null) { deepEtaV2217 = null; }   // v2.2.17
            BackgroundEtaV2217.End("bgdeep");
            SyncProgressPillV213();   // v2.1.3
            AppendLog("Deep Scan cancelled.");
        }

        // v2.2.18: after a background Deep Scan, offer the checks that were skipped for budget or size.
        void OfferBackgroundExtraChecksV2218(ComponentRow row)
        {
            try
            {
                var pending = ExtraCheckConsentV2218.TakeBatch();
                if (pending.Count == 0 || row == null) return;
                if (!ExtraCheckConsentV2218.Ask(this, pending, true)) return;
                Task.Factory.StartNew(() =>
                {
                    ExtraCheckConsentV2218.AllowExtraNow = true;
                    try
                    {
                        ScanResultCacheV226.IgnoreCacheV226 = true;
                        try { BulkLinkEngineV2125.ScanItem(row, BulkLinkEngineV2125.Deep, CancellationToken.None); }
                        finally { ScanResultCacheV226.IgnoreCacheV226 = false; }
                    }
                    catch { }
                    finally { ExtraCheckConsentV2218.AllowExtraNow = false; }
                });
            }
            catch { }
        }

        // v2.2.21: a single-mod Deep Scan weakened by GameBanana rate limiting is retried once after a cooldown.
        DeepScanGbResult RetrySingleIfRateLimitedV2221(ComponentRow row, ISwitchFs fs, System.Threading.CancellationToken token, Action<int, int, string> prog, DeepScanGbResult first)
        {
            try
            {
                if (first == null || row == null) return first;
                var st = RateLimitRetryV2221.LastFor(row);
                if (st == null || st.Hits == 0) return first;
                double best = first.Candidates.Count > 0 ? first.Candidates.Max(c => c.DeepScore) : 0;
                bool weak = first.Candidates.Count == 0 || best < 85 || st.BudgetRanOut;
                if (!weak) { RateLimitRetryV2221.MarkBusy(row, false); return first; }
                prog(0, 0, "GameBanana was busy — retrying after a short wait…");
                int wait = RateLimitRetryV2221.CooldownMs(new[] { row });
                var until = DateTime.UtcNow.AddMilliseconds(wait);
                while (DateTime.UtcNow < until && !token.IsCancellationRequested) Thread.Sleep(250);
                if (token.IsCancellationRequested) return first;
                DeepScanGbResult again;
                bool prevRetry = RateLimitRetryV2221.RetryActive;
                RateLimitRetryV2221.RetryActive = true;
                try { again = SourceRankerV2200.DeepForDialog(row, fs, token, prog); }
                finally { RateLimitRetryV2221.RetryActive = prevRetry; }
                if (again == null || again.Cancelled) return first;
                double best2 = again.Candidates.Count > 0 ? again.Candidates.Max(c => c.DeepScore) : 0;
                var st2 = RateLimitRetryV2221.LastFor(row);
                DeepScanGbResult keep = best2 > best ? again : first;
                bool stillWeak = keep.Candidates.Count == 0 || Math.Max(best, best2) < 85 || (keep == again && st2 != null && st2.BudgetRanOut);
                bool stillBusy = stillWeak && (keep == again ? (st2 != null && st2.Hits > 0) : true);
                RateLimitRetryV2221.MarkBusy(row, stillBusy);
                if (stillBusy && !keep.Signals.Contains(RateLimitRetryV2221.BusyNote)) keep.Signals.Add(RateLimitRetryV2221.BusyNote);
                if (stillBusy && !(keep.Summary ?? "").Contains(RateLimitRetryV2221.BusyNote)) keep.Summary = (keep.Summary ?? "") + " · " + RateLimitRetryV2221.BusyNote;
                else if (!stillBusy && keep == again) keep.Signals.Add("Retried after GameBanana rate limiting.");
                return keep;
            }
            catch { return first; }
        }

        public void StartBackgroundDeepScanV1423(ComponentRow row, bool isGameBanana)
        {
            if (row == null) return;
            if (deepScanCts != null) { try { deepScanCts.Cancel(); } catch { } }
            var cts = new System.Threading.CancellationTokenSource();
            deepScanCts = cts;
            var token = cts.Token;

            if (deepScanStrip != null)
            {
                deepScanStatus.Text = "Deep Scan (" + row.Component + "): starting…";
                deepScanProgress.IsIndeterminate = true;
                deepScanProgress.Value = 0;
                deepScanStrip.Visibility = Visibility.Visible;
                deepEtaV2217 = new ScanEtaV2217("deep", null, DeepFileMatchV2211.MaxScanSeconds, false);   // v2.2.17
                BackgroundEtaV2217.Start("bgdeep", "Background Deep Scan (" + row.Component + ")", 0, "", false, DeepFileMatchV2211.MaxScanSeconds);
            }
            SyncProgressPillV213();   // v2.1.3
            AppendLog("Started background Deep Scan for " + row.Component + " (" + (isGameBanana ? "GameBanana" : "GitHub") + ")…");
            string mode = scanModeOverride;

            Task.Factory.StartNew(() =>
            {
                ISwitchFs fs = null;
                try
                {
                    if (DeepScanEngineV1423.FsHookForTest != null) fs = DeepScanEngineV1423.FsHookForTest();
                    else { var lg = new List<string>(); string kind; fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, lg, out kind); }
                }
                catch { fs = null; }

                Action<int, int, string> prog = (done, total, msg) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (token.IsCancellationRequested || deepScanStrip == null) return;
                    deepScanProgress.IsIndeterminate = total <= 0;
                    if (total > 0) { deepScanProgress.Maximum = total; deepScanProgress.Value = Math.Min(done, total); }
                    deepScanStatus.Text = "Deep Scan (" + row.Component + "): " + msg;
                    if (deepEtaV2217 != null) deepEtaV2217.Observe(done, total, msg);   // v2.2.17
                    BackgroundEtaV2217.Report("bgdeep", done, total, msg);
                    SyncProgressPillV213();   // v2.1.3
                }));

                object resultObj = null;
                bool cancelled = false;
                if (isGameBanana)
                {
                    bool prevBatchV2218 = ExtraCheckConsentV2218.BatchMode;
                    ExtraCheckConsentV2218.BatchMode = true;   // v2.2.18: background scan asks once at the end
                    try { var r = SourceRankerV2200.DeepForDialog(row, fs, token, prog); cancelled = r.Cancelled; resultObj = r; }
                    finally { ExtraCheckConsentV2218.BatchMode = prevBatchV2218; }
                    if (!cancelled && !token.IsCancellationRequested)
                        resultObj = RetrySingleIfRateLimitedV2221(row, fs, token, prog, resultObj as DeepScanGbResult) ?? resultObj;
                }
                else { var r = DeepScanEngineV1423.ScanGitHubMod(row, fs, token, prog); cancelled = r.Cancelled; resultObj = r; }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (deepScanStrip != null) deepScanStrip.Visibility = Visibility.Collapsed;
                    if (deepEtaV2217 != null) { deepEtaV2217.Finish(); deepEtaV2217 = null; }   // v2.2.17
                    BackgroundEtaV2217.End("bgdeep");
                    SyncProgressPillV213();   // v2.1.3
                    if (cancelled || token.IsCancellationRequested) return;
                    AppendLog("Deep Scan finished for " + row.Component + ".");
                    OfferBackgroundExtraChecksV2218(row);
                    if (DeepScanCompleteHookForTest != null) { DeepScanCompleteHookForTest(row, isGameBanana, resultObj); return; }
                    if (isGameBanana)
                    {
                        var dlg = new GameBananaCandidatesDialog(this, row, l => AppendLog(l), () => ReloadLinkedGameBananaRow(row), resultObj as DeepScanGbResult, true);
                        ShowModelessV1736(dlg);
        }
                    else
                    {
                        var dlg = new LinkSourceDialog(this, row, l => AppendLog(l), () => RefreshRowSourceInPlace(row), resultObj as DeepScanGhResult, true);
                        ShowModelessV1736(dlg);
                    }
                }));
            });
        }

        void BuildProgressStrip()
        {
            var dp = new DockPanel { LastChildFill = true };
            progressElapsed = new TextBlock { Text = "0.0s", Foreground = Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 2, 0), MinWidth = 42, TextAlignment = TextAlignment.Right };
            DockPanel.SetDock(progressElapsed, Dock.Right);
            dp.Children.Add(progressElapsed);
            progressCounter = new TextBlock { Text = "Connecting…", Foreground = Fg, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), MinWidth = 250 };
            DockPanel.SetDock(progressCounter, Dock.Left);
            dp.Children.Add(progressCounter);
            cancelScanBtnV1425 = new Button
            {
                Content = "Cancel", Tag = "CancelScanV1425", Padding = new Thickness(12, 2, 12, 2), Margin = new Thickness(10, 0, 0, 0),
                Height = 22, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x3A, 0x55)), Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x45, 0x5C)), BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, IsEnabled = true,
                ToolTip = "Stop the current scan / update check / conflict scan now."
            };
            cancelScanBtnV1425.Click += (s, e) => CancelScanByUserV1425();
            DockPanel.SetDock(cancelScanBtnV1425, Dock.Right);
            dp.Children.Add(cancelScanBtnV1425);
            scanProgress = new ProgressBar { Height = 8, Minimum = 0, Maximum = 1, IsIndeterminate = true, Foreground = Accent, Background = Panel2, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
            dp.Children.Add(scanProgress);
            progressStrip = new Border { Background = GlassPanel, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 6), Child = dp, Visibility = Visibility.Collapsed };
            elapsedTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            elapsedTimer.Tick += (s, e) => { if (progressElapsed != null) progressElapsed.Text = scanWatch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s"; SyncProgressPillV213(); };   // v2.1.3
        }

        ScanEtaV2217 scanEtaV2217, deepEtaV2217;   // v2.2.17
        string pillEtaTextV2217 = "";
        public string PillEtaTextForTestV2217 { get { return pillEtaTextV2217; } }

        void StartProgress(AppPage page)
        {
            if (progressStrip == null) return;
            scanEtaV2217 = new ScanEtaV2217("pagescan", null, 0, false);   // v2.2.17
            if (busyText != null && !busy) busyText.Text = "";
            scanWatch.Restart();
            progDone = 0; progTotal = 0; progPhase = "connect";
            progressCounter.Text = page == AppPage.Smash ? "Connecting… discovering Smash mods" : "Connecting… discovering components";
            progressElapsed.Text = "0.0s";
            scanProgress.IsIndeterminate = true;
            scanProgress.Value = 0;
            progressStrip.Visibility = Visibility.Visible;
            if (cancelScanBtnV1425 != null) { cancelScanBtnV1425.IsEnabled = true; cancelScanBtnV1425.Visibility = Visibility.Visible; }   // v1.4.25
            elapsedTimer.Start();
            SyncProgressPillV213();   // v2.1.3
        }

        void SetProgressTotal(int total)
        {
            progTotal = total;
            scanProgress.IsIndeterminate = false;
            scanProgress.Maximum = Math.Max(1, total * 2);   // local row + resolved row
            scanProgress.Value = 0;
            progPhase = "local";
            UpdateProgressText();
            SyncProgressPillV213();   // v2.1.3
        }

        void UpdateProgressText()
        {
            if (progressCounter == null) return;
            if (progPhase == "local")
            {
                progressCounter.Text = "Loading mods… " + progDone + " / " + progTotal;
                scanProgress.Value = progDone;
            }
            else if (progPhase == "remote")
            {
                progressCounter.Text = "Loaded " + progDone + " / " + progTotal + " — checking GitHub / GameBanana…";
                scanProgress.Value = progTotal + progDone;
            }
            SyncProgressPillV213();   // v2.1.3
        }

        void StopProgress(string doneNote)
        {
            if (progressStrip == null) return;
            elapsedTimer.Stop();
            scanWatch.Stop();
            if (scanEtaV2217 != null) { scanEtaV2217.Finish(); scanEtaV2217 = null; }   // v2.2.17
            progressStrip.Visibility = Visibility.Collapsed;
            if (cancelScanBtnV1425 != null) cancelScanBtnV1425.Visibility = Visibility.Collapsed;   // v1.4.25
            if (busyText != null)
            {
                busyText.Text = doneNote ?? "";
                busyText.Foreground = Green;
                SyncHeaderStatusTipV1437();   // v1.4.37
            }
            SyncProgressPillV213();   // v2.1.3
        }

        // v1.7.135 (Eric): progress bar for loading a page in any
        // view (gallery already has its panel bar; details/plain had
        // none while rows sync/paint). Reuses the scan strip without
        // touching scan state; hidden after the switch paints, or
        // immediately superseded by StartProgress if a scan starts.
        int pageProgressSeqV17135;
        public bool PageProgressVisibleForTestV17135
        { get { return progressStrip != null && progressStrip.Visibility == Visibility.Visible
            && progressCounter != null && progressCounter.Text.StartsWith("Loading "); } }
        internal void ShowPageProgressV17135(AppPage target)
        {
            if (progressStrip == null || scanLoading || busy) return;
            int seq = ++pageProgressSeqV17135;
            progressCounter.Text = target == AppPage.Smash ? "Loading Smash Mods page\u2026" : "Loading Switch Mods page\u2026";
            progressElapsed.Text = "";
            scanProgress.IsIndeterminate = true;
            scanProgress.Value = 0;
            if (cancelScanBtnV1425 != null) cancelScanBtnV1425.Visibility = Visibility.Collapsed;
            progressStrip.Visibility = Visibility.Visible;
            SyncProgressPillV213();   // v2.1.3
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                // Hide once painted unless a scan took the strip over
                // or a newer page switch re-armed it. Gallery panel
                // progress continues in its own overlay bar.
                if (seq == pageProgressSeqV17135 && !scanLoading && !busy
                    && progressCounter.Text.StartsWith("Loading "))
                {
                    progressStrip.Visibility = Visibility.Collapsed;
                    SyncProgressPillV213();   // v2.1.3
                }
            }));
        }

        // Live view: an ObservableCollection bound once, so rows can be appended/updated without resetting scroll or selection.
        void ResetLiveView()
        {
            viewRows.Clear();
            liveView = new ListCollectionView(viewRows);
            liveViewFilter = sectionFilter; liveViewPage = activePage; liveViewInit = true;
            ApplyLiveGrouping();
            grid.ItemsSource = liveView;
            ApplyRowFilter();   // v1.3.12
            grid.UnselectAll();
        }

        void ApplyLiveGrouping()
        {
            if (liveView == null) return;
            liveView.GroupDescriptions.Clear();
            if (sectionFilter == "All" && allRows.Select(r => r.Section).Distinct().Count() > 1)
                liveView.GroupDescriptions.Add(new PropertyGroupDescription("Section"));
        }

        void AddToLiveView(ComponentRow row)
        {
            if (!liveViewInit || liveViewFilter != sectionFilter || liveViewPage != activePage) { ResetLiveView(); SyncLiveView(); return; }
            if (!(sectionFilter == "All" || row.Section == sectionFilter)) return;
            // Insert so rows stay ordered by section (stable within a section).
            int order = SectionMap.OrderOf(row.Section);
            int at = viewRows.Count;
            for (int i = 0; i < viewRows.Count; i++)
                if (SectionMap.OrderOf(viewRows[i].Section) > order) { at = i; break; }
            viewRows.Insert(at, row);
            RefreshRowFilterIfActive();   // v1.4.7: keep live search applied to rows streamed in while loading
            if (sectionFilter == "All" && liveView.GroupDescriptions.Count == 0 && allRows.Select(r => r.Section).Distinct().Count() > 1)
                ApplyLiveGrouping();
        }

        void SyncLiveView()
        {
            if (!liveViewInit || liveViewFilter != sectionFilter || liveViewPage != activePage || !ReferenceEquals(grid.ItemsSource, liveView))
            {
                var sel = grid.SelectedItem;
                ResetLiveView();
            }
            foreach (var r in allRows) if (r != null && string.IsNullOrEmpty(r.SafetyLabel)) SafetyClassifier.ApplyToRow(r);
            var want = allRows.Where(r => sectionFilter == "All" || r.Section == sectionFilter).OrderBy(r => SectionMap.OrderOf(r.Section)).ToList();
            // remove rows no longer shown
            for (int i = viewRows.Count - 1; i >= 0; i--) if (!want.Contains(viewRows[i])) viewRows.RemoveAt(i);
            for (int i = 0; i < want.Count; i++)
            {
                if (i < viewRows.Count && ReferenceEquals(viewRows[i], want[i])) continue;
                int cur = viewRows.IndexOf(want[i]);
                if (cur >= 0) viewRows.Move(cur, i); else viewRows.Insert(i, want[i]);
            }
            ApplyLiveGrouping();
            // v1.7.118 (Eric): rows repopulated here after ResetLiveView's
            // transient empty view must bring gallery panels back / keep
            // them in sync, instead of leaving the gallery empty.
            if (galleryModeV1780) ScheduleGalleryRefreshV1789();
        }

        void UpdateSummary()
        {
            int upd = 0, err = 0, checking = 0;
            foreach (var r in allRows) { if (r.StatusKind == "update") upd++; if (r.StatusKind == "error") err++; if (r.StatusKind == "checking") checking++; }
            summaryText.Text = allRows.Count + " components · " + (upd == 0 ? "no updates" : upd + " update" + (upd == 1 ? "" : "s") + " available") + (err > 0 ? " · " + err + " error(s)" : "") + (checking > 0 ? " · " + checking + " checking…" : "");
            summaryText.Foreground = upd > 0 ? Amber : (err > 0 ? Red : Green);
            RefreshRowFilterIfActive();   // v1.3.12
            QueueProfileSyncV190();   // v1.9.0
        }

        // v1.3.12: rows updated in place (progressive resolve, single-row GameBanana link) may change filter membership.
        void RefreshRowFilterIfActive()
        {
            try
            {
                var v = grid != null ? grid.ItemsSource as ListCollectionView : null;
                if (v != null && FilterActive && v.Filter != null) v.Refresh();
                UpdateFilterCount();
                if (sortKey != null && v is ListCollectionView && sortHooked) { try { ((ListCollectionView)v).Refresh(); } catch { } }   // v1.4.19: re-sort after in-place row changes
            }
            catch { }
        }

        static readonly string[] SwitchFilterNames = { "All", SectionMap.Cfw, SectionMap.Sys, SectionMap.Hb };
        static readonly string[] SmashFilterNames = { "All", SectionMap.Smash, SectionMap.SmashData, SectionMap.Cosmetic, SectionMap.Moveset, SectionMap.StagesAudio };   // v1.4.14

        void SwitchPage(AppPage target, bool autoScanIfNeeded)
        {
            PageLoadBarV221.Pulse(this);   // v2.2.1: thin top loading bar
            ShowPageProgressV17135(target);   // v1.7.135: page-load bar, any view
            activePage = target;
            RefreshSwitchDetailsButtonsV171();   // v1.7.1: Details button on every Switch Mods page row
            ApplyPageBackground();   // v1.3.9: swap the faint page artwork
            try { UpdateSwitchCyberLinesV185(); } catch { }   // v1.8.5: pulse only while the Switch page is active
            try { UpdateConsoleStatusV167(); } catch { }   // v1.6.8: console screen glow only on the Switch Mods page
            bool isSmash = target == AppPage.Smash;
            if (safetyCol != null) safetyCol.Header = isSmash ? "Wi-Fi Safe" : "Online Risk";   // v1.4.15
            if (conflictsCol != null) conflictsCol.Visibility = isSmash && listDetailsModeV1797 ? Visibility.Visible : Visibility.Collapsed;   // v1.4.16 + v1.7.98 Details toggle
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(FitColumnsToWidth));   // v1.7.52
            string pageTitle = isSmash ? "Smash Mods Auto-Updater" : (EmulatorModeV200.On ? "Emulator Mods Auto-Updater" : "Switch Mods Auto-Updater");
            Title = pageTitle;
            if (titleText != null) titleText.Text = pageTitle;
            UpdateTitleIconV1429(isSmash);   // v1.4.29
            if (pageSwitchBtn != null)
            {
                pageSwitchBtn.Content = MakePageSwitchContent(isSmash);   // v1.3.9: vector icon + label
                ApplyPageSwitchStyleV214(isSmash);   // v2.1.4 (Eric): white "Switch to Smash Mods" button; reverse button unchanged
            }
            if (checkBtn != null) checkBtn.Content = isSmash ? "Check Smash Updates" : "Check for Updates";
            if (scanBtn != null) scanBtn.Content = isSmash ? "Scan Smash / SD" : "Scan Switch / SD";
            if (stageFwBtn != null) stageFwBtn.Visibility = isSmash ? Visibility.Collapsed : Visibility.Visible;
            if (payloadsBtn != null) payloadsBtn.Visibility = isSmash ? Visibility.Collapsed : Visibility.Visible;
            ApplyStarterCta(missingStarterEssentials, activePage);   // v1.3.6: restore this page's adaptive CTA / Offline Push state
            UpdateOverlayBanner(switchRows.Count > 0);
            if (pushLocalPluginBtn != null) pushLocalPluginBtn.Visibility = isSmash ? Visibility.Visible : Visibility.Collapsed;
            if (installFromFileSmashBtnV1428 != null) installFromFileSmashBtnV1428.Visibility = isSmash ? Visibility.Visible : Visibility.Collapsed;   // v1.4.28
            if (installModFromLinkBtn != null) installModFromLinkBtn.Visibility = isSmash ? Visibility.Visible : Visibility.Collapsed;
            if (checkConflictsBtn != null) checkConflictsBtn.Visibility = isSmash ? Visibility.Visible : Visibility.Collapsed;
            SyncSmashToolsPanelV190();   // v1.9.0
            UpdateArcProfilePickerVisibilityV1420();   // v1.4.20
            UpdateSyncMetadataButtonVisibilityV1430();   // v1.4.30
            if (isSmash) { HydrateArcProfilesFromCacheV1422(); if ((!isTestMode && !Program.SelfTestRunV1422) || ArcEarlySourceHookForTest != null) StartEarlyArcProfileFetchV1422("page switch"); }   // v1.4.22
            if (installFromFileSwitchBtnV1428 != null) installFromFileSwitchBtnV1428.Visibility = isSmash ? Visibility.Collapsed : Visibility.Visible;   // v1.4.28
            if (installFromLinkSwitchBtn != null) installFromLinkSwitchBtn.Visibility = isSmash ? Visibility.Collapsed : Visibility.Visible;
            if (popularSmashBtn != null) popularSmashBtn.Visibility = isSmash ? Visibility.Visible : Visibility.Collapsed;   // v1.4.22
            if (popularSwitchBtn != null) popularSwitchBtn.Visibility = isSmash ? Visibility.Collapsed : Visibility.Visible;   // v1.4.22

            sectionFilter = "All";
            if (sortKey == ColumnSortV1419.Conflicts && !isSmash) { sortKey = null; sortFlipped = false; sortTopState = null; }   // v1.4.19
            ResetSearchForPageSwitch();   // v1.3.12
            RebuildStatusFilterItemsV1419();   // v1.4.19: page-specific compatibility / risk / Wi-Fi filter options
            var cached = isSmash ? smashRows : switchRows;
            bool hasScanned = isSmash ? smashScanned : switchScanned;
            if (!hasScanned && cached.Count == 0 && !isSwitchDisconnectedV152 && !isTestMode && !Program.SelfTestRunV1422)
            {
                var diskCached = ModListCacheV1423.Load(target == AppPage.Smash);
                if (diskCached.Count > 0) { ModListCacheV1423.MarkRowsLoading(diskCached); cached.AddRange(diskCached); }
            }
            bool skipScanV165 = HandlePageSwitchV165(target);   // v1.6.5: reuse a running background preload of the target page
            ShowRows(cached);
            UpdateDisconnectedListUiV152();
            FitColumnsToWidth();
            if (scanLoading && target != scanPage)
            {
                CancelActiveScan("cancelled by page switch");
                StopProgress(null);
                SetBusy(false, null);
            }
            UpdateProfileIndicatorV190();   // v1.9.0
            ApplyEmulatorUiV200();   // v2.0.0
            SyncAlbumButtonV211();   // v2.1.2: shown in Hardware Mode and Emulator Mode
            if (skipScanV165) { AfterPageSwitchV165(target, true); return; }   // v1.6.5
            AfterPageSwitchV165(target, false);   // v1.6.5
            if (!hasScanned && autoScanIfNeeded && !busy)
            {
                RunUniversalScan(isSmash ? "Check Smash Mods" : "Check Switch Mods", null, false);
            }
            else if (isSmash && hasScanned && smashRows.Count > 0 && !ModConflictDetector.Cache.HasData && !busy)
            {
                // v1.4.17: populate Conflicts column in background when switching to Smash Mods if not scanned yet.
                StartBackgroundConflictScan();
            }
        }

        void OpenSelfUpdateDialog()
        {
            var dlg = new SelfUpdateDialog(this, l => AppendLog(l), info => ApplyAppReleaseInfoV1781(info));   // v1.7.81
            ShowModelessV1736(dlg);
        }

        Func<ISwitchFs> OpenSwitchFunc()
        {
            string mode = scanModeOverride;
            return () => { var l = new List<string>(); string kind; return SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind); };
        }

        static bool IsOverlayRow(ComponentRow r)
        {
            if (r == null) return false;
            if ((r.CatalogId ?? "") == "switchupdater-usb" || (r.Category ?? "") == "Sysmodule") return false;
            string n = (r.Component ?? "").ToLowerInvariant();
            return (r.CatalogId ?? "") == "switchupdater-ovl" || n.Contains("switchupdater") || n.Contains("switch mods auto-updater overlay");
        }

        // Shows the suggestion banner when SwitchUpdater.ovl is missing or has an update; hides it when installed and up to date.
        void UpdateOverlayBanner(bool connected)
        {
            if (overlayBanner == null) return;
            overlayBannerMode = "";
            if (EmulatorModeV200.On) { overlayBanner.Visibility = Visibility.Collapsed; return; }   // v2.0.0
            if (!connected || overlayBannerDismissed || activePage != AppPage.Switch || switchRows.Count == 0) { overlayBanner.Visibility = Visibility.Collapsed; return; }
            var ovl = switchRows.FirstOrDefault(IsOverlayRow);
            bool missing = ovl == null || (ovl.OnSwitch ?? "").Equals("no", StringComparison.OrdinalIgnoreCase) || (ovl.Installed ?? "").StartsWith("not installed", StringComparison.OrdinalIgnoreCase);
            bool outdated = !missing && (ovl.StatusKind == "update" || (ovl.Status ?? "").StartsWith("Update available", StringComparison.OrdinalIgnoreCase));
            if (missing)
            {
                overlayBannerMode = "install";
                overlayBannerText.Text = "Tip: Install the SwitchUpdater overlay on your Switch to see update status and request PC checks right from your Switch. Open it with your Ultrahand / Tesla overlay hotkey." + OverlayHotkeyText;
                overlayBannerBtn.Content = "Install Switch Overlay";
            }
            else if (outdated)
            {
                overlayBannerMode = "update";
                overlayBannerText.Text = "Update available for the SwitchUpdater overlay on your Switch.";
                overlayBannerBtn.Content = "Update Switch Overlay";
            }
            else if (!missing && ovl.Status == PostPushState.RebootStatus && PostPushState.IsPendingReboot(ovl.Component))
            {
                // v1.4.9: overlay already updated on the Switch, only a reboot is needed -> reminder, never "Update Switch Overlay".
                overlayBannerMode = "reboot";
                overlayBannerText.Text = "Switch Overlay is updated — reboot your Switch to load it.";
                overlayBannerBtn.Content = "I've Rebooted / Dismiss";
            }
            if (overlayBannerX != null) overlayBannerX.Visibility = overlayBannerMode == "reboot" ? Visibility.Collapsed : Visibility.Visible;
            overlayBanner.Visibility = overlayBannerMode.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        string overlayHotkey = "";   // configured key_combo read from the Switch, if any
        string overlayHotkeySource = "";
        string OverlayHotkeyText
        {
            get
            {
                if (!string.IsNullOrEmpty(overlayHotkey))
                    return "Your configured Ultrahand / Tesla overlay hotkey is " + PrettyCombo(overlayHotkey) + " (from " + overlayHotkeySource + ").";
                return "Open the overlay menu with your Ultrahand / Tesla overlay hotkey: Ultrahand defaults to ZL + ZR + D-Pad Down and Tesla defaults to L + D-Pad Down + Right Stick click, unless you set a different hotkey in Ultrahand Settings or in /config/ultrahand/config.ini (key_combo=...).";
            }
        }
        static string PrettyCombo(string c)
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "DUP", "D-Pad Up" }, { "DDOWN", "D-Pad Down" }, { "DLEFT", "D-Pad Left" }, { "DRIGHT", "D-Pad Right" }, { "RS", "Right Stick click" }, { "LS", "Left Stick click" }, { "PLUS", "+" }, { "MINUS", "-" } };
            return string.Join(" + ", c.Split('+').Select(p => { string t = p.Trim(); string n; return names.TryGetValue(t, out n) ? n : t; }).ToArray());
        }
        public void SetOverlayHotkeyForTest(string combo) { overlayHotkey = combo ?? ""; overlayHotkeySource = "/config/ultrahand/config.ini"; }

        void InstallSwitchOverlay()
        {
            if (busy) return;
            var cat = Catalog.Load();
            var e = cat.FirstOrDefault(c => c.Id == "switchupdater-ovl");
            if (e == null) { AppendLog("SwitchUpdater overlay is not in sources_catalog.json."); return; }
            bool loaderMissing = !switchRows.Any(r => (r.CatalogId ?? "") == "nx-ovlloader" || (r.Component ?? "").IndexOf("nx-ovlloader", StringComparison.OrdinalIgnoreCase) >= 0);
            bool menuMissing = !switchRows.Any(r => { string id = r.CatalogId ?? ""; string n = (r.Component ?? "").ToLowerInvariant(); return id == "ultrahand" || id == "tesla-menu" || n.Contains("ultrahand") || n.Contains("tesla") || n.Contains("ovlmenu"); });
            if (loaderMissing || menuMissing)
            {
                var missing = new List<string>();
                if (loaderMissing) missing.Add("nx-ovlloader");
                if (menuMissing) missing.Add("Ultrahand (ovlmenu.ovl)");
                MessageBox.Show(this, "Note: " + string.Join(" and ", missing.ToArray()) + " " + (missing.Count > 1 ? "were" : "was") + " not detected on your Switch. Overlays need nx-ovlloader plus Ultrahand (or Tesla) to open.\n\n" + OverlayHotkeyText + "\n\nYou can install them with Starter Essentials… on the main page. The overlay file itself will still be installed now.", "Install Switch Overlay", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(this, "To open and use the SwitchUpdater overlay on your Switch, use your Ultrahand / Tesla overlay hotkey.\n\n" + OverlayHotkeyText, "Install Switch Overlay", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            var row = switchRows.FirstOrDefault(IsOverlayRow);
            var item = new PushItem { Name = e.Name, Category = e.Category, Repo = e.Repo, UpdateType = e.UpdateType, Installed = row != null ? (row.Installed ?? "") : "not installed", Latest = row != null ? (row.Latest ?? "") : "" };
            PushDialog dlg = null;   // v1.4.7: refresh only the overlay row in place, no full page rescan
            dlg = new PushDialog(this, new List<PushItem> { item }, OpenSwitchFunc(), l => AppendLog(l), () => { AppendLog("Refreshing the SwitchUpdater overlay row after install (single row, no full rescan)…"); RefreshRowsAfterPush(dlg.LastResult, new List<PushItem> { item }); });
            dlg.Title = "Install Switch Overlay";
            ShowModelessV1736(dlg);
        }

        void OpenStarter()
        {
            if (EmulatorModeV200.On) { OpenEmulatorKitV200(activePage == AppPage.Smash); return; }   // v2.0.0
            new StarterDialog(this, OpenSwitchFunc(), l => AppendLog(l), activePage == AppPage.Smash).Show();   // v1.7.52: modeless
        }

        void OpenBackups()
        {
            new BackupsDialog(this, OpenSwitchFunc(), l => AppendLog(l), () => { if (!busy) RunUniversalScan("Refresh after restore", null, false); }).Show();   // v1.7.52: modeless
        }

        void OpenConnectGuide() { OpenConnectGuide(-1); }

        // v1.5.4: initialPath >= 0 selects that How to Connect? tab (0 = Wi-Fi (FTP)).
        ConnectGuideDialog lastConnectGuideV154;
        public ConnectGuideDialog LastConnectGuideForTestV154 { get { return lastConnectGuideV154; } }
        internal void OpenConnectGuide(int initialPath)
        {
            var dlg = new ConnectGuideDialog(this, () => OpenSettings(), () => RunUniversalScan(activePage == AppPage.Smash ? "Scan Smash / SD" : "Scan Switch / SD", null, false), () => OpenStarter(), () => OpenStartUnmoddedWizard(0), () => OpenStartUnmoddedWizard(2));
            lastConnectGuideV154 = dlg;
            if (initialPath >= 0) dlg.SelectPathForTest(initialPath);
            if (isTestMode || Program.SelfTestRunV1422)
            {
                dlg.Owner = null;
                dlg.ShowInTaskbar = false; dlg.ShowActivated = false; dlg.WindowStartupLocation = WindowStartupLocation.Manual;
                dlg.Left = -32000; dlg.Top = -32000; dlg.Opacity = 0;
                dlg.Show();
                return;
            }
            ShowModelessV1736(dlg);
        }

        // v1.3.5: opens the GameBanana candidates picker for an unlinked cosmetic mod.
        void OnRowMatchClick(ComponentRow r)
        {
            if (r == null || MutatingBusyV1435) return;   // v1.4.35
            Action afterDone = () => ReloadLinkedGameBananaRow(r);   // v1.3.10: reload only this row, no full page scan
            var dlg = new GameBananaCandidatesDialog(this, r, l => AppendLog(l), afterDone);
            ShowModelessV1736(dlg);
        }

        // v1.8.10 NSM-25: grayed-out Update on a confirmed up-to-date row opens the "Already up to date" prompt.
        // hookForTest receives the dialog and returns the choice, so self-tests never open a modal window.
        public static Func<AlreadyUpToDateDialogV1810, string> UpToDatePromptHookForTestV1810 = null;
        internal void ShowAlreadyUpToDateV1810(ComponentRow r, Window ownerWin)
        {
            if (r == null) return;
            bool folder = false;
            try { string d = ResolveLocalModDirForDetailsV170(r); folder = !string.IsNullOrEmpty(d) && Directory.Exists(d); } catch { folder = false; }
            bool revert = RowActionV1810.HasRevertTarget(r);
            bool change = RowActionV1810.OffersChangeSource(r);
            var dlg = new AlreadyUpToDateDialogV1810(ownerWin ?? this, r, folder, revert, change);
            string choice;
            if (UpToDatePromptHookForTestV1810 != null) choice = UpToDatePromptHookForTestV1810(dlg);
            else if (Program.SelfTestRunV1422) choice = "ok";
            else { dlg.ShowDialog(); choice = dlg.Choice; }
            AppendLog(r.Component + ": already up to date (" + RowActionV1810.CurrentVersionText(r) + "); prompt choice: " + (choice ?? "ok") + ".");
            if (choice == "push") OnRowUpdateClick(r);   // same Push Updates to Switch flow, compatibility warnings intact
            else if (choice == "folder") OpenGalleryModFolderV17120(r);
            else if (choice == "revert")
            {
                var rd = new RevertDialogV1727(ownerWin ?? this, r, OpenSwitchFunc(), l => AppendLog(l), () => RefreshRowAfterLocalChange(r));
                ShowDetailsWindowV1777(ownerWin ?? this, rd);
            }
            else if (choice == "source") OpenLinkSourceFor(r);
        }

        void OnRowUpdateClick(ComponentRow r)
        {
            if (r == null || MutatingBusyV1435) return;   // v1.4.35
            if (DisabledModsV2223.SkipDisabledUpdate(r))
            {
                MessageBox.Show(this, "Update disabled mods too is off, so this disabled mod or plugin was not updated. It stays disabled.", "Update disabled mods too", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string mode = scanModeOverride;
            Func<ISwitchFs> openFs = () => { var l = new List<string>(); string kind; return SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind); };
            Action afterDone = () => { AppendLog("Refreshing " + r.Component + " in place after update (single row, no full rescan)…"); RefreshRowAfterLocalChange(r); };   // v1.4.7

            if (r.IsCosmeticMod)
            {
                var allCos = switchRows.Concat(smashRows).Concat(allRows).GroupBy(x => PostPushState.Key(x.Component)).Select(g => g.First()).ToList();
                string gbBundleName;
                var gbMembers = BundleGuardV1423.FindBundleMembers(r, allCos, out gbBundleName);
                if (gbMembers.Count > 1)
                {
                    var bcd = new BundleScopeDialog(this, r.Component, gbBundleName, gbMembers.Select(m => m.Component).ToList());
                    bcd.ShowDialog();
                    if (bcd.Choice == 0) return;
                    if (bcd.Choice == 1)
                    {
                        var others = gbMembers.Where(m => m != r).Select(m => m.Component).ToList();
                        if (!BundleGuardV1423.ConfirmSingleMemberPartialUpdate(this, r.Component, gbBundleName, others)) return;
                    }
                    else if (bcd.Choice == 2)
                    {
                        foreach (var gm in gbMembers)
                        {
                            var mRef = gm;
                            var cd = new CosmeticModUpdateDialog(this, mRef, openFs, l => AppendLog(l), () => RefreshRowAfterLocalChange(mRef), () => ReloadLinkedGameBananaRow(mRef));
                            cd.ShowDialog();
                        }
                        return;
                    }
                }
                var cdlg = new CosmeticModUpdateDialog(this, r, openFs, l => AppendLog(l), afterDone, () => ReloadLinkedGameBananaRow(r));   // v1.3.10
                ShowModelessV1736(cdlg);
                return;
            }

            var cat = Catalog.Load();
            var e = cat.FirstOrDefault(c => c.Id.Equals(r.CatalogId ?? "", StringComparison.OrdinalIgnoreCase) || c.Name.Equals(r.Component ?? "", StringComparison.OrdinalIgnoreCase) || ReleaseChecker.Norm(c.Name) == ReleaseChecker.Norm(r.Component ?? ""));
            bool custom = (r.Component ?? "").Contains("(Custom / Local)");
            string repo = !string.IsNullOrEmpty(r.Repo) ? r.Repo : ((e != null && !custom) ? e.Repo : "");
            // v1.4.8: bundled / linked sources (catalog bundle metadata or custom_sources.json)
            var eff = SourceLinks.ResolveRow(r);
            if (eff.Managed)
            {
                if (eff.Unlinked) { OpenLinkSourceDialog(r); return; }
                UpdateManagedRow(r, eff, cat, openFs);
                return;
            }
            if (string.IsNullOrEmpty(repo))
            {
                OpenLinkSourceDialog(r);   // v1.4.8: offer source linking instead of a dead end
                return;
            }

            var item = new PushItem
            {
                Name = r.Component ?? "",
                Category = CategoryOf(r, cat),
                Installed = r.Installed ?? "",
                Latest = r.Latest ?? "",
                Repo = repo,
                UpdateType = r.UpdateType ?? "",
                Asset = !string.IsNullOrEmpty(r.Asset) ? r.Asset : (e != null ? e.Asset : ""),
                TargetPath = !string.IsNullOrEmpty(r.TargetPath) ? r.TargetPath : (e != null ? e.TargetPath : ""),
                CatalogId = r.CatalogId ?? "",
                SwitchPath = r.SwitchPath ?? "",
                BeforeSafety = SafetyClassifier.AssessRow(r)
            };
            PushDialog dlg = null;   // v1.4.7: refresh only this row in place
            dlg = new PushDialog(this, new List<PushItem> { item }, openFs, l => AppendLog(l), () => { AppendLog("Refreshing " + r.Component + " in place after update (single row, no full rescan)…"); RefreshRowsAfterPush(dlg.LastResult, new List<PushItem> { item }); });
            dlg.Title = "Update " + r.Component;
            ShowModelessV1736(dlg);
        }


        // ---------------- v1.4.8: source linking + bundle updates ----------------
        public Button HowToConnectButtonForTest { get { return howToConnectBtn; } }
        StackPanel headerLeftColV1779;
        public StackPanel HeaderLeftColForTestV1779 { get { return headerLeftColV1779; } }
        public FrameworkElement HeaderTitleRowForTestV1779 { get { return headerTitleRowV1437; } }
        public TextBlock ConnStatusTextForTestV1779 { get { return linkText; } }
        public Button PageSwitchButtonForTest { get { return pageSwitchBtn; } }

        // v1.4.11: universal Link Source routing — Smash cosmetic mods open the GameBanana matching dialog (with the
        // click-to-expand thumbnail lightbox), Switch mods / Smash plugins open the GitHub Link Source dialog.
        // v1.4.14: tests record the chosen dialog instead of opening a modal window.
        public static Func<string, ComponentRow, bool> LinkSourceRouteHookForTest = null;

        public void OpenLinkSourceFor(ComponentRow r)
        {
            if (r == null) return;
            if (r.IsCosmeticMod)
            {
                if (LinkSourceRouteHookForTest != null && LinkSourceRouteHookForTest("GameBananaCandidatesDialog", r)) return;
                OnRowMatchClick(r);
            }
            else
            {
                if (LinkSourceRouteHookForTest != null && LinkSourceRouteHookForTest("LinkSourceDialog", r)) return;
                OpenLinkSourceDialog(r);
            }
        }

        public void OpenLinkSourceDialog(ComponentRow r)
        {
            if (r == null) return;
            // v1.4.13: binary fingerprint reads the row's file read-only from the same source the scan uses (Wi-Fi FTP or offline SD).
            string fpMode = scanModeOverride;
            BinaryFingerprint.FsProvider = () => { var lg = new List<string>(); string k; return SwitchScanner.OpenSource(AppSettings.Load(), fpMode, lg, out k); };
            var dlg = new LinkSourceDialog(this, r, l => AppendLog(l), () => RefreshRowSourceInPlace(r));
            ShowModelessV1736(dlg);
        }

        // Re-evaluates ONLY this row after its source link changed (no full rescan).
        public void RefreshRowSourceInPlace(ComponentRow r)
        {
            if (r == null) return;
            SingleRowSourceRefreshesForTest++;
            if (SoundsSessionV2123Field != null) SoundsSessionV2123Field.Request();   // v2.1.23: follow link changes
            r.Latest = ModListCacheV1423.LoadingText; r.Status = ModListCacheV1423.LoadingText; r.StatusKind = "checking";
            var t = new Thread(() =>
            {
                ComponentRow fresh = null;
                try { fresh = ComputeRowForSourceRefresh(r); } catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (fresh != null) r.CopyFrom(fresh);
                    else { SourceLinks.ApplyToRow(r, null, true); SourceLinks.ApplyBundleLabels(r); }
                    LinkedStatusRule.ApplyToRow(r);   // v1.4.12: linked + no newer update -> Up to date; unlinked -> Installed
                    r.RaiseToggleChanged();
                    r.RaiseBrowserLinkChanged();   // v1.4.18: open-in-browser icon appears right after Link Source save
                    AppendLog("  " + r.Component + ": source " + (r.ShowLinkSource ? "unlinked" : (r.Repo ?? "")) + " — " + r.Status + " (row refreshed in place).");
                    UpdateSummary();
                    UpdatePushButton();
                    if (statusFilter == RowSearch.Linked || statusFilter == RowSearch.Unlinked) RefreshRowFilterIfActive();   // v2.2.0
                }));
            });
            t.IsBackground = true; t.Start();
        }
        public int SingleRowSourceRefreshesForTest = 0;

        ComponentRow ComputeRowForSourceRefresh(ComponentRow r)
        {
            // Rebuild this row from a fresh scan of the current source when possible; fall back to re-evaluating in place.
            try
            {
                string mode = scanModeOverride;
                var l = new List<string>(); string kind;
                var fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind);
                if (fs != null)
                {
                    var scan = SwitchScanner.Scan(fs, AppPage.Smash == activePage ? ScanScope.SmashOnly : ScanScope.SwitchOnly);
                    var rows = ReleaseChecker.BuildRows(scan, ReleaseChecker.LoadKnownVersions(), true, new List<string>());
                    var hit = rows.FirstOrDefault(x => PostPushState.Key(x.Component) == PostPushState.Key(r.Component));
                    if (hit != null) return hit;
                }
            }
            catch { }
            return null;
        }

        // v1.4.9: clears the persisted reboot reminder for one component (or for the overlay row when name is null),
        // flipping "Updated — reboot Switch" rows to "Up to date" in place and hiding the reboot reminder banner.
        public void DismissRebootReminder(string name)
        {
            var targets = new List<string>();
            if (string.IsNullOrEmpty(name))
            {
                var ovl = switchRows.FirstOrDefault(IsOverlayRow);
                targets.Add(ovl != null ? ovl.Component : "SwitchUpdater Overlay");
            }
            else targets.Add(name);
            foreach (var t in targets)
            {
                PostPushState.ClearPendingReboot(t);
                string k = PostPushState.Key(t);
                foreach (var row in switchRows.Concat(smashRows).Concat(allRows).Where(x => PostPushState.Key(x.Component) == k).Distinct())
                {
                    if (row.Status == PostPushState.RebootStatus || row.Status == SourceLinks.BundleReboot)
                    {
                        row.Status = row.Status == SourceLinks.BundleReboot ? SourceLinks.BundleUpToDate : "Up to date";
                        row.StatusKind = "ok";
                        row.Compat = "Reboot confirmed — up to date.";
                    }
                }
                AppendLog("  " + t + ": reboot reminder cleared (marked as rebooted).");
            }
            UpdateSummary();
            UpdatePushButton();
            UpdateOverlayBanner(switchRows.Count > 0);
        }

        ContextMenu BuildRowContextMenu()
        {
            var cm = new ContextMenu { Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)), Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x45, 0x5C)) };
            var link = new MenuItem { Header = "Link / Change Source…", Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8)), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)) };
            var reset = new MenuItem { Header = "Reset Source to Default", Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8)), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)) };
            link.Click += (s, e) => { var r = RowFromMenu(s); if (r != null) OpenLinkSourceFor(r); };   // v1.4.14: cosmetic mods -> GameBanana matching
            reset.Click += (s, e) =>
            {
                var r = RowFromMenu(s); if (r == null) return;
                SourceLinks.ResetCustom(SourceLinks.RowKey(r));
                AppendLog("Reset source of " + r.Component + " to the catalog default.");
                RefreshRowSourceInPlace(r);
            };
            var rebooted = new MenuItem { Header = "I've Rebooted — Clear Reboot Reminder", Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8)), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)) };   // v1.4.9
            rebooted.Click += (s, e) => { var r = RowFromMenu(s); if (r != null) DismissRebootReminder(r.Component); };
            var syncMeta = new MenuItem { Header = "Sync ARCropolis Metadata (info.toml & preview.webp)…", Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8)), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)) };   // v1.4.30
            syncMeta.Click += (s, e) => { var r = RowFromMenu(s); if (r != null) OpenPerModMetadataDialogV1430(r); };
            var rescanMissingV2219 = new MenuItem { Header = "Deep Scan again (source missing)", Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB2, 0xB2)), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)) };
            rescanMissingV2219.Click += (s, e) => { var r = RowFromMenu(s); if (r == null) return; if (SourceMissingV2219.IsPluginRowV2220(r)) OpenLinkSourceFor(r); else StartBackgroundDeepScanV1423(r, true); };
            cm.Items.Add(link); cm.Items.Add(rescanMissingV2219); cm.Items.Add(syncMeta); cm.Items.Add(reset); cm.Items.Add(rebooted);
            cm.Opened += (s, e) =>
            {
                var r = cm.PlacementTarget is FrameworkElement ? ((FrameworkElement)cm.PlacementTarget).DataContext as ComponentRow : null;
                link.IsEnabled = r != null;   // v1.4.14: cosmetic mods can link/change their GameBanana source from the menu too
                link.Header = r != null && r.SourceLinked && r.ActionLabel != "Link Source…" ? "Link / Change Source…" : "Link Source…";
                reset.Visibility = r != null && SourceLinks.HasCustom(SourceLinks.RowKey(r)) ? Visibility.Visible : Visibility.Collapsed;
                syncMeta.Visibility = ArcMetadataV1430.IsArcModV17127(r) ? Visibility.Visible : Visibility.Collapsed;   // v1.7.127 unsourced too   // v1.4.30
                rebooted.Visibility = r != null && PostPushState.IsPendingReboot(r.Component) ? Visibility.Visible : Visibility.Collapsed;   // v1.4.9
                rescanMissingV2219.Visibility = SourceMissingV2219.IsFlagged(r) ? Visibility.Visible : Visibility.Collapsed;   // v2.2.19
                rescanMissingV2219.Header = SourceMissingV2219.IsPluginRowV2220(r) ? "Link Source… (source missing)" : "Deep Scan again (source missing)";   // v2.2.20
            };
            return cm;
        }

        static ComponentRow RowFromMenu(object s)
        {
            var mi = s as MenuItem; if (mi == null) return null;
            var cm = mi.Parent as ContextMenu; if (cm == null) return null;
            var fe = cm.PlacementTarget as FrameworkElement;
            return fe != null ? fe.DataContext as ComponentRow : null;
        }

        void UpdateManagedRow(ComponentRow r, EffectiveSource eff, List<CatalogEntry> cat, Func<ISwitchFs> openFs)
        {
            var all = switchRows.Concat(smashRows).Concat(allRows).GroupBy(x => PostPushState.Key(x.Component)).Select(g => g.First()).ToList();
            var members = eff.IsBundle ? SourceLinks.BundleMembersInstalled(r, all) : new List<ComponentRow> { r };
            var chosen = new List<ComponentRow> { r };
            if (eff.IsBundle && members.Count > 1)
            {
                string bn = eff.BundleName.Length > 0 ? eff.BundleName : eff.BundleId;
                var cd = new BundleScopeDialog(this, r.Component, bn, members.Select(m => m.Component).ToList());
                cd.ShowDialog();
                if (cd.Choice == 0) return;
                if (cd.Choice == 1)
                {
                    var others = members.Where(m => m != r).Select(m => m.Component).ToList();
                    if (!BundleGuardV1423.ConfirmSingleMemberPartialUpdate(this, r.Component, bn, others)) return;
                }
                if (cd.Choice == 2) chosen = members;
            }
            var items = chosen.Select(m => SourceLinks.MakePushItem(m, cat)).ToList();
            PushDialog dlg = null;
            dlg = new PushDialog(this, items, openFs, l => AppendLog(l), () =>
            {
                AppendLog("Refreshing " + string.Join(", ", chosen.Select(m => m.Component).ToArray()) + " in place after update (affected rows only, no full rescan)…");
                RefreshRowsAfterPush(dlg.LastResult, items);
            });
            dlg.Title = chosen.Count > 1 ? "Update bundle (" + chosen.Count + " mods)" : "Update " + r.Component;
            ShowModelessV1736(dlg);
        }

        // v1.4.12: single Disable / Enable toggle — moves/flags the item, then refreshes ONLY this row in place.
        public int SingleRowToggleRefreshesForTest = 0;
        public static Func<ComponentRow, bool> FtpsrvConfirmHookForTest = null;
        public static Func<ISwitchFs> ToggleSourceHookForTest = null;

        public void ToggleRowForTest(ComponentRow r) { ToggleRowEnabled(r); }

        void OnRowDisableToggleClick(ComponentRow r)
        {
            if (r == null || MutatingBusyV1435) return;   // v1.4.35
            if (DisableToggle.NeedsFtpsrvConfirmation(r))
            {
                bool yes;
                if (FtpsrvConfirmHookForTest != null) yes = FtpsrvConfirmHookForTest(r);
                else yes = MessageBox.Show(this, DisableToggle.FtpsrvWarning, "Disable ftpsrv?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
                if (!yes) { AppendLog("Disable ftpsrv cancelled — nothing was changed."); return; }
            }
            ToggleRowEnabled(r);
        }

        void StartBackgroundConflictScan()
        {
            if (conflictCtsV1425 != null) { try { conflictCtsV1425.Cancel(); } catch { } }
            var conflictCts = new System.Threading.CancellationTokenSource();
            conflictCtsV1425 = conflictCts;
            var conflictToken = conflictCts.Token;
            if ((!isTestMode && !Program.SelfTestRunV1422) || ArcEarlySourceHookForTest != null) StartEarlyArcProfileFetchV1422("conflict scan");   // v1.4.22
            string mode = scanModeOverride;
            BackgroundEtaV2217.Start("bgconflict", "Background conflict scan", 0, "mods", false, 0);   // v2.2.17
            LowPriorityWorkerV189.Start("SuaConflictScanV189", () =>
            {
                try
                {
                    var log = new List<string>(); string kind;
                    var fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, log, out kind);
                    if (fs == null) return;
                    var res = ModConflictDetector.ScanEnabledMods(fs, false, pEta => { if (pEta != null) BackgroundEtaV2217.Report("bgconflict", pEta.ScannedMods, pEta.TotalMods, null); }, conflictToken);   // v2.2.17
                    if (res.Cancelled || conflictToken.IsCancellationRequested) return;
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                    {
                        if (conflictToken.IsCancellationRequested) return;
                        ModConflictDetector.ApplyToRows(smashRows, res);
                        if (activePage == AppPage.Smash) ModConflictDetector.ApplyToRows(allRows, res);
                        UpdateArcProfilePickerVisibilityV1420();   // v1.4.20
                        QueueProfileSyncV190();   // v1.9.0
                        if (!Program.SelfTestRunV1422) PublishFromMainV2121("scan");   // v2.1.21: gallery cards + open managers
                    }));
                }
                catch { }
                finally { BackgroundEtaV2217.End("bgconflict"); }   // v2.2.17
            });
        }

        internal void OpenConflictDetectorForTestV2114(string focusMod) { OpenConflictDetector(focusMod); }   // v2.1.14
        void OpenConflictDetector(string focusMod)
        {
            if ((!isTestMode && !Program.SelfTestRunV1422) || ArcEarlySourceHookForTest != null) StartEarlyArcProfileFetchV1422("conflict detector");   // v1.4.22
            string mode = scanModeOverride;
            Func<ISwitchFs> openFs = ToggleSourceHookForTest != null
                ? ToggleSourceHookForTest
                : (Func<ISwitchFs>)(() => { var l = new List<string>(); string k; return SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out k); });
            var dlg = new ConflictDetectorDialog(this, openFs, smashRows, focusMod, l => AppendLog(l), (result, disabledFolders) =>
            {
                if (disabledFolders != null && disabledFolders.Count > 0)
                {
                    var set = new HashSet<string>(disabledFolders, StringComparer.OrdinalIgnoreCase);
                    foreach (var r in smashRows)
                    {
                        string f = ModConflictDetector.ExtractModFolderName(r);
                        if (set.Contains(f) && !DisableToggle.IsDisabledRow(r))
                        {
                            r.SwitchPath = DisableToggle.CosmeticDisabledDir + "/" + f;
                            r.IsDisabled = true;
                            DisableToggle.MarkDisabled(r);
                            r.RaiseToggleChanged();
                        }
                    }
                }
                ModConflictDetector.ApplyToRows(smashRows, result);
                QueueProfileSyncV190();   // v1.9.0
                if (activePage == AppPage.Smash)
                {
                    ModConflictDetector.ApplyToRows(allRows, result);
                    ApplyRowFilter();
                    UpdateSummary();
                    UpdatePushButton();
                }
            if (disabledFolders != null && disabledFolders.Count > 0) PublishFromMainV2121("detector");   // v2.1.21
            });
            dlg.AttachModSyncV2121(); dlg.JumpToModV2114 = JumpToSmashModV2114;   // v2.1.14: "Jump to" buttons navigate the main mod list
            ShowModelessV1736(dlg);
        }

        // v2.1.14: conflict detector "Jump to" - show the Smash Mods page, clear search/status filters so the mod is
        // visible, select it and scroll it into view in Details view and Gallery view. Works in Hardware and Emulator Mode.
        internal bool JumpToSmashModV2114(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            try
            {
                if (activePage != AppPage.Smash) SwitchPage(AppPage.Smash, false);
                ComponentRow target = null;
                foreach (var r in smashRows)
                {
                    if (string.Equals(ModConflictDetector.ExtractModFolderName(r), folder, StringComparison.OrdinalIgnoreCase)) { target = r; break; }
                }
                if (target == null)
                {
                    foreach (var r in smashRows)
                    {
                        if (string.Equals(r.Component, folder, StringComparison.OrdinalIgnoreCase) || string.Equals(r.ModFolder, folder, StringComparison.OrdinalIgnoreCase)) { target = r; break; }
                    }
                }
                if (target == null) return false;

                if (sectionFilter != "All") sectionFilter = "All";
                resettingSearchUi = true;
                try
                {
                    searchQuery = "";
                    statusFilter = RowSearch.All;
                    if (searchBox != null) searchBox.Text = "";
                    if (statusFilterBox != null) statusFilterBox.SelectedIndex = 0;
                }
                finally { resettingSearchUi = false; }
                ApplyRowFilter();

                if (grid != null)
                {
                    try
                    {
                        grid.SelectedItem = target;
                        grid.ScrollIntoView(target);
                        grid.UpdateLayout();
                        var dgRow = grid.ItemContainerGenerator.ContainerFromItem(target) as System.Windows.Controls.DataGridRow;
                        if (dgRow != null) dgRow.BringIntoView();
                    }
                    catch { }
                }

                if (galleryModeV1780)
                {
                    try
                    {
                        RefreshGalleryV1780();
                        UpdateLayout();
                        string key = GalleryRowKeyV17100(target);
                        Border card = null;
                        foreach (var c in AllGalleryCardsV17127())
                        {
                            if (string.Equals(Convert.ToString(c.DataContext), key, StringComparison.Ordinal)) { card = c; break; }
                        }
                        if (card != null)
                        {
                            SelectGalleryCardV17127(card);
                            card.BringIntoView();
                        }
                    }
                    catch { }
                }

                try
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                }
                catch { }
                return true;
            }
            catch { return false; }
        }

        // v2.1.16: visible error when an Enable / Disable toggle fails (never only a subtle status line).
        public static Action<string> ToggleFailureHookForTestV2116 = null;
        public int ToggleFailuresShownForTestV2116 = 0;
        void ShowToggleFailureV2116(string msg)
        {
            ToggleFailuresShownForTestV2116++;
            if (ToggleFailureHookForTestV2116 != null) { ToggleFailureHookForTestV2116(msg); return; }
            if (isTestMode || Program.SelfTestRunV1422) return;   // never a modal dialog in CI
            try { MessageBox.Show(this, msg, "Could not change mod", MessageBoxButton.OK, MessageBoxImage.Warning); } catch { }
        }

        void ToggleRowEnabled(ComponentRow row)
        {
            if (row == null || !DisableToggle.CanToggle(row)) return;
            if (!TryBeginWriteV1737("Toggling " + row.Component)) return;   // v1.7.52 gate
            string mode = scanModeOverride;
            string before = DisableToggle.ButtonText(row);
            bool isArcEnable = DisableToggle.KindOf(row) == DisableKind.Cosmetic && DisableToggle.IsDisabledRow(row);
            bool isArcDisable = DisableToggle.KindOf(row) == DisableKind.Cosmetic && !DisableToggle.IsDisabledRow(row);
            string modFolder = ModConflictDetector.ExtractModFolderName(row);

            SetRowStatusMessage((before == "Disable" ? "Disabling " : "Enabling ") + row.Component + "…");
            var t = new Thread(() =>
            {
                DisableResult res = null;
                var alsoDisabledFolders = new List<string>();
                bool arcPresetToggle = false;   // v1.4.22
                HashSet<string> enabledModFiles = null;
                try
                {
                    ISwitchFs fs;
                    if (ToggleSourceHookForTest != null) fs = ToggleSourceHookForTest();
                    else { var l = new List<string>(); string kind; fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind); }
                    var target = fs != null ? PushEngine.Wrap(fs, null) : null;

                    // v1.4.16: Pre-Enable conflict check for ARCropolis /ultimate/mods/ mods.
                    if (isArcEnable && fs != null && target != null && !string.IsNullOrEmpty(modFolder))
                    {
                        string disabledRel = DisableToggle.CosmeticDisabledDir + "/" + modFolder;
                        if (ArcPresetToggleV1422.Enabled && ArcPresetToggleV1422.IsArcModsRow(row))
                        {
                            try
                            {
                                if (ArcPresetToggleV1422.ActiveState() == null)
                                {
                                    var arcMods1 = fs.List(ModConflictDetector.ModsRootRel).Where(e => e != null && e.IsDir).Select(e => e.Name).ToList();
                                    ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, arcMods1);
                                }
                                if (ArcPresetToggleV1422.Handles(row)) disabledRel = "ultimate/mods/" + modFolder;   // v1.4.22
                            }
                            catch { }
                        }
                        IncomingConflictCheckResult checkRes = null;
                        bool cacheWarm = ModConflictDetector.Cache.IsPopulatedFor(fs.Describe());
                        if (!cacheWarm && ConflictWarningDialog.DecisionHookForTest == null)
                        {
                            // Cold cache in interactive UI: show non-blocking progress bar dialog with Cancel.
                            Dispatcher.Invoke(new Action(() =>
                            {
                                var progDlg = new ConflictScanProgressDialog(this, "Checking Mod Conflicts — " + row.Component, (onProg, tok) =>
                                {
                                    enabledModFiles = ModConflictDetector.ScanSingleMod(fs, disabledRel, tok);
                                    if (tok.IsCancellationRequested) return new IncomingConflictCheckResult { Cancelled = true };
                                    return ModConflictDetector.CheckIncomingAgainstEnabled(modFolder, enabledModFiles, fs, false, onProg, tok);
                                });
                                progDlg.ShowDialog();
                                checkRes = progDlg.WasCancelled ? new IncomingConflictCheckResult { Cancelled = true } : progDlg.Result;
                            }));
                        }
                        else
                        {
                            enabledModFiles = ModConflictDetector.ScanSingleMod(fs, disabledRel, CancellationToken.None);
                            checkRes = ModConflictDetector.CheckIncomingAgainstEnabled(modFolder, enabledModFiles, fs, false, null, CancellationToken.None);
                        }

                        if (checkRes != null && checkRes.Cancelled)
                        {
                            Dispatcher.BeginInvoke(new Action(() => { EndExternalWriteV1435(); SetRowStatusMessage("Enable cancelled."); }));   // v1.7.52 gate release
                            return;
                        }
                        if (checkRes != null && checkRes.HasConflicts)
                        {
                            var ctx = new ConflictWarningContext
                            {
                                ModName = modFolder,
                                IsInstall = false,
                                ConflictsByMod = checkRes.ConflictsByMod,
                                AllOverlappingFiles = checkRes.AllOverlappingFiles
                            };
                            ConflictWarningDecision decision = ConflictWarningDecision.Cancel;
                            Dispatcher.Invoke(new Action(() => { decision = ConflictWarningDialog.Prompt(this, ctx); }));

                            if (decision == ConflictWarningDecision.Cancel)
                            {
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    EndExternalWriteV1435();   // v1.7.52 gate release
                                    AppendLog("Enable of " + row.Component + " cancelled due to mod conflict.");
                                    SetRowStatusMessage("Enable cancelled — nothing was changed.");
                                }));
                                return;
                            }
                            if (decision == ConflictWarningDecision.DisableConflictingAndProceed)
                            {
                                foreach (var cf in checkRes.ConflictsByMod.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
                                {
                                    var synth = new ComponentRow
                                    {
                                        Component = cf,
                                        ModFolder = cf,
                                        Category = "Cosmetic Mod",
                                        IsCosmeticMod = true,
                                        OnSwitch = "yes",
                                        SwitchPath = "ultimate/mods/" + cf
                                    };
                                    var dRes = ArcPresetToggleV1422.Handles(synth)
                                        ? ArcPresetToggleV1422.Run(synth, fs, target, m => Dispatcher.BeginInvoke(new Action(() => AppendLog(m))))   // v1.4.22
                                        : DisableToggle.Run(synth, target, m => Dispatcher.BeginInvoke(new Action(() => AppendLog(m))));
                                    if (dRes.Ok)
                                    {
                                        alsoDisabledFolders.Add(cf);
                                        ModConflictDetector.Cache.RemoveMod(cf);
                                    }
                                    else
                                    {
                                        res = dRes;
                                        break;
                                    }
                                }
                            }
                        }
                    }

                    if ((isArcEnable || isArcDisable) && fs != null && ArcPresetToggleV1422.ActiveState() == null && ArcPresetToggleV1422.Enabled)
                    {
                        // v1.4.22: make sure the selected ARCropolis profile/workspace state is known before deciding how to toggle.
                        try
                        {
                            var arcMods0 = fs.List(ModConflictDetector.ModsRootRel).Where(e => e != null && e.IsDir).Select(e => e.Name).ToList();
                            ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, arcMods0);
                        }
                        catch { }
                    }
                    arcPresetToggle = ArcPresetToggleV1422.Handles(row);   // v1.4.22
                    if (res == null && arcPresetToggle)
                        res = ArcPresetToggleV1422.Run(row, fs, target, m => Dispatcher.BeginInvoke(new Action(() => AppendLog(m))));
                    if (res == null)
                        res = DisableToggle.Run(row, target, m => Dispatcher.BeginInvoke(new Action(() => AppendLog(m))));

                    if (res.Ok)
                    {
                        if (arcPresetToggle) { /* v1.4.22: ARCropolis state already re-read by ArcPresetToggleV1422 */ }
                        else if (isArcDisable && !string.IsNullOrEmpty(modFolder))
                            ModConflictDetector.Cache.RemoveMod(modFolder);
                        else if (isArcEnable && !string.IsNullOrEmpty(modFolder))
                        {
                            ModConflictDetector.Cache.UpsertMod(modFolder, enabledModFiles ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                            // v1.4.18: re-read ARCropolis presets so mods disabled inside ARCropolis stay out of active conflicts.
                            try
                            {
                                if (fs != null)
                                {
                                    var arcMods = fs.List(ModConflictDetector.ModsRootRel).Where(e => e != null && e.IsDir).Select(e => e.Name).ToList();
                                    ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, arcMods);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch (Exception ex) { res = new DisableResult { Message = "Could not change " + row.Component + ": " + ex.Message }; }
                var updatedConflicts = (isArcEnable || isArcDisable) ? ModConflictDetector.ComputeCachedV2123() : null;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    EndExternalWriteV1435();   // v1.7.52
                    if (res.Ok)
                    {
                        SingleRowToggleRefreshesForTest++;
                        if (!string.IsNullOrEmpty(res.NewPath)) row.SwitchPath = res.NewPath;
                        row.ArcDisabledByPresetV1422 = arcPresetToggle && res.NowDisabled;   // v1.4.22
                        if (res.NowDisabled)
                        {
                            row.IsDisabled = true;
                            if (arcPresetToggle) ArcPresetToggleV1422.MarkDisabledKeepInfoV1424(row);   // v1.4.24
                            else DisableToggle.MarkDisabled(row);
                        }
                        else
                        {
                            row.IsDisabled = false;
                            row.Installed = row.IsCosmeticMod ? "Installed" : (string.IsNullOrEmpty(row.Installed) || row.Installed == "Disabled" ? "installed" : row.Installed);
                            bool linked = LinkedStatusRule.IsLinked(row);
                            row.Status = linked ? (row.IsCosmeticMod ? "Up to date (GameBanana)" : "Up to date") : "Installed";
                            row.StatusKind = "ok";
                            if (linked && !row.IsCosmeticMod) { try { SourceLinks.ApplyBundleLabels(row); } catch { } }
                            row.Compat = row.IsCosmeticMod ? "SSBU 13.0.5 (ARCropolis)" : ("Enabled — row refreshed in place." + (DisableToggle.KindOf(row) == DisableKind.Sysmodule || DisableToggle.KindOf(row) == DisableKind.Overlay ? " Reboot the Switch so it takes effect." : ""));
                        }
                        row.RaiseToggleChanged();

                        if (alsoDisabledFolders.Count > 0)
                        {
                            var set = new HashSet<string>(alsoDisabledFolders, StringComparer.OrdinalIgnoreCase);
                            foreach (var r2 in smashRows.Concat(allRows).Distinct())
                            {
                                string f2 = ModConflictDetector.ExtractModFolderName(r2);
                                if (set.Contains(f2) && !DisableToggle.IsDisabledRow(r2))
                                {
                                    if (!arcPresetToggle) r2.SwitchPath = DisableToggle.CosmeticDisabledDir + "/" + f2;   // v1.4.22: preset disable keeps the folder in place
                                    else r2.ArcDisabledByPresetV1422 = true;
                                    r2.IsDisabled = true;
                                    if (arcPresetToggle) ArcPresetToggleV1422.MarkDisabledKeepInfoV1424(r2);   // v1.4.24
                                    else DisableToggle.MarkDisabled(r2);
                                    r2.RaiseToggleChanged();
                                }
                            }
                        }

                        if (updatedConflicts != null)
                        {
                            ModConflictDetector.ApplyToRows(smashRows, updatedConflicts);
                            if (activePage == AppPage.Smash) ModConflictDetector.ApplyToRows(allRows, updatedConflicts);
                        }

                        ApplyRowFilter();
                        UpdateSummary();
                        UpdatePushButton();
                        SetRowStatusMessage(res.Message);
                        if (isArcEnable || isArcDisable) WorkspaceStateV217.NotifyChangedV2117(ToolSdRootV1514(), false);
                    }
                    else
                    {
                        string failMsg = res != null ? res.Message : "Could not change " + row.Component + ": unknown error.";
                        AppendLog(failMsg);
                        if (busyText != null) { busyText.Text = failMsg; busyText.Foreground = (res != null && res.Refused) ? Accent : new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)); }
                        // v2.1.16 (Eric): a failed Enable / Disable is never silent - show a visible error dialog.
                        ShowToggleFailureV2116(failMsg);
                    }
                }));
            });
            t.IsBackground = true; t.Start();
        }

        // v1.4.17: remove an uninstalled row in place without triggering a full Switch/SD rescan.
        public void RemoveUninstalledRowInPlace(ComponentRow r)
        {
            if (r == null) return;
            try { ScanResultCacheV226.RemoveModV2220(r); } catch { }   // v2.2.20: drop saved scan results of an uninstalled mod
            allRows.RemoveAll(x => x == r);
            switchRows.RemoveAll(x => x == r);
            smashRows.RemoveAll(x => x == r);
            viewRows.Remove(r);

            if (ModConflictDetector.IsArcModRow(r) || r.IsCosmeticMod)
            {
                string folder = ModConflictDetector.ExtractModFolderName(r);
                if (!string.IsNullOrEmpty(folder))
                {
                    ModConflictDetector.Cache.RemoveMod(folder);
                    if (ModConflictDetector.Cache.HasData)
                    {
                        var updated = ModConflictDetector.ComputeCachedV2123();
                        ModConflictDetector.ApplyToRows(smashRows, updated);
                        if (activePage == AppPage.Smash) ModConflictDetector.ApplyToRows(allRows, updated);
                    }
                }
            }

            BuildFilterPills();
            RefreshGridView();
            UpdateSummary();
            UpdatePushButton();
            UpdateOverlayBanner(switchRows.Count > 0);
            SetRowStatusMessage("Uninstalled " + (r.Component ?? "item") + " — removed from list in place.");
            AppendLog("Uninstalled " + (r.Component ?? "item") + " — removed row in place (no full rescan).");
            if (ModConflictDetector.IsArcModRow(r) || r.IsCosmeticMod) PublishFromMainV2121("uninstall");   // v2.1.21
        }

        void OnRowUninstallClick(ComponentRow r)
        {
            if (r == null || MutatingBusyV1435) return;   // v1.4.35
            var req = UninstallEngine.BuildRequest(r, Catalog.Load());
            string mode = scanModeOverride;
            Func<ISwitchFs> openFs = () => { var l = new List<string>(); string kind; return SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind); };
            var dlg = new UninstallDialog(this, req, openFs, l => AppendLog(l), () =>
            {
                RemoveUninstalledRowInPlace(r);
            });
            ShowModelessV1736(dlg);
        }

        public string SectionFilterForTestV181 { get { return sectionFilter; } }
        public void ClickFilterPillForTestV181(string f) { SelectFilterPillV181(f); }
        internal void SelectFilterPillV181(string f)
        {
            if (string.IsNullOrEmpty(f)) f = "All";
            sectionFilter = (f != "All" && sectionFilter == f) ? "All" : f;
            BuildFilterPills();
            RefreshGridView();
        }

        void BuildFilterPills()
        {
            var names = activePage == AppPage.Smash ? SmashFilterNames : (EmulatorModeV200.On ? EmulatorFilterNamesV200 : SwitchFilterNames);
            // v1.8.9: same pills already shown -> update counts in place instead of rebuilding the bar.
            if (filterPills.Count == names.Length && filterBar.Children.Count == names.Length)
            {
                bool same189 = true;
                for (int i = 0; i < names.Length; i++)
                {
                    var p = filterPills[i];
                    bool act = sectionFilter == names[i];
                    if (Convert.ToString(p.Tag) != names[i] || !ReferenceEquals(filterBar.Children[i], p)
                        || !ReferenceEquals(p.Background, act ? Accent : GlassPill) || !(p.Child is TextBlock)) { same189 = false; break; }
                }
                if (same189)
                {
                    var counts189 = new Dictionary<string, int>();
                    foreach (var r in allRows) { string s = r.Section ?? ""; int c; counts189.TryGetValue(s, out c); counts189[s] = c + 1; }
                    for (int i = 0; i < names.Length; i++)
                    {
                        string f = names[i]; int c = 0;
                        if (f == "All") c = allRows.Count; else counts189.TryGetValue(f, out c);
                        var tb = (TextBlock)filterPills[i].Child;
                        string txt = f + " (" + c + ")";
                        if (tb.Text != txt) tb.Text = txt;
                    }
                    return;
                }
            }
            filterBar.Children.Clear();
            filterPills.Clear();
            foreach (var name in names)
            {
                string f = name;
                int count = f == "All" ? allRows.Count : allRows.Count(r => r.Section == f);
                bool active = sectionFilter == f;
                var tb = new TextBlock { Text = f + " (" + count + ")", FontWeight = FontWeights.SemiBold, Foreground = active ? Brushes.White : Fg, VerticalAlignment = VerticalAlignment.Center };
                var pill = new Border
                {
                    Child = tb, CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 3, 11, 3), Margin = new Thickness(0, 1, 6, 1),
                    Background = active ? Accent : GlassPill, Cursor = System.Windows.Input.Cursors.Hand, Tag = f
                };
                if (f == SectionMap.Cosmetic) pill.ToolTip = "ARCropolis mods in /ultimate/mods/: fighter skins, models, textures, UI / portraits and effects.";   // v1.4.14
                else if (f == SectionMap.Moveset) pill.ToolTip = "ARCropolis mods in /ultimate/mods/: movesets, gameplay mods, overhauls, balance / physics changes.";
                else if (f == SectionMap.StagesAudio) pill.ToolTip = "ARCropolis mods in /ultimate/mods/: stages, music, sound, voice and audio packs.";
                pill.MouseLeftButtonUp += (s, e) => SelectFilterPillV181(f);
                filterBar.Children.Add(pill);
                filterPills.Add(pill);
            }
        }

        void RefreshGridView()
        {
            if (scanLoading)
            {
                // v1.3.6: while rows stream in, keep the live ObservableCollection view.
                liveViewInit = false;
                SyncLiveView();
                return;
            }
            liveViewInit = false;
            var shown = allRows.Where(r => sectionFilter == "All" || r.Section == sectionFilter)
                               .OrderBy(r => SectionMap.OrderOf(r.Section)).ToList();
            var view = new ListCollectionView(shown);
            if (sectionFilter == "All" && shown.Select(r => r.Section).Distinct().Count() > 1)
                view.GroupDescriptions.Add(new PropertyGroupDescription("Section"));
            grid.ItemsSource = view;
            ApplyRowFilter();   // v1.3.12: keep search / status filter across view rebuilds
            // v1.2.1: don't leave the first row auto-selected after (re)loading the table.
            grid.UnselectAll();
            grid.SelectedItem = null;
            grid.CurrentCell = new DataGridCellInfo();
        }

        void SetRows(List<ComponentRow> rows)
        {
            allRows.Clear();
            if (rows != null) allRows.AddRange(rows);
            // v1.5.10: cached / refreshed rows never take the app out of the offline state; only a real connection does.
            UpdatePushButton();
            BuildFilterPills();
            RefreshGridView();
            UpdateDisconnectedListUiV152();
            ApplyArcGroupVisibilityV215();   // v2.1.5: re-evaluate Check Conflicts / Sync Metadata after rows change
            ScheduleViewPreloadDeferredV17134();   // v1.7.134: deferred past row paint
        }

        // v1.7.52: width nudge only when the list loads (e.g. Switch connected/scan rows land),
        // and only in windowed (Normal) mode — never at bare startup, never maximized.
        DateTime lastNudgeV1741 = DateTime.MinValue;
        void NudgeWindowForListV1740()
        {
            if (isTestMode || WindowState != WindowState.Normal) return;
            if ((DateTime.Now - lastNudgeV1741).TotalSeconds < 10) return;   // v1.7.52
            lastNudgeV1741 = DateTime.Now;
            var nudge = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            nudge.Tick += (s3, e3) =>
            {
                nudge.Stop();
                try
                {
                    if (WindowState != WindowState.Normal) return;
                    double w0 = Width;
                    Width = w0 + 3;
                    var back = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(5000) };
                    back.Tick += (s4, e4) => { back.Stop(); try { if (WindowState == WindowState.Normal) Width = w0; } catch { } FitColumnsToWidth(); };
                    back.Start();
                }
                catch { }
            };
            nudge.Start();
        }

        void ShowRows(List<ComponentRow> rows)
        {
            SetRows(rows);
            int upd = 0, err = 0;
            foreach (var r in rows) { if (r.StatusKind == "update") upd++; if (r.StatusKind == "error") err++; }
            summaryText.Text = rows.Count + " components · " + (upd == 0 ? "no updates" : upd + " update" + (upd == 1 ? "" : "s") + " available") + (err > 0 ? " · " + err + " error(s)" : "");
            summaryText.Foreground = upd > 0 ? Amber : (err > 0 ? Red : Green);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(FitColumnsToWidth));   // refit once rows (and scrollbar) exist
            if (rows != null && rows.Count > 0) NudgeWindowForListV1740();   // v1.7.52: only once a mod actually loads
        }

        void OpenSettings()
        {
            var w = new SettingsWindow { Owner = this };
            // v1.4.18: portable config export reads the last scanned rows (toggle states); import never touches the Switch.
            w.PortableRowsProvider = () => new PortableRowsSnapshot
            {
                SwitchRows = switchRows.ToList(), SmashRows = smashRows.ToList(), Scanned = switchScanned || smashScanned
            };
            if (w.ShowDialog() == true) AppendLog("Settings saved.");
            if (w.PortableConfigChanged) AppendLog("Portable config imported. Run Scan Switch / SD to refresh sources. Imported toggle states are recorded only; the Switch was not changed.");
        }

        // ---------------- script runner ----------------
        void RunScript(string label, string args, bool updateTable)
        {
            RunScript(label, args, updateTable, null);
        }

        // v1.6.8 test hooks
        internal void SetReadOnlyBusyStateForTestV168(bool on) { readOnlyBusyV168 = on; SetBusy(on, on ? "Ping Switch Wi-Fi" : null); }   // simulates a running read-only Ping / status publish
        internal bool ReadOnlyBusyForTestV168 { get { return readOnlyBusyV168; } }
        internal bool BusyForTestV168 { get { return busy; } }

        void RunScript(string label, string args, bool updateTable, Action<int, string> after)
        {
            if (busy) return;
            if (EmulatorModeV200.On) { AppendLog(label + ": skipped in Emulator Mode."); return; }   // v2.0.0
            // v1.6.8: Status / Check / dry-run script runs are read-only, so they must not count as SD writes
            // (eject button stays green, closing the app does not warn). Only a real PushPlugin writes.
            string argsV168 = args ?? "";
            readOnlyBusyV168 = argsV168.IndexOf("PushPlugin", StringComparison.OrdinalIgnoreCase) < 0 || argsV168.IndexOf("-DryRun", StringComparison.OrdinalIgnoreCase) >= 0;
            SetBusy(true, label);
            AppendLog("=== " + label + " ===  (switch_updater.ps1 " + args + ")");
            Task.Factory.StartNew(() =>
            {
                int exit = -1;
                var sb = new StringBuilder();
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + Program.ScriptPath + "\" " + args,
                        WorkingDirectory = Program.BaseDir,
                        UseShellExecute = false, CreateNoWindow = true,
                        RedirectStandardOutput = true, RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                    };
                    using (var p = new Process { StartInfo = psi })
                    {
                        p.OutputDataReceived += (s, e) => { if (e.Data != null) { lock (sb) sb.AppendLine(e.Data); AppendLog(e.Data); } };
                        p.ErrorDataReceived += (s, e) => { if (e.Data != null) { lock (sb) sb.AppendLine(e.Data); AppendLog("ERROR: " + e.Data); } };
                        p.Start();
                        p.BeginOutputReadLine();
                        p.BeginErrorReadLine();
                        p.WaitForExit();
                        exit = p.ExitCode;
                    }
                }
                catch (Exception ex) { AppendLog("Failed to run switch_updater.ps1: " + ex.Message); }
                string output;
                lock (sb) output = sb.ToString();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    AppendLog("--- finished with exit code " + exit + " ---");
                    if (updateTable) ApplyTable(output);
                    ApplyLinkFromOutput(output);
                    LoadStatusFileIntoHeader();
                    readOnlyBusyV168 = false;   // v1.6.8
                    SetBusy(false, null);
                    RefreshHeartbeatAsync();
                    if (after != null) after(exit, output);
                }));
            });
        }

        void ApplyTable(string output)
        {
            var rows = CheckParser.Parse(output);
            if (rows.Count == 0) { AppendLog("No component table found in the check output."); return; }
            SetRows(rows);
            int upd = 0, err = 0;
            foreach (var r in rows) { if (r.StatusKind == "update") upd++; if (r.StatusKind == "error") err++; }
            summaryText.Text = rows.Count + " components · " + (upd == 0 ? "no updates" : upd + " update" + (upd == 1 ? "" : "s") + " available") + (err > 0 ? " · " + err + " error(s)" : "");
            summaryText.Foreground = upd > 0 ? Amber : (err > 0 ? Red : Green);
        }

        const string NotConnectedMsg = "Not connected — make sure your PC and Switch are on the same Wi-Fi (or hotspot) and ftpsrv is running";

        void SetLink(bool online, string ipPort)
        {
            if (EmulatorModeV200.On) { ApplyEmulatorLinkV200(); return; }   // v2.0.0
            NoteConnFtpLinkV1438(online, ipPort);   // v1.4.38
            linkOnline = online;
            if (connectBanner != null) connectBanner.Visibility = online ? Visibility.Collapsed : Visibility.Visible;
            if (online)
            {
                linkText.Text = "● " + SwitchTargetV151.Ftp(ipPort).Label + " — connected at " + ipPort;   // v1.5.1: name the source
                linkText.Foreground = Green;
                var m = Regex.Match(ipPort, @"^([0-9.]+)");
                if (m.Success) lastKnownIp = m.Groups[1].Value;
                ExitDisconnectedListStateV152(false);
            }
            else
            {
                linkText.Text = "● " + NotConnectedMsg;
                linkText.Foreground = Red;
                EnterDisconnectedListStateV152();
            }
        }

        void ApplyLinkFromOutput(string output)
        {
            if (output == null) return;
            if (UsbConnectionsV210.IsUsbState(connCoreV1438.State)) return;   // v2.1.0: keep the USB transport status
            var m = Regex.Match(output, @"Wi-Fi link:\s+OK \(([^)]+)\)");
            if (m.Success) { SetLink(true, m.Groups[1].Value); return; }
            m = Regex.Match(output, @"Switch:\s+ONLINE at (\S+)");
            if (m.Success) { SetLink(true, m.Groups[1].Value); return; }
            m = Regex.Match(output, @"Source: live Switch at (\S+) via FTP");
            if (m.Success) { SetLink(true, m.Groups[1].Value); return; }
            if (Regex.IsMatch(output, @"Wi-Fi link:\s+OFFLINE") || output.Contains("NOT FOUND") || output.Contains("Switch offline/unreachable"))
            { SetLink(false, null); return; }
            m = Regex.Match(output, @"^Switch:\s+(\S+):5000", RegexOptions.Multiline);
            if (m.Success) { SetLink(true, m.Groups[1].Value + ":5000"); }
        }

        static string ShortCheckedV1756(string lc)
        {
            if (string.IsNullOrEmpty(lc)) return "unknown";
            DateTime dt;
            if (DateTime.TryParse(lc, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return dt.ToString("hh:mm tt", CultureInfo.InvariantCulture);
            return lc.Length > 12 ? lc.Substring(lc.Length - 12) : lc;
        }

        void LoadStatusFileIntoHeader()
        {
            try
            {
                string f = Path.Combine(Program.BaseDir, "update_status.txt");
                if (!File.Exists(f)) { checkedText.Text = "Last checked: never"; pingedText.Text = "Last Pinged: never"; return; }
                string lc = null, lp = null, link = null;
                foreach (string l in File.ReadAllLines(f))
                {
                    if (l.StartsWith("last_checked=")) lc = l.Substring(13).Trim();
                    else if (l.StartsWith("last_pinged=")) lp = l.Substring(12).Trim();
                    else if (l.StartsWith("link=")) link = l.Substring(5).Trim();
                }
                checkedText.Text = "Last checked: " + (lc ?? "unknown"); checkedText.ToolTip = "Last checked " + (lc ?? "unknown");
                pingedText.Text = "Last Pinged: " + (lp ?? "never");
                if (link != null && linkText.Text.StartsWith("Checking"))
                {
                    var m = Regex.Match(link, @"^OK \(([^)]+)\)");
                    if (m.Success) SetLink(true, m.Groups[1].Value); else SetLink(false, null);
                }
            }
            catch { }
        }

        void RefreshHeartbeatAsync()
        {
            if (EmulatorModeV200.On) { UpdateEmulatorRunningV200(); return; }   // v2.0.0
            if (hbBusy) return;
            var usbStateV210 = connCoreV1438.State;   // v2.1.0
            if (usbStateV210 == ConnKindV1438.Mtp) return;
            if (usbStateV210 == ConnKindV1438.UsbBridge)
            {
                hbBusy = true;
                Task.Factory.StartNew(() =>
                {
                    int st = -1;
                    try { var u = UsbConnectionsV210.CurrentUsb; if (u != null) st = u.Client.Ping().SmashRunning ? 1 : 0; } catch { }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (connCoreV1438.State == ConnKindV1438.UsbBridge) ApplyUsbHeartbeatV210(st);
                        hbBusy = false;
                    }));
                });
                return;
            }
            hbBusy = true;
            string ip = lastKnownIp ?? Heartbeat.CachedIp();
            bool online = linkOnline;
            Task.Factory.StartNew(() =>
            {
                int r = online ? Heartbeat.Check(ip) : -1;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!UsbConnectionsV210.IsUsbState(connCoreV1438.State)) ApplyHeartbeatResultV158(linkOnline, r);   // v2.1.0
                    hbBusy = false;
                }));
            });
        }

        // v1.5.8: while the Switch is not connected, never show cached firmware / SSBU values.
        bool versionsNotDetectedV158;
        internal void ApplyDisconnectedVersionBadgesV158()
        {
            versionsNotDetectedV158 = true;
            if (fwBadgeText != null) { fwBadgeText.Text = "Switch firmware: Not detected"; fwBadgeText.Foreground = Red; fwBadgeText.ToolTip = "No Switch connection detected. The firmware version is read once a Switch SD card or Wi-Fi connection is detected and scanned."; }
            if (ssbuBadgeText != null) { ssbuBadgeText.Text = "SSBU version: Not detected"; ssbuBadgeText.Foreground = Red; ssbuBadgeText.ToolTip = "No Switch connection detected. The SSBU version is read once a Switch SD card or Wi-Fi connection is detected and scanned."; }
        }
        internal void ClearDisconnectedVersionBadgesV158()
        {
            // Keep "Not detected" until a fresh scan reports versions (UpdateVersionBadges clears the flag).
            versionsNotDetectedV158 = false;
        }

        void UpdateVersionBadges(ConsoleVersions cv)
        {
            consoleVersions = cv;
            if (versionsNotDetectedV158 || isSwitchDisconnectedV152) { ApplyDisconnectedVersionBadgesV158(); return; }
            LastConsoleVersions = cv;
            fwBadgeText.Text = cv.HosBadge();
            fwBadgeText.Foreground = cv.Hos.Length == 0 ? Muted : (cv.HosNewerAvailable ? Amber : Green);
            fwBadgeText.ToolTip = "Switch firmware " + (cv.HosSource.Length > 0 ? "source: " + cv.HosSource : "not detected") + (cv.Ams.Length > 0 ? " · Atmosphère " + cv.Ams : "") + " · change in Settings…";
            ssbuBadgeText.Text = cv.SsbuBadge();
            ssbuBadgeText.Foreground = cv.Ssbu.Length == 0 ? Muted : (cv.SsbuNewerAvailable ? Amber : Green);
            ssbuBadgeText.ToolTip = "Super Smash Bros. Ultimate version " + (cv.SsbuSource.Length > 0 ? "source: " + cv.SsbuSource : "not detected") + " · change in Settings…";
        }

        bool versionsBusy = false;
        void RefreshVersionsAsync()
        {
            if (versionsBusy) return;
            versionsBusy = true;
            Task.Factory.StartNew(() =>
            {
                ConsoleVersions cv = null; string kind = null; bool sourceOpened = false;
                try
                {
                    var log = new List<string>();
                    var fs = SwitchScanner.OpenSource(AppSettings.Load(), scanModeOverride, log, out kind);
                    sourceOpened = fs != null;
                    cv = ConsoleVersionDetector.Detect(fs);
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    // v1.7.81: opening the SD/FTP source proves a connection; leave the
                    // disconnected state before applying badges or they stay "Not detected".
                    if (sourceOpened) ReconcileConnectedUiAfterScanV167(kind);
                    if (cv != null) UpdateVersionBadges(cv);
                    versionsBusy = false;
                }));
            });
        }

        // ---------------- overlay "Request PC Check" flag ----------------
        public const string CheckRequestPath = "ultimate/autoupdater/check_request.txt";

        // Returns true if the flag was present (and removes it). Works over Wi-Fi FTP or a plugged-in SD card.
        public static bool TakeCheckRequest(ISwitchFs fs, List<string> log)
        {
            if (fs == null) return false;
            try
            {
                bool present = fs.List("ultimate/autoupdater").Any(e => !e.IsDir && string.Equals(e.Name, "check_request.txt", StringComparison.OrdinalIgnoreCase));
                if (!present) return false;
                string text = "";
                try { var b = fs.ReadBytes(CheckRequestPath, 1024); if (b != null) text = Encoding.UTF8.GetString(b).Replace("\r", " ").Replace("\n", " ").Trim(); } catch { }
                bool deleted = fs.DeleteFile(CheckRequestPath);
                log.Add("Switch overlay requested a PC check (" + fs.Describe() + ")" + (text.Length > 0 ? ": " + text : "") + (deleted ? " — request flag cleared." : " — could not delete the request flag."));
                return deleted;
            }
            catch { return false; }
        }

        void PollCheckRequestAsync()
        {
            if (EmulatorModeV200.On) return;   // v2.0.0
            if (busy || checkRequestBusy) return;
            checkRequestBusy = true;
            string modeOverride = scanModeOverride;
            Task.Factory.StartNew(() =>
            {
                bool requested = false;
                var log = new List<string>();
                try
                {
                    string kind;
                    var fs = SwitchScanner.OpenSource(AppSettings.Load(), modeOverride, log, out kind);
                    requested = TakeCheckRequest(fs, log);
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    checkRequestBusy = false;
                    if (!requested || busy) { if (requested) foreach (var l in log) AppendLog(l); return; }
                    foreach (var l in log) AppendLog(l);
                    RunCheckWithRemoteSources("Check for Updates (requested from Switch overlay)", "-Mode Check -PublishStatus", true);
                }));
            });
        }

        // ---------------- Stage firmware for Daybreak ----------------
        // Upfront notice shown before the user picks a firmware folder/.zip.
        bool ShowFirmwareNotice()
        {
            var w = new Window
            {
                Title = "Stage Firmware for Daybreak — please read", Width = 640, SizeToContent = SizeToContent.Height, Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Bg, Foreground = Fg, FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
                ResizeMode = ResizeMode.NoResize
            };
            var sp = new StackPanel { Margin = new Thickness(20) };
            sp.Children.Add(new TextBlock { Text = "Before staging firmware", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Amber });
            string[] points =
            {
                "Switch Mods Auto-Updater does NOT download Nintendo firmware files and does NOT flash or install firmware automatically.",
                "You must supply a firmware .zip or extracted folder of .nca files from a source you trust (such as a dump from your own Switch via TegraExplorer, or another trusted source you choose).",
                "Always update Atmosphère, Hekate, and sys-patch/sigpatches to versions that support the target firmware BEFORE installing in Daybreak.",
                "Clicking Continue lets you select your local firmware .zip or folder, pushes it cleanly to /firmware/<version>/ on your SD card, and then you open Daybreak on your Switch to install it safely."
            };
            foreach (var pt in points)
            {
                var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
                var dot = new TextBlock { Text = "•", Foreground = Amber, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 8, 0) };
                DockPanel.SetDock(dot, Dock.Left);
                row.Children.Add(dot);
                row.Children.Add(new TextBlock { Text = pt, Foreground = Fg, TextWrapping = TextWrapping.Wrap });
                sp.Children.Add(row);
            }
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var cont = new Button { Content = "Continue", Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var canc = new Button { Content = "Cancel", Padding = new Thickness(18, 6, 18, 6), IsCancel = true };
            cont.Click += (s, e) => { w.DialogResult = true; };
            btns.Children.Add(cont); btns.Children.Add(canc);
            sp.Children.Add(btns);
            w.Content = sp;
            return w.ShowDialog() == true;
        }

        string PickFirmwareSource()
        {
            var w = new Window
            {
                Title = "Stage Firmware for Daybreak", Width = 560, SizeToContent = SizeToContent.Height, Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Bg, Foreground = Fg, FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
                ResizeMode = ResizeMode.NoResize
            };
            var sp = new StackPanel { Margin = new Thickness(18) };
            sp.Children.Add(new TextBlock { Text = "Choose the Switch firmware you already have on this PC.", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Fg, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = "Pick a folder or a .zip that contains the firmware .nca files. This app never downloads or bundles Nintendo firmware, and it does not install firmware — Daybreak on the Switch does that.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 14) });
            string choice = null;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var bf = new Button { Content = "Choose folder…", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
            var bz = new Button { Content = "Choose .zip file…", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
            var bc = new Button { Content = "Cancel", Padding = new Thickness(14, 6, 14, 6), IsCancel = true };
            bf.Click += (s, e) => { choice = "folder"; w.DialogResult = true; };
            bz.Click += (s, e) => { choice = "zip"; w.DialogResult = true; };
            row.Children.Add(bf); row.Children.Add(bz); row.Children.Add(bc);
            sp.Children.Add(row);
            w.Content = sp;
            if (w.ShowDialog() != true) return null;
            if (choice == "folder")
            {
                using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Select the folder containing the Switch firmware .nca files" })
                    return fb.ShowDialog() == System.Windows.Forms.DialogResult.OK ? fb.SelectedPath : null;
            }
            var od = new OpenFileDialog { Title = "Select the Switch firmware .zip", Filter = "Firmware zip (*.zip)|*.zip|All files (*.*)|*.*" };
            return od.ShowDialog(this) == true ? od.FileName : null;
        }

        string AskVersionName(string inferred, FirmwareSource src)
        {
            var w = new Window
            {
                Title = "Firmware version folder", Width = 520, SizeToContent = SizeToContent.Height, Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Bg, Foreground = Fg, FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
                ResizeMode = ResizeMode.NoResize
            };
            var sp = new StackPanel { Margin = new Thickness(18) };
            sp.Children.Add(new TextBlock { Text = src.NcaFiles.Count + " firmware .nca file(s) found (" + (src.TotalBytes / 1048576.0).ToString("0.0") + " MB)" + (src.OtherFiles.Count > 0 ? "; " + src.OtherFiles.Count + " non-.nca file(s) will be skipped" : "") + ".", Foreground = Fg, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = "Version folder name on the SD card (files go to /firmware/<version>/):", Foreground = Muted, Margin = new Thickness(0, 10, 0, 4), TextWrapping = TextWrapping.Wrap });
            var tb = new TextBox { Text = inferred ?? "", Padding = new Thickness(6, 4, 6, 4), Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(tb);
            var err = new TextBlock { Text = "", Foreground = Red, Margin = new Thickness(0, 4, 0, 0) };
            sp.Children.Add(err);
            string result = null;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var ok = new Button { Content = "Next", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(16, 6, 16, 6), IsCancel = true };
            ok.Click += (s, e) =>
            {
                string v = tb.Text.Trim();
                if (!FirmwareStaging.ValidVersionName(v)) { err.Text = "Use only letters, digits, dots, dashes or underscores (e.g. 23.6.0)."; return; }
                result = v; w.DialogResult = true;
            };
            row.Children.Add(ok); row.Children.Add(cancel);
            sp.Children.Add(row);
            w.Content = sp;
            return w.ShowDialog() == true ? result : null;
        }

        void StageFirmware()
        {
            if (EmulatorModeV200.On) return;   // v2.0.0
            if (WriteBlockedV1435) return;   // v1.4.35: dialogs may open while a page scan is loading
            if (!ShowFirmwareNotice()) { AppendLog("Stage Firmware cancelled at the notice."); return; }
            string picked = PickFirmwareSource();
            if (picked == null) return;
            var src = FirmwareStaging.Inspect(picked);
            if (!src.Ok)
            {
                AppendLog("Stage Firmware: " + src.Error);
                MessageBox.Show(this, src.Error, "Stage Firmware for Daybreak", MessageBoxButton.OK, MessageBoxImage.Warning);
                src.Cleanup();
                return;
            }
            AppendLog("Stage Firmware: " + src.NcaFiles.Count + " .nca file(s) found in " + picked + (src.InferredVersion.Length > 0 ? "; version inferred: " + src.InferredVersion : ""));
            string version = AskVersionName(src.InferredVersion, src);
            if (version == null) { src.Cleanup(); return; }

            var pending = FirmwareStaging.PreFirmwareUpdates(allRows);
            var cv = consoleVersions;
            string warn = "";
            if (pending.Count > 0)
                warn += "Update Atmosphère, Hekate, and patches first before installing new Switch firmware in Daybreak!\n\nUpdates available: " + string.Join(", ", pending.ToArray()) + "\n\n";
            if (cv != null && cv.Hos.Length > 0)
            {
                var cmp = ReleaseChecker.Compare(version, cv.Hos);
                if (cmp != null && cmp < 0) warn += "Note: " + version + " is older than the Switch firmware currently installed (" + cv.Hos + ").\n\n";
                else if (cmp != null && cmp == 0) warn += "Note: the Switch is already on firmware " + cv.Hos + ".\n\n";
            }
            if (warn.Length > 0)
            {
                if (MessageBox.Show(this, warn + "Continue staging firmware " + version + " anyway?", "Stage Firmware for Daybreak", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                { AppendLog("Stage Firmware cancelled after warning."); src.Cleanup(); return; }
            }

            SetBusy(true, "Stage Firmware for Daybreak");
            AppendLog("=== Stage Firmware for Daybreak (" + version + ") ===");
            string modeOverride = scanModeOverride;
            Task.Factory.StartNew(() =>
            {
                var log = new List<string>(); string kind = "";
                ISwitchFs target = null;
                try { target = SwitchScanner.OpenSource(AppSettings.Load(), modeOverride, log, out kind); } catch (Exception ex) { log.Add("Could not reach the Switch: " + ex.Message); }
                bool exists = false; string desc = "";
                if (target != null)
                {
                    desc = target.Describe();
                    try { exists = target.List(FirmwareStaging.TargetFolder(version)).Count > 0; } catch { }
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    foreach (var l in log) AppendLog(l);
                    SetBusy(false, null);
                    if (target == null)
                    {
                        src.Cleanup();
                        MessageBox.Show(this, NotConnectedMsg + ", or insert the Switch SD card into this PC.", "Stage Firmware for Daybreak", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    bool replace = false;
                    if (exists)
                    {
                        var rr = MessageBox.Show(this, "/firmware/" + version + "/ already has files on the Switch SD card.\n\nReplace them with the " + src.NcaFiles.Count + " selected .nca file(s)?", "Stage Firmware for Daybreak", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                        if (rr != MessageBoxResult.Yes) { AppendLog("Stage Firmware cancelled (folder exists)."); src.Cleanup(); return; }
                        replace = true;
                    }
                    var conf = MessageBox.Show(this,
                        "Copy " + src.NcaFiles.Count + " firmware .nca file(s) (" + (src.TotalBytes / 1048576.0).ToString("0.0") + " MB) to the Switch SD card?\n\n" +
                        "From:  " + picked + "\nTo:      /firmware/" + version + "/\nVia:     " + desc + "\n\n" +
                        "Every file is size-verified after copying. Nothing is installed or flashed — you install it yourself with Daybreak on the Switch.",
                        "Confirm Firmware Staging", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (conf != MessageBoxResult.Yes) { AppendLog("Stage Firmware cancelled by user."); src.Cleanup(); return; }

                    SetBusy(true, "Staging firmware " + version);
                    bool doReplace = replace;
                    Task.Factory.StartNew(() =>
                    {
                        StageResult res;
                        try { res = FirmwareStaging.Stage(target, src, version, doReplace, false); }
                        catch (Exception ex) { res = new StageResult { Message = "Staging failed: " + ex.Message }; }
                        src.Cleanup();
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            foreach (var l in res.Log) AppendLog(l);
                            SetBusy(false, null);
                            if (res.Ok)
                                MessageBox.Show(this, res.Message + "\n\n" + FirmwareStaging.DaybreakInstructions(version), "Firmware staged for Daybreak", MessageBoxButton.OK, MessageBoxImage.Information);
                            else
                                MessageBox.Show(this, res.Message, "Stage Firmware for Daybreak", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }));
                    });
                }));
            });
        }

        // Payload injection now lives in StartUnmoddedUi.cs / StartUnmoddedCore.cs ("Inject Payload" button).

        // ---------------- v1.3.6: adaptive primary CTA + Offline Push for missing Starter Essentials ----------------
        List<string> missingSwitchEssentials = null, missingSmashEssentials = null;   // null = not checked yet (v1.3.6, per page)
        List<string> missingStarterEssentials { get { return activePage == AppPage.Smash ? missingSmashEssentials : missingSwitchEssentials; } }
        // Smasher Essentials Kit: on the Smash page the essentials CTA appears only when NO core Smash essential is detected;
        // if at least one is detected the big blue button keeps its normal label and behavior.
        bool StarterMissing
        {
            get
            {
                if (activePage == AppPage.Smash) return SmasherKitActiveV169;
                return missingStarterEssentials != null && missingStarterEssentials.Count > 0;
            }
        }

        void OnPrimaryCtaClick()
        {
            if (StarterMissing || (EmulatorModeV200.On && SmasherKitActiveV169)) OpenStarter();
            else OpenPushDialog();
        }

        void OnManualPushClick()
        {
            if (StarterMissing) OpenStarter();   // Starter Essentials wizard has the USB/SD drive, Wi-Fi FTP and local PC folder targets
            else OpenBundleDialog();
        }

        void ApplyStarterCta(List<string> missing) { ApplyStarterCta(missing, activePage); }

        void ApplyStarterCta(List<string> missing, AppPage page)
        {
            if (page == AppPage.Smash) missingSmashEssentials = missing; else missingSwitchEssentials = missing;
            if (page != activePage) return;
            UpdatePushButton();
            UpdateManualPushButton();
            UpdateStarterToolbarButton();
        }

        void UpdateManualPushButton()
        {
            if (bundleBtnTop == null) return;
            if (StarterMissing)
            {
                bundleBtnTop.Content = activePage == AppPage.Smash ? "Offline Push (Smash Essentials)" : "Offline Push (Essentials)";
                bundleBtnTop.ToolTip = "Offline Push — Starter Essentials: build the " + missingStarterEssentials.Count + " missing Starter Essential(s) to a USB / SD card drive or a ready-to-copy folder on this PC:\n• " + string.Join("\n• ", missingStarterEssentials.ToArray());
            }
            else
            {
                bundleBtnTop.Content = "Offline Push";
                bundleBtnTop.ToolTip = "Offline Push: save the latest updates to a ready-to-copy SD card folder on this PC, or push them directly to a Switch SD card via USB / card reader.";
            }
        }

        void UpdateStarterToolbarButton()
        {
            if (starterEssentialsBtn == null) return;
            // Hide the secondary Starter Essentials button when the big primary button already offers it.
            starterEssentialsBtn.Visibility = StarterMissing && activePage != AppPage.Smash ? Visibility.Collapsed : Visibility.Visible;
            UpdateSmasherUtilityButtonV169();   // Smash page: always-visible "Smasher Essentials" utility button
            if (EmulatorModeV200.On) UpdateEmulatorKitButtonV200();   // v2.0.0
        }

        // ---------------- v1.2.3: Push Updates to Switch ----------------
        void UpdatePushButton()
        {
            UpdatePushInsteadButton();   // v1.4.22
            if (pushBtn == null) return;
            if (EmulatorModeV200.On) { UpdateEmulatorPushButtonV200(); return; }   // v2.0.0
            string baseLabel = activePage == AppPage.Smash ? "Push Smash Updates to Switch" : "Push Updates to Switch";
            int n = allRows.Count(r => r.StatusKind == "update" || (r.Status ?? "").StartsWith("Update available", StringComparison.OrdinalIgnoreCase));
            if (StarterMissing)
            {
                int m = missingStarterEssentials.Count;
                pushBtn.Content = (activePage == AppPage.Smash ? "Install Smash Starter Essentials (" : "Install Starter Essentials (") + m + " missing)";
                pushBtn.ToolTip = "Some Starter Essentials are missing on the connected Switch / SD card. Opens the Smart Starter Essentials wizard to install only the missing ones:\n• " + string.Join("\n• ", missingStarterEssentials.ToArray());
                UpdateSmasherEssentialsKitV169();   // Smasher Essentials Kit: relabel to "Smasher Essentials Kit" on the Smash page
                return;
            }
            pushBtn.ToolTip = "Download every row marked \"Update available\" and push it to the Switch over Wi-Fi FTP (or to a plugged-in SD card), after a confirmation and the Smash heartbeat guard.";
            pushBtn.Content = n > 0 ? baseLabel + " (" + n + ")" : baseLabel;
            UpdateSmasherEssentialsKitV169();   // Smasher Essentials Kit label wins over the legacy "(N missing)" text
        }

        void UpdatePushInsteadButton()
        {
            if (pushInsteadBtn == null) return;
            pushInsteadBtn.Visibility = StarterMissing ? Visibility.Visible : Visibility.Collapsed;
            pushInsteadBtn.Content = activePage == AppPage.Smash ? "Push Smash Updates to Switch" : "Push Updates to Switch";
            UpdateSmasherEssentialsKitV169();   // compact placement + zero-shift host on the Smash page
        }

        public Button PopularSmashButtonForTest { get { return popularSmashBtn; } }
        public Button PopularSwitchButtonForTest { get { return popularSwitchBtn; } }
        public Button PushInsteadButtonForTest { get { return pushInsteadBtn; } }
        public PopularModsDialog LastPopularDialogForTest;

        // v1.4.22: live Popular Mods browser. Install reuses the existing Install from Link pipeline (safety + conflict warnings).
        public PopularModsDialog OpenPopularMods(bool smash)
        {
            if (EmulatorModeV200.On) return OpenEmulatorBrowseV200(smash);   // v2.0.0
            var dlg = new PopularModsDialog(this, smash,
                () => smash ? smashRows.ToList() : switchRows.ToList(),
                e =>
                {
                    if (smash) OpenInstallModFromLink(e.InstallUrl);
                    else OpenInstallFromLinkSwitch(e.InstallUrl);
                },
                l => AppendLog(l), false,
                e => OpenInstallFromLinkSwitch(e.InstallUrl),   // v1.7.113 homebrew installs to switch/
                () => switchRows.ToList(),
                e => OpenInstallModFromLink(e.InstallUrl),   // v1.7.130: GameBanana rankings from any menu install as Smash mods
                () => smashRows.ToList());
            LastPopularDialogForTest = dlg;
            dlg.Show();
            return dlg;
        }

        static string CategoryOf(ComponentRow r, List<CatalogEntry> cat)
        {
            if (!string.IsNullOrEmpty(r.Category)) return r.Category;
            var e = cat.FirstOrDefault(c => ReleaseChecker.Norm(c.Name) == ReleaseChecker.Norm(r.Component ?? ""));
            if (e != null) return e.Category;
            string sec = r.Section;
            if (sec == SectionMap.Sys) return (r.UpdateType ?? "").IndexOf("Overlay", StringComparison.OrdinalIgnoreCase) >= 0 ? "Overlay" : "Sysmodule";
            if (sec == SectionMap.Hb) return "Homebrew App";
            if (sec == SectionMap.Smash) return "Smash Plugin";
            return "";
        }

        void OpenPushDialog()
        {
            if (busy) return;
            var cat = Catalog.Load();
            var updates = allRows.Where(r => r.StatusKind == "update" || (r.Status ?? "").StartsWith("Update available", StringComparison.OrdinalIgnoreCase)).ToList();
            updates = updates.Where(r => !DisabledModsV2223.SkipDisabledUpdate(r)).ToList();   // v2.2.23
            if (updates.Count == 0)
            {
                string msg = allRows.Count == 0
                    ? "No update check has been run yet.\n\nClick \"Check for Updates\" first, then Push Updates to Switch."
                    : "Everything is up to date — there are no rows marked \"Update available\".\n\nIf you want a fresh copy of everything anyway, use \"Offline Push\" to build an offline SD bundle.";
                if (EmulatorModeV200.On)   // v2.0.0
                {
                    AppendLog("Apply Updates to Emulator: nothing to apply.");
                    MessageBox.Show(this, allRows.Count == 0 ? "No update check has been run yet.\n\nClick \"Check for Updates\" first, then Apply Updates to Emulator." : "Everything in your emulator is up to date.", "Apply Updates to Emulator", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                AppendLog("Push Updates to Switch: nothing to push (" + (allRows.Count == 0 ? "no check run yet" : "no updates available") + ").");
                MessageBox.Show(this, msg, "Push Updates to Switch", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            // v1.4.8: bundle grouping — if any out-of-date mod belongs to a bundle, every installed member of that bundle is
            // updated together (the bundle archive is downloaded once), so bundled mods stay in sync.
            var chosenRows = new List<ComponentRow>(updates);
            var bundleNotes = new List<string>();
            foreach (var r in updates)
            {
                var eff = SourceLinks.ResolveRow(r);
                if (!eff.Managed || eff.Unlinked || !eff.IsBundle) continue;
                foreach (var m in SourceLinks.BundleMembersInstalled(r, allRows))
                    if (!chosenRows.Contains(m)) { chosenRows.Add(m); bundleNotes.Add(m.Component + " (bundled with " + r.Component + " in " + (eff.BundleName.Length > 0 ? eff.BundleName : eff.BundleId) + ")"); }
            }
            if (bundleNotes.Count > 0) AppendLog("Push Updates to Switch: bundle grouping added " + string.Join(", ", bundleNotes.ToArray()) + " so each bundle is updated together.");
            chosenRows = chosenRows.Where(r => !DisabledModsV2223.SkipDisabledUpdate(r)).ToList();   // v2.2.23
            var items = new List<PushItem>();
            foreach (var r in chosenRows)
            {
                var e = cat.FirstOrDefault(c => c.Name.Equals(r.Component ?? "", StringComparison.OrdinalIgnoreCase) || ReleaseChecker.Norm(c.Name) == ReleaseChecker.Norm(r.Component ?? ""));
                bool custom = (r.Component ?? "").Contains("(Custom / Local)");
                var eff = SourceLinks.ResolveRow(r);
                if (eff.Managed && !eff.Unlinked) { items.Add(SourceLinks.MakePushItem(r, cat)); continue; }
                items.Add(new PushItem
                {
                    Name = r.Component ?? "", Category = CategoryOf(r, cat), Installed = r.Installed ?? "", Latest = r.Latest ?? "",
                    Repo = !string.IsNullOrEmpty(r.Repo) ? r.Repo : ((e != null && !custom) ? e.Repo : ""), UpdateType = r.UpdateType ?? "",
                    Asset = e != null ? e.Asset : "", TargetPath = e != null ? e.TargetPath : "",
                    CatalogId = r.CatalogId ?? "", SwitchPath = r.SwitchPath ?? "",
                    BeforeSafety = SafetyClassifier.AssessRow(r)
                });
            }
            string mode = scanModeOverride;
            PushDialog dlg = null;   // v1.4.7
            dlg = new PushDialog(this, items,
                () => { var log = new List<string>(); string kind; return SwitchScanner.OpenSource(AppSettings.Load(), mode, log, out kind); },
                l => AppendLog(l),
                () => { RefreshRowsAfterPush(dlg.LastResult, items); });   // v1.4.17: update pushed rows in place (no full rescan)
            ShowModelessV1736(dlg);
        }

        // ---------------- push plugin ----------------
        // v1.2.2: builds the candidate lists for the offline SD bundle dialog from the table (no Switch access).
        void OpenBundleDialog()
        {
            var cat = Catalog.Load();
            Func<ComponentRow, BundleItem> mk = r =>
            {
                var e = cat.FirstOrDefault(c => c.Name.Equals(r.Component, StringComparison.OrdinalIgnoreCase));
                return new BundleItem { Name = r.Component, Category = (r.Category ?? "").Length > 0 ? r.Category : (e != null ? e.Category : ""), Repo = e != null ? e.Repo : "", Status = r.Status ?? "", Latest = r.Latest ?? "", Asset = e != null ? e.Asset : "", TargetPath = e != null ? e.TargetPath : "" };
            };
            var rows = allRows.Where(r => !(r.Component ?? "").Contains("(Custom / Local)")).ToList();
            var updates = rows.Where(r => (r.Status ?? "").StartsWith("Update available", StringComparison.OrdinalIgnoreCase)).Select(mk).Where(b => !FirmwareExclusionGuardV1513.IsSwitchFirmware(b)).ToList();
            var selected = grid.SelectedItems.OfType<ComponentRow>().Where(r => !(r.Component ?? "").Contains("(Custom / Local)")).Select(mk).Where(b => !FirmwareExclusionGuardV1513.IsSwitchFirmware(b)).ToList();
            List<BundleItem> everything;
            if (rows.Count > 0)
                everything = rows.Where(r => { var b = mk(r); return b.Repo.Length > 0 || r.OnSwitch == "yes"; }).Select(mk).GroupBy(b => b.Name).Select(g => g.First()).ToList();
            else
                everything = cat.Where(c => c.Enabled && c.Repo.Length > 0 && !CompanionBundling.IsCompanion(c)).Select(c => new BundleItem { Name = c.Name, Category = c.Category, Repo = c.Repo, Asset = c.Asset, TargetPath = c.TargetPath }).ToList();
            everything = everything.Where(b => !FirmwareExclusionGuardV1513.IsSwitchFirmware(b)).ToList();
            var dlg = new BundleDialog(this, updates, selected, everything);
            ShowModelessV1736(dlg);
        }

        // v1.4.17: insert or update a Switch Mods row after Install from Link without triggering a full rescan.
        public ComponentRow UpsertInstalledSwitchRowInPlace(SwitchPackageAnalysis swAnalysis, List<LinkInstallPlanItem> plan, string folderOrName, string repo, string version, string summary)
        {
            string cat = "Homebrew App";
            string swPath = "";
            string updType = "Wi-Fi Push";
            string name = !string.IsNullOrEmpty(folderOrName) ? folderOrName.Trim() : "";

            if (swAnalysis != null)
            {
                if (string.IsNullOrEmpty(name)) name = swAnalysis.SuggestedName ?? "";
                if (swAnalysis.Kind == SwitchPackageKind.Overlay)
                {
                    cat = "Overlay";
                    var ovl = plan != null ? plan.FirstOrDefault(p => (p.RemoteRel ?? "").EndsWith(".ovl", StringComparison.OrdinalIgnoreCase)) : null;
                    swPath = ovl != null ? ovl.RemoteRel : (swAnalysis.OvlFiles.Count > 0 ? "switch/.overlays/" + Path.GetFileName(swAnalysis.OvlFiles[0]) : "");
                    if (string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(swPath)) name = Path.GetFileNameWithoutExtension(swPath);
                }
                else if (swAnalysis.Kind == SwitchPackageKind.Sysmodule)
                {
                    cat = "Sysmodule";
                    updType = "Hekate Reboot";
                    if (swAnalysis.SysmoduleTitleIds != null && swAnalysis.SysmoduleTitleIds.Count > 0)
                        swPath = "atmosphere/contents/" + swAnalysis.SysmoduleTitleIds[0];
                }
                else if (swAnalysis.Kind == SwitchPackageKind.HomebrewApp)
                {
                    cat = "Homebrew App";
                    var nro = plan != null ? plan.FirstOrDefault(p => (p.RemoteRel ?? "").EndsWith(".nro", StringComparison.OrdinalIgnoreCase)) : null;
                    swPath = nro != null ? nro.RemoteRel : (!string.IsNullOrEmpty(name) ? "switch/" + name : "");
                }
                else if (swAnalysis.Kind == SwitchPackageKind.SdRootPack)
                {
                    cat = (swAnalysis.SysmoduleTitleIds != null && swAnalysis.SysmoduleTitleIds.Count > 0) ? "Sysmodule" : "Homebrew App";
                    updType = cat == "Sysmodule" ? "Hekate Reboot" : "Wi-Fi Push";
                    if (swAnalysis.SysmoduleTitleIds != null && swAnalysis.SysmoduleTitleIds.Count > 0)
                        swPath = "atmosphere/contents/" + swAnalysis.SysmoduleTitleIds[0];
                }
            }
            if (string.IsNullOrEmpty(swPath) && plan != null && plan.Count > 0)
                swPath = (plan[0].RemoteRel ?? "").Trim('/');
            if (string.IsNullOrEmpty(name))
                name = !string.IsNullOrEmpty(swPath) ? Path.GetFileNameWithoutExtension(swPath) : "Installed Switch Mod";

            var existing = switchRows.FirstOrDefault(r =>
                (!string.IsNullOrEmpty(swPath) && string.Equals((r.SwitchPath ?? "").Trim('/'), swPath.Trim('/'), StringComparison.OrdinalIgnoreCase)) ||
                string.Equals(r.Component ?? "", name, StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                existing = new ComponentRow
                {
                    Component = name,
                    Category = cat,
                    SwitchPath = swPath,
                    UpdateType = updType,
                    OnSwitch = "yes"
                };
                switchRows.Add(existing);
            }
            else
            {
                existing.Category = cat;
                if (!string.IsNullOrEmpty(swPath)) existing.SwitchPath = swPath;
                existing.UpdateType = updType;
                existing.OnSwitch = "yes";
            }

            existing.IsDisabled = false;
            existing.Repo = repo ?? "";
            existing.Installed = !string.IsNullOrEmpty(version) ? version : "Installed";
            existing.Latest = !string.IsNullOrEmpty(version) ? version : "—";
            existing.Status = !string.IsNullOrEmpty(repo) ? "Up to date" : "Installed";
            existing.StatusKind = "ok";
            existing.Compat = "Installed from link — row added in place.";
            var sa = SafetyClassifier.AssessSwitchComponent(existing.CatalogId ?? "", existing.Component ?? "", existing.Category ?? "", existing.SwitchPath ?? "");
            existing.SafetyLevel = sa.Level;
            existing.SafetyLabel = sa.Label;
            existing.SafetyReason = sa.Reason;
            existing.RaiseToggleChanged();

            if (activePage == AppPage.Switch)
            {
                if (!allRows.Contains(existing)) allRows.Add(existing);
                BuildFilterPills();
                RefreshGridView();
            }
            UpdateSummary();
            UpdatePushButton();
            UpdateOverlayBanner(switchRows.Count > 0);
            SetRowStatusMessage("Installed " + existing.Component + " — updated row in place.");
            AppendLog("Installed " + existing.Component + " on Switch Mods page (row updated in place, no full rescan).");
            return existing;
        }

        // v1.4.17: insert or update Skyline plugin row(s) in place after Install from Link or Push Local Plugin.
        public List<ComponentRow> UpsertInstalledSkylinePluginsInPlace(IEnumerable<string> nroNames, string repo, string version, GbModProfile prof = null)
        {
            var result = new List<ComponentRow>();
            var files = (nroNames ?? new string[0])
                .Where(f => !string.IsNullOrEmpty(f))
                .Select(f => Path.GetFileName(f.Replace('\\', '/')))
                .Where(f => !string.IsNullOrEmpty(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (files.Count == 0 && prof != null && !string.IsNullOrEmpty(prof.Name))
                files.Add(prof.Name + ".nro");

            string plugDir = "atmosphere/contents/" + Catalog.SmashTitleId() + "/romfs/skyline/plugins/";
            foreach (var fileName in files)
            {
                string baseName = Path.GetFileNameWithoutExtension(fileName);
                string relPath = plugDir + fileName;
                string displayName = (files.Count == 1 && prof != null && !string.IsNullOrEmpty(prof.Name)) ? prof.Name : baseName;

                var existing = smashRows.FirstOrDefault(r =>
                    string.Equals((r.SwitchPath ?? "").Trim('/'), relPath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(r.Component ?? "", displayName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(r.Component ?? "", baseName, StringComparison.OrdinalIgnoreCase));

                if (existing == null)
                {
                    existing = new ComponentRow
                    {
                        Component = displayName,
                        Category = "Smash Plugin",
                        SwitchPath = relPath,
                        UpdateType = "Wi-Fi Push",
                        OnSwitch = "yes",
                        ConflictLevel = "none",
                        ConflictLabel = "None",
                        ConflictTip = "Conflict scanning applies to ARCropolis /ultimate/mods/ mods."
                    };
                    smashRows.Add(existing);
                }
                else
                {
                    existing.Component = displayName;
                    existing.Category = "Smash Plugin";
                    existing.SwitchPath = relPath;
                    existing.OnSwitch = "yes";
                }

                existing.IsDisabled = false;
                existing.Repo = repo ?? "";
                existing.Installed = !string.IsNullOrEmpty(version) ? version : (prof != null && !string.IsNullOrEmpty(prof.Version) ? prof.Version : "Installed");
                existing.Latest = !string.IsNullOrEmpty(version) ? version : (prof != null ? prof.LatestDisplay : "—");
                existing.Status = (!string.IsNullOrEmpty(repo) || prof != null) ? "Up to date" : "Installed";
                existing.StatusKind = "ok";
                existing.Compat = "SSBU 13.0.5 (Skyline plugin — installed in place)";
                if (prof != null && !string.IsNullOrEmpty(prof.ModId))
                {
                    existing.GameBananaId = prof.ModId;
                    existing.GameBananaUrl = prof.ProfileUrl;
                }
                var sa = SafetyClassifier.AssessRow(existing);
                existing.SafetyLevel = sa.Level;
                existing.SafetyLabel = sa.Label;
                existing.SafetyReason = sa.Reason;
                existing.RaiseToggleChanged();

                if (EmulatorModeV200.On) EmulatorModeV200.Decorate(existing);   // v2.0.0
                if (activePage == AppPage.Smash && !allRows.Contains(existing)) allRows.Add(existing);
                result.Add(existing);
            }

            if (activePage == AppPage.Smash)
            {
                BuildFilterPills();
                RefreshGridView();
            }
            UpdateSummary();
            UpdatePushButton();
            if (result.Count > 0)
            {
                string names = string.Join(", ", result.Select(x => x.Component).ToArray());
                SetRowStatusMessage("Installed " + names + " — updated row in place.");
                AppendLog("Installed Skyline plugin(s) in place (" + names + ", no full rescan).");
                if (EmulatorModeV200.On) RefreshEmulatorPageAfterInstallV200();   // v2.0.0
            }
            return result;
        }

        void OpenInstallFromLinkSwitch() { OpenInstallFromLinkSwitch(null); }

        void OpenInstallFromLinkSwitch(string initialUrl)
        {
            if (EmulatorModeV200.On) { OpenInstallModFromLink(initialUrl); return; }   // v2.0.0
            if ((initialUrl ?? "").StartsWith(EmulatorModeV200.NextendoUrl, StringComparison.OrdinalIgnoreCase) || (initialUrl ?? "").StartsWith("https://git.nextendo.network/", StringComparison.OrdinalIgnoreCase)) { BrowserLinks.Open(initialUrl); return; }
            if (WriteBlockedV1435) return;   // v1.4.35: the dialog may open while a page scan is loading
            var dlg = new InstallModFromLinkDialog(this, OpenSwitchFunc(), l => AppendLog(l), true) { InitialUrl = initialUrl ?? "" };
            if (dlg.ShowDialog() != true || !dlg.InstallSucceeded) return;
            AppendLog("Installed from link on Switch Mods page: " + (dlg.SwitchInstalledSummary ?? ""));
            var installedRowV2217 = UpsertInstalledSwitchRowInPlace(
                dlg.InstalledSwitchAnalysis,
                dlg.InstalledSwitchPlan,
                !string.IsNullOrEmpty(dlg.InstalledDisplayName) ? dlg.InstalledDisplayName : dlg.InstalledFolder,
                dlg.InstalledRepo,
                dlg.InstalledVersion,
                dlg.SwitchInstalledSummary);
            SwitchInstallSourceV2217.Save(installedRowV2217, dlg.InstalledRepo, null, this, l => AppendLog(l));   // v2.2.17
        }

        void OpenInstallModFromLink() { OpenInstallModFromLink(null); }

        void OpenInstallModFromLink(string initialUrl)
        {
            if (WriteBlockedV1435) return;   // v1.4.35: the dialog may open while a page scan is loading
            var dlg = new InstallModFromLinkDialog(this, OpenSwitchFunc(), l => AppendLog(l)) { InitialUrl = initialUrl ?? "" };
            if (dlg.ShowDialog() != true || !dlg.InstallSucceeded) return;

            var prof = dlg.InstalledProfile;
            var analysis = dlg.InstalledAnalysis;
            string folder = dlg.InstalledFolder ?? "";

            if (analysis != null && analysis.IsPureSkylinePlugin)
            {
                var pluginRowsV2217 = UpsertInstalledSkylinePluginsInPlace(analysis.NroFiles, dlg.InstalledRepo, dlg.InstalledVersion, prof);
                if (EmulatorModeV200.On && pluginRowsV2217 != null)   // v2.2.17: Emulator Mode installs Switch page links through this dialog
                    foreach (var pr in pluginRowsV2217) SwitchInstallSourceV2217.Save(pr, dlg.InstalledRepo, null, this, l => AppendLog(l));
                return;
            }

            // Auto-link GameBanana mapping if installed from a GameBanana URL
            GbModMapping savedMapping = null;
            if (prof != null && !string.IsNullOrEmpty(prof.ModId) && !string.IsNullOrEmpty(folder))
            {
                try
                {
                    var map = GameBananaClient.LoadMappings();
                    savedMapping = ModLinkEngine.BuildGameBananaMapping(folder, prof, dlg.InstalledFile);
                    if (savedMapping != null)
                    {
                        if (dlg.InstalledUploadV2218 != null)
                        {
                            savedMapping.Upload = dlg.InstalledUploadV2218.Clone();
                            savedMapping.Upload.ModId = prof.ModId;
                        }
                        else UploadMatchV2218.PrepareSave(savedMapping, prof, false);
                        map[folder] = savedMapping;
                        GameBananaClient.SaveMappings(map);
                        AppendLog("Auto-linked \"" + folder + "\" to GameBanana #" + prof.ModId + " in gamebanana_mods.json.");
                    }
                }
                catch (Exception ex) { AppendLog("Could not save GameBanana link: " + ex.Message); }
            }

            // Add or update the newly installed mod row immediately on the Smash Mods page
            var existing = smashRows.FirstOrDefault(r => string.Equals(r.ModFolder ?? "", folder, StringComparison.OrdinalIgnoreCase));
            string displayName = prof != null && !string.IsNullOrEmpty(prof.Name)
                ? prof.Name
                : (analysis != null && analysis.InfoToml != null && !string.IsNullOrEmpty(analysis.InfoToml.DisplayName)
                    ? analysis.InfoToml.DisplayName : folder);
            string instVer = prof != null && !string.IsNullOrEmpty(prof.Version)
                ? prof.Version
                : (prof != null && prof.DateUpdated > 0
                    ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(prof.DateUpdated).ToString("yyyy-MM-dd")
                    : "Installed");

            if (existing == null)
            {
                existing = new ComponentRow
                {
                    Component = displayName,
                    Category = "Cosmetic Mod",   // v1.4.14: reclassified below
                    ModSubType = analysis != null ? analysis.ModTypeLabel : "Cosmetic Mod",
                    ModFolder = folder,
                    SwitchPath = "ultimate/mods/" + folder,
                    IsCosmeticMod = true,
                    OnSwitch = "Yes",
                    UpdateType = "Wi-Fi Push"
                };
                smashRows.Add(existing);
            }
            existing.Component = displayName;
            try   // v1.4.14: Cosmetic Mods / Moveset & Gameplay / Stages & Audio
            {
                string gbCat = prof != null ? (prof.Category ?? "") : "";
                if (analysis != null && !string.IsNullOrEmpty(analysis.ModRoot) && Directory.Exists(analysis.ModRoot))
                {
                    var rels = Directory.GetFiles(analysis.ModRoot, "*", SearchOption.AllDirectories).Select(f => f.Substring(analysis.ModRoot.Length).TrimStart('\\', '/')).ToList();
                    existing.Category = ArcModSections.Classify(rels, analysis.InfoToml, gbCat);
                }
                else if (analysis != null && analysis.ModType == ModContentType.MovesetGameplay) existing.Category = ArcModSections.MovesetCategory;
                else if (analysis != null && analysis.ModType == ModContentType.Stage) existing.Category = ArcModSections.StagesAudioCategory;
                else existing.Category = ArcModSections.Classify(new List<string>(), analysis != null ? analysis.InfoToml : null, gbCat);
            }
            catch { existing.Category = "Cosmetic Mod"; }
            existing.Installed = instVer;
            existing.Latest = prof != null ? prof.LatestDisplay : "n/a";
            existing.Status = prof != null ? "Up to date (GameBanana)" : "Installed (local)";
            existing.StatusKind = "ok";
            existing.OnSwitch = "Yes";
            if (prof != null && !string.IsNullOrEmpty(prof.ModId))
            {
                existing.GameBananaId = prof.ModId;
                existing.GameBananaUrl = prof.ProfileUrl;
                existing.Compat = "GameBanana #" + prof.ModId + " — " + displayName;
                existing.LatestTip = prof.ProfileUrl;
            }
            if (analysis != null && analysis.InfoToml != null)
            {
                existing.GbInfoToml = analysis.InfoToml;
                if (!string.IsNullOrEmpty(analysis.InfoToml.Authors)) existing.ModAuthors = analysis.InfoToml.Authors;
            }
            else if (prof != null && !string.IsNullOrEmpty(prof.Author))
            {
                existing.ModAuthors = prof.Author;
            }

            if (ModConflictDetector.Cache.HasData)
            {
                var updated = ModConflictDetector.ComputeCachedV2123();
                ModConflictDetector.ApplyToRows(smashRows, updated);
            }
            if (activePage == AppPage.Smash) ShowRows(smashRows);
            UpdateSummary();
            UpdatePushButton();
            ProfileSync.SyncAsync(OpenSwitchFunc(), new List<ComponentRow>(switchRows), new List<ComponentRow>(smashRows), lastFtpEndpoint);
            PublishFromMainV2121("install");   // v2.1.21
            if (prof != null && !string.IsNullOrEmpty(prof.ModId))
                ReloadLinkedGameBananaRow(existing);
        }

        void PushPlugin()
        {
            if (EmulatorModeV200.On) { InstallLocalEmulatorPluginV200(); return; }   // v2.0.0
            if (WriteBlockedV1435) return;   // v1.4.35: dialogs may open while a page scan is loading
            var dlg = new OpenFileDialog
            {
                Title = "Choose a Smash plugin (.nro) to push to the Switch",
                Filter = "Switch plugins (*.nro)|*.nro",
                InitialDirectory = Directory.Exists(@"C:\SwitchModding") ? @"C:\SwitchModding" : Program.BaseDir
            };
            if (dlg.ShowDialog(this) != true) return;
            string file = dlg.FileName;
            var fi = new FileInfo(file);

            // Dry run first: shows the plan and runs the Smash heartbeat guard without writing anything.
            RunScript("Push preview (dry run)", "-Mode PushPlugin -LocalFile \"" + file + "\" -DryRun", false, (exit, output) =>
            {
                if (exit != 0 || output.Contains("REFUSED"))
                {
                    string why = output.Contains("REFUSED")
                        ? "Smash is currently running on the Switch. Close Smash (return to the Home Menu) and try again."
                        : (output.Contains("NOT FOUND") || output.Contains("not found on port 5000")
                            ? NotConnectedMsg + "."
                            : "The dry-run preview failed (exit code " + exit + "). See the Live Log for details.");
                    AppendLog("Push not started: " + why);
                    MessageBox.Show(this, why, "Push Local Plugin", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var res = MessageBox.Show(this,
                    "Push this plugin to the Switch over Wi-Fi?\n\n" + fi.Name + "  (" + fi.Length.ToString("N0") + " bytes)\n\n" +
                    "The existing file on the Switch will be backed up to pre_update_backups first, and the upload is size-verified.\n" +
                    "Reminder: confirm firmware/game and cross-plugin ABI compatibility before pushing.",
                    "Confirm Push", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (res != MessageBoxResult.Yes) { AppendLog("Push cancelled by user."); return; }
                RunScript("Push Local Plugin", "-Mode PushPlugin -LocalFile \"" + file + "\"", false, (exit2, out2) =>
                {
                    if (exit2 == 0 && out2.Contains("Verified:"))
                    {
                        UpsertInstalledSkylinePluginsInPlace(new[] { fi.Name }, "", "");
                        MessageBox.Show(this, fi.Name + " was pushed and size-verified on the Switch.", "Push Local Plugin", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else if (out2.Contains("REFUSED"))
                        MessageBox.Show(this, "Push refused: Smash is running. Close Smash and try again.", "Push Local Plugin", MessageBoxButton.OK, MessageBoxImage.Warning);
                    else
                        MessageBox.Show(this, "Push did not complete (exit code " + exit2 + "). See the Live Log.", "Push Local Plugin", MessageBoxButton.OK, MessageBoxImage.Error);
                });
            });
        }
    }
}
