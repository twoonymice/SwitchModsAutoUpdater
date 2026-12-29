// v2.2.1 (Eric): Sounds Manager sound editing. Replace a sound inside a mod (nus3audio entry or loose wav),
// add a sound to a mod, back up originals outside the mods folder, and restore them. WAV input is encoded to
// Namco IDSP (Nintendo DSP ADPCM) in-process, so no external tools or game files are needed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public sealed class PcmAudioV221
    {
        public int SampleRate = 48000, Channels = 1;
        public short[] Samples = new short[0];   // interleaved
    }

    public static class SoundEditV221
    {
        public static string BackupRootOverrideForTest = null;
        public static string BackupRoot
        {
            get { return BackupRootOverrideForTest ?? Path.Combine(Program.BaseDir ?? Path.GetTempPath(), "sound_edit_backups"); }
        }

        // ---------------- WAV ----------------
        public static PcmAudioV221 ReadWav(string path)
        {
            byte[] d = File.ReadAllBytes(path);
            if (d.Length < 44 || Encoding.ASCII.GetString(d, 0, 4) != "RIFF" || Encoding.ASCII.GetString(d, 8, 4) != "WAVE") throw new InvalidDataException("Not a WAV file.");
            int pos = 12, fmt = 0, ch = 0, rate = 0, bits = 0;
            while (pos + 8 <= d.Length)
            {
                string id = Encoding.ASCII.GetString(d, pos, 4);
                int n = BitConverter.ToInt32(d, pos + 4);
                if (id == "fmt " && pos + 24 <= d.Length)
                {
                    fmt = BitConverter.ToUInt16(d, pos + 8); ch = BitConverter.ToUInt16(d, pos + 10);
                    rate = BitConverter.ToInt32(d, pos + 12); bits = BitConverter.ToUInt16(d, pos + 22);
                    if (fmt == 0xFFFE && pos + 34 <= d.Length) fmt = BitConverter.ToUInt16(d, pos + 32);
                }
                else if (id == "data")
                {
                    if (ch < 1 || ch > 2) throw new InvalidDataException("Only mono or stereo WAV files are supported.");
                    int end = (int)Math.Min(d.Length, pos + 8 + (long)n);
                    var pcm = new List<short>();
                    if (fmt == 1 && bits == 16) { for (int i = pos + 8; i + 1 < end; i += 2) pcm.Add(BitConverter.ToInt16(d, i)); }
                    else if (fmt == 1 && bits == 8) { for (int i = pos + 8; i < end; i++) pcm.Add((short)((d[i] - 128) << 8)); }
                    else if (fmt == 1 && bits == 24) { for (int i = pos + 8; i + 2 < end; i += 3) pcm.Add((short)(d[i + 1] | (d[i + 2] << 8))); }
                    else if (fmt == 1 && bits == 32) { for (int i = pos + 8; i + 3 < end; i += 4) pcm.Add(BitConverter.ToInt16(d, i + 2)); }
                    else if (fmt == 3 && bits == 32) { for (int i = pos + 8; i + 3 < end; i += 4) pcm.Add((short)Math.Max(-32768, Math.Min(32767, (int)(BitConverter.ToSingle(d, i) * 32767)))); }
                    else throw new InvalidDataException("Unsupported WAV encoding (use 16-bit PCM).");
                    return new PcmAudioV221 { SampleRate = rate > 0 ? rate : 48000, Channels = ch, Samples = pcm.ToArray() };
                }
                pos += 8 + n + (n & 1);
            }
            throw new InvalidDataException("WAV file has no data chunk.");
        }

        public static readonly string[] InputExtsV222 = { ".wav", ".mp3", ".ogg", ".flac", ".wma", ".m4a", ".aac" };

        public static PcmAudioV221 ReadAudio(string path, out string error)
        {
            error = "";
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".wav")
            {
                try { return ReadWav(path); }
                catch (Exception ex)
                {
                    var d = MediaFoundationDecodeV222.Decode(path, out error);
                    if (d == null && error.Length == 0) error = "Could not read the WAV file: " + ex.Message;
                    return d;
                }
            }
            if (Array.IndexOf(InputExtsV222, ext) < 0) { error = "Choose a WAV, MP3, OGG or FLAC file."; return null; }
            if (ext == ".ogg")
            {
                // v2.2.3: built-in NVorbis decoder first, so no Windows codec is needed.
                var ogg = OggVorbisDecodeV223.Decode(path, out error);
                if (ogg != null) return ogg;
                string mfErr;
                var mf = MediaFoundationDecodeV222.Decode(path, out mfErr);
                if (mf != null) { error = ""; return mf; }
                return null;
            }
            return MediaFoundationDecodeV222.Decode(path, out error);
        }

        public static byte[] WriteWav(PcmAudioV221 a)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            int dataLen = a.Samples.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataLen); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)a.Channels); w.Write(a.SampleRate);
            w.Write(a.SampleRate * a.Channels * 2); w.Write((short)(a.Channels * 2)); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataLen);
            foreach (short s in a.Samples) w.Write(s);
            w.Flush();
            return ms.ToArray();
        }

        // ---------------- IDSP (Nintendo DSP ADPCM) ----------------
        static void BE32(byte[] d, int o, int v) { d[o] = (byte)(v >> 24); d[o + 1] = (byte)(v >> 16); d[o + 2] = (byte)(v >> 8); d[o + 3] = (byte)v; }
        static int RBE32(byte[] d, int o) { return (d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3]; }

        public static byte[] EncodeIdsp(PcmAudioV221 a)
        {
            int ch = a.Channels, samples = a.Samples.Length / ch;
            if (samples <= 0) throw new InvalidDataException("The audio file is empty.");
            int frames = (samples + 13) / 14;
            int perCh = frames * 8;
            int inter = Math.Max(8, (perCh + 7) & ~7);
            int hdr = 0x40, spacing = 0x60, data = hdr + spacing * ch;
            var d = new byte[data + inter * ch];
            Encoding.ASCII.GetBytes("IDSP").CopyTo(d, 0);
            BE32(d, 8, ch); BE32(d, 0xC, a.SampleRate); BE32(d, 0x10, samples);
            BE32(d, 0x1c, inter); BE32(d, 0x20, hdr); BE32(d, 0x24, spacing); BE32(d, 0x28, data); BE32(d, 0x2c, inter);
            for (int c = 0; c < ch; c++)
            {
                int h = hdr + spacing * c;
                BE32(d, h, samples); BE32(d, h + 4, perCh); BE32(d, h + 8, a.SampleRate);
                // coefficients stay 0: each sample is coded directly as nibble * scale
                int h1 = 0, h2 = 0;
                for (int f = 0; f < frames; f++)
                {
                    int start = f * 14;
                    int maxAbs = 0;
                    for (int i = 0; i < 14 && start + i < samples; i++) maxAbs = Math.Max(maxAbs, Math.Abs((int)a.Samples[(start + i) * ch + c]));
                    int shift = 0;
                    while (shift < 12 && (maxAbs >> shift) > 7) shift++;
                    int scale = 1 << shift;
                    long p = data + (long)f * 8 * ch + (long)c * 8;
                    d[p] = (byte)shift;
                    for (int i = 0; i < 14; i++)
                    {
                        int s = start + i < samples ? a.Samples[(start + i) * ch + c] : 0;
                        int q = (int)Math.Round(s / (double)scale);
                        q = Math.Max(-8, Math.Min(7, q));
                        // decoded value becomes history (history unused with zero coefficients)
                        int nib = q & 0xF;
                        if ((i & 1) == 0) d[p + 1 + i / 2] |= (byte)(nib << 4); else d[p + 1 + i / 2] |= (byte)nib;
                    }
                }
            }
            return d;
        }

        public static short[] DecodeIdspMono(byte[] d)
        {
            int ch = RBE32(d, 8), samples = RBE32(d, 0x10), inter = RBE32(d, 0x1c), hdr = RBE32(d, 0x20), spacing = RBE32(d, 0x24), data = RBE32(d, 0x28);
            var outp = new short[samples];
            int frames = (samples + 13) / 14, done = 0;
            for (int f = 0; f < frames; f++)
            {
                long off = f * 8;
                long p = data + (off / inter) * inter * ch + off % inter;
                int scale = 1 << (d[p] & 0xF);
                for (int i = 0; i < 14 && done < samples; i++, done++)
                {
                    int by = d[p + 1 + i / 2];
                    int nib = (i & 1) == 0 ? by >> 4 : by & 0xF;
                    if (nib >= 8) nib -= 16;
                    outp[done] = (short)Math.Max(-32768, Math.Min(32767, nib * scale));
                }
            }
            return outp;
        }

        // ---------------- NUS3 ----------------
        sealed class Chunk { public string Id; public byte[] Data; }

        static uint U32(byte[] b, long o) { return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)); }
        static void W32(byte[] b, long o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }

        // v2.2.3: bytes of one nus3audio entry (1-based).
        public static byte[] ExtractNus3Entry(byte[] file, int index)
        {
            int pos = 12;
            while (pos + 8 <= file.Length)
            {
                string id = Encoding.ASCII.GetString(file, pos, 4);
                int size = BitConverter.ToInt32(file, pos + 4);
                if (id == "ADOF")
                {
                    int o = pos + 8 + (index - 1) * 8;
                    if (index < 1 || o + 8 > file.Length) return null;
                    int off = BitConverter.ToInt32(file, o), sz = BitConverter.ToInt32(file, o + 4);
                    if (off < 0 || sz <= 0 || off + sz > file.Length) return null;
                    var b = new byte[sz];
                    Array.Copy(file, off, b, 0, sz);
                    return b;
                }
                if (size < 0) return null;
                pos += 8 + size;
            }
            return null;
        }

        // Replaces entry index (1-based) inside a nus3audio with a new clip. Returns new file bytes.
        public static byte[] ReplaceNus3Entry(byte[] file, int index, byte[] clip)
        {
            if (file.Length < 12 || Encoding.ASCII.GetString(file, 0, 4) != "NUS3" || Encoding.ASCII.GetString(file, 8, 4) != "AUDI") throw new InvalidDataException("Not a nus3audio file.");
            var chunks = new List<Chunk>();
            long pos = 12, packStart = -1;
            while (pos + 8 <= file.Length)
            {
                string id = Encoding.ASCII.GetString(file, (int)pos, 4);
                int size = (int)U32(file, pos + 4);
                if (pos + 8 + size > file.Length) throw new InvalidDataException("Damaged nus3audio file.");
                if (id == "PACK") { packStart = pos; chunks.Add(new Chunk { Id = id, Data = file.Skip((int)pos + 8).ToArray() }); break; }
                chunks.Add(new Chunk { Id = id, Data = file.Skip((int)pos + 8).Take(size).ToArray() });
                pos += 8 + size;
            }
            if (packStart < 0) throw new InvalidDataException("nus3audio file has no PACK chunk.");
            var adof = chunks.FirstOrDefault(c => c.Id == "ADOF");
            if (adof == null) throw new InvalidDataException("nus3audio file has no ADOF table.");
            int count = adof.Data.Length / 8;
            if (index < 1 || index > count) throw new ArgumentOutOfRangeException("index");
            long oldOff = U32(adof.Data, (index - 1) * 8), oldSize = U32(adof.Data, (index - 1) * 8 + 4);
            var pack = chunks.First(c => c.Id == "PACK").Data;
            long packData = packStart + 8;
            // Rebuild PACK: keep order, swap the target clip.
            var entries = new List<long[]>();
            for (int i = 0; i < count; i++) entries.Add(new long[] { U32(adof.Data, i * 8), U32(adof.Data, i * 8 + 4), i });
            var order = entries.Where(e => e[1] > 0).OrderBy(e => e[0]).ToList();
            var newPack = new MemoryStream();
            var newOffsets = new long[count];
            bool placed = false;
            foreach (var e in order)
            {
                int i = (int)e[2];
                if (i == index - 1) { newOffsets[i] = packData + newPack.Length; newPack.Write(clip, 0, clip.Length); placed = true; continue; }
                newOffsets[i] = packData + newPack.Length;
                long src = e[0];
                if (src < 0 || src + e[1] > file.Length) throw new InvalidDataException("Damaged nus3audio entry.");
                newPack.Write(file, (int)src, (int)e[1]);
            }
            if (!placed) { newOffsets[index - 1] = packData + newPack.Length; newPack.Write(clip, 0, clip.Length); }
            for (int i = 0; i < count; i++)
            {
                if (entries[i][1] == 0 && i != index - 1) { W32(adof.Data, i * 8, 0); continue; }
                W32(adof.Data, i * 8, (uint)newOffsets[i]);
                W32(adof.Data, i * 8 + 4, (uint)(i == index - 1 ? clip.Length : entries[i][1]));
            }
            chunks.First(c => c.Id == "PACK").Data = newPack.ToArray();
            var body = new MemoryStream();
            body.Write(Encoding.ASCII.GetBytes("AUDI"), 0, 4);
            foreach (var c in chunks)
            {
                body.Write(Encoding.ASCII.GetBytes(c.Id), 0, 4);
                body.Write(BitConverter.GetBytes(c.Data.Length), 0, 4);
                body.Write(c.Data, 0, c.Data.Length);
            }
            var all = body.ToArray();
            var outp = new MemoryStream();
            outp.Write(Encoding.ASCII.GetBytes("NUS3"), 0, 4);
            outp.Write(BitConverter.GetBytes(all.Length), 0, 4);
            outp.Write(all, 0, all.Length);
            return outp.ToArray();
        }

        public static byte[] BuildNus3(string name, byte[] clip)
        {
            byte[] empty = SoundBankV2120.SyntheticNus3(new[] { name }, new[] { 1.0 });
            return ReplaceNus3Entry(empty, 1, clip);
        }

        // ---------------- backups ----------------
        static string ModKey(string modDir) { return Path.GetFileName((modDir ?? "").TrimEnd('\\', '/')); }

        public static string BackupDirFor(string modDir) { return Path.Combine(BackupRoot, ModKey(modDir)); }

        // Copies the original file once (the first time it is changed) so Restore original brings back the author's file.
        public static void BackupOriginal(string modDir, string file)
        {
            string dir = BackupDirFor(modDir);
            string rel = Rel(modDir, file);
            string dst = Path.Combine(dir, "original", rel);
            if (File.Exists(dst) || File.Exists(dst + ".added")) return;   // first change only
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if (File.Exists(file)) File.Copy(file, dst, false);
            else File.WriteAllText(dst + ".added", "added by app");
        }

        static string Rel(string modDir, string file)
        {
            string m = Path.GetFullPath(modDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string f = Path.GetFullPath(file);
            return f.StartsWith(m, StringComparison.OrdinalIgnoreCase) ? f.Substring(m.Length) : Path.GetFileName(f);
        }

        // Keeps the latest app-edited version so a later mod update can re-apply the user's sounds.
        public static void SaveUserCopy(string modDir, string file)
        {
            try
            {
                if (!File.Exists(file)) return;
                string dst = Path.Combine(BackupDirFor(modDir), "user", Rel(modDir, file));
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(file, dst, true);
            }
            catch { }
        }

        public static string UserCopy(string modDir, string rel)
        {
            return Path.Combine(BackupDirFor(modDir), "user", (rel ?? "").Replace('/', Path.DirectorySeparatorChar));
        }

        public static bool HasBackup(string modDir) { return Directory.Exists(Path.Combine(BackupDirFor(modDir), "original")); }

        public static string RestoreOriginal(string modDir)
        {
            try
            {
                string orig = Path.Combine(BackupDirFor(modDir), "original");
                if (!Directory.Exists(orig)) return "No backup of the original sounds for this mod.";
                int n = 0;
                foreach (string f in Directory.GetFiles(orig, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(orig.Length).TrimStart('\\', '/');
                    if (rel.EndsWith(".added", StringComparison.OrdinalIgnoreCase))
                    {
                        string added = Path.Combine(modDir, rel.Substring(0, rel.Length - 6));
                        if (File.Exists(added)) File.Delete(added);
                        File.Delete(f);
                    }
                    else
                    {
                        string dst = Path.Combine(modDir, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Copy(f, dst, true);
                    }
                    n++;
                }
                Directory.Delete(orig, true);
                SoundChangeManifestV221.ClearSounds(modDir);
                SoundBankV2120.ClearCache();
                return n > 0 ? "" : "Nothing to restore.";
            }
            catch (Exception ex) { return "Could not restore: " + ex.Message; }
        }

        // ---------------- operations ----------------
        public static string ClipFormatOf(string nus3, int index)
        {
            try
            {
                var es = SoundBankV2120.ParseNus3(nus3);
                var e = es == null ? null : es.FirstOrDefault(x => x.Index == index);
                return e == null ? "" : e.Format ?? "";
            }
            catch { return ""; }
        }

        // Replaces one sound. source must be a WAV file. Returns "" on success.
        public static string Replace(string modDir, string targetFile, int index, string sourceWav)
        {
            try
            {
                if (!File.Exists(sourceWav)) return "The chosen audio file was not found.";
                string decErr;
                var pcm = ReadAudio(sourceWav, out decErr);   // v2.2.2: wav, or mp3/ogg/flac via Windows Media Foundation
                if (pcm == null) return decErr;
                string ext = (Path.GetExtension(targetFile) ?? "").ToLowerInvariant();
                BackupOriginal(modDir, targetFile);
                if (ext == ".nus3audio")
                {
                    string fmt = ClipFormatOf(targetFile, index);
                    byte[] clip;
                    if (fmt == "IDSP" || fmt == "empty" || fmt == "") clip = EncodeIdsp(pcm);
                    else if (fmt == "WAV") clip = WriteWav(pcm);
                    else if (fmt == "OPUS" || fmt == "lopus")
                    {
                        // v2.2.3: encode with Concentus into the entry's own Namco OPUS layout.
                        byte[] orig = ExtractNus3Entry(File.ReadAllBytes(targetFile), index);
                        string oerr;
                        clip = OpusEditV223.EncodeLike(orig, pcm, out oerr);
                        if (clip == null) return oerr;
                    }
                    else return "This sound uses " + fmt + ", which this version cannot encode. Nothing was changed.";
                    byte[] outb = ReplaceNus3Entry(File.ReadAllBytes(targetFile), index, clip);
                    string tmp = targetFile + ".tmp221";
                    File.WriteAllBytes(tmp, outb);
                    File.Copy(tmp, targetFile, true);
                    File.Delete(tmp);
                    if (SoundBankV2120.ParseNus3(targetFile) == null) return "The edited nus3audio did not verify.";
                }
                else if (ext == ".wav") File.WriteAllBytes(targetFile, WriteWav(pcm));
                else if (ext == ".idsp") File.WriteAllBytes(targetFile, EncodeIdsp(pcm));
                else return "Replacing " + ext + " files is not supported in this version.";
                SaveUserCopy(modDir, targetFile);
                SoundChangeManifestV221.Record(modDir, "sound-replaced", Rel(modDir, targetFile) + (index > 0 ? "#" + index : ""));
                SoundBankV2120.ClearCache();
                return "";
            }
            catch (Exception ex) { return "Could not replace the sound: " + ex.Message; }
        }

        // Adds a new sound file at relPath inside the mod (a .nus3audio is created from the WAV).
        public static string Add(string modDir, string relPath, string sourceWav)
        {
            try
            {
                if (!File.Exists(sourceWav)) return "The chosen audio file was not found.";
                string dst = Path.Combine(modDir, relPath.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(dst)) return Path.GetFileName(dst) + " already exists. Use Replace instead.";
                string decErr; var pcm = ReadAudio(sourceWav, out decErr); if (pcm == null) return decErr;
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                BackupOriginal(modDir, dst);
                string ext = (Path.GetExtension(dst) ?? "").ToLowerInvariant();
                if (ext == ".wav") File.WriteAllBytes(dst, WriteWav(pcm));
                else File.WriteAllBytes(dst, BuildNus3(Path.GetFileNameWithoutExtension(dst), EncodeIdsp(pcm)));
                SaveUserCopy(modDir, dst);
                SoundChangeManifestV221.Record(modDir, "sound-added", relPath);
                SoundBankV2120.ClearCache();
                return "";
            }
            catch (Exception ex) { return "Could not add the sound: " + ex.Message; }
        }

        // Suggests ARCropolis paths for a new sound, based on the mod's folders and slots.
        public static List<string> SuggestTargets(string modDir)
        {
            var res = new List<string>();
            try
            {
                string fighterDir = Path.Combine(modDir, "fighter");
                if (Directory.Exists(fighterDir))
                    foreach (string f in Directory.GetDirectories(fighterDir))
                    {
                        string fighter = Path.GetFileName(f).ToLowerInvariant();
                        var slots = new List<string>();
                        string body = Path.Combine(f, "model", "body");
                        if (Directory.Exists(body)) slots.AddRange(Directory.GetDirectories(body).Select(Path.GetFileName).Where(s => System.Text.RegularExpressions.Regex.IsMatch(s, @"^cd{2,3}$")));
                        if (slots.Count == 0) slots.Add("c00");
                        foreach (string s in slots.Distinct())
                        {
                            res.Add("sound/bank/fighter_voice/vc_" + fighter + "_" + s + ".nus3audio");
                            res.Add("sound/bank/fighter/se_" + fighter + "_" + s + ".nus3audio");
                        }
                    }
                string bgm = Directory.Exists(Path.Combine(modDir, "stream;", "sound", "bgm")) ? "stream;/sound/bgm" : "sound/bgm";
                string bgmDir = Path.Combine(modDir, bgm.Replace('/', Path.DirectorySeparatorChar));
                if (Directory.Exists(bgmDir))
                    foreach (string f in Directory.GetFiles(bgmDir)) res.Add(bgm + "/" + Path.GetFileName(f));
                string stageDir = Path.Combine(modDir, "stage");
                if (Directory.Exists(stageDir))
                    foreach (string s in Directory.GetDirectories(stageDir)) res.Add("stream;/sound/bgm/bgm_" + Path.GetFileName(s) + ".nus3audio");
                if (res.Count == 0) res.Add("sound/bank/fighter/se_custom.nus3audio");
            }
            catch { }
            return res.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    // v2.2.1: per-mod record of changes made in the app, stored outside the mods folder.
    public static class SoundChangeManifestV221
    {
        public static string PathOverrideForTest = null;
        static readonly object gate = new object();
        static string FilePath { get { return PathOverrideForTest ?? Path.Combine(Program.BaseDir ?? Path.GetTempPath(), "mod_changes_v221.txt"); } }

        // line: mod|kind|detail
        public static List<string[]> All()
        {
            var res = new List<string[]>();
            try
            {
                if (!File.Exists(FilePath)) return res;
                foreach (string l in File.ReadAllLines(FilePath))
                {
                    var p = l.Split(new[] { '|' }, 3);
                    if (p.Length == 3) res.Add(p);
                }
            }
            catch { }
            return res;
        }

        static string Key(string modDir) { return Path.GetFileName((modDir ?? "").TrimEnd('\\', '/')); }

        public static void Record(string modDir, string kind, string detail)
        {
            lock (gate)
            {
                try
                {
                    string k = Key(modDir);
                    var all = All();
                    string line = k + "|" + kind + "|" + (detail ?? "").Replace('|', '/');
                    if (all.Any(x => string.Join("|", x) == line)) return;
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    File.AppendAllText(FilePath, line + "\r\n");
                }
                catch { }
            }
        }

        public static List<string[]> For(string mod)
        {
            string k = Key(mod);
            return All().Where(x => string.Equals(x[0], k, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        public static List<string> ModsWithChanges()
        {
            return All().Select(x => x[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static void Write(List<string[]> all)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath, all.Select(x => string.Join("|", x)).ToArray());
        }

        public static void ClearSounds(string modDir)
        {
            lock (gate)
            {
                string k = Key(modDir);
                Write(All().Where(x => !(string.Equals(x[0], k, StringComparison.OrdinalIgnoreCase) && x[1].StartsWith("sound-", StringComparison.Ordinal))).ToList());
            }
        }

        public static void ClearMod(string mod)
        {
            lock (gate)
            {
                string k = Key(mod);
                Write(All().Where(x => !string.Equals(x[0], k, StringComparison.OrdinalIgnoreCase)).ToList());
            }
        }

        public static string Summary(string mod)
        {
            var f = For(mod);
            var parts = new List<string>();
            int rep = f.Count(x => x[1] == "sound-replaced"), add = f.Count(x => x[1] == "sound-added"), del = f.Count(x => x[1] == "sound-deleted"), dis = f.Count(x => x[1] == "sound-disabled");
            int fdel = f.Count(x => x[1] == "file-deleted"), fdis = f.Count(x => x[1] == "file-disabled");
            if (rep > 0) parts.Add(rep + (rep == 1 ? " sound replaced" : " sounds replaced"));
            if (add > 0) parts.Add(add + (add == 1 ? " sound added" : " sounds added"));
            if (del > 0) parts.Add(del + (del == 1 ? " sound deleted" : " sounds deleted"));
            if (dis > 0) parts.Add(dis + (dis == 1 ? " sound disabled" : " sounds disabled"));
            if (fdel > 0) parts.Add(fdel + (fdel == 1 ? " file deleted" : " files deleted"));
            if (fdis > 0) parts.Add(fdis + (fdis == 1 ? " file disabled" : " files disabled"));
            foreach (var s in f.Where(x => x[1] == "slot")) parts.Add("slot moved " + (s[2].Contains(":") ? s[2].Substring(s[2].IndexOf(':') + 1) : s[2]).Replace(">", " to "));
            return string.Join(", ", parts.ToArray());
        }
    }
}
