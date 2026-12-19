# Switch Mods Auto-Updater System-Wide Overlay (`SwitchUpdater.ovl`)

## Compatibility Verified (Dec 19, 2026)
- **Switch Firmware:** 23.6.0
- **Atmosphere:** 1.12.3 (`5a18bc2f0`), Hekate v6.5.6 / Nyx v1.9.5
- **nx-ovlloader:** `ppkantorski/nx-ovlloader` v2.0.4 (Title ID `420000000007E51A`; built on v2.0.3's HOS 23.0.0+ 6 MB overlay heap + `libnx 4.12.0-1`)
- **Ultrahand Overlay:** `ppkantorski/Ultrahand-Overlay` v2.6.5 (`ovlmenu.ovl`; v2.6.4 reduced background service handles for multi-sysmodule stability)
- **Cross-Sysmodule Check:** No Title ID conflicts with `sys-patch` (`420000000000000B`), `Horizon-OC` (`00FF0000A11CE0FF`), or `ftpsrv` (`420000000000011B`).
- **Ban-Safe:** 100% local SD card reads (`sdmc:/ultimate/autoupdater/update_status.txt` and `sdmc:/ultimate/autoupdater/smash_heartbeat.txt`) and local rendering only. Zero network calls, zero Nintendo telemetry interaction.

## Hotkey Configuration
- Configured in `sd_stage/config/ultrahand/config.ini` and `sd_stage/config/tesla/config.ini` as `key_combo=R+DUP` (**R + D-Pad Up**).
- Works on GameCube controllers (`R + D-Pad Up`), Pro Controllers, Joy-Cons, and Handheld mode.
- Pressing `R + D-Pad Up` toggles Ultrahand / `SwitchUpdater.ovl` both open and closed (no need to press B).

## Build Environment
- Toolchain: Official `devkitpro/devkita64` (`aarch64-none-elf-g++ 15.2.0`, `libnx`, `elf2nro`)
- Overlay library: `ppkantorski/libultrahand` (main branch, matching Ultrahand v2.6.5)
- Build command: `make` (outputs `SwitchUpdater.nro` and copies to `SwitchUpdater.ovl`)
