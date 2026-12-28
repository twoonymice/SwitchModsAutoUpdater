// v1.3.6: Page-scoped Smash Starter Essentials kit for the Smash Mods Auto-Updater page.
// Core Smash Essentials (pre-checked when missing; drive the adaptive CTA) + Optional Smash Add-ons (unchecked, not counted).
using System;
using System.Collections.Generic;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class SmashStarterKit
    {
        public const string SmashTitle = "01006A800016E000";
        public static string PluginDir { get { return "atmosphere/contents/" + SmashTitle + "/romfs/skyline/plugins"; } }

        public static List<StarterEssential> Definitions()
        {
            string pd = PluginDir;
            return new List<StarterEssential>
            {
                // Core Smash Essentials
                new StarterEssential { Id = "ozone", Name = "Ozone / Skyline (plugin loader)", CatalogId = "ozone", Category = "Smash Plugin", Repo = "WuBoytH/ozone", Smash = true, Core = true,
                    DetectPaths = new[] { "atmosphere/contents/" + SmashTitle + "/exefs/subsdk9" }, ManualNote = "Ozone is installed from the official WuBoytH/ozone release (ozone.zip: exefs/subsdk9 + exefs/main.npdm)." },
                new StarterEssential { Id = "arcropolis", Name = "ARCropolis", CatalogId = "arcropolis", Category = "Smash Plugin", Repo = "Raytwo/ARCropolis", Smash = true, Core = true,
                    DetectPaths = new[] { pd + "/libarcropolis.nro" } },
                new StarterEssential { Id = "nro-hook", Name = "NRO Hook", CatalogId = "nro-hook", Category = "Smash Plugin", Repo = "ultimate-research/nro-hook-plugin", Smash = true, Core = true,
                    DetectPaths = new[] { pd + "/libnro_hook.nro" } },
                new StarterEssential { Id = "param-hook", Name = "Param Hook", CatalogId = "param-hook", Category = "Smash Plugin", Repo = "ultimate-research/params-hook-plugin", Smash = true, Core = true,
                    DetectPaths = new[] { pd + "/libparam_hook.nro" } },
                new StarterEssential { Id = "smashline", Name = "Smashline", CatalogId = "smashline", Category = "Smash Plugin", Repo = "HDR-Development/smashline", Smash = true, Core = true,
                    DetectPaths = new[] { pd + "/libsmashline_plugin.nro" } },

                // Optional Smash Add-ons
                // v1.7.69: no separate Ultimate Latency entry — SSBU Online Deluxe includes the
                // latency/delay controls and its README says to remove the old latency slider mod.
                new StarterEssential { Id = "online-deluxe", Name = "SSBU Online Deluxe (Delay Mod bundle)", CatalogId = "online-deluxe", Category = "Smash Plugin", Repo = "saad-script/ssbu-online-deluxe", Smash = true, Core = false,
                    DetectPaths = new string[0], DetectPatterns = new[] { "*online_deluxe*", "*onlinedeluxe*" }, ManualNote = "SSBU Online Deluxe (Delay Mod bundle) includes the latency/delay controls — remove the old Ultimate Latency / latency slider plugin if it is still installed. Installed from the official saad-script/ssbu-online-deluxe release." },
                new StarterEssential { Id = "pia-manager", Name = "SSBU PIA Manager", CatalogId = "pia-manager", Category = "Smash Plugin", Repo = "project-ultelier/ssbu-pia-interface", Smash = true, Core = false,
                    DetectPaths = new[] { pd + "/libssbu_pia_manager.nro" } },
                new StarterEssential { Id = "imgui-smash", Name = "imgui-smash (UI library for Smash plugins)", CatalogId = "imgui-smash", Category = "Smash Plugin", Repo = "Coolsonickirby/imgui-smash", Smash = true, Core = false,
                    DetectPaths = new[] { pd + "/libimgui_smash.nro" } },
                new StarterEssential { Id = "training-modpack", Name = "Training Modpack", CatalogId = "training-modpack", Category = "Smash Plugin", Repo = "jugeeya/UltimateTrainingModpack", Smash = true, Core = false,
                    DetectPaths = new[] { pd + "/libtraining_modpack.nro" } },
                new StarterEssential { Id = "moonydetect", Name = "MoonyDetect (+ GeoIP DB)", CatalogId = "moonydetect", Category = "Smash Plugin", Repo = "twoonymice/MoonyDetect", Smash = true, Core = false,
                    DetectPaths = new string[0], DetectPatterns = new[] { "libmoonydetect*.nro", "*moony*.nro" } },
                new StarterEssential { Id = "switchupdater-hud", Name = "Switch Updater HUD", CatalogId = "switchupdater-hud", Category = "Smash Plugin", Repo = "twoonymice/SwitchUpdaterOverlay", Smash = true, Core = false,
                    DetectPaths = new[] { pd + "/libswitch_updater_hud.nro" }, Asset = "libswitch_updater_hud.nro" },
                new StarterEssential { Id = "prelude-nextendo", Name = "Prelude for Nextendo Network", CatalogId = "", Category = "Homebrew App", Repo = "", Smash = true, Core = false,
                    DetectPaths = new[] { "switch/prelude.nro", "switch/Prelude.nro", "switch/prelude/prelude.nro", "switch/Prelude-Nextendo.nro" }, PageUrlV200 = EmulatorModeV200.PreludeUrl,
                    ManualNote = "Prelude for Nextendo Network is a homebrew app (.nro) for Atmosphère that connects your Switch to Nextendo Network. Get it from the official Nextendo releases at https://nextendo.network/." },
            };
        }

        static bool WildcardMatch(string name, string pattern)
        {
            string rx = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(name, rx, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        public static List<StarterEssential> Detect(IPushTarget t)
        {
            var list = Definitions();
            List<string> pluginFiles = new List<string>();
            if (t != null)
            {
                try { pluginFiles = t.List(PluginDir).Where(f => !f.IsDir).Select(f => f.Name).ToList(); } catch { }
            }
            foreach (var e in list)
            {
                e.Installed = false; e.DetectedAt = ""; e.Version = "";
                if (t == null) continue;
                foreach (var p in e.DetectPaths ?? new string[0])
                {
                    bool exists = false;
                    try { exists = t.Exists(p); } catch { }
                    if (exists) { e.Installed = true; e.DetectedAt = p; break; }
                }
                if (!e.Installed && e.DetectPatterns != null)
                {
                    foreach (var f in pluginFiles)
                        if (e.DetectPatterns.Any(pat => WildcardMatch(f, pat))) { e.Installed = true; e.DetectedAt = PluginDir + "/" + f; break; }
                }
                // MoonyDetect counts as installed only if its bundled GeoIP DB is present too.
                if (e.Installed && e.Id == "moonydetect")
                {
                    bool geo = false; try { geo = t.Exists("ultimate/moonydetect/geoip.bin"); } catch { }
                    if (!geo) { e.Installed = false; e.DetectedAt = ""; e.Version = "GeoIP DB missing"; }
                }
            }
            return list;
        }

        // Names of missing CORE essentials (optional add-ons never count).
        public static List<string> MissingCore(IPushTarget t)
        {
            return Detect(t).Where(e => e.Core && !e.Installed).Select(e => e.Name).ToList();
        }
    }
}
