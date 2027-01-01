// v2.2.23: lean check that disabled updates stay in the disabled path, and that "Update disabled mods too" can skip them.
using System;
using System.IO;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2223
    {
        public static void Run(Action<string, bool, string> check)
        {
            string prev = UiPrefsV166.OverridePathForTest;
            string tmp = Path.Combine(Path.GetTempPath(), "sma2223_prefs_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                UiPrefsV166.OverridePathForTest = tmp;
                bool defaultsOn = DisabledModsV2223.IncludeInLinking && DisabledModsV2223.UpdateDisabledToo;

                var disabledMod = new ComponentRow { Component = "Parked Skin", IsCosmeticMod = true, IsDisabled = true, SwitchPath = "ultimate/disabled_mods/Parked Skin" };
                var disabledPlugin = new ComponentRow { Component = "Auto Character Unlock (Disabled)", Category = "Smash Plugin", IsDisabled = true, SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/temporarily disabled/WIFI-UNSAFE-libauto_unlock_chars.nro" };

                string modDest = DisabledModsV2223.UpdateDestination("ultimate/mods/Parked Skin/fighter/mario/model/body/c00/a.nutexb", disabledMod.SwitchPath);
                string plugDest = DisabledModsV2223.UpdateDestination("atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libauto_unlock_chars.nro", disabledPlugin.SwitchPath);
                bool inPlace = modDest == "ultimate/disabled_mods/Parked Skin/fighter/mario/model/body/c00/a.nutexb"
                    && plugDest == "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/temporarily disabled/WIFI-UNSAFE-libauto_unlock_chars.nro"
                    && !DisabledModsV2223.SkipDisabledUpdate(disabledMod)
                    && !DisabledModsV2223.SkipDisabledUpdate(disabledPlugin);

                DisabledModsV2223.UpdateDisabledToo = false;
                bool skipped = DisabledModsV2223.SkipDisabledUpdate(disabledMod) && DisabledModsV2223.SkipDisabledUpdate(disabledPlugin);
                bool linkingStillOn = DisabledModsV2223.IncludeInLinking;
                DisabledModsV2223.IncludeInLinking = false;
                bool independent = !DisabledModsV2223.IncludeInLinking && !DisabledModsV2223.UpdateDisabledToo;

                bool ok = defaultsOn && inPlace && skipped && linkingStillOn && independent;
                check("260. v2.2.23: disabled updates target ultimate/disabled_mods and temporarily disabled with the exact filename; Update disabled mods too off skips them; linking setting stays independent; both default ON", ok,
                    "defaults=" + defaultsOn + " mod=" + modDest + " plugin=" + plugDest + " skipped=" + skipped + " linkingStillOn=" + linkingStillOn);
            }
            catch (Exception ex) { check("260. v2.2.23: disabled update path", false, ex.ToString()); }
            finally
            {
                UiPrefsV166.OverridePathForTest = prev;
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }
}
