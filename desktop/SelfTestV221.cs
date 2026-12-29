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
}
