// v1.4.5: Self-tests (--test-v145) for "Install Mod from Link" & ARCropolis character slot remapping.
// Strictly local: temp staging folders & dummy SD roots only. NEVER touches a real Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class SelfTestV145
    {
        static void W(string root, string rel, string text)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text, new UTF8Encoding(false));
        }

        static string R(string root, string rel)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
        }

        static bool E(string root, string rel)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            return File.Exists(p) || Directory.Exists(p);
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            BackupManager.RootOverride = Path.Combine(workDir, "backups");
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail);
            };

            // 1. Version & Smash-page-only toolbar button visibility
            try
            {
                bool verOk = RemoteSources.AppVersion == "1.4.34" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.34.0";
                var win = new MainWindow(true);
                win.SwitchPageForTest(false);
                bool hiddenOnSwitch = !win.InstallModFromLinkVisibleForTest;
                win.SwitchPageForTest(true);
                bool visibleOnSmash = win.InstallModFromLinkVisibleForTest;
                win.Close();
                check("1. v1.4.7 version & Install Mod from Link button visible only on Smash Mods page",
                    verOk && hiddenOnSwitch && visibleOnSmash,
                    "verOk=" + verOk + " hiddenOnSwitch=" + hiddenOnSwitch + " visibleOnSmash=" + visibleOnSmash);
            }
            catch (Exception ex) { check("1. Version & button visibility", false, ex.ToString()); }

            // 2. GameBanana URL parsing (mods, download, skins, sounds) & direct archive URL detection
            try
            {
                var p1 = ModLinkEngine.ParseInputUrl("https://gamebanana.com/mods/123456");
                var p2 = ModLinkEngine.ParseInputUrl("https://gamebanana.com/mods/download/654321");
                var p3 = ModLinkEngine.ParseInputUrl("https://gamebanana.com/skins/777888");
                var p4 = ModLinkEngine.ParseInputUrl("https://gamebanana.com/sounds/999111");
                var p5 = ModLinkEngine.ParseInputUrl("https://example.com/files/Cloud_Skin.zip?token=abc");
                var p6 = ModLinkEngine.ParseInputUrl("https://example.com/files/StagePack.7z");
                var p7 = ModLinkEngine.ParseInputUrl("https://example.com/files/AudioMod.rar");
                var pBad = ModLinkEngine.ParseInputUrl("https://example.com/not-an-archive.html");
                bool ok = p1.Kind == ModLinkKind.GameBanana && p1.GameBananaModId == "123456"
                    && p2.Kind == ModLinkKind.GameBanana && p2.GameBananaModId == "654321"
                    && p3.Kind == ModLinkKind.GameBanana && p3.GameBananaModId == "777888"
                    && p4.Kind == ModLinkKind.GameBanana && p4.GameBananaModId == "999111"
                    && p5.Kind == ModLinkKind.DirectArchive && p5.SuggestedFileName == "Cloud_Skin.zip"
                    && p6.Kind == ModLinkKind.DirectArchive && p6.SuggestedFileName == "StagePack.7z"
                    && p7.Kind == ModLinkKind.DirectArchive && p7.SuggestedFileName == "AudioMod.rar"
                    && pBad.Kind == ModLinkKind.Invalid;
                check("2. GameBanana URLs (mods/download/skins/sounds) & direct archive URLs parsed accurately", ok,
                    "gb=" + p1.GameBananaModId + "/" + p3.GameBananaModId + " direct=" + p5.SuggestedFileName + " bad=" + pBad.Kind);
            }
            catch (Exception ex) { check("2. URL parsing", false, ex.ToString()); }

            // 3. GameBanana API v11 profile JSON parsing (author, category, thumbnail, file descriptions)
            try
            {
                string sampleJson = "{"
                    + "\"_idRow\": 482910, \"_sName\": \"Cyber Mario\", \"_sVersion\": \"2.1\", \"_tsDateUpdated\": 1734652800,"
                    + "\"_sProfileUrl\": \"https://gamebanana.com/mods/482910\","
                    + "\"_aSubmitter\": {\"_sName\": \"ModArtist\"},"
                    + "\"_aCategory\": {\"_sName\": \"Skins\"},"
                    + "\"_aPreviewMedia\": {\"_aImages\": [{\"_sBaseUrl\": \"https://images.gamebanana.com/img/ss/mods\", \"_sFile220\": \"220-90_abc.jpg\"}]},"
                    + "\"_aFiles\": ["
                    + "  {\"_sFile\": \"cyber_mario_c03.zip\", \"_sDownloadUrl\": \"https://gamebanana.com/dl/111\", \"_sMd5Checksum\": \"deadbeef\", \"_nFilesize\": 2048576, \"_sDescription\": \"Standard c03 slot\"},"
                    + "  {\"_sFile\": \"cyber_mario_c05.7z\", \"_sDownloadUrl\": \"https://gamebanana.com/dl/222\", \"_sMd5Checksum\": \"cafebabe\", \"_nFilesize\": 1500000, \"_sDescription\": \"Alt c05 slot\"}"
                    + "]}";
                var prof = GameBananaClient.ParseProfilePageJson(sampleJson, "482910");
                bool ok = prof != null && prof.ModId == "482910" && prof.Name == "Cyber Mario"
                    && prof.Author == "ModArtist" && prof.Category == "Skins"
                    && prof.ThumbnailUrl == "https://images.gamebanana.com/img/ss/mods/220-90_abc.jpg"
                    && prof.Files.Count == 2
                    && prof.Files[0].Description == "Standard c03 slot"
                    && prof.Files[1].Description == "Alt c05 slot";
                check("3. GameBanana API v11 profile parser extracts author, category, thumbnail & file descriptions", ok,
                    prof == null ? "null" : ("author=" + prof.Author + " cat=" + prof.Category + " files=" + prof.Files.Count));
            }
            catch (Exception ex) { check("3. API v11 profile parser", false, ex.ToString()); }

            // 4. Archive extraction (.zip) + root unwrapping (wrapper folder + ultimate/mods/<Mod>/ + ignoring __MACOSX)
            try
            {
                string srcZipDir = Path.Combine(workDir, "zip_src");
                W(srcZipDir, "__MACOSX/ignored.txt", "mac");
                W(srcZipDir, "OuterWrapper/ultimate/mods/CyberMario/fighter/mario/model/body/c03/model.numdlb", "MARIO_C03_MODEL");
                W(srcZipDir, "OuterWrapper/ultimate/mods/CyberMario/info.toml", "display_name = \"Cyber Mario\"\n");
                string zipPath = Path.Combine(workDir, "cyber_mario.zip");
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(srcZipDir, zipPath);

                string extDir = Path.Combine(workDir, "zip_ext");
                string err;
                bool extracted = ModLinkEngine.ExtractArchive(zipPath, extDir, out err);
                string root = ModLinkEngine.FindModRoot(extDir);
                bool unwrapped = extracted && string.Equals(Path.GetFileName(root), "CyberMario", StringComparison.OrdinalIgnoreCase)
                    && E(root, "fighter/mario/model/body/c03/model.numdlb");
                check("4. .zip extraction & ARCropolis root unwrapping (nested ultimate/mods/<Mod>/ & __MACOSX)", unwrapped,
                    "extracted=" + extracted + " root=" + Path.GetFileName(root) + " err=" + err);
            }
            catch (Exception ex) { check("4. Archive extraction & unwrap", false, ex.ToString()); }

            // 5. Mod type classification (Cosmetic, Moveset, Stage, Audio/UI, Pure Skyline Plugin)
            try
            {
                string dCos = Path.Combine(workDir, "cls_cosmetic");
                W(dCos, "fighter/cloud/model/body/c02/model.numdlb", "x");
                var aCos = ModLinkEngine.AnalyzeMod(dCos);

                string dMov = Path.Combine(workDir, "cls_moveset");
                W(dMov, "fighter/mario/model/body/c00/model.numdlb", "x");
                W(dMov, "param/fighter/fighter_param.prc", "x");
                var aMov = ModLinkEngine.AnalyzeMod(dMov);

                string dStg = Path.Combine(workDir, "cls_stage");
                W(dStg, "stage/battlefield/normal/model/model.numdlb", "x");
                var aStg = ModLinkEngine.AnalyzeMod(dStg);

                string dAud = Path.Combine(workDir, "cls_audio");
                W(dAud, "stream;/sound/bgm/bgm_custom.nus3audio", "x");
                var aAud = ModLinkEngine.AnalyzeMod(dAud);

                string dPlug = Path.Combine(workDir, "cls_plugin");
                W(dPlug, "skyline/plugins/libcool_plugin.nro", "NRO_BYTES");
                var aPlug = ModLinkEngine.AnalyzeMod(dPlug);

                bool ok = aCos.ModType == ModContentType.CosmeticSkin
                    && aMov.ModType == ModContentType.MovesetGameplay
                    && aStg.ModType == ModContentType.Stage
                    && aAud.ModType == ModContentType.AudioUiOther
                    && aPlug.ModType == ModContentType.SkylinePlugin && aPlug.IsPureSkylinePlugin;
                check("5. Mod type classification (Cosmetic, Moveset, Stage, Audio/UI, Pure Skyline Plugin)", ok,
                    aCos.ModType + "/" + aMov.ModType + "/" + aStg.ModType + "/" + aAud.ModType + "/" + aPlug.ModType);
            }
            catch (Exception ex) { check("5. Mod classification", false, ex.ToString()); }

            // 6. Slot detection across fighter/, ui/replace/chara, sound/bank/fighter, and config.json
            try
            {
                string dDet = Path.Combine(workDir, "slot_detect");
                W(dDet, "fighter/mario/model/body/c03/model.numdlb", "m3");
                W(dDet, "ui/replace/chara/chara_0/chara_0_mario_03.bntx", "u3");
                W(dDet, "sound/bank/fighter/se_mario_c03.nus3audio", "s3");
                W(dDet, "config.json", "{\"share-to-vanilla\":{\"fighter/mario/model/body/c03/model.numdlb\":[\"fighter/mario/model/body/c05/model.numdlb\"]}}");
                var an = ModLinkEngine.AnalyzeMod(dDet);
                var c03 = an.Slots.FirstOrDefault(s => s.Fighter == "mario" && s.Slot == "c03");
                var c05 = an.Slots.FirstOrDefault(s => s.Fighter == "mario" && s.Slot == "c05");
                bool ok = an.IsRemappable && !an.HasFixedSlotWarning
                    && c03 != null && c03.Sources.Count == 4
                    && c05 != null && c05.Sources.Contains("config.json");
                check("6. Slot detection across fighter/, ui/chara, sound/, and config.json", ok,
                    "slots=" + an.Slots.Count + " c03Sources=" + (c03 != null ? c03.Sources.Count : 0));
            }
            catch (Exception ex) { check("6. Slot detection", false, ex.ToString()); }

            // 7. Single slot remapping (c03 -> c02) across folders, portraits, audio & config.json
            try
            {
                string dRem = Path.Combine(workDir, "remap_single");
                W(dRem, "fighter/mario/model/body/c03/model.numdlb", "BODY_C03");
                W(dRem, "fighter/mario/effect/c03/ef_mario.eff", "EFF_C03");
                W(dRem, "ui/replace/chara/chara_0/chara_0_mario_03.bntx", "UI0_03");
                W(dRem, "ui/replace_patch/chara/chara_1/chara_1_mario_03.bntx", "UI1_03");
                W(dRem, "sound/bank/fighter/vc_mario_c03.nus3audio", "VC_03");
                W(dRem, "fighter/luigi/model/body/c03/model.numdlb", "LUIGI_UNTOUCHED");
                W(dRem, "config.json", "{\n  \"new-dir-files\": {\n    \"fighter/mario/model/body/c03\": [\"fighter/mario/model/body/c03/extra.nutexb\"]\n  },\n  \"share-to-vanilla\": {\n    \"ui/replace/chara/chara_0/chara_0_mario_03.bntx\": [\"vc_mario_c03.nus3audio\"]\n  }\n}\n");

                var reqs = new List<SlotRemapRequest> { new SlotRemapRequest { Fighter = "mario", FromSlot = "c03", ToSlot = "c02" } };
                var rr = ModLinkEngine.ApplySlotRemaps(dRem, reqs);
                string cfgAfter = R(dRem, "config.json") ?? "";
                bool ok = rr.Ok && rr.RenamedDirs == 2 && rr.RenamedUiFiles == 2 && rr.RenamedAudioFiles == 1 && rr.RewroteConfigJson
                    && R(dRem, "fighter/mario/model/body/c02/model.numdlb") == "BODY_C03"
                    && R(dRem, "fighter/mario/effect/c02/ef_mario.eff") == "EFF_C03"
                    && !E(dRem, "fighter/mario/model/body/c03")
                    && R(dRem, "ui/replace/chara/chara_0/chara_0_mario_02.bntx") == "UI0_03"
                    && R(dRem, "ui/replace_patch/chara/chara_1/chara_1_mario_02.bntx") == "UI1_03"
                    && R(dRem, "sound/bank/fighter/vc_mario_c02.nus3audio") == "VC_03"
                    && R(dRem, "fighter/luigi/model/body/c03/model.numdlb") == "LUIGI_UNTOUCHED"
                    && cfgAfter.Contains("fighter/mario/model/body/c02")
                    && cfgAfter.Contains("chara_0_mario_02.bntx")
                    && cfgAfter.Contains("vc_mario_c02.nus3audio")
                    && !cfgAfter.Contains("c03") && !cfgAfter.Contains("_03.bntx");
                check("7. Two-phase remap c03 -> c02 (dirs, portraits, audio, config.json; unrelated fighter untouched)", ok,
                    "ok=" + rr.Ok + " dirs=" + rr.RenamedDirs + " ui=" + rr.RenamedUiFiles + " aud=" + rr.RenamedAudioFiles);
            }
            catch (Exception ex) { check("7. Single remap c03 -> c02", false, ex.ToString()); }

            // 8. Conflict-safe slot SWAP (c02 <-> c03) without collision or data loss
            try
            {
                string dSwap = Path.Combine(workDir, "remap_swap");
                W(dSwap, "fighter/cloud/model/body/c02/model.numdlb", "PAYLOAD_ORIGINALLY_C02");
                W(dSwap, "fighter/cloud/model/body/c03/model.numdlb", "PAYLOAD_ORIGINALLY_C03");
                W(dSwap, "ui/replace/chara/chara_0/chara_0_cloud_02.bntx", "UI_ORIG_02");
                W(dSwap, "ui/replace/chara/chara_0/chara_0_cloud_03.bntx", "UI_ORIG_03");
                W(dSwap, "sound/bank/fighter/se_cloud_c02.nus3audio", "SND_ORIG_02");
                W(dSwap, "sound/bank/fighter/se_cloud_c03.nus3audio", "SND_ORIG_03");
                W(dSwap, "config.json", "{\"a\":\"fighter/cloud/model/body/c02/a.bin\",\"b\":\"fighter/cloud/model/body/c03/b.bin\"}");

                var reqs = new List<SlotRemapRequest>
                {
                    new SlotRemapRequest { Fighter = "cloud", FromSlot = "c02", ToSlot = "c03" },
                    new SlotRemapRequest { Fighter = "cloud", FromSlot = "c03", ToSlot = "c02" }
                };
                var rr = ModLinkEngine.ApplySlotRemaps(dSwap, reqs);
                string cfg = R(dSwap, "config.json") ?? "";
                bool ok = rr.Ok
                    && R(dSwap, "fighter/cloud/model/body/c03/model.numdlb") == "PAYLOAD_ORIGINALLY_C02"
                    && R(dSwap, "fighter/cloud/model/body/c02/model.numdlb") == "PAYLOAD_ORIGINALLY_C03"
                    && R(dSwap, "ui/replace/chara/chara_0/chara_0_cloud_03.bntx") == "UI_ORIG_02"
                    && R(dSwap, "ui/replace/chara/chara_0/chara_0_cloud_02.bntx") == "UI_ORIG_03"
                    && R(dSwap, "sound/bank/fighter/se_cloud_c03.nus3audio") == "SND_ORIG_02"
                    && R(dSwap, "sound/bank/fighter/se_cloud_c02.nus3audio") == "SND_ORIG_03"
                    && cfg.Contains("\"a\":\"fighter/cloud/model/body/c03/a.bin\"")
                    && cfg.Contains("\"b\":\"fighter/cloud/model/body/c02/b.bin\"");
                check("8. Two-phase conflict-safe slot swap (c02 <-> c03) preserves both payloads cleanly", ok,
                    "ok=" + rr.Ok + " err=" + rr.Error);
            }
            catch (Exception ex) { check("8. Slot swap c02 <-> c03", false, ex.ToString()); }

            // 9. Duplicate target slot validation prevents collisions for same fighter
            try
            {
                var detected = new List<FighterSlotInfo>
                {
                    new FighterSlotInfo { Fighter = "mario", Slot = "c02", SlotIndex = 2 },
                    new FighterSlotInfo { Fighter = "mario", Slot = "c03", SlotIndex = 3 }
                };
                var badReqs = new List<SlotRemapRequest>
                {
                    new SlotRemapRequest { Fighter = "mario", FromSlot = "c02", ToSlot = "c01" },
                    new SlotRemapRequest { Fighter = "mario", FromSlot = "c03", ToSlot = "c01" }
                };
                string err;
                bool rejected = !ModLinkEngine.ValidateRemaps(detected, badReqs, out err) && err.Contains("Duplicate");

                var goodReqs = new List<SlotRemapRequest>
                {
                    new SlotRemapRequest { Fighter = "mario", FromSlot = "c02", ToSlot = "c03" },
                    new SlotRemapRequest { Fighter = "mario", FromSlot = "c03", ToSlot = "c02" }
                };
                string err2;
                bool accepted = ModLinkEngine.ValidateRemaps(detected, goodReqs, out err2);
                check("9. Duplicate target slot validation rejects collisions and allows valid swaps", rejected && accepted,
                    "rejected=" + rejected + " accepted=" + accepted + " err=" + err);
            }
            catch (Exception ex) { check("9. Duplicate slot validation", false, ex.ToString()); }

            // 10. Fixed-slot & non-remappable guardrails (.nro blocks override; ui_chara_db.prcxml warns with advanced override; Stage disables)
            try
            {
                string dNro = Path.Combine(workDir, "guard_nro");
                W(dNro, "fighter/mario/model/body/c03/model.numdlb", "x");
                W(dNro, "skyline/plugins/libmario_moveset.nro", "NRO");
                var aNro = ModLinkEngine.AnalyzeMod(dNro);

                string dDb = Path.Combine(workDir, "guard_db");
                W(dDb, "fighter/mario/model/body/c03/model.numdlb", "x");
                W(dDb, "ui/param/database/ui_chara_db.prcxml", "<struct/>");
                var aDb = ModLinkEngine.AnalyzeMod(dDb);

                string dStg = Path.Combine(workDir, "guard_stage");
                W(dStg, "stage/final/normal/model/stage.numdlb", "x");
                var aStg = ModLinkEngine.AnalyzeMod(dStg);

                bool ok = !aNro.IsRemappable && aNro.HasFixedSlotWarning && !aNro.AllowAdvancedOverride
                    && !aDb.IsRemappable && aDb.HasFixedSlotWarning && aDb.AllowAdvancedOverride
                    && !aStg.IsRemappable && !aStg.HasFixedSlotWarning && !aStg.AllowAdvancedOverride;
                check("10. Fixed-slot guardrails (.nro blocks override; ui_chara_db.prcxml warns w/ override; Stage disables)", ok,
                    "nro=" + aNro.AllowAdvancedOverride + " db=" + aDb.AllowAdvancedOverride + " stg=" + aStg.IsRemappable);
            }
            catch (Exception ex) { check("10. Guardrails", false, ex.ToString()); }

            // 11. FAT32 folder sanitization & GameBanana auto-link entry generation
            try
            {
                var remaps = new List<SlotRemapRequest> { new SlotRemapRequest { Fighter = "mario", FromSlot = "c03", ToSlot = "c02" } };
                string f1 = ModLinkEngine.SanitizeFat32FolderName("Cyber: Mario? <HD> / Skin...", remaps);
                string f2 = ModLinkEngine.SanitizeFat32FolderName("CON", null);
                var prof = new GbModProfile { ModId = "482910", Name = "Cyber Mario", Version = "2.1", DateUpdated = 1734652800, ProfileUrl = "https://gamebanana.com/mods/482910" };
                var fi = new GbFileInfo { FileName = "cyber_mario.zip", Md5 = "deadbeef" };
                var mapEntry = ModLinkEngine.BuildGameBananaMapping(f1, prof, fi);

                string mapPath = Path.Combine(workDir, "gb_autolink.json");
                var dict = new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);
                dict[mapEntry.Folder] = mapEntry;
                GameBananaClient.SaveMappings(dict, mapPath);
                var loaded = GameBananaClient.LoadMappings(mapPath);

                bool ok = !f1.Contains(":") && !f1.Contains("?") && !f1.Contains("<") && !f1.Contains("/")
                    && f1.EndsWith("_c02") && f2 == "CON_mod"
                    && loaded.ContainsKey(f1) && loaded[f1].ModId == "482910" && loaded[f1].InstalledMd5 == "deadbeef";
                check("11. FAT32 folder sanitization & gamebanana_mods.json auto-link persistence", ok,
                    "f1=" + f1 + " f2=" + f2 + " loaded=" + loaded.Count);
            }
            catch (Exception ex) { check("11. FAT32 & auto-link", false, ex.ToString()); }

            // 12. End-to-end local SD install (cosmetic mod + pure Skyline plugin + Smash heartbeat refusal)
            try
            {
                string sdRoot = Path.Combine(workDir, "dummy_sd_install");
                Directory.CreateDirectory(sdRoot);
                var target = new SdPushTarget(sdRoot);

                // A: Cosmetic mod install
                string modSrc = Path.Combine(workDir, "install_cos_src");
                W(modSrc, "fighter/mario/model/body/c02/model.numdlb", "MARIO_MOD_BYTES");
                W(modSrc, "ui/replace/chara/chara_0/chara_0_mario_02.bntx", "UI_BYTES");
                ModLinkEngine.HeartbeatCheckHook = t => 0;
                var rCos = ModLinkEngine.InstallStagedMod(modSrc, "Cyber_Mario_c02", false, target, null);

                // B: Pure Skyline plugin install
                string plugSrc = Path.Combine(workDir, "install_plug_src");
                W(plugSrc, "skyline/plugins/libtest_link_plugin.nro", "NRO_BINARY_DATA");
                var rPlug = ModLinkEngine.InstallStagedMod(plugSrc, "", true, target, null);

                // C: Heartbeat refusal when Smash is running
                ModLinkEngine.HeartbeatCheckHook = t => 1;
                var rRefused = ModLinkEngine.InstallStagedMod(modSrc, "ShouldNotWrite", false, target, null);
                ModLinkEngine.HeartbeatCheckHook = null;

                bool ok = rCos.Ok && rCos.VerifiedFiles == 2
                    && R(sdRoot, "ultimate/mods/Cyber_Mario_c02/fighter/mario/model/body/c02/model.numdlb") == "MARIO_MOD_BYTES"
                    && rPlug.Ok && rPlug.VerifiedFiles == 1
                    && R(sdRoot, ModLinkEngine.SkylinePluginsRelPath + "/libtest_link_plugin.nro") == "NRO_BINARY_DATA"
                    && rRefused.Refused && !rRefused.Ok
                    && !E(sdRoot, "ultimate/mods/ShouldNotWrite");
                check("12. End-to-end SD install (cosmetic mod + pure Skyline .nro plugin + Smash heartbeat refusal)", ok,
                    "cos=" + rCos.Ok + "(" + rCos.VerifiedFiles + ") plug=" + rPlug.Ok + " refused=" + rRefused.Refused);
            }
            catch (Exception ex)
            {
                ModLinkEngine.HeartbeatCheckHook = null;
                check("12. End-to-end SD install", false, ex.ToString());
            }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v145_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
