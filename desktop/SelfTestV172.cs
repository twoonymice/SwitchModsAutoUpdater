// v1.7.2: Self-tests (--test-v172) for the deeper Fighter Slot swap in ModLinkEngine.ApplySlotRemaps:
// effect folder/file renames, plain-text .prcxml/.xmsbt slot entries, config.json effect references,
// and the raw binary .prc/.msbt/.nro warning.
// Strictly local: temp staging folders only. NEVER touches a real Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class SelfTestV172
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

        static SlotRemapRequest Req(string fighter, string from, string to)
        {
            return new SlotRemapRequest { Fighter = fighter, FromSlot = from, ToSlot = to };
        }

        public static int Run(string outDir)
        {
            try { Directory.CreateDirectory(outDir); } catch { }
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail);
            };

            string tmp = Path.Combine(Path.GetTempPath(), "sua_v172_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmp);

                // 1. Version
                try
                {
                    bool verOk = RemoteSources.AppVersion == "1.7.27" && typeof(Program).Assembly.GetName().Version.ToString() == "1.7.27.0";
                    check("1. App version is 1.7.27 (1.7.27.0)", verOk,
                        "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);
                }
                catch (Exception ex) { check("1. App version is 1.7.27 (1.7.27.0)", false, ex.ToString()); }

                // 2. Effect dir + ef_ file rename on a single remap; unrelated fighter untouched
                try
                {
                    string mod = Path.Combine(tmp, "mod_effect_single");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    W(mod, "effect/fighter/mario/c03/ef_mario_c03.eff", "eff03");
                    W(mod, "effect/fighter/mario/model/c03/ef_mario_c03.ptcl", "ptcl03");
                    W(mod, "effect/fighter/luigi/c03/ef_luigi_c03.eff", "luigi03");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    bool ok = r.Ok
                        && R(mod, "effect/fighter/mario/c02/ef_mario_c02.eff") == "eff03"
                        && R(mod, "effect/fighter/mario/model/c02/ef_mario_c02.ptcl") == "ptcl03"
                        && !E(mod, "effect/fighter/mario/c03")
                        && !E(mod, "effect/fighter/mario/model/c03")
                        && R(mod, "fighter/mario/model/body/c02/model.numdlb") == "body03"
                        && R(mod, "effect/fighter/luigi/c03/ef_luigi_c03.eff") == "luigi03"
                        && r.RenamedEffectDirs == 2 && r.RenamedEffectFiles == 2
                        && r.Warnings.Count == 0;
                    check("2. Effect folders/files renamed c03->c02, unrelated fighter effect untouched", ok,
                        "ok=" + r.Ok + " effDirs=" + r.RenamedEffectDirs + " effFiles=" + r.RenamedEffectFiles + " err=" + r.Error);
                }
                catch (Exception ex) { check("2. Effect folders/files renamed c03->c02", false, ex.ToString()); }

                // 3. Effect swap c02 <-> c03 preserves both payloads (dirs and ef_ files)
                try
                {
                    string mod = Path.Combine(tmp, "mod_effect_swap");
                    W(mod, "fighter/mario/model/body/c02/model.numdlb", "body02");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    W(mod, "effect/fighter/mario/c02/ef_mario_c02.eff", "EFF02");
                    W(mod, "effect/fighter/mario/c03/ef_mario_c03.eff", "EFF03");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest>
                    {
                        Req("mario", "c02", "c03"), Req("mario", "c03", "c02")
                    });
                    bool ok = r.Ok
                        && R(mod, "effect/fighter/mario/c02/ef_mario_c02.eff") == "EFF03"
                        && R(mod, "effect/fighter/mario/c03/ef_mario_c03.eff") == "EFF02"
                        && R(mod, "fighter/mario/model/body/c02/model.numdlb") == "body03"
                        && R(mod, "fighter/mario/model/body/c03/model.numdlb") == "body02"
                        && r.RenamedEffectDirs == 2 && r.RenamedEffectFiles == 2;
                    check("3. Effect swap c02<->c03 preserves both payloads", ok,
                        "ok=" + r.Ok + " effDirs=" + r.RenamedEffectDirs + " effFiles=" + r.RenamedEffectFiles + " err=" + r.Error);
                }
                catch (Exception ex) { check("3. Effect swap c02<->c03 preserves both payloads", false, ex.ToString()); }

                // 4. ui_chara_db.prcxml + msg_name.xmsbt entries remapped; other fighter untouched
                try
                {
                    string mod = Path.Combine(tmp, "mod_text");
                    W(mod, "ui/param/database/ui_chara_db.prcxml",
                        "<struct>\n" +
                        "  <value>fighter/mario/c03</value>\n" +
                        "  <value>effect/fighter/mario/c03/ef_mario_c03.eff</value>\n" +
                        "  <value>ui_chara_mario_03</value>\n" +
                        "  <value>fighter/luigi/c03</value>\n" +
                        "  <value>ui_chara_luigi_03</value>\n" +
                        "</struct>\n");
                    W(mod, "ui/message/msg_name.xmsbt",
                        "<entry label=\"nam_chr1_03_mario\"><text>Red Mario</text></entry>\n" +
                        "<entry label=\"nam_chr2_03_mario\"><text>Mario Alt</text></entry>\n" +
                        "<entry label=\"nam_chr1_03_luigi\"><text>Luigi</text></entry>\n");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    string prcxml = R(mod, "ui/param/database/ui_chara_db.prcxml") ?? "";
                    string xmsbt = R(mod, "ui/message/msg_name.xmsbt") ?? "";
                    bool ok = r.Ok
                        && prcxml.Contains("fighter/mario/c02")
                        && prcxml.Contains("effect/fighter/mario/c02/ef_mario_c02.eff")
                        && prcxml.Contains("ui_chara_mario_02")
                        && !prcxml.Contains("mario/c03") && !prcxml.Contains("mario_03")
                        && prcxml.Contains("fighter/luigi/c03") && prcxml.Contains("ui_chara_luigi_03")
                        && xmsbt.Contains("nam_chr1_02_mario") && xmsbt.Contains("nam_chr2_02_mario")
                        && !xmsbt.Contains("_03_mario")
                        && xmsbt.Contains("nam_chr1_03_luigi")
                        && r.RewroteTextFiles == 2 && r.Warnings.Count == 0;
                    check("4. ui_chara_db.prcxml + msg_name.xmsbt entries remapped, other fighter untouched", ok,
                        "ok=" + r.Ok + " textFiles=" + r.RewroteTextFiles + " err=" + r.Error);
                }
                catch (Exception ex) { check("4. ui_chara_db.prcxml + msg_name.xmsbt entries remapped", false, ex.ToString()); }

                // 5. RewriteSlotText swap stays conflict-safe through the tokens
                try
                {
                    string text = "mario_c02 c03_mario nam_chr1_02_mario nam_chr1_03_mario ui_chara_mario_02 luigi_c02 ef_mario_c02.eff";
                    string swapped = ModLinkEngine.RewriteSlotText(text, new List<SlotRemapRequest>
                    {
                        Req("mario", "c02", "c03"), Req("mario", "c03", "c02")
                    });
                    bool ok = swapped == "mario_c03 c02_mario nam_chr1_03_mario nam_chr1_02_mario ui_chara_mario_03 luigi_c02 ef_mario_c03.eff";
                    check("5. RewriteSlotText c02<->c03 swap is conflict-safe, other fighter untouched", ok,
                        "result=" + swapped);
                }
                catch (Exception ex) { check("5. RewriteSlotText c02<->c03 swap is conflict-safe", false, ex.ToString()); }

                // 6. config.json effect references rewritten (plain and JSON-escaped slashes)
                try
                {
                    string mod = Path.Combine(tmp, "mod_config");
                    W(mod, "config.json",
                        "{\"new-dir-files\":{" +
                        "\"effect/fighter/mario/c03/ef_mario_c03.eff\":[\"effect/fighter/mario/c03/ef_mario_c03.eff\"]," +
                        "\"effect\\/fighter\\/mario\\/c03\\/ef_mario_c03.eff\":[]," +
                        "\"fighter/mario/model/body/c03/model.numdlb\":[]," +
                        "\"effect/fighter/luigi/c03/ef_luigi_c03.eff\":[]}}");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    string cfg = R(mod, "config.json") ?? "";
                    bool ok = r.Ok && r.RewroteConfigJson
                        && cfg.Contains("effect/fighter/mario/c02/ef_mario_c02.eff")
                        && cfg.Contains("effect\\/fighter\\/mario\\/c02\\/ef_mario_c02.eff")
                        && cfg.Contains("fighter/mario/model/body/c02/model.numdlb")
                        && cfg.Contains("effect/fighter/luigi/c03/ef_luigi_c03.eff")
                        && !cfg.Contains("mario/c03") && !cfg.Contains("ef_mario_c03");
                    check("6. config.json effect references rewritten", ok,
                        "ok=" + r.Ok + " rewrote=" + r.RewroteConfigJson + " cfg=" + cfg);
                }
                catch (Exception ex) { check("6. config.json effect references rewritten", false, ex.ToString()); }

                // 7. Raw binary .prc/.msbt/.nro -> clear warning, remap still succeeds, binaries untouched
                try
                {
                    string mod = Path.Combine(tmp, "mod_binary");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    W(mod, "ui/param/database/ui_chara_db.prc", "PRC_BINARY");
                    W(mod, "ui/message/msg_name.msbt", "MSBT_BINARY");
                    W(mod, "skyline/plugins/mymod.nro", "NRO_BINARY");
                    W(mod, "ui/param/database/ui_chara_db.prcxml", "<value>ui_chara_mario_03</value>\n");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    bool ok = r.Ok
                        && r.Warnings.Count == 1
                        && r.BinaryFiles.Count == 3
                        && r.BinaryFiles.Contains("skyline/plugins/mymod.nro")
                        && r.BinaryFiles.Contains("ui/message/msg_name.msbt")
                        && r.BinaryFiles.Contains("ui/param/database/ui_chara_db.prc")
                        && r.Log.Any(l => l.StartsWith("WARNING: "))
                        && R(mod, "fighter/mario/model/body/c02/model.numdlb") == "body03"
                        && (R(mod, "ui/param/database/ui_chara_db.prcxml") ?? "").Contains("ui_chara_mario_02")
                        && R(mod, "ui/param/database/ui_chara_db.prc") == "PRC_BINARY"
                        && R(mod, "skyline/plugins/mymod.nro") == "NRO_BINARY";
                    check("7. Raw binary .prc/.msbt/.nro warning surfaced, remap still Ok, binaries untouched", ok,
                        "ok=" + r.Ok + " warnings=" + r.Warnings.Count + " binary=" + string.Join(",", r.BinaryFiles.ToArray()));
                }
                catch (Exception ex) { check("7. Raw binary .prc/.msbt/.nro warning surfaced", false, ex.ToString()); }

                // 8. Text-only mod (.prcxml/.xmsbt) -> no binary warning
                try
                {
                    string mod = Path.Combine(tmp, "mod_text_only");
                    W(mod, "ui/param/database/ui_chara_db.prcxml", "<value>fighter/mario/c03</value>\n");
                    W(mod, "ui/message/msg_name.xmsbt", "<entry label=\"nam_chr1_03_mario\" />\n");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    bool ok = r.Ok && r.Warnings.Count == 0 && r.BinaryFiles.Count == 0
                        && !r.Log.Any(l => l.StartsWith("WARNING: "))
                        && r.RewroteTextFiles == 2;
                    check("8. Text-only mod (.prcxml/.xmsbt) produces no binary warning", ok,
                        "ok=" + r.Ok + " warnings=" + r.Warnings.Count + " binary=" + r.BinaryFiles.Count);
                }
                catch (Exception ex) { check("8. Text-only mod produces no binary warning", false, ex.ToString()); }
            }
            catch (Exception ex) { check("v1.7.2 self-test crashed", false, ex.ToString()); }
            finally { try { Directory.Delete(tmp, true); } catch { } }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v172.log"), log.ToArray(), new UTF8Encoding(false)); } catch { }
            return failed == 0 ? 0 : 1;
        }
    }
}
