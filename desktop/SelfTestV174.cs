// v1.7.4: Self-tests (--test-v174) for the real-mod fixes: UTF-16 .xmsbt,
// fighter-scoped .prcxml slot keys (nXX_index / characall_label_cXX),
// .prcx binary remap, config.json direct/trail/Kirby-cap paths, Kirby cap
// renames, .png/.bftex UI portraits, and warn-on-unchanged special files.
// Strictly local: temp staging folders only. NEVER touches a real Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class SelfTestV174
    {
        static void W(string root, string rel, string text)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text, new UTF8Encoding(false));
        }

        static void WB(string root, string rel, byte[] bytes)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllBytes(p, bytes);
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

            string tmp = Path.Combine(Path.GetTempPath(), "sua_v174_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmp);

                // 1. Version
                try
                {
                    bool verOk = RemoteSources.AppVersion == "1.7.71" && typeof(Program).Assembly.GetName().Version.ToString() == "1.7.71.0";
                    check("1. App version is 1.7.71 (1.7.71.0)", verOk,
                        "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);
                }
                catch (Exception ex) { check("1. App version is 1.7.71 (1.7.71.0)", false, ex.ToString()); }

                // 2. Real-mod shape: UTF-16 xmsbt + patch prcxml + prcx + config gaps + kirby cap
                try
                {
                    string mod = Path.Combine(tmp, "mod_real");
                    W(mod, "fighter/shulk/model/body/c01/model.numdlb", "body01");
                    W(mod, "fighter/kirby/model/copy_shulk_cap/c01/model.numdlb", "cap01");
                    W(mod, "ui/replace/chara/chara_1/chara_1_shulk_01.png", "png");
                    W(mod, "ui/replace/chara/chara_2/chara_2_shulk_01.bftex", "bftex");
                    W(mod, "effect/fighter/shulk/trail_c01/trail.nutexb", "trail");
                    W(mod, "config.json",
                        "{\"new-dir-files\":{\"fighter/shulk/c01\":[\"fighter/shulk/c01/camera\"]},"
                        + "\"share-to-vanilla\":{\"effect/fighter/shulk/trail_c01/trail.nutexb\":\"effect/fighter/shulk/trail_c01/trail.nutexb\"},"
                        + "\"kirby\":\"fighter/kirby/model/copy_shulk_cap/c01/model.numdlb\"}");
                    string xmsbt = "<?xml version=\"1.0\" encoding=\"utf-16\"?><xmsbt>"
                        + "<entry label=\"nam_chr1_01_shulk\">Chef</entry>"
                        + "<entry label=\"nam_stage_name_01_shulk\">CHEF</entry>"
                        + "<entry label=\"nam_chr1_01_link\">Link</entry></xmsbt>";
                    var xmsbtBytes = new List<byte> { 0xFF, 0xFE };
                    xmsbtBytes.AddRange(Encoding.Unicode.GetBytes(xmsbt));
                    WB(mod, "ui/message/msg_name.xmsbt", xmsbtBytes.ToArray());
                    W(mod, "ui/param/database/ui_chara_db.prcxml",
                        "<struct><list hash=\"db_root\">"
                        + "<struct index=\"0\"><hash40 index=\"0\">dummy</hash40></struct>"
                        + "<struct index=\"57\"><byte hash=\"n01_index\">1</byte>"
                        + "<hash40 hash=\"characall_label_c01\">vc_narration_characall_shulk</hash40>"
                        + "<hash40 hash=\"characall_label_article_c01\">vc_narration_characall_shulk</hash40></struct>"
                        + "</list></struct>");
                    WB(mod, "ui/param/database/ui_chara_db.prcx", BinarySlotRemap.BuildTestPrc());

                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("shulk", "c01", "c02") });
                    byte[] xAfter = File.ReadAllBytes(Path.Combine(mod, "ui\\message\\msg_name.xmsbt"));
                    string xText = Encoding.Unicode.GetString(xAfter, 2, xAfter.Length - 2);
                    string prcxml = R(mod, "ui/param/database/ui_chara_db.prcxml");
                    string cfg = R(mod, "config.json");
                    bool ok = r.Ok
                        && E(mod, "fighter/shulk/model/body/c02/model.numdlb")
                        && E(mod, "fighter/kirby/model/copy_shulk_cap/c02/model.numdlb")
                        && E(mod, "ui/replace/chara/chara_1/chara_1_shulk_02.png")
                        && E(mod, "ui/replace/chara/chara_2/chara_2_shulk_02.bftex")
                        && xAfter[0] == 0xFF && xAfter[1] == 0xFE
                        && xText.Contains("nam_chr1_02_shulk")
                        && xText.Contains("nam_stage_name_02_shulk")
                        && xText.Contains("nam_chr1_01_link")
                        && prcxml.Contains("n02_index") && !prcxml.Contains("n01_index")
                        && prcxml.Contains("characall_label_c02")
                        && prcxml.Contains("characall_label_article_c02")
                        && cfg.Contains("fighter/shulk/c02") && !cfg.Contains("fighter/shulk/c01")
                        && cfg.Contains("trail_c02") && !cfg.Contains("trail_c01")
                        && cfg.Contains("copy_shulk_cap/c02")
                        && r.Warnings.Count == 0;
                    check("2. Real-mod special files remap (xmsbt/prcxml/config/kirby)", ok,
                        "rewroteText=" + r.RewroteTextFiles + " warnings=" + string.Join(" | ", r.Warnings.ToArray()));
                }
                catch (Exception ex) { check("2. Real-mod special files remap (xmsbt/prcxml/config/kirby)", false, ex.ToString()); }

                // 3. Full ui_chara_db.prcxml: only the moved fighter's entry changes
                try
                {
                    string mod = Path.Combine(tmp, "mod_full_db");
                    W(mod, "fighter/ike/model/body/c01/model.numdlb", "body01");
                    var sb = new StringBuilder("<struct><list hash=\"db_root\">");
                    sb.Append("<struct index=\"1\"><byte hash=\"n01_index\">0</byte>"
                        + "<hash40 hash=\"characall_label_c01\">vc_narration_characall_mario</hash40></struct>");
                    sb.Append("<struct index=\"32\"><byte hash=\"n01_index\">1</byte>"
                        + "<hash40 hash=\"characall_label_c01\">vc_narration_characall_ike</hash40></struct>");
                    sb.Append("</list></struct>");
                    W(mod, "ui/param/database/ui_chara_db.prcxml", sb.ToString());
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("ike", "c01", "c02") });
                    string prcxml = R(mod, "ui/param/database/ui_chara_db.prcxml");
                    bool ok = r.Ok
                        && prcxml.Contains("characall_label_c01\">vc_narration_characall_mario")
                        && prcxml.Contains("characall_label_c02\">vc_narration_characall_ike")
                        && prcxml.Contains("n01_index") && prcxml.Contains("n02_index");
                    check("3. Full prcxml scopes slot keys to moved fighter", ok, "rewroteText=" + r.RewroteTextFiles);
                }
                catch (Exception ex) { check("3. Full prcxml scopes slot keys to moved fighter", false, ex.ToString()); }

                // 4. Unidentifiable entry: slot keys left alone + warning, swap still succeeds
                try
                {
                    string mod = Path.Combine(tmp, "mod_unknown_entry");
                    W(mod, "fighter/jack/model/body/c04/model.numdlb", "body04");
                    var sb = new StringBuilder("<struct><list hash=\"db_root\">");
                    sb.Append("<struct index=\"1\"><byte hash=\"n04_index\">0</byte>"
                        + "<hash40 hash=\"characall_label_c04\">vc_narration_characall_mario</hash40></struct>");
                    sb.Append("<struct index=\"71\"><byte hash=\"n04_index\">12</byte>"
                        + "<hash40 hash=\"characall_label_c12\">vc_narration_characall_gundam</hash40></struct>");
                    sb.Append("</list></struct>");
                    W(mod, "ui/param/database/ui_chara_db.prcxml", sb.ToString());
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("jack", "c04", "c02") });
                    string prcxml = R(mod, "ui/param/database/ui_chara_db.prcxml");
                    bool ok = r.Ok && E(mod, "fighter/jack/model/body/c02/model.numdlb")
                        && !prcxml.Contains("n02_index")
                        && prcxml.Contains("characall_label_c12")
                        && r.Warnings.Count == 1 && r.Warnings[0].Contains("ui_chara_db.prcxml");
                    check("4. Unidentifiable prcxml entry warns instead of guessing", ok,
                        "warnings=" + string.Join(" | ", r.Warnings.ToArray()));
                }
                catch (Exception ex) { check("4. Unidentifiable prcxml entry warns instead of guessing", false, ex.ToString()); }

                // 5. .prcx binary remap fires through ApplySlotRemaps
                try
                {
                    string mod = Path.Combine(tmp, "mod_prcx");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    WB(mod, "ui/param/database/ui_chara_db.prcx", BinarySlotRemap.BuildTestPrc());
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    byte[] after = File.ReadAllBytes(Path.Combine(mod, "ui\\param\\database\\ui_chara_db.prcx"));
                    bool ok = r.Ok && r.RewroteBinaryFiles == 1
                        && BinarySlotRemap.TestPrcHasKey(after, "ui_series_id_c02", 0)
                        && BinarySlotRemap.TestPrcHasKey(after, "n03_index", 1);
                    check("5. .prcx remapped as binary prc", ok, "rewroteBinary=" + r.RewroteBinaryFiles);
                }
                catch (Exception ex) { check("5. .prcx remapped as binary prc", false, ex.ToString()); }
            }
            catch (Exception ex) { check("v1.7.4 self-test crashed", false, ex.ToString()); }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }

            log.Add("v1.7.4 self-test: " + passed + " passed, " + failed + " failed.");
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v174.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v173.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v172.log"), log.ToArray()); } catch { }
            return failed == 0 ? 0 : 1;
        }
    }
}
