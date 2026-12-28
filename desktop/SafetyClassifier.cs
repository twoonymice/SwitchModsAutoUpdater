// v1.4.15: Wi-Fi Safe (Smash Mods) & Online Risk (Switch Mods) classifier + pre-update safety checks.
// Purely informative modding hygiene — inspects local/archive files, GameBanana metadata, and known plugin/component roles.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public enum SafetyUpdateDecision
    {
        InstallDisabled,
        InstallNormally,
        Cancel
    }

    public class SafetyAssessment
    {
        public string Level = "unknown";   // "safe" | "caution" | "unsafe" | "unknown"
        public string Label = "Unknown";   // Smash: Wi-Fi Safe | Caution | Wi-Fi Unsafe | Unknown; Switch: Low | Caution | High / Offline | Unknown
        public string Reason = "";
        public bool IsSmash;
        public List<string> RiskyFiles = new List<string>();

        public bool IsUnsafeOrHigh { get { return Level == "unsafe"; } }
    }

    public class SafetyWarningContext
    {
        public string ItemName = "";
        public string Category = "";
        public bool IsSmash;
        public SafetyAssessment Before;
        public SafetyAssessment Incoming;
        public string Summary = "";
        public List<string> RiskyFiles = new List<string>();
        public bool CanInstallDisabled = true;
        public string DisabledTargetHint = "";
    }

    public static class SafetyClassifier
    {
        static readonly Brush GreenBrush  = Freeze(new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)));
        static readonly Brush AmberBrush  = Freeze(new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)));
        static readonly Brush RedBrush    = Freeze(new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)));
        static readonly Brush SlateBrush  = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2)));

        static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

        public static Brush BrushForLevel(string level)
        {
            switch ((level ?? "").ToLowerInvariant())
            {
                case "safe": return GreenBrush;
                case "caution": return AmberBrush;
                case "unsafe": return RedBrush;
                default: return SlateBrush;
            }
        }

        public static int Severity(string level)
        {
            switch ((level ?? "").ToLowerInvariant())
            {
                case "safe": return 0;
                case "unknown": return 1;
                case "caution": return 2;
                case "unsafe": return 3;
                default: return 1;
            }
        }

        static readonly Regex MovesetHintRx = new Regex(
            @"(moveset|gameplay|overhaul|rebalance|balanced|hitbox|hurtbox|frames*data|param|hdr|physics)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Known Wi-Fi-safe Skyline plugins (canonical catalog IDs, lib names, or normalized names)
        static readonly string[] KnownSafePlugins = {
            "arcropolis", "libarcropolis", "skyline", "libskyline", "ozone", "libozone",
            "online-deluxe", "ssbu-online-deluxe", "libssbu_online_deluxe", "online deluxe",
            "pia-manager", "ssbu pia manager", "libssbu_pia_manager", "ssbu-pia-interface",
            "imgui-smash", "libimgui_smash",
            "moonydetect", "libmoonydetect", "moonydetect-geoip", "moonydetect geoip db",
            "switchupdater-hud", "libswitch_updater_hud", "switch mods auto-updater hud",
            "nro-hook", "libnro_hook", "nro_hook",
            "one-slot-eff", "libone_slot_eff", "one_slot_eff",
            "param-config", "libparam_config", "param_config",
            // v1.4.18: Training Modpack stays inactive during online matches and only activates in Training Mode.
            "training-modpack", "libtraining_modpack", "training modpack",
            "acmd-hook", "libacmd_hook", "acmd_hook",
            "smash-present", "libsmash_present",
            "ultimate-latency", "libultimate_latency", "ultimate latency",
            "nx-over", "libnx_over"
        };

        // Hook frameworks that are Wi-Fi safe alone, but unsafe when paired with moveset/gameplay mods
        static readonly string[] KnownCautionPlugins = {
            "smashline", "libsmashline", "param-hook", "libparam_hook", "params-hook"
        };

        // Known Wi-Fi-unsafe plugins
        static readonly string[] KnownUnsafePlugins = {
            "hdr", "libhdr", "wifi-unsafe-"
        };

        public const string TrainingModpackSafeReason = "Training Modpack — stays inactive during online matches and only activates in Training Mode";

        public static bool IsTrainingModpack(string combined)
        {
            string low = (combined ?? "").ToLowerInvariant();
            return low.Contains("training-modpack") || low.Contains("training_modpack") || low.Contains("training modpack");
        }

        // Known Low online-risk Switch components (CFW, overlays, safe utility homebrew)
        static readonly string[] KnownLowSwitch = {
            "atmosphere", "hekate", "fusee", "nx-ovlloader",
            "ultrahand", "tesla-menu", "status-monitor", "ovlsysmodules", "sys-clk-overlay", "sys-patch-overlay", "switchupdater-ovl",
            "hb-hbmenu", "hbmenu", "hb-jksv", "jksv", "hb-checkpoint", "checkpoint",
            "hb-sphaira", "sphaira", "hb-appstore", "hb-nx-shell", "nx-shell",
            "hb-haze", "haze", "hb-daybreak", "daybreak", "hb-reboot-payload", "hb-tegraexplorer",
            "hb-aio", "hb-moonlight", "hb-chiaki", "hb-ftpd", "ftpd", "hb-arcadia",
            "hb-ultrahand-reload", "hb-90dns-setter", "hb-90dns-tester", "hb-nxthemes",
            "hb-kosmos-toolbox", "hb-sysclk-manager", "hb-notification-led",
            "hb-mgba", "hb-ppsspp", "hb-scummvm", "hb-pnes", "hb-psnes", "hb-pfbneo", "hb-dvdlogo", "hb-switchfunkin"
        };

        // Known Caution Switch components (active background sysmodules, memory/cheat/MTP tools)
        static readonly string[] KnownCautionSwitch = {
            "horizon-oc", "ftpsrv", "sys-clk", "sys-patch", "ldn_mitm", "missioncontrol", "sys-con", "triplayer", "sys-botbase",
            "hb-dbi", "dbi", "hb-edizon", "edizon", "edizon-overlay", "hb-breeze", "breeze", "hb-nxdumptool", "hb-incognito"
        };

        // Known High / Offline Switch components (title/NSP installers, signature patches)
        static readonly string[] KnownHighSwitch = {
            "hb-tinfoil", "tinfoil", "sigpatches", "hb-goldleaf", "goldleaf", "hb-awoo", "awoo", "hb-gamecard-installer"
        };

        static bool MatchesAny(string hay, string[] tokens)
        {
            if (string.IsNullOrEmpty(hay)) return false;
            string low = hay.ToLowerInvariant();
            foreach (var t in tokens)
            {
                if (low == t || low.Contains(t)) return true;
            }
            return false;
        }

        // Inspect a list of relative file paths inside an ARCropolis mod folder or archive.
        // Returns all files that pose a gameplay / online desync risk.
        public static List<string> FindRiskyArcFiles(IEnumerable<string> relPaths)
        {
            var risky = new List<string>();
            if (relPaths == null) return risky;
            foreach (var raw in relPaths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string p = raw.Replace('\\', '/').Trim().TrimStart('/');
                string low = p.ToLowerInvariant();
                if (low.Length == 0) continue;

                bool isRisky = false;
                if (low.EndsWith(".nro")) isRisky = true;
                else if (low == "param" || low.StartsWith("param/") || low.Contains("/param/"))
                {
                    // ui/param/ is typically UI layout/chara_db, still can desync if gameplay param; flag param/ except pure cosmetic ui/param/database/ui_chara_db? Keep param/ flagged per spec.
                    isRisky = true;
                }
                else if (low.EndsWith("vl.prc") || low.Contains("fighter_param")) isRisky = true;
                else if (low == "motion" || low.StartsWith("motion/") || low.Contains("/motion/")) isRisky = true;
                else if (low == "script" || low.StartsWith("script/") || low.Contains("/script/")) isRisky = true;
                else if ((low.StartsWith("stage/") || low.Contains("/stage/")) && (low.EndsWith(".lvd") || low.EndsWith(".prc"))) isRisky = true;
                else if (low.EndsWith(".lvd")) isRisky = true;

                if (isRisky) risky.Add(p);
            }
            return risky.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool HasCosmeticOnlyFiles(IEnumerable<string> relPaths)
        {
            if (relPaths == null) return false;
            foreach (var raw in relPaths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string low = raw.Replace('\\', '/').Trim().TrimStart('/').ToLowerInvariant();
                if (low.StartsWith("fighter/") || low == "fighter"
                    || low.StartsWith("ui/") || low == "ui"
                    || low.StartsWith("sound/") || low == "sound"
                    || low.StartsWith("effect/") || low == "effect"
                    || low.StartsWith("stream;/") || low.StartsWith("stream/")
                    || low.EndsWith(".numdlb") || low.EndsWith(".nutexb") || low.EndsWith(".numshb") || low.EndsWith(".numatb")
                    || low.EndsWith(".bntx") || low.EndsWith(".nus3audio") || low.EndsWith(".nus3bank") || low.EndsWith(".lopus"))
                    return true;
                // Stage model/texture/visual files without .lvd/.prc
                if (low.StartsWith("stage/") && !low.EndsWith(".lvd") && !low.EndsWith(".prc"))
                    return true;
            }
            return false;
        }

        // Assess an ARCropolis mod (Cosmetic Mod, Moveset Mod, Stage / Audio Mod) from its files + optional GameBanana Wi-Fi Safe flag + metadata.
        public static SafetyAssessment AssessArcMod(IEnumerable<string> relPaths, bool? gbWifiSafe, string category, string displayName)
        {
            var files = relPaths != null ? relPaths.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() : new List<string>();
            var risky = FindRiskyArcFiles(files);
            if (risky.Count > 0)
            {
                string sample = string.Join(", ", risky.Take(4).ToArray()) + (risky.Count > 4 ? " (+" + (risky.Count - 4) + " more)" : "");
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "unsafe",
                    Label = "Wi-Fi Unsafe",
                    RiskyFiles = risky,
                    Reason = "Contains gameplay/desync-risk file(s): " + sample
                };
            }

            if (gbWifiSafe.HasValue && !gbWifiSafe.Value)
            {
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "unsafe",
                    Label = "Wi-Fi Unsafe",
                    Reason = "Flagged Wi-Fi Unsafe on GameBanana"
                };
            }

            if (string.Equals(category, ArcModSections.MovesetCategory, StringComparison.OrdinalIgnoreCase)
                || MovesetHintRx.IsMatch(displayName ?? ""))
            {
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "unsafe",
                    Label = "Wi-Fi Unsafe",
                    Reason = "Moveset / gameplay mod — can cause online desyncs"
                };
            }

            bool hasCosmetic = HasCosmeticOnlyFiles(files);
            if (gbWifiSafe.HasValue && gbWifiSafe.Value)
            {
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "safe",
                    Label = "Wi-Fi Safe",
                    Reason = hasCosmetic
                        ? "Marked Wi-Fi Safe on GameBanana; only cosmetic/UI/audio files detected"
                        : "Marked Wi-Fi Safe on GameBanana"
                };
            }

            if (hasCosmetic)
            {
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "safe",
                    Label = "Wi-Fi Safe",
                    Reason = "Pure cosmetic, UI, or audio files (client-side only)"
                };
            }

            if (files.Count > 0)
            {
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "caution",
                    Label = "Caution",
                    Reason = "Mixed or unrecognized mod files — verify Wi-Fi safety before playing online"
                };
            }

            return new SafetyAssessment
            {
                IsSmash = true,
                Level = "unknown",
                Label = "Unknown",
                Reason = "Mod file layout not yet inspected — verify Wi-Fi safety before playing online"
            };
        }

        // Assess a Smash Plugin (.nro) or Smash Data entry.
        public static SafetyAssessment AssessSmashComponent(string catalogId, string name, string category, string switchPath)
        {
            string id = (catalogId ?? "").Trim().ToLowerInvariant();
            string nm = (name ?? "").Trim().ToLowerInvariant();
            string file = Path.GetFileName((switchPath ?? "").Trim()).ToLowerInvariant();
            string combined = id + " " + nm + " " + file;

            if (string.Equals(category, "Smash Data", StringComparison.OrdinalIgnoreCase))
            {
                if (combined.Contains("arcropolis"))
                    return new SafetyAssessment { IsSmash = true, Level = "safe", Label = "Wi-Fi Safe", Reason = "ARCropolis data folder — Wi-Fi safe with cosmetic mods" };
                if (IsTrainingModpack(combined) && !combined.Contains("hdr"))
                    return new SafetyAssessment { IsSmash = true, Level = "safe", Label = "Wi-Fi Safe", Reason = TrainingModpackSafeReason };
                if (combined.Contains("hdr"))
                    return new SafetyAssessment { IsSmash = true, Level = "unsafe", Label = "Wi-Fi Unsafe", Reason = "Gameplay / training overhaul data — offline use only" };
                return new SafetyAssessment { IsSmash = true, Level = "caution", Label = "Caution", Reason = "Smash data folder — verify contents before playing online" };
            }

            // Smash Plugin (.nro)
            if (file.StartsWith("wifi-unsafe-") || nm.StartsWith("wifi-unsafe-") || MatchesAny(combined, KnownUnsafePlugins)
                || combined.Contains("cheat") || combined.Contains("unlock") || combined.Contains("hitbox"))
            {
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "unsafe",
                    Label = "Wi-Fi Unsafe",
                    Reason = "Known Wi-Fi-unsafe / gameplay-altering Skyline plugin — keep disabled online"
                };
            }

            if (MatchesAny(id, KnownCautionPlugins) || MatchesAny(file, KnownCautionPlugins) || MatchesAny(nm, KnownCautionPlugins))
            {
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "caution",
                    Label = "Caution",
                    Reason = "Hook framework plugin — Wi-Fi safe alone, unsafe if paired with moveset/gameplay mods"
                };
            }

            if (MatchesAny(id, KnownSafePlugins) || MatchesAny(file, KnownSafePlugins) || MatchesAny(nm, KnownSafePlugins))
            {
                return new SafetyAssessment
                {
                    IsSmash = true,
                    Level = "safe",
                    Label = "Wi-Fi Safe",
                    Reason = IsTrainingModpack(combined) ? TrainingModpackSafeReason : "Known Wi-Fi-safe Skyline plugin"
                };
            }

            return new SafetyAssessment
            {
                IsSmash = true,
                Level = "caution",
                Label = "Caution",
                Reason = "Unknown Skyline plugin — verify Wi-Fi safety before playing online"
            };
        }

        // Assess a Switch Mods page component (CFW, Patches, Sysmodule, Overlay, Homebrew App).
        public static SafetyAssessment AssessSwitchComponent(string catalogId, string name, string category, string switchPath)
        {
            string id = (catalogId ?? "").Trim().ToLowerInvariant();
            string nm = (name ?? "").Trim().ToLowerInvariant();
            string file = Path.GetFileName((switchPath ?? "").Trim()).ToLowerInvariant();
            string cat = (category ?? "").Trim().ToLowerInvariant();
            string combined = id + " " + nm + " " + file;

            // High / Offline first
            if (MatchesAny(id, KnownHighSwitch) || MatchesAny(nm, KnownHighSwitch) || MatchesAny(file, KnownHighSwitch)
                || combined.Contains("sigpatch") || combined.Contains("nsp installer") || combined.Contains("title installer"))
            {
                return new SafetyAssessment
                {
                    IsSmash = false,
                    Level = "unsafe",
                    Label = "High / Offline",
                    Reason = "Offline-only title installer or signature patches — keep on emuMMC / offline"
                };
            }

            // Caution (active sysmodules, cheat/memory tools, DBI)
            if (MatchesAny(id, KnownCautionSwitch) || MatchesAny(nm, KnownCautionSwitch) || MatchesAny(file, KnownCautionSwitch))
            {
                string why = cat == "sysmodule"
                    ? "Active background sysmodule — review online telemetry and stability considerations"
                    : "Power tool / memory or installer utility — use with caution around online play";
                return new SafetyAssessment
                {
                    IsSmash = false,
                    Level = "caution",
                    Label = "Caution",
                    Reason = why
                };
            }

            // Low (core CFW, safe overlays, nx-ovlloader, safe utility homebrew)
            if (MatchesAny(id, KnownLowSwitch) || MatchesAny(nm, KnownLowSwitch) || MatchesAny(file, KnownLowSwitch)
                || cat == "cfw" || cat == "overlay")
            {
                return new SafetyAssessment
                {
                    IsSmash = false,
                    Level = "safe",
                    Label = "Low",
                    Reason = cat == "cfw" ? "Core CFW / bootloader component"
                        : cat == "overlay" ? "Local UI overlay (no gameplay hooks)"
                        : "Standard utility homebrew / loader"
                };
            }

            if (cat == "sysmodule")
            {
                return new SafetyAssessment
                {
                    IsSmash = false,
                    Level = "caution",
                    Label = "Caution",
                    Reason = "Background sysmodule — verify online safety before enabling on sysNAND"
                };
            }

            return new SafetyAssessment
            {
                IsSmash = false,
                Level = "unknown",
                Label = "Unknown",
                Reason = "Unrecognized Switch component — verify online risk before use"
            };
        }

        public static bool IsSmashRow(ComponentRow r)
        {
            if (r == null) return false;
            if (r.IsCosmeticMod) return true;
            string sec = r.Section ?? "";
            return sec == SectionMap.Smash || sec == SectionMap.SmashData || sec == SectionMap.Cosmetic || sec == SectionMap.Moveset || sec == SectionMap.StagesAudio;
        }

        // Assess any ComponentRow (with optional already-scanned mod files and optional GameBanana Wi-Fi Safe flag).
        public static SafetyAssessment AssessRow(ComponentRow r, IEnumerable<string> modFiles = null, bool? gbWifiSafe = null)
        {
            if (r == null) return new SafetyAssessment();
            if (EmulatorModeV200.On) { var ea = EmulatorModeV200.Assess(r); if (ea != null) return ea; }   // v2.0.0
            if (r.IsCosmeticMod)
                return AssessArcMod(modFiles, gbWifiSafe, r.Category, r.Component);
            if (IsSmashRow(r))
                return AssessSmashComponent(r.CatalogId, r.Component, r.Category, r.SwitchPath);
            return AssessSwitchComponent(r.CatalogId, r.Component, r.Category, r.SwitchPath);
        }

        public static void ApplyToRow(ComponentRow r, IEnumerable<string> modFiles = null, bool? gbWifiSafe = null)
        {
            if (r == null) return;
            var a = AssessRow(r, modFiles, gbWifiSafe);
            r.SafetyLevel = a.Level;
            r.SafetyLabel = a.Label;
            r.SafetyReason = a.Reason;
        }

        // Assess staged incoming files for a PushItem right before writing to the Switch.
        public static SafetyAssessment AssessIncomingPush(PushItem it, IEnumerable<string> stagedRelFiles)
        {
            var files = stagedRelFiles != null ? stagedRelFiles.ToList() : new List<string>();
            string cat = it != null ? (it.Category ?? "") : "";
            string name = it != null ? (it.Name ?? "") : "";
            string swPath = it != null ? (it.SwitchPath ?? "") : "";
            string catId = it != null ? (it.CatalogId ?? "") : "";

            bool isArc = cat == ArcModSections.CosmeticCategory || cat == ArcModSections.MovesetCategory || cat == ArcModSections.StagesAudioCategory
                || files.Any(f => f.Replace('\\', '/').TrimStart('/').StartsWith("ultimate/mods/", StringComparison.OrdinalIgnoreCase));
            if (isArc)
            {
                // Strip "ultimate/mods/<mod>/" prefix when inspecting ARCropolis layout
                var inner = files.Select(f => StripArcModPrefix(f)).ToList();
                return AssessArcMod(inner, null, cat, name);
            }

            bool isSmash = string.Equals(cat, "Smash Plugin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(cat, "Smash Data", StringComparison.OrdinalIgnoreCase)
                || files.Any(f => f.Replace('\\', '/').IndexOf("/skyline/plugins/", StringComparison.OrdinalIgnoreCase) >= 0);
            if (isSmash)
            {
                var baseAss = AssessSmashComponent(catId, name, cat, swPath);
                // Also inspect incoming files for unexpected risky payloads (e.g. WIFI-UNSAFE-*.nro or param/vl.prc)
                var risky = new List<string>();
                foreach (var f in files)
                {
                    string low = f.Replace('\\', '/').ToLowerInvariant();
                    string fn = Path.GetFileName(low);
                    if (fn.StartsWith("wifi-unsafe-") || MatchesAny(fn, KnownUnsafePlugins)
                        || low.Contains("/param/") || low.EndsWith("vl.prc") || low.EndsWith(".lvd"))
                        risky.Add(f);
                }
                if (risky.Count > 0)
                {
                    baseAss.Level = "unsafe";
                    baseAss.Label = "Wi-Fi Unsafe";
                    baseAss.RiskyFiles = risky;
                    baseAss.Reason = "Incoming update contains Wi-Fi-unsafe file(s): " + string.Join(", ", risky.Take(4).ToArray());
                }
                return baseAss;
            }

            return AssessSwitchComponent(catId, name, cat, swPath);
        }

        static string StripArcModPrefix(string rel)
        {
            string p = (rel ?? "").Replace('\\', '/').TrimStart('/');
            if (p.StartsWith("ultimate/mods/", StringComparison.OrdinalIgnoreCase))
            {
                string rest = p.Substring("ultimate/mods/".Length);
                int slash = rest.IndexOf('/');
                return slash >= 0 ? rest.Substring(slash + 1) : rest;
            }
            if (p.StartsWith("ultimate/disabled_mods/", StringComparison.OrdinalIgnoreCase))
            {
                string rest = p.Substring("ultimate/disabled_mods/".Length);
                int slash = rest.IndexOf('/');
                return slash >= 0 ? rest.Substring(slash + 1) : rest;
            }
            return p;
        }

        // Determine whether to show the pre-update Wi-Fi / Online Safety Warning dialog.
        public static bool ShouldWarn(SafetyAssessment before, SafetyAssessment incoming, out string summary, out List<string> riskyFiles)
        {
            summary = "";
            riskyFiles = incoming != null && incoming.RiskyFiles != null ? new List<string>(incoming.RiskyFiles) : new List<string>();
            if (incoming == null) return false;

            int beforeSev = before != null ? Severity(before.Level) : 1;
            int incomingSev = Severity(incoming.Level);

            if (riskyFiles.Count > 0)
            {
                summary = "This update introduces Wi-Fi-unsafe or gameplay-altering files (" + riskyFiles.Count + " flagged).";
                return true;
            }
            if (before != null && incomingSev > beforeSev && incomingSev >= 2)
            {
                summary = "Safety level worsens from " + before.Label + " to " + incoming.Label + ".";
                return true;
            }
            if (incoming.Level == "unsafe" || (before != null && before.Level == "unsafe"))
            {
                summary = incoming.IsSmash
                    ? "This mod/plugin is marked Wi-Fi Unsafe and can cause online desyncs or ban risk if left enabled online."
                    : "This component is marked High / Offline risk and should only be used offline / on emuMMC.";
                return true;
            }
            return false;
        }

        // Rewrite a relative SD destination path so "Install Disabled (Offline)" puts it in the matching disabled folder.
        public static string RewriteRelForDisabled(string rel)
        {
            string p = (rel ?? "").Replace('\\', '/').TrimStart('/');
            if (p.Length == 0) return p;

            if (p.StartsWith("ultimate/mods/", StringComparison.OrdinalIgnoreCase))
                return DisableToggle.CosmeticDisabledDir + "/" + p.Substring("ultimate/mods/".Length);

            int plugIdx = p.IndexOf("/skyline/plugins/", StringComparison.OrdinalIgnoreCase);
            if (plugIdx >= 0)
            {
                string prefix = p.Substring(0, plugIdx + "/skyline/plugins/".Length);
                string rest = p.Substring(plugIdx + "/skyline/plugins/".Length);
                if (!rest.StartsWith(DisableToggle.PluginDisabledDirName + "/", StringComparison.OrdinalIgnoreCase))
                    return prefix + DisableToggle.PluginDisabledDirName + "/" + rest;
                return p;
            }

            if (p.StartsWith("switch/.overlays/", StringComparison.OrdinalIgnoreCase)
                && !p.StartsWith(DisableToggle.OverlayDisabledDir + "/", StringComparison.OrdinalIgnoreCase))
                return DisableToggle.OverlayDisabledDir + "/" + p.Substring("switch/.overlays/".Length);

            if (p.StartsWith("switch/", StringComparison.OrdinalIgnoreCase)
                && !p.StartsWith("switch/.", StringComparison.OrdinalIgnoreCase)
                && !p.StartsWith(DisableToggle.HomebrewDisabledDir + "/", StringComparison.OrdinalIgnoreCase))
                return DisableToggle.HomebrewDisabledDir + "/" + p.Substring("switch/".Length);

            if (p.EndsWith("/flags/boot2.flag", StringComparison.OrdinalIgnoreCase))
                return p + ".disabled";

            if (!p.StartsWith("disabled/", StringComparison.OrdinalIgnoreCase))
                return "disabled/" + p;
            return p;
        }

        public static string DisabledHintFor(string category, bool isArcMod)
        {
            if (isArcMod) return "ultimate/disabled_mods/<mod>/";
            string cat = (category ?? "").ToLowerInvariant();
            if (cat.Contains("smash plugin")) return "skyline/plugins/temporarily disabled/";
            if (cat.Contains("overlay")) return "switch/.overlays/disabled/";
            if (cat.Contains("homebrew")) return "switch/disabled/";
            if (cat.Contains("sysmodule")) return "boot2.flag.disabled (or disabled/)";
            return "disabled/";
        }
    }
}
