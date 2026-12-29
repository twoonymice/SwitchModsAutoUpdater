// v2.1.21 (Eric): per-file actions and "muted by mod" detection for the per-mod sound view.
// ARCropolis (src/fs/discover.rs, 3.x and 4.x) ignores any file whose name starts with '.' and any file sitting
// directly in a mod's root. Renaming "se_x.nus3audio" to ".se_x.nus3audio" therefore turns that one file off in
// game and is fully reversible; the extension is kept, so the file can still be previewed here. Patch files
// (.patch3audio) are collected before that check, so they cannot be turned off this way.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class SoundFileActionsV2121
    {
        static readonly string[] GameExts = { ".nus3audio", ".nus3bank", ".lopus", ".bfstm", ".bwav", ".brstm", ".bcstm" };

        static string NameOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            int i = path.LastIndexOfAny(new[] { '\\', '/' });
            return i >= 0 ? path.Substring(i + 1) : path;
        }

        static bool GameAudio(string path) { return Array.IndexOf(GameExts, SoundBankV2120.ExtOf(path)) >= 0; }

        public static bool IsDisabled(string path)
        {
            string n = NameOf(path);
            return n.Length > 1 && n[0] == '.' && !n.StartsWith("._", StringComparison.Ordinal) && !n.StartsWith("..", StringComparison.Ordinal) && GameAudio(n);
        }

        // File name without the disabling dot.
        public static string BaseName(string path)
        {
            string n = NameOf(path);
            return IsDisabled(n) ? n.Substring(1) : n;
        }

        static string Stem(string path) { return Path.GetFileNameWithoutExtension(BaseName(path)); }

        static string Rel(string modDir, string path)
        {
            try
            {
                string b = Path.GetFullPath(modDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                string f = Path.GetFullPath(path);
                return f.StartsWith(b, StringComparison.OrdinalIgnoreCase) ? f.Substring(b.Length) : "";
            }
            catch { return ""; }
        }

        // "" when the per-file toggle works; otherwise why only Delete is offered.
        public static string CannotToggleReason(string modDir, string path)
        {
            string ext = SoundBankV2120.ExtOf(path);
            if (ext == ".patch3audio") return "ARCropolis still loads .patch3audio patches with a leading dot, so this file can only be deleted (or disable the whole mod).";
            if (!GameAudio(path)) return ext + " is not a format the game loads from mods, so this file can only be deleted.";
            string rel = Rel(modDir, path);
            if (rel.Length == 0) return "This file is outside the mod folder.";
            if (rel.IndexOfAny(new[] { '\\', '/' }) < 0) return "ARCropolis ignores files in the top level of a mod folder already, so this file can only be deleted.";
            string n = NameOf(path);
            if (n[0] == '.' && !IsDisabled(n)) return "This file cannot be toggled.";
            return "";
        }

        // The file plus its paired .nus3bank metadata (same state).
        public static List<string> FilesOf(SoundFileGroupV2120 g)
        {
            var l = new List<string> { g.FilePath };
            if (!string.IsNullOrEmpty(g.Companion))
            {
                string c = Path.Combine(Path.GetDirectoryName(g.FilePath), g.Companion);
                if (File.Exists(c) && IsDisabled(c) == IsDisabled(g.FilePath)) l.Add(c);
            }
            return l;
        }

        static string Toggled(string path, bool disable)
        {
            string dir = Path.GetDirectoryName(path);
            return Path.Combine(dir, disable ? "." + BaseName(path) : BaseName(path));
        }

        // Returns an error, or "" on success.
        public static string SetDisabled(string modDir, SoundFileGroupV2120 g, bool disable, out string newPath)
        {
            newPath = "";
            if (g == null || !File.Exists(g.FilePath)) return "That file no longer exists.";
            string why = CannotToggleReason(modDir, g.FilePath);
            if (why.Length > 0) return why;
            if (IsDisabled(g.FilePath) == disable) { newPath = g.FilePath; return ""; }
            var files = FilesOf(g);
            foreach (var f in files) if (File.Exists(Toggled(f, disable))) return NameOf(Toggled(f, disable)) + " already exists in that folder. Nothing was changed.";
            var moved = new List<string>();
            try
            {
                foreach (var f in files) { File.Move(f, Toggled(f, disable)); moved.Add(f); }
                foreach (var f in files) SoundChangeManifestV221.Record(modDir, disable ? "sound-disabled" : "sound-enabled", Rel(modDir, f).Replace('\\', '/'));   // v2.2.1
                newPath = Toggled(g.FilePath, disable);
                SoundBankV2120.ClearCache();
                return "";
            }
            catch (Exception ex)
            {
                foreach (var f in moved) { try { File.Move(Toggled(f, disable), f); } catch { } }
                return "Could not rename " + NameOf(g.FilePath) + ": " + ex.Message;
            }
        }

        public static string Delete(string modDir, SoundFileGroupV2120 g)
        {
            if (g == null || !File.Exists(g.FilePath)) return "That file no longer exists.";
            if (Rel(modDir, g.FilePath).Length == 0 || !SoundBankV2120.IsAudio(g.FilePath)) return "Refusing to delete a file that is not audio inside this mod.";
            try
            {
                foreach (var f in FilesOf(g)) { SoundEditV221.BackupOriginal(modDir, f); File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); SoundChangeManifestV221.Record(modDir, "sound-deleted", Rel(modDir, f).Replace('\\', '/')); }   // v2.2.1 backup + manifest
                SoundBankV2120.ClearCache();
                return "";
            }
            catch (Exception ex) { return "Could not delete " + NameOf(g.FilePath) + ": " + ex.Message; }
        }

        // Companion lookup that also pairs files while one naming state differs.
        public static string CompanionData(HashSet<string> set, string bank)
        {
            string dir = Path.GetDirectoryName(bank), stem = Stem(bank), pre = IsDisabled(bank) ? "." : "";
            foreach (var s in stem.StartsWith("temp_", StringComparison.OrdinalIgnoreCase) ? new[] { stem, stem.Substring(5) } : new[] { stem })
            {
                string c = Path.Combine(dir, pre + s + ".nus3audio");
                if (set.Contains(c)) return c;
            }
            return "";
        }

        public static string CompanionBank(HashSet<string> set, string data)
        {
            string dir = Path.GetDirectoryName(data), stem = Stem(data), pre = IsDisabled(data) ? "." : "";
            foreach (var s in new[] { stem, "temp_" + stem })
            {
                string c = Path.Combine(dir, pre + s + ".nus3bank");
                if (set.Contains(c)) return c;
            }
            return "";
        }
    }

    // Finds silent DSP-ADPCM clips by decoding them directly, so muted entries are labeled before playback.
    public static class SoundMuteV2121
    {
        public const string Tag = "(muted by mod)";
        const int MaxProbeBytes = 256 * 1024;

        static int BE32(byte[] b, int o) { return (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]; }
        static int BE16(byte[] b, int o) { return (short)((b[o] << 8) | b[o + 1]); }

        public static bool ShouldProbe(long size) { return size >= 0xA8 && size <= MaxProbeBytes; }

        // True only for a well-formed Namco IDSP clip whose every channel decodes to (near) silence.
        public static bool IsSilentIdsp(byte[] d)
        {
            try
            {
                if (d == null || d.Length < 0xA8 || Encoding.ASCII.GetString(d, 0, 4) != "IDSP") return false;
                int ch = BE32(d, 8), samples = BE32(d, 0x10), inter = BE32(d, 0x1c), hdr = BE32(d, 0x20), spacing = BE32(d, 0x24), data = BE32(d, 0x28);
                if (ch < 1 || ch > 8 || samples <= 0 || inter < 8 || inter > 0x10000 || (inter & 7) != 0) return false;
                if (hdr < 0x30 || spacing < 0x60 || spacing > 0x1000 || data < hdr + spacing * ch || data >= d.Length) return false;
                long frames = ((long)samples + 13) / 14;
                if (frames * 8 * ch > (long)(d.Length - data) + (long)inter * ch) return false;
                for (int c = 0; c < ch; c++)
                {
                    int h = hdr + spacing * c;
                    var co = new int[16];
                    for (int i = 0; i < 16; i++) co[i] = BE16(d, h + 0x1c + i * 2);
                    int h1 = 0, h2 = 0, done = 0;
                    for (long f = 0; f < frames; f++)
                    {
                        long off = f * 8;
                        long p = data + (off / inter) * inter * ch + (long)c * inter + off % inter;
                        if (p + 8 > d.Length) return false;
                        int head = d[p], scale = 1 << (head & 0xF), idx = (head >> 4) & 7;
                        int c1 = co[idx * 2], c2 = co[idx * 2 + 1];
                        for (int i = 0; i < 14 && done < samples; i++, done++)
                        {
                            int by = d[p + 1 + i / 2];
                            int nib = (i & 1) == 0 ? by >> 4 : by & 0xF;
                            if (nib >= 8) nib -= 16;
                            int v = (((nib * scale) << 11) + 1024 + c1 * h1 + c2 * h2) >> 11;
                            if (v > 24 || v < -24) return false;
                            h2 = h1; h1 = v;
                        }
                    }
                }
                return true;
            }
            catch { return false; }
        }

        public static bool AllMuted(IEnumerable<SoundEntryV2120> es)
        {
            int n = 0;
            foreach (var e in es)
            {
                if (e.Empty || !e.Playable) continue;
                if (!e.Silent) return false;
                n++;
            }
            return n > 0;
        }

        public static string Explain(int n)
        {
            return (n == 1 ? "The only sound here is" : "All " + n + " sounds here are") + " muted by the mod author: the file holds silence on purpose, so the game plays nothing for "
                + (n == 1 ? "it" : "them") + ". There is nothing to hear.";
        }

        // Tiny mono IDSP clip for self-tests: a 0.4 ms silent or an audible clip.
        public static byte[] SyntheticIdsp(bool silent)
        {
            var d = new byte[0xA0 + 0x10];
            Action<int, int> w = (o, v) => { d[o] = (byte)(v >> 24); d[o + 1] = (byte)(v >> 16); d[o + 2] = (byte)(v >> 8); d[o + 3] = (byte)v; };
            Encoding.ASCII.GetBytes("IDSP").CopyTo(d, 0);
            w(8, 1); w(0xC, 48000); w(0x10, 20); w(0x1c, 0x10); w(0x20, 0x40); w(0x24, 0x60); w(0x28, 0xA0); w(0x2c, 0x10);
            w(0x40, 20); w(0x44, 24); w(0x48, 48000); w(0x50, 2); w(0x54, 23); w(0x58, 2);
            d[0xA0] = (byte)(silent ? 0 : 0x0A); d[0xA8] = d[0xA0];
            for (int i = 1; i < 8; i++) { d[0xA0 + i] = 0x17; d[0xA8 + i] = 0x17; }
            if (silent) for (int i = 1; i < 8; i++) { d[0xA0 + i] = 0x12; d[0xA8 + i] = 0x1F; }
            return d;
        }
    }
}
