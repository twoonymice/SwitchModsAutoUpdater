// v2.1.20 (Eric): sound entries inside a mod. Voice and SFX mods usually ship ONE .nus3audio container that
// holds dozens of internal sounds. This reads the NUS3/AUDI container (INDX, NMOF, ADOF, TNNM, PACK) directly,
// so counts, names and durations need no external tool, and decodes one chosen entry to a cached temp WAV.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public sealed class SoundEntryV2120
    {
        public string FilePath = "", SourceFile = "", Name = "", Format = "";
        public int Index;                 // 1-based vgmstream subsong (-s N); 0 = whole file
        public int ContainerCount;
        public long Bytes;
        public double DurationSec = -1;   // < 0 = unknown until decoded
        public bool Empty;                // zero-length dummy slot
        public bool Playable = true;
        public bool Silent;               // learned after decoding

        public bool IsTiny { get { return DurationSec >= 0 && DurationSec < 0.15; } }
        // Entries autoplay should skip: empty slots, silent audio, 20 ms placeholder blips.
        public bool IsSkippable { get { return Empty || !Playable || Silent || IsTiny; } }
        public bool IsMusic { get { return SoundBankV2120.IsMusicPath(FilePath) || (DurationSec > 30 && (Format == "OPUS" || Format == "lopus" || Format == "bfstm")); } }

        public string DurationText
        {
            get
            {
                if (Empty) return "empty";
                if (DurationSec < 0) return "-";
                if (DurationSec < 60) return DurationSec.ToString("0.00", CultureInfo.InvariantCulture) + " s";
                int s = (int)Math.Round(DurationSec);
                return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
            }
        }
        public string IndexText { get { return Index > 0 ? Index.ToString(CultureInfo.InvariantCulture) : "-"; } }
        public string Key { get { return FilePath.ToLowerInvariant() + "#" + Index; } }
    }

    public sealed class SoundFileGroupV2120
    {
        public string FilePath = "", FileName = "", RelPath = "", Companion = "";
        public List<SoundEntryV2120> Entries = new List<SoundEntryV2120>();
    }

    public static class SoundBankV2120
    {
        public static readonly string[] Exts = { ".nus3audio", ".patch3audio", ".nus3bank", ".wav", ".mp3", ".ogg", ".lopus", ".bfstm", ".bwav", ".idsp", ".brstm", ".bcstm" };

        static readonly object gate = new object();
        static readonly Dictionary<string, List<SoundEntryV2120>> cache = new Dictionary<string, List<SoundEntryV2120>>(StringComparer.OrdinalIgnoreCase);

        public static void ClearCache() { lock (gate) cache.Clear(); }

        public static string ExtOf(string p) { try { return (Path.GetExtension(p ?? "") ?? "").ToLowerInvariant(); } catch { return ""; } }
        public static bool IsAudio(string p) { return Array.IndexOf(Exts, ExtOf(p)) >= 0; }
        public static bool IsNative(string p) { string e = ExtOf(p); return e == ".wav" || e == ".mp3"; }
        public static bool IsMusicPath(string p)
        {
            string l = (p ?? "").Replace('\\', '/').ToLowerInvariant();
            return l.Contains("/bgm/") || SoundFileActionsV2121.BaseName(l).StartsWith("bgm_", StringComparison.Ordinal);
        }

        public static string CountLabel(int files, int sounds)
        {
            return files + (files == 1 ? " file" : " files") + " \u00B7 " + sounds + (sounds == 1 ? " sound" : " sounds");
        }

        // Every audio file in the mod, grouped. A .nus3bank next to a same-named .nus3audio is a metadata companion.
        public static List<SoundFileGroupV2120> ForMod(string modDir)
        {
            var groups = new List<SoundFileGroupV2120>();
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return groups;
                string baseDir = modDir.TrimEnd('\\', '/');
                var files = Directory.GetFiles(baseDir, "*", SearchOption.AllDirectories).Where(IsAudio).ToList();
                var set = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
                foreach (string f in files.OrderBy(Rank).ThenBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    string ext = ExtOf(f);
                    var g = new SoundFileGroupV2120 { FilePath = f, FileName = Path.GetFileName(f), RelPath = f.Substring(Math.Min(f.Length, baseDir.Length)).TrimStart('\\', '/').Replace('\\', '/') };
                    if (ext == ".nus3bank")
                    {
                        if (SoundFileActionsV2121.CompanionData(set, f).Length > 0) continue;   // v2.1.21: pairs disabled files too
                    }
                    else if (ext == ".nus3audio")
                    {
                        string bank = SoundFileActionsV2121.CompanionBank(set, f);
                        if (bank.Length > 0) g.Companion = Path.GetFileName(bank);
                    }
                    g.Entries = ForFile(f);
                    groups.Add(g);
                }
            }
            catch { }
            return groups;
        }

        static int Rank(string f)
        {
            string l = f.Replace('\\', '/').ToLowerInvariant();
            if (IsMusicPath(f)) return 0;
            if (l.Contains("fighter_voice") || SoundFileActionsV2121.BaseName(l).StartsWith("vc_", StringComparison.Ordinal)) return 1;
            return 2;
        }

        public static int SoundCount(IEnumerable<SoundFileGroupV2120> groups)
        {
            return groups.Sum(g => g.Entries.Count(e => e.Playable && !e.Empty));
        }

        public static string LabelFor(List<SoundFileGroupV2120> groups)
        {
            return CountLabel(groups.Count, SoundCount(groups));
        }

        public static List<SoundEntryV2120> ForFile(string path)
        {
            var list = new List<SoundEntryV2120>();
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists) return list;
                string key = fi.FullName + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                lock (gate) { List<SoundEntryV2120> hit; if (cache.TryGetValue(key, out hit)) return hit; }
                string ext = ExtOf(path);
                if (ext == ".nus3audio" || ext == ".patch3audio") list = ParseNus3(path) ?? new List<SoundEntryV2120>();
                if (list.Count == 0)
                {
                    var e = new SoundEntryV2120 { FilePath = path, SourceFile = fi.Name, Name = Path.GetFileNameWithoutExtension(SoundFileActionsV2121.BaseName(path)), Format = ext.TrimStart('.'), Bytes = fi.Length, Playable = ext != ".nus3bank" };
                    if (ext == ".wav") { try { e.DurationSec = WavDuration(path); } catch { } }
                    list.Add(e);
                }
                lock (gate) { if (cache.Count > 4000) cache.Clear(); cache[key] = list; }
            }
            catch { }
            return list;
        }

        static uint U32LE(byte[] b, long o) { return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)); }
        static uint U32BE(byte[] b, long o) { return (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]); }
        static string Id(byte[] b, long o) { return Encoding.ASCII.GetString(b, (int)o, 4); }
        static byte[] ReadAt(Stream s, long o, int n)
        {
            var b = new byte[n];
            s.Seek(o, SeekOrigin.Begin);
            int got = 0;
            while (got < n) { int r = s.Read(b, got, n - got); if (r <= 0) break; got += r; }
            if (got < n) Array.Resize(ref b, got);
            return b;
        }

        public static List<SoundEntryV2120> ParseNus3(string path) { return ParseNus3(path, true); }

        static readonly Dictionary<string, int> quick = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Fast count for cards: only the container table, no per-entry header reads.
        public static int QuickCount(string path)
        {
            string ext = ExtOf(path);
            if (ext == ".nus3bank") return 0;
            if (ext != ".nus3audio" && ext != ".patch3audio") return 1;
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists) return 0;
                string key = fi.FullName + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                lock (gate) { int hit; if (quick.TryGetValue(key, out hit)) return hit; }
                var l = ParseNus3(path, false);
                int n = (l == null || l.Count == 0) ? 1 : l.Count(e => !e.Empty);
                lock (gate) { if (quick.Count > 8000) quick.Clear(); quick[key] = n; }
                return n;
            }
            catch { return 1; }
        }

        public static string QuickLabel(string modDir)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                int files = 0, sounds = 0, banks = 0;
                foreach (string f in Directory.GetFiles(modDir, "*", SearchOption.AllDirectories))
                {
                    if (!IsAudio(f)) continue;
                    if (ExtOf(f) == ".nus3bank") { banks++; continue; }
                    files++; sounds += QuickCount(f);
                }
                if (files == 0) return banks > 0 ? CountLabel(banks, 0) : "";
                return CountLabel(files, sounds);
            }
            catch { return ""; }
        }

        static List<SoundEntryV2120> ParseNus3(string path, bool details)
        {
            var list = new List<SoundEntryV2120>();
            try
            {
                using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = s.Length;
                    var h = ReadAt(s, 0, 12);
                    if (h.Length < 12 || Id(h, 0) != "NUS3" || Id(h, 8) != "AUDI") return null;
                    long pos = 12, dataStart = len;
                    long nmof = -1, adof = -1, nmofLen = 0, adofLen = 0;
                    int count = 0, guard = 0;
                    while (pos + 8 <= len && guard++ < 64)
                    {
                        var c = ReadAt(s, pos, 12);
                        if (c.Length < 8) break;
                        string id = Id(c, 0);
                        long size = U32LE(c, 4);
                        if (pos + 8 + size > len) break;
                        if (id == "PACK") { dataStart = pos; break; }
                        if (id == "INDX" && c.Length >= 12) count = (int)Math.Min(U32LE(c, 8), 20000u);
                        else if (id == "NMOF") { nmof = pos + 8; nmofLen = size; }
                        else if (id == "ADOF") { adof = pos + 8; adofLen = size; }
                        pos += 8 + size;
                    }
                    if (count <= 0 || adof < 0 || dataStart > 16 * 1024 * 1024) return null;
                    count = (int)Math.Min(count, adofLen / 8);
                    var table = ReadAt(s, 0, (int)dataStart);
                    string src = Path.GetFileName(path);
                    var probedV2121 = new Dictionary<long, SoundEntryV2120>();   // v2.1.21: muted banks often share one clip
                    for (int i = 0; i < count; i++)
                    {
                        long off = U32LE(table, adof + i * 8L), sz = U32LE(table, adof + i * 8L + 4);
                        var e = new SoundEntryV2120 { FilePath = path, SourceFile = src, Index = i + 1, ContainerCount = count, Bytes = sz, Format = "nus3audio" };
                        e.Empty = sz == 0 || off + sz > len;
                        if (e.Empty) { e.DurationSec = 0; e.Format = "empty"; }
                        if (details)
                        {
                            string name = "";
                            if (nmof >= 0 && (i + 1) * 4L <= nmofLen)
                            {
                                long no = U32LE(table, nmof + i * 4L);
                                if (no > 0 && no < table.Length)
                                {
                                    int end = (int)no;
                                    while (end < table.Length && table[end] != 0 && end - no < 256) end++;
                                    name = Encoding.UTF8.GetString(table, (int)no, (int)(end - no)).Trim();
                                }
                            }
                            e.Name = name.Length > 0 ? name : Path.GetFileNameWithoutExtension(SoundFileActionsV2121.BaseName(path)) + " #" + (i + 1);
                            if (!e.Empty)
                            {
                                SoundEntryV2120 sameV2121;
                                if (probedV2121.TryGetValue(off, out sameV2121) && sameV2121.Bytes == sz) { e.Format = sameV2121.Format; e.DurationSec = sameV2121.DurationSec; e.Silent = sameV2121.Silent; }
                                else { ReadCodec(s, off, sz, e); probedV2121[off] = e; }
                            }
                        }
                        list.Add(e);
                    }
                }
            }
            catch { return null; }
            return list;
        }

        static void ReadCodec(Stream s, long off, long sz, SoundEntryV2120 e)
        {
            var h = ReadAt(s, off, (int)Math.Min(sz, 64));
            if (h.Length < 4) return;
            string id = Id(h, 0);
            if (id == "IDSP" && h.Length >= 20)
            {
                e.Format = "IDSP";
                uint rate = U32BE(h, 12), samples = U32BE(h, 16);
                if (rate > 0) e.DurationSec = samples / (double)rate;
                if (h.Length >= 0x30 && U32BE(h, 0x28) > 0 && SoundMuteV2121.ShouldProbe(sz)) e.Silent = SoundMuteV2121.IsSilentIdsp(ReadAt(s, off, (int)sz));   // v2.1.21
            }
            else if (id == "OPUS" && h.Length >= 12)
            {
                e.Format = "OPUS";
                uint samples = U32BE(h, 8);
                if (samples > 0) e.DurationSec = samples / 48000.0;
            }
            else if (id == "RIFF") { e.Format = "WAV"; try { e.DurationSec = WavDuration(s, off, sz); } catch { } }
            else if (id == "BNSF") e.Format = "BNSF";
        }

        public static double WavDuration(string path)
        {
            using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return WavDuration(s, 0, s.Length);
        }

        static double WavDuration(Stream s, long start, long size)
        {
            var h = ReadAt(s, start, 12);
            if (h.Length < 12 || Id(h, 0) != "RIFF" || Id(h, 8) != "WAVE") return -1;
            long pos = 12; uint byteRate = 0; int guard = 0;
            while (pos + 8 <= size && guard++ < 32)
            {
                var c = ReadAt(s, start + pos, 24);
                if (c.Length < 8) break;
                string id = Id(c, 0); long n = U32LE(c, 4);
                if (id == "fmt " && c.Length >= 20) byteRate = U32LE(c, 16);
                else if (id == "data") return byteRate > 0 ? Math.Min(n, size - pos - 8) / (double)byteRate : -1;
                pos += 8 + n + (n & 1);
            }
            return -1;
        }

        // True when a PCM16 WAV holds (near) silence.
        public static bool IsSilentWav(string path)
        {
            try
            {
                using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long pos = 12; int fmt = 0, bits = 0, guard = 0;
                    while (pos + 8 <= s.Length && guard++ < 32)
                    {
                        var c = ReadAt(s, pos, 24);
                        if (c.Length < 8) return false;
                        string id = Id(c, 0); long n = U32LE(c, 4);
                        if (id == "fmt " && c.Length >= 24) { fmt = c[8] | (c[9] << 8); bits = c[22] | (c[23] << 8); }
                        else if (id == "data")
                        {
                            if ((fmt != 1 && fmt != 0xFFFE) || bits != 16) return false;
                            var d = ReadAt(s, pos + 8, (int)Math.Min(n, 4 * 1024 * 1024));
                            for (int i = 0; i + 1 < d.Length; i += 2)
                            {
                                int v = (short)(d[i] | (d[i + 1] << 8));
                                if (v > 24 || v < -24) return false;
                            }
                            return true;
                        }
                        pos += 8 + n + (n & 1);
                    }
                }
            }
            catch { }
            return false;
        }

        // Candidate order for autoplay: skips empty / silent / tiny placeholders and prefers a clearly audible clip.
        public static List<SoundEntryV2120> AutoplayCandidates(IList<SoundEntryV2120> entries, string preferFile, int max)
        {
            var pool = entries.Where(e => e.Playable && !e.Empty).ToList();
            if (pool.Any(e => SoundFileActionsV2121.IsDisabled(e.FilePath))) pool = pool.OrderBy(e => SoundFileActionsV2121.IsDisabled(e.FilePath) ? 1 : 0).ToList();
            var src = pool;
            if (!string.IsNullOrEmpty(preferFile))
            {
                var only = pool.Where(e => string.Equals(e.FilePath, preferFile, StringComparison.OrdinalIgnoreCase)).ToList();
                if (only.Count > 0) src = only.Concat(pool.Where(e => !only.Contains(e))).ToList();
            }
            var firstFile = src.Count > 0 ? src[0].FilePath : "";
            var head = src.Where(e => e.FilePath == firstFile).ToList();
            var rest = src.Where(e => e.FilePath != firstFile).ToList();
            var ordered = new List<SoundEntryV2120>();
            foreach (var part in new[] { head, rest })
            {
                var usable = part.Where(e => !e.IsSkippable).ToList();
                ordered.AddRange(usable.Where(e => e.DurationSec < 0 || e.DurationSec >= 0.6));
                ordered.AddRange(usable.Where(e => e.DurationSec >= 0 && e.DurationSec < 0.6).OrderByDescending(e => e.DurationSec));
                ordered.AddRange(part.Where(e => e.IsSkippable && !e.Silent).OrderByDescending(e => e.DurationSec));
            }
            return ordered.Take(max).ToList();
        }

        public static string DecodeArgs(SoundEntryV2120 e, string wav)
        {
            string sub = e.Index > 0 ? " -s " + e.Index.ToString(CultureInfo.InvariantCulture) : "";
            string loop = e.IsMusic ? "-l 1 -f 3" : "-i";   // sound effects and voice lines play through once, in full
            return loop + sub + " -o \"" + wav + "\" \"" + e.FilePath + "\"";
        }

        // Entries for multi-subsong containers other than nus3audio, from "vgmstream-cli -I -m -S 0".
        public static List<SoundEntryV2120> ParseVgmJson(string path, string json)
        {
            var list = new List<SoundEntryV2120>();
            int n = 0;
            foreach (string line in (json ?? "").Split('\n'))
            {
                var ms = Regex.Match(line, "\"sampleRate\"\\s*:\\s*(\\d+)");
                var mn = Regex.Match(line, "\"numberOfSamples\"\\s*:\\s*(\\d+)");
                if (!ms.Success || !mn.Success) continue;
                n++;
                double rate = double.Parse(ms.Groups[1].Value, CultureInfo.InvariantCulture), smp = double.Parse(mn.Groups[1].Value, CultureInfo.InvariantCulture);
                var mt = Regex.Match(line, "\"total\"\\s*:\\s*(\\d+)");
                var mi = Regex.Match(line, "\"index\"\\s*:\\s*(\\d+)");
                var mname = Regex.Match(line, "\"name\"\\s*:\\s*\"([^\"]*)\"");
                var me = Regex.Match(line, "\"encoding\"\\s*:\\s*\"([^\"]*)\"");
                int total = mt.Success ? int.Parse(mt.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
                int idx = mi.Success ? int.Parse(mi.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
                if (idx <= 0) idx = n;
                list.Add(new SoundEntryV2120
                {
                    FilePath = path, SourceFile = Path.GetFileName(path), Index = total > 1 ? idx : 0, ContainerCount = total,
                    Name = mname.Success && mname.Groups[1].Value.Length > 0 ? mname.Groups[1].Value : Path.GetFileNameWithoutExtension(path) + (total > 1 ? " #" + idx : ""),
                    Format = ExtOf(path).TrimStart('.'), DurationSec = rate > 0 ? smp / rate : -1, Silent = me.Success && me.Groups[1].Value == "Silence"
                });
            }
            return list;
        }

        // Builds a valid synthetic NUS3/AUDI container (IDSP headers + filler) for self-tests.
        public static byte[] SyntheticNus3(string[] names, double[] seconds) { return SyntheticNus3(names, seconds, null); }
        public static byte[] SyntheticNus3(string[] names, double[] seconds, byte[][] clips)
        {
            int n = names.Length;
            Func<string, byte[], byte[]> chunk = (id, d) =>
            {
                var o = new MemoryStream();
                o.Write(Encoding.ASCII.GetBytes(id), 0, 4); o.Write(BitConverter.GetBytes(d.Length), 0, 4); o.Write(d, 0, d.Length);
                return o.ToArray();
            };
            var namesBuf = new MemoryStream(); var rel = new int[n];
            for (int i = 0; i < n; i++) { rel[i] = (int)namesBuf.Length; var b = Encoding.ASCII.GetBytes(names[i] + "\0"); namesBuf.Write(b, 0, b.Length); }
            int hdr = 12 + 12 + 8 + n * 4 + 8 + n * 4 + 8 + n * 8 + 8;
            int pack = hdr + (int)namesBuf.Length + 8;
            var nm = new MemoryStream(); var ad = new MemoryStream(); var pk = new MemoryStream();
            Func<int, byte[]> be = v => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
            for (int i = 0; i < n; i++)
            {
                nm.Write(BitConverter.GetBytes(hdr + rel[i]), 0, 4);
                if (seconds[i] <= 0) { ad.Write(new byte[8], 0, 8); continue; }
                if (clips != null) { ad.Write(BitConverter.GetBytes(pack + (int)pk.Length), 0, 4); ad.Write(BitConverter.GetBytes(clips[i].Length), 0, 4); pk.Write(clips[i], 0, clips[i].Length); continue; }
                ad.Write(BitConverter.GetBytes(pack + (int)pk.Length), 0, 4); ad.Write(BitConverter.GetBytes(64), 0, 4);
                pk.Write(Encoding.ASCII.GetBytes("IDSP"), 0, 4); pk.Write(be(0), 0, 4); pk.Write(be(1), 0, 4); pk.Write(be(24000), 0, 4); pk.Write(be((int)(seconds[i] * 24000)), 0, 4); pk.Write(new byte[44], 0, 44);
            }
            var all = new MemoryStream();
            all.Write(Encoding.ASCII.GetBytes("AUDI"), 0, 4);
            foreach (var c in new[] { chunk("INDX", BitConverter.GetBytes(n)), chunk("TNID", new byte[n * 4]), chunk("NMOF", nm.ToArray()), chunk("ADOF", ad.ToArray()), chunk("TNNM", namesBuf.ToArray()), chunk("PACK", pk.ToArray()) }) all.Write(c, 0, c.Length);
            return chunk("NUS3", all.ToArray());
        }
    }

    // Decodes entries into a private temp folder and deletes it on close. Mod files are only ever read.
    public sealed class SoundDecodeCacheV2120 : IDisposable
    {
        public static Func<SoundEntryV2120, string, bool> DecodeHookForTest;
        public static Func<string> ExePathProvider = delegate { return ""; };

        public readonly string Dir = Path.Combine(Path.GetTempPath(), "sua_sounds_" + Guid.NewGuid().ToString("N"));
        readonly object gate = new object();
        readonly Dictionary<string, string> done = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int seq;
        volatile bool disposed;

        public int DecodeRuns;

        public static bool Available { get { return DecodeHookForTest != null || ExePathProvider().Length > 0; } }

        public string Get(SoundEntryV2120 e, out string error)
        {
            error = "";
            if (e == null) { error = "No sound selected."; return ""; }
            if (e.Empty) { error = e.Name + " is an empty slot in " + e.SourceFile + " (it contains no audio)."; return ""; }
            if (!e.Playable) { error = e.SourceFile + " is a sound bank with no audio data of its own (the matching .nus3audio is missing)."; return ""; }
            lock (gate)
            {
                string hit;
                if (done.TryGetValue(e.Key, out hit) && File.Exists(hit)) return hit;
            }
            if (disposed) { error = "Closed."; return ""; }
            try
            {
                Directory.CreateDirectory(Dir);
                string ext = SoundBankV2120.ExtOf(e.FilePath);
                bool native = SoundBankV2120.IsNative(e.FilePath) && DecodeHookForTest == null;
                string outp = Path.Combine(Dir, System.Threading.Interlocked.Increment(ref seq).ToString(CultureInfo.InvariantCulture) + (native ? ext : ".wav"));
                System.Threading.Interlocked.Increment(ref DecodeRuns);
                if (DecodeHookForTest != null) { if (!DecodeHookForTest(e, outp)) error = e.Name + " could not be decoded."; }
                else if (native) { File.Copy(e.FilePath, outp, true); File.SetAttributes(outp, FileAttributes.Normal); }
                else RunDecode(e, outp, out error);
                if (error.Length == 0 && (!File.Exists(outp) || new FileInfo(outp).Length <= 44)) error = e.Name + " could not be decoded (no audio produced).";
                if (error.Length > 0) { try { File.Delete(outp); } catch { } return ""; }
                if (disposed) { Cleanup(); error = "Closed."; return ""; }
                if (outp.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    try { double d = SoundBankV2120.WavDuration(outp); if (d >= 0 && e.DurationSec < 0) e.DurationSec = d; } catch { }
                    e.Silent = SoundBankV2120.IsSilentWav(outp);
                }
                lock (gate)
                {
                    done[e.Key] = outp;
                    try
                    {
                        long total = done.Values.Sum(p => new FileInfo(p).Length);
                        foreach (var k in done.Keys.Where(k => k != e.Key).ToList())
                        {
                            if (total < 400L * 1024 * 1024) break;
                            total -= new FileInfo(done[k]).Length; File.Delete(done[k]); done.Remove(k);
                        }
                    }
                    catch { }
                }
                return outp;
            }
            catch (Exception ex) { error = e.Name + " could not be decoded: " + ex.Message; return ""; }
        }

        // Best entry to start with: decodes candidates until one is audible.
        public SoundEntryV2120 Pick(IList<SoundEntryV2120> entries, string preferFile, out string wav, out string error)
        {
            wav = ""; error = "";
            SoundEntryV2120 fallback = null; string fbWav = "";
            string firstErr = "";
            foreach (var c in SoundBankV2120.AutoplayCandidates(entries, preferFile, 8))
            {
                string err; string w = Get(c, out err);
                if (w.Length == 0) { if (firstErr.Length == 0) firstErr = err; if (disposed) break; continue; }
                if (!c.Silent) { wav = w; return c; }
                if (fallback == null) { fallback = c; fbWav = w; }
            }
            if (fallback != null) { wav = fbWav; return fallback; }
            if (firstErr.Length == 0 && SoundMuteV2121.AllMuted(entries)) firstErr = SoundMuteV2121.Explain(entries.Count(x => x.Silent && !x.Empty && x.Playable));
            error = firstErr;
            return null;
        }

        static void RunDecode(SoundEntryV2120 e, string outp, out string error)
        {
            error = "";
            string exe = ExePathProvider();
            if (exe.Length == 0) { error = "Cannot play " + e.Name + ": vgmstream-cli is not installed (needed to decode " + SoundBankV2120.ExtOf(e.FilePath) + ")."; return; }
            string stdout, stderr;
            Run(exe, SoundBankV2120.DecodeArgs(e, outp), out stdout, out stderr);
            if (!File.Exists(outp))
            {
                string why = (stderr ?? "").Trim();
                if (why.Length > 160) why = why.Substring(0, 160);
                error = e.Name + " could not be decoded" + (why.Length > 0 ? ": " + why : ".");
            }
        }

        public static List<SoundEntryV2120> ProbeSubsongs(string path)
        {
            string exe = ExePathProvider();
            if (exe.Length == 0) return new List<SoundEntryV2120>();
            string o, err;
            Run(exe, "-I -m \"" + path + "\"", out o, out err);
            var one = SoundBankV2120.ParseVgmJson(path, o);
            if (one.Count == 1 && one[0].ContainerCount > 1)
            {
                Run(exe, "-I -m -s 1 -S 0 \"" + path + "\"", out o, out err);
                var many = SoundBankV2120.ParseVgmJson(path, o);
                if (many.Count > 1) return many;
            }
            return one;
        }

        static void Run(string exe, string args, out string stdout, out string stderr)
        {
            stdout = ""; stderr = "";
            try
            {
                var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(exe) };
                using (var p = new Process { StartInfo = psi })
                {
                    var so = new StringBuilder(); var se = new StringBuilder();
                    p.OutputDataReceived += (s, a) => { if (a.Data != null) lock (so) so.AppendLine(a.Data); };
                    p.ErrorDataReceived += (s, a) => { if (a.Data != null) lock (se) se.AppendLine(a.Data); };
                    p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } stderr = "vgmstream-cli timed out."; return; }
                    p.WaitForExit();
                    lock (so) stdout = so.ToString();
                    lock (se) stderr = se.ToString();
                }
            }
            catch (Exception ex) { stderr = ex.Message; }
        }

        void Cleanup()
        {
            try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch { }
        }

        public void Dispose()
        {
            disposed = true;
            lock (gate) done.Clear();
            Cleanup();
            if (Directory.Exists(Dir))
            {
                // Media players release file handles asynchronously; retry shortly after.
                string d = Dir;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    for (int i = 0; i < 10 && Directory.Exists(d); i++) { System.Threading.Thread.Sleep(300); try { Directory.Delete(d, true); } catch { } }
                });
            }
        }

        // Removes leftovers from a previous session that ended abruptly.
        public static void SweepOld()
        {
            try
            {
                foreach (string d in Directory.GetDirectories(Path.GetTempPath(), "sua_sounds_*"))
                    if ((DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d)).TotalHours > 12) try { Directory.Delete(d, true); } catch { }
            }
            catch { }
        }
    }
}
