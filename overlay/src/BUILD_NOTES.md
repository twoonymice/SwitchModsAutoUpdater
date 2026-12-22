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

## v1.3.2 - D-Pad-only controls
- D-Pad Up / Down move the selection. Hold D-Pad Right ~0.6 s activates the focused action (Refresh Status / Request PC Check). Hold D-Pad Left ~0.6 s goes back / closes the overlay.
- A, B, X, Y are swallowed (`handleInput` returns true) and `tsl::overrideBackButton = true`, so B no longer goes back. `ult::useStickNavigation = false`, so the analog sticks never navigate.
- A `DpadOverlayFrame` paints a D-Pad-only footer and a live hold progress bar (text bar, percentage, seconds left, smooth filling bar) over the default B Back / A OK footer.

## v1.5.12 - Reboot to Hekate Tools
- Permanent `Reboot to Hekate Tools` item under Actions (hold D-Pad Right 0.6 s opens a D-Pad-only confirmation; hold Right again reboots, hold Left cancels).
- When the overlay detects one or more pending updates (update_status.txt items / status.json switch_updates + smash_updates), a confirmation prompt "Updates available - Reboot to Hekate Tools (USB SD Card mode)?" opens automatically. Hold D-Pad Left dismisses it, and it does not pop up again for the same detected update set.
- Payload search order: `sdmc:/bootloader/update.bin`, `sdmc:/payload.bin`, `sdmc:/atmosphere/reboot_payload.bin`. Loaded into a 0x1000-aligned, zero-padded 0x24000-byte buffer (size must be > 0x98 and <= 0x24000).
- If `sdmc:/bootloader/sys/nyx.bin` exists, the Hekate Payload Storage header is patched in memory: [0x94]=0x01, [0x95]=0x00, [0x96]=0x00, [0x97]=0x20, [0x98]=0x00 (Nyx USB Tools -> SD Card). Without nyx.bin the payload is left unpatched and boots to the Hekate menu.
- Reboot path: `svcConnectToNamedPort("bpc:ams")` (fallback `ams:bpc`), command 65001 SetRebootPayload with a HIPC map-alias buffer, then `spsmInitialize()` + `spsmShutdown(true)`. Missing payload / IPC failures show an error on the confirmation screen instead of crashing.
- 100% local SD reads, zero network calls. Reboot-to-payload is an Erista feature (Eric's V1).
