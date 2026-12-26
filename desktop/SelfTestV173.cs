// v1.7.3: Self-tests (--test-v173) for the full binary Fighter Slot swap:
// .prc parse/rebuild with Hash40 key+value remapping (fighter-scoped, keys
// re-sorted), .msbt label rename with LBL1 bucket rebuild, .nro same-length
// string patching, and camera/_cXX-dir/sound-bank renames.
// Strictly local: temp staging folders only. NEVER touches a real Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class SelfTestV173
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

            string tmp = Path.Combine(Path.GetTempPath(), "sua_v173_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmp);

                // 1. Version
                try
                {
                    bool verOk = RemoteSources.AppVersion == "1.7.37" && typeof(Program).Assembly.GetName().Version.ToString() == "1.7.37.0";
                    check("1. App version is 1.7.37 (1.7.37.0)", verOk,
                        "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);
                }
                catch (Exception ex) { check("1. App version is 1.7.37 (1.7.37.0)", false, ex.ToString()); }

                // 2. Hash40 known value (vc_narration_characall_geno from modding docs)
                try
                {
                    check("2. Hash40 matches known value",
                        BinarySlotRemap.Hash40("vc_narration_characall_geno") == 0x1b7207b493UL,
                        "hash=0x" + BinarySlotRemap.Hash40("vc_narration_characall_geno").ToString("x"));
                }
                catch (Exception ex) { check("2. Hash40 matches known value", false, ex.ToString()); }

                // 3. PRC swap c02<->c03: mario entry keys swap, link entry untouched, keys sorted
                try
                {
                    byte[] prc = BinarySlotRemap.BuildTestPrc();
                    int changes;
                    byte[] updated = BinarySlotRemap.RemapPrc(prc,
                        new List<SlotRemapRequest> { Req("mario", "c02", "c03"), Req("mario", "c03", "c02") },
                        out changes);
                    bool ok = updated != null && changes >= 3
                        && BinarySlotRemap.TestPrcHasKey(updated, "n02_index", 0)
                        && BinarySlotRemap.TestPrcHasKey(updated, "n03_index", 0)
                        && BinarySlotRemap.TestPrcHasKey(updated, "ui_series_id_c02", 0)
                        && !BinarySlotRemap.TestPrcHasKey(updated, "ui_series_id_c03", 0)
                        && BinarySlotRemap.TestPrcHasKey(updated, "characall_label_c02", 0)
                        && BinarySlotRemap.TestPrcHasKey(updated, "n03_index", 1);
                    check("3. PRC binary swap is fighter-scoped and re-sorted", ok, "changes=" + changes);
                }
                catch (Exception ex) { check("3. PRC binary swap is fighter-scoped and re-sorted", false, ex.ToString()); }

                // 4. PRC single remap c03->c05 renames n03_index to n05_index
                try
                {
                    byte[] prc = BinarySlotRemap.BuildTestPrc();
                    int changes;
                    byte[] updated = BinarySlotRemap.RemapPrc(prc,
                        new List<SlotRemapRequest> { Req("mario", "c03", "c05") }, out changes);
                    bool ok = updated != null
                        && BinarySlotRemap.TestPrcHasKey(updated, "n05_index", 0)
                        && !BinarySlotRemap.TestPrcHasKey(updated, "n03_index", 0)
                        && BinarySlotRemap.TestPrcHasKey(updated, "n03_index", 1);
                    check("4. PRC single remap renames slot keys", ok, "changes=" + changes);
                }
                catch (Exception ex) { check("4. PRC single remap renames slot keys", false, ex.ToString()); }

                // 5. MSBT swap: labels renamed and found in their hash buckets; link untouched
                try
                {
                    byte[] msbt = BinarySlotRemap.BuildTestMsbt();
                    int changes;
                    byte[] updated = BinarySlotRemap.RemapMsbt(msbt,
                        new List<SlotRemapRequest> { Req("mario", "c02", "c03"), Req("mario", "c03", "c02") },
                        out changes);
                    bool ok = updated != null && changes == 2
                        && BinarySlotRemap.TestMsbtLabelLookup(updated, "nam_chr1_02_mario")
                        && BinarySlotRemap.TestMsbtLabelLookup(updated, "nam_chr1_03_mario")
                        && BinarySlotRemap.TestMsbtLabelLookup(updated, "nam_chr1_03_link");
                    check("5. MSBT label swap rebuilds hash buckets", ok, "changes=" + changes);
                }
                catch (Exception ex) { check("5. MSBT label swap rebuilds hash buckets", false, ex.ToString()); }

                // 6. MSBT single remap c03->c05 moves the label to the c05 bucket
                try
                {
                    byte[] msbt = BinarySlotRemap.BuildTestMsbt();
                    int changes;
                    byte[] updated = BinarySlotRemap.RemapMsbt(msbt,
                        new List<SlotRemapRequest> { Req("mario", "c03", "c05") }, out changes);
                    bool ok = updated != null && changes == 1
                        && BinarySlotRemap.TestMsbtLabelLookup(updated, "nam_chr1_05_mario")
                        && !BinarySlotRemap.TestMsbtLabelLookup(updated, "nam_chr1_03_mario")
                        && BinarySlotRemap.TestMsbtLabelLookup(updated, "nam_chr1_03_link");
                    check("6. MSBT single remap moves label bucket", ok, "changes=" + changes);
                }
                catch (Exception ex) { check("6. MSBT single remap moves label bucket", false, ex.ToString()); }

                // 7. Full mod integration: prc + msbt + nro + camera + _cXX dirs + sound bank
                try
                {
                    string mod = Path.Combine(tmp, "mod_full");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    W(mod, "camera/fighter/mario/c03/camera.txt", "cam03");
                    W(mod, "effect/fighter/mario/trail_c03/trail.txt", "trail03");
                    W(mod, "effect/fighter/mario/model/fireball_c03/c00/model.txt", "fb03");
                    W(mod, "sound/bank/fighter_voice/vc_mario_c03.nus3audio", "vc03");
                    W(mod, "sound/bank/fighter/se_mario_c03.nus3audio", "se03");
                    WB(mod, "ui/param/database/ui_chara_db.prc", BinarySlotRemap.BuildTestPrc());
                    WB(mod, "ui/message/msg_name.msbt", BinarySlotRemap.BuildTestMsbt());
                    var nro = new List<byte>();
                    nro.AddRange(new byte[] { 0x7F, 0x45, 0x4C, 0x46, 0, 0, 0, 0 });
                    nro.AddRange(Encoding.ASCII.GetBytes("fighter/mario/motion/c03\0ef_mario_c03\0se_mario_c03\0"));
                    nro.AddRange(Encoding.Unicode.GetBytes("nam_chr1_03_mario\0"));
                    WB(mod, "skyline/plugins/mario_plugin.nro", nro.ToArray());

                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    byte[] prcAfter = File.ReadAllBytes(Path.Combine(mod, "ui\\param\\database\\ui_chara_db.prc"));
                    byte[] msbtAfter = File.ReadAllBytes(Path.Combine(mod, "ui\\message\\msg_name.msbt"));
                    string nroAfter = Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(mod, "skyline\\plugins\\mario_plugin.nro")));
                    bool ok = r.Ok
                        && E(mod, "fighter/mario/model/body/c02/model.numdlb")
                        && E(mod, "camera/fighter/mario/c02/camera.txt")
                        && E(mod, "effect/fighter/mario/trail_c02/trail.txt")
                        && E(mod, "effect/fighter/mario/model/fireball_c02/c00/model.txt")
                        && E(mod, "sound/bank/fighter_voice/vc_mario_c02.nus3audio")
                        && E(mod, "sound/bank/fighter/se_mario_c02.nus3audio")
                        && r.RewroteBinaryFiles == 2
                        && BinarySlotRemap.TestPrcHasKey(prcAfter, "ui_series_id_c02", 0)
                        && BinarySlotRemap.TestMsbtLabelLookup(msbtAfter, "nam_chr1_02_mario")
                        && nroAfter.Contains("fighter/mario/motion/c02")
                        && nroAfter.Contains("ef_mario_c02")
                        && r.Warnings.Count == 1 && r.Warnings[0].Contains("mario_plugin.nro");
                    check("7. Full binary slot swap integration", ok,
                        "rewrote=" + r.RewroteBinaryFiles + " patched=" + r.PatchedStringFiles
                        + " warnings=" + string.Join(" | ", r.Warnings.ToArray()));
                }
                catch (Exception ex) { check("7. Full binary slot swap integration", false, ex.ToString()); }

                // 8. Unparseable prc is left unchanged and warned about, swap still succeeds
                try
                {
                    string mod = Path.Combine(tmp, "mod_bad_prc");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    WB(mod, "ui/param/database/ui_chara_db.prc", Encoding.ASCII.GetBytes("not a prc file at all......"));
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    bool ok = r.Ok && E(mod, "fighter/mario/model/body/c02/model.numdlb")
                        && r.Warnings.Count == 1 && r.Warnings[0].Contains("ui_chara_db.prc");
                    check("8. Unparseable prc warns but swap succeeds", ok,
                        "warnings=" + string.Join(" | ", r.Warnings.ToArray()));
                }
                catch (Exception ex) { check("8. Unparseable prc warns but swap succeeds", false, ex.ToString()); }
            }
            catch (Exception ex) { check("v1.7.3 self-test crashed", false, ex.ToString()); }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }

            log.Add("v1.7.3 self-test: " + passed + " passed, " + failed + " failed.");
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v173.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v172.log"), log.ToArray()); } catch { }
            return failed == 0 ? 0 : 1;
        }
    }
}
