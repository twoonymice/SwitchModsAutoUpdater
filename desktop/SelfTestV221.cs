using System.Windows.Controls.Primitives;
using System.Windows;
using System.Windows.Controls;
// v2.2.1 lean self-tests: Wi-Fi FTP Quick/Deep Scan hints and modpack thumbnails (in-memory fake FTP, no network, no dialogs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SwitchAutoUpdater
{
    // Read-only in-memory stand-in for the Switch over Wi-Fi FTP. Counts reads and records any write attempt.
    public sealed class FakeFtpFsV221 : FtpFs
    {
        readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "" };
        public int Lists, Reads, Writes;
        public bool FailAll;

        public FakeFtpFsV221() : base("127.0.0.1", 5000, null) { }

        public void AddText(string rel, string text) { Add(rel, Encoding.UTF8.GetBytes(text)); }
        public void Add(string rel, byte[] data)
        {
            rel = rel.Trim('/');
            files[rel] = data;
            string d = rel;
            while (d.Contains("/")) { d = d.Substring(0, d.LastIndexOf('/')); dirs.Add(d); }
        }

        public override byte[] ReadBytes(string rel, int maxBytes)
        {
            Reads++;
            byte[] b;
            if (!files.TryGetValue((rel ?? "").Trim('/'), out b)) return null;
            return b.Length > maxBytes ? b.Take(maxBytes).ToArray() : b;
        }
        public int StreamReadsV2212;
        public long StreamBytesV2212;
        public Action StreamHookV2212;
        public override bool StreamReadV2212(string rel, Action<byte[], int, int> sink, System.Threading.CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Reads++; StreamReadsV2212++;
            byte[] b;
            if (!files.TryGetValue((rel ?? "").Trim('/'), out b)) return false;
            for (int off = 0; off < b.Length; off += 65536)
            {
                ct.ThrowIfCancellationRequested();
                int n = Math.Min(65536, b.Length - off);
                StreamBytesV2212 += n;
                sink(b, off, n);
                if (StreamHookV2212 != null) StreamHookV2212();
            }
            ct.ThrowIfCancellationRequested();
            return true;
        }
        public new bool DeleteFile(string rel) { Writes++; return false; }

        public new string Describe() { return "fake Wi-Fi FTP"; }

        public override List<FsEntry> ListCheckedV221(string relDir, out string error)
        {
            error = FailAll ? "The Wi-Fi FTP connection timed out." : "";
            if (FailAll) { Lists++; return new List<FsEntry>(); }
            return ListFake(relDir);
        }
        List<FsEntry> ListFake(string relDir)
        {
            Lists++;
            if (FailAll) throw new TimeoutException();
            relDir = (relDir ?? "").Replace('\\', '/').Trim('/');
            var res = new List<FsEntry>();
            if (!dirs.Contains(relDir)) return res;
            string pre = relDir.Length == 0 ? "" : relDir + "/";
            foreach (var d in dirs) if (d.Length > pre.Length && d.StartsWith(pre, StringComparison.OrdinalIgnoreCase) && !d.Substring(pre.Length).Contains("/")) res.Add(new FsEntry { Name = d.Substring(pre.Length), IsDir = true });
            foreach (var f in files) if (f.Key.Length > pre.Length && f.Key.StartsWith(pre, StringComparison.OrdinalIgnoreCase) && !f.Key.Substring(pre.Length).Contains("/")) res.Add(new FsEntry { Name = f.Key.Substring(pre.Length), Size = f.Value.Length });
            return res;
        }
    }

    public static class SelfTestV221
    {
        static ComponentRow Mod(string name)
        {
            return new ComponentRow { Component = name, ModFolder = name, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + name };
        }

        static string Sig(ScanHintsV2200 h)
        {
            return string.Join("|", new[] { h.Display, h.Authors, h.Version, h.DirectId, h.Kind, h.FighterId, h.Fighter, h.StageId, h.Stage,
                string.Join(",", h.Slots.ToArray()), string.Join(",", h.BgmIds.ToArray()), string.Join(",", h.Keywords.ToArray()) });
        }

        static byte[] Png(int w, int h, byte r, byte g, byte b)
        {
            var px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255; }
            var src = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(src));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v221_test_" + Guid.NewGuid().ToString("N"));
            string prevRoot = SourceRankerV2200.RootOverride;
            var prevHook = SourceRankerV2200.HttpHookForTest;
            try
            {
                // ---- synthetic skin mod, written locally and mirrored into the fake FTP ----
                string name = "Neon Ronin 221";
                string local = Path.Combine(tmp, "ultimate", "mods", name);
                var ftp = new FakeFtpFsV221();
                var content = new Dictionary<string, byte[]>
                {
                    { "info.toml", Encoding.UTF8.GetBytes("display_name = \"Neon Ronin\"\nauthors = \"PixelFox\"\nversion = \"1.2\"\n") },
                    { "readme.txt", Encoding.UTF8.GetBytes("A cyberpunk katana costume for Marth, slot c04. Made by PixelFox. Includes glowing visor effects.\n") },
                    { "fighter/marth/model/body/c04/model.numdlb", new byte[] { 1, 2, 3 } },
                    { "ui/replace/chara/chara_1/chara_1_marth_04.bntx", new byte[5000] },
                    { "model_big.nutexb", new byte[300000] },
                };
                foreach (var kv in content)
                {
                    string p = Path.Combine(local, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    File.WriteAllBytes(p, kv.Value);
                    ftp.Add("ultimate/mods/" + name + "/" + kv.Key, kv.Value);
                }
                SourceRankerV2200.RootOverride = tmp;
                var row = Mod(name);
                var lh = SourceRankerV2200.Inspect(row, true, local);
                SourceRankerV2200.RootOverride = Path.Combine(tmp, "no-local-root");
                RemoteModScanV221.FsOverrideForTest = ftp;
                var rh = SourceRankerV2200.Inspect(row, true);
                var rq = SourceRankerV2200.Inspect(row, false);
                var lq = SourceRankerV2200.Inspect(row, false, local);
                bool sameDeep = Sig(lh) == Sig(rh) && lh.Fighter == "Marth" || (Sig(lh) == Sig(rh) && lh.FighterId == "marth");
                bool sameQuick = Sig(lq) == Sig(rq);
                bool hints = rh.Authors == "PixelFox" && rh.Slots.Contains("c04") && rh.Keywords.Count > 0 && rh.Dir.StartsWith("remote:/", StringComparison.Ordinal);

                var urls = new List<string>();
                SourceRankerV2200.HttpHookForTest = u => { urls.Add(u); return "{\"_aRecords\":[{\"_idRow\":501,\"_sModelName\":\"Mod\",\"_sName\":\"Neon Ronin\",\"_aSubmitter\":{\"_sName\":\"PixelFox\"}}]}"; };
                SourceRankerV2200.ClearCache();
                var lr = SourceRankerV2200.Scan(lh, true, 1, CancellationToken.None).Select(c => c.Gb.ModId + ":" + c.Confidence).ToList();
                SourceRankerV2200.ClearCache();
                var rr = SourceRankerV2200.Scan(rh, true, 1, CancellationToken.None).Select(c => c.Gb.ModId + ":" + c.Confidence).ToList();
                var deep = SourceRankerV2200.DeepForDialog(row, ftp, CancellationToken.None, null);
                bool rank = lr.SequenceEqual(rr) && deep.Candidates.Count > 0 && deep.Candidates[0].Candidate.ModId == "501";
                check("178. Wi-Fi FTP Quick/Deep Scan reads the same hints and gives the same ranking as the local SD/USB folder",
                    sameDeep && sameQuick && hints && rank, "deep=" + sameDeep + " quick=" + sameQuick + " hints=" + hints + " rank=" + rank + " L=" + Sig(lh) + " R=" + Sig(rh));

                // ---- big files skipped + session cache ----
                var tree = RemoteModScanV221.OpenFor(row, ftp);
                SourceRankerV2200.Inspect(row, true);
                int readsBefore = tree.ReadCalls, listsBefore = tree.ListCalls;
                SourceRankerV2200.Inspect(row, true);
                SourceRankerV2200.Inspect(row, false);
                bool cached = tree.ListCalls == listsBefore && tree.ReadCalls == readsBefore;
                bool noBig = !tree.Images.Keys.Any(k => k.EndsWith(".nutexb", StringComparison.OrdinalIgnoreCase));
                ftp.FailAll = false;
                var broken = new FakeFtpFsV221();
                RemoteModScanV221.FsOverrideForTest = broken;
                var miss = SourceRankerV2200.Inspect(Mod("Not There 221"), true);
                bool missingOk = !miss.Dir.StartsWith("remote:/", StringComparison.Ordinal);
                check("179. FTP scan skips big textures and audio, reuses the cached listing and text, and handles a missing mod folder",
                    cached && noBig && missingOk && ftp.Writes == 0, "cached=" + cached + " lists=" + tree.ListCalls + "/" + listsBefore + " reads=" + tree.ReadCalls + "/" + readsBefore + " missing=" + missingOk);

                // ---- modpacks ----
                string pack = Path.Combine(tmp, "ultimate", "mods", "SmashWaveV2 ModPack");
                foreach (var f in new[] { "fighter/bayonetta/model/body/c00/x.numdlb", "stage/battlefield/x.numdlb", "stage/poke_stadium/x.numdlb", "ui/replace/chara/chara_3/chara_3_bayonetta_00.png" })
                {
                    string p = Path.Combine(pack, f.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    File.WriteAllBytes(p, Png(64, 64, 200, 40, 40));
                }
                string title = Path.Combine(pack, "ui", "replace", "title", "title_logo.png");
                Directory.CreateDirectory(Path.GetDirectoryName(title));
                File.WriteAllBytes(title, Png(320, 180, 40, 120, 220));
                string sp;
                var got = ModImagePickerV2117.PickBestLocalImage(pack, false, out sp);
                bool titleOk = ModpackThumbV221.IsModpackDir(pack, "SmashWaveV2 ModPack") && got != null && string.Equals(sp, title, StringComparison.OrdinalIgnoreCase);

                File.Delete(title);
                var got2 = ModImagePickerV2117.PickBestLocalImage(pack, false, out sp);
                bool phOk = got2 != null && sp == ModpackThumbV221.PlaceholderSource && ModpackThumbV221.IsPlaceholder(got2);

                string skin = Path.Combine(tmp, "ultimate", "mods", "Bayonetta Neon");
                string cr = Path.Combine(skin, "ui", "replace", "chara", "chara_3", "chara_3_bayonetta_00.png");
                Directory.CreateDirectory(Path.GetDirectoryName(cr));
                File.WriteAllBytes(cr, Png(64, 64, 200, 40, 40));
                Directory.CreateDirectory(Path.Combine(skin, "fighter", "bayonetta", "model", "body", "c00"));
                string sp3;
                var got3 = ModImagePickerV2117.PickBestLocalImage(skin, false, out sp3);
                bool single = !ModpackThumbV221.IsModpackDir(skin, "Bayonetta Neon") && got3 != null && sp3 != ModpackThumbV221.PlaceholderSource;
                check("180. A modpack uses its own title-screen picture, or the Modpack placeholder when it has none, never a fighter render; single-fighter skins are unchanged",
                    titleOk && phOk && single, "title=" + titleOk + " placeholder=" + phOk + " single=" + single + " sp=" + sp + " sp3=" + sp3);
            }
            catch (Exception ex) { check("178. v2.2.1 FTP scan / modpack thumbnails", false, ex.ToString()); }
            finally
            {
                RemoteModScanV221.FsOverrideForTest = null;
                SourceRankerV2200.RootOverride = prevRoot;
                SourceRankerV2200.HttpHookForTest = prevHook;
                SourceRankerV2200.ClearCache();
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }

    public static class SelfTestSoundsV221
    {
        static PcmAudioV221 Tone(int hz, int samples)
        {
            var a = new PcmAudioV221 { SampleRate = 24000, Channels = 1, Samples = new short[samples] };
            for (int i = 0; i < samples; i++) a.Samples[i] = (short)(Math.Sin(2 * Math.PI * hz * i / 24000.0) * 12000);
            return a;
        }

        static byte[] Entry(string nus3, int index)
        {
            byte[] f = File.ReadAllBytes(nus3);
            // ADOF table
            int pos = 12;
            while (pos + 8 <= f.Length)
            {
                string id = Encoding.ASCII.GetString(f, pos, 4);
                int size = BitConverter.ToInt32(f, pos + 4);
                if (id == "ADOF")
                {
                    int off = BitConverter.ToInt32(f, pos + 8 + (index - 1) * 8), sz = BitConverter.ToInt32(f, pos + 12 + (index - 1) * 8);
                    return f.Skip(off).Take(sz).ToArray();
                }
                pos += 8 + size;
            }
            return new byte[0];
        }

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string d = Path.Combine(dst, f.Substring(src.Length).TrimStart('\\', '/'));
                Directory.CreateDirectory(Path.GetDirectoryName(d));
                File.Copy(f, d, true);
            }
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v221_snd_" + Guid.NewGuid().ToString("N"));
            string prevBk = SoundEditV221.BackupRootOverrideForTest, prevMan = SoundChangeManifestV221.PathOverrideForTest, prevBm = BackupManager.RootOverride;
            var prevHook = ModUpdateProtectV221.ReviewHookForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                SoundEditV221.BackupRootOverrideForTest = Path.Combine(tmp, "bk");
                SoundChangeManifestV221.PathOverrideForTest = Path.Combine(tmp, "manifest.txt");
                BackupManager.RootOverride = Path.Combine(tmp, "autobk");
                string sd = Path.Combine(tmp, "sd");
                string mod = Path.Combine(sd, "ultimate", "mods", "Captain Voice");
                string bank = Path.Combine(mod, "sound", "bank", "fighter_voice", "vc_captain_c00.nus3audio");
                Directory.CreateDirectory(Path.GetDirectoryName(bank));
                Directory.CreateDirectory(Path.Combine(mod, "fighter", "captain", "model", "body", "c00"));
                byte[] author = SoundBankV2120.SyntheticNus3(new[] { "vc_one", "vc_two", "vc_three" }, new[] { 1.0, 1.0, 1.0 });
                File.WriteAllBytes(bank, author);
                string wav = Path.Combine(tmp, "mine.wav");
                File.WriteAllBytes(wav, SoundEditV221.WriteWav(Tone(440, 2400)));

                // 181: replace round-trip
                byte[] other2 = Entry(bank, 2);
                string err = SoundEditV221.Replace(mod, bank, 2, wav);
                var parsed = SoundBankV2120.ParseNus3(bank);
                byte[] clip = Entry(bank, 2);
                short[] dec = clip.Length > 4 && Encoding.ASCII.GetString(clip, 0, 4) == "IDSP" ? SoundEditV221.DecodeIdspMono(clip) : new short[0];
                double maxErr = 0;
                var tone = Tone(440, 2400);
                for (int i = 0; i < Math.Min(dec.Length, tone.Samples.Length); i++) maxErr = Math.Max(maxErr, Math.Abs(dec[i] - tone.Samples[i]));
                bool others = other2.SequenceEqual(Entry(bank, 1)) && parsed != null && parsed.Count == 3;
                bool round = err.Length == 0 && dec.Length == 2400 && maxErr < 1200 && others;
                check("181. Replace sound: a WAV replaces one nus3audio entry (encoded as IDSP), decodes back close to the source, and other entries are untouched",
                    round, "err=" + err + " entries=" + (parsed == null ? -1 : parsed.Count) + " samples=" + dec.Length + " maxErr=" + maxErr + " others=" + others);

                // 182: backup / restore
                bool backed = SoundEditV221.HasBackup(mod) && SoundChangeManifestV221.Summary("Captain Voice").Contains("1 sound replaced");
                string rerr = SoundEditV221.RestoreOriginal(mod);
                bool restored = rerr.Length == 0 && File.ReadAllBytes(bank).SequenceEqual(author) && SoundChangeManifestV221.For("Captain Voice").Count == 0;
                check("182. Sound edits back up the original outside the mods folder, and Restore original brings the author's file back",
                    backed && restored, "backed=" + backed + " restore=" + rerr + " restored=" + restored);

                // 183: show mods without sounds
                string quiet = Path.Combine(sd, "ultimate", "mods", "Texture Only");
                Directory.CreateDirectory(Path.Combine(quiet, "fighter", "mario", "model", "body", "c00"));
                File.WriteAllText(Path.Combine(quiet, "fighter", "mario", "model", "body", "c00", "model.numdlb"), "x");
                var snap = SoundsScanCacheV2123.Build(sd, false);
                SoundsFilterV221.ShowWithoutSounds = false;
                int off = SoundsFilterV221.SoundlessRows(snap, SoundCategoryV2117.Fighters, "").Count;
                bool hiddenByDefault = !SoundsFilterV221.Include(snap.Find(quiet));
                SoundsFilterV221.ShowWithoutSounds = true;
                var rows = SoundsFilterV221.SoundlessRows(snap, SoundCategoryV2117.Fighters, "");
                bool shown = rows.Any(x => x.ModName == "Texture Only") && !rows.Any(x => x.ModName == "Captain Voice") && SoundsFilterV221.Include(snap.Find(quiet));
                SoundsFilterV221.ShowWithoutSounds = false;
                check("183. Show mods without sounds is off by default and lists sound-less mods when turned on",
                    off == 0 && hiddenByDefault && shown, "off=" + off + " hidden=" + hiddenByDefault + " shown=" + shown + " rows=" + rows.Count);

                // 184: manifest + review lists the mod
                err = SoundEditV221.Replace(mod, bank, 2, wav);
                SoundChangeManifestV221.Record(mod, "slot", "captain:c00>c03");
                string upd = Path.Combine(tmp, "update", "Captain Voice");
                CopyDir(mod, upd);
                File.WriteAllBytes(Path.Combine(upd, "sound", "bank", "fighter_voice", "vc_captain_c00.nus3audio"), author);   // author's new version
                var review = ModUpdateProtectV221.BuildReview(new[] { "Captain Voice", "Texture Only" }, upd, "Captain Voice");
                bool listed = review.Count == 1 && review[0].Mod == "Captain Voice" && review[0].Summary.Contains("1 sound replaced") && review[0].Summary.Contains("slot moved c00 to c03") && review[0].HasSlots && review[0].HasSounds;
                check("184. Changes made in the app are recorded per mod, and the update review lists each changed mod with a summary",
                    err.Length == 0 && listed, "err=" + err + " listed=" + listed + " n=" + review.Count + " sum=" + (review.Count > 0 ? review[0].Summary : ""));

                // 185: keep sounds vs revert by default
                byte[] mine = File.ReadAllBytes(bank);
                bool asked = false;
                ModUpdateProtectV221.ReviewHookForTest = items => { asked = items.Count == 1; return items.Select(i => new ModUpdateChoiceV221 { Mod = i.Mod, KeepSounds = true }).ToList(); };
                var target = new SdPushTarget(sd);
                var res = CosmeticModUpdater.ReplaceMod("Captain Voice", upd, target, null);
                bool kept = asked && res.Ok && File.ReadAllBytes(bank).SequenceEqual(mine);
                ModUpdateProtectV221.ReviewHookForTest = items => items.Select(i => new ModUpdateChoiceV221 { Mod = i.Mod }).ToList();
                var res2 = CosmeticModUpdater.ReplaceMod("Captain Voice", upd, target, null);
                bool reverted = res2.Ok && File.ReadAllBytes(bank).SequenceEqual(author);
                check("185. Keeping sound changes re-applies the replaced sound after a mod update; the default restores the author's files",
                    kept && reverted, "asked=" + asked + " kept=" + kept + " (" + res.Message + ") reverted=" + reverted + " (" + res2.Message + ")");

                // 187: push dialog notice for mods without a linked source
                var lr = new List<ComponentRow> { new ComponentRow { Component = "A", IsCosmeticMod = true }, new ComponentRow { Component = "B", IsCosmeticMod = true }, new ComponentRow { Component = "C", IsCosmeticMod = true, GameBananaId = "123" } };
                int un = PushUnlinkedNoticeV221.CountUnlinked(lr);
                bool txt = un == 2 && PushUnlinkedNoticeV221.Text(un).StartsWith("2 mods have no linked source") && PushUnlinkedNoticeV221.Text(0) == "All mods linked";
                check("187. Push Updates notice counts mods without a linked source and says All mods linked when there are none", txt, "unlinked=" + un + " text=" + PushUnlinkedNoticeV221.Text(un));

                // 186: page loading bar
                check("186. Page-loading progress bar waits about 150 ms before showing and uses the Details-blue accent",
                    PageLoadBarV221.DelayMs == 150 && PageLoadBarV221.Accent == System.Windows.Media.Color.FromRgb(0x3B, 0x5B, 0xDB), "delay=" + PageLoadBarV221.DelayMs);
            }
            catch (Exception ex) { check("181. v2.2.1 sounds / update protection", false, ex.ToString()); }
            finally
            {
                SoundsFilterV221.ShowWithoutSounds = false;
                SoundEditV221.BackupRootOverrideForTest = prevBk;
                SoundChangeManifestV221.PathOverrideForTest = prevMan;
                BackupManager.RootOverride = prevBm;
                ModUpdateProtectV221.ReviewHookForTest = prevHook;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }

    public static class SelfTestV222
    {
        const string Mp3 = "SUQzBAAAAAAAIlRTU0UAAAAOAAADTGF2ZjYxLjcuMTAzAAAAAAAAAAAAAAD/84TAAAAAAAAAAAAASW5mbwAAAA8AAAAPAAAMAAAgICAgICAwMDAwMDAwQEBAQEBAUFBQUFBQUGBgYGBgYGBwcHBwcHCAgICAgICAkJCQkJCQkKCgoKCgoLCwsLCwsLDAwMDAwMDA0NDQ0NDQ4ODg4ODg4PDw8PDw8PD///////8AAAAATGF2YzYxLjE5AAAAAAAAAAAAAAAAJANgAAAAAAAADAA6B2pRAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD/84TEABxwjmgXWRgAOpJuFyy5ZbMsuYIICDSvTcMpA56TrpOeU4XTZTM0Uteut33Ifx/HYfx/IxLLAsOBgYGBi3DwIAgCDpc/wQdDHL+GOA36QxwG/SGOXfwx0+7plwfD4IAgCAIAMHwfB8PggCGlvd0/ygDB8HwfgAEAQ1h9MLcUQxTRjEyQoBA2IVAjMk1pQ8nkKDB+RHPUUgYxP0PD0SQzM80nIxaRSAgUErANKBPxIBgDKCdA0ogQM9IkhxX/84TEQTXTijABnqgAy7wMNkIDIY8Ax+SAMDCExPJJeBiIQgYiFYAoQAwmEAMJhh0Vs/wEAcDBAHAwQDQsSAwCAAMAgT2/hgUGwaDYUOiCyILChNv/+GKQwCKSDVwauGNEFRBUcr//8UEKCHSLlFykcMsOcURzSClL///8ixFjEipdMi8bIl1lJLo/9X7/6v1aKSRkiiYpJE0YmJMmReJoxLpFVXlAIAgCgA4uOYB8AymAlAGJgMgCSYJiFvGFbDv/84TEHCusKgQp3ygBkYLgGlmE2iHh3Sbk8Z0AIWmFVhXhgwYLYYM2BvGAnAQ5gJACSYCQAPmAFgEQCAHkIn5vf+XDEyyyyV9ZR6RkZWlOWdC8faOEXSevHX0F9B1hjkdnG1vIh1ddhrjLOeV1tHw2y0fuM3S8qhK9rK97ma2M71qgqWsay7M7O83yXV1dKj0rG15+e6dOrpS1ad09xjbagNTAEgAJgBAAcYA+AWmAlANxgYoLaYnWPGmDGAG5gtr/84TEICfkLgAA/w5pJ+nZnc0JjSYVudYdBo03mRh0YnEJhQJGDQWWbTodekbspq0pSt7WvL5RjmZz6950vq+rX1mTZe2pdKFlLI5SkylqzrWyrlGKOsTWvIIJDbX0coyVmx6EPP1a97Lz2zaXQX2V1Za0lKx39UUxaUL2V2mdOd+jZjrKzqWuqXtcplqTMHQUAQAmYA4AIGAkgG5gYwGQYpsH6GDwgZQqK3Gwj+OBhtgXcaTg5ihBGCSSABQBQmD/84TEMyPkKgQA/wppACIoKTey11ZU3rWa33V9GVktbtHKbV9WStL8UrqS6MrXRt/mta2NdGGUY7PadRt7X0dGStIjAa017K9zt5easiiXdWWtJ6Rn3tHKyRjrSk/Xta+jacktb9r9xjHKdZqCZ4sAGBgB2AgJQwM0AVMWJAljCKgTMwUIXjMIJ/mzAigykyDJDESVMGlQCC8lCghAKsatL3WH1qfW1Je/dX1Zb0vzzx2vWneWs97R10ZWWrLLbtX/84TEViLjggQA/wpounGvZGSI95IN3Xo6stJ4yAt7dl3VvGdZqwzvHK61Zaxv6KjKyRlaRqJaVQmQoYeYecMXjhjqM4rJleiwAEDgCEwDUAUMCeAhzEmA+0we0E+MHNE/DWdtKow3EKmPU+TY34zJHMVJAAGrKb1ezy2n1omS9Zv0q+N3Wv0mQura7JLTktoXSta0p973vq6srYhTrDO6tpGsvLE4e57a7rTv0tdD3TZXutOT+6PZIyPQWlaei23/84TEfSDjaggg/spoada97rxo2hrVsFn+dlrSmIJAADADgCEwEkCgMKPEGjBJANkwXoLZNffdgzDlAXs82GNYQTKx4xAJBwE2sSd2XcfWj71pa1tGXg3Sn9rX1bV16VrWe6D4KtWuk9rSRCtfWta3+k/20r9JIn+9tfr1vaPYgmxLGH994xQxal01J0WtOHDzBV7o8bVMQU1FMy4xMDBVVVVVVVVVVVtKN2XCXyjsIgBEAgHhgFAHmYPgLcmCCgf/84TErCBa6hRU/sRoQYOuEjHCsLFhif4JMccNpn0ZGQAuYhAQcFVRtzdKU9fV0bWlb/2Xq6MlK90VRXG7g63k5vj6OuyVt9a2XrXfB/LN2tpV06zxW59y31VISJKCCWMa13Gjhihii6qKKKJG8+5zhmPGjkxBTUUzLjEwMFVVVVVVVVVVVVVVVVVVWknaSAAg6ALiIA4CoEaCAdYwM8pYMD+BTTDDAW8/DMeZMkIAoTgkTDOwJzIMDgUTJEK4GBz/84TEzCACehAy/wRoLyKPvtVfutJlaTO/ZW0Lqx9adpJSHbR7rW9ZG1lMsUdXRjm0rzpe6tlXKujlI473kotsjI10ZC6UtLQltPuu17q27az6ILeyNdGRmdpf7IarJTLWSa5/J6H2tq2lJtr3uhqPe5XjSkxBTUUzLjEwMKqqqqqqqqpuKighABwIALGAFgHJgEgEUYDWDmmE9k8JgGgGUYUqEanzpPaZkT4J6fiJRtcImdAABkOYkABhEClq1bL/84TE6CbcKgAA/05pG8ejlTc61Z9ra1bKOVmzK8+WQjo2jo6Um0kr8tZC6uUqyVp2mXtcq5Vyl3OZbSyi/R0e6MUdedJQmvOtZGuY6vlekyagvurFGvZWKUm/eXlkdJVlY9iluZ3tbVtGWUva1Lu/cq5RdUxBTUVVVWwJVgQAEMALAGTAIADowFECNMDQByjFDiXowXsADMIKFDD37+34yEILCPfuk18bDMY7MdCIxGFTCgOMAABFNxKdtHKnLK3/84TE7yicMgAA/w5o5lL+rqWxMxjlL01RFQnpsUlKcpWWpdDUoXUujleZXnobZGWVdS6MViml5NCl7o90YTVrKxrDNpa1ka5R/HH1rLqNrrKMjqxWeyx7fRTkLIXSVYrWex3P5iU6tnss+betlOXo5UujKkxBTUUzLjEwMKqqqqqqqqqqqqqqqqowkATgAAIMAcAODAMAAEwF8CVMEPCDTC0we8xEUUHMLvFPTI0h1g3ozK1MpbLTTHeQ5UwccEv/84TE+SscMfwA/w5pwQCSGCOAThgLwCgVgDBVABDAEgAQBAAjm8/9eQ+SWeX+6toyXZfRrqLadNta95dH7q97rN9L2R9aOdmYj+ziuu/ZG0kmg3W+nSnM2lKQzV0o67r1+1k3SNvKrqoSm21jjzmRrr3jKmGBAcCUYDQDJjaAqmRWC8YG4KRgDAlmdsLaaCOCBh8IqGo49yYEoYBgIgZGCICQYEoE5p9AaGOyGOUAhGAgAzZVvWuHxx2xMcWomGH/84TE6ScTagghXygAOHChCEr0dufZoAo81ISNDKwEdhQDWoompTG8nkl+BlAUZGMgYPMUAjEQ1+GqtJikGtpL6R5KekMLCzIBIx8dAISYgGGIir6yySwzYoYEt0kCW7EUC4KYMEGDhoyBgAEMBByUBlNi7Kb26vcJzuE53CwhgXvVlSoSrWyqopWvnm6vPx5+PbFjvL3cL34Xm4Nzbi3R43ReiC3BfCC3B5++fvmt81/4Ydw5+HP5z8OagqOuzAX/84TE/1Br4jQRntgBHXZgKUuzEpS/sNUr+w1zX/r/1/6/9f/Oaw5+H/h/8/+f/P1yWv7GpbDsanYdjU7DsuoorFpyKxacisinLc+3LUctRQXQkg5gDYE8hYQ0A5DpMIC8OGJGlVqti4Yk6cqGuLEhzNKrbBQCo4BJFkdIkcOJU5HTUQEDQlKhoRPOgqoOiVZ0RToKu1hrhr1A0s7///+Cqg4m6oO9nwVUelToiUeErj34KqPVuERY8CowOcsqTEH/84TEcBtIwawXzzAATUUzLjEwMKqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqo=";
        const string Flac = "ZkxhQwAAACIJAAkAAAChAALlBdwA8AAAHCCQ80+v+ybzQXSui/cSmjyoBAAALAwAAABMYXZmNjEuNy4xMDMBAAAAFAAAAGVuY29kZXI9TGF2ZjYxLjcuMTAzgQAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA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";
        const string Ogg = "T2dnUwACAAAAAAAAAAC1Igf2AAAAAMXfchQBHgF2b3JiaXMAAAAAAcBdAAAAAAAAHp0AAAAAAACpAU9nZ1MAAAAAAAAAAAAAtSIH9gEAAABrVEJwDj/////////////////FA3ZvcmJpcwwAAABMYXZmNjEuNy4xMDMBAAAAHwAAAGVuY29kZXI9TGF2YzYxLjE5LjEwMSBsaWJ2b3JiaXMBBXZvcmJpcyJCQ1YBAEAAABhCECoFrWOOOsgVIYwZoqBCyinHHULQIaMkQ4g6xjXHGGNHuWSKQsmB0JBVAABAAACkHFdQckkt55xzoxhXzHHoIOecc+UgZ8xxCSXnnHOOOeeSco4x55xzoxhXDnIpLeecc4EUR4pxpxjnnHOkHEeKcagY55xzbTG3knLOOeecc+Ygh1JyrjXnnHOkGGcOcgsl55xzxiBnzHHrIOecc4w1t9RyzjnnnHPOOeecc84555xzjDHnnHPOOeecc24x5xZzrjnnnHPOOeccc84555xzIDRkFQCQAACgoSiK4igOEBqyCgDIAAAQQHEUR5EUS7Ecy9EkDQgNWQUAAAEACAAAoEiGpEiKpViOZmmeJnqiKJqiKquyacqyLMuy67ouEBqyCgBIAABQURTFcBQHCA1ZBQBkAAAIYCiKoziO5FiSpVmeB4SGrAIAgAAABAAAUAxHsRRN8STP8jzP8zzP8zzP8zzP8zzP8zzP8zwNCA1ZBQAgAAAAgihkGANCQ1YBAEAAAAghGhlDnVISXAoWQhwRQx1CzkOppYPgKYUlY9JTrEEIIXzvPffee++B0JBVAAAQAABhFDiIgcckCCGEYhQnRHGmIAghhOUkWMp56CQI3YMQQrice8u59957IDRkFQAACADAIIQQQgghhBBCCCmklFJIKaaYYoopxxxzzDHHIIMMMuigk046yaSSTjrKJKOOUmsptRRTTLHlFmOttdacc69BKWOMMcYYY4wxxhhjjDHGGCMIDVkFAIAAABAGGWSQQQghhBRSSCmmmHLMMcccA0JDVgEAgAAAAgAAABxFUiRHciRHkiTJkixJkzzLszzLszxN1ERNFVXVVW3X9m1f9m3f1WXf9mXb1WVdlmXdtW1d1l1d13Vd13Vd13Vd13Vd13Vd14HQkFUAgAQAgI7kOI7kOI7kSI6kSAoQGrIKAJABABAAgKM4iuNIjuRYjiVZkiZplmd5lqd5mqiJHhAasgoAAAQAEAAAAAAAgKIoiqM4jiRZlqZpnqd6oiiaqqqKpqmqqmqapmmapmmapmmapmmapmmapmmapmmapmmapmmapmmapmkCoSGrAAAJAAAdx3EcR3Ecx3EkR5IkIDRkFQAgAwAgAABDURxFcizHkjRLszzL00TP9FxRNnVTV20gNGQVAAAIACAAAAAAAADHczzHczzJkzzLczzHkzxJ0zRN0zRN0zRN0zRN0zRN0zRN0zRN0zRN0zRN0zRN0zRN0zRN0zRN0zRNA0JDVgIAZAAAEJOQSk6xV0YpxiS0XiqkFJPUe6iYYkw67alCBikHuYdKIaWg094ypZBSDHunmELIGOqhg5AxhbDX2nPPvfceCA1ZEQBEAQAAxiDGEGPIMSYlgxIxxyRkUiLnnJROSialpFZazKSEmEqLkXNOSiclk1JaC6llkkprJaYCAAACHAAAAiyEQkNWBABRAACIMUgppBRSSjGnmENKKceUY0gp5ZxyTjnHmHQQKucYdA5KpJRyjjmnnHMSMgeVcw5CJp0AAIAABwCAAAuh0JAVAUCcAACAkHOKMQgRYxBCCSmFUFKqnJPSQUmpg5JSSanFklKMlXNSOgkpdRJSKinFWFKKLaRUY2kt19JSjS3GnFuMvYaUYi2p1Vpaq7nFWHOLNffIOUqdlNY6Ka2l1mpNrdXaSWktpNZiaS3G1mLNKcacMymthZZiK6nF2GLLNbWYc2kt1xRjzynGnmusucecgzCt1ZxayznFmHvMseeYcw+Sc5Q6Ka11UlpLrdWaWqs1k9Jaaa3GkFqLLcacW4sxZ1JaLKnFWFqKMcWYc4st19BarinGnFOLOcdag5Kx9l5aqznFmHuKreeYczA2x547SrmW1nourfVecy5C1tyLaC3n1GoPKsaec87B2NyDEK3lnGrsPcXYe+45GNtz8K3W4FvNRcicg9C5+KZ7MEbV2oPMtQiZcxA66CJ08Ml4lGoureVcWus91hp8zTkI0VruKcbeU4u9156bsL0HIVrLPcXYg4ox+JpzMDrnYlStwcecg5C1FqF7L0rnIJSqtQeZa1Ay1yJ08MXooIsvAABgwAEAIMCEMlBoyIoAIE4AgEHIOaUYhEopCKGElEIoKVWMSciYg5IxJ6WUUloIJbWKMQiZY1Iyx6SEEloqJbQSSmmplNJaKKW1llqMKbUWQymphVJaK6W0llqqMbVWY8SYlMw5KZljUkoprZVSWqsck5IxKKmDkEopKcVSUouVc1Iy6Kh0EEoqqcRUUmmtpNJSKaXFklJsKcVUW4u1hlJaLKnEVlJqMbVUW4sx14gxKRlzUjLnpJRSUiultJY5J6WDjkrmoKSSUmulpBQz5qR0DkrKIKNSUootpRJTKKW1klJspaTWWoy1ptRaLSW1VlJqsZQSW4sx1xZLTZ2U1koqMYZSWmsx5ppaizGUElspKcaSSmytxZpbbDmGUlosqcRWSmqx1ZZja7Hm1FKNKbWaW2y5xpRTj7X2nFqrNbVUY2ux5lhbb7XWnDsprYVSWislxZhai7HFWHMoJbaSUmylpBhbbLm2FmMPobRYSmqxpBJjazHmGFuOqbVaW2y5ptRirbX2HFtuPaUWa4ux5tJSjTXX3mNNORUAADDgAAAQYEIZKDRkJQAQBQAAGMMYYxAapZxzTkqDlHPOScmcgxBCSplzEEJIKXNOQkotZc5BSKm1UEpKrcUWSkmptRYLAAAocAAACLBBU2JxgEJDVgIAUQAAiDFKMQahMUYp5yA0xijFGIRKKcack1ApxZhzUDLHnINQSuaccxBKCSGUUkpKIYRSSkmpAACAAgcAgAAbNCUWByg0ZEUAEAUAABhjnDPOIQqdpc5SJKmj1lFrKKUaS4ydxlZ767nTGnttuTeUSo2p1o5ry7nV3mlNPbccCwAAO3AAADuwEAoNWQkA5AEAEMYoxZhzzhmFGHPOOecMUow555xzijHnnIMQQsWYc85BCCFzzjkIoYSSOecchBBK6JyDUEoppXTOQQihlFI65yCEUkopnXMQSimllAIAgAocAAACbBTZnGAkqNCQlQBAHgAAYAxCzklprWHMOQgt1dgwxhyUlGKLnIOQUou5RsxBSCnGoDsoKbUYbPCdhJRaizkHk1KLNefeg0iptZqDzj3VVnPPvfecYqw1595zLwAAd8EBAOzARpHNCUaCCg1ZCQDkAQAQCCnFmHPOGaUYc8w554xSjDHmnHOKMcacc85BxRhjzjkHIWPMOecghJAx5pxzEELonHMOQgghdM45ByGEEDrnoIMQQgidcxBCCCGEAgCAChwAAAJsFNmcYCSo0JCVAEA4AAAAIYQQQgghhBBCCCGEEEIIIYQQQgghhBBCCCGEEEIIIYQQQgghhBBCCCGEEEIIIYQQQgghhBBCCCGEEEIIIYQQQgghhBBCCCGEEEIIIYQQQgghhBBCCCGEEEIIIYQQQgghhBBCCCGEEEIIIYQQQgghhBBCCCGEEELonHPOOeecc84555xzzjnnnHPOOScAyLfCAcD/wcYZVpLOCkeDCw1ZCQCEAwAACkEopWIQSiklkk46KZ2TUEopkYNSSumklFJKCaWUUkoIpZRSSggdlFJCKaWUUkoppZRSSimllFI6KaWUUkoppZTKOSmlk1JKKaVEzkkpIZRSSimlhFJKKaWUUkoppZRSSimllFJKKaWEEEIIIYQQQgghhBBCCCGEEEIIIYQQQgghhBBCCCGEEEIIIYQCALgbHAAgEmycYSXprHA0uNCQlQBASAAAoBRzjkoIKZSQUqiYoo5CKSmkUkoKEWPOSeochVBSKKmDyjkIpaSUQiohdc5BByWFkFIJIZWOOugolFBSKiWU0jkopYQUSkoplZBCSKl0lFIoJZWUQiohlVJKSCWVEEoKnaRUSgqppFRSCJ10kEInJaSSSgqpk5RSKiWllEpKJXRSQioppRBCSqmUEEpIKaVOUkmppBRCKCGFlFJKJaWSSkohlVRCCaWklFIooaRUUkoppZJSKQAA4MABACDACDrJqLIIG0248AAUGrISACADAECUdNZpp0kiCDFFmScNKcYgtaQswxBTkonxFGOMOShGQw4x5JQYF0oIoYNiPCaVQ8pQUbm31DkFxRZjfO+xFwEAAAgCAASEBAAYICiYAQAGBwgjBwIdAQQObQCAgQiZCQwKocFBJgA8QERIBQCJCYrShS4IIYJ0EWTxwIUTN5644YQObRAAAAAAABAA8AEAkFAAERHRzFVYXGBkaGxwdHh8gIQEAAAAAAAIAHwAACQiQERENHMVFhcYGRobHB0eHyAhAQAAAAAAAAAAQEBAAAAAAAAgAAAAQEBPZ2dTAAQgHAAAAAAAALUiB/YCAAAA31bPoBAbGxgYGBgYFxgYGBgYGB1IbKdWSOyfb/gOACAwAFHJ/cbASUsDkH1omDoAOpvaHw0BEL3DrgIAAAAAANK6BIDRC0bWOxIAfps67Q0BEL8Ndgnw/ksAAAAAAOajmQEAnps67w0DEN8GuwS4fykAAAAAgLx/uwEAnps67zUDEG+EXQUAAAAAACgCAD4wNg0AXps67hUDEKfBrgIAAAAAABQEANxTX3wAfps67TUDEN8GuwS4fxkAAAAAAPk/twAAfps67Q0BEL8Ndgnw/hsAAAAAgKn+KQCemzrvNQMQnwi7BGh9jwEAAAAAEKQzBAAem9rtuQGIE2FXAQAAAAAAUgAA8eIcBQCemzrvNQMQnwi7BOg2tQMAAAAAQJmmAQBemzruDQGQ/ALsEuD+XwAAAACApTe+BgC+m7ruDQMQ/wa7BNhTdQAAAAAA9t/mAAB+mzrtFQMQT4RdBQAAAAAAKAcA9k6yCgCeilr2tAAodCDRAczhAgAAAIBI2sK07VK5SIkFAB7YGXaq3gAqkOgBpr3nANt2FADgZlcJKnk9v657ZZjLvtmdp15mu2/8mcu+2dJSz8K+2U3yc2JtdpP8nHYtuXPZm0DlyYaCBg==";

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v222_" + Guid.NewGuid().ToString("N"));
            string prevBk = SoundEditV221.BackupRootOverrideForTest, prevMan = SoundChangeManifestV221.PathOverrideForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                SoundEditV221.BackupRootOverrideForTest = Path.Combine(tmp, "bk");
                SoundChangeManifestV221.PathOverrideForTest = Path.Combine(tmp, "manifest.txt");
                var notes = new List<string>();
                bool allOk = true;
                foreach (var fx in new[] { new[] { "mp3", Mp3 }, new[] { "flac", Flac }, new[] { "ogg", Ogg } })
                {
                    string src = Path.Combine(tmp, "in." + fx[0]);
                    File.WriteAllBytes(src, Convert.FromBase64String(fx[1]));
                    string err;
                    var pcm = SoundEditV221.ReadAudio(src, out err);
                    bool decoded = pcm != null && pcm.Samples.Length > 1000;
                    string mod = Path.Combine(tmp, "mods" + fx[0], "Voice");
                    string bank = Path.Combine(mod, "sound", "bank", "fighter_voice", "vc_captain_c00.nus3audio");
                    Directory.CreateDirectory(Path.GetDirectoryName(bank));
                    File.WriteAllBytes(bank, SoundBankV2120.SyntheticNus3(new[] { "a", "b" }, new[] { 1.0, 1.0 }));
                    string rerr = decoded ? SoundEditV221.Replace(mod, bank, 1, src) : err;
                    bool replaced = rerr.Length == 0 && SoundChangeManifestV221.Summary("Voice").Contains("1 sound replaced");
                    // OGG may be unavailable on Windows without a codec: then the message must name OGG only.
                    bool ok = fx[0] == "ogg" && !decoded ? err.Contains("OGG") : decoded && replaced;
                    if (!ok) allOk = false;
                    notes.Add(fx[0] + "=" + (decoded ? "decoded" : "no:" + err) + "/" + (replaced ? "replaced" : rerr));
                }
                check("188. Replace accepts MP3, FLAC and OGG by decoding them with Windows Media Foundation (OGG may report a clear OGG-only message)", allOk, string.Join(" | ", notes.ToArray()));

                // 189: keep-slot conflict
                string sd = Path.Combine(tmp, "sd");
                string upd = Path.Combine(tmp, "upd", "Skin A");
                string f = Path.Combine(upd, "fighter", "mario", "model", "body", "c00");
                Directory.CreateDirectory(f);
                File.WriteAllText(Path.Combine(f, "model.numdlb"), "a");
                string other = Path.Combine(sd, "ultimate", "mods", "Skin B", "fighter", "mario", "model", "body", "c03");
                Directory.CreateDirectory(other);
                File.WriteAllText(Path.Combine(other, "model.numdlb"), "b");
                Directory.CreateDirectory(Path.Combine(sd, "ultimate", "mods", "Skin A"));
                SoundChangeManifestV221.Record("Skin A", "slot", "mario:c00>c03");
                var target = new SdPushTarget(sd);
                var rev = ModUpdateProtectV221.BuildReview(new[] { "Skin A" }, upd, "Skin A", target);
                bool clash = rev.Count == 1 && rev[0].SlotBlocked.Contains("Skin B");
                SoundChangeManifestV221.ClearMod("Skin A");
                SoundChangeManifestV221.Record("Skin A", "slot", "mario:c00>c05");
                var rev2 = ModUpdateProtectV221.BuildReview(new[] { "Skin A" }, upd, "Skin A", target);
                bool free = rev2.Count == 1 && rev2[0].SlotBlocked.Length == 0;
                check("189. Keep my slot changes is blocked and names the clashing mod when the moved slot conflicts, and stays available otherwise",
                    clash && free, "clash=" + (rev.Count > 0 ? rev[0].SlotBlocked : "-") + " free=" + free);
            }
            catch (Exception ex) { check("188. v2.2.2 audio / slot conflict", false, ex.ToString()); }
            finally
            {
                SoundEditV221.BackupRootOverrideForTest = prevBk;
                SoundChangeManifestV221.PathOverrideForTest = prevMan;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }

    public sealed class FakeFtpTargetV223 : IPushTarget
    {
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "" };
        public int Puts;
        public int Gets;   // v2.2.4
        public readonly List<string> Got = new List<string>();
        public bool FailPuts;
        public void Add(string rel, byte[] b) { rel = rel.Trim('/'); Files[rel] = b; string d = rel; while (d.Contains("/")) { d = d.Substring(0, d.LastIndexOf('/')); Dirs.Add(d); } }
        public string Describe() { return "fake Wi-Fi FTP"; }
        public void MakeDir(string rel) { string d = (rel ?? "").Trim('/'); while (d.Length > 0) { Dirs.Add(d); int i = d.LastIndexOf('/'); d = i < 0 ? "" : d.Substring(0, i); } }
        public void Put(string rel, string localFile) { if (FailPuts) throw new IOException("The Wi-Fi FTP connection timed out."); Puts++; Add(rel, File.ReadAllBytes(localFile)); }
        public long Size(string rel) { byte[] b; return Files.TryGetValue(rel.Trim('/'), out b) ? b.Length : -1; }
        public string ReadText(string rel) { byte[] b; return Files.TryGetValue(rel.Trim('/'), out b) ? Encoding.UTF8.GetString(b) : null; }
        public bool Exists(string rel) { rel = rel.Trim('/'); return Files.ContainsKey(rel) || Dirs.Contains(rel); }
        public bool IsDir(string rel) { return Dirs.Contains(rel.Trim('/')); }
        public bool Get(string rel, string localFile) { Gets++; Got.Add(rel.Trim('/')); byte[] b; if (!Files.TryGetValue(rel.Trim('/'), out b)) return false; Directory.CreateDirectory(Path.GetDirectoryName(localFile)); File.WriteAllBytes(localFile, b); return true; }
        public List<FsEntry> List(string rel)
        {
            rel = (rel ?? "").Trim('/');
            var res = new List<FsEntry>();
            string pre = rel.Length == 0 ? "" : rel + "/";
            foreach (var d in Dirs) if (d.Length > pre.Length && d.StartsWith(pre, StringComparison.OrdinalIgnoreCase) && !d.Substring(pre.Length).Contains("/")) res.Add(new FsEntry { Name = d.Substring(pre.Length), IsDir = true });
            foreach (var f in Files) if (f.Key.Length > pre.Length && f.Key.StartsWith(pre, StringComparison.OrdinalIgnoreCase) && !f.Key.Substring(pre.Length).Contains("/")) res.Add(new FsEntry { Name = f.Key.Substring(pre.Length), Size = f.Value.Length });
            return res;
        }
        public void DeleteFile(string rel) { Files.Remove(rel.Trim('/')); }
        public void DeleteDir(string rel) { Dirs.Remove(rel.Trim('/')); }
    }

    public static class SelfTestV223
    {
        const string Ogg = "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";

        static PcmAudioV221 Tone(int samples)
        {
            var a = new PcmAudioV221 { SampleRate = 48000, Channels = 1, Samples = new short[samples] };
            for (int i = 0; i < samples; i++) a.Samples[i] = (short)(Math.Sin(2 * Math.PI * 440 * i / 48000.0) * 10000);
            return a;
        }

        // v2.2.6: variant-aware scoring and content-evidence caps.
        public static void RunScoreV226(Action<string, bool, string> check)
        {
            var prevHook = ArchiveMatchV226.ListHookForTest;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_score226_" + Guid.NewGuid().ToString("N"));
            try
            {
                string mod = Path.Combine(tmp, "Dark Transparent Menu (Omega Mode)");
                Directory.CreateDirectory(Path.Combine(mod, "ui"));
                var files = new Dictionary<string, int> { { "ui/menu.arc", 300 }, { "ui/font.bfotf", 200 }, { "ui/icon.bntx", 100 } };
                foreach (var kv in files) File.WriteAllBytes(Path.Combine(mod, kv.Key.Replace('/', Path.DirectorySeparatorChar)), new byte[kv.Value]);
                var row = new ComponentRow { Component = "Dark Transparent Menu (Omega Mode)", ModFolder = "Dark Transparent Menu (Omega Mode)", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Dark Transparent Menu (Omega Mode)" };
                Func<string, string, RankedCandidateV2200> cand = (id, name) => new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = id, Name = name, Author = "Omegah" } };
                var hq = SourceRankerV2200.Inspect(row, false, mod);
                var omegaQ = cand("27760", "Dark Transparent Menu (Omega Mode)");
                var alphaQ = cand("27762", "Dark Transparent Menu (Alpha Mode)");
                SourceRankerV2200.Score(hq, omegaQ);
                SourceRankerV2200.Score(hq, alphaQ);
                bool quick = omegaQ.Confidence <= 90 && omegaQ.Confidence >= 85 && alphaQ.Confidence < 85 && omegaQ.Order > alphaQ.Order;

                ArchiveMatchV226.ListHookForTest = id => files.Select(kv => new KeyValuePair<string, long>(kv.Key, kv.Value)).ToList();
                var hd = SourceRankerV2200.Inspect(row, true, mod);
                var omegaD = cand("27760", "Dark Transparent Menu (Omega Mode)");
                omegaD.Profile = new GbModProfile { ModId = "27760", Name = omegaD.Gb.Name };
                SourceRankerV2200.Score(hd, omegaD);
                bool deep = omegaD.Confidence == 100 && omegaD.HintText.Contains("3/3 files match archive");

                File.WriteAllText(Path.Combine(mod, "info.toml"), "display_name = \"Dark Transparent Menu\"\nurl = 'https://gamebanana.com/mods/27760'\n");
                var hi = SourceRankerV2200.Inspect(row, false, mod);
                var omegaI = cand("27760", "Dark Transparent Menu (Omega Mode)");
                SourceRankerV2200.Score(hi, omegaI);
                bool idQuick = hi.DirectId == "27760" && omegaI.Confidence == 99 && omegaI.HintText.Contains("GameBanana ID in info.toml");
                check("194. Scan scoring: Omega mod ranks Omega above Alpha and Alpha is below 85%, a name-only exact match is at most 90%, a GameBanana ID in info.toml gives 99% in Quick Scan, and a Deep Scan file-list match reaches 100%",
                    quick && deep && idQuick,
                    "omegaQ=" + omegaQ.Confidence + " alphaQ=" + alphaQ.Confidence + " deep=" + omegaD.Confidence + " [" + omegaD.HintText + "] id=" + hi.DirectId + " idQuick=" + omegaI.Confidence);
            }
            catch (Exception ex) { check("194. scan scoring", false, ex.ToString()); }
            finally { ArchiveMatchV226.ListHookForTest = prevHook; try { Directory.Delete(tmp, true); } catch { } }
        }

        public static void RunCacheV226(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_cache226_" + Guid.NewGuid().ToString("N"));
            string prevDir = ScanResultCacheV226.DirOverrideForTest, prevRoot = SourceRankerV2200.RootOverride;
            try
            {
                string mod = Path.Combine(tmp, "sd", "ultimate", "mods", "Cache Mod");
                Directory.CreateDirectory(mod);
                File.WriteAllText(Path.Combine(mod, "info.toml"), "display_name = 'Cache Mod'");
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(tmp, "cache");
                SourceRankerV2200.RootOverride = Path.Combine(tmp, "sd");
                var row = new ComponentRow { Component = "Cache Mod", ModFolder = "Cache Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Cache Mod" };
                var items = new List<BulkCandV2200> { new BulkCandV2200 { Title = "Cache Mod", Confidence = 90 } };
                ScanResultCacheV226.Put(row, BulkLinkEngineV2125.Quick, 1, items);
                bool stale;
                var hit = ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Quick, 1, out stale);
                bool hitOk = hit != null && hit.Count == 1 && hit[0].Title == "Cache Mod" && !stale;
                File.WriteAllBytes(Path.Combine(mod, "model.numdlb"), new byte[42]);
                bool fpMiss = ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Quick, 1, out stale) == null;
                ScanResultCacheV226.Put(row, BulkLinkEngineV2125.Quick, 1, items);
                string f = Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json")[0];
                string txt = File.ReadAllText(f);
                File.WriteAllText(f, txt.Replace(ScanResultCacheV226.SCORING_VERSION, "old-version"));
                bool verMiss = ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Quick, 1, out stale) == null;
                ScanResultCacheV226.Put(row, BulkLinkEngineV2125.Quick, 1, items);
                f = Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json")[0];
                File.WriteAllText(f, "{corrupt");
                bool corruptOk = ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Quick, 1, out stale) == null;
                check("195. Scan result cache: a saved result is reused, a changed mod fingerprint or a scoring version change forces a rescan, and a corrupt cache file is ignored",
                    hitOk && fpMiss && verMiss && corruptOk, "hit=" + hitOk + " fp=" + fpMiss + " ver=" + verMiss + " corrupt=" + corruptOk);
            }
            catch (Exception ex) { check("195. scan result cache", false, ex.ToString()); }
            finally { ScanResultCacheV226.DirOverrideForTest = prevDir; SourceRankerV2200.RootOverride = prevRoot; try { Directory.Delete(tmp, true); } catch { } }
        }

        public static void RunReviewV226(Action<string, bool, string> check)
        {
            MainWindow w = null;
            try
            {
                w = new MainWindow(true);
                var row = new ComponentRow { Component = "Review Mod", ModFolder = "Review Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Review Mod" };
                var deep = new DeepScanGbResult();
                deep.Candidates.Add(new DeepScanGbCandidate { Candidate = new GbSearchCandidate { ModId = "27760", Name = "Review Mod" }, DeepScore = 90 });
                var dlg = new GameBananaCandidatesDialog(w, row, s => { }, () => { }, deep, true);
                bool has = dlg.ReviewButtonForTestV226 != null && Convert.ToString(dlg.ReviewButtonForTestV226.Content) == "Review in Link Sources…";
                check("196. The background Deep Scan results offer 'Review in Link Sources…'", has, "button=" + has);
            }
            catch (Exception ex) { check("196. review button", false, ex.ToString()); }
            finally { try { if (w != null) w.Close(); } catch { } }
        }

        public static void RunCandidatesTabV226(Action<string, bool, string> check)
        {
            try
            {
                var row = new ComponentRow { Component = "Tab Mod", ModFolder = "Tab Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Tab Mod" };
                var item = new BulkLinkItemV2125 { Row = row };
                item.Candidates.Add(new BulkCandV2200 { Title = "Tab Mod A", Confidence = 90, Url = "https://gamebanana.com/mods/1" });
                item.Candidates.Add(new BulkCandV2200 { Title = "Tab Mod B", Confidence = 70, Url = "https://gamebanana.com/mods/2" });
                SourceCandidatesTabV226.RegisterBulk(row, item, null);
                SourceCandidatesTabV226.LastTabForTest = null;
                var dlg = new SmashModDetailsDialogV170(null, "", row, () => "");
                var tab = SourceCandidatesTabV226.LastTabForTest;
                bool shown = tab != null && Convert.ToString(tab.Content) == "Source Candidates (2)";
                var panel = SourceCandidatesTabV226.Build(row, "", SourceCandidatesTabV226.For(row));
                Button link = FindLinkV226(panel);
                if (link != null) link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool linked = item.Checked && item.Title == "Tab Mod A";
                dlg.Close();
                var none = new ComponentRow { Component = "No Cands", ModFolder = "No Cands", IsCosmeticMod = true, SwitchPath = "ultimate/mods/No Cands" };
                SourceCandidatesTabV226.LastTabForTest = null;
                var dlg2 = new SmashModDetailsDialogV170(null, "", none, () => "");
                bool hidden = SourceCandidatesTabV226.LastTabForTest == null;
                dlg2.Close();
                check("197. Details shows a 'Source Candidates (N)' tab when the mod has candidates, hides it when there are none, and Select / Link selects that candidate in the Link Sources row",
                    shown && linked && hidden, "shown=" + shown + " linked=" + linked + " title=" + item.Title + " hidden=" + hidden);
            }
            catch (Exception ex) { check("197. source candidates tab", false, ex.ToString()); }
        }

        static Button FindLinkV226(DependencyObject o)
        {
            var b = o as Button;
            if (b != null && Equals(b.Tag, "SourceCandidateLinkV226")) return b;
            var p = o as Panel;
            if (p != null) foreach (UIElement c in p.Children) { var f = FindLinkV226(c); if (f != null) return f; }
            var cc = o as ContentControl;
            if (cc != null && cc.Content is DependencyObject) return FindLinkV226((DependencyObject)cc.Content);
            var d = o as Decorator;
            if (d != null && d.Child != null) return FindLinkV226(d.Child);
            return null;
        }

        // v2.2.6: homebrew category buttons only on the Homebrew page.
        public static void RunBrowseV226(Action<string, bool, string> check)
        {
            Window owner = null; PopularModsDialog dlg = null;
            try
            {
                owner = new Window { Width = 300, Height = 200 }; owner.Show();
                dlg = new PopularModsDialog(owner, true, () => new List<ComponentRow>(), e => { }, s => { }, false, e => { }, () => new List<ComponentRow>(), e => { }, () => new List<ComponentRow>());
                Func<List<string>> bar = () => dlg.ModeBarForTestV1427.Children.Cast<Button>().Where(b => b.Visibility == Visibility.Visible).Select(b => Convert.ToString(b.Content)).ToList();
                Func<List<string>, bool> hasHb = l => l.Any(m => HomebrewPopularV17113.Modes.Contains(m));
                bool smashHidden = !hasHb(bar()) && dlg.CurrentMode == PopularModsV1421.GbHot;
                dlg.SwitchBrowsePageV2200();
                bool switchHidden = !dlg.Smash && !hasHb(bar()) && bar().SequenceEqual(PopularModsV1421.SwitchModes) && dlg.CurrentMode == PopularModsV1421.GhStars;
                dlg.OpenHomebrewV17113();
                bool hbShown = bar().SequenceEqual(HomebrewPopularV17113.Modes) && dlg.CurrentMode == HomebrewPopularV17113.Modes[0];
                dlg.Load("Tools", false);
                dlg.OpenPopularV17129();
                bool backReset = !hasHb(bar()) && dlg.CurrentMode != "Tools" && (dlg.CurrentMode == PopularModsV1421.GhStars || dlg.CurrentMode == PopularModsV1421.GbHot);
                dlg.SwitchBrowsePageV2200();
                bool toggleReset = !hasHb(bar());
                check("193. Browse Mods shows homebrew category buttons only on the Homebrew page, not on the Switch or Smash pages, and switching pages resets to that page's default category",
                    smashHidden && switchHidden && hbShown && backReset && toggleReset,
                    "smash=" + smashHidden + " switch=" + switchHidden + " hb=" + hbShown + " back=" + backReset + " toggle=" + toggleReset + " mode=" + dlg.CurrentMode);
            }
            catch (Exception ex) { check("193. Browse Mods homebrew buttons", false, ex.ToString()); }
            finally { try { if (dlg != null) dlg.Close(); } catch { } try { if (owner != null) owner.Close(); } catch { } }
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v223_" + Guid.NewGuid().ToString("N"));
            string prevBk = SoundEditV221.BackupRootOverrideForTest, prevMan = SoundChangeManifestV221.PathOverrideForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                SoundEditV221.BackupRootOverrideForTest = Path.Combine(tmp, "bk");
                SoundChangeManifestV221.PathOverrideForTest = Path.Combine(tmp, "manifest.txt");

                // 190: built-in OGG decode
                string ogg = Path.Combine(tmp, "in.ogg");
                File.WriteAllBytes(ogg, Convert.FromBase64String(Ogg));
                string oerr;
                var pcm = OggVorbisDecodeV223.Decode(ogg, out oerr);
                string aerr;
                var pcm2 = SoundEditV221.ReadAudio(ogg, out aerr);
                double secs = pcm == null ? 0 : pcm.Samples.Length / (double)pcm.Channels / pcm.SampleRate;
                bool oggOk = pcm != null && pcm2 != null && Math.Abs(secs - 0.3) < 0.05;
                check("190. OGG Vorbis decodes inside the app with the built-in NVorbis decoder (no Windows codec needed)", oggOk,
                    "err=" + oerr + " secs=" + secs.ToString("0.000") + " rate=" + (pcm == null ? 0 : pcm.SampleRate) + " ch=" + (pcm == null ? 0 : pcm.Channels));

                // 191: OPUS replace round trip
                string mod = Path.Combine(tmp, "sd", "ultimate", "mods", "Opus Voice");
                string bank = Path.Combine(mod, "sound", "bank", "fighter_voice", "vc_captain_c00.nus3audio");
                Directory.CreateDirectory(Path.GetDirectoryName(bank));
                string oerr2;
                byte[] origClip = OpusEditV223.EncodeLike(MakeTemplate(2, 0, 0), Tone(4800), out oerr2);
                byte[] origClip2 = OpusEditV223.EncodeLike(MakeTemplate(2, 2400, 9600), Tone(12000), out oerr2);
                File.WriteAllBytes(bank, SoundBankV2120.SyntheticNus3(new[] { "vc_a", "vc_b" }, new[] { 1.0, 1.0 }, new[] { origClip, origClip2 }));
                string wav = Path.Combine(tmp, "new.wav");
                File.WriteAllBytes(wav, SoundEditV221.WriteWav(Tone(9600)));
                string rerr = SoundEditV221.Replace(mod, bank, 1, wav);
                string fmt = SoundEditV221.ClipFormatOf(bank, 1);
                byte[] newClip = SoundEditV221.ExtractNus3Entry(File.ReadAllBytes(bank), 1);
                int ch = 0;
                short[] dec = newClip == null ? null : OpusEditV223.Decode(newClip, out ch);
                double dsec = dec == null ? 0 : dec.Length / 2.0 / 48000.0;
                var info = newClip == null ? null : OpusEditV223.ReadInfo(newClip);
                byte[] kept2 = SoundEditV221.ExtractNus3Entry(File.ReadAllBytes(bank), 2);
                var info2 = kept2 == null ? null : OpusEditV223.ReadInfo(kept2);
                bool loopKept = info2 != null && info2.LoopStart == 2400 && info2.LoopEnd == 9600;
                bool opusOk = rerr.Length == 0 && fmt == "OPUS" && dec != null && ch == 2 && Math.Abs(dsec - 0.2) < 0.03 && info != null && info.Channels == 2 && kept2.SequenceEqual(origClip2) && loopKept;
                check("191. Replacing an OPUS/lopus nus3audio entry encodes Opus in the Namco OPUS layout, decodes back with the same duration and channels, keeps loop points and leaves other entries untouched",
                    opusOk, "err=" + rerr + oerr2 + " fmt=" + fmt + " ch=" + ch + " secs=" + dsec.ToString("0.000") + " loop=" + loopKept);

                // 192: FTP sound editing with fake FTP
                var fake = new FakeFtpFsV221();
                var ft = new FakeFtpTargetV223();
                string rbank = "ultimate/mods/Ftp Voice/sound/bank/fighter_voice/vc_captain_c00.nus3audio";
                byte[] author = SoundBankV2120.SyntheticNus3(new[] { "a", "b" }, new[] { 1.0, 1.0 });
                ft.Add(rbank, author);
                fake.Add(rbank, author);
                FtpSoundEditV223.FsOverrideForTest = fake;
                FtpSoundEditV223.TargetOverrideForTest = ft;
                FtpSoundEditV223.MirrorOverrideForTest = Path.Combine(tmp, "mirror");
                string rbank2 = "ultimate/mods/Other Voice/sound/bank/fighter_voice/vc_mario_c00.nus3audio";
                ft.Add(rbank2, author); fake.Add(rbank2, author);
                byte[] toml = Encoding.UTF8.GetBytes("display_name = 'Ftp Voice'");
                ft.Add("ultimate/mods/Ftp Voice/info.toml", toml); fake.Add("ultimate/mods/Ftp Voice/info.toml", toml);
                string mirror = FtpSoundEditV223.PrepareMirror();
                string lmod = Path.Combine(mirror, "ultimate", "mods", "Ftp Voice");
                string lbank = Path.Combine(lmod, "sound", "bank", "fighter_voice", "vc_captain_c00.nus3audio");
                string lbank2 = Path.Combine(mirror, "ultimate", "mods", "Other Voice", "sound", "bank", "fighter_voice", "vc_mario_c00.nus3audio");
                // v2.2.4: opening the manager lists files only
                bool lazyOpen = mirror.Length > 0 && File.Exists(lbank) && File.Exists(lbank2) && ft.Gets == 0 && fake.Reads == 0 && new FileInfo(lbank).Length == 0;
                string lazyErr = FtpSoundEditV223.EnsureMod(lmod);
                bool lazyMod = lazyErr.Length == 0 && ft.Gets == 2 && ft.Got.All(g => g.StartsWith("ultimate/mods/Ftp Voice/", StringComparison.OrdinalIgnoreCase))
                    && File.ReadAllBytes(lbank).SequenceEqual(author) && new FileInfo(lbank2).Length == 0;
                FtpSoundEditV223.EnsureMod(lmod);
                bool lazyReuse = ft.Gets == 2;
                bool mirrored = lazyOpen && lazyMod && lazyReuse && File.ReadAllBytes(lbank).SequenceEqual(author);
                // v2.2.5: background thumbnails download only one image per mod, never sounds; reopening downloads none
                byte[] img = new byte[400]; img[0] = 0x89;
                byte[] big = new byte[2 * 1024 * 1024 + 10];
                foreach (var kv in new Dictionary<string, byte[]> {
                    { "ultimate/mods/Ftp Voice/preview.png", img }, { "ultimate/mods/Ftp Voice/screenshot2.png", img },
                    { "ultimate/mods/Other Voice/ui/replace/chara_3/chara_3_mario_00.bntx", img },
                    { "ultimate/mods/Big Pic/preview.png", big } })
                { ft.Add(kv.Key, kv.Value); fake.Add(kv.Key, kv.Value); }
                FtpSoundEditV223.PrepareMirror();
                int g0 = ft.Gets;
                var plan225 = FtpSoundEditV223.PlanThumbsV225();
                FtpSoundEditV223.SyncThumbsForTestV225 = true;
                FtpSoundEditV223.DownloadThumbsV225(plan225, null, null);
                var got225 = ft.Got.Skip(g0).ToList();
                bool thumbOnly = got225.Count == 2 && got225.All(g => g.EndsWith(".png") || g.EndsWith(".bntx"))
                    && got225.Contains("ultimate/mods/Ftp Voice/preview.png") && !got225.Contains("ultimate/mods/Ftp Voice/screenshot2.png")
                    && !got225.Any(g => g.StartsWith("ultimate/mods/Big Pic/"))
                    && got225.Select(g => string.Join("/", g.Split('/').Take(3))).Distinct().Count() == got225.Count;
                FtpSoundEditV223.PrepareMirror();
                int g1 = ft.Gets;
                FtpSoundEditV223.DownloadThumbsV225(FtpSoundEditV223.PlanThumbsV225(), null, null);
                bool thumbReopen = ft.Gets == g1;
                FtpSoundEditV223.SyncThumbsForTestV225 = false;
                mirrored = mirrored && thumbOnly && thumbReopen;
                // decline upload
                var before = FtpSoundEditV223.Snapshot(lmod);
                string e1 = SoundEditV221.Replace(lmod, lbank, 1, wav);
                bool canc;
                string s1 = FtpSoundEditV223.SyncAfterEdit(lmod, before, q => false, out canc);
                bool declined = canc && ft.Puts == 0 && ft.Files[rbank].SequenceEqual(author) && File.ReadAllBytes(lbank).SequenceEqual(author);
                // accept upload
                before = FtpSoundEditV223.Snapshot(lmod);
                string e2 = SoundEditV221.Replace(lmod, lbank, 1, wav);
                string asked = "";
                string s2 = FtpSoundEditV223.SyncAfterEdit(lmod, before, q => { asked = q; return true; }, out canc);
                bool uploaded = s2.Length == 0 && ft.Puts >= 1 && ft.Files[rbank].SequenceEqual(File.ReadAllBytes(lbank)) && !ft.Files[rbank].SequenceEqual(author) && asked == "Upload changed file to Switch?";
                bool backed = ft.Files.Keys.Any(k => k.StartsWith("ultimate/autoupdater/sound_backups/Ftp Voice/", StringComparison.OrdinalIgnoreCase) && k.EndsWith(".bak")) && ft.Files.First(k => k.Key.EndsWith(".bak")).Value.SequenceEqual(author);
                bool recorded = SoundChangeManifestV221.Summary("Ftp Voice").Contains("1 sound replaced");
                // restore original uploads the author's file
                before = FtpSoundEditV223.Snapshot(lmod);
                string e3 = SoundEditV221.RestoreOriginal(lmod);
                string s3 = FtpSoundEditV223.SyncAfterEdit(lmod, before, q => true, out canc);
                bool restored = e3.Length == 0 && s3.Length == 0 && ft.Files[rbank].SequenceEqual(author);
                // FTP failure reported cleanly
                ft.FailPuts = true;
                before = FtpSoundEditV223.Snapshot(lmod);
                SoundEditV221.Replace(lmod, lbank, 1, wav);
                string s4 = FtpSoundEditV223.SyncAfterEdit(lmod, before, q => true, out canc);
                bool failClean = s4.StartsWith("Could not upload the change over Wi-Fi FTP") && !s4.Contains("@");
                check("192. v2.2.5 thumbnails: open downloads only one image per mod and skips images over 2 MB, reopening downloads none. Opening Sounds Manager over Wi-Fi FTP downloads nothing and opening one mod downloads only that mod (reused on reopen); sound edits over Wi-Fi FTP use a local mirror, ask 'Upload changed file to Switch?', back up the original, upload or undo on decline, restore the original, and report FTP errors cleanly",
                    mirrored && e1.Length == 0 && declined && e2.Length == 0 && uploaded && backed && recorded && restored && failClean,
                    "thumbOnly=" + thumbOnly + " thumbReopen=" + thumbReopen + " lazyOpen=" + lazyOpen + " lazyMod=" + lazyMod + " gets=" + ft.Gets + " mirror=" + mirrored + " declined=" + declined + " uploaded=" + uploaded + " backed=" + backed + " recorded=" + recorded + " restored=" + restored + " fail=" + s4);
            }
            catch (Exception ex) { check("190. v2.2.3 sound editing", false, ex.ToString()); }
            finally
            {
                FtpSoundEditV223.FsOverrideForTest = null;
                FtpSoundEditV223.TargetOverrideForTest = null;
                FtpSoundEditV223.MirrorOverrideForTest = null;
                SoundEditV221.BackupRootOverrideForTest = prevBk;
                SoundChangeManifestV221.PathOverrideForTest = prevMan;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        static byte[] MakeTemplate(int channels, int loopStart, int loopEnd)
        {
            var o = new byte[0x68];
            o[0] = (byte)'O'; o[1] = (byte)'P'; o[2] = (byte)'U'; o[3] = (byte)'S';
            Action<int, int> be = (off, v) => { o[off] = (byte)(v >> 24); o[off + 1] = (byte)(v >> 16); o[off + 2] = (byte)(v >> 8); o[off + 3] = (byte)v; };
            Action<int, int> le = (off, v) => { o[off] = (byte)v; o[off + 1] = (byte)(v >> 8); o[off + 2] = (byte)(v >> 16); o[off + 3] = (byte)(v >> 24); };
            be(0x0C, channels); be(0x10, 48000); be(0x14, loopStart); be(0x18, loopEnd); be(0x1C, loopEnd > 0 ? 0x10 : 0); be(0x20, 0x40);
            le(0x40, unchecked((int)0x80000001)); le(0x44, 0x18); o[0x49] = (byte)channels;
            le(0x4C, 48000); le(0x50, 0x20); le(0x60, unchecked((int)0x80000004));
            return o;
        }
    }
}
