# Switch Mods Auto-Updater

Universal auto-updater for modded Nintendo Switch setups: checks your installed CFW, patches, sysmodules, overlays, homebrew apps and Super Smash Bros. Ultimate plugins against their latest GitHub releases.

It comes in two parts:

- **`SwitchModsAutoUpdater.exe`** - a Windows desktop app that scans your Switch from a **plugged-in SD card**, over **USB** (USB Bridge or MTP) or over **Wi-Fi FTP** and tells you what is up to date and what has an update.
- **`SwitchUpdater.ovl`** - an optional Home Menu overlay (Ultrahand / Tesla) that shows the latest update status right on the Switch.

Project page, releases and update manifest: <https://github.com/twoonymice/SwitchModsAutoUpdater>

## What's new in v2.2.32

- **Verify files window.** Verify files is now the last option in Utilities. It opens a window with live progress, Cancel, and a results list showing Verified, Differs from official, or Couldn't verify, with differences first. The check remains read-only and works in Emulator Mode.
- **Automatic verification notice.** Verification that runs automatically after Check for Updates shows a non-blocking notice that you can open to see the results.
- **More reliable verification.** Duplicate entries are checked once, and files linked to direct downloads or distributed in .7z and .rar archives can be verified.
- **Direct download links.** Explicit download endpoints remain supported, and a direct link that returns a web page is refused instead of being treated as an update.

- **PPSSPP .7z update checks.** The updater now reads the linked PPSSPP program directly from its official .7z archive, even when unrelated audio files in that archive cannot be extracted.

## What's new in v2.2.31

- **PPSSPP link is a downloadable archive.** The PPSSPP match now points at the official Switch standalone archive `https://www.ppsspp.org/files/Switch/Release_PPSSPP_Standalone_11.09.2024.7z`. The legacy builds page is mapped to that archive when a link is saved, and other web pages are refused instead of being saved as a direct download. The updater extracts the matching `.nro` from the `.7z`.
- **Matching member file.** When several suggestions share one source, the member file kept is the one that matches the installed row.
- **Member-file score boost.** The 88% boost applies only when exactly one suggested source matches the installed file, and not when the binary fingerprint points at a different source.

## What's new in v2.2.30

- **Known source with several member files.** When one known source lists several member filenames (for example `PPSSPP_GL.nro`, `PPSSPP_GLES2.nro` and `PPSSPP.nro`), the score now rises to 88% if any of those member files matches the installed row. 2.2.29 kept only the last listed member, so the PPSSPP multi-copy row stayed at 76% even though the official ppsspp.org legacy builds source was found.
- Includes the 2.2.29 detection changes, the weak path-only pick rule, and the manual **Link Source…** button on multi-link rows.

## What's new in v2.2.29

- **Known homebrew and bundled components.** GitHub search no longer requires graphics-backend suffixes such as `_GL` or `_GLES2`, so names like `PPSSPP_GL.nro` search for the project (`ppsspp switch`). Multi-copy rows resolve to a real file before the binary or component-database lookup. When a known source lists the installed file as a published or bundled member, that source is scored 88% instead of the generic 76% catalog suggestion. PPSSPP is suggested from the official ppsspp.org legacy builds, which publish the Switch standalone archives. Upstream `hrydgard/ppsspp` GitHub releases do not ship the Switch build. `libnx_over.nro` stays tied to official upstream `saad-script/ssbu-online-deluxe`, which bundled it through v1.4.3.
- **Weak path-only picks.** A Deep Scan pick under 60% whose files match only by path is no longer kept visible just because of a non-strong image match, unless the title or author also agrees or the image match is marked strong.
- **Manual link from the multi-link menu.** Every mod row in Link Sources, including rows with no match, has a **Link Source…** button that opens the same individual link menu as the main list (GameBanana matching for cosmetic mods, Link Source otherwise). The window opens in front of the multi-link dialog. After a manual link is saved, that row is removed from the pending list so Apply cannot overwrite it with the scanned candidate. The button is hidden in Unlink mode. Works in Emulator Mode.

## What's new in v2.2.28

- **Upload-level matching for pages with several downloads.** When a GameBanana page offers several downloads (color or variant options) and the page title names a different variant than the installed mod, Deep Scan now checks each download separately. It compares the installed folder name with the folder names inside each download, and compares the installed file list with each download's file list, including files at the archive root. If exactly one download matches by folder name and at least 80% of the installed files are in it, or exactly one download has the identical file list, that page is shown as the source (92%, or 96% when both agree) and the matching download is recorded. If several downloads or several pages match equally, nothing changes. Pages with checksum, texture, or fighter contradictions are not overridden. Example: `red (Wifi) Training mode` now matches the `v2_6_red_wifi_training_mode.7z` download on the "Dark Mode Training Mode +RGB" page at 96%.
- Works the same in Emulator Mode.

## What's new in v2.2.27

- **Balanced texture + non-texture CRC32 verification.** Skin Deep Scan now samples up to 8 files (mixing non-texture files with primary color/UI textures like `*_col.nutexb` and `chara_0_*`) and requires checked textures to pass CRC32 too. Same-author skins that share a base rig (e.g. Movie Sonic vs Movie Shadow) no longer collide on small shared rig files.
- **ModMatchDb subset & fighter guards + automatic local DB migration.** Prevents reused-base-mod subset collisions (where a small mod reuses files from a larger mod) and fighter mismatches from short-circuiting Deep Scan, falling back cleanly to normal Deep Scan instead. Automatically migrates local learned matches from `mod_match_db_local_v1.txt` to `mod_match_db_local_v2.txt`, dropping any pre-majority-CRC entries learned in 2.2.25/2.2.26.
- **Corrupt 7z cache auto-heal & wrapped-folder matching.** Rejects raw binary 7z headers mistakenly parsed as archive filenames and auto-heals existing corrupt `fileindex_v2211` cache entries. Also strips leading install-option subfolders to known Smash roots during Step 1 matching and adds version-stripped compound queries (e.g. `SmashWaveV2 ModPack` -> `SmashWave`).
- Works the same in Emulator Mode.

## What's new in v2.2.26

- **Configurable community collector endpoint.** The optional sharing endpoint is no longer hard-coded. The app reads `collector_endpoint.json` from [SwitchModsMatchDB](https://github.com/twoonymice/SwitchModsMatchDB), accepts HTTPS URLs only, and hides the sharing setting and prompt when sharing is disabled or no endpoint is configured. The endpoint can change or be turned off without a new app release.
- **One-time sharing choice.** On startup, once an endpoint is configured, the app asks once whether to share verified matches. Sharing stays off unless you choose Yes, and it can be changed later in Settings. Shared data is still only the GameBanana mod ID, upload ID, and file CRC32/sizes.
- **Embedded offline snapshot.** The exe, and therefore the share zip, includes a snapshot of the shared GameBanana and GitHub matching database, so first-launch matching works offline. The app uses whichever is newer of the embedded snapshot and the downloaded cache.
- **Deep Scan accuracy and cache-poisoning fixes.** Prevents empty file lists from being cached when GameBanana rate-limits requests and auto-heals pre-2.2.26 empty cache entries. Adds compound folder-name splitting (preserving abbreviations like TotK/BotW), stronger moveset/UI-only and GitHub false-positive guards, a majority CRC32 match requirement on archives and ModMatchDb hits to prevent vanilla-file collisions, thread-safe rescan cache bypass, and a foreground focus fix for the extra-download consent prompt.
- **Automatic Switch Updater USB Bridge tracking.** Automatically detects `Switch Updater USB Bridge` from [SwitchUpdaterOverlay](https://github.com/twoonymice/SwitchUpdaterOverlay) as a single row tracking its own `1.0.0` version instead of the overlay's version.
- **Startup Hekate RCM payload check.** Fetches the latest official Hekate release in the background on startup so both the Hekate and USB SD Tool injection options stay current, falls back to the already available payload if offline, and keeps any custom payload selection unchanged.
- Works the same in Emulator Mode.

## What's new in v2.2.25

- **Fewer false ambiguous-upload warnings.** Quick Scan, including cached Quick Scan results, shows a neutral "upload not identified yet" message until the uploads have been checked. A light, throttled background check fills in the result and pauses when GameBanana rate-limits requests.
- **Automatic selection of the only upload.** If a GameBanana page has exactly one current upload with one variant, the app selects it automatically, including when you save the link.
- **Clearer upload warnings.** The ambiguous-upload warning appears only when a completed check finds several plausible uploads or variants. If the installed files differ from the uploads, the app says so separately. Saved ambiguous links from earlier versions are rechecked once, and manual choices are kept.
- **Shared checksum-verified mod & component matching database.** Both Quick Scan and Deep Scan now check the shared [SwitchModsMatchDB](https://github.com/twoonymice/SwitchModsMatchDB) (GameBanana SSBU mods + GitHub Switch CFW/homebrew/overlay/Skyline components) first before hitting GameBanana or GitHub. Confident CRC32/SHA-256 hits resolve immediately with the specific upload attached; multi-mod ambiguities fall back safely to the normal scan. The database is cached durably for offline use (and supports build-time embedded snapshots, automatically using whichever is newer), refreshes in the background every 24 hours, and never overrides the existing catalog or firmware/ABI compatibility checks.
- **Local learning & optional anonymous sharing.** Each PC automatically remembers its own CRC32-proven Deep Scan matches locally. An opt-in Settings toggle (off by default) lets users optionally share only the GameBanana mod ID, upload ID, and file CRC32/sizes — never folder names, paths, or personal info.
- Works the same in Emulator Mode.

## What's new in v2.2.24

- **Older and archived upload CRC matching.** When a GameBanana mod's current uploads do not CRC32-match the installed files, Deep Scan also checks the page's archived uploads (`_aArchivedFiles`) within the 120-second budget and caches the file index. An exact CRC32 match scores 100% with a `matches older upload <filename>` note.
- **CSS / SSS / UI texture visual comparison.** Deep Scan now decodes up to 6 largest textures in `layout.arc` (cached in `layoutsig_v2211`) and compares non-flat textures by 64-bit dHash Hamming distance. A strong, distinctive visual match lifts confidence to 85–90% with a `textures match visually (N/M)` note and bypasses the 70% unverified CSS cap, while active visual texture mismatches on the primary background/banner texture are demoted to "No reliable match found" instead of holding a wrong pick at 70%.
- **Modpack CRC file-share scoring.** Multi-file modpacks where at least 80% of installed files CRC32-match a candidate pack archive score 90–96% with a `N/M files match pack` note (and 100% at >= 85%).
- Works the same in Emulator Mode.

## What's new in v2.2.23

- **120-second hard stop.** In-flight Deep Scan downloads and archive header reads are aborted when the per-mod 120-second budget ends, so a slow GameBanana transfer cannot carry a scan well past that ceiling.
- **Include disabled mods in linking.** On by default for new installs and for settings that never set it. Disabled Smash mods in `ultimate/disabled_mods` and disabled Skyline plugins in `skyline/plugins/temporarily disabled` can be linked, and the setting can be turned off.
- **Update disabled mods too.** On by default, independent of the linking setting. When it is on, Update All, bulk updates and single updates update linked disabled mods and plugins in place, keeping the disabled folder and the exact filename (including a `WIFI-UNSAFE-` prefix). They are never enabled, moved, or renamed into active folders. When it is off, those updates skip disabled items even if they are linked. The existing confirmation flow is unchanged, and Emulator Mode behaves the same way.
- **Auto Character Unlock source.** `WIFI-UNSAFE-libauto_unlock_chars.nro` is linked to the public source `asimon-1/auto-char-unlock` and stays in the temporarily disabled folder.
- **Verify files.** A read-only button on the Switch page compares linked homebrew, sysmodules, overlays and Skyline plugins with the official GitHub release asset for the installed version. The asset is cached, and the existing size limits and 429 backoff apply. The matching file is taken from the zip when needed, then SHA-256 and CRC32 are compared with the installed file. Each row shows **Verified**, **Differs from official**, or **Couldn't verify**. An optional setting, **Verify files after Check for Updates**, is off by default. The check never changes or pushes anything, and it uses only public release assets, never firmware, keys or game files.
- **Utilities row self-test.** The Row 1 compactness check now expands Utilities and remeasures after layout, so the first Hardware / Switch pass is not scored before that row is arranged.
- Works the same in Emulator Mode.

## What's new in v2.2.22

- **120-second Deep Scan budget.** The per-mod Deep Scan ceiling is raised from 60 seconds to 120 seconds (with the rate-limit retry wall-time cap raised proportionally from 3 minutes to 4 minutes), enforced cleanly across searches, profile lookups, archive reads, and post-passes. Speed-based download size defaults are unchanged.
- **Type, fighter and stage mismatch gate.** Deep Scan now classifies fighter mods by their actual files (skin vs animation vs param/physics vs effect vs music), ignores Kirby copy-hat-only folders when another fighter has the main body model, detects stage mismatches, and shows "No reliable match found" whenever the best unverified pick has a fighter, mod-type, stage, or zero-overlap file mismatch.
- **Smarter search normalization, fuzzy spelling and author priority.** CamelCase and digit-joined names (like `P5Stadium` and `DkBananza`) split cleanly and expand common abbreviations (`P5` → `Persona 5`, `DK` → `Donkey Kong`, `KOF` → `King of Fighters`, etc.). Edit-distance-1 fuzzy matching handles minor spelling differences (e.g. `Mementoes`/`Mementos`, `Vaporwave`/`Vaporware`). Authors from `info.toml` are searched early and preferred over wrong-author pages.
- **Version, variant and upload-filename awareness.** Parenthesized versions like `(Ver. 2)` normalize to `v2`, `(over <target>)` and series tags like `(Dragon Ball)` no longer trigger false conflicts, and GameBanana upload filenames are checked for variant/version tokens (`v2`, `final`). Unread archives on multi-upload pages no longer trigger false `files differ` penalties.
- **CSS / single-layout UI cap & early archive-root skin CRC.** Unverified CSS/SSS single-layout matches cap at 70% while CRC32-verified matches still hit 100%. Cached archive-root folder matches for fighter skins are prioritized zero-cost before broad path checks, reserving 25 seconds for CRC verification.
- **Switch version detection fixes.** Reads Atmosphère and Hekate version headers directly, falls back to overlay NACP versions, keeps Status Monitor / HUD's own version instead of an unrelated tag, and decodes Unicode characters in catalog names.
- Works the same in Emulator Mode.

## What's new in v2.2.21

- **Rate-limited Deep Scans are retried.** Each Deep Scan now records whether GameBanana rate-limited it (429, Retry-After, or 503 throttling) and how long it waited. A mod counts as affected only if it was rate-limited and its result came out weak: best pick under 85%, "No reliable match found", or the 60-second limit ran out before the checks finished. Strong results are not rescanned.
- **Deep Scan All and background passes.** At the end, affected mods are rechecked one at a time after a cooldown (GameBanana's Retry-After, otherwise about 45 seconds). Each mod gets at most 2 retry rounds, and the better of the original and retry results is kept. The progress readout shows "Rechecking N mods that were rate-limited". This also covers the background Deep Scan of quick-scan-only mods and the background refresh of saved results.
- **Single-mod Deep Scan.** If it was affected, it retries once automatically after the cooldown, with a short status note.
- **Retry time limit.** During a retry, time spent waiting on rate limits does not count against the 120-second scan limit, but a retry still stops after 4 minutes of total time.
- **Still busy.** If a mod is still affected after its retries, its result shows "GameBanana was busy — scan again later". It is not marked as a missing source.
- Works the same in Emulator Mode.

## What's new in v2.2.20

- **Plugins: source missing.** Skyline plugins linked to GameBanana now get the same **Source missing – scan again** status as Smash mods when their GameBanana page is deleted, withheld, private or trashed, or no longer has the linked file. The row shows a **Link Sources** button, and the right-click menu offers **Link Source… (source missing)**, because plugins are re-linked through Link Sources. Network errors and GameBanana rate limits never flag a plugin. A plugin's saved GameBanana link is now kept on the row after an update check.
- **Saved scan results are kept for good.** Quick Scan and Deep Scan results are now stored in their own scan_results folder next to the settings. Automatic cleanup, the cache size cap and low-disk mode never delete them, and low-disk mode no longer skips saving them. Each mod keeps its top 5 candidates. Results saved by earlier versions are moved there on the first start, and the old copies are removed.
- **When saved results are removed.** A mod's saved results are removed only when the mod is uninstalled, when its files changed and it is scanned again, or when you clear them yourself with the new **Clear saved scan results** button in Settings > Storage. That section also shows how much space the saved results use.
- Works the same in Emulator Mode.

## What's new in v2.2.19

- **Scan once.** Saved Quick Scan and Deep Scan results no longer expire after 7 days. A saved result stays until the mod's files change, the scoring changes, or its source goes missing. After a scoring change, results are still shown right away, and only results that were not confidently matched (under 85%) are refreshed once in the background. Linked mods are never rescanned automatically.
- **Source missing.** When an update check finds that a linked GameBanana page was deleted, returns 404, is withheld, private or trashed, or no longer has the linked upload, the mod shows **Source missing – scan again** in the Status column. A **Deep Scan** button appears on that row, and the right-click menu gets **Deep Scan again (source missing)**. Nothing is scanned or unlinked automatically. Network errors and GameBanana rate limits (429) never flag a mod.
- **Quick-scan-only mods.** After the Smash mods list loads, a mod that only has a saved Quick Scan result (no Deep Scan result and no link) gets one background Deep Scan. It runs at low priority, paced, within the usual 60-second limit and download limits, and any extra-check questions are asked once at the end. After that it is never scanned automatically again. Progress shows in the background progress readout.
- Works the same in Emulator Mode. Settings > Storage no longer says scan results expire after 7 days.

## What's new in v2.2.18

- **No reliable match found.** When a Deep Scan's best candidate is weak, path-only and below 60%, the mod is shown as an unlinked "No reliable match found" result with a short explanation instead of a named pick. The candidates stay viewable under Details. A further GameBanana search for BotW Zelda ("Breath of the Wild Zelda", "BotW Zelda", "UMM BotW Zelda") found "Breath Of The Wild Inspired Zelda" (#174311), but its files differ from the installed files, so it is not the source.
- **Title-matched UI mods score higher.** A UI mod whose title matches and whose layout/texture content agrees is lifted to 94% (88% without distinctive layout evidence), and a competing UI candidate without title support cannot stay above it on generic layout similarity.
- **Faster skin Deep Scans.** The 60-second ceiling now starts at the beginning of each mod's Deep Scan. Cheap checksum checks cover up to 6 plausible candidates, and once a title-matched candidate is at 92% or more after 20 seconds, later candidates only get the cheap path comparison.
- **Dynamic default file size limits.** The SD card / USB and Wi-Fi (FTP) sliders get an automatic default based on measured transfer speed, sized so a Deep Scan that needs a big read stays within the 60-second worst-case ceiling. The default is smoothed, falls back to 100 MB and 4 MB until enough speed samples exist, and never overrides a slider you moved yourself. Settings shows an "Auto (based on your speed)" toggle. Emulator Mode uses the SD card / USB slider.
- **Dynamic GameBanana download cap.** The fixed 25 MB cap for 7z / solid RAR downloads and the Step 3 and tie-break download caps now follow measured GameBanana download speed, between 10 MB and 250 MB, and fall back to 25 MB until the speed is known. Settings shows the current cap.
- **Verification ladder for big downloads.** This ladder runs only when the cheap checksum pass (header and range-read CRC32 over up to 6 candidates) could not verify any candidate, for example because the candidates are .7z or solid RAR, or the reads failed. If the cheap pass already verifies a match, no big downloads happen. Otherwise, expensive downloads (7z / solid RAR, Step 3, tie-break) go through the top 3 plausible candidates by value, one at a time, and stop at the first CRC-verified match, which becomes the answer at 100%. They are skipped when the top pick is already CRC-verified, when the candidate is not plausible, or when the download would not fit the speed-based cap or the remaining 120 seconds. A CRC mismatch demotes that candidate and the scan moves on. If none of the top 3 verifies, the best candidate by the other signals is kept with the existing caps, and a weak result shows "No reliable match found".
- **120-second scan ceiling.** The per-mod Deep Scan budget is 120 seconds (raised from 60 in 2.2.22).

- **Add-on and partial folders link to the main mod.** A folder such as "E.M.M.I. Ridley effects" is only one part of a main mod that is also installed. Deep Scan now recognizes add-on folders and links them to the main mod's GameBanana page when that page has the matching upload or subfolder, or when the installed main mod is already linked there. If the search did not return the main mod's page or a page with a matching upload, Deep Scan adds that page as a candidate and verifies it against the matching upload's file list and, when cheap to read, its CRC32 checksums. A mismatch does not promote that page. For E.M.M.I. Ridley that page is #297268 "E.M.M.I. Ridley" by LuckyJero, which has a separate upload `emmi_ridley_effects.rar` containing `E.M.M.I. Ridley Effects/effect/fighter/ridley/ef_ridley.eff`.
- **Related-part warning.** Related folders are detected by similar names, including add-on words such as effects, UI or sound. They are also detected from cached archive file lists or the skin index: one folder's files may be a subset of, or complement, uploads on another installed mod's GameBanana page, such as an effect/ folder and its main skin on #297268. This includes a main mod that is already linked. Showing this warning downloads no archive. If related folders are assigned different sources, Link Sources shows a warning with a button to link the part to the main mod's source. If they share a source, they are labeled "Parts of the same mod" instead of being treated as a duplicate-source conflict.
- **Ask before skipping a worthwhile extra download.** When a useful check would go over the 60-second budget, the download size cap, or the 120 MB RAR download cap, Deep Scan no longer skips it silently. A single-mod Deep Scan asks inline and shows the estimated download size, the estimated time at the measured speed, the temporary storage needed, and the current free space, and says the temp file is deleted right after. The choices are Allow once, Always allow up to that size (saved in ui_prefs.json), and Skip. Deep Scan All and background scans do not interrupt mid-batch: they collect these cases and ask once at the end, for example "3 mods could be checked more thoroughly", with Check now and Skip, then recheck only those mods. If allowing the download would leave less than the low-disk threshold (2 GB) free, the prompt warns and allowing is disabled. Emulator Mode behaves the same way.
- **Large RAR checksums.** A RAR of 8 MB or more is downloaded once and its headers are read locally, instead of walking hundreds of small range reads that can exceed the scan budget. A saved RAR listing that has no CRC32 values is retried instead of being reused. Dark Bowser (#436618) is CRC-verified at 100% again.
- **Same-slot match kept when checksums are unavailable.** If no candidate gets CRC32 proof, for example because a large RAR header listing does not finish within the scan budget, an image match no longer moves a candidate with fewer matching files in another slot above a title-matched candidate whose files match in the same slot. Dark Bowser stays on #436618.
- **Links remember the specific GameBanana upload.** On a page with several uploads, each installed folder is matched to one upload by comparing file lists and, when cheap, CRC32 checksums. This covers add-ons (effects, UI, sounds, voices, victory screens), color and slot variants, with/without versions, multi-character packs, and variant subfolders inside a single archive. The upload and subfolder are shown in the mod list, Link Sources, Details, Update and Install, for example **E.M.M.I. Ridley — Effects (emmi_ridley_effects.rar)**. They are saved as optional fields in gamebanana_mods.json (and supported in custom_sources.json); older saved links still load. Update and Install use that same upload and subfolder. If two uploads match equally, the page link is kept and you are asked to choose an upload. If the upload is renamed or replaced on GameBanana, it is matched again by file list or name similarity, and you are asked to choose if there is no clear replacement. This also applies in Emulator Mode.
- **GameBanana thumbnail at the top of Details.** The Details view opened from the main mod list shows the linked mod's GameBanana thumbnail above the fetched description. It loads in the background, shows a placeholder while loading, and is cached. The image is fitted without stretching and capped in height so the window stays within 1366x768. Clicking it opens the mod's GameBanana picture gallery (`_aPreviewMedia`) in the existing gallery viewer. This also applies in Emulator Mode.

- **Search by mod info and pack name.** Deep Scan also searches the mod name and author in info.ini and the name of the pack folder the mod came from.
- **Earlier checksum verification.** Deep Scan checks archive-root matches first and retries the checksums of a small matching archive before reporting no reliable match. If two equally verified skins contain the same files, the standalone page named after the installed folder is preferred.

- **Automatic storage cleanup.** A central storage janitor runs in the background at startup and after big operations (backups, installs, pushes, Deep Scans) so the app folder stays lean. Backups keep the latest 2 per mod, backups older than 30 days are removed, and all backups together are capped at about 2 GB, oldest removed first; the newest backup of each mod is always kept. `backup_before_*` folders keep the latest 2 per kind and age out after 30 days, keeping the newest of each kind. Emulator Mode `backups`, `sync_backups` and `shader_backups` under `emulator_state` follow the same latest-2 and 30-day rules. Downloaded archives are deleted after a successful install or extract, leftover temp, extract and `_staging_*` folders older than 1 day are removed, and re-usable downloads in `download_cache` are capped at about 500 MB, least recently used first. Scan and image caches are capped at about 500 MB together, least recently used first; saved scan results no longer expire by age (only the size cap trims them) and the skin index is kept. Old self-update copies (`*.exe.old`, `*.old.v*.exe`, `*_running.exe`, `*.pre-v*-running.exe`) keep only the previous version, and old `SwitchModsAutoUpdater-share-v*.zip` files older than a day are removed. Logs rotate and stay at about 10 MB. If the app drive has under 2 GB free, cleanup drops to minimum safe levels, a non-blocking warning is written to the log, and optional caching pauses. Settings > Updates & Backups > Storage shows usage per category, a **Clean up now** button, and each limit with a one-line explanation and a "?" for details. The janitor only deletes inside app-owned folders and never touches the Switch SD card, mods folders, emuMMC, `custom_sources.json`, `ui_prefs.json`, settings, `backups\uninstalled_mods`, or `_build_*` dev folders. Every deletion is logged with its path and size in `storage_janitor.log`.

## What's new in v2.2.17

- **Live time-left estimates on scan progress bars.** Scan progress bars now show a short live estimate such as "~1m 20s left", updated about once a second. Before there is enough data it says "Estimating…", and near the end it says "Almost done…". The estimate uses the current scan's speed, smoothed so it does not jump around, blended with the typical speed of earlier scans on the same connection (SD card, USB, Wi-Fi or Emulator Mode), which is saved in `ui_prefs.json`. It never goes below zero, and a Deep Scan of one mod is capped by the 55-second scan budget. For scans of several mods, the estimate combines the mods left with the average time per mod.
- **Where the estimates appear:** the progress pill for page scans / Quick Scan and the background Deep Scan; the Link Sources batch bar and status line for Quick Scan, Deep Scan (selected / all) and Full check; each mod's own Deep Scan / Full check progress bar in the Link Sources menus; the single-mod Full check; the category Link Sources progress window; and the Conflict Detector scan. Emulator Mode uses the same bars.
- **Background scans show an estimate too.** A small readout in the toolbar row, next to the background preload percentage, shows background jobs with their progress and time left, for example "Background Deep Scan: 12 of 40 mods · ~3m left". It covers the background Deep Scan, the background preload of the other page, the background conflict scan and the background refresh of saved scan results.
- **Fixed: Deep Scan false high-confidence skin matches (CRC32 verification & weak path/size caps).** Skins for the same fighter and slot replace the same file paths, and standard-resolution `.nutexb`/`.bntx` textures often share identical byte sizes across completely different mods. Previously, path-only or size-only overlap could push an unrelated skin to 98–100% and beat Quick Scan's correct name match (such as Birdo beating Black Yoshi, Santa Luigi beating buffLoogi and Sheen Estevez, The Grinch beating Deadpool, or Dr. Mario Soda Outfit Pack beating Dr. WhatsApp). Deep Scan now verifies a sample of matched skin files against ZIP, 7z and RAR header CRC32 checksums (using the 2.2.13 per-connection size limits, within a 45-second budget) and prioritizes archives whose top-level folder matches your mod folder. Verified checksum matches hit 100% (`checksums ✓`), mismatched checksums demote the candidate to 55% or lower (`checksums differ ✗`), and unverified path-only or size-only matches stay capped at 80–84% (`paths only, weak` / `paths+sizes, weak`) so they never override a strong name match. Strong multi-signal agreement (name/author + paths + slot) without checksums reaches 92–95%. Visual mismatches across a candidate's GameBanana gallery also apply a moderate penalty (`visual mismatch ✗`), and non-skin `layout.arc` matches without title support no longer outrank a competing strong title match.
- **Saved scan results from before image matching and the Deep Scan fix are refreshed quietly.** The saved-result scoring version is now 2.2.17-1, because 2.2.15 added image-matching boosts. Results saved by an earlier version are still shown right away, marked "provisional, refreshing", and rescanned in the background instead of blocking on a new scan. The skin index and file caches are still reused.
- **Switch page Install from Link saves the source.** On the Switch Mods page, **Install from Link (Recommended)…** now saves the installed component's GitHub source permanently in `custom_sources.json`, so it survives an app restart, the same way the Smash button saves its GameBanana mapping. This also applies to standalone Skyline plugin installs and in Emulator Mode. Direct download links with no repo or page stay unlinked. If you linked a different source yourself, the app asks before replacing it.
- Emulator Mode gets the same changes.

## What's new in v2.2.16

- **Fixed: small menus stretched to almost the whole screen.** Since 2.2.15 the small **Link Sources** chooser ("Which mods do you want to link?") and other windows that size themselves to their content opened nearly full screen, with **All Mods** pushed to the very bottom. The new blurred dialog background image was being measured as part of the window content, so these windows grew to the image's size (up to the screen). The background no longer affects window size. Windows now keep their designed size and position and are only shrunk or moved when they would actually extend past the taskbar area.
- **Bottom buttons are only pinned in windows that had to shrink.** The scroll wrapper and bottom button-row pinning from 2.2.14 now apply only to windows that overflow the work area, so compact choosers keep all options stacked together.
- **Centered blurred backgrounds.** The blurred background of every dialog is now centered and scaled uniformly to fill the window, cropped evenly on opposite sides.
- **Switch page button wording.** The Switch Mods page button is now **Install from Link (Recommended)…**, matching **Install Mod from Link (Recommended)…** on the Smash Mods page (Hardware Mode and Emulator Mode).
- Emulator Mode gets the same fixes.

## What's new in v2.2.15

- **Image matching for Quick Scan and Deep Scan / Link Sources.** Alongside text and file evidence, the app now fingerprints each mod's own preview image (`preview.webp` / `preview.png` / `preview.jpg`) and character/UI textures (`chara_*.bntx`, `.nutexb`, etc.) using 64-bit perceptual dHash, and compares them against every image on each candidate's GameBanana page (thumbnail plus the full media gallery). Multi-tile hashing (full image, center crop, 2x2 grid, 3x3 grid, and mirror-flipped variants) lets single portraits match inside GameBanana collages and in-game shots. Fingerprints are cached on disk per GameBanana image URL. Visual matches act strictly as a confidence boost (capped at +12, 84% max on weak title matches, 94% max overall, never decisive alone and never penalizing misses) and appear as `image match (XX%) ✓` evidence. Works across plugged-in SD cards, Emulator Mode, USB, and Wi-Fi FTP while respecting the per-connection file size limits.
- **Heavily Gaussian-blurred static backgrounds on all dialogs and menus.** Every window except the main app window now shows a static, heavily Gaussian-blurred copy of the background from the page it was opened from (Switch page or Smash page, including Emulator Mode windows), at the same opacity as your Background Artwork Opacity setting, with no animated effects and button opacity left unchanged.
- **Make room for an auto-hidden Windows taskbar.** When your Windows taskbar is set to auto-hide, maximized and tall windows now shrink above the taskbar while it is popped up and expand back automatically when it hides. Controlled by a new toggle in **Settings > Appearance & QoL**: **Make room for auto-hide taskbar when it pops up** (ON by default, saved in `ui_prefs.json`).

## What's new in v2.2.14

- **Windows stay above the taskbar.** The main window and every dialog, menu and picker (including Settings, Link Sources, Install from Link, the duplicate-source dialog, Full check prompts and Emulator Mode windows) now size and position themselves inside the live work area of the monitor they are on, which excludes the taskbar. This fixes windows whose bottom edge, including OK / Apply / Cancel buttons, was hidden behind the taskbar, for example on a 1366x768 laptop screen.
- The work area is read from Windows for the window's current monitor, so any taskbar size or position (bottom, top, left or right), DPI scaling and multiple monitors are handled. Open windows adjust right away when the taskbar is resized or moved, auto-hide is turned on or off, the display changes, or a window moves to another monitor.
- A window that is taller or wider than the work area is shrunk to fit, and its minimum size is relaxed only when needed. Dialogs whose content no longer fits become scrollable, while bottom button rows stay pinned where the layout allows it.
- **Recommended marker on the confidence threshold slider.** In **Link Sources for All Mods** and **Link Sources for Category** (Hardware Mode and Emulator Mode), the 0-100% confidence threshold slider now shows a thin vertical tick at 85% with a small **Recommended (85%)** label under it. Hovering the tick or label explains: "Below this, matches are more likely to be the wrong mod or a sibling variant."
- Maximized windows, including borderless ones, are kept inside the work area. When the taskbar is auto-hidden, maximized windows leave a 2 px gap on the taskbar edge so the taskbar can still pop up.

## What's new in v2.2.13

- **Adjustable Deep Scan file size limits.** The single 4 MB read limit for Wi-Fi and USB is replaced by two sliders in **Settings > Appearance & QoL > Deep Scan file size limits**:
  - **SD card / USB limit** (default 100 MB, range 4 MB to 512 MB, plus **No limit**). Applies to a plugged-in SD card, Emulator Mode folders, USB Bridge and USB (MTP).
  - **Wi-Fi (FTP) limit** (default 4 MB, range 1 MB to 100 MB). Applies to Wi-Fi FTP.
- Each slider shows its current value and a one-line explanation of what it limits. A **?** button next to each slider shows why the limit exists: each mod gets up to 55 seconds, large files such as a 60 MB `layout.arc` take a long time over Wi-Fi, and a higher limit can make matches more accurate but scans slower. Emulator Mode shows only the SD card / USB slider. Limits are saved in `ui_prefs.json`.
- The checksum file-count cap now applies only to Wi-Fi and grows with the Wi-Fi limit (4 files at the default 4 MB). USB connections no longer have a file-count cap.
- The Wi-Fi / USB notice and per-mod markers now show the current limit, for example **Wi-Fi limit (4 MB): 2 files (10.0 MB) checked by size only** or **USB Bridge limit (100 MB): ...**. A marker still appears only when files were actually skipped. Files allowed by a higher limit above 8 MB are checksummed in small chunks instead of being held in memory.
- Full check can read skipped files up to 128 MB, or up to the connection limit when that is higher (any size when the SD card / USB limit is No limit).

## What's new in v2.2.12

- **Wi-Fi and USB Deep Scan limit notice.** Over Wi-Fi FTP, USB Bridge and USB MTP, **Link Sources for All Mods**, **Link Sources for Category** and the single-mod **Deep Scan** dialog explain the existing limit: Deep Scan reads up to 4 MB of each mod's files, checksums up to 4 files, and compares the remaining files by size. Layout and texture inspection has a separate 4 MB limit.
- **Per-mod marker.** Each mod where files were actually skipped shows a marker such as **Wi-Fi limit: 2 files (61.6 MB) checked by size only**. The marker is hidden when other content already verified the match, and it is saved with cached scan results. Existing saved scan results remain valid; mods scanned before this version get the marker on their next Deep Scan.
- **Full check.** **Full check (size)** on a marked mod and **Full check selected** for checked marked mods show the download size before reading the skipped files. Checksums are streamed, progress appears on the mod's progress bar, and **Cancel** stops the check. Files over 128 MB are still compared by size only. Computed checksums are cached on the PC, so repeating a check does not download unchanged files again. Full check only reads from the Switch.
- **Saved scan results fix.** Deep Scan and Quick Scan results for GameBanana mods are now saved even when the mod row contains display colors, which previously could prevent those results from being written to the cache.
- A plugged-in SD card and **Emulator Mode** read local files directly and do not show these notices or buttons.

## What's new in v2.2.11

- **Deeper file-based Deep Scan matching for every mod type.** File evidence now decides matches across UI, stage, music, effect and other mods (including renamed folders and low name scores) using three escalating steps that stop as soon as the match is settled:
  1. **Sizes + CRC32 across all uploads via HTTP Range reads.** Replaces the old 150 MB full-zip download limit and 60% score gate. Deep Scan reads file lists, sizes and CRC32 checksums from `.zip`, `.7z` and `.rar` headers across every upload on a candidate page, splits archives that bundle multiple variant folders (such as Dark Transparent Menu's color variants) to pick the best subfolder, and scores relative to installed files. Top candidates are checked even below 60%, and the candidate pool widens cheaply by category and path hints when nothing settles. Clear file mismatches lower the candidate's score (e.g. a 4.3 MB `layout.arc` against a 9 KB zip). CRC32-confirmed exact matches reach 100% and outweigh name/variant conflicts. Over Wi-Fi FTP, local CRC reads are capped to 4 files / 4 MB. Archive file indexes are cached persistently in `scan_cache_v226/fileindex_v2211/` independent of scoring version.
  2. **Individual small files.** When Step 1 does not settle a match, Deep Scan pulls small entries (`info.toml`, `config.json`, `.xmsbt`, `.prc`, readme, up to 256 KB each / 1 MB per mod) directly from `.zip` uploads via HTTP Range reads (from non-solid `.rar` by range-reading and extracting just that entry, and from `.7z` or solid `.rar` by a capped download of up to 25 MB for at most 2 candidates, only when the installed mod has useful small files such as `info.toml`, `config.json` or a readme; that download is reused by Step 3) to compare author, display name, config overlap and text similarity.
  3. **Last-resort UI layout and texture inspection.** When Steps 1 and 2 still do not settle a match, Deep Scan inspects up to 3 candidates' `layout.arc` (SARC) inner file names and per-entry CRC32 hashes, `.bflyt` pane names, and `.bntx`/`.nutexb` texture names, dimensions and 8x8 perceptual dHash similarity. Single entries are fetched from `.zip` uploads via range reads where possible (up to 64 MB); full archive downloads are last-resort only (up to 3 candidates, 100 MB cap, temp files deleted). Evidence shared across the inspected candidates (identical vanilla inner entries, shared pane names, shared texture names/dimensions) is discounted, and Step 3 stays below 85% unless distinctive evidence is strong (inner CRC32 matches unique to one candidate, or uniquely strong visual similarity). It never overrides a variant conflict on weak evidence, and partial similarity is capped at 94% and never produces 100%. Candidate layout signatures are cached in `scan_cache_v226/layoutsig_v2211/`. A single shared generic file (such as a message or config file) never counts as a 100% CRC32 match.
- **Smash Mods toolbar button renamed:** `Install Mod from Link…` is now **`Install Mod from Link (Recommended)…`** (in both Hardware Mode and Emulator Mode) to highlight that it auto-links GameBanana installs. Switch Mods `Install from Link…` is unchanged.
- **Consistent `.zip` / `.7z` / `.rar` (RAR4 & RAR5) support everywhere:** audited all archive pickers, asset selectors and extractors (`Install Mod from Link`, `Switch Install from Link`, `Install from File/Folder`, drag-and-drop, `Browse Mods`, `Update Cosmetic Mod` local replacement picker, GitHub release asset auto-pick, `ArchiveMatchV226`, and all three 2.2.11 Deep Scan steps) so `.zip`, `.7z`, `.rar` and other supported formats extract through the shared zip-slip-guarded extractor (embedded SharpCompress, no 7-Zip install needed) in Hardware Mode and Emulator Mode.
- All three steps report to the per-mod Deep Scan progress bar, respect Cancel, and work in Hardware Mode, Emulator Mode and over Wi-Fi FTP. Each mod deep check has a 55 s budget that is also enforced inside downloads and header walks; `.rar`/`.7z` header walks are skipped when GameBanana file list shows no path overlap. Over Wi-Fi FTP, Step 3 local reads are capped at 4 MB. Saved scan results are rescanned once (`2.2.11-1`).

## What's new in v2.2.10

- **Faster Deep Scans again when the saved skin index came from an older version.** The shared per-fighter skin index stores GameBanana listings and file lists, not scores, but it was stamped with the scoring version. After an update that changed scoring (2.2.9 did), the saved index was thrown away and whole fighter categories were downloaded again, which made "warm" Deep Scans take minutes. The index is now reused across scoring-version changes. Saved scan *results* are still rescanned once when scoring changes, so match accuracy is unchanged.
- **Dark Transparent Menu (Omega Mode) no longer matches the Alpha Mode page.** The mod's folder is named "Dark Transparent Menu Blue Wifi Glow", which has no Omega/Alpha word. That folder name was treated as compatible with "Dark Transparent Menu (Alpha Mode)" and cancelled the Omega vs Alpha conflict found on the display name. A name of the mod that conflicts with a candidate now wins unless one of the mod's names is exactly the candidate title. This applies to sibling variants in general. The installed files were checked: all four have the same SHA-256 as the Omega Mode upload (Blue Wifi Glow), so they match it byte for byte, and info.toml, preview.webp and layout.arc differ from the Alpha Mode upload (only msg_menu.xmsbt is identical in both). Saved scan results are rescanned once.
- **Deep Scan status on each mod panel** in "Link Sources for All Mods" and the per-category Link Sources menu: **Deep Scan queued** (waiting in Deep Scan Selected / Deep Scan All), **Deep Scan in progress…**, a persistent **✔ Deep Scan done** badge (also for Deep Scan results loaded from the cache), **Deep Scan cancelled** and **Deep Scan failed**.
- **A progress bar on each mod panel during its Deep Scan**, driven by the scan stages: searching, comparing candidates N of M, checking candidate pages, checking sizes, and tie-break downloads. It is indeterminate only while the total is not known yet.
- **List order numbers.** Each listed mod shows "#12 of 48" at the top left. The numbers follow the current view after filtering, searching, sorting or removing mods.
- **Confidence slider from 0% to 100%** in 1% steps (it used to stop at 50%). The default stays 85%. Saved values below 50% are kept.
- **Duplicate-source warnings.** When two or more listed mods point at the same GameBanana page or the same repository, each of those panels shows "⚠ Same source as: …" naming the other mods, and the footer shows the number of duplicate-source conflicts. When you press Apply and selected mods share a source, a dialog asks for each conflict group: link only one of the mods (the highest confidence is preselected), skip the group, or keep all (for one page that bundles several variants). Cancel goes back without changing anything. If the chosen source is already linked to another installed mod outside the selection, the dialog warns you and names that mod; that link is not removed. There is no dialog when there are no conflicts.
- **Search bar** in the Link Sources menus. It filters live by installed mod name, folder name, matched source title and author.
- **Scan-type filter:** All, Show only Deep Scanned, Show only Quick Scanned. It combines with search and with the Show filter. The list numbers and totals follow the filtered view. These filters only change what is shown; they never change which mods are checked, and the footer says how many checked mods are hidden by the filter (they stay selected).
- All of the above also applies in Emulator Mode and over Wi-Fi FTP, where the same Link Sources menus are used.

## What's new in v2.2.9

- **Deep Scan breaks ties between path-only skin matches.** Some uploads, mostly .rar files, only have GameBanana's file list of names, without sizes, so several candidates could tie at 99%. When the top of a skin Deep Scan is such a tie, three methods are tried in order, and the next one runs only while the tie remains:
  1. **Exact path-set match.** A candidate whose archive has exactly the installed files (none missing, no extra files) on the same slot folder (for example c07) is ranked first. If no candidate is an exact match, the ratio of installed files to archive files and the slot match decide. The other tied candidates drop to 98%, and the hint says "exact file set: same files, no extras, same slot". `desktop.ini` and `thumbs.db` are no longer counted as mod files.
  2. **RAR header reads.** For .rar uploads (RAR4 and RAR5), Deep Scan jumps from header to header with small HTTP Range requests and reads each file's name and unpacked size, without downloading the packed data. It gives up on encrypted headers or after 200 requests per archive. The sizes are saved in the shared per-fighter index, like zip and 7z sizes. With sizes confirmed, a RAR match can reach 100%, and a candidate whose sizes differ is lowered.
  3. **Last resort: download only while a tie remains at the top.** At most 3 tied candidates are downloaded, each up to 100 MB, to temporary files. Their file sizes are read and the temporary files are deleted. The progress text shows which candidate is being downloaded, and Cancel stops it.
- The same tie-breaking is used in Emulator Mode and over Wi-Fi FTP.
- Saved scan results from 2.2.8 are rescanned once, because the scoring version changed.

## What's new in v2.2.8

- **Faster skin Deep Scan.** Deep Scan for fighter skins keeps a shared index in the app folder (`scan_cache_v226/skinindex_v228`): the candidate list of each fighter's Skins category on GameBanana, plus each candidate's uploads and GameBanana file lists (RawFileList), and file sizes once they have been read. Mods of the same fighter, and later sessions, reuse it, so a warm scan does not ask GameBanana for those lists again. The index is kept for 7 days. After that, the category is refreshed newest-first and the refresh stops at the first page with no new or updated mods; updated mods are fetched again. A damaged index file is ignored and rebuilt. Saved scan results from 2.2.7 are rescanned once, because the scoring version changed.
- **Cheap checks first.** Every candidate in the fighter's Skins category is first compared by file paths from the cached file lists (up to 5 requests at a time, with backoff when GameBanana answers 429 or a server error). Only the best 8 candidates get the slower size check (zip central directory or 7z header through small HTTP Range requests). The size checks stop as soon as one candidate is a size-confirmed 100% match; the rest are compared by paths only. Skin Deep Scan no longer downloads whole archives to compare files.
- **.7z sizes for tie-breaking.** For .7z uploads, Deep Scan reads the 7z start header and the header at the end of the archive with HTTP Range requests (including the usual compressed headers) and lists file names and sizes without downloading the archive. This can separate candidates that tied on paths alone. .rar uploads stay path-only, because RAR headers are spread through the archive, so their matches still top out at 99%.
- **Link Sources dialogs start with Quick Scan only (Normal and Emulator Mode).** When the per-category Link Sources dialog or **Link Sources for All Mods** opens, it runs only Quick Scan. Deep Scan runs only when you ask: the per-mod Deep Scan button, the new **Deep Scan Selected (N)** button (Deep Scan of the checked mods only; mods without a match can now be checked too), or **Deep Scan All**. Results already saved in the scan cache, including earlier Deep Scan results, still show right away. The progress text shows how many mods are done out of the total (N / M), and **Cancel** stops a Deep Scan run. The separate background Deep Scan prompt is unchanged.
- The same changes apply in Emulator Mode.

## What's new in v2.2.7

- **Deep Scan matches fighter skins by file contents.** Skins are often installed in renamed folders (for example `galactaknightc06` or `DarkMetaKnight(c01)`), so searching GameBanana by the folder name did not return the real source, and Deep Scan only compared files for the few candidates that ranked highest by name. Deep Scan for a skin now also searches inside the detected fighter's Skins category on GameBanana, adds search words split out of glued folder names (`galactaknightc06` becomes `galacta knight`), and compares the installed files with each candidate's archive file list.
- **Path normalization and slots.** Archive paths are compared from the `fighter/`, `ui/`, `sound/`, `effect/`, `camera/` or `stage/` folder, so wrapper folders do not matter. Slot folders (`c06`) and portrait suffixes (`_06.bntx`) are ignored for a slot-agnostic match, and a match that only works on a different slot is scored 97% instead of 100%.
- **Scores.** The share of installed files found in the candidate decides the score: 90% or more of the files gives 100% when file sizes are confirmed, 60% to 90% scales from 90% to 99%. Names alone still never go above 90%, and a GameBanana ID inside the mod still gives up to 99%. The match hints show the evidence, for example "43/43 files match archive (path + size)".
- **No full archive downloads by default.** Deep Scan reads GameBanana's file list for each upload (RawFileList, the same "File contents" data the site shows). For .zip uploads it reads only the zip's central directory with small HTTP Range requests, which gives file sizes without downloading the archive. When only paths are known (.7z and .rar uploads), the match is path-only and tops out at 99% (98% for partial matches), and the hint says "path only, sizes not confirmed". A full download is only a fallback when GameBanana has no file list for an upload, and only for uploads up to 25 MB, at most 3 per mod scan; the temporary file is deleted right after it is listed. File lists are cached in the app folder for 7 days.
- **Saved scan results** from 2.2.6 are rescanned once, because the scoring version changed.
- The same skin matching is used in Emulator Mode and over Wi-Fi FTP, which read the mod's file list the same way.

## What's new in v2.2.6

- **Homebrew categories only on the Homebrew page in Browse Mods.** The homebrew category buttons (All Homebrew, Essentials, Tools, Emulators, Media, Games & Ports) no longer appear on the Switch and Smash pages. The Switch page shows only the GitHub Switch rankings, the Smash page shows only the GameBanana Smash rankings, and the Homebrew page shows only the homebrew categories.
- **Switching pages resets the category.** Moving between the Switch, Smash and Homebrew pages rebuilds the category row for that page and selects that page's default category, so a homebrew category can no longer stay selected on the Switch or Smash pages.
- **Search stays on the current page.** Search follows the page you are on: Smash on the Smash page, Switch on the Switch page, and the curated homebrew catalog on the Homebrew page.
- The same Browse Mods window is used from the Switch page, the Smash page and Emulator Mode. Emulator Mode keeps its existing behavior: it has no Homebrew button and shows Emulator Favorites plus the Smash rankings.

- **Quick Scan and Deep Scan scoring tells mod versions apart.** Parentheses and brackets used to be removed before titles were compared, so "Dark Transparent Menu (Omega Mode)" looked identical to "Dark Transparent Menu (Alpha Mode)" and scored 100%. Variant and edition words are now compared: words in parentheses or brackets, Greek letters such as Alpha and Omega, version numbers, Final, Lite, HD, Remastered, Dark and Light, and slot tags such as c05. When both names have variants that conflict, the score is capped at 45%. When the candidate lacks a variant the mod names, it is capped at 84%. Slot tags only count against a candidate that names a different slot.
- **Names alone never give 100%.** Folder names can be renamed, so name evidence (title, folder, keywords) is capped at 90%. A good name match still passes the 85% default threshold.
- **Content evidence.** A GameBanana ID found in info.toml or a readme is content, not a name. In Quick Scan it can raise the matching candidate to 99%. Only Deep Scan can reach 100%, and only when at least 90% of the candidate archive's files match the mod's files by relative path and size. A partial match (half or more of the files) scores between 90% and 99%. The evidence is shown in the match hints, for example "GameBanana ID in info.toml" or "48/50 files match archive". Deep Scan downloads the candidate's .zip from GameBanana to read its file list, only for candidates that already score at least 60%, and skips archives over 150 MB. The same scoring is used in Emulator Mode.

- **Review in Link Sources…** The background Deep Scan results window has a **Review in Link Sources…** button. It opens the Link Sources dialog with that scan's candidates already loaded, without scanning again, so you can use the confidence slider, the review list, per-mod details and Undo to choose what to link. Linking a result directly from the Deep Scan window still works.
- **Saved scan results.** Quick Scan and Deep Scan results in Link Sources are saved in the app folder for each mod. A saved result is reused only for the same device (SD card or USB drive by volume serial and label, the Switch's Wi-Fi FTP address, or the emulator folder), the same mod files (file list with sizes plus info.toml) and the same scoring version. On reconnect, saved results show immediately and only changed or new mods are scanned again. Saved results no longer expire after 7 days. After a scoring change, saved results are still shown, and only results that were not confidently matched (under 85%) are refreshed once in the background. Candidate lines say "cached" or "fresh". **Rescan all (ignore cache)** scans everything again. A damaged cache file is ignored and rebuilt.

- **Source Candidates tab in Details.** When Details is opened from the Link Sources menus, or from the main mod list for a mod that has candidates, the Details window gets a **Source Candidates (N)** tab. The left side shows the installed mod: folder name, info.toml name, author and version, and file count and size. The right side lists each candidate with its name, author, confidence, match evidence, Quick or Deep source, and whether it is cached or fresh. Each candidate has **Select / Link**, which selects it in the Link Sources row, and **Open on GameBanana**, plus **Load more candidates**. The tab is hidden when the mod has no candidates. Switch Details has no tab strip, so there the same button appears above the content.

## What's new in v2.2.5

- **Thumbnails in Sounds Manager over Wi-Fi FTP.** After the listing-only pass, the app downloads only the one image each mod's thumbnail would use, picked from the listing with the same priority as on the SD card: a mod with a Link Source whose picture is already cached from the web needs no download; otherwise the mod's own preview picture, then its best in-mod picture or portrait; modpacks use their title-screen picture. Sound files are never downloaded at this stage.
- **Background loading.** Thumbnails download in the background over up to 3 connections, and the list can be used right away. The page-loading bar shows progress as "N of M thumbnails", and thumbnails fill in as they arrive.
- **Cache.** Thumbnails use the same size and modified-time cache as 2.2.4, so reopening Sounds Manager downloads no thumbnails again while nothing changed on the Switch.
- **Large images.** An image over 2 MB is skipped and the mod keeps its placeholder.
- This does not apply to Emulator Mode, which reads the emulator folders directly.

## What's new in v2.2.4

- **Sounds Manager over Wi-Fi FTP no longer copies every mod when it opens.** Opening Sounds Mod Manager now reads only the folder listing of ultimate/mods and ultimate/disabled_mods. The mod list, categories and sound counts by file name are built from that listing, and no files are downloaded.
- **One mod at a time.** When you open a mod's sound list, the app downloads only that mod's sound files, its info.toml and its preview image into a local cache for that mod. The page-loading progress bar is shown while this happens. Entry counts inside nus3audio files and silent-sound detection are read once those files are there.
- **Cache reuse.** A cached file is used again when its size and modified time on the Switch have not changed. After the app uploads a change, the cache is updated so the next open does not use an old copy.
- **Single track playback.** Playing one track from the list downloads only that file (and its mod's info.toml).
- Editing, the "Upload changed file to Switch?" confirmation, backups, Restore original sounds and the change manifest work as in 2.2.3, limited to the mod you opened.
- This does not apply to Emulator Mode, which reads the emulator folders directly.

## What's new in v2.2.3

- **Sound editing over Wi-Fi FTP.** When the Switch is connected over Wi-Fi FTP, Sounds Mod Manager can be opened and used. The mods are copied into a local folder in the app folder, and Replace..., Add sound..., Restore original sounds, Disable File and Delete File edit that copy. Before anything is sent, the app asks "Upload changed file to Switch?". If you decline, nothing on the Switch changes. The original file is backed up first in the app folder and as a .bak under ultimate/autoupdater/sound_backups/, outside the mods folder. Restore original sounds uploads the backed-up original. Changes are recorded so the review before a mod update also covers FTP mods. FTP errors and timeouts are shown without any login details. This does not apply to Emulator Mode, which edits the emulator folders directly.
- **OGG files without a Windows codec.** OGG Vorbis files are decoded inside the app with NVorbis, so no codec install is needed. A real OGG decode test runs in CI.
- **OPUS/lopus replacement.** Replacing a sound stored as OPUS (lopus) inside nus3audio now works. The new audio is encoded to Opus with Concentus and written in the same Bandai Namco OPUS layout, keeping the original channel count, sample rate and loop points. Entries the app cannot match, such as multistream or fixed-frame-size entries it cannot reproduce, or a looping sound replaced by shorter audio, are refused with a clear message and left unchanged.
- OGG decoding and OPUS replacement use the same shared code in Emulator Mode.
- **Credits.** NVorbis (MIT, Andrew Ward) and Concentus (BSD-3-Clause, Logan Stromberg and the Opus authors) are listed in Credits. Their support assemblies System.Memory, System.Buffers, System.Runtime.CompilerServices.Unsafe and System.Numerics.Vectors (MIT, .NET Foundation) are included too.

## What's new in v2.2.2

- **Includes the 2.2.1 follow-up changes.** The page-loading progress bar, Sounds Manager editing (Replace..., Add sound..., Restore original sounds, Show mods without sounds), protecting your changes when mods update, and the unlinked-mods notice in Push Updates were finished after 2.2.1 was published. They ship here.
- **MP3, OGG and FLAC input.** Replace... and Add sound... accept MP3, OGG and FLAC as well as WAV. The files are decoded with the built-in Windows Media Foundation, so no extra tools are installed. If Windows cannot decode one format (for example OGG without an OGG codec), the message names only that format.
- **Slot conflict check before keeping slot changes.** When keeping your slot changes would move a mod into a slot that clashes with another enabled mod, **Keep my slot changes** is greyed out and names the clashing mod.
- **Emulator Mode coverage audit.** Every change from 2.0.0, when Emulator Mode was introduced, through 2.2.1 was checked for Emulator Mode. The features use shared code, and the items that do not apply are Switch hardware, USB, FTP, SD card and overlay features.
- **Known limit.** Sounds stored as OPUS/lopus inside nus3audio cannot be replaced yet. The app says so and changes nothing.

## What's new in v2.2.1

- **Quick Scan and Deep Scan over Wi-Fi FTP.** When the Switch is connected over Wi-Fi FTP, Quick Scan and Deep Scan (for one mod and for all mods in Link Sources) now read the mod the same way they do over SD card or USB: the mod's file and folder names, fighters, slots, stage and music IDs, info.toml and readme text. Only the folder listing and small text files (up to 64 KB each) are downloaded, and each mod's listing and text are kept for the session so scanning all mods does not download them again. Nothing is written, renamed or deleted on the Switch. If the FTP connection fails or times out, the scan says so and uses the mod name only.
- **Modpack thumbnails.** A modpack such as **SmashWaveV2 ModPack** no longer shows one fighter's character render (for example Bayonetta). A modpack is detected from its name or info.toml (pack, modpack, overhaul and similar) or from spanning several fighters or categories. It shows a title-screen, logo, cover or banner picture from the pack itself, like a title-screen mod, or a Smash Ball placeholder labeled **Modpack** when the pack has none. A Link Source you chose still wins. Single-fighter skins are unchanged. This applies to the main list, Gallery, the mod menu and Sounds Mod Manager, for local and Wi-Fi FTP sources, in Hardware Mode and Emulator Mode.
- **Emulator Mode coverage check.** Features added since Emulator Mode arrived in 2.0.0 were reviewed for Emulator Mode. They use the same shared code as Hardware Mode, so no missing feature needed porting. The Wi-Fi FTP scan change does not apply to Emulator Mode, which reads the emulator's folders directly.
- **Page-loading progress bar.** Moving between pages and views (main list, gallery, Album, Sounds Manager tabs, Link Sources dialogs, Load more, Emulator Mode) shows a thin Details-blue bar at the top of the window. It is determinate when the number of steps is known, appears only if loading takes longer than 150 ms, and hides when the content is ready.
- **Sounds Manager editing.** Each mod's sound view has **Replace...** (replace the selected sound with your own WAV file), **Add sound...** (add a WAV as a new sound at a suggested ARCropolis path, such as a fighter voice or sound-effect file for the mod's slot, or stage music) and **Restore original sounds**. WAV files are converted in the app to the entry's format (IDSP or WAV inside nus3audio, or a loose WAV). mp3, ogg and flac are not converted yet; convert them to WAV first. Originals are backed up outside the mods folder before the first change, and every overwrite asks for confirmation. **Show mods without sounds** (off by default) lists mods that have no sound files so you can add sounds to them.
- **Protecting your changes when mods update.** Sounds replaced, added, deleted or disabled, and fighter slot moves, are recorded per mod in a file kept by the app outside the mods folder. Before a mod update replaces a mod with recorded changes, a review lists each affected mod and what changed. By default the update goes back to the slots and sounds the mod author intended. For each mod you can tick **Keep my slot changes** or **Keep my sound changes**, or skip updating that mod, with apply-to-all shortcuts. A keep option is greyed out with a reason when the updated mod no longer has that file or slot. Kept changes are re-applied after the update and checked. The pre-update mod stays in the automatic backup so you can roll back. Nothing is written before you confirm.
- **Unlinked-mods notice in Push Updates.** The Push Updates to Switch and Push Smash Updates to Switch dialog (and Apply Updates to Emulator in Emulator Mode) shows an amber line at the top when mods have no linked source, for example "3 mods have no linked source and won't be checked for updates.", with a **Link sources...** button that opens Link Sources for all mods on that page. When every mod is linked it shows a subtle "All mods linked" line. The count refreshes after the linker closes.
## What's new in v2.2.0

- **Linked / Unlinked filters.** The mod list's status filter now has **Linked sources** and **Unlinked sources** on both pages, in Details and Gallery view.
- **Choose what to link.** **Link Sources for All Mods…** first asks for **Switch Mods**, **Smash Mods** or **All Mods**.
- **Clearer review list.** Each row shows the mod's own thumbnail, an arrow, and then the candidate's thumbnail. Missing pictures use the standard placeholder for that page. Rows highlight on hover and stay highlighted when selected.
- **Details for every mod.** The **Details** button opens the usual Mod Details window with the mod's full set of actions, including Open File Location, Enable/Disable, Update, Uninstall and Link Source.
- **Shown means checked.** Every mod in view is checked. A mod loses its check only when it leaves the list, and comes back checked if it reappears. The list starts on **Above threshold**.
- **More scan control.** **Quick Scan All** and **Deep Scan All** sit at the top, and each mod has its own **Quick Scan** and **Deep Scan**. **Load more candidates** expands alternatives you can select, with Quick and Deep buttons to fetch further pages.
- **Smarter matching.** Scans now use the same GameBanana search and relevance order as Browse Mods, try several cleaned-up versions of the name, and weigh the mod's type, fighter, stage, author, slots and version. Deep Scan also reads info.toml and readme files and checks the top candidates' pages. Matched hints are shown under each candidate.
- **Unlink All Mode.** A button at the top switches the dialog to your existing links. It shows links whose match confidence is at or below the slider (100% shows all), and Apply removes the checked ones.
- **Undo/Switch to Previous Links.** Replaces Undo. The app keeps the last 10 link profiles, saved before each bulk link or unlink, plus an **Original (first install)** profile. Switching saves your current links first, so you can always go back.
- **Browse Mods toggle.** A button beside the Browse Mods title switches between Switch mods and Smash mods in the same window.
- **Thumbnails without zoom.** Main-list cards show the whole picture instead of cropping it. Fighter skins use preview images first, then the full-body render (chara_3), then chara_1 and chara_0, ahead of face close-ups.
- **Bounded image viewer.** The expanded viewer takes at most 85% of its window, so there is always room to click outside and close it.

## What's new in v2.1.25

- **Link Sources for All Mods…** A new Utilities button runs Quick Match and then Deep Scan for every unlinked mod in all categories, in Hardware Mode and Emulator Mode.
- **One shared review dialog.** The per-category **Link Unlinked** button now opens the same dialog, scoped to that category. A confidence threshold slider (50–100%, default 85%) is remembered and shared by both. Matches at or above the threshold are checked automatically; weaker matches stay unchecked for you to review.
- **Review list.** Each row shows the mod, a thumbnail, the best candidate title and author, the confidence %, and whether it came from Quick Match or Deep Scan, plus a checkbox and **Open on GameBanana** (or **Open on GitHub**). You can filter (All / Above threshold / Below threshold / No match), sort by confidence, and check or uncheck the shown rows. A summary line reads like "23 matched · 7 below threshold · 12 no match".
- **Progress, Apply, Undo.** Scanning runs in the background with Cancel. **Apply** links only the checked mods, saved on this PC the same way as a manual Link Source, and refreshes thumbnails and the viewer. **Undo last bulk link** restores the link files from just before Apply. Mods that already have a Link Source are skipped.

## What's new in v2.1.24

- **Full-size auto-matched pictures.** When a mod has no Link Source, the expanded viewer now prefers the best picture inside the mod, then the full-size image from the GameBanana page the app matched automatically. Previously a card whose thumbnail came from GameBanana could stay on the small card thumbnail, which is why **Dark Final Destination** still opened low-res. Cards keep their small thumbnails.
- **Auto-match is not a link.** The viewer caption for an automatic match reads "Auto-matched on GameBanana: <title> (not linked) · Link Source to confirm". Only a source you linked yourself is labeled "Linked source". An automatic match does not change the Link Source button or update checks.
- **Picture priority.** With no Link Source, a picture inside the mod's own files wins over an auto-matched GameBanana image, including GameBanana thumbnails cached by older versions. Order: your Link Source, in-mod picture, auto-matched GameBanana full-size image, then vanilla stage art or the standard Smash Ball placeholder.
- **Results-screen mods.** Results-screen mods with no picture of their own and no source, such as **Vaporwave Results 2** and **Night Result Screen**, now show the standard Smash Ball placeholder in the main list, Sounds Mod Manager and the viewer instead of the drawn Results Stage card.
- **Link Source tabs.** The result tabs are now **Quick Match** and **Deep Scan Results**. Every Deep Scan result row shows the GameBanana preview thumbnail. Deep Scan lists GameBanana Mod results only; it had been listing mod authors because the search parser also read the nested submitter record. Deep Scan also includes the Quick Match mod results, deduplicated, so it is not empty when Quick Match found mods.
- Everything above works in Hardware Mode and Emulator Mode.

## What's new in v2.1.23

- **Full-resolution pictures from the main mod list.** Clicking a thumbnail on a Gallery card, in the mod menu or in Mod Details now opens the full-size original instead of the small card thumbnail. The thumbnail appears right away and is replaced by the full image once it loads. Cards and rows keep their small thumbnails to stay light. The viewer uses your linked source, the mod's own artwork (including the largest stage picture), the matched source page, or full-size stage art.
- **Faster Sounds Mod Manager.** The window opens immediately and loads sounds in the background. Each mod's scan results are kept in memory, so reopening or refreshing only rescans mods that changed. Only the visible tab is built, and a refresh updates just the cards and conflict badges that changed instead of rebuilding the whole list. Filters no longer rescan, and the Details list only renders the rows on screen.
- **Lighter refreshes.** Several change events in a row are combined into one refresh, and conflict results are reused until something changes, which also helps the main list after you resolve a conflict.
- **Timing log.** Load and refresh timings are written to `desktop_app_perf.log` next to the app, to help diagnose slowness.
- Everything above works in Hardware Mode and Emulator Mode.

## What's new in v2.1.22

- **Video frames in the Album / Replays preview.** Selecting a clip or replay video now shows a frame from it in the Preview pane, scaled to fit, with the same play badge used on the Gallery cards. Click the badge to play the video. The hint now sits in a small caption below the preview, and a styled placeholder appears when no frame is available. Works in Hardware Mode and Emulator Mode.
- The **Source** line in the Album / Replays details now starts on its own line.

## What's new in v2.1.21

- **Clearer Play button.** The sound player's Play button is larger and always shows a vector play or pause icon. Starting playback used to replace the icon with clipped text. The other transport buttons and the per-sound play buttons use vector icons too.
- **Remembered volume.** Volume and mute are saved in your settings and shared by every media player: Sounds Mod Manager, the per-mod sound list, Mod Details and the Album / Replays video player. Clicking anywhere on any volume slider jumps to that level, and you can drag from there.
- **File actions in the per-mod sound list.** Use **Open File Location**, **Disable File** / **Enable File** and **Delete File** (with confirmation) from the toolbar, each file's header or the right-click menu. Disabling a file adds a leading dot to its name, which makes ARCropolis skip it in game; a matching `.nus3bank` is toggled with it. Files ARCropolis can't skip this way (`.patch3audio`, files at the top level of a mod and non-game formats) offer Delete only. **Disable Mod** / **Enable Mod** and **Uninstall Mod** are in the header.
- **Muted sounds explained.** Sounds that a mod author intentionally replaced with silence are labeled "(muted by mod)", and a mod whose sounds are all muted says so.
- **Conflicts stay in sync everywhere.** Enabling, disabling, installing, updating, reverting or uninstalling a mod, or switching workspace, now refreshes conflict counts in the main list, Gallery, the Conflict Detector and every Sounds Mod Manager tab.
- **Same thumbnails as the main list.** Fighter and other sound effect mod cards, rows and the preview in Sounds Mod Manager show the same thumbnail, with the same framing, as the main mod list. Stage and per-track thumbnails are unchanged.
- Works in Hardware Mode and Emulator Mode.

## What's new in v2.1.20

- **One thumbnail per mod in Sounds Mod Manager.** Gallery cards no longer stack two pictures on top of each other. Each mod's thumbnail is resolved once, a newer image replaces the old one, and Gallery cards, Details rows and the preview pane all show that same whole image, scaled to fit instead of cropped.
- **Real sound counts.** Voice and sound effect mods often pack many sounds into a single `.nus3audio` file. Sounds Mod Manager now counts the sounds inside each file (for example "1 file · 34 sounds") and shows one card per mod when it has both voice and sound effects.
- **Per-mod sounds view.** Click **Sounds** on a card or row, or double-click a mod, to open a list of every sound in that mod, grouped by file. It has Gallery and Details views (name, source file, duration, format, index), search, and a **Back** button.
- **Better playback.** Double-click any sound to play it in full. Previous and Next step through the sounds, and **Autoplay next** continues down the list. Playback that starts on its own skips empty, silent and very short placeholder sounds, and a sound that can't be decoded shows a clear message. The **Play / Stop** button now plays in every tab, and decoded audio is kept in a temporary cache that is removed when you leave the view.
- **Safer preview cleanup.** The player plays `.wav` and `.mp3` files from a temporary copy and never deletes audio inside a mod folder.
- Works in Hardware Mode and Emulator Mode.

## What's new in v2.1.19

- **Sounds Mod Manager selection crash fixed.** Selecting a mod whose thumbnail falls back to the neutral music card (for example menu or title tracks with no stage and no preview) could raise "Specified element is already the logical child of another element. Disconnect it first." The placeholder card content is now detached before it is placed in the thumbnail box.
- **No more stacked error dialogs.** If the same error repeats while its dialog is open, or within a few seconds after it was shown, it is written to the error log instead of opening another dialog. Different errors still show their own dialog.
- **Mods without sound files are hidden in Sounds Mod Manager.** A mod that contains no audio file the scanner recognizes (`.nus3audio`, `.nus3bank`, `.bfstm`, `.bwav`, `.lopus`, `.idsp`, `.wav` and similar, including renamed stream folders, root `.wav` files and bank companions) is not listed in any tab (Stages, Fighters, Menus / UI, Other) or sub-tab, including All. The "No audio" rows are gone. Mods that do have audio files but cannot be played still show "No playable audio in this mod" or the unsupported-format message.
- Works in Hardware Mode and Emulator Mode.

## What's new in v2.1.18

- **Sounds Mod Manager opens on Enabled mods.** The Show dropdown still offers All, Disabled and Conflicts.
- **Sounds Manager thumbnails use the same resolver as the main mod list.** A user Link Source wins first, then the mod's own preview, the in-mod image picker, source discovery / GameBanana, then vanilla stage art or the neutral Results card. SmashWaveV2 ModPack tracks now show the stage each track belongs to (for example Pokemon Stadium, Dream Land, Battlefield) instead of repeating the pack's first stage, 75m. Menu and title tracks with no stage link use the pack preview or a neutral music card. Results-screen mods such as Vaporwave Results 2 and Night Result Screen use the neutral Results card when they have no preview image.
- **Dark Transparent Menu (Omega Mode).** Its `preview.webp` is an animated WebP that Windows cannot decode, and an older cached layout.arc thumbnail was served first. That stale cache is ignored, and the GameBanana page for Omega Mode is used instead of the layout artwork.
- **Media player.** Stage mods look up audio across enabled and disabled mods and any playable audio file in the mod folder, including renamed `stream;` folders and root `.wav` files. When nothing can play, the player says "No playable audio in this mod" or "Unsupported format: ..." instead of staying silent. Stage mods with no audio show "No audio".
- **Conflicts badge.** Conflicts (N) sits in a row directly under the thumbnail in the main Gallery (including compact) and in Sounds Manager, so it stays visible.
- **Sounds Manager buttons match the main list.** Uninstall, Enable/Disable, Revert, Details, Conflicts, Link Source and Open File Location use the same shared style helper as the main mod list. Link Source is available on Sounds Manager cards and rows and keeps using the existing Link Source dialog.
- Works in Hardware Mode and Emulator Mode.

## What's new in v2.1.17

- **Better thumbnails, source discovery, and full-resolution image viewer.**
  - **Multi-signal source discovery & exact-name GameBanana search:** Mods without a linked URL now inspect `info.toml` (`url`, `id`, `display_name`, `authors`) and small README/text/JSON files for GameBanana links, then run a cached exact/near-exact GameBanana SSBU search prioritizing exact raw titles (e.g. matching **Dark Transparent Menu (Omega Mode)** by Omegah instead of Alpha Mode) and trailing version tags (e.g. **Dark Final Destination v0.91**).
  - **Smarter in-mod image picker:** Scans subfolders for `preview.*` images and prefers larger UI BNTX textures (`stage_4`/`stage_3`/`stage_2` over `stage_1`/`stage_0`, and `chara_3`/`chara_4`/`chara_6` portraits over stock icons), skipping mostly near-black images (such as `red (Wifi) Training mode`'s dark `stage_2_training.bntx`).
  - **Full-resolution viewer:** Clicking any thumbnail to enlarge now loads the highest-resolution local image, full-size BNTX texture, full-resolution vanilla stage image, or full-resolution GameBanana image instead of stretching the downscaled card thumbnail.
- **Stage Mod Manager removed & folded into expanded Sounds Mod Manager.**
  - The separate Stage Mod Manager window and menu buttons have been removed in both Hardware Mode and Emulator Mode.
  - **Sounds Mod Manager** now organizes mods under four top-level category tabs (**Stages**, **Fighters**, **Menus / UI**, **Other**), each with **All / Music / Sound Effects** sub-tabs. The **Stages** tab displays stage mods with their stage thumbnails and shows which music tracks and SFX belong to each stage mod.
  - Includes a docked **vector media player bar** (Prev, Play/Pause, Next, Seek, Mute, Volume in the 2.1.11 vector icon style) and **double-click autoplay** on any track or mod card/row.
- **Matching Conflicts (N) and Details buttons (no orange conflict text).** Inline orange `CONFLICT:` text on the middle line of mod cards/rows is replaced by the color-matched amber **Conflicts (N)** and blue **Details** buttons matching the main mod list.
- **ARCropolis toggle sync fixed.** Enabling or disabling a mod from Sounds Mod Manager now updates the active ARCropolis workspace preset, refreshes in-memory preset/conflict caches, and immediately syncs the main mod list (Details and Gallery) and conflict badges in both directions.

## What's new in v2.1.16

- **Main mod list stage thumbnails.** Stage mods that had no preview image, such as **CBB Ring (Punchout)** (`punchoutsb`), **Dark Final Destination** and **Brawl Final Destination** (`end`), and **Ice Blue Yoshi's Island (Melee)** (`yoshi_yoster`), showed the generic Smash Ball placeholder in the main Smash Mods list even though the Stage Mod Manager already showed their vanilla stage artwork. Gallery cards (regular and compact), the mod menu header thumbnail and the Mod Details thumbnail now use that same shared Stage Mod Manager fallback when a stage mod has no preview and no GameBanana / source image. A mod's own preview or source image still wins, multi-stage packs are unchanged, and results-screen mods get the neutral Results Stage card (never the Palutena victory screenshot).
- **Enabling a conflicting mod no longer fails.** Enabling a mod that conflicts with an already enabled mod (for example Brawl Final Destination) could fail with `Could not change <mod>: Cannot use a DependencyObject that belongs to a different thread than its parent Freezable.` The pre-Enable conflict check touched the Conflict warning dialog type on the toggle's background thread, which created that dialog's shared color brushes there; building the dialog on the UI thread then failed. Those brushes are now frozen, so enabling never throws this error.
- **Conflict warning before enabling.** When you enable a mod that conflicts with one or more currently enabled mods, a clear dark **Conflict warning** popup names the mod being enabled and lists each conflicting enabled mod with its shared file count, with an optional **Show files** toggle. Choose **Enable anyway**, **Disable conflicting mod(s) & enable this one**, or **Cancel**. Each choice completes fully (state saved, ARCropolis profile / workspace updated like a normal toggle, lists and conflict badges refreshed). Mods with no conflicts enable silently as before. This works from the main mod list (Details and Gallery toggles) and from the Stage Mod Manager and Sounds Mod Manager (Music and Sound Effects), in Hardware Mode and Emulator Mode. If a toggle fails, a visible error dialog now says why instead of only a status line.
- **Switch Album & Replays: Play badge in Details view.** Video clip and replay rows in the Details view now show the same centered Play badge as the Gallery cards (a dark translucent circle with a white triangle), so videos are clearly distinguishable from screenshots. Screenshots and saves stay without the badge.

## What's new in v2.1.15

- **Stage Mod Manager thumbnails fixed.** **red (Wifi) Training mode** ships `stage_2_training.bntx`, a stage-select icon that is about 77% near-black, so its card looked empty; a near-black training-stage picture now counts as missing and the vanilla Training stage image (`File:Training stage.jpg` on SmashWiki, since `SSBU-Training.png` / `.jpg` do not exist) is used instead. **Ice Blue Yoshi's Island (Melee)** (`yoshi_yoster`) and the **SmashWaveV2 ModPack** `fox_lylatcruise` (Lylat Cruise) slot keep their verified SmashWiki vanilla images, and now also try the direct verified image URL if the SmashWiki API lookup fails.
- **Results-stage fallback no longer repeats the Palutena victory screenshot.** Since 2.1.10 every `resultstage` / `resultstage_jack` slot without its own picture used SmashWiki `File:UltimateResults.jpg`, a screenshot of Palutena winning against Isabelle. Results-stage mods such as **Night Result Screen** and **Vaporwave Results 2** ship only stage model textures and no preview image, so they all showed that same picture. Results stages now use a clean, neutral, non-character Results Stage card drawn by the app, and the previously cached Palutena image is ignored. A mod's own preview image is still used first when it has one.
- **Conflicts (N) and Details buttons in Stage Mod Manager and Sounds Mod Manager.** Gallery cards and Details view rows in Stage Mod Manager and in the Sounds Mod Manager Music and Sound Effects tabs now have the clickable **Conflicts (N)** button (only when the mod has active conflicts, with the same count as the main mod list from the ARCropolis Mod Conflict Detector, including 2.1.14 root-level `.ini` filtering) and a **Details** button. They use the exact main mod list colors: amber Conflicts (`#3A2A14` background, `#92400E` border, `#FBBF24` text) and blue Details (`#1B2A4A` background, `#3B5BDB` border, `#CFE0FF` text, hover `#253B66` / `#6E9BFF`). Conflicts (N) opens the conflict detector focused on that mod (with the search bar, collapsed Show more details, and Jump to), and Details opens the same Mod Details view. Clicking either button does not trigger the card or thumbnail preview.
- These changes apply in Hardware Mode and in Emulator Mode.

## What's new in v2.1.14

- **ARCropolis-accurate conflict detection: root-level `.ini` files are ignored.** The ARCropolis Mod Conflict Detector now ignores every `.ini` file sitting directly in a mod's root folder (`config.ini`, `info.ini`, `reslot.ini`, and other reslotter/metadata leftovers), the same way ARCropolis ignores them at runtime. This removes false conflicts such as **BotW Zelda** vs **GanondorfTOTK on Seph c01** (shared `config.ini`) and **Castlefield Big Battlefield** vs **Yoshi's Island Art Yoshi** (shared `info.ini`). Real Smash `data.arc` asset overlaps (`fighter/`, `stage/`, `ui/`, `sound/`, `effect/`, `param/`, ...) are still detected.
- **Conflict detector search bar.** A search bar with placeholder and clear button (matching the app's dark theme) at the top of the conflict detector filters the list by mod name, matching either the mod itself or any mod it conflicts with.
- **Per-file conflict details collapsed by default.** Each entry now lists only the mods it conflicts with. A **Show more** button next to each conflicting mod reveals the individual shared file paths, and **Show less** hides them again.
- **Jump to buttons.** Every mod listed in the conflict detector has a **Jump to** button that switches to the Smash Mods list, clears any search or status filter hiding the mod, selects it, and scrolls it into view in both Details view and Gallery view, then steps the conflict dialog aside so you can immediately keep or disable it. This works whether the detector was opened from Utilities / Check Conflicts, the Details view Conflicts column, or a Gallery card's **Conflicts (N)** button.
- These changes apply in Hardware Mode (SD card, USB Bridge, MTP, Wi-Fi FTP) and in Emulator Mode.

## What's new in v2.1.13

- **Gallery view: clickable Conflicts (N) button on mod cards.** Main mod list Gallery cards for mods that have active file conflicts now show an amber **Conflicts (N)** button, with N being the number of other mods it conflicts with (the same count the Details view Conflicts column uses). It appears only when the mod has conflicts, just like the clickable badge in the Details view Conflicts column, and uses the same amber colors and "Conflicts with: ..." tooltip. Clicking it opens the same ARCropolis Mod Conflict Detector as the Details view, focused on that mod and listing the mods it conflicts with, and the click does not change the card selection. The button sits under the description inside the card, so the bottom action buttons and the fixed card size stay the same in regular and Compact gallery layouts. When an ARCropolis profile/workspace switch or an enable/disable toggle changes a mod's conflicts, the Gallery card cache notices the changed conflict count and updates, shows, or hides the button right away.
- This feature applies in Hardware Mode (SD card, USB Bridge, MTP, Wi-Fi FTP) and in Emulator Mode.

## What's new in v2.1.12

- **Gallery view follows ARCropolis profile / workspace switches.** In the main Smash Mods list, switching the ARCropolis profile or workspace updated the enabled highlight and disabled gray of each mod in Details view, but Gallery view kept showing the previous profile's state: mods that were enabled before stayed highlighted, and mods that became enabled stayed gray. Gallery cards are reused between refreshes, and an ARCropolis profile/workspace switch updated the mod rows without asking the Gallery view to repaint them. The Gallery view now re-reads the active profile's enabled mods right after the switch and repaints every card whose enabled state changed (highlighted when enabled, grayed with the **(disabled)** label when disabled), while unchanged cards and their thumbnails stay in place. The Gallery fast path also refuses to reuse a cached card whose painted enabled state no longer matches its mod.
- This fix applies in Hardware Mode (SD card, USB Bridge, MTP, Wi-Fi FTP) and in Emulator Mode.

## What's new in v2.1.11

- **Switch Album / Replays: video player controls.** The text **Play** / **Pause** button is now a vector sideways-triangle Play icon that switches to a two-bar Pause icon, and the text **Mute** / **Unmute** button is now a vector speaker icon (sound waves when unmuted, an X when muted). Next to Play / Pause there are vector **Previous video**, **Rewind 5 seconds**, **Fast-forward 5 seconds** and **Next video** buttons; Previous / Next move through the videos of the current Album or Replays list and are disabled at the ends. The scrub slider, time display and volume slider stay. Keyboard: Space play/pause, M mute, Left / Right seek 5 seconds, PageUp / PageDown previous / next video.
- **Single-click Play on video cards.** Clicking the center Play button on a video card in Gallery view opens and plays that video right away, without a double-click. The button highlights on hover and shows a hand cursor. Clicking the rest of the card still selects it, and double-clicking the card still opens it.
- **Real video thumbnails.** Video cards and Details rows no longer show a blank dark frame with only **CLIP** or **REPLAY** in the corner. Each `.mp4`, `.mkv` and `.webm` gets a real full-frame thumbnail from the Windows Shell thumbnail service, extracted in the background and cached in memory. The frame fills the thumbnail behind the center Play button and the corner badge. If Windows cannot produce a frame, the styled fallback card stays, and nothing crashes.
- **Details view fixed.** The Details table was cut off on the left and right, hiding the name, the full location and source, and the thumbnails. Columns are now **Thumb** (56 px, real photo or video frame), **Name**, **Type**, **Date**, **Size**, **Source** and **Location**, sized to fit the window, with tooltips for the full text and a horizontal scrollbar only when needed. Rows also fill in their thumbnail once they are loaded, so thumbnails show for photos and videos.
- All of these changes apply in Hardware Mode (SD card, USB Bridge, MTP, Wi-Fi FTP) and in Emulator Mode.

## What's new in v2.1.10

- **Stages & Audio classification.** Stage mods that also ship `ui/replace/stage` pictures (subtype "Stage / UI"), such as **Brawl Final Destination**, were listed under **Cosmetic Mods**, while **Dark Final Destination** (stage files only) was under **Stages & Audio**. A mod with its own `stage/` folder is now classified as **Stages & Audio** unless it also contains fighter or param (moveset) files, and music-only packs (`stream;` / `sound/bgm`) without fighter files are classified as **Stages & Audio** too. Stage-internal motion/param files no longer count as moveset files.
- **Stage Mod Manager + Sounds Mod Manager: click a thumbnail to preview.** Clicking a mod thumbnail in Gallery view, and in Details view, opens the full-size preview viewer (stage mods use the stage full-view loader, like the main Smash Mods gallery). Clicking the rest of the card or row still just selects it. Works for the Music and Sound Effects tabs in Hardware Mode and Emulator Mode.
- **Stage thumbnails.** Results-screen mods (`resultstage`, e.g. **Night Result Screen** and **Vaporwave Results 2**), **CBB Ring (Punchout)**, **Dark Final Destination**, and other stages whose SmashWiki picture is a `.jpg` or whose codename is missing from the stage catalog now fall back to the official stage render instead of a text placeholder.
- **Filter: spacing.** Added a clear gap between the **Filter:** label and the filter text box in Stage Mod Manager and Sounds Mod Manager (Music and Sound Effects tabs).
- **Search clear button.** The clear **x** in the mod-list search bar is now a crisp vector X centered vertically with the typed text.
- **Minimize / Show Utilities.** **Hide Utilities** gets a darker gray backing, and the collapsed **Show Utilities** bar shows a dark-gray rounded pill directly behind its label so it stays readable over the Smash Ball.
- **ARCropolis alignment check.** Stage Mod Manager and Sounds Mod Manager read the same selected ARCropolis profile/workspace as the main Smash Mods list (User 1 / Default on the current setup) and only count conflicts between mods enabled in that workspace. The conflicts shown there are real overlaps between enabled mods.

## What's new in v2.1.9

- **Switch Album / Replays: larger fanned photo-stack icon.** The Option A 3-card photo fan on the **Switch Album / Replays** button was drawn with too much empty space inside its 16x16 canvas, so it appeared only about 6.5 px tall. It now fills a wide 20x16 canvas shown in a 19x15 frame: a bold left back card tilted -18 degrees, a bold right back card tilted +16 degrees, and a larger upright front photo with a white frame, mountain peaks and a sun dot. The icon is nearly twice as tall, the 3 px left nudge is kept, button opacity is unchanged, and the button stays the same height as Row 2. It appears on the Hardware Mode Switch Mods and Smash Mods pages and in Emulator Mode.

## What's new in v2.1.8

- **Switch Album / Replays: fanned photo-stack icon.** The white camera icon on the **Switch Album / Replays** button is replaced by a white 3-card photo fan (Option A): a left back card tilted -18 degrees (white at 65% opacity), a right back card tilted +16 degrees (white at 75% opacity), and an upright front photo card with a pure white frame, mountain peaks and a sun dot. It is drawn as WPF vector geometry, keeps the 3 px left nudge from 2.1.7, and appears on the Hardware Mode Switch Mods and Smash Mods pages and in Emulator Mode. Button opacity is unchanged.

## What's new in v2.1.7

- **Stage Mod Manager and Sounds Mod Manager: selection-gated actions.** Every item-specific button (**Preview Image** / **Play / Stop**, **Open File Location**, **Enable / Disable**, **Uninstall**, **Revert**, **More**, and the older Swap / Edit Title / Info buttons) starts grayed out until you select a stage, music or sound-effect mod, and grays out again when the selection is cleared or a filter leaves nothing selected. **Revert** stays grayed out when there is no backup or previous version, **Open Source Page** when no source is linked, and **Open File Location** when there is no local path.
- **Main Smash Mods gallery parity.** Gallery cards and Details rows use the same blue hover highlight and blue selected highlight as the main Smash Mods gallery. The toolbar and right-click menu now offer **Enable / Disable** (label follows the selected mod), **Open File Location**, **Preview Image** (thumbnail viewer) or **Play / Stop**, **Uninstall** (with confirmation), **Revert / Restore Backup**, **Update / Reinstall**, **Open Source Page**, **Link / Edit Source URL**, **Reset Source to Default**, **Show Conflicts**, **Copy Mod Name** and **Copy Path**, all through the same main-window dialogs. Shortcuts: **Enter** previews or plays, **Delete** uninstalls (with confirmation), **Ctrl+C** copies the path. There is more space between the action buttons and the list.
- **Sounds Mod Manager** (formerly Smash Music Tracks) has two tabs, **Music** and **Sound Effects**, in Hardware Mode and Emulator Mode. The Sound Effects tab scans `sound/bank/fighter`, `sound/bank/fighter_voice`, `sound/se`, `sound/bank/stage`, `sound/bank/common` and `sound/bank/narration`, detects the fighter and costume slot (c00-c07), and shows whether the sounds are bundled with a fighter model mod.
- **Workspace-aware Enabled / Disabled and conflicts.** Both managers use the same effective enabled state as the main Smash Mods list: mods in `ultimate/disabled_mods`, plus the selected ARCropolis profile/workspace preset. The active workspace is shown in the header (for example `Workspace: Main`, or `Folder Mode`). Conflicts are only flagged between mods that are enabled in the active workspace. **Enable / Disable** edits the active workspace preset when workspace mode is active, and moves the mod between `mods` and `disabled_mods` otherwise.
- **Card titles.** The big card title is now the mod title, and the subtitle is the Smash stage name and codename (Stage Mod Manager), the replaced BGM / stage info (Music), or the fighter, slot, category and bundled-model info (Sound Effects).
- **No more blank Smash Ball placeholders.** Stage slots use their own stage `.bntx` first. Single-stage and results-screen mods then use the mod preview, the gallery disk cache, or a live GameBanana / linked-source fetch (including a GameBanana search by mod name). Music mods use a bundled stage `.bntx` from the same mod folder first, then the same preview chain. When nothing custom exists, the default vanilla Smash stage image is used (SmashWiki, cached in `%LOCALAPPDATA%`) with a subtle **Base Stage** badge. Sound effects use the modded character render (`ui/replace/chara` / `ui/replace_patch/chara`, matching fighter and slot), then the mod preview / gallery cache / source fetch, then the vanilla fighter render. If everything is offline, a styled card with the name is shown.
- **Icon alignment.** The sparkles icon on **Browse Mods** and the camera icon on **Switch Album / Replays** are nudged 3 px to the left.

## What's new in v2.1.6

- **Switch Album / Replays: Gallery / Details toggle.** The toolbar now has a **Gallery** / **Details** view toggle. It defaults to **Gallery** on first launch and remembers your choice. **Gallery** shows a dark, responsive card grid: screenshots load as crisp thumbnails in the background, video clips and Smash replay videos show a play-button badge, and JKSV / Checkpoint / emulator NAND saves show a save icon. Single-click selects (updating the Preview & Details pane), **Ctrl+Click** / **Shift+Click** / **Select All** multi-select, right-click opens the context menu, and double-click opens the item. **Details** keeps the sortable Explorer-style table and adds a small thumbnail or type icon on the left of each row.
- **Built-in picture viewer:** double-clicking (or **Open / View** on) a picture opens it in the app's picture viewer. Left / Right arrows flip through the pictures in the current tab and filter. Pictures on USB Bridge, MTP or Wi-Fi FTP are downloaded to a temporary cache as needed.
- **Built-in video player:** double-clicking (or **Open / View** on) a clip or converted Smash replay video opens a dark in-app player built on WPF MediaElement (no external DLLs). It has Play / Pause, a seek slider, current / total time, Mute and volume, and **Open in Windows Player**. Closing the player stops and releases the file so no file lock remains. Remote videos are downloaded to the temporary cache first, with progress shown in the status bar.
- **Stage Mod Manager thumbnails fixed:** stage preview matching now ignores underscores and strips locale suffixes, so `battlefield_s` finds `stage_2_battlefields.bntx` and `stage_0_battlefields+us_en.bntx`, and `battlefield_l` finds `stage_2_battlefieldl.bntx`. Stage aliases (such as `end` / `final`) are matched too. The size tiers are tried in the order `stage_2`, `stage_1`, `stage_3`, `stage_4`, `stage_0`, across both `ui/replace/stage/` and `ui/replace_patch/stage/`, so mods that only ship `stage_1`, `stage_3` or `stage_4` now show their picture. A single-stage mod (or a results-screen mod with only `resultstage` + `resultstage_jack`) that has no UI stage texture falls back to `preview.webp` / `preview.png` / `preview.jpg` in its mod folder, then to its cached gallery thumbnail. Inside a multi-stage pack such as SmashWaveV2 ModPack, a stage with no preview of its own now shows a stage-specific placeholder with its name and codename. It no longer borrows the pack's online preview (the Bayonetta / Umbra Clock Tower picture) or another stage's picture.
- **Smash Stage Mod Manager revamp:** a **Gallery** / **Details** toggle (Gallery by default, remembered), search, and an **All / Enabled / Disabled / Conflicts** filter. Gallery cards show the stage preview, stage name, codename, mod pack and a clear green **Enabled** pill or muted **Disabled** pill, and disabled cards are greyed out. A right-side **Preview & Details** pane shows a larger preview, the stage name and codename, the mod, the path and any conflict warning. Double-click opens the preview, and the right-click menu and action bar offer **Preview Image**, **Open File Location**, **Enable / Disable** and **Copy Stage Path**.
- **Smash Music Tracks revamp:** the same **Gallery** / **Details** toggle (Gallery by default, remembered), search, and **All / Enabled / Disabled / Conflicts** filter. Track cards show the mod artwork or a music badge, the track name, the BGM ID / stage, the mod pack and the **Enabled** / **Disabled** pill, with disabled cards greyed out. It also has the right-side details pane, the right-click menu and the action bar (**Preview Image**, **Open File Location**, **Enable / Disable**, **Copy Path**). Double-click still plays the track preview.
- All of the above works the same in Hardware Mode and Emulator Mode.

## What's new in v2.1.5

- **Non-affiliation disclaimer:** the **Credits** dialog now ends with a short, softly styled disclaimer stating that Switch Mods Auto-Updater is an independent, community-made open-source tool that is not affiliated with, endorsed by, or sponsored by Nintendo, Bandai Namco, Sora Ltd., or any emulator, mod, or homebrew team, and that it distributes no copyrighted game files, console keys, or Nintendo firmware. It is shown in Hardware Mode and Emulator Mode. The same disclaimer is added at the bottom of this README (see [Disclaimer](#disclaimer)).
- **Camera icon on Switch Album / Replays:** a crisp white vector camera icon now sits right before the **Switch Album / Replays** label inside the caramel button, on both Switch Mods and Smash Mods in Hardware Mode and Emulator Mode. As vector geometry it renders identically at every Windows DPI and does not depend on emoji fonts.
- **Compact Row 1 of Utilities:** Row 1 of Utilities (**Check Smash Updates**, **Check Conflicts**, **Sync Metadata…**, the ARCropolis group, the **Smash Tools** container and buttons, **Install from File/Folder…**, **Install Mod from Link…**, **Browse Mods**, **Switch Album / Replays**, **Ping Switch Wi-Fi**, and the Switch Mods Row 1 equivalents) is now as slim as Row 2 (**Scan Smash / SD**, **Open SD Card**, **Settings…**, ...). The ARCropolis, Smash Tools and Emulator Tools groups no longer use fixed 26px-tall buttons with extra vertical margins, and **Install from File/Folder…** uses the same vertical padding as the other Utilities buttons. Works on Switch Mods and Smash Mods in Hardware Mode and Emulator Mode, and disabled buttons still cause 0px layout shift.
- **Row 1 button order:** the primary actions now come first on Row 1, before the tool groups: **Check Smash Updates** -> **Install from File/Folder…** -> **Install Mod from Link…** -> **Browse Mods** -> **Switch Album / Replays** -> ARCropolis group (**Check Conflicts** / **Sync Metadata…**) -> **Smash Tools** -> **Ping Switch Wi-Fi**. Switch Mods and Emulator Mode follow the matching order.
- **ARCropolis group buttons:** **Check Conflicts** stays visible on the Smash Mods page and whenever Smash mods exist. **Sync Metadata…** is hidden when neither ARCropolis (`libarcropolis.nro`) nor any ARCropolis workspace folder (`ultimate/arcropolis/...`) is detected. When **Sync Metadata…** is hidden and **Check Conflicts** is the only item left in that group, the outer group box is dropped so **Check Conflicts** shows as a clean standalone button; when both are visible they stay grouped together.
- **Cleaner self-test:** the temporary 2.1.4 CI screenshot capture and its upload to the CI screenshots branch were removed, so normal CI runs stay fast and clean.

## What's new in v2.1.4

- **No layout shift during installs:** disabled buttons no longer grow by 2px. The subtle disabled border is now drawn as an overlay, so disabling or re-enabling Utilities buttons during installs, updates and other busy operations moves the search bar and mod list by 0px on both pages in Hardware Mode and Emulator Mode.
- **Section filters moved under the search bar:** the section filter pills (All, Smash Plugins, Cosmetic Mods, ...), which are part of the mod list, moved from the bottom line of the Utilities section to their own row directly below the search bar, right above the mod list. They stay visible when Utilities is minimized.
- **Tighter Utilities buttons:** Utilities buttons use slightly less vertical padding and a smaller gap between wrapped rows, so the Utilities section takes less vertical space and the mod list gets more room, while staying easy to click at 1366x768 @ 125% DPI.
- **Minimize Utilities:** a compact **▲ Hide Utilities** button at the right of the Utilities section collapses it into a slim full-width **▼ Show Utilities** bar that brings it back with one click. Utilities starts expanded on first launch, and the app remembers whether you left it minimized or expanded. Works the same on Switch Mods and Smash Mods in Hardware Mode and Emulator Mode.
- **Caramel Switch Album / Replays:** the **Switch Album / Replays** button now uses a rich deep caramel style (#A66326 background, #BD7534 hover, subtle #D49354 border, white text) on both pages in Hardware Mode and Emulator Mode.
- **Button order:** the Utilities flow is now ... Install from Link, **Browse Mods**, **Switch Album / Replays**, **Ping Switch Wi-Fi** on both pages and both modes. The ARCropolis group, Smash Tools and Emulator tools sit right after Check.
- **White Switch to Smash Mods button:** on the Switch Mods page, the **Switch to Smash Mods** button is now white (#FFFFFF, #EAEAEA on hover, light-gray border) with black text, a black Smash Ball icon and a black arrow, in Hardware Mode and Emulator Mode. The **Switch to Switch Mods** button on the Smash Mods page is unchanged.

## What's new in v2.1.3

- **One progress indicator:** the progress bar that appeared between **Utilities** and the search bar, the Deep Scan strip, and the green **Loading panels** bar in Gallery view are replaced by a single semi-transparent progress pill. The search bar and mod list no longer move down when mods load, install, update or scan.
- **Bottom-right floating pill:** the pill floats over the bottom-right corner of the mod list, just left of the vertical scrollbar, on both pages (Switch Mods and Smash Mods) in Hardware Mode and Emulator Mode, in List, Details and Gallery views. It shows one line of status text, the percentage for counted work, or a sliding pulse when the progress cannot be counted, plus a slim progress track. A **Cancel** button appears while a scan, update check or Deep Scan can be stopped.
- **Everything reports there:** mod list loading, page loading, background preload, Gallery panel loading, Deep Scan, and installs, updates and other write operations. The pill stays in place when the window is resized and hides when nothing is running.

## What's new in v2.1.2

- **Switch Album / Replays in Emulator Mode:** the **Switch Album / Replays** button now stays visible and enabled on both pages (Switch Mods and Smash Mods) in Emulator Mode as well as Hardware Mode.
- **Emulator sources:** in Emulator Mode the browser reads the active emulator (Ryujinx, Ryujinx-Nextendo, Citron, Citron-Nextendo, Eden, Yuzu, Sudachi; standard AppData installs, portable `portable` / `user` folders, and custom folders). The header shows **Emulator Mode (<Emulator name>)**.
- **Switch Album tab:** lists the emulator's own `screenshots` folder (**Emulator Screenshots**: .png, .jpg, .jpeg, .bmp, plus .mp4 / .mkv / .webm captures; Ryujinx's default Pictures\Ryujinx folder and custom screenshot paths are included) together with the virtual SD card's `/Nintendo/Album/` (**Virtual SD Album**).
- **.png previews:** Pictures Only now includes .png / .bmp screenshots, and the Preview & Details pane previews them and shows their dimensions, just like .jpg.
- **Smash Replays tab:** lists converted replay videos from the virtual SD `/Nintendo/Album/Extra/` folder (**Virtual SD Extra**), the emulator's local NAND Smash Ultimate save data (**Emulator NAND Save**: Yuzu / Citron / Eden / Sudachi `nand/user/save/0000000000000000/<user>/01006A800016E000`, Ryujinx `bis/user/save/<save id>` saves identified by their ExtraData0 title id), and JKSV / Checkpoint Smash backups on the virtual SD card (**Virtual SD Backup**). The info banner explains where each source is read from.
- **Open in Explorer** selects the chosen file in its real folder (emulator screenshots, virtual SD album or NAND save), or opens the emulator's screenshots / virtual SD Album folder. Sorting, search, date and media filters, multi-select, double-click open, the right-click menu and Save to PC work the same as in Hardware Mode. Everything is read-only.

## What's new in v2.1.1

- **Switch Album / Replays:** a new **Switch Album / Replays** button on both Hardware Mode pages (Switch Mods and Smash Mods) opens the dark **Switch Album & Replays** browser. It is hidden in Emulator Mode.
- **Works over every Hardware Mode connection:** Direct SD Card, USB Bridge (Home Menu), MTP (Sphaira / DBI) and Wi-Fi FTP.
- **Two tabs:** **Switch Album** lists screenshots (.jpg) and 30-second clips (.mp4) from `/Nintendo/Album/`. **Smash Replays** lists converted Smash replay videos from `/Nintendo/Album/Extra/` plus dumped Smash save backups from `/JKSV/Super Smash Bros. Ultimate/` and `/switch/Checkpoint/saves/`, with a user-profile filter. Dumped saves from the active Switch user are highlighted.
- **Explorer-style browsing:** click a column header (Name, Date Taken, Type, Size, Location/Source) to sort, newest first by default. Filter with Pictures Only / Videos Only, a search box, and a date filter (All Dates, Today, Last 7 Days, Last 30 Days, This Year). A Preview & Details pane shows .jpg previews and file details, and the status bar shows item counts, the selection size and the active connection.
- **Open, save and copy:** double-click or **Open / View** opens an item (directly from the SD card, or downloaded to a temporary folder over USB Bridge, MTP or Wi-Fi FTP). **Save to PC…** saves the selected items to a folder you choose, with progress. **Open in Explorer** opens the SD card's `\Nintendo\Album\` folder, or the last download folder for remote connections. Right-click for Open, Save Selected to PC…, Copy Switch Path and Open in Windows Explorer.

## What's new in v2.1.0

- **USB Bridge from the Home Menu:** the app can now connect to your Switch over USB while it sits on the Home Menu, using the **SwitchUpdater USB Bridge** sysmodule that comes with SwitchUpdater.ovl 1.6.0. Scanning, installing, updating, toggling and reverting mods all work over this connection. The header shows **Switch connected (USB Bridge)**.
- **One-click USB Bridge driver:** the USB Bridge needs Windows' WinUSB driver once. If your Switch is plugged in with the USB Bridge and that driver is missing, an **Install USB Bridge Driver** button appears next to the connection status. One click installs WinUSB for USB device **057E:3010** with the app's built-in driver installer, after Windows asks for administrator approval. No Zadig is needed.
- **Live Smash status and nicknames over USB:** when you plug in the USB Bridge, the app reads your Switch user nicknames right away and shows them in the ARCropolis dropdown. If Smash is running, the header shows **Smash heartbeat: Smash running (USB Bridge)**, the Smash Ball flames light up, and writes are blocked until Smash is closed.
- **MTP over USB:** when MTP is open in Sphaira or DBI, the app can scan and push mods to the Switch SD card over USB with no extra sysmodule and no extra driver. The header shows **Switch connected (MTP)**. Only Nintendo Switch MTP devices are used; phones and other MTP devices are ignored.
- **Connection priority:** in Hardware Mode the app now uses **1. SD card**, then **2. USB Bridge**, then **3. MTP**, then **4. Wi-Fi FTP**. USB connections are never used in Emulator Mode.
- **USB Bridge installed with the overlay:** installing or updating SwitchUpdater.ovl also installs the bundled USB Bridge sysmodule when SwitchUpdaterOverlay includes it. If you switched the sysmodule off, an update leaves it off.

## What's new in v2.0.2

- **Mod Profile:** the profile panel under the main action buttons is now labeled **Mod Profile** instead of **Active Profile**, so it is clearly separate from your Switch user profiles and ARCropolis user profiles.
- **Cleaner Mod Profile panel:** on the Smash Mods page, the panel no longer repeats the ARCropolis workspace (for example "ARCropolis: Default"). It now shows only the plugin and cosmetic mod counts, and stays compact next to the purple **Emulator Mode** button. The ARCropolis dropdown and its controls stay in the dark ARCropolis utility bar below.
- **Switch nicknames in the ARCropolis dropdown:** the ARCropolis profile / workspace dropdown used to show "Profile 1 (…tail)". It now reads the optional `ultimate/autoupdater/user_names.json` file from the active target (Switch SD card, Wi-Fi FTP or the emulator's virtual SD card). The file maps each ARCropolis user folder to that Switch user's nickname. ARCropolis names these folders with decimal user ID numbers, so a key is the exact folder pair "<uid_part1>/<uid_part2>", for example `"1234567890123456789/42": "MoonySB"` (matched case-insensitively, ignoring extra spaces and slash style). A mapped profile shows its real nickname, for example **MoonySB / Default**.
- **User 1, User 2 fallback:** an ARCropolis user profile without a nickname in `user_names.json` is shown as **User 1**, **User 2**, and so on. The numbers follow the UID folder order, so **User 1** stays the same even when files are modified. The dropdown lists them in that order, and the **+ New Workspace** profile list uses the same names. Older cached "Profile N" labels are rewritten to the new names.

## What's new in v2.0.1

- **Mode toggle moved:** the **Emulator Mode** / **Hardware Mode** button now sits directly to the right of the **Active Profile** panel, under the main action buttons, instead of in the header status area under **Update App**. It stays grouped with the profile controls and fits cleanly at 1366x768 @ 125% DPI in both modes.
- **Purple mode toggle:** the button is now a rich purple with crisp white text in both Hardware Mode and Emulator Mode, with a lighter purple on hover and a deeper purple when pressed.
- **Remembers your last mode:** the app reopens in whichever mode you last used, Hardware Mode or Emulator Mode, together with your last chosen emulator. The choice is saved in `emulator_mode.json` next to the app. If Emulator Mode was last used but the saved emulator folder no longer exists, the app opens the only emulator it can detect when there is exactly one; otherwise it starts in Hardware Mode and notes why in the log.
- **Smash Ball flames in Emulator Mode:** on the Smash Mods page, the background Smash Ball flames and glow now light up in Emulator Mode while your selected emulator is running. They also light up if the Smash heartbeat file on the emulator's SD card exists and keeps changing (Smash is running). They turn off when the emulator is closed and Smash is not running, and when you switch back to Hardware Mode while Smash is not running on your Switch.

## What's new in v2.0.0

- **Emulator Mode:** a new **Emulator Mode** button in the header lets you manage Smash mods for an emulator on this PC. Click **Hardware Mode** to go back to your real Switch. Everything in Hardware Mode works as before. (Since v2.0.1 the app reopens in the mode you last used.)
- **Emulator detection:** the first time you open Emulator Mode, the app looks for Ryujinx, Ryujinx-Nextendo, Citron, Citron-Nextendo, Eden, Yuzu and Sudachi, including portable installs. If it finds one, it uses it. If it finds several, you pick one. **Browse** lets you choose any `sdcard` or `sdmc` folder, and you can adjust the matching mod folder and the emulator program. Use the emulator name under **Launch Emulator**, or the Emulator tab in Settings, to switch emulators at any time.
- **Both emulator folders:** cosmetic mods, ARCropolis and Skyline plugins live in the emulator's virtual SD card (`sdcard` or `sdmc`). Skyline (`exefs/subsdk9` and `main.npdm`) and exefs patches live in the emulator's own Smash mod folder (`mods/contents/01006A800016E000` for Ryujinx, `load/01006A800016E000` for Yuzu, Eden, Citron and Sudachi). The app handles both for you, so the Gallery, thumbnails, auto-updates, Stage Mod Manager, Fighter Slots, Smash Music Tracks, Conflict Checker, ARCropolis workspaces and profiles all work in Emulator Mode. Each emulator keeps its own profiles, backups and cached lists.
- **Emulator page:** the Switch page becomes the **Emulator** page and **Push Updates to Switch** becomes **Apply Updates to Emulator**. Hardware-only controls such as Wi-Fi FTP, Safe Eject, SD Card Options, payloads and RCM tools are hidden, and so are Switch CFW items like Atmosphère, Hekate, sys-patch, ftpsrv, Horizon-OC and overlays. The page lists Skyline, ARCropolis, the Smash plugins and your exefs patches.
- **Emulator tools:**
  - **exefs Patches:** turn exefs patches in the emulator's Smash mod folder on or off.
  - **Shader Cache:** back up, clear or restore the Smash shader cache. Clearing asks first and saves a backup.
  - **Sync Switch ↔ Emulator:** copy cosmetic mods, ARCropolis workspaces or profiles between a Switch SD card and the emulator, in either direction. You see a preview and confirm before anything is copied. Nothing is deleted.
  - **Launch Emulator:** start your emulator from the header. If the emulator is already running, the app warns you before changing mod files.
- **Emulator compatibility warnings:** plugins made for real Switch hardware or Switch online play, such as PIA Manager, get an **Emulator Warning** badge. If Skyline was left in the SD folder's `atmosphere/contents/` path, the app points it out and can copy it into the emulator's exefs folder.
- **Emulator kits and Browse Mods:** the **Emulator Starter Kit** installs Skyline, ARCropolis, nro-hook, param-hook and imgui-smash. The **Emulator Smasher's Kit** adds Smashline and offers Training Modpack, HDR and Nextendo Network as options. **Browse Mods** shows emulator-friendly GitHub Smash mods next to the GameBanana rankings.
- **Nextendo Network:** in Hardware Mode, **Prelude for Nextendo Network** is an optional add-on in the Smasher Essentials Kit and in Browse Mods, with a link to the official Nextendo releases. In Emulator Mode, Ryujinx-Nextendo and Citron-Nextendo builds are detected automatically.

## What's new in v1.9.0

- **Multi-profile support:** a new **Active Profile** dropdown sits in the header right under the main action buttons, on the same dark gray panel style as the other utility controls. Everyone starts on the **Main** profile.
  - Each profile remembers your enabled and disabled Switch and Smash plugins, sysmodules, overlays and homebrew apps (including what lives in `skyline/plugins/temporarily disabled/`), your ARCropolis workspace and which cosmetic mods are on. The active profile updates itself whenever you scan, toggle a plugin or mod, or pick another ARCropolis workspace. Profiles are saved on this PC in `profiles.json`.
  - **New Profile** asks for a name and starts as a copy of your current setup, so nothing has to be pushed. Then toggle whatever should be different.
  - Picking another profile opens **Push Profile to Switch**, which lists every change: plugins and mods to enable or disable and the ARCropolis workspace switch. **Push Profile to Switch** applies them over your SD card or Wi-Fi FTP connection. **Cancel** keeps your current profile and changes nothing. If no Switch or SD card is connected, you can still review the changes.
  - **Manage** lets you rename or delete your own profiles. The Main profile is protected.
  - The Smash page shows the ARCropolis workspace tied to the active profile, and the Switch page shows that profile's plugin set.
- **Browse Mods:** the Popular Mods button and browser are now called **Browse Mods** everywhere in the app.
- **Per-stage thumbnails in Stage Mod Manager:** each stage slot now shows that stage's own picture, even inside a multi-stage mod pack such as Smash Wave V2. The app matches `stage_2_<stage>`, `stage_3_<stage>` and `stage_4_<stage>` in `ui/replace/stage/` and `ui/replace_patch/stage/`, plus preview images named for or kept with that stage, instead of reusing one mod-wide character render for every stage.
  - It uses the same thumbnail pipeline as the rest of the app: BNTX and NUTEXB decoding, `layout.arc` artwork, and the linked GameBanana or GitHub preview when a stage has no local art. Raw `stage/.../model/*.nutexb` textures and character renders are never used.
  - Thumbnails load in the background, and the preview viewer shows where each picture came from.
- **All music mods in Smash Music Tracks:** every installed music mod is listed, including mods that are turned off in the current ARCropolis workspace. Those tracks are dimmed and marked **Disabled**, so a workspace with mods turned off no longer looks empty.
- **Smash tool buttons:** **Fighter Slots (c00–c07+)**, **Stage Mod Manager**, **Smash Music Tracks** and **Wi-Fi Safe Mode** now have their own buttons on the Smash page utility bar. They only appear on the Smash page and wrap neatly on smaller screens.

## What's new in v1.8.10

- **Thumbnails for unsourced UI mods:** Smash mods with no GameBanana link that keep their artwork inside `ui/layout/.../layout.arc` now get a real thumbnail instead of the Smash ball. The app reads the layout archive (an uncompressed SARC) and picks the right picture from the combined `timg/__Combined.bntx`, which holds many textures, instead of only the first one:
  - Arena backgrounds (for example Forest Trees Arena): `online_buddy_bg_00` from `ui/layout/menu/online_buddy/online_buddy/layout.arc`.
  - Title wallpapers (for example Hexagon Title Wallpaper): the full-size `com_white32` from `ui/layout/menu/title/title/layout.arc`. Title mods that only change the logo, where that texture is shrunk to 4x4, fall back to the largest logo letter piece.
  - CSS / menu backgrounds: `select_bg_bg_00` from `select_bg`, then the character select background.
  - Loading icons: `loading_pic_01` from `ui/layout/system/loading/loading/layout.arc`.
  - Other UI layouts: the largest clean full-color texture, skipping masks, effects and tiny or flat images.
- **Font mod specimens:** Font mods that ship obfuscated `ui/font/*.bfotf` / `*.bfttf` files are decrypted in memory and shown as a specimen ("Aa", "Bb Cc 123", "Smash Ultimate") drawn in the mod's own font. Empty 0-byte font files are skipped.
- **Only as a fallback:** This runs only when the mod has no preview image and no loose UI picture, so existing thumbnails stay the same. Results-screen mods that only contain `stage/resultstage` 3D model textures stay excluded, as since 1.8.3. The work runs on the existing background thumbnail workers.
- **Viewer labels:** The preview viewer shows where these thumbnails came from: "Arena background (layout.arc)", "Title wallpaper (layout.arc)", "Menu background (layout.arc)", "Loading icon (layout.arc)", "UI layout artwork (layout.arc)" or "Font specimen (.bfotf)". The label is kept in the thumbnail cache. The thumbnail cache marker is now `v1810`, so thumbnails cached by earlier versions are checked once more.
- **One Update / Link Source button, same slot everywhere (NSM-25):** The Details view Update column and every Gallery card (and the mod menu) now use the same button with the same states:
  - **Update available:** a bright blue **Update** button that opens Push Updates to Switch for that mod.
  - **Already up to date:** when the check confirmed the mod is up to date and it has a source, the **Update** button is grayed out but still clickable. Clicking it opens an **Already up to date** prompt that names the mod and its current version, with **OK**, **Reinstall / Push Anyway** (opens Push Updates to Switch for that mod), **Open File Location** (when the mod folder is available locally), **Revert** (when a local backup exists for that mod) and **Change Source** (only for linked cosmetic mods; built-in essentials and plugins with hardcoded repos do not show it).
  - **No source linked:** unsourced cosmetic mods keep a clickable **Link Source** button in that same slot in both views. Once a source is linked, the button switches to the normal Update or grayed-out Update state.
  - **Edge cases:** mods that are not installed keep a bright **Install** button. Mods whose check failed, was offline, or has not run yet never claim to be up to date. Pushing still goes through the same Push Updates to Switch flow, so compatibility warnings stay in place.

## What's new in v1.8.9

- **Smoother scrolling while mods load:** Gallery cards are now built without reading from disk on the UI thread. Only thumbnails already in memory are drawn immediately; finding each mod's folder, reading the thumbnail cache and its metadata, scanning mod folders and decoding artwork all happen on low-priority background workers. Finished thumbnails and descriptions are swapped in together in small batches that run after input and rendering.
- **No more repeated source-file reads:** Working out a mod's source link used to re-read `sources_catalog.json`, `custom_sources.json` and `gamebanana_mods.json` from disk for every row, on every gallery refresh and background progress tick. These files are now parsed once and reused until they change.
- **Lighter gallery card building:** Cards are built in smaller slices at background priority, so scrolling and painting always go first. Switching pages, filters or Compact mode cancels any older build. Background preloading of the other views pauses while you scroll and while the visible gallery is still filling in.
- **Gallery no longer stalls after a list change:** Replacing the rows of an already-built gallery could leave only the first new card on screen. The cached view is now marked stale until the rebuild finishes, so every card fills in.
- **Smoother startup and background Smash loading:** Scans and the background preload of the other page run on low-priority threads. Streamed rows are applied in batches, and the filter tabs, summary and progress are refreshed once per batch instead of once per row. Log lines are written to disk in the background.
- **Dark panels in the utility section:** The `SD free` storage readout now sits on a dark gray rounded panel so it stays easy to read over the background artwork. The ARCropolis controls are grouped in a matching panel: the `ARCropolis:` label, the workspace dropdown, `+ New Workspace`, `Check Conflicts` and `Sync Metadata…`. All three buttons share the `+ New Workspace` color, and the group wraps cleanly on smaller or scaled displays.

## What's new in v1.8.8

- **Source label in the preview viewer for every thumbnail:** Clicking any thumbnail now shows a short label under the viewable image in the preview viewer, on the same subtle line under the title that 1.8.7 used for owner profile pictures:
  - Owner/author PFP fallback (GitHub owner, GameBanana submitter, GitLab group/user): "Profile picture of <owner>" (or "Owner profile picture" if the name is unavailable), unchanged from 1.8.7.
  - Embedded homebrew icon: "Embedded .nro icon".
  - Mod `preview.*` image: "Mod preview image".
  - Fighter character render (`chara_0`, `chara_1`, `chara_3`, `chara_4`, `chara_6` and other fighter UI renders): "Smash mod character render".
  - Stage preview (`stage_2`, `stage_0`, `stage_1`, `stage_3`, stage UI pictures): "Smash mod stage preview".
  - Other `ui/replace`, `ui/replace_patch` and `ui/layout` artwork (results screens, CSS, banners, arena backgrounds): "Smash mod UI artwork".
  - Any other local mod image: "Smash mod artwork".
  - GameBanana preview or media screenshot: "GameBanana preview".
  - GitHub README image: "GitHub README image".
  - `og:image` / `twitter:image` on GitLab, Codeberg or other sites: "Site preview image".
  - Site `apple-touch-icon` fallback: "Site icon".
  - Placeholder opened in the viewer: "Placeholder".
- **Gallery tiles unchanged:** "Owner PFP" under the gallery thumbnail tile still appears only for owner-PFP fallbacks, exactly as in 1.8.7.
- **Cached loads keep their label:** The viewer source label is remembered with the image in the in-memory thumbnail cache and saved in the persistent thumbnail cache metadata (`sourceLabel`). Local cached thumbnails can also derive it from the recorded source file. The thumbnail cache marker is now `v188`, so thumbnails cached by earlier versions refresh once and pick up their exact viewer label.

## What's new in v1.8.7

- **"Owner PFP" label under avatar thumbnails:** When a thumbnail comes from the 1.8.6 owner/author avatar fallback (GitHub owner, GameBanana submitter, or GitLab group/user), a small, subtle "Owner PFP" caption now appears directly under the thumbnail in the regular gallery, the compact gallery, and the Mod Menu header. It stays hidden for local `.nro` icons, mod `preview.*` / `ui/` artwork, GameBanana previews, GitHub README screenshots, site icons, and placeholders, and it is collapsed for those cards so their layout does not change. The caption also updates when an online thumbnail arrives asynchronously.
- **"Profile picture of <owner>" in the preview viewer:** Clicking an owner-PFP thumbnail opens the viewer with "Profile picture of <owner>" under the viewable image (for example "Profile picture of proferabg" for `proferabg/EdiZon-Overlay`, or the GameBanana submitter or GitLab group/user name). If the owner name is unavailable, it reads "Owner profile picture". The thumbnail tooltip also notes "Owner PFP".
- **Cached loads are labeled too:** The avatar's owner name is remembered with the in-memory online thumbnail cache and saved in the persistent thumbnail cache metadata (`ownerPfp` / `ownerName`). The thumbnail cache marker is now `v187`, so online thumbnails cached by 1.8.6 are refreshed once and avatar fallbacks pick up their label and owner name.
- **Faster, deeper Switch page cyber-line pulse:** The blue circuit lines on the Switch page background now pulse faster (about 1.6s per half-cycle instead of 2.4s) and fade out deeper at the trough (down to 0.08 instead of 0.35), so the pulse is more noticeable. The peak opacity is unchanged at 0.85.

## What's new in v1.8.6

- **Owner/author avatars as the final thumbnail fallback:** Linked items whose source has no usable artwork (for example EdiZon Overlay, an `.ovl` with no embedded `.nro` icon and a GitHub README that only has a downloads badge) no longer drop straight to the generic placeholder. After every higher-priority image has been tried, the gallery now uses the source owner's or author's avatar: the GitHub repository owner's avatar (`https://github.com/<owner>.png?size=256`, which needs no GitHub API call), or the GameBanana submitter's avatar (`_sHdAvatarUrl`, otherwise `_sAvatarUrl`). For other linked hosts, the page's `og:image` is treated as artwork, and the GitLab group/user avatar or the site's `apple-touch-icon` is the last layer before the placeholder.
- **Priority is unchanged above that layer:** A local `.nro` icon, a mod's own `preview.*` or `ui/` artwork, and real GameBanana preview images or GitHub README screenshots always win over an avatar. The avatar is only used when the online thumbnail would otherwise be the placeholder, and it is not added to the details picture gallery.
- **Refresh:** The thumbnail scorer marker is now `v186`. Failed online lookups were never cached, so previously blank linked items retry on the next gallery load and pick up the avatar fallback.

## What's new in v1.8.5

- **Atmosphère-bundled homebrew thumbnails:** Daybreak, Haze, and Reboot to Payload (and other Switch-page homebrew rows that map to a specific `.nro`) now show that app's own embedded `.nro` icon (`switch/daybreak.nro`, `switch/haze.nro`, `switch/reboot_to_payload.nro`, or `switch/<name>/<name>.nro`) instead of the shared Atmosphère banner. Loose `.nro` paths are now resolved on the local SD card, and the app icon is preferred over any cached or online parent-repo banner. The thumbnail scorer marker is now `v185`, so older cached thumbnails are re-scored.
- **Centered thumbnail cropping:** very wide images (such as the Atmosphère banner) and tall images are now center-cropped inside their thumbnail slot instead of being biased toward the top-left. This applies to the regular gallery, compact gallery, Mod Menu header, cache hits, async/online swaps, and the music player cover. The 1.8.4 transparent square slot for letterboxed 16:9 images is unchanged.
- **Faster startup:** the Smash page background artwork is decoded only on the first visit to the Smash page, and the Smash ball flame mask is built lazily on the first flame frame instead of during window construction. The new Switch-page blue-line overlay is also prepared after the first frame on a background thread.
- **Pulsing cyber blue lines on the Switch page:** the bright blue circuit lines of the Switch page background are isolated into a separate overlay (the left Joy-Con body is excluded) and pulse with a smooth sine opacity animation at the Smash glow's 0.85 layer level, brighter than the base artwork. The pulse runs only while the Switch page is visible and stops on the Smash page or when minimized.

## What's new in v1.8.4

- **No more blue bars around non-square thumbnails:** Gallery cards (Regular 104 and Compact 72) and the Mod Menu header (96) letterbox 16:9 and other wide images inside a fixed square slot, and that slot was painted with a blue gradient plus a blue-gray border, which showed as blue bars above and below the picture. Whenever a real thumbnail is shown (direct load, memory-cache hit, disk-cache hit, online cache, or a background/online image swapped in later), the square slot's background and border are now transparent, so the bars are invisible. The slot keeps its fixed square size, so card alignment and instant page switching are unchanged. Placeholder tiles (Smash ball, replacement, hammer) keep their normal styled background and border, and the hover preview eye overlay now hugs the letterboxed image instead of darkening the empty bars.

## What's new in v1.8.3

- **Gallery thumbnails no longer show raw stage textures:** Stage and results-screen mods that ship only 3D model textures (for example Vaporwave Results 2, Night Results screen, Dark Final Destination, and Ice Blue Yoshi's Island, whose files live under `stage/<name>/.../model/*.nutexb`) were picking one of those UV-mapped color textures as the thumbnail. Those raw `stage/` model, skydome, and effect textures are no longer thumbnail candidates. The gallery now uses the mod's own preview image (`preview.*`, `info.toml` preview) or its official UI stage picture (`stage_2`, `stage_0`, and similar) when one exists, as with Sakura Smashville; otherwise it shows the linked GameBanana preview, or the clean placeholder when the mod is not linked.
- **Old cached thumbnails refresh automatically:** The thumbnail scorer version is now `v183`, so previously cached offline/unsourced thumbnails are re-scored on the next gallery load instead of keeping the old raw-texture picture.

## What's new in v1.8.2

- **One update pop-up at a time:** The 30-minute idle app-update check no longer stacks a new "App Update Available" window on every tick. If the same version is already showing, later checks leave that single pop-up alone. If a newer version appears while an older update pop-up is open, the older pop-up is closed automatically and only the latest one stays open. Closing it this way does not mark the old version as dismissed. Startup and auto-update fallback pop-ups use the same single-window rule.

## What's new in v1.8.1

- **Filter button toggle-to-deselect:** Clicking the currently selected category filter pill (such as **Stages & Audio**, **Cosmetic Mods**, or **Moveset & Gameplay**) on either the Smash Mods or Switch Mods page now deselects it and resets the filter back to **All** immediately.
- **Smash ball flames strictly gated to active heartbeat:** Fixed a bug where the Smash ball flames animation could play while the Smash heartbeat readout showed **unknown** or **safe**; the animation now runs only when the Smash heartbeat is explicitly confirmed active on the visible Smash Mods page.
- **Contextual prominence thumbnail scoring:** Replaced blind first-match texture selection with a unified tiered prominence scorer (`ThumbProminenceScorerV181`) for both Regular and Compact gallery views. Automatically infers mod archetype (Stage, Arena Background, CSS / Roster, Font, Title / Menu UI, Fighter), rejects technical maps (`_nor`, `_prm`, `_msk`, etc.), tiny UI widgets/cursors, and raw font glyph atlases, and ranks official UI replacements (`stage_2`, `arena_bg`, large `chara_select` backdrops) above incidental textures — automatically re-scoring pre-`v1.8.1` unsourced/offline thumbnails while keeping online GameBanana thumbnails cached.
- **Truly instant page switching & compact toggling:** Added a slot-fingerprint fast path that skips gallery reconciliation on unchanged switches, keeps already-built inactive cached gallery slots warm with `Visibility.Hidden` (eliminating WPF's full `Measure`/`Arrange` stall on `Collapsed -> Visible`), defers `ScrollChanged` thumbnail sweeps off the click frame, caches compact `DataGridRow` styles, and moves `ui_prefs.json` disk writes off the UI thread.
- **Category header action buttons in Gallery views:** Added the same **Enable All**, **Disable All**, **Link Unlinked (N)**, and **Uninstall All** action buttons from the Details view onto collapsible category headers in both Regular and Compact gallery views, with click isolation so clicking a button never collapses the category.

## What's new in v1.8.0

- **Instant 0ms gallery view and page switching:** Replaced the single shared gallery `WrapPanel` with 4 cached `ScrollViewer` + `WrapPanel` containers (Switch/Smash × Regular/Compact) toggled via `Visibility`, preserving scroll position and eliminating visual-tree rebuild stalls.
- **Off-UI-thread 2-worker background texture decode queue:** First-time `.bntx`, `.nutexb`, and `.nro` thumbnail decodes now run on a bounded 2-thread background worker pool with key deduplication and frozen bitmap UI-thread marshaling, while already-cached thumbnails remain instant.
- **Deeper texture & stage preview support:** Added pure C# `BC4`, `BC5`, and `BC6H` (HDR tone-mapped) texture block decoders for both `.bntx` and `.nutexb`, plus `ui_stage_db.prcxml` parsing to map custom stage mods directly to their `stage_2`/`stage_3` preview images.
- **Milestone polish:** Unified the `SwitchUpdater.ovl` / HUD companion version checker against `twoonymice/SwitchUpdaterOverlay` (`version.json`) and added a one-click **Export Diagnostics Bundle…** button in **Help → Feedback** that creates a sanitized `.zip` with passwords, tokens, FTP credentials, private IPs, and Windows usernames strictly scrubbed.
- **Smash Bros–style flames inside the Smash ball:** While the Smash heartbeat is shown active on the Smash Mods page, rising crimson, Final Smash orange, gold, and white-hot flames with drifting ember sparks animate inside the 4 Smash ball pieces. The cross gaps stay fully transparent, and the animation stops as soon as the heartbeat is inactive, the Switch is disconnected, the window is hidden, or the Switch Mods page is shown.
- **Zero-warning, leaner build:** Removed all 47 remaining legacy `SelfTestV130`–`SelfTestV17136` files (~1.7 MB of dead code) and fixed all remaining compiler warnings for a clean 0-warning build and a leaner executable.

## What's new in v1.7.136

- Expanded gallery thumbnail discovery for both regular and compact views:
  - Pure C# `.nutexb` texture decoder (Tegra X1 block-linear & linear RGBA8, BGRA8, BC1, BC3, and BC7) alongside `.bntx`.
  - Deeper stage and UI mod discovery: scans `ui/replace_patch/`, `ui/layout/`, `prebuilt;/`, `stream;/`, and `romfs/` packaging roots, falls back to stage model diffuse/albedo textures (skipping normal/PRM/mask maps) when a stage mod has no `ui/replace/stage/` preview, and checks mod preview/screenshot subfolders.
  - Switch homebrew `.nro` embedded ASET icon extraction for the Switch Mods page.
- Performance and cleanup:
  - Eliminated synchronous disk JSON/PNG checks on in-memory thumbnail cache hits during view and page switching, froze per-card/thumbnail WPF brushes, fixed O(n^2) gallery card selection deduplication, and extended local mod-folder lookup caching.
  - Halved the Windows self-test suite (97 -> 46 high-signal checks) and removed 133 retired/unreferenced historical `SelfTestV17*.cs` files (~5 MB of dead code) for faster builds and a leaner binary.

## What's new in v1.7.135

- Removed the category placeholder thumbnails (stage, UI/menu,
  arena, roster, etc.): a mod with no picture now shows only
  the Smash ball on the Smash page or the hammer-and-ruler
  elsewhere. Real artwork from the mod's own ui/ folder is
  still used whenever it exists.
- Loading a page now shows a progress bar in every view
  (details/plain included, not just gallery panels), and
  panel/preload batches are larger with session-length
  thumbnail-category caches, so page and view switches
  populate faster without re-walking mod folders.

## What's new in v1.7.134

- Switching list views or pages no longer stalls: the switch
  paints immediately (first gallery panel, buttons included),
  remaining panels populate one by one in time-sliced batches
  with a progress bar, and preload scheduling no longer runs
  synchronously inside the switch.
- Background panel loading is much faster: batches instead of
  one panel per turn with gaps, no pause while a scan runs
  (smaller batches instead), O(n) scheduling/ordering instead
  of per-row scans, cached mod-folder lookups, and duplicate
  description fetches removed -- so the regular gallery view
  is actually preloaded when you switch to it.

## What's new in v1.7.133

- Thumbnail cache stores are now synchronous (cache-miss
  only, picture capped at 512px) and verified readable
  immediately after storing, with any failure recorded
  instead of swallowed -- the async store could silently
  never land, leaving unsourced thumbnails uncached.

## What's new in v1.7.132

- Thumbnail cache store now writes both the normalized and
  legacy cache keys, on a dedicated thread with the cache
  directory captured at queue time, so an unsourced mod's
  thumbnail reliably lands in the marked cache (kind
  sidecar included) instead of occasionally never storing.

## What's new in v1.7.131

- Thumbnail cache store writes its kind sidecar before the picture lands, so a cache hit always knows offline/unsourced/online (check 91 race fix).

## What's new in v1.7.130

- Full merge of the Browse Mods / Popular Homebrew button
  groups: every menu -- Browse Mods (Switch), Browse Mods
  (Smash) and Popular Homebrew -- now shows the same buttons:
  All Homebrew, Essentials, Tools, Emulators, Media, Games &
  Ports, Most Starred (All-Time), Hot / Trending (Recently
  Active), Hot / Trending, Popular (Month), All-Time Popular,
  Most Liked, Most Downloaded, Recently Updated and Newest.
  Content follows the button, not the menu: homebrew
  categories show the curated homebrew catalog, GitHub
  rankings show live GitHub results and GameBanana rankings
  show live Smash results, and installs always use the right
  pipeline for that list (Smash rankings install as Smash
  mods even from the Switch/Homebrew menu, and vice versa).
  Recently Updated follows the page the menu was opened from.
- Gallery thumbnails no longer reload when switching pages
  (or views): finished thumbnails are kept in an in-memory
  cache keyed by mod and source URL on top of the persistent
  marked disk cache, panels check memory -> disk -> online
  cache before ever walking the mod folder or fetching from
  the internet, a rebuilt panel keeps its previous thumbnail,
  and cache keys are normalized so enabled/disabled folder,
  SD drive letter or FTP-vs-SD no longer miss the cache.

## What's new in v1.7.129

- Browse Mods and Popular Homebrew are now a same-window toggle:
  the Homebrew button swaps the window to Homebrew (no window
  closes), and inside Homebrew there is no Homebrew button -- a
  Browse Mods button in the same utilities-section design swaps
  back to the Browse Mods page you came from.
- Gallery thumbnails are cached persistently, marked by where
  they came from (offline / unsourced / online). Future sessions
  load the marked cache first -- choosing offline vs unsourced
  vs online by the mod's current source state -- instead of
  walking mod folders or fetching from the internet again.
  Local entries invalidate when their source file changes;
  online entries expire after 30 days. Decoded thumbnails are
  also shared in memory across full/compact/menu, so panels
  and viewable mods load faster overall.

## What's new in v1.7.128

- Background list-view processing now follows a strict priority:
  the current page first -- its current view, then compact
  gallery, then regular gallery, then the details list -- and
  only then the same order on the other page. Switching page or
  view re-prioritizes work already queued, and the background
  loading % steps follow the same order.
- Fixed other-page views not actually being prepared: panels
  built from still-loading rows went stale when source
  resolution landed, but still counted toward the background
  %, so it reached 100 and every panel rebuilt one by one
  after switching pages. Only fresh panels count now, panel
  preparation starts as background rows stream in, and stale
  panels are rebuilt in the background before the % completes.

## What's new in v1.7.127

- Unsourced stage / result-screen / arena-background (and other)
  mods now use the high-res main-subject picture from their own
  `ui/` folder (e.g. `ui/replace/stage/stage_2/*.bntx`) as the
  thumbnail in both gallery views, instead of the labeled
  placeholder. `.nutexb`-only art still cannot be decoded.
- Sync ARCropolis Metadata now also applies to unsourced mods:
  it is in the ☰ mod menu, the details-list row menu, and the
  Details-button dialog, writing local info.toml / preview.webp
  (preview from the mod's own ui/ artwork when available).
- Single-clicking a gallery panel selects it and it stays
  highlighted like details-list selection.

## What's new in v1.7.126

- The background page loading % (e.g. "Smash Mods: 42%" in the
  toolbar) now includes loading the gallery panels: list scan and
  source lookups first, then compact gallery panels, then regular
  gallery panels, then the details list last -- unless you are
  already on the details view, where that step is skipped. The %
  only reaches 100 when the panels are actually built, so switching
  pages/views does not restart panel loading.
- Background loading leaves more headroom for other tasks: fewer
  parallel source lookups, panels build one at a time at background
  priority with a short idle gap, and panel preloading pauses while
  foreground work (scan/busy/write) is running.
- Disabled mods in the details list fade like gallery panels: the
  mod content greys out but the buttons stay normal and unfaded.

## What's new in v1.7.125

- Build fix: gallery self-test count check (CS0019).

## What's new in v1.7.124

- Self-test fix: gallery menu check no longer assumes the menu window
  is discoverable through the application window list.

## What's new in v1.7.123

- Compact gallery panels stay 254px wide (so a 5th panel fits).
  Open File Location moved from the gallery bottom button group into
  the details/menu actions, so the full bottom set fits on one row
  with the browser icon rightmost, aligned under the top-right menu
  button.

## What's new in v1.7.122

- Unlinked non-fighter / non-stage mods (arena backgrounds, title
  wallpapers, menu/UI, spirits, items...) now use the real artwork from
  inside the mod -- the highest-resolution image under its `ui/` folder
  (.bntx decoded, png/jpg used directly, packaging roots included) --
  as the gallery/menu thumbnail instead of the labeled placeholder.
  The placeholder only remains when the mod ships no decodable `ui/`
  image (.nutexb-only mods included).
- Build fix (CS0136 in the gallery preload).

## What's new in v1.7.121

- Clicking a placeholder thumbnail now shows the placeholder image in
  the picture viewer instead of a blank image.
- HUD / auto-updater / overlay mods use the same Smash-ball placeholder
  as the other mods (no separate UI/Menu placeholder).

## What's new in v1.7.120

- Double-clicking a gallery panel opens its details mod menu.
- Gallery bottom button group now includes an open-file-location
  icon, with the browser icon as the rightmost option.

## What's new in v1.7.119

- All currently cached listed mods now background-load every list-view
  position (gallery full and compact, both pages), so switching between
  Gallery / Details / plain list, toggling Compact, or switching pages
  no longer waits for panels to populate one by one.
- Gallery panels now hover-highlight exactly like details-view rows
  (same translucent light-blue wash and accent border).

## What's new in v1.7.118

- **Gallery categories collapsible**: clicking a gallery category header collapses/expands it exactly like the details list (shared state, chevron flips); collapsed panels return instantly on expand.
- **Mods stay put**: fixed gallery panels disappearing at random — a momentarily empty list view during refresh no longer wipes the gallery, and repopulated rows refresh the gallery again.

## What's new in v1.7.117

- A small hidden surprise, easier to trigger.
- While the Smash Ball glows, the background ball itself is brighter (70% opacity); it stays off until triggered or the heartbeat reads green.

## What's new in v1.7.116

- **Compact gallery panels narrowed by 18px** (272px → 254px, from the right edge): with the full button set (Update / Disable / Revert / Uninstall + browser icon) the top-right ☰ button's right edge now aligns with the browser icon's right edge. The narrower width applies to every compact panel, including ones without the complete set of buttons.
- **Page-switcher text much bolder**: the "Switch to Smash Mods" / "Switch to Switch Mods" label is now Black weight, with the button padding trimmed by the measured width gain so nothing else moves.

## What's new in v1.7.115

- Gallery self-test pacing fixed for the gallery-default startup (one-by-one append unchanged).

## What's new in v1.7.114

- Build fix only; no feature changes from v1.7.113.

## What's new in v1.7.113

- **Popular Homebrew**: a royal-blue **Homebrew** button along the top of the Browse Mods menu opens a homebrew version of the menu — a curated catalog of popular homebrew apps (Essentials, Tools, Emulators, Media, Games & Ports) from GitHub / hb-appstore, installed to `switch/` on the SD card through the same install flow as Browse Mods (Switch).

## What's new in v1.7.112

- **Tighter category spacing**: less separation between the search bar and the top category header in both list and gallery views.

## What's new in v1.7.111

- **Gallery view by default, view remembered**: the app now opens in Gallery view on first launch. After that it remembers your last used List View — Gallery, Details, or neither (plain list) — as well as the Compact toggle, across launches.
- **Gallery category headers** are now blue tinted exactly like the details list headers (same translucent light-blue glass, chevron, title and count).

## What's new in v1.7.110

- **Gallery stays loaded across page switches**: gallery cards are cached per page like the details list, so switching to the other page and back reuses the already-built panels (thumbnails and descriptions intact) instead of reloading them one by one. Panels also default to their offline/local version — local thumbnail or replacement icon and local install/status text — until the online source picture/description is fetched, instead of showing a loading placeholder.

## What's new in v1.7.109

- **No-source mods show what they replace**: gallery and mod-menu thumbnails for Smash mods without a linked source (and without a local preview) now show a labeled icon of the main thing the mod replaces — Arena Background, Roster Icons (full-roster stock-icon sets), Title Wallpaper, Character/Stage Select, Stage, Music, Sound Effects, Voice, Effects, Items, Spirits, Mii, Movies, Camera, Plugin/Code, Fonts/Text, UI/Menu, or Gameplay Params — detected from the mod's own files first, then its name, expanding the way stage thumbnails already showed the stage. Fighter mods and mods with a source are unchanged.

## What's new in v1.7.108

- **Thumbnail clicks open the picture viewer**: clicking a mod thumbnail in gallery view — or the header thumbnail inside the mod menu — now always opens the picture viewer/gallery, never the details mod menu (that stays on the ☰ button). Mods with a linked source load their source images into the viewer; mods without one show their thumbnail enlarged.

## What's new in v1.7.107

- **Wide gallery thumbnails fit inside the square box**: correcting v1.7.102 — the thumbnail boundary no longer widens. The box stays the same square size (104px, 72px in Compact) and a wide image is letterboxed/fit centered inside it, showing up to a 16:9 frame (wider images center-crop to that frame). Square/tall images are unchanged.

## What's new in v1.7.106

- **Smash Ball gaps stay transparent**: the white whole-ball glow now covers only the ball pieces — the cross gaps between them are 100% transparent (clipped out and masked by the ball art itself).

- **Bolder page-switcher text**: the "Switch to Smash Mods" / "Switch to Switch Mods" label is now bold. The button's horizontal padding trims by exactly the measured bold width gain, so the button's total width and the size/position of everything beside it are unchanged.

## What's new in v1.7.105

- A small hidden surprise.

## What's new in v1.7.104

- Version bump only; no feature changes from v1.7.103.

## What's new in v1.7.103

- Build fix only: removed stale self-test files that referenced renamed helpers and broke compilation. No feature changes; gallery thumbnails, Smash Ball glow, and all v1.7.100-v1.7.102 behavior are unchanged, and the full self-test suite (checks 1-69) is preserved in the newest test file.

## What's new in v1.7.102

- **Gallery thumbnails centered, wider images supported**: mod thumbnails in gallery view no longer bias toward the left when the image isn't square. Images are centered by default and the thumbnail box widens with the image aspect up to 16:9 (wider images center-crop symmetrically); square/tall images keep the square box.

## What's new in v1.7.101

- **Whole Smash Ball glows white while active**: the regular glow rings around the header Smash Ball are back to green while the heartbeat/connection is active and red while inactive, and now the whole Smash Ball itself glows white at 85% opacity (pulsing, clipped to the ball) while active. While inactive there is no white glow, just the red rings.

## What's new in v1.7.100

- **Smash Ball glow is white while active**: the header Smash Ball glow is now white at 85% opacity while the heartbeat/connection is active (instead of green); it stays red while inactive/disconnected.
- **Gallery panels no longer restart while loading**: gallery view is now append-only during scan/streaming — panels already shown stay put (thumbnails included), new mods append one by one, and only a mod whose info actually changed rebuilds its own panel. Previously each list update restarted the one-by-one panel count from the beginning.

## What's new in v1.7.99

- **List View buttons are exclusive**: a **List View:** label now sits before **Gallery**, and only one of **Gallery** / **Details** can be toggled on at a time — turning one on turns the other off (turning the active one off gives the plain list). Previously both could show as enabled and Details appeared to do nothing while gallery panels were showing.
- **Bigger page-switcher arrow**: the arrow on the Switch/Smash page switcher button is now a large, thick drawn arrow that fits the button (same height as before, no other size changes).
- **Search bar / filter dropdown opacity halved**: their backgrounds are 50% more transparent so the page art shows through; text stays full strength.

## What's new in v1.7.98

- **Update check before loading mods**: at startup the app now checks for an app update immediately and holds mod loading/scan for up to 5 seconds. If an update is found and **Auto-update on start** is on, it downloads, installs and restarts before any mods load. If nothing is found within 5 seconds (or the check fails, or you use the update popup instead), startup resumes and mods load as usual.

## What's new in v1.7.97

- **Compact now shrinks gallery panels too**: with **Compact** on, gallery panels are smaller (thumbnail, text and buttons included) so more fit on screen. Compact's regular-list tightening (tighter rows, smaller text) is unchanged, and toggling it applies immediately in either view.
- New **Details** toggle next to **Gallery**: shows or hides the extra detail columns in regular list view (**Update Type**, **Online Risk / Wi-Fi Safe**, **Conflicts** on the Smash page, **Compatibility**), with a checkmark when on. On by default and remembered.

## What's new in v1.7.96

- **Smash ball placeholder transparency**: the cross gaps are now 100% transparent and the rest of the ball is 40% transparent.
- **Gallery panels load one by one** like the regular list — first panel immediately, the rest streaming in individually with minimal delay.

## What's new in v1.7.95

- **Update mismatch auto-retry**: if the downloaded exe's version doesn't match the release (stale asset list/CDN serving the previous version), the app now re-fetches the latest release and its assets fresh (cache-busted) and retries staging once before reporting failure, with a clearer error if it still mismatches.
- Header tweak: the **top-right details** (connection status, heartbeat, firmware/SSBU/app-version badges, Update App) now stretch further right, ending just before the Credits column instead of leaving a wider gap.

## What's new in v1.7.94

- **Real Smash ball placeholder**: Smash mods without a thumbnail now show the actual Smash ball image (cropped from the Smash page art), greyed and faded, instead of the drawn vector ball.

## What's new in v1.7.93

- **Gallery view no longer stalls startup**: panels now build incrementally (first chunk immediately, the rest in the background between other work), description/thumbnail fetching is capped instead of firing for every mod at once, and **thumbnails load last, viewport-first** — only cards on screen fetch theirs, nearest first, with more loading lazily as you scroll.

## What's new in v1.7.92

- **Auto-update restart-loop fixed**: if the exe swap was blocked (locked or not writable), the old version silently relaunched and auto-update retried on every launch. Now the downloaded exe's version is verified against the release before swapping, the swap retries longer and falls back to renaming the old exe out of the way (with an error log in %TEMP% if it still fails), and auto-update will not retry the same version more than once in 24 hours — it shows the update popup for a manual install instead.

## What's new in v1.7.91

- **Auto-update now goes straight to the latest in one restart**: it re-checks for the newest release right before downloading (and again after), so if a newer version was published while the app was starting or busy, it installs that one directly instead of restarting into an intermediate version and then updating again.

## What's new in v1.7.90

- Header tweak: the **title, page icon, page switcher and How to Connect** buttons at the top left were moved up slightly too far — eased back down a touch so they sit level with the connection status.

## What's new in v1.7.89

- **Lists loading fixed in gallery view**: with gallery view left on, launching and connecting left the list stuck on "Loading mods…" / "No mods to show." even though the scan found everything — the gallery panels were never rebuilt when scan results landed. They now populate as mods stream in and when the scan finishes; toggling between gallery and table keeps both in sync.

## What's new in v1.7.88

- Gallery view toggle: the **4-squares icon is now centered** (it was shifted down and to the right) and about **20% smaller**.

## What's new in v1.7.87

- **Empty states fixed in gallery view**: if gallery view was on, launching showed only "No mods to show." — the disconnected screen (Get Started / How to Connect / RCM injector) and the connected-but-no-mods screen (giant Install Starter Essentials Kit + Start from Unmodded) were hidden behind the gallery. Those empty states now always show regardless of gallery view; gallery view returns automatically once mods are present. Loading and filtered-out lists also get their own distinct messages ("Loading mods…" / "No mods match your search/filter.").

## What's new in v1.7.86

- **Install menu thumbnail gallery**: in the install dialog (from a link or Browse Mods), clicking the thumbnail now opens the full **image gallery** like Details — GameBanana preview images, or GitHub README images for GitHub installs — with a picture-count badge on the thumbnail when there is more than one image.
- **Slot conflict notice while installing**: if an enabled installed mod already uses the fighter slot you are installing into, an **orange warning naming the conflicting mod** appears next to that slot, with a **Fighter Slots…** button that opens the Fighter Slots manager pre-selected to that fighter. Changing the target slot re-checks instantly. (Needs the SD card connected locally so installed slots can be scanned.)

## What's new in v1.7.85

- Smash mods without a thumbnail now show a **grey faded Smash ball** placeholder (circle + cross) instead of the hammer-and-ruler; Switch / non-Smash mods keep the hammer-and-ruler. Applies in gallery view, the ☰ mod menu, Fighter Slots, Stage Mods and Smash music rows.

## What's new in v1.7.84

- **Button colors carry over**: gallery panels and the **☰** mod menu now use the same colored buttons as the main list — blue Update (when an update is available), orange Link Source and Revert, red Uninstall, green Enable / pink Disable, amber Inspect Conflicts, blue Details-style actions.
- The **☰** button moved to the **top-right of each gallery panel** (same as Fighter Slots cards).
- **Thumbnails fixed for non-fighter mods**: when a mod has no local preview image, the gallery/menu thumbnail now lazy-loads the first picture from its linked source — the same images the details gallery shows when clicked — caches it, and swaps it into the panel when it arrives.

## What's new in v1.7.83

- Smash Ball glow: the **inner side is 15% thicker/brighter** (a brighter inner accent ring occupying the inner 57.5% of the ring, both red and green); its inner edge still traces the ball and never covers it, and the fuzzy outer edge is unchanged.
- Header top-left (title, page icon, page switcher, How to Connect) moved up another 5px.

## What's new in v1.7.82

- **Auto-update on start** tick box next to **Update App**, **on by default** (including existing installs, until unticked; remembered in `ui_prefs.json`). When ticked, a newer app version found at startup downloads and installs automatically — waiting for any scan/write to finish first — then swaps the exe and relaunches, with no popup. If it can't install, it falls back to the update popup and logs why, never silently. Untick it to get the popup instead.
- Gallery view toggle now uses a true **4-squares** icon (2×2 grid) instead of the ▦ glyph, with a checkmark when gallery view is on.

## What's new in v1.7.81

- App-version status now refreshes from every check: Update App / Check Again and the startup check update the header badge and Update App button just like Utilities → Check for Updates (previously only the dialog itself updated).
- New automatic silent app-update check after 30 minutes of inactivity (timer resets on mouse/keyboard use; popup still respects "Don't show for this version").

## What's new in v1.7.80

- **Fighter Slots**: Enable/Disable and **Swap…** swapped places, and each mod card gets a **☰** button (top-right) opening a mod menu with fetched details, a gallery when a source is linked (or **Link a Source** when none is), and all the main-list actions (Update, Uninstall, Revert, Link/Change Source, etc.).
- **Gallery view** for the main list: a **▦ Gallery** toggle next to **Compact** (checkmark when on, remembered) showing medium panels with a thumbnail on the left (click for gallery), key info, a short description, and the same actions; anything not shown is in the **More Info** tab of the ☰ menu.
- Disabled mods now grey out in both list and gallery view (buttons stay clickable), and mods without a thumbnail show a grey faded hammer-and-ruler placeholder.

## What's new in v1.7.79

- Header top-left (title, icon, page switcher, How to Connect) moved up to align with the bullet connection status to their right.
- Smash Ball glow (red/green) is 15% thicker; its inner edge still traces the ball.

## What's new in v1.7.78

- Removed the duplicate **Fix SD Archive Bits** button from the utility toolbar; it remains in the **SD Card Options** menu under Eject.
- Smash Ball glow (red/green) is 10% thicker; its inner edge still traces the ball.

## What's new in v1.7.77

- Fixed Details buttons appearing to do nothing (notably in Push Updates): details windows were owned by the main window and could open behind the Push dialog. Every Details button (main list, Push Updates, Browse Mods, both Essentials kits) now opens its window in front of the dialog you clicked it in, immediately with a loading state; load failures and GitHub rate limits are shown inside the dialog, and any failure to open is reported instead of silently ignored.

## What's new in v1.7.76

- Starter and Smasher Essentials kits: each category (Recommended and Optional) now has a **Check All** option, and all Recommended items are checked by default.
- The kit SD-card mismatch warning now asks you to make sure it is your Switch's SD card, with a blue **"This is my Switch's SD card"** button that collapses it to a green "Marked as Switch SD card" message.

## What's new in v1.7.75

- Smash Ball glow shifted slightly right again, with a more faded/fuzzier outer edge (larger blur, slightly lower opacity); inner edge still traces the ball.

## What's new in v1.7.74

- Fixed Switch firmware / SSBU version badges stuck on "Not detected" with an SD card connected: detected versions were applied before the app left its disconnected state, so they were discarded. Badges (and the Smash heartbeat readout) now update on reconnect/scan.

## What's new in v1.7.73

- App version is back next to the Update App button as a badge, highlighted green when up to date and orange when an update is available (neutral until the check resolves), like the firmware and SSBU version badges.

## What's new in v1.7.72

- The per-mod Revert button in the main list is now clearly orange.
- The Smash heartbeat status in the header wraps instead of ever being cut off, whatever it reads.
- Header statuses show fuller information again: Smash heartbeat, Switch firmware, SSBU version, last checked, last pinged, sources, app version and last scanned (with item count) — wrapping, never cut off.
- Embedded offline extraction now also embeds its System.Memory/Buffers/Unsafe dependencies, so .rar extraction works with no installs or downloads.

## What's new in v1.7.71

- Archive extraction is now fully offline and lighter: SharpCompress (MIT, pure C#) is embedded in the exe, so .rar/.7z/.tar/.gz/.bz2/.xz extract with no installs and no downloads. Installed 7-Zip is still used as a fallback if present.

## What's new in v1.7.70

- Smash Ball glow nudged slightly right and made 25% thicker.
- RAR (and .7z/.tar) extraction fixed everywhere: if 7-Zip isn't installed, the app downloads a portable full 7-Zip into its tools cache automatically — no "install 7-Zip" dead end in Browse Mods, install-from-link/file, drag-drop, Push Updates, kits, firmware, or payloads.

## What's new in v1.7.69

- Starter Essentials and Smasher Essentials Kit menus warn when a detected SD card is not the app's current connection SD card (including the Wi-Fi FTP case).
- Kit menu rows have the open-in-browser icon and Details button, like Push Updates.
- Removed the separate Ultimate Latency entry: SSBU Online Deluxe is now "SSBU Online Deluxe (Delay Mod bundle)" in Optional add-ons, since it includes the latency/delay controls (remove the old latency slider plugin).

## What's new in v1.7.68

- Closing Browse Mods details no longer minimizes the app.
- Header details stretch across their column (no left gap) with clearance from Credits.

## What's new in v1.7.67

- Smash Ball background glow: closed the tiny gap on the left of the ball.

## What's new in v1.7.66

- Browse Mods details main image loads full resolution by default (gallery switches too); thumbnail shows first while it loads.
- Top-right header details wrap onto as many lines as needed instead of being cut off.

## What's new in v1.7.65

- Smash Ball background glow (red/green) now traces the outside of the ball instead of covering its edge.

## What's new in v1.7.64

- Image viewer: clicking anywhere off the image in the app dismisses it.

## What's new in v1.7.63

- Browse Mods details and thumbnail viewer support multiple images (arrows, counter, thumbnail strip, arrow keys) when the source provides them.

## What's new in v1.7.62

- Browse Mods entries have a Details button: thumbnail on the left, stats and full description (fetched live from GameBanana/GitHub) on the right, with Install and Open page.

## What's new in v1.7.61

- Browse Mods / install from link or file now open .7z/.rar without 7-Zip installed (shared extractor: tar, then 7-Zip, then a downloaded 7zr helper).

## What's new in v1.7.60

- Browse Mods button sits immediately after Check Smash Updates on the Smash Mods page, matching the Switch page.

## What's new in v1.7.59

- Header connection label in normal layout flow above detail rows (no overlay, no overlap).

## What's new in v1.7.58

- Header details no longer overlap the connection label.

## What's new in v1.7.57

- Startup popup when a newer app version is available (Update Now / Later / Don't show for this version), so you don't have to remember the Update App button.

## What's new in v1.7.56

- Top-right header details shortened (Heartbeat/FW/Checked/Sources), tighter gap under top line, wider caps so labels don't ellipsize.

## What's new in v1.7.55

- Update checks bypass HTTP cache (stale latest-release redirect could hide new versions).

## What's new in v1.7.54

- Update App dialog has a Check Again button.

## What's new in v1.7.53

- Top-right header statuses use a fixed two-row layout — no more clipped lines; header height stays stable as statuses update.

## What's new in v1.7.52

- Green status line moved up into the SD Card Options row; Last Checked / Sources / Scanned restored top-right in compact form; header shorter.

## What's new in v1.7.51

- Header no longer grows seconds after launch: redundant top-right statuses (Last Checked/Pinged, Sources, App version, Scanned) removed, info panel height capped, progress/log line aligned with SD Card Options button.

## What's new in v1.7.50

- Header more compact; Offline Push / Start from Unmodded stack top-aligned with the eject button.

## What's new in v1.7.49

- Format dialog has a removable-drive picker: manage/format other SD cards the app doesn't detect as a modded Switch, with stronger non-Switch warnings. Wi-Fi shows a banner instead of blocking when a local drive exists.
- Open SD Card offers a removable-drive picker when no Switch is detected; button grays only when neither Switch nor removable drive is present.

## What's new in v1.7.48

- Open SD Card button (and SD Card Options menu item) grayed out when no Switch/SD card is detected.

## What's new in v1.7.47

- Header compacted back toward its previous height (slimmer SD Card Options button).

## What's new in v1.7.46

- Connected-but-no-mods empty state (giant Install Starter Essentials Kit + Start from Unmodded) is separate from the disconnected state (Get Started / How to Connect / RCM).
- Eject button keeps its original size; SD Card Options is a normal button under it without resizing other header buttons.

## What's new in v1.7.45

- SwitchUpdater overlay + HUD moved to twoonymice/SwitchUpdaterOverlay and version independently; app releases no longer prompt overlay updates.

## What's new in v1.7.44

- SD format now chains Windows format → PowerShell Format-Volume → Ridgecrop fat32format (downloaded on demand), so FAT32 works on cards over 32 GB.

## What's new in v1.7.43

- RCM Dongle section in Push Updates shows a progress bar while payload versions are checked and only says "up to date" once the check actually finishes.

## What's new in v1.7.42

- SD options moved to a new SD Card Options button under Eject (guided SD-to-SD on top, SD Format/Format Details, Open SD Card, Fix Archive Bits, Health Check, Storage Cleanup); Tools submenu renamed Saves & Backup Tools. RCM Dongle is now a utility button, and Push Updates has an RCM Dongle section with payload update checkboxes (or 'RCM dongle is up to date').

## What's new in v1.7.41

- Width nudge triggers when the first mod loads or the empty state appears (windowed only). Empty/no-mods state now shows a giant Install Starter Essentials Kit button next to Start from Unmodded, including when connected with no mods detected.

## What's new in v1.7.40

- The startup width nudge now only triggers when the list loads (e.g. Switch connected / scan rows land) and only in windowed mode — not at bare startup or maximized.

## What's new in v1.7.39

- Details opened from Push Updates now carries the orange "needs a Switch reboot afterwards" banner at the top.

## What's new in v1.7.38

- Push Updates browser icon now matches the mod list's external-link icon exactly.

## What's new in v1.7.37

- Central SD write gate: starting a second write (push, revert, Starter install, backup restore, toggle) while one is running is refused with a visible warning naming the running write, instead of silently overlapping. (v1.7.36's modeless menus ship here too; its build failed on a typo.)

## What's new in v1.7.36

- Menu windows (Push Updates, Fighter Slots and other tools, Revert, Starter, Backups) are modeless now — the main window stays usable while they're open. Reopening a tool focuses its existing window. Confirmations and safety warnings stay modal.

## What's new in v1.7.35

- Push Updates rows now have the open-in-browser icon and Details button (same as the mod list), update type, and previous versions (local backups + online releases).

## What's new in v1.7.34

- Startup width nudge now holds for 5 seconds before restoring, giving the list layout time to settle.

## What's new in v1.7.33

- Window auto-nudges its width by 3px about a second after opening (then restores), forcing the column layout to refit so the list doesn't open cut off.

## What's new in v1.7.32

- Window remembers its last size and position (Settings → Remember window bounds, on by default) and reopens there. Opening width now also 86% of work area.

## What's new in v1.7.31

- App opens smaller — about 86% of the screen work area — so the bottom isn't cut off by the taskbar.

## What's new in v1.7.30

- Mod list no longer opens cut off on the right: column fit reserves the vertical scrollbar width and refits after rows load.

## What's new in v1.7.29

- App opens sized to your screen work area (scaling-aware) so the mod list isn't cut off on smaller/scaled displays; fixed columns also shrink to readable minimums before the horizontal scrollbar appears.

## What's new in v1.7.28

- Revert button moved inside the Status column (right of the status message, like Details in Installed) — no separate column. Status column is narrower by default; columns shrink with the window to readable minimums, then the horizontal scrollbar takes over.

## What's new in v1.7.27

- Automatic backups are on by default (Settings toggle) and kept for the last 3 batch pushes or 50 updated mods, whichever reaches further back — whole batches, never split.
- Revert button next to Status on both pages: revert a mod to a locally backed-up iteration (offline) or a previous public release (online; versions already backed up locally are shown offline only), or revert a whole batch at once, grouped by batch date/time.

## What's new in v1.7.26

- Future-proof staging: if the best release file stages nothing (new packaging layout), the app deep-searches the archive for the component's own binaries at any nesting depth, then tries the other plausible release files before calling it a manual step.

## What's new in v1.7.25

- Skipped push items get a "View manual step" button next to the error explaining why and how to install it manually, with the download page.
- Switch Mods Auto-Updater HUD plugin now actually pushes (repo raw fallback like the overlay) and counts as updated with a reboot disclaimer — Smash plugins load at game start.

## What's new in v1.7.24

- Push Updates (and other dialogs) reuse the target the main app already connected to during its scan instead of re-running connection discovery and making you wait at the menu.

## What's new in v1.7.23

- Multi-binary releases (pemu: pnes/psnes/pfbneo/… in one release) now push the binary matching the component instead of the first .nro — pNES/pSNES updates were silently writing pfbneo.nro, so their versions never moved.

## What's new in v1.7.22

- .7z fix: Windows tar.exe lacks the LZMA codec (mGBA failed to unpack), so staging falls back to an installed 7-Zip, then a cached standalone 7zr.exe download.
- Push progress: live status line above the progress bar shows the current step/file, and each file logs "Pushing file x/y: path (bytes)" before it writes.

## What's new in v1.7.21

- More archive types: .rar and .tar/.tar.gz/.tgz/.tar.xz/.tar.bz2 release files stage like .zip/.7z (unpacked via Windows' built-in tar.exe).

## What's new in v1.7.20

- Sources beyond GitHub: catalog entries can carry a `download_url` template ({version}/{tag}) pointing at any project site; it wins over GitHub release assets. ScummVM (scummvm.org) and mGBA (explicit Switch .7z) use it now.

## What's new in v1.7.19

- Push staging fixes: Switch builds are preferred and other-platform packages rejected; .7z archives (mGBA) unpack via Windows tar; ScummVM downloads its Switch package from scummvm.org; SwitchUpdater overlay downloads from the repo; PPSSPP marked manual (no public Switch build in upstream releases).
- Push finished is now clear: popup confirmation, colored summary (green/amber/red), per-item ✓/⚠/✗ status in the list. Dialog slightly shorter so its bottom is visible.

## What's new in v1.7.18

- Push Updates dialog now opens at full work-area height and the log box stays hidden until a push starts, so the updates list fills the window.

## What's new in v1.7.17

- Push Updates dialog now opens nearly full work-area height with a taller updates list panel, so the selected-updates list fits the window instead of being cut off short.

## What's new in v1.7.16

- Slot swaps now remap every content root in a mod, including packaging roots (prebuilt;/, stream;/, ultimate/mods/<name>/, romfs/) — e.g. prebuilt;/movie/fighter/<fighter>/cXX final-smash movies move with the slot instead of being left behind.

## What's new in v1.7.15

- Fighter Slots mod panels gain an Open button (before Uninstall) that opens the mod's folder in File Explorer with the folder selected.

## What's new in v1.7.14

- Fighter Slots Enable/Disable is now the ARCropolis toggle for the selected profile/workspace only: it adds/removes the mod's hash40 in that preset's config and never moves the mod folder (matching the main mod list). Fixes "Target already exists" for preset-disabled mods.

## What's new in v1.7.13

- Fixed Fighter Slots Enable/Disable failing with "Target already exists" for mods that live in ultimate/mods but are not in the ARCropolis preset: toggling now keys off the mod's actual folder instead of preset state. If a same-named copy already exists on the other side, the mod moves with a " (2)" suffix instead of failing.

## What's new in v1.7.12

- The red/busy Safely Eject button now shows a "Safely Eject?" line under the busy warning and stays clickable: confirm and it tries a Windows safe removal even while an operation runs (Windows refuses while files are open, so it cannot force an unsafe eject).

## What's new in v1.7.11

- In-app UI path tests now gate every release: the self-test suite drives the real drag-drop path (async runner + busy guard), the enable/disable toggle after a move, and the red error progress panel, so cross-thread UI bugs fail the build instead of reaching you.

## What's new in v1.7.10

- Fixed Fighter Slots drag-and-drop failing with "The calling thread cannot access this object because a different thread owns it": busy-state UI updates from the background move/swap thread are now marshaled to the UI thread. This also fixes mod enable/disable toggles appearing dead after a failed move (busy state was left stuck). Slot move/swap errors and warnings now show in prominent red bold text, and the progress bar itself turns solid red with the reason instead of disappearing on failure.

## What's new in v1.7.9

- Fighter Slots progress bar now shows the current phase while a move/swap runs (renaming folders, updating config, remapping binary files, checking for leftovers), so long swaps on slow SD cards show what they are doing.

## What's new in v1.7.8

- Fighter Slot swaps cover more layouts found by scanning 442 more real mods: `cXX_index` ui_chara_db keys, announcer-call values under their own key, filename slot tokens inside moved folders, the `movie/fighter/<fighter>/cXX` final-smash tree, `motion_list.yml` self-references, `.dds` portraits, and CSK `database/*.json` color_start_index.
- The `.nro` plugin warning no longer fires for plugins that derive their slot at runtime (singleslot/CSK/smashline) — those follow the swap automatically.

## What's new in v1.7.7

- Fighter Slot swaps now move locale-suffix voice files (`vc_<fighter>_cXX+us_en.nus3audio`) and the `camera/<fighter>/cXX` layout (no `fighter/` segment), in folders and `config.json`. Both were found by re-testing 64 real mods after v1.7.6.

## What's new in v1.7.6

- Fighter Slot swaps now move crowd-cheer audio (`vc_<fighter>_cheer_cXX`) with the rest of the voice files — found by testing 50 more real mods.
- Kirby copy-ability paths are generalized: any variant (`copy_<fighter>_cap`, `copy_<fighter>_sphere`, ...) under both `model/` and `motion/` now remaps in folders and `config.json`.
- Safety net: after a swap, any file still carrying the old slot in its name is named in a warning instead of being left behind silently.

## What's new in v1.7.5

- **Slot string patching fix:** `ef_<fighter>_cXX`, `se_<fighter>_cXX` and `vc_<fighter>_cXX` references are now remapped even when they end a string with no file extension (as found inside `.nro` plugins), not only before a `.` extension.

## What's new in v1.7.4

- **Fighter Slot swaps now handle the files real one-slot mods actually ship** (verified against 14 real GameBanana mods): UTF-16 `.xmsbt` name files are decoded by BOM and rewritten in the same encoding, so single-slot names (`nam_chr`, `nam_stage_name`) follow the mod; `.prcxml` slot keys (`nXX_index`, `characall_label_cXX`, article/series variants) are remapped inside the moved fighter's entry only, so a full `ui_chara_db.prcxml` never touches other fighters; binary `.prcx` (and `.stdat`/`.stprm`) param patches are remapped like `.prc`. `config.json` rewriting now covers `fighter/<fighter>/cXX` keys with no intermediate folder, `trail_cXX` effect paths, and Kirby copy-cap paths, and Kirby cap folders plus `.png`/`.bftex` UI portraits are renamed on disk. If a special file mentions the old slot but its entry cannot be matched to the moved fighter, the swap now warns instead of silently leaving it behind.

## What's new in v1.7.3

- **Full binary Fighter Slot swaps — no param/message editor needed:** moving or swapping a fighter mod now remaps the raw binary files too. `.prc` files (such as `ui_chara_db.prc`) are parsed and rebuilt with slot keys and hash values remapped (`nXX_index`, `ui_series_id_cXX`, `characall_label_cXX`, effect/audio/name hashes), scoped to the moved fighter's entry when the file contains other fighters, with struct keys re-sorted so lookups keep working. `.msbt` files (such as `msg_name.msbt`) get their labels renamed (`nam_chr1_03_<fighter>` and friends) with the label hash buckets rebuilt, so single-slot names follow the mod. `.nro` plugins and sound banks (`.nus3bank` / `.nus3audio` / `.sli`) get same-length string patches for fighter+slot names and paths; only compiled non-string constants in a plugin can still reference the old slot, and those files are named in a warning. Camera slot folders (`camera/fighter/<fighter>/**/cXX`), `_cXX`-suffixed effect folders (`trail_cXX`, `model/<effect>_cXX`), and per-slot voice/SE files anywhere under `sound/` are renamed as well.

## What's new in v1.7.2

- **Deeper Fighter Slot swaps:** moving or swapping a fighter mod between slots (Fighter Slots drag-and-drop, **Swap...**, and Install Mod from Link re-slotting) now goes beyond model, UI portrait and audio renames. Effect folders (`effect/fighter/<fighter>/**/cXX`) and effect files (`ef_<fighter>_cXX.*`) are renamed, plain-text slot entries in `.prcxml` / `.xmsbt` files (such as `ui_chara_db.prcxml` and `msg_name.xmsbt`, including `nam_chr` name entries) are remapped, and `config.json` effect references are rewritten. Everything stays fighter-scoped and swap-safe, so a c02 <-> c03 exchange keeps both payloads and other fighters are never touched.
- **Raw binary slot warning:** if a moved mod contains raw binary `.prc`, `.msbt` or `.nro` files, which may hardcode the original slot and cannot be rewritten as text, the move still completes but now surfaces a clear warning naming the files, so you know the moved slot may not work correctly until those are updated with a param/message editor or a rebuilt plugin.

## What's new in v1.7.1

- **Separate Tools and Help dropdowns:** the toolbar now has separate **Tools ▾** and **Help ▾** buttons side by side. **Tools ▾** holds the regular tools (SD Health Check, SD Storage, RCM Dongle, Sysmodule RAM Budget, Hekate Boot Menu Editor, Album, tray toggle, Smash & Mod Tools, SD, Saves & Backup Tools), and **Help ▾** holds Crash Logs, Power user diagnostics, Troubleshoot and Feedback (the **More Tools ▸** submenu is gone).
- **Smash & Mod Tools menu order:** **Smash Stage Mod Manager…** now sits directly below **Fighter Slots (c00–c07+)…**.
- **Top-right connected status left-aligned:** the "●" bullet of the connected status line starts at the left edge of the lines below it, and the sideways marquee still scrolls when the status text overflows.
- **MoonyMods.com placeholder button:** a **MoonyMods.com** button sits below the GitHub and Discord badges in the top-right corner. It stays hidden until a background check confirms that https://moonymods.com is live and is MoonyMods' own site (parked, unrelated, non-200 or foreign-host pages keep it hidden). When shown, the badges switch to a compact style so all three fit in the unchanged column.
- **Fighter Slots hint:** a subtle muted **Drag and drop mods to any slot** hint sits right beside **+ Add Extra Slot**.
- **Smash Music Tracks thumbnails:** each music track row now shows only that mod's own preview image (info.toml preview or preview/thumbnail/icon files in its own folder). Mods without their own preview show the ♪ placeholder instead of a stage .bntx picture (such as the Donkey Kong 75m image from SmashWaveV2 ModPack) or another mod's thumbnail.
- **Smash Stage Mod Manager expanded view:** clicking a stage thumbnail opens the highest-resolution local image of that stage mod (preview images and the stage .bntx textures, decoded at full size) instead of the 256 px thumbnail. If the best local image is below 480p-equivalent density (640x480 = 307,200 pixels), a higher-resolution GameBanana preview is fetched in the background and swapped into the open lightbox if it is larger. GameBanana results are cached per mod for the session; cached results swap in immediately, and uncached fetches run on a dedicated background thread so they are not delayed by a busy thread pool.
- **Details for installed Skyline plugins:** installed Smash plugin rows (enabled or temporarily disabled) now show the Installed-column **Details** button. The plugin Details modal shows the display name, .nro filename and path, installed vs latest version, enabled / temporarily-disabled status, the catalog description and a clickable source link.
- **Details modal tab strip:** **Metadata** and **Sounds (N)** are now a horizontal tab strip above the content, with the active tab highlighted.
- **Details modal quick actions:** under the thumbnail, fighter mods show a fighter/slot badge (for example "Mario · c02") plus **Open in Slot Manager** (opens Fighter Slots with that fighter pre-selected), **Open Mod Folder** and **Open on GameBanana** (when a GameBanana id exists); stage mods get **Open Stage Mod Manager**, **Open Mod Folder** and **Open on GameBanana**.
- **Starter Essentials Kit and Smasher Essentials Kit checklists:** all Recommended items are now checked by default, while Optional items stay unchecked by default. The Recommended and Optional section headers each have a **Check all** / **Uncheck all** button that toggles only the items in its own section.
- **Ultimate Latency removed from Smasher Essentials Kit:** Ultimate Latency is a fork of SSBU Online Deluxe and conflicts with it, so it is no longer listed. **SSBU Online Deluxe** and **SSBU PIA Manager** remain as two separate Optional items.
- **Portable paths for every user:** the **Open C:\SwitchModding** button is now **Open App Folder** and opens the app's own folder. When `switch_updater.ps1` is not beside the exe, the app now uses the exe's own folder instead of `C:\SwitchModding\AutoUpdater`. The NAND Backups and Save Backups defaults keep `C:\SwitchModding\...` when that folder exists, and otherwise use `NANDBackups` / `SaveBackups` inside the app's folder.
- **Essentials kit source links and Details:** every item in the **Starter Essentials Kit** and **Smasher Essentials Kit** (Recommended and Optional) now shows the installed mod list's open-in-browser icon right of the mod name, plus a compact **Details** button right of that. The icon opens the item's GitHub or GameBanana source page, and **Details** opens a modal that loads the item's description and latest release details from that source in the background (cached for the session, with a built-in summary if offline), with an **Open Source Page** button. Clicking either does not toggle the item's checkbox.
- **SD card scan and repair warning:** when a plugged-in Switch SD card is detected, the app checks in the background (at startup, on connect or scan, and periodically) whether Windows has marked the volume as needing repair (the dirty flag). If so, it shows an **SD Card Needs Scan and Repair** warning, at most once per drive per session. **Scan and Repair** runs Windows Check Disk (`chkdsk /f`, as administrator) on that mounted SD drive only and never touches raw emuMMC partitions; **Not Now** dismisses the warning.
- **Details button on every Switch Mods page row:** every row on the **Switch Mods** page (CFW & Patches, Sysmodules & Overlays, Homebrew Apps, and other rows, installed or not) now shows the compact **Details** button in the Installed column, matching the Smash Mods page. **Details** opens a dark modal with the item's name, category, installed and latest version, SD card path and status, an **Open Source Page** button, and live details loaded in the background from its GitHub or GameBanana source page (cached for the session). **Open File Location** opens the item's location on the connected Switch SD card in File Explorer: on a plugged-in SD card or USB SD drive it selects the file, or opens the nearest existing parent folder; over Wi-Fi FTP it opens the item's folder. If no Switch SD card or FTP connection is found, it shows a message asking you to connect one. It only opens File Explorer and never changes the SD card.

## What's new in v1.7.0

- **Smasher Essentials Kit (Smash Mods page):** the big blue button is relabeled **Smasher Essentials Kit** only when a scan found zero core Smash essentials (Ozone, ARCropolis, NRO Hook, Param Hook, Smashline). If at least one is detected, it keeps its normal **Push Smash Updates to Switch** label. While relabeled, **Push Smash Updates to Switch** appears as a smaller button beside it; both sit in a fixed-width host so Offline Push, Start from Unmodded and the other header buttons never shift. The toolbar **Smasher Essentials** button stays available on the Smash Mods page in every state, and the Smash essentials dialog is titled **Smasher Essentials Kit**.
- **Floating drag ghost preview for Fighter Slots:** dragging a Fighter Slot mod card lifts out a semi-transparent, click-through preview of the card that follows the cursor, dims the source card, and is removed cleanly on drop or cancel.
- **Custom drag cursor:** drag-and-drop interactions (Fighter Slots, file drops) show a grabbing/dragging hand cursor.
- **Colored Fighter Slot toggles:** the enable/disable toggle on each Fighter Slot is emerald green when enabled and muted crimson when disabled.
- **Music and stage thumbnails with preview:** thumbnails across Music Tracks and Stage Mods get a hover eye overlay and click-to-preview.
- **Installed column Details button and modal (Smash Mods):** installed Smash mods show a compact **Details** button to the right of the Installed status. The details dialog shows ARCropolis metadata (info.toml) with the thumbnail, falls back to character render art and the GameBanana description (with a loading indicator) when metadata is missing, and includes a **Sounds** view with Music and Sound Effects tabs plus an integrated player.
- **Image preview lightbox:** the preview panel is centered and sized to closely trace the image's aspect ratio, and clicking outside the panel (on the dimmed backdrop) closes it.
- **Help dropdown with Feedback:** the **Tools ▾** toolbar button is now **Help ▾** (Crash Logs, Power user diagnostics, Troubleshoot, Feedback, with the remaining tools under **More Tools ▸**). **Feedback** lets you write a Bug Report or Feature Suggestion, saves it locally in `feedback_submissions.json`, and opens a pre-filled GitHub issue; direct submission through the GitHub API is only used if you already configured a GitHub token.
- **Starter Essentials Kit redesign (from the 1.6.10 work):** the target picker now has exactly 2 options, **Install over current connection** (labeled dynamically with the active connection: Wi-Fi FTP, USB / SD, or "(No Switch connected)" when offline) and **Local output folder**. The standalone **Scan Target** button is replaced by a background auto-scan on open and whenever the target or folder changes, with an inline status and a small **Rescan** link, so the dialog opens instantly. Step 2 is an interactive checklist grouped into **Recommended** and **Optional** sections with badges, for both the Switch CFW essentials (Switch components only, no Smash-only mods) and the Smasher Essentials Kit; only missing Recommended items start checked, and Install honours the checked items.

## What's new in v1.6.9

- **Switch Mods background glow now traces the inner Switch screen:** in v1.6.8 the pulsing glow followed the outer edge of the black bezel (x 306..974, y 205..522 on the 1280x720 artwork). It now sits on the perimeter of the actual display inside the bezel (x 343..937, y 228..500).
- **Smash Mods background glow now sits dead-center and flush on the Smash Ball:** WPF draws the `UniformToFill` background image starting at the top-left of the window and clips the overflow only on the right/bottom, but v1.6.8 positioned the glows as if the overflow were centered, which shifted them up (or left) by half the overflow. The glows now follow the background image's real rendered position at every window size.
- **Brighter background glows:** the glow layer is now 85% opacity (still pulsing slowly between about 35% and 100% of that), so the green/red connection glow stands out a little more. Still no text, icons or RCM status on the backgrounds.
- **Fighter Slots remembers the last-selected fighter:** the fighter picked in the Fighter Slots (c00-c07+) dropdown is saved in `ui_prefs.json` and selected again when Fighter Slots is reopened, including after restarting the app. If that fighter isn't in the current scan, the first fighter is selected as before.
- **Fighter Slots cards:** the three action buttons (Swap..., Disable/Enable, Uninstall) and the drag grip used to sit beside the thumbnail, where the narrow slot column squeezed the buttons into three blank squares. The middle of each card is now filled by a large thumbnail preview (hover darken + eye icon kept, whole card still draggable), and the action buttons sit in a compact row below the wrapping mod name.
- **Offline RCM panel:** the subtitle of the middle button "Inject Hekate USB SD Tool" now reads **(Recommended. Access SD card via USB for immediate app connection)**.
- **GitHub API ETag / rate-limit caching:** every GitHub API release/repository lookup in the app (and in `switch_updater.ps1`) now goes through a shared cache, `github_etag_cache.json` next to `ui_prefs.json`. After the first successful response the app stores GitHub's ETag and sends it back as `If-None-Match`; when nothing changed GitHub answers `304 Not Modified`, which does not count against the 60 requests/hour unauthenticated limit, and the cached response is used. If GitHub answers `403`/`429` because the rate limit is exhausted, the last cached response is used instead; only when there is no cached response yet do you see a friendly rate-limit notice. An optional personal access token can be supplied through the `GITHUB_TOKEN` environment variable or a `"github_token"` field in `ui_prefs.json`; it is sent as `Authorization: Bearer <token>` and is never hardcoded or logged.
- **Stability & cleanup pass:** compiler warnings cleaned up and unused helper fields removed; the background preload is cancelled when the main window closes; the background-glow status listener is detached on close so closed windows can be released; and the symmetric background-preload self-test (Check 30) now holds preload completion until the mid-preload page switch has happened, so it no longer flakes on a busy machine.

## What's new in v1.6.8

- **Fighter Slots dropdown shows fighter names again:** in v1.6.7 the stock icons appeared but the fighter names next to them were blank. The name was stored in a field, and WPF bindings can only read properties, so the name binding silently failed. Each item now shows its 22x22 stock icon on the left and the fighter's name (for example `Mario (mario)`, `Pyra (eflame)`, `Sora (trail)`) in light `#F1F5F9` text, both in the closed selection box and in every open dropdown row.

- **Fighter Slots drag cursor:** dragging a mod card always shows the hand cursor, never the "no drop" stop icon.
- **Fighter Slot card layout:** the Enabled/Disabled status sits above the thumbnail, the thumbnail, action buttons and drag grip sit in the middle, and the full mod name sits below the thumbnail and wraps instead of being cut off.
- **Thumbnail hover preview hint:** hovering a thumbnail darkens it and shows a centered eye icon to signal that clicking opens the preview.
- **Stock icons for every fighter:** fixed blank stock icons for folder names that had no icon of their own: `element` (Pyra/Mythra shared folder) now uses the Pyra icon, and `popo` / `nana` (Ice Climbers) use the Ice Climbers icon. Pokemon Trainer's Pokemon also map to the Pokemon Trainer icon. A subtle placeholder shows while an icon loads or if it is unavailable, and the fighter name stays to the right of the icon.
- **Progress bar for slot moves and swaps:** moving a mod by drag-and-drop or swapping slots with Swap... shows an inline progress bar and status (for example "Moving ModA from c00 -> c02...") while the SD card work runs in the background. The Safely Eject SD Card button reflects the active write, and the conflict dialog still appears afterwards when needed.
- **Wi-Fi Unsafe warning on + Add Extra Slot:** clicking + Add Extra Slot first asks for confirmation and explains that c08+ slots are Wi-Fi unsafe, with Add Extra Slot Anyway and Cancel.
- **Remove extra slots:** each extra slot (c08+) card has a small X button in its top-right corner. Empty slots ask "Are you sure you want to remove extra slot cXX?". Occupied slots open a dialog listing the mods with a target slot dropdown and three choices: Move to Selected Slot & Remove, Delete Mod(s) & Remove Slot (deleted mods go to the app's backups folder), and Cancel. Mods are never deleted unless you choose Delete.

- **No false "operation still running" warning when closing the app:** read-only script runs such as Ping Switch Wi-Fi, publishing status to the overlay, and push dry runs no longer count as SD writes. Closing the app now warns only while an actual SD write, push, delete, swap, repair, archive-bit fix or staging operation is running, the same condition that turns Safely Eject SD Card red.


- **Background Switch screen status (no text, no icons):** the status lettering is gone. A glowing rounded border now traces the outline of the Switch screen in the background Switch picture and stays aligned with it at any window size. It pulses slowly (over about 2.4 seconds): green while connected over Wi-Fi or SD card, red while not connected. It is not affected by RCM state. On the Smash Mods page, the same pulsing glow traces the outline of the Smash Ball instead. Both glows are capped at the background artwork's own opacity (pulsing gently between about 35% and 100% of it) so they stay subtle.

## What's new in v1.6.7

### Seamless looping header status marquee
- Fixed the long "Not connected" status being cut off on the right: the available width was being applied as `MaxWidth` on the scrolling text itself, which clipped it. The width now limits only the marquee viewport.
- The status now scrolls continuously in one direction. A synced copy of the message follows behind the end (separated by a gap), so the start glides back in with no jump, pauses about 1 second at the beginning, and continues.

### Launch with the SD card already mounted
- Fixed: when the app was launched while the Switch SD card was already mounted (Hekate USB SD Tools), the header could say connected while no mods loaded and Scan Switch, Check for Updates, Push Updates, Offline Push, Fix SD Archive Bits and Ping Switch Wi-Fi stayed grayed out.
- The scan-dependent buttons are now refreshed after the scan flag is cleared, and a scan that finds the SD card or Wi-Fi FTP always leaves the disconnected state, even if the background connection monitor had marked the Switch offline.

### Fighter Slots drag-and-drop re-slotting
- Each mod in a slot is a card with a hand cursor. Drag it from anywhere on the card (except its buttons and thumbnail), or from the grip handle on the right, onto another slot.
- Hovered slot cells show a translucent blue "Drop here (cXX)" overlay. Dropping moves only that mod, using the safe slot remapper, inside the SD write guard.
- If the target slot then has 2 or more enabled mods, a conflict dialog offers **Disable** for the other mod(s), **Disable moved mod**, or **Keep both**.
- Clicking a mod thumbnail opens the image preview lightbox.

### Extra character slots (c08+)
- Fighter Slots detects extra slots (c08 and up) from mod folders, `config.json`, and extra-slot Skyline plugins, and lists them after c00–c07. **+ Add Extra Slot** adds the next extra slot.
- Extra slots have a purple accent with **EXTRA SLOT** and **⚠ Wi-Fi Unsafe** badges, plus a Wi-Fi Unsafe banner. Drag-and-drop and conflict warnings work on extra slots too.
- The menu item and window title now read **Fighter Slots (c00–c07+)**.

### Character stock icons in the Fighter Slots dropdown
- The fighter dropdown shows each fighter's default (c00) stock icon to the left of its name.
- Icons are cached in `%LocalAppData%\SwitchModsAutoUpdater\stock_icons\` and downloaded asynchronously when missing. If you are offline, the app falls back to a local `chara_2_<fighter>_00.bntx` render when one exists, or shows a subtle placeholder.

- **Console-screen status lettering:** big bold status on the background Switch console screen: green CONNECTED with a vector Wi-Fi or SD card symbol, red NOT CONNECTED, and below it green RCM CONNECTED or red RCM OFF. Updates live; click-through (IsHitTestVisible = false).
- **RCM Dongle Manager status styling:** up-to-date slots show green "✓ Already up to date" with an enabled neutral-gray Update; outdated slots show orange "Update available" with an enabled green Update. "Update All Dongle Payloads" shows green "✓ All payloads up to date" (neutral gray button) or orange "X update(s) available" (green button). Non-updatable slots are labeled "Discontinued (legacy)", "Custom payload" or "Empty".
- **High-contrast dark tabs app-wide:** custom dark TabItem template (unselected #1E2430 / #D0DAE8, hover #283447, selected #263B59 with bold white text and a #38BDF8 accent bar), registered globally and applied to Troubleshoot Hub, Settings and the ARCropolis & Plugin Config Editor.
- **Instant Troubleshoot Hub:** the window opens immediately; crash-log and Safe Boot snapshot scanning runs in the background with an inline "Loading diagnostics…" progress indicator.

## What's new in v1.6.6

- **6-tab Settings window:** **Settings…** is reorganized into six tabs:
  - **Connection**
  - **RCM & Payloads**
  - **SD Card Management:** live SD card details, a guided **Create emuMMC** walkthrough, and an emuMMC guide button in **SD Health Check**.
  - **Appearance & QoL**
  - **Updates & Backups**
  - **Tracked Sources**
- **Tools dropdown cleanup:** removed the `(v1.6.0)` tags, grouped the Smash tools under **Smash & Mod Tools**, and disabled SD/connection-only items while no Switch is connected. Tools that work offline stay enabled.
- **RCM Dongle upgrades:**
  - Opening the dongle view starts a background auto-scan with a loading bar.
  - Each payload folder shows a payload fingerprint and its embedded version.
  - Each row has **Change Payload…** and **Update** buttons, and there is a master **Update All Dongle Payloads** button.
  - The opt-in auto-push is generalized and synced with Settings.
- **Offline `.bin` drag-and-drop payload inspector:** drop an RCM payload `.bin` to inspect it offline. The inspector checks that the file is 126 KB or smaller and detects the payload, then runs an async upstream outdated check with a loading bar. It then offers **Inject Now**, **Use Latest Instead**, **Set as Auto-Inject Payload**, or **Cancel**. Dropping a file never injects it automatically.
- **Unified Troubleshoot Hub & Global Safe Boot:** one Troubleshoot Hub, plus **Global Safe Boot / Disable All Mods**, which saves an Instant Restore snapshot so the previous mod state can be restored exactly.
- **Single-line marquee header status:** when the header status text overflows, it stays on one line and scrolls horizontally at a brisk pace. When the text fits, it stays static.
- **ARCropolis Profile / Workspace sync fix:** an empty ARCropolis profile now shows 0 enabled mods, with no fallback that marks every mod enabled. A live ARCropolis profile selector dropdown is available in Fighter Slots, Smash Music Tracks, Stage Mod Manager, and the other Smash tools.
- **Local-first mod thumbnails:** thumbnails now come first from the mod's own files: local `preview.*` images, or the mod's custom renders stored as `.bntx` Nintendo Switch textures. A pure-C# `.bntx` decoder handles Tegra X1 block-linear deswizzling and the RGBA8, BC1, BC3 and BC7 formats. It reads character renders from `ui/replace/chara/chara_1/` and stage previews from `ui/replace/stage/stage_2/`, and it is used by Fighter Slots, Stage Mod Manager, and Smash Music Tracks. GameBanana / online thumbnails are used only when a mod has no local render.
- Self-tests: `SelfTestV160` adds checks 32–39 for these changes. The check 30 early-page-switch scenario now holds the Switch Mods scan until the test switches pages, so it no longer depends on timing.

## What's new in v1.6.5

- **Background preload of the other page's mod list (symmetric):** when a Switch is connected (SD card or Wi-Fi FTP), the page you are on loads first. Once that scan finishes, the other page's list is quietly preloaded in the background: fast local detection first, then GameBanana / GitHub source and update lookups.
  - On the **Switch Mods** page, **Smash Mods** is preloaded in the background. On the **Smash Mods** page, **Switch Mods** is preloaded in the background.
  - Switching to the other page while it is preloading shows the mods found so far and keeps loading from where it was, without restarting from 0% or scanning twice. Once it reaches 100%, switching shows the full list and source statuses instantly.
  - If you switch pages before the current page's scan finishes, the page you switched to gets priority right away, and the page you left is preloaded afterwards.
  - The preload also starts when a Switch connects after the app was opened offline. It is cancelled and reset when the Switch disconnects or the SD card is ejected, and a manual **Check for Updates** / **Scan** refreshes the current page and then preloads the other page again.
  - Background preloading is read-only and never turns **Safely Eject SD Card** red.
- **Subtle background percentage readout:** while the other page preloads, a small muted readout such as `Smash Mods: 42%` or `Switch Mods: 42%` appears in the toolbar row under the header. It shows 0% to 100% and disappears when preloading finishes or the Switch disconnects. It does not change the compact header height.
- **Auto-inject setting in Settings:** the **Settings…** dialog now has the **Auto-inject when RCM is detected** checkbox, the saved payload readout and a **Choose Auto-Inject Payload…** button, so you can change them while the Switch is connected and the offline RCM panel is hidden. They use the same `auto_inject_rcm.json` setting as the offline RCM panel row, and a change in either place immediately updates the other. The offline RCM panel row is unchanged.
- Self-tests: `SelfTestV160` adds check 30 (symmetric background preload, percentage readout, handoff, early page switch, refresh and disconnect) and check 31 (Settings auto-inject controls synced with the offline RCM panel).

## What's new in v1.6.4

- **Offline RCM panel: three giant green buttons side by side**, left to right: **Inject Hekate** with the muted gray subtitle **(Standard)** (new: ensures/downloads the latest official Hekate and injects it unpatched, so the Switch boots the normal Hekate menu, the same way as the **Hekate (Standard)** auto-inject option), **Inject Hekate USB SD Tool** with the muted gray subtitle **(Recommended. Access SD card via USB for fastest app connection)** (renamed from *Inject Hekate USB Tools*; same behavior as before, boots straight into Hekate USB Tools → SD Card), and **Inject Custom Payload** (renamed from *Inject Payload*; opens the same payload picker / Inject Payload dialog). All three share the same height and styling, turn green when RCM + libusbK are ready and gray/disabled otherwise, and the subtitles wrap centered without clipping at 1366×768 (100% and 125% DPI). The middle button is a little wider so its longer subtitle fits.
- **Auto-inject row:** the picker button now reads **Choose Auto-Inject Payload…**. The **Auto-inject when RCM is detected** row stays directly below the three giant buttons and above the Hekate USB Tools instructions (the 1.6.3 layout). Hints/tooltips that named *Inject Hekate USB Tools* now say *Inject Hekate USB SD Tool*.
- **Top header connection status no longer cut off on the right:** on narrow logical widths, such as a 1366×768 screen at 125% DPI, the connection status line (for example "● Not connected — make sure your PC and Switch are on the same Wi-Fi (or hotspot) and ftpsrv is running") could be wrapped for a wider space than the connection group actually had, so the ends of its lines were clipped mid-letter. The label now wraps to the width the group really has, so the full message is shown without overlapping the Credits / Support Me column, and the header stays compact (≤ 112px at 1366px).
- Self-tests: `SelfTestV160` checks 28 (three giant buttons, order, subtitles, standard vs USB-Tools payload, auto-inject row) and 29 (header connection status not clipped at 1366 and 125% DPI) added; older label assertions updated.

## What's new in v1.6.3

- **Offline RCM panel layout:** the **Auto-inject when RCM is detected** row (checkbox, saved payload name and **Choose Payload…** button) now sits directly below the two giant green buttons (**Inject Hekate USB Tools** and **Inject Payload**), above the Hekate USB Tools instructions text. Behavior, saved payload choice (`auto_inject_rcm.json`) and the locked **Inject Hekate USB Tools** label are unchanged.
- Self-tests: `SelfTestV160` adds check 27 (Auto-inject row visually above the Hekate USB Tools instructions).

## What's new in v1.6.2

- **Tools menu dialogs open instantly:** no tool window does blocking SD or disk work while it opens. Check / scan tools (SD Health Check, SD Storage & Cleanup, Crash Logs, emuMMC Safety Auditor, Screenshot & Clip Album Importer, JKSV & Checkpoint Save-Backup Sync, Hekate NAND Backup Archiver) open in a ready state with a prompt such as "Click 'Run Health Check' to scan your SD card." and a prominent **Run Health Check** / **Run Scan** button; the scan runs only when you click it, on a background thread. Browsing tools (Fighter Slot Grid, Smash Music Track Manager, Smash Stage Mod Manager, Sysmodule RAM Budget and others) show "Loading…" and fill in asynchronously after the window is rendered.
- **SD Health Check:** also reports the Windows volume dirty bit (read-only `fsutil dirty query`) as OK, or as a warning when a scan / full repair is needed. New **Scan & Repair SD** button next to **Fix Archive Bits** runs `chkdsk <X>: /f` after confirmation (only for whole removable, non-system drive roots such as `F:\`; never `C:\`, network shares or subfolders), shows the chkdsk summary and re-runs the health check.
- **Fix Archive Bits progress:** the toolbar **Fix SD Archive Bits** and the SD Health Check **Fix Archive Bits** button run asynchronously with a dark-glass "Fixing Archive Bits…" progress popup (live progress bar, "Scanning & fixing… N items checked (M fixed)", close blocked while running, warning not to unplug the SD card). **Scan & Repair SD** uses the same popup.
- **Busy-eject guard for every SD write:** while any Tools menu operation writes, copies, deletes or repairs the SD card (Fix Archive Bits, Scan & Repair SD, Storage delete / clean junk, SD-to-SD Migration, NAND Archiver, Save Sync, Album Importer, Boot Logo / Theme Guard, Fighter Slot / Stage / Music changes, sysmodule toggles, Hekate / ARCropolis / plugin config saves, Wi-Fi Safe Mode, Mod-Crash Bisect, emuMMC Repair, Loadout Import, RCM dongle update, …), **Safely Eject SD Card** turns red, is disabled and shows **Busy — Do Not Unplug**, and is restored when the operation finishes. Read-only scans and update checks keep it green.
- **Smash Music Track Manager:** single-clicking (selecting) a track switches the player bar to it (thumbnail, title, mod name) and cues it paused without auto-playing; double-clicking a track switches to it and starts playing, same as **Play**.
- **RCM Dongle, all slot folders:** Tools → RCM Dongle now lists every slot folder on the dongle: `ATMOSPHERE_HEKATE`, `REINX`, `SXOS`, `USER1`, `USER2`, `USER3` whenever they exist (even if they have no `payload.bin` yet, shown as **(empty)**), plus any other top-level folder that contains `payload.bin`. `System Volume Information` and `payload_backup_*` folders are excluded. Each slot shows whether `payload.bin` is present with its size and date, and has its own checkbox so you choose exactly which slots Hekate updates go into. The selection is saved in `dongle_autosync.json` (default: the detected `USER1` and Hekate slots) and is used by both **Update RCM Dongle to Latest Hekate** and the auto-push option. Selected slots are backed up to `payload_backup_<timestamp>` before being written.
- **RCM Dongle, Open in Explorer:** opens the detected dongle root, or the selected slot folder, in Windows Explorer.
- **RCM Dongle, auto-push on Push Updates:** new persisted checkbox "Auto-push new Hekate updates to RCM dongle during Push Updates" (default off). When enabled, Push Updates to Switch and Offline Push that installed a new Hekate release back up and update the selected slots of a plugged-in RCM dongle and report it in the push summary; if no dongle is plugged in the push still succeeds and the summary notes "RCM dongle not plugged in — plug it in and use Tools → RCM Dongle to sync Hekate."
- **Offline RCM panel, auto-inject payload picker:** next to **Auto-inject when RCM is detected** the panel shows the payload that will be auto-injected (e.g. `Payload: Hekate USB Tools`) and a **Choose Payload…** button with three choices: **Hekate USB Tools** (latest Hekate with the Hekate UMS SD-Card patch, same as the **Inject Hekate USB Tools** button, falling back to unpatched Hekate only when a mounted SD is confirmed missing `nyx.bin`), **Hekate (Standard)** (latest Hekate, unpatched) and **Custom .bin payload…** (pick a `.bin`, saved with its full path and always injected raw, never UMS-patched). The choice is saved in `auto_inject_rcm.json` and kept across restarts. If the saved custom `.bin` no longer exists, auto-inject shows a clear message instead of failing silently. The two giant green buttons and the locked **Inject Hekate USB Tools** label are unchanged.
- Self-tests: `SelfTestV160` adds checks 20–26 (instant open, dirty-bit parser + repair drive guard, async Fix Archive Bits + busy-eject guard, music click / double-click, dongle auto-sync, dongle slot listing / persistence / selective writing, offline RCM auto-inject payload picker). All dongle tests use synthetic fake dongle folders.

## What's new in v1.6.1

- **Multi-Switch Profiles:** double-click a profile to make it the active profile (same as **Switch Active Profile**). A hint and tooltip say "Double-click a profile to make it active".
- **Live SD free-space readout:** `SD free: X / Y` next to **Tools ▾** now updates as soon as an SD card is connected or hot-plugged, and clears when the card is disconnected, ejected, or removed.
- **Update App:** still prefers `SwitchModsAutoUpdater-share.zip`, and now falls back to the standalone `SwitchModsAutoUpdater.exe` when a release has no zip, so the install button is no longer disabled. Releases ship both files: the standalone exe for new users and the share zip for the in-app updater.
- **Fighter Slot Grid:** scans enabled (`ultimate/mods`) and disabled (`ultimate/disabled_mods`) mods, labels each mod **[ENABLED]** (green) or **[DISABLED]** (gray), and shows a slot state. A slot is a **CONFLICT** only when 2 or more enabled mods share it; 1 enabled + disabled mods shows OK, and slots with only disabled mods show **DISABLED ONLY** (muted). Occupied slots show the mod thumbnail.
- **Smash Music Track Manager:** built-in media player bar at the bottom with a square mod thumbnail / cover art (♪ fallback), **▶ Play / ⏸ Pause**, **⏪ -5s**, **+5s ⏩**, **⏹ Stop**, Now Playing label, scrubbable timeline with `m:ss / m:ss`, and a volume slider (default 0.85). Playback stops and closes when switching tracks or closing the window.
- **SD Storage & Cleanup:** color-coded segmented storage bar (Smash Mods, CFW & Homebrew, Nintendo, Other, Free Space) with a legend and GB/% breakdown; all mods listed largest-first with size bars; **Delete Selected** (with confirmation naming the item and the space it frees; only individual mod folders in `ultimate/mods` / `ultimate/disabled_mods` or verified junk items, never `Nintendo/`, `emuMMC/`, `atmosphere/`, `bootloader/`, or the SD root); **Open in Explorer** for the selected item.
- **Shared mod thumbnail resolver:** uses the mod's `info.toml` preview, preview/icon/thumb images, `preview.webp`, or the app's cached thumbnails, loaded fully into memory so SD files are never locked; used by the Music player bar, Fighter Slot Grid, and Stage Mod Manager.
- Self-tests: `SelfTestV160` adds checks 13–19 for these changes.

## What's new in v1.6.0

- **Refined centered app icon:** Two large neon-blue and neon-red Joy-Cons on a transparent background with a bold centered white Wi-Fi icon tightly encircled by white circular refresh arrows on a sleek dark-navy center badge — crisp and legible at every Windows taskbar and desktop size (16–256 px).
- **Mod-Crash Bisect Wizard:** **Tools ▾ → Smash & Mod Tools (v1.6.0) → Mod-Crash Bisect Wizard** binary-searches enabled Smash mods by disabling half at a time, asking whether Smash still crashed, narrowing 150+ mods down to the single broken mod in ~7 steps, persisting state to JSON across reboots/restarts, and automatically restoring all healthy mods when finished (or on Cancel).
- **Guided SD-to-SD Card Migration Assistant:** **Tools ▾ → SD, Saves & Backup Tools (v1.6.0) → Guided SD-to-SD Migration Assistant** checks target filesystem (FAT32 OK vs. exFAT warning) and free space, copies `atmosphere/`, `bootloader/`, `Nintendo/`, `ultimate/`, `switch/`, and root boot files cleanly with progress and file/byte verification, clears target archive bits, and confirms boot-readiness without ever modifying the source card.
- **Smash Stage Mod Manager:** **Tools ▾ → Smash & Mod Tools (v1.6.0) → Smash Stage Mod Manager** maps 90+ internal SSBU stage folders (like `animal_village` → Smashville, `trail_castle` → Hollow Bastion, `poke_stadium2` → Pokémon Stadium 2) to readable English names with **Tournament Legal** badges, flags stage collisions, and supports one-click Enable/Disable and safe two-phase stage folder swaps.
- **JKSV & Checkpoint Save-Backup Auto-Sync:** **Tools ▾ → SD, Saves & Backup Tools (v1.6.0) → JKSV & Checkpoint Save-Backup Sync** detects `SD:/JKSV/` and `SD:/switch/Checkpoint/saves/`, mirrors new/changed saves into dated PC snapshots (`C:\SwitchModding\SaveBackups\`), skips unchanged files, and enforces configurable last-N snapshot retention.
- **Hekate Boot Logo Converter & Home Menu Theme Guard:** **Tools ▾ → SD, Saves & Backup Tools (v1.6.0) → Boot Logo Converter & Home Menu Theme Guard** converts any PNG/JPG/BMP into a properly rotated 90° CCW `720×1280` 32-bit `bootloader/bootlogo.bmp` (with `.bak` backup), lists `.nxtheme` packs, offers one-click safe backup & removal of `atmosphere/contents/0100000000001000` before firmware updates, and automatically surfaces a warning banner inside the **Upgrade Firmware (Daybreak)** dialog whenever a custom Home Menu theme is detected.
- **Visual ARCropolis & Plugin Config Editor:** **Tools ▾ → Smash & Mod Tools (v1.6.0) → ARCropolis & Plugin Config Editor** visually edits `ultimate/arcropolis/config.toml` (preserving comments and unknown keys with `.bak` backup and one-click Reset to Defaults) plus validates and edits Skyline plugin `.toml`/`.ini`/`.json` config files.
- **Privacy-Redacted Support Report:** **Tools ▾ → Power-User & Diagnostics (v1.6.0) → Copy Privacy-Redacted Support Report** generates a Discord/GitHub-ready troubleshooting summary (app/CFW/Hekate versions, sysmodules, plugins, overlays, latest crash log, SD health) while automatically redacting Windows user paths, usernames, FTP passwords, private IPs, and Switch serial numbers.
- **Hekate NAND Backup Archiver:** **Tools ▾ → SD, Saves & Backup Tools (v1.6.0) → Hekate NAND Backup Archiver** detects `SD:/backup/<eMMC_ID>/` (`BOOT0`, `BOOT1`, `rawnand.bin*`), copies and verifies SHA-256 checksums to PC (`SHA256SUMS.txt`), and optionally reclaims ~30 GB of SD space only after hash verification passes.
- **Multi-Switch Profiles & TO Loadout Sync:** **Tools ▾ → Power-User & Diagnostics (v1.6.0) → Multi-Switch Profiles** manages multiple named Switch profiles (FTP IP/port, SD label, linked loadout) and includes **Sync Master Loadout to Profile** for tournament organizers running multiple consoles.
- **emuMMC `exosphere.ini` & DNS MITM Safety Auditor:** **Tools ▾ → Power-User & Diagnostics (v1.6.0) → emuMMC Safety Auditor** inspects `exosphere.ini` and `atmosphere/hosts/emummc.txt` / `default.txt`, distinguishes emuMMC vs. sysCFW, flags typos or missing blocking rules, and offers one-click Repair with automatic `.bak` backup.

## What's new in v1.5.14

- **Offline RCM detector panel: giant Inject Payload restored:** The offline RCM detector panel again shows **two giant buttons side by side**, **Inject Hekate USB Tools** (left) and **Inject Payload** (right), with the same styling and spacing as 1.5.11. **Inject Payload** is grayed out / disabled when RCM is not detected (or the libusbK driver is needed) and turns green and enabled when RCM + libusbK are ready; it opens the **Inject Payload** dialog, and custom .bin payloads sent from there are never patched with the 4-byte Hekate UMS SD-Card patch. **Inject Hekate USB Tools** keeps its locked label (it never adapts to last_payload.json, and only falls back to unpatched **Inject Hekate** when a connected SD card is confirmed missing bootloader/sys/nyx.bin). The toolbar **Inject Payload** button is unchanged.
- **SD card / connection status moved to the top of the header details:** The header SD card / connection status row (with **Change Target**) now sits at the **top** of the right header status details stack, above Smash heartbeat, Switch firmware, SSBU version and app version. It still shows its full message without clipping, and the header stays compact (<= 112px at 1366px).
- **New app icon:** A brand-new flat cartoon icon: a neon blue left Joy-Con and a neon red right Joy-Con, a big white Wi-Fi symbol rising between them, and a green circular refresh-arrow ring around them, on a transparent background. It is packaged at 16, 24, 32, 48, 64, 128 and 256 px in `SwitchAutoUpdater.ico` and embedded in `SwitchModsAutoUpdater.exe`, so the `.exe`, taskbar, window title bar, and the Switch Mods page header and switcher icon all use it. The flat white Smash cross-circle logo on the Smash Mods switcher is unchanged.
- **Smash heartbeat status colors:** The header **Smash Heartbeat** status is now **green** when Smash is off (Home Menu / safe to push), **orange** when the heartbeat is unknown or unavailable (including the initial "checking…" state while connected), and **red** when the Switch is not reachable or Smash is running.
- **Tools ▾ menu:** A single **Tools ▾** button on the toolbar (next to Backups) groups the new utilities so the header and toolbar stay compact. A compact **SD free** indicator appears next to it while an SD card is connected.
- **Atmosphère Crash Log Decoder:** **Tools ▾ → Crash Logs** reads `atmosphere/crash_reports/` and `atmosphere/fatal_reports/` from the SD card, or read-only over Wi-Fi FTP. Reports are listed newest first with timestamp, culprit and a plain-English error summary; error codes (2168-0002, 2002-*, 2144-* …) and Program IDs (Super Smash Bros. Ultimate, nx-ovlloader, sys-patch, ftpsrv, Horizon-OC, plus installed `atmosphere/contents` titles) are translated. **Disable Culprit** asks for confirmation and renames the culprit sysmodule's `boot2.flag` to `boot2.flag.disabled` (SD card only). **Copy Crash Summary** copies the summary.
- **Visual Smash Fighter Slot Grid:** **Tools ▾ → Fighter Slots** lets you pick a fighter (readable names) and shows costume slots c00–c07 plus any extra c08+ slots side by side with thumbnails and mod names, with **Swap / Move Slot** (conflict-safe two-phase ARCropolis slot remap), **Enable/Disable** and **Uninstall** (moved to backups) per slot.
- **Shareable Loadout Export / Import:** **Tools ▾ → Export / Import Loadout** exports enabled Smash mods, slot mappings, plugins and overlays to a shareable `.json` manifest (names, sources, enabled states, slots), optionally with a `.zip` backup. Import previews the manifest, marks already-installed items as skipped, and installs the missing items in one click.
- **SD Storage Breakdown & Safe Junk Cleaner:** **Tools ▾ → SD Storage & Cleanup** shows space by category (Smash Mods, CFW & Homebrew, Nintendo / emuMMC, Other) and the top space-using mods. Cleanup removes only junk: old crash/fatal reports, `.tmp` / `.bak` leftovers and `__MACOSX` / `._*` AppleDouble files, never `Nintendo/`, emuMMC, saves or mods.
- **Pre-Eject SD Health Check:** **Tools ▾ → SD Health Check** checks the filesystem (FAT32 OK, exFAT warning), archive bits with **Fix Archive Bits**, `bootloader/hekate_ipl.ini` syntax and boot entries, and the presence of `bootloader/sys/nyx.bin` and `switch/daybreak.nro`.
- **RCM Dongle Auto-Sync:** **Tools ▾ → RCM Dongle** detects a USB RCM dongle (USER1 / ATMOSPHERE_HEKATE `payload.bin` layout) and **Update RCM Dongle to Latest Hekate** backs up the existing payloads and copies the latest Hekate to the dongle's payload slots.
- **Smash Music Track Manager:** **Tools ▾ → Smash Music Tracks** uses an embedded catalog of 1,244 vanilla `bgm_*.nus3audio` track IDs (plus optional `bgm_catalog_custom.json` overrides) with song and series names, indexes enabled mods' `stream;/sound/bgm/*.nus3audio`, filters by song, series or conflicts, shows which mod wins a duplicate track and warns about binary `msg_bgm+us_en.msbt` / `ui_bgm_db.prc` collisions. **Swap Slot** swaps tracks (and matching `.nus3bank` and `bgm_title_*` titles) with a conflict-safe two-phase rename. **Edit Title** writes only that entry into the mod's own `ui/message/msg_bgm+us_en.xmsbt` (atomic, XML-escaped). **Play** parses the NUS3 header and, on first use, offers to download the official `vgmstream-win64.zip` into `tools/vgmstream/` (never bundled), then decodes a preview with `vgmstream-cli -l 1 -f 3` and deletes the temp WAV on stop/close.
- **Sysmodule RAM Budget & boot2.flag Manager:** **Tools ▾ → Sysmodule RAM Budget** lists sysmodules in `atmosphere/contents/` with readable names (known TIDs plus `toolbox.json`), one-click enable/disable via `boot2.flag`, and an estimated RAM budget bar (~18 MB safe ceiling) that warns before enabling too many background modules.
- **Visual Hekate Boot Menu Editor:** **Tools ▾ → Hekate Boot Menu Editor** shows the boot entries of `bootloader/hekate_ipl.ini`, preserving `[config]`, comments and keys; reorder with Move Up/Down, rename labels, set default `autoboot` and `bootwait`, and save with an automatic `hekate_ipl.ini.bak` backup.
- **Wi-Fi Safe Mode:** **Tools ▾ → Wi-Fi Safe Mode** snapshots and disables gameplay-altering mods (movesets, Training Modpack) and non-Wi-Fi-safe plugins while Wi-Fi-safe cosmetics and music stay enabled; **Restore Previous Loadout** re-enables exactly the snapshot.
- **Screenshot & Clip Album Importer:** **Tools ▾ → Import Screenshots & Clips** scans `Nintendo/Album/`, maps the game ID to a game name and the date, and copies new `.jpg` screenshots and `.mp4` clips into a chosen PC folder as `<GameName>/<YYYY-MM-DD>/`, skipping already-imported files.
- **Optional System Tray Mode:** **Tools ▾ → Minimize to System Tray & Check for Updates** adds a tray icon (the new 1.5.14 icon) with Open / Check Now / Exit, minimizes/closes to the tray, and runs a quiet daily check that shows a notification only when a real update or a firmware hold-off warning is detected.

## What's new in v1.5.13

- **Overlay-side non-core mod installs (`SwitchUpdater.ovl` 1.5.13 + PC app 1.5.13.0):**
  - **Home Menu safety gate:** `SwitchUpdater.ovl` queries Horizon OS via `pmdmntGetApplicationProcessId` and only allows requesting live Wi-Fi installs on the Home Menu with Smash and all games closed.
  - **Zero-network file-drop protocol:** Confirming `Install Non-Core Updates (PC Wi-Fi)` writes `sd:/ultimate/autoupdater/install_request.txt`. The PC app polls it read-only over live Wi-Fi FTP (never turning `Safely Eject SD Card` red while polling) and streams live progress back to `install_status.txt`.
  - **Strict non-core allowlist & core refusal:** Only Smash mods, Skyline `.nro` plugins, homebrew `.nro` apps, and overlays other than `SwitchUpdater.ovl` itself are permitted over Wi-Fi FTP. Atmosphère, Hekate, `ftpsrv`, `sys-patch`, sigpatches, sysmodules, `SwitchUpdater.ovl` self-overwrites, and large packs (>= 200 MB) are routed to **Reboot to Hekate Tools** (USB SD Card mode).
  - **Atomic temp-file FTP uploads + Do-Not-Sleep banner:** Every file uploads to `<target>.tmp_autoupdater`, verifies size, and atomically renames (`RNFR`/`RNTO`), cleaning up `.tmp_autoupdater` on disconnect. The overlay displays an **INSTALLING MODS — DO NOT SLEEP OR LAUNCH A GAME** warning banner during active transfers.
- **Firmware exclusion & Daybreak Compatibility Guide:** Switch system firmware is hard-excluded from all automatic push/update kits (`Push Updates to Switch`, `Offline Push`, `Starter Essentials`, and overlay installs) with zero firmware download URLs. The firmware hold-off banner adds **Upgrade Firmware (Daybreak)…**, which automatically evaluates core mod compatibility (**Atmosphère**, **Hekate**, **sys-patch**, **sigpatches**, **nx-ovlloader**, and installed sysmodules), shows a color-coded **Compatible** or **Incompatible — Do Not Update Yet** verdict, lists local Daybreak steps, automatically checks for `switch/daybreak.nro`, and offers a one-click **Install Daybreak** button that extracts only `switch/daybreak.nro` from the official `Atmosphere-NX/Atmosphere` release if missing.
- **Persistent offline panel during background refreshes:** While disconnected, background auto-refreshes, startup refreshes, and periodic connection checks never hide, collapse, or flicker the offline panel or its buttons (`Get Started / Start from Unmodded Switch`, `How to Connect?`, and the RCM detector / `Inject Hekate USB Tools` panel); it hides only when a real Switch (Wi-Fi FTP or SD card) connects.
- **50% transparent offline panel:** Restored 50% dark-glass transparency (`#800D121C`) on the offline "Not connected" panel on both Switch Mods and Smash Mods pages so custom background artwork shows through while keeping the mod list collapsed.
- **Automatic self-update repo default:** When `self_update_repo` is blank in `updater_config.json`, `RemoteSources.Run()` now defaults to `twoonymice/SwitchModsAutoUpdater` instead of showing `(self-update not configured)`.
- **Switch Mods page icon matches `.exe` icon:** The Switch Mods Auto-Updater page header icon and page-switcher icon now render the exact embedded `SwitchModsAutoUpdater.exe` icon (keeping the flat white Smash cross-circle logo on Smash Mods untouched).

## What's new in v1.5.12

- **Inject Hekate USB Tools:** outside Start from Unmodded, Hekate injection boots straight into Hekate USB Tools → SD Card (UMS). Before sending, the app copies the Hekate payload in memory and sets CTCaer's official payload storage bytes (`0x94=0x01`, `0x95=0x00`, `0x96=0x00`, `0x97=0x20`, `0x98=0x00`). The cached `hekate_ctcaer_*.bin` on disk is not changed. Custom `.bin` payloads sent from the toolbar **Inject Payload** dialog are never patched.
- **Offline RCM detector panel:** **Inject Hekate USB Tools** is now the single giant button (the separate Inject Payload button was removed from this panel; Inject Payload is still in the main toolbar). Its label never changes based on `last_payload.json`. **Auto-inject when RCM is detected** also injects Hekate USB Tools. The note under the button now reads: "Boots straight into Hekate USB Tools → SD Card (if your SD card doesn't have Hekate's bootloader folder yet, tap Tools → USB Tools → SD Card in Hekate)."
- **nyx.bin fallback:** if an SD card is mounted and `bootloader/sys/nyx.bin` is confirmed missing, the offline button and auto-inject fall back to unpatched **Inject Hekate** (normal Hekate menu). If no SD card is mounted (for example in RCM mode) or `nyx.bin` is present, they use **Inject Hekate USB Tools**.
- **Start from Unmodded:** keeps the original unpatched **Inject Hekate** button, which opens the normal Hekate menu, because first-time users may not have `bootloader/sys/nyx.bin` on the SD card yet.

## What's new in v1.5.11

- **Start from Unmodded, Step 4:** new **Install Switch Auto-Updater Overlay (SwitchUpdater.ovl)** checkbox, checked by default. When checked, Starter Essentials installs `SwitchUpdater.ovl` to `sd:/switch/.overlays/`; uncheck it to skip the overlay.
- **Post-connect overlay prompt:** when a Switch connects over SD or Wi-Fi FTP and `switch/.overlays/SwitchUpdater.ovl` is missing, a compact teal banner appears above the mod list offering to install the overlay. **Install Overlay** downloads and deploys it to the connected Switch (Safely Eject turns red while it writes), **Not now** hides it for this session, and **Don't ask again** remembers the choice in `overlay_prompt_dismissed.json`. The banner never appears while offline and hides automatically when the Switch disconnects or once the overlay is installed.
- **Live-FTP core system push guard:** when the Switch is connected over live Wi-Fi FTP (Horizon OS running), pushing **ftpsrv** is blocked, because it would overwrite the FTP server running the transfer. Core system files (**Atmosphère**, **Hekate**, **sys-patch**, sigpatches, and sysmodules / CFW / Patches categories) show a confirmation that explains that a dropped transfer mid-write can leave the Switch unbootable. The default button is **Cancel / Use SD Card Instead**, and power users can choose **Push over Wi-Fi Anyway** (ftpsrv is still never allowed over live FTP). The safe route is **Hekate → Tools → USB Tools → SD Card** or a PC SD card reader. Game mods, Smash plugins, homebrew NROs and overlays push over Wi-Fi FTP without the warning, and SD card / Hekate USB SD Card mode pushes everything with no extra prompt. The guard applies to Push Updates to Switch and to Starter Essentials installs.

## What's new in v1.5.10

- **Offline panel no longer clipped in windowed mode.** The offline "Not connected" panel (title, onboarding buttons, RCM detector, SD-card steps and auto-inject checkbox) now has slightly tighter vertical spacing. It stays centered when there is room, and when the window is too short it lines up at the top inside a scroll area instead of being pushed past the top edge. The "Not connected" title always keeps at least 8px of space above it, for example at 1040×640, 1180×680 and 1366×768.
- **Connection status breathing room.** The header connection status line has a little more space above and below it, without making the header taller than before.
- **Compact toggle hidden while offline.** The **Compact** list toggle is hidden while the Switch is not connected and the mod list is not shown. It appears again once the Switch is connected.
- **Refreshes no longer interfere.** Read-only refreshes and update checks (including the one at startup) no longer turn **⏏ Safely Eject SD Card** red with **⚠ Busy — Do Not Unplug**, and no longer keep Windows awake or trigger the close warning. Only real writes and transfers do that: Push Updates, Offline Push, installs, Fix SD Archive Bits, restoring a backup and ejecting. While the Switch is not connected, cached mods no longer fill the list area, and a refresh no longer hides the offline "Not connected" panel.

- **Connection-only toolbar buttons grayed out while offline.** The **ARCropolis** profile/workspace dropdown, **+ New Workspace**, **Scan Switch / SD** (**Scan Smash / SD**), **Push Local Plugin (.nro)…**, **Open SD Card**, **Install from File/Folder…** and **Install Mod from Link…** / **Install from Link…** (on both the Switch Mods and Smash Mods pages) and **Check Conflicts** are disabled and grayed out while no Switch connection (Wi-Fi or SD card) is detected. They are enabled again once the Switch is connected. **Fix SD Archive Bits** stays disabled unless an SD card is connected.

- **Offline panel stays on top.** On both the Switch Mods and Smash Mods pages, background refreshes, cache loads and page switches while disconnected no longer bring the cached mod list back over the offline "Not connected" panel. Whenever the connection monitor reports the Switch offline, the app stays in the offline state, and the offline panel now has a solid background so the list can never show through it.

## What's new in v1.5.9

- **No forced refresh after injecting.** Injecting a payload no longer starts an immediate connection, version or remote-sources refresh. The normal background connection monitor picks up the SD card once you mount it in Hekate. The check for the latest Hekate before injecting ("Checking for updates…", 8 second timeout, saved `.bin` used if offline) is unchanged, and the red **Not detected** firmware and SSBU badges while offline stay as they were.
- **SD card instructions under the inject buttons.** The offline RCM detector panel now always shows this line directly under the **Inject Hekate** and **Inject Payload** buttons: *After injecting Hekate, connect your SD card: tap Tools → USB Tools → SD Card in Hekate.*

- **Sleep and close protection while busy.** While a push, install, transfer or eject is running, Windows is kept awake. If you try to close the app during one of these operations, it asks *"An operation is still running — closing now could leave your Switch SD card half-written or corrupted. Close anyway?"*, with **No** as the default.
- **SD card check before writing.** Before pushing updates or installing mods to an SD card, the app checks the card. If it is formatted as **exFAT**, an amber warning explains that exFAT on Nintendo Switch is prone to SD corruption and that FAT32 is strongly recommended, and you can continue or cancel. An amber banner also appears while an exFAT SD card is connected. If free space is below 512 MB, or below the estimated transfer size plus 64 MB, a low-space warning appears before writing.
- **Optional auto-inject when RCM is detected.** The offline RCM detector panel has an **Auto-inject when RCM is detected** checkbox. It is off by default, and your choice is saved in `auto_inject_rcm.json`. When it is on, the quick-inject payload is sent once each time a Switch freshly enters RCM with libusbK ready, and only when no dialog or injection is running. It does not repeat until the Switch disconnects and reconnects.
- **Fix SD Archive Bits.** A new **Fix SD Archive Bits** button next to **Backups…** clears the Archive attribute on `atmosphere`, `bootloader`, `switch`, `ultimate`, `config`, `sept` and root `.bin`/`.ini` files on the connected SD card. It never touches the `Nintendo` folder. It runs in the background, so the eject button shows red **Busy — Do Not Unplug** while it works, and it reports how many files and folders it repaired, or **All archive bits already clean**.

## What's new in v1.5.8

- **See-through offline RCM detector.** The RCM detector panel in the "Not connected" empty list now has a 50% transparent background, while its text and buttons stay crisp.
- **Quick-inject button next to Inject Payload.** The offline RCM panel now has a one-click button to the left of the big **Inject Payload** button. It is the same height and font, and it turns gray when RCM is not ready and green when RCM is detected with libusbK ready. By default it reads **Inject Hekate**. If your last successful injection (from any inject button) was a different `.bin`, such as `fusee.bin`, it reads **Inject fusee** instead, as long as that file still exists. Your choice is saved in `last_payload.json`. Progress, success and errors show in the panel.
- **Always the latest Hekate.** Before Hekate is injected from any place in the app (the quick-inject button, the Inject Payload dialog, or Start from Unmodded Step 2, Step 3 and the banner), the app checks GitHub for the latest Hekate release. It gives up after a short wait and uses the saved Hekate `.bin` if you are offline. While it checks, the status line next to the inject button shows **Checking for updates…**.
- **Fresh data after injecting.** After any payload injection, the app clears old cached Switch firmware and SSBU values and runs a new connection and remote-sources/version check. The header keeps showing red **Not detected** until the Switch actually connects, then shows freshly read values.
- **No stale versions while offline.** When the Switch is disconnected or offline, the header shows **Switch firmware: Not detected** and **SSBU: Not detected** in red instead of old cached values.
- **Smash heartbeat colors.** The heartbeat is green when Smash is off and red when Smash is running, unknown, unreachable or offline.
- **Darker Offline Push.** The **Offline Push** button is now a deeper blue (`#1E4D8C`) with white text, so it stands out from the brighter blue **Push Updates to Switch** button.

## What's new in v1.5.7

- **Live RCM detector in the "Not connected" empty list.** When no Switch SD card or Wi-Fi connection is detected, the empty mod list now shows a live RCM detector panel directly under the big **Get Started / Start from Unmodded Switch** and **How to Connect?** buttons. It uses the same USB RCM and libusbK detector as the Start from Unmodded wizard. It only checks while the empty state is showing, and skips checks while the window is minimized or a dialog such as Start from Unmodded or Inject Payload is open.
  - **No RCM:** red **RCM not detected**, with "Plug in your Switch while in RCM mode to inject a payload."
  - **RCM without libusbK:** amber **RCM detected — APX driver needed**, with an **Install APX Driver** button that runs the same one-click installer as the wizard.
  - **RCM with libusbK ready:** green **RCM detected (libusbK ready)**.
  - The big **Inject Payload** button in the panel is always visible. It is grayed out and disabled until RCM is detected with libusbK ready, then turns bright green and enabled. Clicking it opens the Inject Payload dialog.
  - The whole panel hides together with the empty state once a Switch SD card or Wi-Fi connection is detected.

## What's new in v1.5.6

- **Header connection status shows its full message again.** In 1.5.5 the SD / Wi-Fi connection status in the header was cut off to a few characters. The width limit for that label was measured from the small row holding the label, and that row shrinks to fit the label, so the limit kept shrinking on every layout pass (down to about 38px). The connection status (with **Change Target**) now sits on its own bottom row of the header, next to the green status text, spanning the left and middle header columns. Long messages show in full on one line, and a very long message wraps onto a second line instead of being cut off. The full text is also in the tooltip. The header stays compact (about 110px, under the 112px limit, at 1366px) on both the Switch Mods and Smash Mods pages.
- **Three-state "⏏ Safely Eject SD Card" button with a do-not-unplug warning.** Green and enabled when an SD card is connected and nothing is running. Red with white text, disabled, and showing **⚠ Busy — Do Not Unplug** while a scan, push, install or other operation is running with an SD card connected; its tooltip says "Operation in progress — do not unplug your Switch or SD card until it finishes." Gray and disabled, with the normal label, when no SD card is detected (Wi-Fi or Offline). Step 4's **⏏ Safely Eject** button turns red and disabled while busy too, and shows the do-not-unplug warning on the SD panel. Both return to green when the operation finishes.

## What's new in v1.5.5

- **Big Inject Hekate button on the pinned RCM detector panel.** The Start from Unmodded wizard's pinned RCM bar now has a large green **Inject Hekate** button on its right side. It shows on Step 2 and Step 3, and is hidden on Step 1 and on Step 4 (where the whole bar is hidden). It is enabled only when the Switch is detected in RCM with the libusbK driver ready; otherwise it is disabled with a tooltip explaining what is missing.
- **Inject from Step 2.** Clicking the banner's **Inject Hekate** on Step 2 or Step 3 runs the same Hekate injection as before (cached or freshly downloaded Hekate .bin through libusbK), shows progress and the result in the banner, and on success goes straight to Step 4.
- **Cleaner pinned RCM bar.** The smaller **Install APX Driver** button and its **✓ Already installed (libusbK)** label were removed from the pinned bar to make room for the big Inject Hekate button. Both remain in the Step 2 and Step 3 driver panels and in the standalone Inject Payload dialog.
- **Blue Step 4 Wi-Fi button.** **Set Up Wi-Fi (How to Connect?)** on Step 4 now uses the blue primary button style with white text so it stands out.
- **Step 4 "⏏ Safely Eject" button.** Inside the "Switch SD card detected" panel on Step 4, a green **⏏ Safely Eject** button now sits on the far right of the action row next to **Open Starter Essentials…**. It appears only while a Switch SD card is detected, runs the same safe-eject helper and safety checks (never C:\, fixed drives or sub-folders) as the main window, counts as a safe eject so the unexpected-disconnect reminder does not appear, and shows the confirmation or error right on the Step 4 panel.
- **Main window "⏏ Safely Eject SD Card" button.** The old small **⏏ Eject SD** button is now a big, tall green **⏏ Safely Eject SD Card** button placed to the right of the **Offline Push** / **Start from Unmodded** stack, spanning the combined height of both. It stays in its header slot at all times: green and enabled while a Switch SD card is connected, and grayed out and disabled on Wi-Fi, Offline, or while a scan or push is running.

- **Big 'Get Started / Start from Unmodded Switch' and 'How to Connect?' buttons when no Switch is connected.** The empty mod list's "Not connected" message now has two large side-by-side buttons underneath it: **Get Started / Start from Unmodded Switch** opens the Start from Unmodded wizard, and a matching-size **How to Connect?** right beside it opens the How to Connect? guide. Both disappear once a Switch SD card or Wi-Fi connection is detected and the list fills in.
- **How to Connect? "Not modded yet?" text moved inline.** At the bottom of the How to Connect? dialog's Wi-Fi tab, the **Not modded yet?** question now sits on the same row, immediately to the left of the **Open Start from Unmodded…** button, vertically centered beside it.

## What's new in v1.5.4

- **Step 4 of the Start from Unmodded wizard no longer shows the pinned RCM status bar.** By Step 4 the Hekate payload has already been sent and the Switch is in Hekate, so the RCM bar was redundant. It is hidden on Step 4 and comes back when you step Back to Step 3 (it stays visible on Steps 1-3).
- **Step 1 unpatched checkboxes stay in sync.** Checking the bottom **I confirmed my Switch is an unpatched V1 model** box now also ticks **I already know my Switch is unpatched / modded (skip serial check)**, which collapses the serial input and turns the panel green; unchecking either box unchecks the other and expands the serial input again. If you typed a serial that the offline checker confirmed as Unpatched, that confirmation is kept and the serial row you typed in is never collapsed automatically.
- **Step 4 Done button.** Once the Switch SD card is detected on Step 4, a primary **Done** button appears at the bottom-right of the wizard. It stays hidden until the SD card is detected. Clicking **Done** closes the wizard, and the main window immediately re-checks the connection and scans so it picks up the detected Switch SD card.
- **Inject Payload dialog shows when the APX driver is already installed.** A compact green **✓ Already installed (libusbK)** label appears right next to **Install APX Driver** when the connected Switch in RCM uses libusbK, or, when the Switch is not plugged in, when this PC already has the libusbK APX driver (a previously seen APX device uses the libusbK service and libusbK.dll is present). With WinUSB or another driver the label is not shown. **Install APX Driver** stays available to reinstall or repair the driver. The same label now appears beside **every** Install APX Driver button in the Start from Unmodded wizard too: the pinned RCM banner and the Step 2 and Step 3 driver panels.

- **Step 4 Wi-Fi setup shortcut.** The end of Step 4 now has a small row, **Want to manage mods wirelessly over Wi-Fi next?**, with a **Set Up Wi-Fi (How to Connect?)** button. Clicking it closes the wizard and opens **How to Connect?** directly on the **Wi-Fi (FTP)** tab.

- **Eject SD button.** While the active target is an SD card, a compact **⏏ Eject SD** button appears next to the connection label. It is hidden on Wi-Fi and Offline and disabled while a scan, push or install is running. It refuses C:\, the Windows drive, non-removable drives and anything that is not a drive root, and safely ejects in the background (Windows lock + dismount + eject, falling back to the Shell Eject verb). If something still has a file open on the card, it says so instead of failing silently. On success the header switches to Offline (or Wi-Fi if the Switch answers) and confirms the card is safe to unplug.
- **Reminder after an unexpected SD removal.** If the SD card disconnects without **⏏ Eject SD** being used, the status line (and the disconnected message) shows a gentle, non-blocking tip to use Eject SD or Windows Safely Remove next time. After a successful safe eject, the reminder is suppressed and the safe-eject confirmation is shown instead.

## What's new in v1.5.3

- **Step 2 RCM GIF colors fixed.** In 1.5.2 the looping RCM jig and paperclip animations showed a rainbow / neon color cast because the GIF files themselves carried a corrupted 64-color palette. Both GIFs were re-encoded from the clean lossless source clips with a 256-color ffmpeg palette, keeping the same 340x192 size, frame timing and the doubled 2.8 s insertion and 3.0 s button-press holds.
- **APX driver and payload injection moved from WinUSB to libusbK.** Microsoft WinUSB rejects control transfers larger than 4,096 bytes, so the final 0x7000-byte trigger transfer failed with "the payload was sent but the final trigger transfer failed". The one-click **Install APX Driver** now installs libusbK (libwdi -t 2, the same driver TegraRcmGUI uses), and injection goes through libusbK.dll, which supports the full 0x7000-byte trigger. The pinned RCM banner is green (**RCM Detected — Ready to Inject**) only when libusbK is bound; if WinUSB, no driver, or another driver is bound it turns orange and offers **Install APX Driver**. If libusbK.dll is missing, injection says to click **Install APX Driver**.

## What's new in v1.5.2

- **RCM injection fix (WinUSB device lookup).** 1.5.0 enumerated USB device interfaces with a NULL interface-class GUID, which Windows SetupAPI always rejects (`ERROR_INVALID_PARAMETER`), so injection failed with "Windows offers no USB device interface for it that this app can open" even when WinUSB was bound. 1.5.2 reads the interface GUIDs Windows registered for the APX device (`DeviceInterfaceGUIDs` / `DeviceInterfaceGUID` under `HKLM\SYSTEM\CurrentControlSet\Enum\USB\VID_0955&PID_7321\<instance>\Device Parameters`), adds the standard USB device interface GUID, and enumerates each with its real GUID.
- **Install APX Driver in the pinned banner.** When the pinned banner shows **APX Connected — Driver Needed**, a clickable **Install APX Driver** button appears right inside it on every step, running the same one-click libwdi installer.
- **Status text below the big button.** The green loading / status text now sits directly below **Push Updates to Switch** / **Install Starter Essentials**, where it has the full left-column width, instead of being cut off beside Offline Push and Start from Unmodded. The header height stays the same whether or not a message is shown.
- **Select Switch Target.** When more than one Switch source is available at once (an SD card plus a Switch over Wi-Fi, or several SD cards), a dark-glass **Select Switch Target** dialog asks which one to use, and a **⇄ Change Target** button appears next to the connection label while several sources are present. The connection label names the source: **SD Card (D:\)** or **Switch Wi-Fi (IP)**.
- **Step 2 animations.** The Step 2 RCM jig and paperclip pictures are now looping animated GIFs showing each one sliding down the right rail, and the bottom of the Method A panel has a **Buy an RCM jig (Amazon)** link plus a note that an RCM Loader is optional.
- **Step 1 unpatched-V1 check.** Step 1 starts with a warning that only unpatched V1 units can be modded through RCM, plus a built-in **offline** serial checker: type the serial from the bottom of the Switch and a live badge shows **Unpatched — Ready for RCM**, **Possibly Patched — Safe to test RCM injection**, or **Patched — Modchip required**. An unpatched result ticks **I confirmed my Switch is an unpatched V1 model** automatically. **I already know my Switch is unpatched / modded (skip serial check)** lets experienced users skip it.

## What's new in v1.4.38

- **Live Switch connection / offline status:** the connection label in the top header (Switch Mods and Smash Mods pages) now updates by itself. A lightweight background check runs every 7 s, and right away when the app window is activated again if the last check is more than 3 s old. Before, the label only changed after a scan, ping or script run, so after undocking the Switch it could keep saying "Connected" for a long time.
  - **Wi-Fi FTP:** a fast TCP connect (900 ms timeout) to the last known Switch address and FTP port; the socket is closed immediately, with no FTP login. Two failed checks in a row are needed to change Connected to Offline, so a short Wi-Fi hiccup does not make the label flicker, and an undocked Switch shows Offline within about 15 s. The first successful check changes Offline back to Connected.
  - **SD card:** if the SD card drive the last scan used is removed or unplugged, the label changes to Offline right away, or to "Connected at ..." if the Switch answers over Wi-Fi FTP.
  - The check runs off the UI thread, never overlaps itself, and is skipped while a scan, update, install, toggle, push or ping is running, so it never replaces an active progress message. The connection label stays on one line (ellipsis, full text in the tooltip), so it never makes the header taller at 1366px or 1040px.
- New `--test-v1438` self-test suite; all 38 suites pass (438 checks).

## What's new in v1.4.37

- **Profile selector in `+ New Workspace`:** the New ARCropolis Workspace dialog now has a dark **Profile:** dropdown near the top listing every Switch user profile found on the SD card / FTP (`ultimate/arcropolis/config/<uid>/...`), labeled like the main ARCropolis picker (`Profile N (…tail)`), with its workspace count, `(Latest)` for the newest profile and `(current)` for the selected one. It defaults to the currently active profile (and is still shown when there is only one). Switching profile updates the destination preview and the "Copy Current Workspace" source, and duplicate-name checks run against the chosen profile's workspaces. **Create Workspace** writes the new workspace into the chosen profile's folder and selects it in the ARCropolis dropdown.
- **Header no longer grows for long status messages:** long green status / last-action messages next to **Offline Push** (for example after creating a workspace) no longer widen the left header column, so the top header keeps its height. The message stays on one line with an ellipsis, and hovering shows the full text.
- **Compact Fresh ftpsrv panel:** the **Fresh ftpsrv sysmodule** card in **How to Connect?** no longer keeps an empty status line at the bottom; the status appears only when there is a message, and the card hugs its buttons with balanced padding.
- New `--test-v1437` self-test suite; all 37 suites pass (430 checks).

## What's new in v1.4.36

- **Credits button:** a dark-glass **Credits** button now sits directly to the left of **Support Me** on the top row of the top-right header on both the Switch Mods and Smash Mods pages (`Credits` | `Support Me`, with `GitHub: MoonyTwice` and `Discord: MoonySB` right-aligned below). It fits at 1366px and 1040px without colliding with the title, and it stays enabled while a page is loading/scanning and during SD/FTP writes.
- **Credits dialog:** clicking **Credits** opens a scrollable dark-glass **Credits — Switch Mods Auto-Updater** dialog with **Created by: MoonyTwice** (links to GitHub `twoonymice`, Ko-fi `moonytwice`, and `Discord: MoonySB`, which copies the handle), **Switch CFW, Sysmodules & Overlays** (Atmosphère, Hekate, Ultrahand Overlay, nx-ovlloader, ftpsrv, sys-patch, Horizon-OC, SwitchUpdater.ovl & Switch Updater HUD) and **Super Smash Bros. Ultimate Modding & Ecosystem** (ARCropolis, Skyline, Smashline, GameBanana, Training Modpack, SSBU Online Deluxe, Ultimate Latency, MoonyDetect — inspired by SableDetect by nerf_0). Every project links to its GitHub / site page. **Close** or **Esc** dismisses it.
- New `--test-v1436` self-test suite; all 36 suites pass.

## What's new in v1.4.35

- **Fewer grayed-out buttons while a page loads:** on both the Switch Mods and Smash Mods pages, a page load / scan / update check now only grays out **Check for Updates**, **Scan Switch / SD**, **Push Updates to Switch** / **Offline Push**, **Ping Switch Wi-Fi**, **Sync Metadata…** and the category **Link Unlinked** buttons. **Browse Mods**, **Install from File/Folder…**, **Install from Link…** / **Install Mod from Link…**, **Open SD Card**, **How to Connect?**, **Payloads / TegraRcmGUI**, the page switcher, Settings, Backups and **Cancel** stay usable.
- **During an actual SD/FTP write** (install, update, uninstall, push), competing write buttons and row Update / Uninstall / Toggle buttons are grayed out so two writes never collide, while read-only controls (Browse Mods, Open SD Card, How to Connect?, Payloads / TegraRcmGUI, Settings, page switcher) stay enabled.
- **Installing while a scan is running:** the install dialog opens right away; when the SD/FTP access begins, the running background scan is cancelled cleanly (its stale results are ignored) and the main window is marked as writing until the install finishes.
- **Link Unlinked** category buttons no longer end with an ellipsis (`Link Unlinked (N)`).
- **How to Connect? → fresh ftpsrv sysmodule:** new **Install ftpsrv to SD Card** (downloads the latest official `ITotalJustice/ftpsrv` Switch sysmodule `switch_sysmod.zip` and extracts `atmosphere/contents/420000000000011B/` onto the detected Switch SD card, or a folder you choose), **Download ftpsrv Zip** (saves the zip plus a ready-to-copy SD card folder), and a link to the ftpsrv releases page. Runs in the background with status shown in the dialog; stock upstream files only, and an existing `sd:/config/ftpsrv/config.ini` is never overwritten.
- New `--test-v1435` self-test suite; all 35 suites pass.

## What's new in v1.4.34

- **Browse Mods (Smash) Wi-Fi Safe badges fixed:** in 1.4.33, background GameBanana enrichment updated each card's details line in place but never refreshed the card's Wi-Fi badge, so cards stayed on `Wi-Fi Unknown`. Each card now keeps a reference to its badge, and enrichment updates the badge text, colors and tooltip in place (no list rebuild, scroll position kept). The same in-place refresh applies to the `Online Risk:` badges on Browse Mods (Switch).
- **Live GameBanana Wi-Fi data:** GameBanana's ProfilePage JSON no longer includes `_bIsWifiSafe`. Wi-Fi safety is now read from GameBanana's `Wifi Safe` tags (`Wifi Safe`, `Wi-Fi safe: Yes`, `Wifi-Safe: No`) and from explicit statements in the mod description (`WiFi Safe`, `NOT wifi safe`; mixed statements are ignored). If nothing explicit is found, mods in cosmetic GameBanana categories (Skins, UI, Music Packs, Effects, Animation, ...) are shown as `Wi-Fi Safe`; movesets / gameplay mods stay `Wi-Fi Unsafe`.
- **Enriched lists are saved back to the per-mode disk cache**, and cached Smash lists are re-assessed when loaded, so reopening Browse Mods (Smash) shows the Wi-Fi labels right away instead of flashing `Wi-Fi Unknown`.
- New `--test-v1434` self-test suite; all 34 suites pass.

## What's new in v1.4.33

- **GitHub badge between `Support Me` and `Discord: MoonySB`:** the top-right header on both the Smash Mods and Switch Mods pages now stacks `Support Me` (Ko-fi), then `GitHub: MoonyTwice` with a clean flat white GitHub Octocat vector icon, then `Discord: MoonySB` with the hover-animated MoonySB avatar. Clicking `GitHub: MoonyTwice` opens `https://github.com/twoonymice` in your browser.
- **Browse Mods (Switch) opens instantly and stays scrollable:** each sort tab (Most Starred (All-Time), Hot / Trending, Recently Updated) is saved to a per-mode disk cache after a successful live load. Reopening the window, even after restarting the app, shows the saved list right away. A saved list older than its TTL (6 h for Most Starred (All-Time), 45 min for Trending / Recently Updated) is still shown instantly and refreshed silently in the background; `Refresh` always pulls a fresh list.
- The card list is now a virtualized `ListBox` (recycling, pixel scrolling, no outer `ScrollViewer`) instead of a `StackPanel` inside a `ScrollViewer`. Cards stream in, in small chunks at background priority, and background enrichment updates each card's details in place instead of rebuilding the list, so the scroll position stays put.
- New `--test-v1433` self-test suite; all 33 suites pass.

## What's new in v1.4.32

- **Discord badge under `Support Me`:** a circular profile picture of the animated MoonySB Discord avatar sits directly under the `Support Me` (Ko-fi) button in the top-right header on both the Smash Mods and Switch Mods pages, with the label `Discord: MoonySB` next to it. The avatar GIF is embedded in the `.exe` (80x80, all 104 frames, original 30 ms frame delays), so it works fully offline.
- At rest the badge shows the static first frame with no timer running. When the pointer hovers over the badge, the GIF animates with its real frame delays using a lightweight timer over pre-decoded, frozen frames (decoded once on a background thread). When the pointer leaves, the animation stops and the badge returns to the first frame.
- Clicking the badge copies `MoonySB` to the clipboard and briefly shows `Copied!`.
- **Support Me** now opens `https://ko-fi.com/moonytwice` (the renamed Ko-fi page).
- New `--test-v1432` self-test suite; all 32 suites pass.

## What's new in v1.4.31

- **Row hover highlight fixed (Smash Mods & Switch Mods):** hovering a table row now paints a clearly visible translucent light-blue wash with a light-blue border, and the row returns to its normal / alternating dark background when the pointer leaves. In v1.4.27–v1.4.30 the hover style never showed because WPF's `DataGridRow` lets the grid's `RowBackground` / `AlternatingRowBackground` override style-trigger backgrounds; the hover is now applied as a local value on mouse enter/leave, which takes precedence. Selected rows keep their selection color.
- **Browse Mods (Switch) responsiveness:** background enrichment (latest release tags) no longer rebuilds the whole card list after every item. Updates are batched (about once per 400 ms), skipped while you are scrolling, keep the scroll position, and stop when the dialog closes. GameBanana thumbnails use at most 3 concurrent downloads/decodes and are cancelled on close.
- **Browse Mods (Switch) risk badges** now read `Online Risk: [Low]`, `Online Risk: [Caution]`, `Online Risk: [High / Offline]` (or `[Unknown]`) with a tooltip explaining the level.
- **Support Me** now opens `https://ko-fi.com/moonytwice`.
- New `--test-v1431` self-test suite (31 suites).

## What's new in v1.4.30

- **ARCropolis Thumbnail & Description Sync (`preview.webp` + `info.toml`):** pull thumbnails and descriptions straight from linked GameBanana pages and write ARCropolis-native `info.toml` (UTF-8 without BOM, proper TOML escaping, HTML-cleaned descriptions, canonical ARCropolis category mapping, preserving unknown keys & sections when merging) and `preview.webp` (pure managed VP8L lossless WebP encoder built right into the single `.exe` with zero external runtime dependencies, automatically resized cleanly from PNG/JPEG/BMP/GIF).
- **Per-mod Preview & Edit Dialog:** right-click any GameBanana-linked Smash ARCropolis mod and choose **`Sync ARCropolis Metadata (info.toml & preview.webp)…`** to preview the thumbnail (switch between available GameBanana preview images or load a custom local image), edit `Display Name`, `Authors`, `Version`, `Category`, and `Description`, toggle `Write preview.webp` / `Write info.toml` (with existing/missing indicators), and either **Cancel** (zero writes) or **Save to Mod Folder** over SD or FTP.
- **Batch `Sync Metadata…` Dialog:** compact dark button on the Smash Mods toolbar listing all GameBanana-linked ARCropolis mods with `info.toml` / `preview.webp` status, defaulting to **Fill Missing Only** (with an optional **Overwrite existing metadata** checkbox), live progress bar, and **Cancel** support.
- New `--test-v1430` self-test suite; all 30 suites pass.

## What's new in v1.4.29

- **Bigger page icons beside the top-left titles:** a 28px version of the flat white Smash cross-circle logo sits directly to the left of the **Smash Mods Auto-Updater** title, and a 28px version of the handheld icon sits directly to the left of the **Switch Mods Auto-Updater** title (the page-switcher button icons are 16px). Both are vertically centered with clean spacing and fit at 1366px without crowding the page switcher, `How to Connect?`, or the top-right `Support Me` button.
- **ARCropolis Workspace (Preset) Creator:** a compact `+ New Workspace` button right beside the `ARCropolis:` dropdown on the Smash Mods page opens a dark dialog. Enter a workspace name (validated: not empty, no duplicate names, no characters ARCropolis or the SD card can't store), and choose the starting mod list: **Empty**, **Copy Current Workspace**, or **Wi-Fi Safe Mods Only**. The workspace is written in ARCropolis's native format (`workspace_list` maps the new name to a preset file with the same name, and that preset file is a JSON array of hash40 values), existing ARCropolis config files are backed up first, and the new workspace is added to the dropdown, selected, stored in the local preset cache, and the Smash Mods table refreshes in place. The Switch's active in-game workspace (`workspace` file) is not changed.
- **ARCropolis dropdown fix:** the closed dropdown now always shows the explicitly selected profile/workspace.
- New `--test-v1429` self-test suite; all 29 suites pass.

## What's new in v1.4.28

- **Google Drive–style full-window Drag-and-Drop Mod Installer (both pages):** dragging any file or folder over the window shows a full-window translucent blue glass overlay with a glowing blue perimeter border, centered upload icon, and drop prompt. Dropping auto-detects ARCropolis Smash mod folders/archives (`.zip`/`.7z`/`.rar`), Skyline `.nro` plugins, Tesla `.ovl` overlays, Switch homebrew `.nro` apps, and SD-root `.zip` packages (`atmosphere/`, `switch/`, `ultimate/`, `bootloader/`).
- **Pre-install conflict check & dark Confirmation Preview Dialog:** checks conflicts and overwrites before copying anything, displays the detected mod name, type, target destination, any conflicts/warnings, and (for ARCropolis mods) an optional checkbox to enable the mod in the active ARCropolis profile right away. Cancel aborts with zero changes; Install copies/extracts, updates the active preset if checked, and refreshes the mod list in place.
- **Light-blue `Install from File/Folder…` toolbar button:** placed right before `Install Mod from Link…` on Smash Mods and right before `Install from Link…` on Switch Mods, feeding into the exact same auto-detect, conflict-check, and confirmation-preview installer flow.
- **`Support Me` (Ko-fi) button:** compact button with a Ko-fi heart/coffee icon and rose/coral accent in the top-right corner of the top header section on both pages, opening `https://ko-fi.com/moonytwice`.
- **Pairwise `Enable All` conflict check:** `Enable All` now also detects conflicts among disabled mods being enabled together, even when all mods in the category start disabled.
- New `--test-v1428` self-test suite; all 28 suites pass.

## What's new in v1.4.27

- **Two search bars in Browse Mods (both pages):** a prominent global **Search** bar in the top-right of the Browse Mods header (search box + `Search` + `Clear`). Enter or `Search` runs a live online search across all Super Smash Bros. Ultimate mods on GameBanana (not limited to any category) or Switch homebrew/plugins on GitHub, showing up to 20 results with the same thumbnail cards, click-to-expand lightbox, safety badges and `Install`/`Installed` buttons. `Clear` returns to the Popular Top 20 list. A second **filter** box right under the category/sort tabs live-filters the currently displayed list as you type (no network) and has a quick `✕` clear button. All inputs stay dark-themed.
- **Category `Uninstall All`:** a red `Uninstall All` button after `Enable All`, `Disable All` and `Link Unlinked (N)…` on each category header (shown when the category has uninstallable mods; clicking it never collapses the category). It opens a high-contrast warning listing the category name, exact count and mod names before anything is deleted. Cancel changes nothing. Confirm removes only that category's uninstallable mods (protected core CFW items such as Atmosphère and Hekate are kept), removes uninstalled ARCropolis mods' hash40s from the ARCropolis presets, and removes the rows in place without a full rescan.
- **`Enable All` conflict warning verified:** on Smash Mods, `Enable All` checks the mods it would enable against the active ARCropolis workspace and shows the conflict warning first when conflicts would appear (Cancel enables nothing; Enable Anyway proceeds).
- **Row hover highlight:** hovering a row on Switch Mods or Smash Mods shows a File Explorer-style translucent light-blue wash (same ~row transparency) with a subtle light-blue accent border; text, badges, icons and buttons stay fully opaque.
- New `--test-v1427` self-test suite (11 checks); all self-test windows stay hidden off-screen.

## What's new in v1.4.26

- **Honest `Loading…` ARCropolis toggles:** Smash `/ultimate/mods/` rows show a disabled `Loading…` in `Toggle` (and `Conflicts`) until the selected ARCropolis profile/workspace preset is genuinely known (local preset cache or live Switch read), never a false `Disable`. When the live read finishes, every row's `Toggle` and `Conflicts` reconcile in place without switching profiles.
- **Instant ARCropolis profile switching:** every profile/workspace preset hash40 set is cached locally in `arc_preset_cache.json` (updated on every live read and after every Enable/Disable). Switching the `ARCropolis:` dropdown never reads the Switch on the UI thread: cached presets apply instantly, then a background refresh updates only if something changed; uncached presets show `Loading…` while fetched in the background. `Cancel` during loading reverts toggles to the last known cached state (or `—` if never loaded).
- **Category header buttons:** each category header shows `Enable All`, `Disable All` and `Link Unlinked (N)…` right beside the category name. `Enable All` is disabled when everything is already enabled, `Disable All` when everything is already disabled, and both while presets are `Loading…`. For ARCropolis categories, they update only the selected profile/workspace preset in one batched write with one automatic backup (with the conflict warning before `Enable All` when conflicts would appear). Clicking these buttons never collapses the category.
- **Browse Mods spotlight button:** luminous violet → magenta → amber gradient, gold border, soft glow and a vector sparkle icon next to bold white text, brighter on hover, clean dark disabled state. Moved right after `Install Mod from Link…` (before `Check Conflicts`) on Smash Mods and before `Install from Link…` on Switch Mods.
- New `--test-v1426` self-test suite (13 checks); all self-test windows stay hidden off-screen.

## What's new in v1.4.25

- **Cancel button for scans and update checks (both pages):** while an update check or SD scan is running on Switch Mods or Smash Mods, a dark **Cancel** button appears right beside the loading progress bar and stays enabled. Clicking it cancels the run's `CancellationTokenSource` so background FTP/SD/GitHub/GameBanana work stops at its next check and late results are ignored, restores every `Loading…` cell in `Latest` / `Status` / `Compatibility` to its cached value (or a clean `Cancelled` / `—` when there is no cached value), hides the progress bar and Cancel button, logs the cancellation, and re-enables the toolbar buttons immediately. The background Smash conflict scan is cancelled too. The next scan or check starts with a fresh token.
- New `--test-v1425` self-test suite (9 checks); all self-test windows stay hidden off-screen.

## What's new in v1.4.24

- **Global dark ComboBox + ComboBoxItem styling:** the ARCropolis profile/workspace dropdown, Status filter, Settings dropdowns (including editable) and Install Mod from Link dropdowns now use one dark style: dark closed box with subtle border, crisp light text and readable arrow; dark dropdown popup and items (never white), clear hover/selected highlight, and muted dark disabled styling. The Install Mod from Link file picker no longer forces black text.
- **ARCropolis dropdown always shows a selection:** when no saved choice exists, the newest profile's active workspace is auto-selected and labelled `(Latest)`; a saved choice still wins. The closed box always draws the selected label in light text.
- **Light-blue glass category headers:** collapsible category header rows (Cosmetic Mods, Smash Plugins, Sysmodules, …) use a soft translucent light-blue tint (#2E7DC3FF) with a subtle light-blue border (#5F91D2FF) and crisp ice-white titles (#EEF7FF).
- **Disabled ARCropolis mods keep normal columns:** mods disabled in ARCropolis keep their real Compatibility (e.g. `SSBU 13.0.5 (ARCropolis)`), show `Installed` (or the installed version) in Installed, and keep their normal Status (Installed / Up to date / …). The Toggle column (Enable vs Disable) shows the disabled state.
- **Slightly more space between toolbar rows:** wrapped top toolbar button rows on both pages now have a very slight 5px vertical gap so they no longer look like they touch.
- New `--test-v1424` self-test suite (13 checks); all self-test windows stay hidden off-screen.

## What's new in v1.4.23

- **Instant offline-first mod loading & progressive background online checks (both pages):** both **Switch Mods** and **Smash Mods** now populate the full mod list immediately from the local cache (`mod_list_cache.json`) and Switch SD listing without waiting on GitHub or GameBanana APIs first, so you can immediately browse, search, filter, sort, toggle Enable/Disable, uninstall, and link sources while online checks run. Columns waiting on online data (`Latest`, online `Status`, and online-dependent `Compatibility`) show `Loading…` while the progress bar remains visible, and fill in smoothly in place without resetting scroll position, collapsed categories, filter/search state, or column sort.
- **Opt-in background `Deep Scan` + 2-page switcher in Link Source / GameBanana candidate dialogs:** both `GameBananaCandidatesDialog` (Smash `/ultimate/mods/`) and `LinkSourceDialog` (Switch Mods / Smash Plugins) now include an opt-in **`Deep Scan`** button that runs in the background (non-blocking) with a progress bar and **Cancel** button in the main app. For Smash `/ultimate/mods/`, Deep Scan inspects actual mod files (`info.toml`, `config.json`, `fighter/<name>/cXX`, `stage/<name>`, `sound/bank/bgm/...`, `ui/replace/...`, readme/author) and queries GameBanana across `Mod`, `Wip`, and `Sound`. For Switch Mods / Smash Plugins, Deep Scan extracts deeper NRO/OVL strings, URLs, and symbols and checks GitHub release-asset filenames. When Deep Scan finishes, the candidate dialog automatically opens on **Page 2 (`Deep Scan Results`)** with match-reason badges and a clear switcher back to **Page 1 (`Quick Match`)**.
- **Global dark disabled-button fix:** fixed the WPF `Button` ControlTemplate/Style globally so disabled buttons (`IsEnabled="False"`) cleanly gray out with a dark muted background, subtle border, and readable dimmed foreground text with zero bright whiteout.
- **Another ~10% mod list opacity reduction:** reduced the mod list panel and row/alternating-row/category-header background opacity by another ~10% (panel alpha 120 → 95, rows 65, alternating rows 52, category headers 65) so more custom background artwork shows through while keeping all text, badges, icons, and buttons 100% opaque.
- **Bundle-safe auto-linker & partial-bundle update guard:** bulk category auto-linking preserves existing bundle metadata (`Mode = "bundle"`, `BundleId`, `MemberFile`), automatically groups any 2+ bulk-matched rows resolving to the same GitHub repo or same GameBanana mod/pack ID into a shared bundle, and flags/unchecks any individual sub-mod that shares a bundle with other installed mods. Updating any individual member of a GitHub or GameBanana bundle keeps whole-bundle update as the default and displays an explicit mismatch/conflict confirmation warning if you choose to update only one member.
- **Hidden off-screen self-test windows:** all WPF windows opened during automated `--test-*` runs stay completely hidden off-screen (`ShowInTaskbar=false`, `ShowActivated=false`, `Left=-32000`, `Top=-32000`, `Opacity=0`).

Self-tests: 297/297 passing across all 23 suites (including 11 new v1.4.23 tests). `SwitchUpdater.ovl` and `libswitch_updater_hud.nro` are unchanged from v1.4.15.

## What's new in v1.4.22

- **ARCropolis profile/workspace dropdown loads early:** the last-discovered ARCropolis profile/workspace choices are cached locally in `ui_prefs.json` (`arc_profile_choices`). On startup and whenever you switch to **Smash Mods**, the **ARCropolis:** dropdown is filled from that cache immediately, before any scan starts, when more than one profile/workspace was seen before. A lightweight background read of `/ultimate/arcropolis/config/` then runs first (before crawling `/ultimate/mods/`) on startup, when switching to Smash Mods, and when a scan or conflict scan starts, and updates the dropdown and cache as soon as it finishes. The conflict detector reuses that freshly read profile data instead of reading it again.
- **Enable / Disable follows the selected ARCropolis profile & workspace:** for ARCropolis mods in `/ultimate/mods/`, a mod is shown **Enabled** only if its folder is not dot-prefixed and its `hash40("sd:/ultimate/mods/<folder>")` is listed in the selected workspace's preset file; otherwise it shows **Disabled** with an **Enable** button. Switching the **ARCropolis:** dropdown updates both the toggle states and the Conflicts column of all Smash mod rows in place (no rescan).
- **Toggle writes to the selected ARCropolis preset:** **Disable** removes the mod's hash40 from only the selected workspace's preset file (the folder stays in place, other profiles/workspaces are untouched). **Enable** keeps the pre-Enable conflict warning (checked against the mods enabled in that workspace), un-dots a leading-dot folder if needed, and adds the hash40 back in the compact JSON array format ARCropolis writes (`[h1,h2,...]`). The previous preset file is backed up locally first (Backups…, retention cap applies). Skyline plugins still use `temporarily disabled/`. If no ARCropolis preset exists yet (fresh SD card) or legacy discovery is on, the previous folder toggle is used.
- Verified at 1366 px: with the ARCropolis dropdown visible, every Smash Mods toolbar/filter element stays inside the window with no clipping or horizontal overflow.

Self-tests: 273/273 passing across all 22 suites (including 7 new v1.4.22 tests). SwitchUpdater.ovl and libswitch_updater_hud.nro are unchanged from v1.4.21.

## What's new in v1.4.21

- **Browse Mods on Smash Mods (live from GameBanana):** a **Browse Mods** button on the Smash Mods toolbar opens a dark-glass browser with the live Top 20 Super Smash Bros. Ultimate mods from GameBanana API v11. Ranking toggles: **Hot / Trending** (GameBanana Top Subs for today / this week / this month, topped up with the most-liked mods added in the last 7 days), **Popular (Month)** (mods added in the last 30 days, ranked by likes), **All-Time Popular** and **Most Downloaded** (`Mod/Index` `_sSort=Generic_MostDownloaded`), **Most Liked** (`Generic_MostLiked`), **Recently Updated** (`Generic_LatestUpdated`) and **Newest** (`Generic_Newest`). Each card shows a clickable thumbnail (opens the ~90% image lightbox), mod name, creator, likes / views / downloads, category, Wi-Fi Safe badge, open-in-browser link, and **Install** (opens Install Mod from Link with the GameBanana URL pre-filled and fetched, so the usual Wi-Fi safety and conflict warnings apply) or **Installed** when the mod is already on the Switch.
- **Browse Mods on Switch Mods (live from GitHub):** a **Browse Mods** button on the Switch Mods toolbar opens the live Top 20 Switch homebrew, overlays, sysmodules and CFW tools from the GitHub public API (catalog repos plus discovered Switch homebrew, with PC-only tools and emulators filtered out). Toggles: **Most Starred (All-Time)**, **Hot / Trending (Recently Active)** (repos pushed in the last 120 days first, by stars) and **Recently Updated**. Each card shows stars, latest release tag, category, description, Online Risk badge, open-in-browser GitHub link, and **Install** (existing GitHub install flow with the Online Risk warning) or **Installed**. If the unauthenticated GitHub search API is rate-limited (HTTP 403/429) or offline, the browser shows the last cached GitHub list, or the built-in curated catalog list, and labels it **Cached fallback** / **Curated fallback**.
- Both browsers load in the background with a loading indicator, keep a session cache per ranking (manual **Refresh**), and show a clear message if the source is unreachable.
- **Push Updates while Starter Essentials are missing:** when the big primary button reads **Install Starter Essentials (N missing)** / **Install Smash Starter Essentials (N missing)**, a small **Push Updates to Switch** (Smash: **Push Smash Updates to Switch**) button appears beside it so updates can still be pushed. It is hidden when no essentials are missing.

Self-tests: 266/266 passing across all 21 suites (including 7 new v1.4.21 tests).

## What's new in v1.4.20

- **3-state column header sorting (both pages):** left-click a sortable header cycles primary sort → reverse sort → **default order** (arrow removed). Clicking a different column starts at its primary sort.
- **Right-click header menu (both pages):** dark menu on every sortable header with that column's sort options and **Reset to Default Order**; multi-state columns (Compatibility, Online Risk / Wi-Fi Safe, Status, Conflicts on Smash Mods) also offer quick filters synced with the filter dropdown, plus **Put <state> on top** sorts (Unknown First, Incompatible First, …). Tooltip: `Click to sort (3rd click resets) · Right-click for filter & sort menu`.
- **More transparent mod list:** table and row backgrounds are ~10% more transparent (alpha 145 → 120, alternating rows 115 → 90) so more of the page artwork shows through.
- **Collapsible category headers (both pages):** click a category header to collapse/expand it (`▾` / `▸` chevron + item count). Collapsed state is kept across in-place row updates, sorts and filters.
- **Link Unlinked (N)… per category:** looks up the most likely GameBanana source (ARCropolis mod categories) or GitHub / binary-fingerprint source (Switch Mods / Smash plugins) for every unlinked mod in that category in the background (progress + Cancel), then shows **Review & Confirm Bulk Link** with an amber warning banner, only high-confidence matches pre-checked, and an open-in-browser button per candidate. Before writing, the existing `gamebanana_mods.json`, `sources_catalog.json` and `custom_sources.json` are backed up to a timestamped `backups/*_bulk_link_sources` folder with `bulk_link_manifest.json`; linked rows update in place.
- **ARCropolis profile/workspace-aware conflicts:** conflicts are evaluated against ONE ARCropolis profile + workspace — by default the most recently modified profile's active workspace — instead of unioning every profile UID folder (a stale profile could keep mods "enabled" that you disabled). A compact **ARCropolis** dropdown on the Smash Mods toolbar (shown when more than one profile/workspace exists) switches which profile/workspace is used and recalculates conflicts in memory without a rescan; the choice is saved in `ui_prefs.json`.

Self-tests: 259/259 passing across all 20 suites (including 10 new v1.4.20 tests).

## What's new in v1.4.15

- **Wi-Fi Safe & Online Risk columns (replacing `On Switch`):**
  - **Smash Mods page:** the redundant `On Switch` column is replaced with **`Wi-Fi Safe`** (color-coded `Wi-Fi Safe`, `Caution`, `Wi-Fi Unsafe`, `Unknown` with hover tooltips explaining why). For `/ultimate/mods/` mods, the app inspects both GameBanana's `_bIsWifiSafe` / attribute metadata and the mod's file layout (flagging pure fighter skins/UI/audio as `Wi-Fi Safe`, and `param/`, `vl.prc`, `fighter_param`, `motion/`, `script/`, stage `.lvd`/`.prc`, or bundled `.nro` plugins as `Wi-Fi Unsafe`). Known Wi-Fi-safe Skyline plugins (ARCropolis, Online Deluxe, PIA Manager, imgui-smash, MoonyDetect, SwitchUpdater HUD, nro-hook, one-slot-eff) show `Wi-Fi Safe`, known unsafe plugins (Training Modpack, HDR, `WIFI-UNSAFE-*`) show `Wi-Fi Unsafe`, and unrecognized `.nro` plugins show `Caution`.
  - **Main Switch Mods page:** replaced with **`Online Risk`** (`Low` for core CFW, safe overlays, `nx-ovlloader`, and standard utility homebrew; `Caution` for active background sysmodules like Horizon-OC, ftpsrv, sys-clk, sys-patch, ldn_mitm; `High / Offline` for offline-only title installers / sigpatches like Tinfoil and sigpatches; `Unknown` for unrecognized items).
- **Pre-update Wi-Fi / Online Safety Warning dialog:** before writing an update (single-row Update, Cosmetic Mod update, or bulk Push Updates), the app inspects the incoming files/risk level. Whenever an update introduces Wi-Fi-unsafe files, worsens the safety level, or updates an item marked `Wi-Fi Unsafe` / `High / Offline`, it shows the exact flagged files and offers three choices:
  1. **Install Disabled (Offline)** — stages into `ultimate/disabled_mods/`, `skyline/plugins/temporarily disabled/`, `switch/.overlays/disabled/`, `switch/disabled/`, or `boot2.flag.disabled` so it won't load online until manually enabled.
  2. **Install Normally** — proceeds with normal active install.
  3. **Cancel** — aborts the update and writes nothing.
- **Console companion updates (`SwitchUpdater.ovl` v1.4.15 & `libswitch_updater_hud.nro` v1.4.15):**
  - `status.json` synced by the desktop app now includes `wifi_safe`, `wifi_label`, and `wifi_warning` on every item.
  - Both `SwitchUpdater.ovl` and `libswitch_updater_hud.nro` parse and display the color-coded safety tags and show an explicit on-console **Wi-Fi / Online Safety Warning confirmation** (100% D-Pad-only controls preserved) before requesting an update when any pending item is marked `unsafe` or `high` risk.

Self-tests: 210/210 passing (199 previous + 11 new v1.4.15) + 31/31 Rust HUD core unit tests passing.

## What's new in v1.4.14

- **Open-in-browser icon next to linked mod names:** on both the Switch Mods and Smash Mods pages, the **Component** column shows a small external-link icon (a box with an arrow pointing out of the top-right corner) directly to the right of the mod name whenever the row has a known source. Linked GameBanana mods (including `wips/` and `sounds/` pages) open their GameBanana page; linked Switch mods and Smash plugins open `https://github.com/<owner>/<repo>`, or the exact custom `http(s)` URL. Unlinked rows show no icon. The icon is muted slate (`#94A3B8`) and turns bright cyan (`#38BDF8`) on hover, with the tooltip `Open in browser: <url>`. Clicking it opens the page in your default browser (only `http://` / `https://` links are allowed). The icon appears or disappears right away after linking or unlinking, on the single-row refresh.
- **Dedicated `Toggle` column:** the single **Disable / Enable** button moved out of the Status column into its own **Toggle** column immediately to the right of **Status**, on both pages, so every Disable / Enable button lines up vertically no matter how wide the status text is. All v1.4.12 toggle behavior is unchanged (one button per eligible row, protected core components stay blank, ftpsrv warning, Smash-running guard, single-row refresh).
- **Link Source routing fix:** the orange **Link Source** button in the Update column on a Smash `/ultimate/mods/` mod now opens the GameBanana thumbnail matcher (with the click-to-expand lightbox) instead of the GitHub Link Source dialog. The right-click **Link / Change Source…** menu item uses the same routing and is now available for those mods too.
- **Smash Mods section tabs:** the Smash Mods page filter tabs are now `All | Smash Plugins | Smash Data | Cosmetic Mods | Moveset & Gameplay | Stages & Audio`. `/ultimate/mods/` folders are sorted automatically, both when scanning (SD card or FTP) and when installing from a link:
  - **Moveset & Gameplay**: `param/`, `vl.prc`, `motion/`, `script/`, `.nro` files, or moveset / gameplay / overhaul / balance / physics wording.
  - **Stages & Audio**: `stage/`, `sound/`, `stream;/`, `.nus3audio`, `.nus3bank`, `bgm`, or stage / music / audio / voice wording, when there are no moveset signs.
  - **Cosmetic Mods**: skins, models, textures, UI / portraits, effects, and the default.
  All three kinds still behave the same for Link Source (GameBanana matcher), Disable / Enable (`ultimate/disabled_mods/`), the Wi-Fi Push update type, and single-row GameBanana refresh.
- **GameBanana scope:** GameBanana search and URL parsing cover all SSBU (game 6498) submissions, including movesets, gameplay mods, stages, UI, skins and packs. `gamebanana.com/wips/<id>` and `gamebanana.com/sounds/<id>` links are recognized in pasted URLs, info.toml and readme files, search results include Wip and Sound entries, and when a Mod search returns few results the app also searches WIPs and Sounds. Profile lookups fall back across Mod, Wip and Sound.
- **Smash plugins on GameBanana:** for Smash Plugin rows, the **Link Source** dialog has a **Search GameBanana (Thumbnails)…** button that opens the GameBanana thumbnail matcher. A plugin linked this way is saved in `gamebanana_mods.json` under `plugin:<file>.nro`, shows its GameBanana page via the browser icon, and counts as linked for its status.

Self-tests: 199/199 passing (182 previous + 17 new v1.4.14).

## What's new in v1.4.13

- **Binary fingerprinting in Link Source:** when you open **Link Source** for an unlinked Switch mod or Smash plugin, the app reads that file (read-only, from the offline SD card or over Wi-Fi FTP, scanning up to about 6 MB in the background) and looks inside it for clues about where it came from:
  - embedded `https://github.com/<owner>/<repo>` links (generic toolchain/SDK repos such as rust-lang, skyline-dev/skyline and switchbrew/libnx are ignored, and the SN0W fork is never offered);
  - known internal symbols / crate signatures, for example `ssbu_online_deluxe_set_render_config` -> SSBU Online Deluxe (official upstream, `saad-script/ssbu-online-deluxe`), `nx_over` -> SSBU Online Deluxe (bundled up to v1.4.3, replaced in v2.0.0), `smash_present` -> a refined `smash-present` search, `moonydetect`, `switch_updater_hud`, `arcropolis`, `training_modpack`, `smashline`, `imgui_smash`, `ssbu_pia` / `pia_manager` and `ultrahand`;
  - the NRO / OVL NACP title, author and version stored in the file's asset section.
  A one-line status in the dialog shows what was found, for example `Binary fingerprint: Found symbol: ssbu_online_deluxe_set_render_config -> saad-script/ssbu-online-deluxe (92% match)`, and the GitHub search can use a better query derived from the fingerprint.
- **Green Suggested Sources panel:** when there is at least one suggested source (from the binary fingerprint and/or the built-in catalog), the whole Suggested Sources box is highlighted in emerald green with the header **Suggested Sources — Most Likely**. Fingerprint suggestions show the evidence they matched.
- **Confidence badges:** every Suggested Source and every Live GitHub match shows a `% match` badge (green ≥80%, amber 60-79%, slate <60%), and Live GitHub matches are sorted with the highest confidence first.

Self-tests: 182/182 passing (167 previous + 15 new v1.4.13).

SwitchUpdater.ovl and libswitch_updater_hud.nro are unchanged from v1.4.9 (overlay/HUD v1.4.0).

## What's new in v1.4.12

- **Disable / Enable toggle in the Status column:** every eligible installed row on both the Switch Mods and Smash Mods pages shows **one** compact toggle directly to the right of its status. It reads **Disable** while the item is enabled and flips in place to **Enable** once disabled (and back). Only that row refreshes, with no full rescan.
  - Smash cosmetic mods move between `ultimate/mods/<mod>` and `ultimate/disabled_mods/<mod>`.
  - Smash plugins move between `skyline/plugins/<file>.nro` and `skyline/plugins/temporarily disabled/<file>.nro`.
  - Sysmodules rename `atmosphere/contents/<TitleID>/flags/boot2.flag` to `boot2.flag.disabled` and back (takes effect after a reboot). Disabling **ftpsrv** first asks for confirmation, because Wi-Fi FTP stops after the next reboot and you would need the SD card or USB to turn it back on.
  - Overlays move between `switch/.overlays/<file>.ovl` and `switch/.overlays/disabled/<file>.ovl`.
  - Homebrew apps move between `switch/<App>` and `switch/disabled/<App>` (folder or loose `.nro`).
  - Disabled items are listed with status **Disabled** and an **Enable** button, and the Status filter has a **Disabled** option.
  - Works over Wi-Fi FTP and in offline SD card mode. Smash items use the Smash heartbeat guard.
  - Core boot/CFW pieces have no Disable button: Atmosphère, Hekate, sigpatches, sys-patch, Ozone, and Atmosphère's bundled Daybreak, Haze and Reboot to Payload.
- **Linked-source status:** a mod with no known source shows **Installed**. Once it is linked (GameBanana for cosmetic mods, GitHub or a custom source for Switch mods / Smash plugins) and no newer update is found, it shows **Up to date** (or **Bundle up to date**), both on a full scan and on the single-row refresh right after linking. A newer version still shows **Update available**.
- **Update Type for Smash cosmetic mods** is now **Wi-Fi Push**, the same as every other mod, instead of the mod subtype (Fighter / UI, Stage, ...).

SwitchUpdater.ovl and libswitch_updater_hud.nro are unchanged from v1.4.9 (overlay/HUD v1.4.0).

## What's new in v1.4.11

- **One universal orange "Link Source" button:** every unlinked row on both the Switch Mods and Smash Mods pages (unlinked Switch mods / Smash plugins such as Tinfoil, sigpatches, Ultimate Latency or smash-present, and unlinked Smash cosmetic mods) now shows the same orange **Link Source** button in the **Update** column. It uses an orange background (`#EA580C`, white text, `#F97316` on hover) so it is clearly different from the blue **Update** button. The old blue **Match** button in the **Latest** column on Smash cosmetic mods is gone, and the Latest column is plain text again.
- **Click routing:** **Link Source** on a Smash cosmetic mod opens the GameBanana matching / linking dialog (with the v1.4.10 click-to-expand thumbnail viewer). On a Switch mod or Smash plugin it opens the **Link Source** dialog with live GitHub search. Once a source is linked, the button turns back into **Update**.
- **Live GitHub matches in Link Source:** the Link Source dialog now has a **Live GitHub matches** section with a search box pre-filled from the mod's file name (for example `libultimate_latency.nro` becomes `ultimate latency switch`, `Tinfoil` becomes `tinfoil switch`) and a **Search GitHub** button. The search runs automatically when the dialog opens, in the background, and shows up to 8 candidate repositories sorted by stars: **owner/repo**, star count, last update date and a one-line description, each with a one-click **Link** button. The SN0W fork of SSBU Online Deluxe is never offered. If GitHub can't be reached or the search rate limit is hit, a short message is shown and you can still paste a link. Suggested sources, the paste box, Single mod / Bundle, **Save & Check** and **Reset to Default / Unlink** are unchanged, and saving still refreshes only that row.
- Right-click **Link / Change Source…** and **Reset Source to Default** keep working on any row.

SwitchUpdater.ovl and libswitch_updater_hud.nro are unchanged from v1.4.9 (overlay/HUD v1.4.0).

## What's new in v1.4.10

- **Click-to-expand mod thumbnails:** Clicking a mod thumbnail opens a browser-style full-image viewer covering about 90% of the app window, centered, with a dimmed dark backdrop (`#CC090D16`) and a rounded dark-glass frame. The mod name is shown in a subtle caption bar under the image, and the image is scaled without distortion.
- **Full-resolution image:** The already-loaded thumbnail is shown immediately, then the full-size GameBanana image (the `100-90_` / `220-90_` / `530-90_` thumbnail prefix removed) loads in the background and replaces it. If the full-size image can't load, the thumbnail stays, so there is never a broken image.
- **Three ways to close:** the white **✕** button in the top-right corner, clicking outside the image on the dimmed backdrop, or pressing **Esc**. Clicking the image itself keeps it open.
- **Where:** thumbnails in the GameBanana Candidates picker, the "Likely GameBanana matches" list in Update Cosmetic Mod, and the preview thumbnail in Install Mod from Link. Thumbnails show a hand cursor and a "Click to expand" tooltip; clicking one no longer opens the GameBanana page (use the **Open Page** button for that) and never triggers a row action.

## What's new in v1.4.9

- **SwitchUpdater overlay / HUD compared by release asset SHA-256:** `SwitchUpdater.ovl` and `libswitch_updater_hud.nro` are now compared against the `sha256:` digest of the matching asset in the latest GitHub release (`releases/latest`). A desktop-only release bump (v1.4.7 → v1.4.8 → v1.4.9) that ships the same overlay binary no longer shows a false **Update available** or brings back the **Update Switch Overlay** banner. If GitHub omits the digest, the previous pushed-tag + SHA-256 comparison is used.
- **Reboot reminder remembered:** After a reboot-type update is pushed, `reboot_pending: true` is saved in `installed_versions.json` (`pushed_releases`). After restarting the app, the row still shows **Updated — reboot Switch** while the pushed file is unchanged.
- **Reboot reminder banner:** When the Switch overlay on the Switch is already the latest binary but is waiting for a reboot, the banner says **"Switch Overlay is updated — reboot your Switch to load it."** with an **I've Rebooted / Dismiss** button instead of **Update Switch Overlay**. Dismissing clears `reboot_pending`, flips the row to **Up to date** in place and hides the banner. Any row waiting for a reboot can also be cleared with right-click **I've Rebooted — Clear Reboot Reminder**.

## What's new in v1.4.8

- **Source linking for "Bundled / custom" mods:** Rows with no tracked source now show a **Link Source…** button in the Action column. Right-click any row for **Link / Change Source…**, plus **Reset Source to Default** when you have overridden it. The **Link Source…** dialog lists suggested sources (standalone repos and bundles), accepts `owner/repo`, a GitHub repo / release / tag / download URL, or a direct https archive/file URL, and lets you link the mod as a **Single mod** or as part of a **Bundle**. Links are saved in `custom_sources.json` next to `updater_config.json`, so catalog updates never wipe them. After **Save & Check**, only that row refreshes in place.
- **Canonical sources wired:** **Online Deluxe** → official upstream `saad-script/ssbu-online-deluxe` (latest v2.0.0 ships `libssbu_online_deluxe.nro`), **Ozone (plugin loader)** → `WuBoytH/ozone` (`ozone.zip`: `exefs/subsdk9` + `exefs/main.npdm`), **Ultrahand Reload** → `ppkantorski/Ultrahand-Overlay` (`sdout.zip` ships `switch/Ultrahand-Reload/Ultrahand-Reload.nro`; only that file is updated). **nx-over**, **Ultimate Latency**, **smash-present**, **Tinfoil** and **sigpatches** stay unlinked and show **Link Source…**: official SSBU Online Deluxe releases never shipped `libultimate_latency.nro` or `libsmash_present.nro`, and `libnx_over.nro` was dropped after v1.4.3. The official SSBU Online Deluxe repo is offered as a suggestion for Ultimate Latency and nx-over.
- **Bundle updates:** Clicking **Update** on a mod that belongs to a bundle with several installed members asks **Update whole bundle (N mods) (recommended)** (default) or **Update this mod only**, with a warning that updating one piece of a bundle separately can cause version or ABI mismatches. **Push Updates to Switch** groups out-of-date bundle members automatically and updates every installed member of that bundle together, downloading the bundle archive once. Standalone linked mods update individually as usual, with the shared-ABI compatibility checks.
- **Bundle statuses:** Bundle members show **Bundle up to date**, **Bundle update available** and **Bundle updated — reboot Switch**. The Status filter counts them under *Updates available* and *Installed / Up to date*. Bundled and unversioned builds are compared by SHA-256 with the same file in the latest release, and with the pushed-file records in `installed_versions.json`.
- **"How to Connect?" moved:** The **How to Connect?** button now sits directly to the right of the page-switcher button in the header.

## What's new in v1.4.7

- **Page-switcher button always labelled:** On the startup Switch Mods page the blue page-switcher button was an empty ~24px box (its icon and label were only filled in after the first page switch), sitting right next to "Loaded 45 items in 9.8s". It now always shows its icon and full label **"Switch to Smash Mods →"** / **"← Switch to Switch Mods"** at every window width (1024–1366px). The header uses a Grid so the title + switcher column is never squeezed, and the "Loaded X items in Y.Ys" / busy status text moved to the second header row beside Offline Push.
- **Smash logo icon:** The page-switcher icon for the Smash Mods page is now the flat Smash cross-circle logo (a circle cut by an off-center thick vertical bar and a thinner horizontal bar) instead of the generic starburst.
- **Install from Link placement:** **Install from Link…** (Switch Mods) and **Install Mod from Link…** (Smash Mods) now sit directly next to **Check for Updates**.
- **Single-row refresh:** Per-row **Update** and the **Install / Update Switch Overlay** banner button now refresh only the affected row in place instead of rescanning the whole page.
- **Post-push status:** After a successful push, reboot-type items (CFW, sysmodules, overlays, Smash plugins) show **"Updated — reboot Switch"** with a green badge for the rest of the session, and the overlay banner clears. The pushed release tag and SHA-256 of each pushed file are recorded in `installed_versions.json` (`pushed_releases`), so `SwitchUpdater.ovl` / `libswitch_updater_hud.nro` (embedded binary version 1.4.0) are shown as **Up to date** when the file on the Switch matches the pushed latest release, instead of a false **Update available**.
- **Status filter dropdown:** The "Filter by Status" ComboBox and its dropdown list now use a dark background (`#1C2230`) with crisp light text (`#E8EEF8`) and a `#2B3A55` hover/selected highlight, fixing unreadable light-on-white options.
- **Live search:** Every keystroke re-filters the table immediately, including rows that stream in during progressive loading. The "Update Type" column (e.g. "Hekate Reboot" on most Switch rows) is no longer searched, so typing `hekate` finds the Hekate row instead of nearly every row; name, installed/latest version, status, compatibility notes, section, category, folder and GameBanana ID are still searched.
- **Translucent dark-glass UI:** The page background artwork opacity is raised from 0.16 to **0.38**, and the header, search/filter bar, table, rows, group headers, filter pills, progress strip and Live Log use semi-transparent dark-glass fills so the Switch and Smash backgrounds show through while text stays crisp.

## What's new in v1.4.6

- **Install from Link… (Switch Mods page):** A new **Install from Link…** button on the Switch Mods toolbar installs **sysmodules**, **SD-root packages**, **Tesla / Ultrahand overlays (`.ovl`)** and **homebrew apps (`.nro`)** straight from a link. Paste a GitHub repo or release URL (`github.com/<owner>/<repo>`, `/releases`, `/releases/latest`, or `/releases/tag/<tag>`) or a direct `.zip` / `.7z` / `.rar` / `.nro` / `.ovl` download link.
- **GitHub releases on both pages:** The Smash Mods **Install Mod from Link…** dialog now also accepts GitHub repo/release links and **direct standalone `.nro` plugin links**, alongside GameBanana and direct archives. The dialog shows the release name, tag, author and a release-notes snippet, plus an asset picker (filename + size, with `.zip` / `.ovl` / `.nro` assets marked ★ and preselected). If a repo has no stable "latest" release, the newest release (including pre-releases) is used.
- **Automatic package detection & routing (Switch page):** Wrapper folders are unwrapped (`__MACOSX` ignored, zip-slip protected). Sysmodules (`atmosphere/contents/<TitleID>/exefs.nsp`) show their Title ID(s) and whether auto-boot (`boot2.flag`) is enabled; sysmodules and SD-root packages (`atmosphere/`, `switch/`, `bootloader/`, `config/`, `sept/`) are copied to `sd:/` with their exact paths and a full file-tree preview. Overlays go to `sd:/switch/.overlays/<name>.ovl`. Homebrew `.nro` apps go to `sd:/switch/<AppFolder>/<name>.nro` (folder name editable and FAT32-sanitized) or directly to `sd:/switch/<name>.nro`.
- **Standalone Smash plugins:** A standalone `.nro` (for example `lib*.nro` from a GitHub release) on the Smash Mods page is detected as a Skyline plugin and installed to `sd:/atmosphere/contents/01006A800016E000/romfs/skyline/plugins/`, with slot remapping disabled.
- **Cross-page safety warnings:** A Smash ARCropolis mod or Skyline plugin pasted on the Switch Mods page, or a Switch sysmodule / SD-root package / `.ovl` overlay pasted on the Smash Mods page, shows a clear warning suggesting the other page. Installing anyway requires ticking a confirmation, and then uses the correct destination for that package.
- **Safe installs:** Both pages support **Live Wi-Fi FTP** and **Offline SD Card** (drive letter picker), run the Smash heartbeat safety check, back up any replaced files first, size-verify every uploaded file, refresh the page after installing, and clean up temporary staging folders.

## What's new in v1.4.5

- **Install Mod from Link (Smash Mods page):** Paste any **GameBanana mod URL** (e.g. `gamebanana.com/mods/123456`, `/skins/...`, `/sounds/...`) or a direct `.zip` / `.7z` / `.rar` archive link to inspect, download, extract, and install directly to your Switch (over **Live Wi-Fi FTP**) or **Offline SD Card** (by drive letter).
- **GameBanana API v11 Inspection & File Picker:** Automatically displays mod title, author, category, preview thumbnail, and every downloadable archive in `_aFiles` (with file sizes and descriptions), then unwraps nested wrapper folders (including `ultimate/mods/<Mod>/`) to the real ARCropolis mod root.
- **ARCropolis Character Slot Remapper (conflict-safe two-phase engine):** Automatically detects fighter codenames and `c00`–`c07` (and `c08`+) slots across `fighter/<fighter>/**`, UI portraits (`ui/replace*/chara/chara_*/chara_*_<fighter>_0X.bntx`), per-slot audio (`sound/bank/fighter/(se|vc)_<fighter>_c0X.*`), and `config.json`. Customize each slot (including conflict-free swaps like `c02 <-> c03`) with duplicate-target validation.
- **Fixed-Slot & Non-Remappable Guardrails:** Automatically classifies mods (Cosmetic Skin, Moveset/Gameplay, Stage, Audio/UI, Skyline Plugin) and protects mods with `.nro` plugins, `ui_chara_db.prcxml`, moveset `param/` files, or fixed-slot hints from accidental slot corruption.
- **Auto-Link & Instant Row Refresh:** Newly installed GameBanana mods are automatically saved to `gamebanana_mods.json`, synced to the Switch, and added to the Smash Mods table immediately.

## What's new in v1.4.4

- **New custom backgrounds**: the faint page backgrounds are updated to Eric's newer custom original artwork. The **Switch Mods** page shows a flat cartoon Nintendo Switch facing forward on a blue circuit-board background, and the **Smash Mods** page shows a white Smash emblem above a floating Final Destination-style stage in a purple and orange nebula. Both are resized to 1280×720, embedded in the exe, and shown at the same faint opacity (0.16).

## What's new in v1.4.3

- **Custom original artwork backgrounds**: the faint page backgrounds are now custom original artwork created for Switch Mods Auto-Updater. The **Switch Mods** page shows a flat cartoon Nintendo Switch facing completely forward on a cybernetic circuit background, and the **Smash Mods** page shows a flat Smash icon with a Final Destination-style stage background. Both are 1280×720, embedded in the exe, and shown at the same faint opacity (0.16). See **Artwork & Attribution** below.

## What's new in v1.4.2

- **Human-made artwork backgrounds**: the faint page backgrounds are now real, human-made, freely licensed artworks instead of photographs. The **Switch Mods** page shows "Lofi Cyberpunk", a neon cyberpunk digital painting by David Revoy, and the **Smash Mods** page shows "The Destruction of Pompeii and Herculaneum", an epic dramatic painting by John Martin. Both are cropped to 1280×720, subtly darkened, embedded in the exe, and shown at the same faint opacity. See **Artwork & Attribution** below for artist and license credits.

## What's new in v1.4.1

- **Real photo backgrounds**: the faint page backgrounds behind the dark UI are now real photographs instead of generated artwork. The **Switch Mods** page shows a real Nintendo Switch handheld photo on a dark background, and the **Smash Mods** page shows a real photo of a GameCube console with a GameCube controller in the foreground. Both are free-licensed (Public domain / CC BY 4.0), center-cropped to 1280×720, embedded in the exe, and shown at the same faint opacity. See **Artwork & Attribution** below for photographer and license credits.

## What's new in v1.4.0

- **Shared GameBanana profile & unified status sync (Desktop ↔ Switch SD):**
  - Automatically mirrors `gamebanana_mods.json` between your PC and `sd:/config/switch_updater/gamebanana_mods.json` (merging missing SD links into the PC on scan, and syncing new links asynchronously in the background without slowing down instant single-row reload).
  - Writes a unified `sd:/ultimate/autoupdater/status.json` (alongside backward-compatible `update_status.txt`) with Switch Mods updates, Smash plugin updates, linked GameBanana cosmetic mod updates, `linked_gb_count`, and `last_checked_utc` — with zero credentials or passwords ever stored.
- **`SwitchUpdater.ovl` v1.4.0 (Home Menu overlay — 100% D-Pad only, zero network calls):**
  - Fixed embedded binary version marker to `v1.4.0` so the desktop scanner accurately detects `1.4.0`.
  - Added live local `FTP: <ip>:<port>` header (queried locally via `nifmGetCurrentIpAddress` + `sd:/config/ftpsrv/config.ini` port only — never reads or displays passwords, zero network traffic).
  - Added **D-Pad Left / Right** short-tap tab switching between **Switch Mods** and **Smash Mods** (plugins + linked GameBanana mods), while preserving the 0.6s hold progress bar and 100% D-Pad-only navigation.
- **`libswitch_updater_hud.nro` v1.4.0 (Smash in-game HUD — 100% D-Pad only, zero network calls):**
  - Embedded static `SwitchUpdaterHUD v1.4.0` binary version marker and updated `sources_catalog.json` to detect `1.4.0` directly from the `.nro`.
  - Added **D-Pad Left / Right** short-tap tab switching between **Switch Mods** and **Smash Mods** (plugins + linked GameBanana mods) from `status.json`, while preserving 86% opacity, transparent borders, `R + D-Pad Down` hotkey, 0.6s hold timer, and conflict-free single-hook `FocusHub`.

## What's new in v1.3.12

- **Search & filter bar**: a compact bar above the table on both the **Switch Mods** and **Smash Mods** pages. The search box filters as you type, matching case-insensitively across component, installed/latest version, status, compatibility, group and update type; with several words, every word must match somewhere in the row. The `×` button or **Esc** clears it. Next to it, a status filter offers **All**, **Updates available**, **Unmatched / Unknown** and **Installed / Up to date**. A counter shows `Showing 12 of 64` while a filter is active. Filtering happens in memory only: no network calls, no re-scan, and rows are never removed from the list. Switching pages resets the search and status filter.
- **Compact Mode**: a **Compact** toggle on the right of the search bar switches the table to tighter rows (25px instead of 30px) and slightly smaller text, so more mods fit on screen. It stays on when switching pages and is remembered between launches (`ui_prefs.json` next to the app).

## What's new in v1.3.11

- **Manual column resizing**: every text column (Component, Installed, Latest, Status, Update Type, On Switch, Compatibility) can be dragged wider or narrower from its header. Each header has a visible divider on its right edge with an 8px grab area that highlights on hover, and double-clicking the divider auto-fits the column to its content. Columns can shrink down to about 55–60px. Once you resize a column yourself, the automatic full-width fit stops changing your widths, and a horizontal scrollbar appears if the columns become wider than the window. Hovering over a cut-off cell shows its full text in a tooltip.
- **Faster UI**: the grouped table now uses row virtualization with recycling, so only visible rows are rendered. The faint page background is cached as a bitmap and scaled more cheaply, the shared colour brushes are frozen, and the automatic column fit no longer runs on every layout pass.

## What's new in v1.3.10

- **Instant GameBanana linking**: linking a GameBanana match to a Smash cosmetic mod no longer re-scans the whole Smash Mods page. The link is saved as before, and only that one row is updated in place: it shows the linked GameBanana ID right away, briefly shows `Checking…` on that row only, then fills in the latest version and status from that one mod's GameBanana profile. Summary counters and the **Push Updates to Switch** button are recalculated from the rows already loaded. This applies to the **Match** / **GameBanana Candidates** picker and to linking from **Update Cosmetic Mod** (candidate **Link** or a pasted GameBanana URL via **Link / Check**). Other rows are not touched or re-fetched. Actually installing or updating a cosmetic mod's files still refreshes as before.

## What's new in v1.3.6

- **Instant startup**: the main window appears right away; the launch update check starts after the window has been drawn.
- **Progressive loading with a progress strip**: a compact dark strip above the table shows an indeterminate bar while connecting, then a determinate bar, a live counter (`Loading mods… 14 / 47`, `Loaded 14 / 47 — checking GitHub / GameBanana…`) and an elapsed timer (`3.2s`). When loading finishes it shows `Loaded 47 items in 3.2s` and the bar hides.
- **Rows stream in one by one**: each row appears as soon as it is found locally, with `Checking…` in **Latest** / **Status** until its GitHub / GameBanana lookup finishes (lookups run in parallel). Rows update in place, so scroll position and selection stay put. The table, per-row **Update** / **Uninstall** / **Match** buttons and the page switcher stay usable while loading. Switching pages or rescanning cancels the previous scan, and rows from a cancelled scan are never added.
- **Adaptive primary button**: if any Starter Essentials are missing on the connected Switch / SD card, the big **Push Updates to Switch** button becomes **Install Starter Essentials (N missing)** (its tooltip lists the missing items) and opens the Smart Starter Essentials wizard. The duplicate secondary Starter Essentials button is hidden while the primary button offers it. Once everything is installed, the button goes back to **Push Updates to Switch**.
- **Offline Push** (formerly **Can't update via Auto-Updater?**): same offline SD bundle options as before (PC folder or direct USB / SD card). While Starter Essentials are missing it reads **Offline Push (Essentials)** and opens the Starter Essentials wizard, which can write to Wi-Fi FTP, a USB / SD card drive or a local PC folder.
- **Smash Starter Essentials**: on the **Smash Mods** page the same adaptive buttons use the Smash kit. **Core Smash Essentials** (Ozone / Skyline plugin loader, ARCropolis, NRO Hook, Param Hook, Smashline) are pre-checked when missing, and any missing core item switches the Smash page to **Install Smash Starter Essentials (N missing)** and **Offline Push (Smash Essentials)**. **Optional Smash Add-ons** (Ultimate Latency / SSBU Online Deluxe + PIA Manager, Training Modpack, MoonyDetect with its GeoIP DB, Switch Updater HUD) are unchecked by default and are not counted as missing.

## What's new in v1.3.9

- **GameBanana preview thumbnails**: each candidate row in the **GameBanana Candidates** picker and in the candidate list inside **Update Cosmetic Mod** now shows a small preview thumbnail (64×40, rounded dark frame) next to **Open Page**. The dialog opens immediately with a dark placeholder; thumbnails download and decode in the background and are cached, so reopening is instant. Offline or missing images simply leave the placeholder. Clicking a thumbnail opens the mod's GameBanana page. The preview image comes from the GameBanana API v11 `_aPreviewMedia` data; if a result has none, its profile is looked up in the background.
- **Page background artwork**: the **Switch Mods** page and the **Smash Mods** page each have their own very faint background image (opacity 0.16) behind the dark theme, embedded inside `SwitchModsAutoUpdater.exe` so it stays a single self-contained file. Switching pages swaps the artwork. The table background and rows are slightly translucent so the artwork shows faintly while text stays crisp. If a resource is missing, the plain dark background is used.

## What's new in v1.3.8

- **Hekate USB Tools tip**: the **Offline Push** dialog now explains at the top that you don't need a separate SD card reader to push over USB. Plug the Switch into the PC with USB-C, open **Hekate → Tools → USB Tools → SD Card** to mount the SD card as a regular Windows drive letter, then pick that drive (or use a PC folder or an SD card reader). The **Starter Essentials** dialog (also opened by Offline Push when essentials are missing, including Smash Starter Essentials) shows the same tip under the USB / SD card drive option.

## What's new in v1.3.7

- **Table width fix**: the scan progress strip is now docked above the table. In v1.3.6 it was docked to the left by default, which squeezed the table sideways while a scan was loading.
- **Columns fill the full table width**: Component, Latest, Status and Compatibility share any extra width, so the headers and rows stretch across the whole window at the default size and when maximized, with no empty gap on the right. Each keeps a minimum width; at very narrow window sizes the horizontal scrollbar appears as before. Group headers stretch across the full table width too.

## Download

Grab the latest release from <https://github.com/twoonymice/SwitchModsAutoUpdater/releases/latest>:

| Asset | What it is |
| --- | --- |
| `SwitchModsAutoUpdater-share.zip` | The complete plug-and-play package: desktop app, icon, catalog, settings, helper script, README and the ready-to-drop `sd_card_files/` folder |
| `SwitchUpdater.ovl` | The Home Menu overlay on its own |

## Requirements & Plug-and-Play Quick Start

### Windows PC

- **Windows 10 or 11.** The app uses the built-in .NET Framework 4.x, so there is **zero extra installs**.
- Internet access to query GitHub releases.

### Step 1 - Install the desktop app

1. Download and unzip `SwitchModsAutoUpdater-share.zip` into any folder, e.g. `C:\SwitchModding\AutoUpdater\`.
2. Double-click **`SwitchModsAutoUpdater.exe`**.

### Option A - SD Card Mode (zero Switch prerequisites)

1. Power off the Switch (or use Hekate's USB SD mount) and plug the Switch SD card into your PC.
2. Run `SwitchModsAutoUpdater.exe`.
3. Click **Scan Switch / SD**, then **Check for Updates**.

In *Auto* mode the app tries Wi-Fi first and falls back to the SD card drive automatically. You can force SD mode in **Settings...**.

### Option B - Wi-Fi Mode (recommended, wireless)

1. Install **ftpsrv** on the Switch: <https://github.com/ITotalJustice/ftpsrv/releases> (sysmodule, port `5000`).
   A ready-made template is included at `sd_card_files/config/ftpsrv/config.example.ini`. Copy it to `sd:/config/ftpsrv/config.ini` and **change the placeholder password** (`user = "switch"`, `pass = "change_me"`, `anon = 0`, port `5000`).
2. Put the PC and the Switch on the same Wi-Fi network (or the PC's hotspot).
3. Run `SwitchModsAutoUpdater.exe`. The app auto-discovers the Switch. If your ftpsrv login is not the default, open **Settings...** and enter your Switch IP, port, username and password, or drop your own `ftpsrv_config.ini` next to the app.
4. Click **Scan Switch / SD**, then **Check for Updates**.

### Optional - Switch Home Menu Overlay (`SwitchUpdater.ovl`)

1. Copy `sd_card_files/switch/.overlays/SwitchUpdater.ovl` from the zip to `sd:/switch/.overlays/` on your SD card.
2. It requires an overlay loader and menu:
   - **nx-ovlloader**: <https://github.com/ppkantorski/nx-ovlloader/releases>
   - **Ultrahand-Overlay**: <https://github.com/ppkantorski/Ultrahand-Overlay/releases> (or Tesla Menu: <https://github.com/WerWolv/Tesla-Menu/releases>)
3. Open the overlay menu (default **R + D-Pad Up** with Ultrahand) and pick **Switch Auto-Updater** (the overlay entry keeps its current name).

The overlay only reads local status files on the SD card (`sdmc:/ultimate/autoupdater/`), which the desktop app / `switch_updater.ps1` write. It makes no network calls.

### Optional - Smash Ultimate In-Game HUD & Heartbeat Guard

1. Copy `sd_card_files/optional_smash_hud/atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libswitch_updater_hud.nro` to the same folder on your SD card:
   `sd:/atmosphere/contents/01006A800016E000/romfs/skyline/plugins/`
2. Requires a Smash plugin loader (Ozone / Skyline) and `libimgui_smash.nro`.

## What gets detected

- **CFW:** Atmosphère, Hekate / Nyx
- **Patches:** `sys-patch` and/or traditional sigpatches (only the style(s) actually present are tracked)
- **Sysmodules:** `atmosphere/contents` (via `toolbox.json` / known title IDs)
- **Overlays:** `switch/.overlays`
- **Smash plugins:** `atmosphere/contents/01006A800016E000/romfs/skyline/plugins`
- **Homebrew apps:** `.nro` apps in `/switch/` and one level of subfolders (`/switch/<folder>/`, skipping `.overlays` and hidden folders), plus `/hbmenu.nro` at the SD root. App-store style names such as `(JKSV).nro` match the same catalog entry, and duplicate copies are merged into one row. The installed version is read from the app's own `.nro` metadata (NACP display version); Atmosphère's bundled apps (Daybreak, Haze, Reboot to Payload) follow the installed Atmosphère version.
- Anything unrecognized is listed as **Custom / Local**; bundled or unversioned builds are labeled *Bundled / Custom* instead of a bare "unknown".

### Section filter tabs

Right above the table there are clickable tabs with live counts: **All**, **CFW & Patches**, **Sysmodules & Overlays**, **Homebrew Apps** and **Smash Plugins**. **All** shows everything grouped by section; clicking a tab shows only that section.

Use **Settings...** to turn tracked items on or off, change a GitHub repo, or add custom GitHub repos.

## Package contents

| File | Purpose |
| --- | --- |
| `SwitchModsAutoUpdater.exe` | The desktop app |
| `SwitchAutoUpdater.ico` | App icon |
| `sources_catalog.json` | Known Switch components: how to detect them and which GitHub repo to check |
| `updater_config.json` | Settings (connection mode, remote manifest URL, app self-update repo) |
| `switch_updater.ps1` | Optional PowerShell helper for Wi-Fi plugin pushes and publishing overlay status |
| `sd_card_files/` | Ready-to-drop SD card files (overlay, ftpsrv example config, optional Smash HUD) |
| `desktop/`, `overlay/src/` | Source code (in the GitHub repo) |

## How `sources_catalog.json` works

`sources_catalog.json` lists every component the app knows about. Each entry has:

- `id`, `name`, `category` (`CFW`, `Patches`, `Sysmodule`, `Overlay`, `Homebrew App`, `Smash Plugin`)
- `repo`: the GitHub `owner/repo` whose latest release is compared with the installed version (blank = no upstream, shown as bundled/custom)
- `detect`: how to find it on the SD card (`paths`, `title_id`, `toolbox_names`, `files`, `patterns`, `content_contains`, `patches_style`)
- `version`: how to read the installed version (`toolbox`, `binary` + `version_regex`, `atmosphere`, `nacp` for homebrew apps, `unknown`)
- `enabled`: set to `false` to hide a component

The catalog in this repository is also the **remote sources manifest**:

```
https://raw.githubusercontent.com/twoonymice/SwitchModsAutoUpdater/main/sources_catalog.json
```

The shipped `updater_config.json` points to it:

```json
{
  "manifest_url": "https://raw.githubusercontent.com/twoonymice/SwitchModsAutoUpdater/main/sources_catalog.json",
  "self_update_repo": "twoonymice/SwitchModsAutoUpdater"
}
```

On **Check for Updates**, the app downloads the manifest and applies repo moves or newly added components to its local `sources_catalog.json`. `self_update_repo` makes the app compare its own version with the latest release of this repository and tell you when a newer Switch Mods Auto-Updater is available. The **SwitchUpdater Overlay** entry tracks `switch/.overlays/SwitchUpdater.ovl` against this repository's releases.

You can edit `sources_catalog.json` freely, or point `manifest_url` at your own manifest.

## What's new in v1.2.3

- **Push Updates to Switch**: a big primary button directly under the **Switch Mods Auto-Updater** title on the left of the header. It shows the number of pending updates, e.g. `Push Updates to Switch (13)`. If nothing is marked "Update available" it tells you everything is up to date, or to run **Check for Updates** first.
- The confirmation dialog lists every row marked "Update available" with a checkbox (all ticked by default, with **Select All** / **Select None**), showing the component, `Installed → Latest` and its category. It flags items that need a Switch reboot afterwards (Atmosphère, Hekate, patches, sysmodules, overlays) and items with no public auto-download (manual step), and shows the target (Wi-Fi FTP `ip:port` or SD card drive). Nothing is written until you confirm.
- Each selected update is downloaded from its public GitHub release page into a temporary folder on the PC first (so GitHub API rate limits don't block it), then pushed to the Switch over Wi-Fi FTP (missing folders are created, every upload is size-verified) or copied to a plugged-in SD card. Downloads and uploads run in the background with live progress in the dialog and the Live Log. Right before the first write, the 3-second double-read Smash heartbeat guard runs; if Smash is running the push is refused and nothing is written. Personal configs (`config.ini`, `hekate_ipl.ini`, `atmosphere/config/`, `bootloader/ini/`, …) are never overwritten. At the end a summary shows what succeeded, what needs a manual step, and a reboot reminder, then the table is refreshed.
- **Offline Push** moved up from the bottom Live Log bar and now sits right next to **Push Updates to Switch** as a smaller secondary button.
- **Payloads / TegraRcmGUI**: a compact toolbar button that downloads the latest official Hekate payload (`hekate_ctcaer_*.bin`) and Atmosphère payload (`fusee.bin`) into a `payloads\` folder next to the app, opens that folder, and launches `TegraRcmGUI.exe` if it is installed in a standard location (otherwise it tells you where the `.bin` files were saved so you can open them in TegraRcmGUI or copy them to an RCMLoader). The app itself does not inject payloads.
- **Catalog `asset` / `target_path` support**: components such as **MoonyDetect GeoIP DB** (`asset: geoip.bin` → `target_path: ultimate/moonydetect/geoip.bin`) are detected on the Switch/SD and shown as Installed, Not installed, Up to date or Update available (freshness compared by SHA-256 with the latest release asset). **Push Updates to Switch** and the offline SD bundle both download the named asset and place it at `target_path`. Saving `sources_catalog.json` (Settings or a remote manifest refresh) now keeps `asset`, `target_path` and any other extra fields.

## What's new in v1.2.2

- **Offline Push** A new button on the slim Live Log bar at the bottom (the compact top area is unchanged) opens a dark-themed dialog for building an offline SD update bundle. If Wi-Fi FTP isn't connecting, or you prefer updating by hand with an SD card reader, the app downloads the latest release files from GitHub and lays them out in one ready-to-copy folder structured exactly like the Switch SD card root, together with `HOW_TO_COPY_TO_SD.txt`.
- Bundle choices: **Only updates needed** (rows marked "Update available", the default when there are any), **Checked items only** (rows selected in the table with Ctrl+click; shown when rows are selected), and **Bundle everything (even if already up to date)** (a complete all-in-one SD card pack of every tracked/installed item). The dialog lists exactly which components will be bundled and how many.
- The output folder defaults to `Desktop\SwitchSD_UpdateBundle_YYYY-MM-DD` and can be changed with **Browse…**. Downloads run in the background so the window stays responsive, and when finished the dialog shows a summary with an **Open Bundle Folder** button.
- Personal configs and credentials (for example `config.ini`, `hekate_ipl.ini`, `atmosphere/config/`, `bootloader/ini/`) are never put in the bundle. Components without a public release, or that could not be downloaded, are listed under "Needs manual steps" in `HOW_TO_COPY_TO_SD.txt`. Release files are found through the public GitHub releases pages, so the GitHub API rate limit does not block them. The bundle builder never contacts the Switch.

## What's new in v1.2.1

- Compact layout: the header now puts the title on the left and the connection status, Smash Heartbeat, Switch FW / SSBU badges, Last Checked / Last Pinged, sources, app version and scan summary on the right, so it uses the full width and fewer rows. Margins, padding and button/tab sizes are tighter, and the action buttons and section filter tabs share one row.
- The Live Log starts collapsed as a slim one-click bar at the bottom (`▸ Live Log` / `▾ Live Log`) showing the latest log line; click it to expand or collapse.
- The window is kept inside the screen work area on smaller displays.
- Fixed the bright white band on the first table row at launch: selection colors now use the dark theme, and the table no longer starts with a row selected.
- The app self-update check falls back to the public GitHub releases page when the GitHub API is unavailable or rate-limited (HTTP 403), and only reports an update when the latest release is newer than the installed version.

## What's new in v1.2.0

- **Switch firmware & SSBU version badges.** The top status strip shows "Switch FW: 23.6.0 (Up to date)" and "SSBU: 13.0.5 (Up to date)" next to the Smash Heartbeat (amber "→ Latest …" when sources_catalog.json lists a newer official version under "official_versions"). The Switch firmware is read from sd:/ultimate/autoupdater/console_info.txt, which SwitchUpdater.ovl writes locally whenever it opens; otherwise installed_versions.json is used. Both can be overridden in **Settings…**.
- **Compatibility column.** Each row is checked against your Switch firmware and SSBU version, including release notes that mention supported HOS versions, the libssbu_pia_manager API version, libimgui_smash, and param-hook builds tagged with the SSBU version.
- **Stage Firmware for Daybreak…** Copies firmware .nca files you already have (a local folder or .zip) to /firmware/<version>/ on the SD card over Wi-Fi FTP or a plugged-in SD card, size-verifies every file, respects the Smash heartbeat guard, warns if Atmosphère, Hekate or patches have updates, and then shows the Daybreak steps. The app never downloads Nintendo firmware and never installs firmware itself.
- **Request PC Check (overlay).** The overlay's **Request PC Check** button writes sd:/ultimate/autoupdater/check_request.txt. While idle, the desktop app checks for that flag every 10 seconds, clears it, and runs Check for Updates, which publishes the refreshed status back to the Switch.
- **Daybreak reminder (overlay).** If /firmware/<folder>/ contains staged .nca files, the overlay shows "Firmware staged: /firmware/<folder>/" with the Daybreak steps; otherwise it shows a short firmware-update hint at the bottom.

The overlay still makes no network calls: it only reads and writes small files on the SD card.

## Building from source

- **Desktop app** (`desktop/*.cs`): compile with the .NET Framework C# compiler, e.g.
  `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /win32icon:SwitchAutoUpdater.ico /out:SwitchModsAutoUpdater.exe /resource:desktop\assets\bg_switch_mods.jpg,bg_switch_mods.jpg /resource:desktop\assets\bg_smash_mods.jpg,bg_smash_mods.jpg /resource:desktop\assets\moonysb_avatar.gif,moonysb_avatar.gif desktop\*.cs` (the `/resource` options embed the page background artwork and the MoonySB Discord avatar; keep the output name `SwitchModsAutoUpdater.exe`)
- **Overlay** (`overlay/src`): devkitPro devkitA64 + libnx and `ppkantorski/libultrahand`; run `make` in `overlay/src` (see `overlay/src/BUILD_NOTES.md`).
- **Automatic build:** pushes to `main` compile the desktop app and run the v1.7.2 self-test on GitHub Actions (`.github/workflows/release.yml`); a commit message starting with a version such as `v1.7.2:` also publishes that release with `SwitchModsAutoUpdater.exe` and `SwitchModsAutoUpdater-share.zip` attached.

## Artwork & Attribution

- **Switch Mods background** (`desktop/assets/bg_switch_mods.jpg`): custom original artwork created for Switch Mods Auto-Updater — a flat cartoon Nintendo Switch facing forward on a blue circuit-board background (1280×720, embedded in the exe; updated in v1.4.4).
- **Smash Mods background** (`desktop/assets/bg_smash_mods.jpg`): custom original artwork created for Switch Mods Auto-Updater — a white Smash emblem above a floating Final Destination-style stage in a purple and orange nebula (1280×720, embedded in the exe; updated in v1.4.4).

- Candidate preview thumbnails shown in the GameBanana matcher are loaded live from GameBanana's public API and belong to their respective mod creators on GameBanana.

## Privacy

The release package contains no FTP password, IP address or personal state. Your own `ftpsrv_config.ini`, `state.json` and `installed_versions.json` stay on your PC and are excluded from this repository.

## v1.3.1

- **Starter Essentials…** (Switch Mods page and the How to Connect guide): pick a plugged-in SD card drive, the Switch over Wi-Fi FTP, or a local folder. The app checks for Atmosphère, Hekate, sys-patch, ftpsrv, nx-ovlloader, Ultrahand Overlay and SwitchUpdater.ovl, and pre-checks only the ones that are missing. Personal configs (`hekate_ipl.ini`, `ftpsrv_config.ini`, `exosphere.ini`, `hosts/emummc.txt` and other user settings) are never overwritten. On a brand-new card you can optionally write a clean starter `hekate_ipl.ini`, and a local output folder gets a `STARTER_README.txt`.
- **Automatic backups**: before Push Updates, a single-item Update or Uninstall, Starter Essentials or a direct SD write changes existing files, those files are copied to `backups\YYYY-MM-DD_HHmmss_<action>\` next to the app, with a `manifest.txt`. **Backups…** lists the snapshots, opens the folder, and can **Restore Selected Backup to Switch** after you confirm.
- **Pre-Flight Check**: Push Updates, single-item Update, Starter Essentials and the direct SD write show badges for Target Reachable & Writable, SD Free Space (warns under 500 MB), Smash Heartbeat Guard, Compatibility / Firmware and Personal Config Protection. The write is blocked if the target can't be reached or Smash is running.
- **Switch overlay tip**: after a scan, if `/switch/.overlays/SwitchUpdater.ovl` is missing or out of date, a banner you can dismiss offers **Install Switch Overlay** / **Update Switch Overlay**. Open the overlay with your Ultrahand / Tesla hotkey. If `key_combo` is set in `/config/ultrahand/config.ini` or `/config/tesla/config.ini`, the app shows that combo. Otherwise it explains the defaults: Ultrahand `ZL + ZR + D-Pad Down`, Tesla `L + D-Pad Down + Right Stick click`.
- **Offline Push** now offers two paths: **Save to a ready-to-copy folder on this PC** (the existing bundle plus `HOW_TO_COPY_TO_SD.txt`), or **Push directly via USB / SD Card Reader**, which writes the selected updates straight onto a Switch SD card in a card reader or one mounted over USB (Hekate → Tools → USB Tools → SD Card). The direct path runs the Pre-Flight Check, makes an automatic backup and leaves personal configs untouched.

## Disclaimer

Switch Mods Auto-Updater is an independent, community-made open-source tool and is not affiliated with, endorsed by, or sponsored by Nintendo, Bandai Namco, Sora Ltd., or any emulator, mod, or homebrew team (including Atmosphère, Hekate, ARCropolis, GameBanana, Nextendo, Ryujinx, Citron, Eden, Yuzu, or Sudachi). All trademarks belong to their respective owners; this project distributes no copyrighted game files, console keys, or Nintendo firmware.
