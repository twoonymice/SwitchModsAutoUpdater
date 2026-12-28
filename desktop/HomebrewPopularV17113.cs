// v1.7.113: curated Popular Homebrew catalog (standalone Homebrew button in
// the Popular Mods menu). Most Switch homebrew lives on GitHub and/or the
// Homebrew App Store (hb-appstore); entries carry both sources where known.
// Install reuses the Popular Switch Mods install-from-link pipeline, which
// places .nro apps under switch/ on the SD card.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class HomebrewPopularV17113
    {
        public static readonly string[] Modes = { "All Homebrew", "Essentials", "Tools", "Emulators", "Media", "Games & Ports" };
        public const string RoyalBlueHex = "#4169E1";

        static PopularModEntry E(int rank, string name, string cat, string repo, string desc, string target, string safety)
        {
            string page = repo.Length > 0 ? "https://github.com/" + repo : "https://www.switchbru.com/appstore/";
            return new PopularModEntry
            {
                Rank = rank, Id = repo.Length > 0 ? repo : name, Name = name, Category = cat,
                Repo = repo, Author = repo.Contains("/") ? repo.Split('/')[0] : "hb-appstore",
                Description = desc, PageUrl = page, InstallUrl = page,
                SourceLabelV17113 = repo.Length > 0 ? "GitHub · hb-appstore" : "hb-appstore",
                TargetPathV17113 = target,
                SafetyLevel = safety == "Caution" ? "caution" : "safe",
                SafetyLabel = safety,
                SafetyReason = "Curated homebrew app; installs to " + target + " on the SD card."
            };
        }

        public static List<PopularModEntry> Catalog()
        {
            var list = new List<PopularModEntry>
            {
                E(1, "Homebrew App Store", "Essentials", "fortheusers/hb-appstore", "Browse and install homebrew apps right on the Switch.", "switch/appstore.nro", "Low"),
                E(2, "DBI", "Tools", "rashevskyv/dbi", "All-in-one installer, file manager and MTP/USB tools.", "switch/DBI.nro", "Caution"),
                E(3, "JKSV", "Tools", "J-D-K/JKSV", "Save manager: back up and restore game saves.", "switch/JKSV.nro", "Low"),
                E(4, "Checkpoint", "Tools", "FlagBrew/Checkpoint", "Fast save backup/restore for games and homebrew.", "switch/Checkpoint.nro", "Low"),
                E(5, "Goldleaf", "Tools", "XorTroll/Goldleaf", "File browser, NSP installer and ticket manager.", "switch/Goldleaf.nro", "Caution"),
                E(6, "AIO Switch Updater", "Essentials", "HamletDuFromage/aio-switch-updater", "Update Atmosphere, Hekate, sigpatches and cheats from the Switch.", "switch/aio-switch-updater.nro", "Caution"),
                E(7, "Sphaira", "Essentials", "ITotalJustice/sphaira", "Modern homebrew menu with app store, FTP and MTP built in.", "switch/sphaira.nro", "Low"),
                E(8, "NX-Shell", "Tools", "joel16/NX-Shell", "File manager with image, text, audio and archive support.", "switch/NX-Shell.nro", "Low"),
                E(9, "ftpd", "Tools", "mtheall/ftpd", "FTP server for wireless SD card access.", "switch/ftpd.nro", "Low"),
                E(10, "EdiZon", "Tools", "WerWolv/EdiZon", "Save editor and cheat manager.", "switch/EdiZon.nro", "Caution"),
                E(11, "RetroArch", "Emulators", "libretro/RetroArch", "Multi-system emulator frontend with dozens of cores.", "switch/retroarch_switch.nro", "Low"),
                E(12, "melonDS", "Emulators", "Hydr8gon/melonDS", "Nintendo DS emulator.", "switch/melonDS.nro", "Low"),
                E(13, "PPSSPP", "Emulators", "hrydgard/ppsspp", "PSP emulator.", "switch/ppsspp.nro", "Low"),
                E(14, "mGBA", "Emulators", "mgba-emu/mgba", "Game Boy Advance emulator.", "switch/mgba.nro", "Low"),
                E(15, "Moonlight", "Media", "XITRIX/Moonlight-Switch", "Stream PC games to the Switch (NVIDIA GameStream/Sunshine).", "switch/Moonlight.nro", "Low"),
                E(16, "Chiaki", "Media", "thestr4ng3r/chiaki", "PlayStation Remote Play client.", "switch/chiaki.nro", "Low"),
                E(17, "NXMP", "Media", "proconsule/nxmp", "Media player for local and network video/music.", "switch/nxmp.nro", "Low"),
                E(18, "Switchfin", "Media", "dragonflylee/switchfin", "Jellyfin client for the Switch.", "switch/Switchfin.nro", "Low"),
                E(19, "pPlay", "Media", "Cpasjuste/pplay", "Video player with hardware decoding.", "switch/pplay.nro", "Low"),
                E(20, "Tinfoil", "Tools", "", "Title installer/manager (distributed via hb-appstore / tinfoil.io, not GitHub).", "switch/tinfoil.nro", "Caution"),
                E(21, "sys-clk Manager", "Tools", "retronx-team/sys-clk", "Overclock/underclock profiles per game (sysmodule + manager app).", "switch/sys-clk-manager.nro", "Caution"),
                E(22, "MissionControl", "Essentials", "ndeadly/MissionControl", "Use Bluetooth controllers from other consoles.", "switch/MissionControl.nro", "Caution"),
                E(23, "Tesla Menu", "Essentials", "WerWolv/nx-ovlloader", "Overlay loader/menu (Ultrahand/Tesla) for in-game overlays.", "switch/.overlays/ovlmenu.ovl", "Caution"),
                E(24, "NXQuake", "Games & Ports", "fgsfdsfgs/nxquake", "Quake port for Switch homebrew.", "switch/nxquake.nro", "Low"),
            };
            // Tinfoil has no GitHub repo; point install/page at its site.
            var t = list.First(e => e.Name == "Tinfoil");
            t.PageUrl = "https://tinfoil.io/"; t.InstallUrl = "https://tinfoil.io/";
            var prelude = E(25, "Prelude for Nextendo Network", "Tools", "", "Homebrew app (.nro) that connects an Atmosphère Switch to Nextendo Network for online play with modded and emulator players.", "switch/prelude.nro", "Caution");
            prelude.PageUrl = EmulatorModeV200.PreludeUrl; prelude.InstallUrl = EmulatorModeV200.PreludeUrl;
            prelude.Author = "Nextendo Network"; prelude.SourceLabelV17113 = "nextendo.network"; prelude.OpenPageOnlyV200 = true;
            prelude.SafetyReason = "Opens the official Nextendo Network releases page.";
            list.Add(prelude);
            return list;
        }

        public static PopularResult Result(string mode, string query)
        {
            var items = Catalog();
            if (!string.IsNullOrEmpty(mode) && mode != Modes[0])
                items = items.Where(e => e.Category == mode).ToList();
            if (!string.IsNullOrEmpty(query))
            {
                string q = query.Trim().ToLowerInvariant();
                items = items.Where(e => (e.Name + " " + e.Category + " " + e.Description + " " + e.Repo).ToLowerInvariant().Contains(q)).ToList();
            }
            for (int i = 0; i < items.Count; i++) items[i].Rank = i + 1;
            return new PopularResult
            {
                Items = items, Source = "curated", FetchedAt = DateTime.Now,
                Note = "curated popular homebrew from GitHub / hb-appstore · installs to switch/ on the SD card"
            };
        }
    }
}
