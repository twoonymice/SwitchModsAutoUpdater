using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2211
    {
        static byte[] BuildFakeSarc(Dictionary<string, byte[]> files)
        {
            var names = files.Keys.ToList();
            var nameBuf = new MemoryStream();
            var nameOffs = new List<int>();
            foreach (var n in names)
            {
                while ((nameBuf.Length % 4) != 0) nameBuf.WriteByte(0);
                nameOffs.Add((int)(nameBuf.Length / 4));
                var nb = Encoding.UTF8.GetBytes(n);
                nameBuf.Write(nb, 0, nb.Length);
                nameBuf.WriteByte(0);
            }
            while ((nameBuf.Length % 4) != 0) nameBuf.WriteByte(0);
            byte[] sfntNames = nameBuf.ToArray();

            int sarcHdr = 0x14, sfatHdr = 0x0C, sfntHdr = 0x08;
            int dataOff = sarcHdr + sfatHdr + names.Count * 16 + sfntHdr + sfntNames.Length;
            while ((dataOff % 16) != 0) dataOff++;

            var dataBuf = new MemoryStream();
            var starts = new List<uint>();
            var ends = new List<uint>();
            foreach (var n in names)
            {
                while ((dataBuf.Length % 4) != 0) dataBuf.WriteByte(0);
                starts.Add((uint)dataBuf.Length);
                byte[] d = files[n];
                dataBuf.Write(d, 0, d.Length);
                ends.Add((uint)dataBuf.Length);
            }
            byte[] payload = dataBuf.ToArray();
            int total = dataOff + payload.Length;
            byte[] outb = new byte[total];
            Action<int, string> wStr = (o, s) => Encoding.ASCII.GetBytes(s).CopyTo(outb, o);
            Action<int, ushort> w16 = (o, v) => BitConverter.GetBytes(v).CopyTo(outb, o);
            Action<int, uint> w32 = (o, v) => BitConverter.GetBytes(v).CopyTo(outb, o);

            wStr(0, "SARC"); w16(4, 0x14); w16(6, 0xFEFF); w32(8, (uint)total); w32(12, (uint)dataOff); w16(16, 0x0100);
            int p = sarcHdr;
            wStr(p, "SFAT"); w16(p + 4, 0x0C); w16(p + 6, (ushort)names.Count); w32(p + 8, 0x00000065);
            p += sfatHdr;
            for (int i = 0; i < names.Count; i++)
            {
                w32(p, (uint)(i + 1));
                w32(p + 4, 0x01000000u | (uint)nameOffs[i]);
                w32(p + 8, starts[i]);
                w32(p + 12, ends[i]);
                p += 16;
            }
            wStr(p, "SFNT"); w16(p + 4, 0x08);
            p += sfntHdr;
            Buffer.BlockCopy(sfntNames, 0, outb, p, sfntNames.Length);
            Buffer.BlockCopy(payload, 0, outb, dataOff, payload.Length);
            return outb;
        }

        static byte[] BuildFakeBflyt(string[] panes)
        {
            var ms = new MemoryStream();
            var bw = new BinaryWriter(ms);
            bw.Write(Encoding.ASCII.GetBytes("FLYT"));
            bw.Write((ushort)0xFEFF);
            bw.Write((ushort)0x14);
            bw.Write((uint)0x05020000);
            bw.Write((uint)0);
            bw.Write((ushort)panes.Length);
            bw.Write((ushort)0);
            foreach (var pn in panes)
            {
                byte[] chunk = new byte[0x2C];
                Encoding.ASCII.GetBytes("pan1").CopyTo(chunk, 0);
                BitConverter.GetBytes((uint)chunk.Length).CopyTo(chunk, 4);
                byte[] nb = Encoding.ASCII.GetBytes(pn);
                Buffer.BlockCopy(nb, 0, chunk, 0x0C, Math.Min(24, nb.Length));
                bw.Write(chunk);
            }
            return ms.ToArray();
        }

        public static void Run(Action<string, bool, string> check)
        {
            var prevUps = DeepFileMatchV2211.UploadsHookForTest;
            var prevEnt = DeepFileMatchV2211.EntryBytesHookForTest;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_st2211_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmp);
                string modDir = Path.Combine(tmp, "RenamedMenuMod");
                Directory.CreateDirectory(Path.Combine(modDir, "ui", "layout", "menu", "main_menu"));
                byte[] infoBytes = Encoding.UTF8.GetBytes("display_name = \"Dark Transparent Menu (Omega Mode)\"\nauthors = \"Omegah\"\n");
                byte[] arcA = BuildFakeSarc(new Dictionary<string, byte[]> {
                    { "blyt/main.bflyt", BuildFakeBflyt(new[] { "RootPane", "MenuBg", "WifiGlow" }) },
                    { "anim/intro.bflan", Encoding.UTF8.GetBytes("ANIM_DATA_EXACT_12345") }
                });
                File.WriteAllBytes(Path.Combine(modDir, "info.toml"), infoBytes);
                File.WriteAllBytes(Path.Combine(modDir, "ui", "layout", "menu", "main_menu", "layout.arc"), arcA);
                uint infoCrc = DeepFileMatchV2211.Crc32Bytes(infoBytes, 0, infoBytes.Length);
                uint arcCrc = DeepFileMatchV2211.Crc32Bytes(arcA, 0, arcA.Length);

                var h = new ScanHintsV2200
                {
                    Display = "Dark Transparent Menu (Alpha Mode)",
                    Folder = "RenamedMenuMod",
                    Kind = "ui",
                    Dir = modDir,
                    TreeV226 = new LocalModTreeV221(modDir),
                    DeepV226 = true
                };
                var cOmega = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "27760", Name = "Dark Transparent Menu (Omega Mode)" }, Confidence = 45, Order = 45 };
                var cBad = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "27651", Name = "Unrelated Small CSS" }, Confidence = 50, Order = 50 };

                DeepFileMatchV2211.UploadsHookForTest = id =>
                {
                    if (id == "27760") return new List<DeepFileMatchV2211.UploadIndex> {
                        new DeepFileMatchV2211.UploadIndex {
                            UploadId = "788461", FileName = "omega.zip", Url = "https://example.invalid/omega.zip", FileSize = 212647980,
                            Entries = new List<DeepFileMatchV2211.ArcEntry> {
                                new DeepFileMatchV2211.ArcEntry { Path = "Omega/Gold/info.toml", Size = 10, Crc32 = 1, HasCrc = true },
                                new DeepFileMatchV2211.ArcEntry { Path = "Omega/Blue/info.toml", Size = infoBytes.Length, Crc32 = infoCrc, HasCrc = true },
                                new DeepFileMatchV2211.ArcEntry { Path = "Omega/Blue/ui/layout/menu/main_menu/layout.arc", Size = arcA.Length, Crc32 = arcCrc, HasCrc = true }
                            }
                        }
                    };
                    return new List<DeepFileMatchV2211.UploadIndex> {
                        new DeepFileMatchV2211.UploadIndex {
                            UploadId = "999", FileName = "tiny.zip", Url = "https://example.invalid/tiny.zip", FileSize = 90,
                            Entries = new List<DeepFileMatchV2211.ArcEntry> {
                                new DeepFileMatchV2211.ArcEntry { Path = "other/something.txt", Size = 50, Crc32 = 2, HasCrc = true }
                            }
                        }
                    };
                };

                var res1 = DeepFileMatchV2211.RunForNonSkin(h, new List<RankedCandidateV2200> { cBad, cOmega }, "", CancellationToken.None, null);
                bool step1Ok = res1[0].Gb.ModId == "27760" && res1[0].Confidence == 100 && cBad.Confidence <= 25 && DeepFileMatchV2211.LastDecidingStep == "step1-crc";

                byte[] arcEdited = BuildFakeSarc(new Dictionary<string, byte[]> {
                    { "blyt/main.bflyt", BuildFakeBflyt(new[] { "RootPane", "MenuBg", "WifiGlow" }) },
                    { "anim/intro.bflan", Encoding.UTF8.GetBytes("ANIM_DATA_MODIFIED_99") }
                });
                var sigA = LayoutContentMatchV2211.Extract("layout.arc", arcA);
                var sigB = LayoutContentMatchV2211.Extract("layout.arc", arcEdited);
                var cmp = LayoutContentMatchV2211.Compare(sigA, sigB);
                bool step3Ok = cmp.InnerMatched == 1 && cmp.InnerTotal == 2 && cmp.PaneJaccard >= 0.99 && cmp.Score >= 70 && cmp.Score <= LayoutContentMatchV2211.MaxScore && cmp.Score < 100;

                var mi = new DeepFileMatchV2211.ModFileIndex { ModId = "st2211", Fetched = DateTime.UtcNow };
                mi.Uploads.Add(new DeepFileMatchV2211.UploadIndex { UploadId = "1", FileName = "a.zip", Url = "https://example.invalid/a.zip", FileSize = 100,
                    Entries = new List<DeepFileMatchV2211.ArcEntry> { new DeepFileMatchV2211.ArcEntry { Path = "ui/x.arc", Size = 42, Crc32 = 0x12345678u, HasCrc = true, CompSize = 20, Method = 8, LocalHeaderOffset = 0 } } });
                DeepFileMatchV2211.WriteCache(mi);
                var rd = DeepFileMatchV2211.ReadCache("st2211");
                bool cacheOk = rd != null && rd.Uploads.Count == 1 && rd.Uploads[0].Entries.Count == 1 && rd.Uploads[0].Entries[0].Crc32 == 0x12345678u;

                check("200. v2.2.11: deep file matching checks multi-variant subfolders with CRC32 (outweighing variant conflict), lowers clear mismatches, compares SARC/BFLYT layout contents capped below 100%, and caches archive indexes independent of scoring version",
                    step1Ok && step3Ok && cacheOk,
                    "step1=" + step1Ok + " (omega=" + cOmega.Confidence + ", bad=" + cBad.Confidence + ", step=" + DeepFileMatchV2211.LastDecidingStep + ") step3=" + step3Ok + " (score=" + cmp.Score + ", inner=" + cmp.InnerMatched + "/" + cmp.InnerTotal + ") cache=" + cacheOk);
            }
            catch (Exception ex) { check("200. v2.2.11 deep file matching", false, ex.ToString()); }
            finally
            {
                DeepFileMatchV2211.UploadsHookForTest = prevUps;
                DeepFileMatchV2211.EntryBytesHookForTest = prevEnt;
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
