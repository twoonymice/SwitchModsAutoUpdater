// v2.2.3 (Eric): built-in OGG Vorbis decoding (NVorbis, MIT) and Opus encoding (Concentus, BSD-3-Clause).
// Both libraries and their support assemblies are embedded in the exe and loaded from memory.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace SwitchAutoUpdater
{
    public static class EmbeddedLibsV223
    {
        static readonly object gate = new object();
        static bool hooked;
        static readonly Dictionary<string, Assembly> loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        public static void Ensure()
        {
            lock (gate)
            {
                if (hooked) return;
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                hooked = true;
            }
        }

        static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            try
            {
                string name = new AssemblyName(args.Name).Name;
                lock (gate)
                {
                    Assembly a;
                    if (loaded.TryGetValue(name, out a)) return a;
                    string b64;
                    if (!EmbeddedLibDataV223.Data.TryGetValue(name + ".dll", out b64)) return null;
                    {
                        a = Assembly.Load(Convert.FromBase64String(b64));
                        loaded[name] = a;
                        return a;
                    }
                }
            }
            catch { return null; }
        }

        public static Assembly Load(string name)
        {
            Ensure();
            return Resolve(null, new ResolveEventArgs(name));
        }
    }

    public static class OggVorbisDecodeV223
    {
        // Decodes an OGG Vorbis file to 16-bit PCM with the embedded NVorbis library. Returns null with error on failure.
        public static PcmAudioV221 Decode(string path, out string error)
        {
            error = "";
            try
            {
                Assembly asm = EmbeddedLibsV223.Load("NVorbis");
                if (asm == null) { error = "The built-in OGG decoder could not be loaded."; return null; }
                Type t = asm.GetType("NVorbis.VorbisReader");
                object reader = Activator.CreateInstance(t, new object[] { path });
                try
                {
                    int ch = (int)t.GetProperty("Channels").GetValue(reader, null);
                    int rate = (int)t.GetProperty("SampleRate").GetValue(reader, null);
                    var read = t.GetMethod("ReadSamples", new[] { typeof(float[]), typeof(int), typeof(int) });
                    var all = new List<short>();
                    var buf = new float[4096 * Math.Max(1, ch)];
                    while (true)
                    {
                        int n = (int)read.Invoke(reader, new object[] { buf, 0, buf.Length });
                        if (n <= 0) break;
                        for (int i = 0; i < n; i++)
                        {
                            float v = buf[i] * 32767f;
                            all.Add((short)Math.Max(-32768, Math.Min(32767, (int)Math.Round(v))));
                        }
                    }
                    if (all.Count == 0) { error = "The OGG file contains no audio."; return null; }
                    if (ch > 2)
                    {
                        int frames = all.Count / ch;
                        var st = new List<short>(frames * 2);
                        for (int i = 0; i < frames; i++) { st.Add(all[i * ch]); st.Add(all[i * ch + 1]); }
                        all = st; ch = 2;
                    }
                    return new PcmAudioV221 { Channels = Math.Max(1, ch), SampleRate = rate > 0 ? rate : 44100, Samples = all.ToArray() };
                }
                finally { var d = reader as IDisposable; if (d != null) d.Dispose(); }
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                error = "This OGG file could not be decoded by the built-in OGG decoder (" + inner.Message + "). Convert it to WAV instead.";
                return null;
            }
        }
    }

    // Nintendo / Bandai Namco OPUS clip as stored inside nus3audio.
    public sealed class NamcoOpusInfoV223
    {
        public int Samples, Channels, SampleRate, LoopStart, LoopEnd, LoopFlag;
        public int HeaderOffset;
        public int FrameBytes;      // CBR frame size including the 8-byte packet header, 0 = VBR
        public int PreSkip;
        public bool Multistream;
        public int PacketSamples;   // samples per packet (48 kHz), 0 unknown
    }

    public static class OpusEditV223
    {
        static int BE32(byte[] d, int o) { return (d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3]; }
        static int LE32(byte[] d, int o) { return d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24); }
        static int LE16(byte[] d, int o) { return d[o] | (d[o + 1] << 8); }
        static void WBE32(byte[] d, int o, int v) { d[o] = (byte)(v >> 24); d[o + 1] = (byte)(v >> 16); d[o + 2] = (byte)(v >> 8); d[o + 3] = (byte)v; }
        static void WLE32(byte[] d, int o, int v) { d[o] = (byte)v; d[o + 1] = (byte)(v >> 8); d[o + 2] = (byte)(v >> 16); d[o + 3] = (byte)(v >> 24); }
        static void WLE16(byte[] d, int o, int v) { d[o] = (byte)v; d[o + 1] = (byte)(v >> 8); }

        public static NamcoOpusInfoV223 ReadInfo(byte[] c)
        {
            if (c == null || c.Length < 0x68 || c[0] != 'O' || c[1] != 'P' || c[2] != 'U' || c[3] != 'S') return null;
            var i = new NamcoOpusInfoV223();
            i.Samples = BE32(c, 0x08);
            i.Channels = BE32(c, 0x0C);
            i.SampleRate = BE32(c, 0x10);
            i.LoopStart = BE32(c, 0x14);
            i.LoopEnd = BE32(c, 0x18);
            i.LoopFlag = BE32(c, 0x1C);
            i.HeaderOffset = BE32(c, 0x20);
            int h = i.HeaderOffset;
            if (h < 0x28 || h + 0x28 > c.Length) return null;
            if (LE32(c, h) != unchecked((int)0x80000001)) return null;
            i.FrameBytes = LE16(c, h + 0x0A);
            i.PreSkip = LE16(c, h + 0x1C);
            i.Multistream = LE32(c, h + 0x20) == unchecked((int)0x80000005);
            int data = h + LE32(c, h + 0x10);
            if (data + 8 < c.Length)
            {
                int first = BE32(c, data + 8);
                if (first > 0 && data + 16 + first <= c.Length) i.PacketSamples = PacketSamples(c[data + 16], 1);
            }
            return i;
        }

        // Samples in one Opus packet at 48 kHz (RFC 6716 TOC byte).
        public static int PacketSamples(byte toc, int unused)
        {
            int config = toc >> 3;
            int perFrame;
            if (config < 12) { int[] t = { 480, 960, 1920, 2880 }; perFrame = t[config & 3]; }
            else if (config < 16) { perFrame = (config & 1) == 0 ? 480 : 960; }
            else { int[] t = { 120, 240, 480, 960 }; perFrame = t[config & 3]; }
            int code = toc & 3;
            int frames = code == 0 ? 1 : code == 3 ? 0 : 2;
            return perFrame * frames;
        }

        static short[] ToChannelsRate(PcmAudioV221 a, int channels)
        {
            short[] src = a.Samples;
            int sc = Math.Max(1, a.Channels);
            int frames = src.Length / sc;
            var conv = new short[frames * channels];
            for (int i = 0; i < frames; i++)
            {
                if (channels == 1) conv[i] = sc == 1 ? src[i] : (short)((src[i * sc] + src[i * sc + 1]) / 2);
                else if (sc == 1) { conv[i * 2] = src[i]; conv[i * 2 + 1] = src[i]; }
                else { conv[i * 2] = src[i * sc]; conv[i * 2 + 1] = src[i * sc + 1]; }
            }
            if (a.SampleRate == 48000) return conv;
            int outFrames = (int)((long)frames * 48000 / Math.Max(1, a.SampleRate));
            var rs = new short[outFrames * channels];
            for (int i = 0; i < outFrames; i++)
            {
                double pos = (double)i * a.SampleRate / 48000.0;
                int p0 = (int)pos, p1 = Math.Min(frames - 1, p0 + 1);
                double fr = pos - p0;
                for (int c = 0; c < channels; c++)
                    rs[i * channels + c] = (short)Math.Round(conv[p0 * channels + c] * (1 - fr) + conv[p1 * channels + c] * fr);
            }
            return rs;
        }

        // Encodes PCM into a Namco OPUS clip matching the original entry. Returns null and a reason when it cannot match.
        public static byte[] EncodeLike(byte[] original, PcmAudioV221 pcm, out string error)
        {
            error = "";
            var info = ReadInfo(original);
            if (info == null) { error = "This OPUS sound uses a header this version does not recognize. Nothing was changed."; return null; }
            if (info.Multistream || info.Channels < 1 || info.Channels > 2) { error = "This OPUS sound has " + info.Channels + " channels (multistream), which this version cannot encode. Nothing was changed."; return null; }
            int frame = info.PacketSamples;
            if (frame != 120 && frame != 240 && frame != 480 && frame != 960 && frame != 1920 && frame != 2880) frame = 960;
            try
            {
                Assembly asm = EmbeddedLibsV223.Load("Concentus");
                if (asm == null) { error = "The built-in Opus encoder could not be loaded. Nothing was changed."; return null; }
                Type te = asm.GetType("Concentus.Structs.OpusEncoder");
                Type ta = asm.GetType("Concentus.Enums.OpusApplication");
                object app = Enum.Parse(ta, "OPUS_APPLICATION_AUDIO");
                object enc = Activator.CreateInstance(te, new object[] { 48000, info.Channels, app });
                bool cbr = info.FrameBytes > 0;
                te.GetProperty("UseVBR").SetValue(enc, !cbr, null);
                te.GetProperty("Bitrate").SetValue(enc, info.Channels == 1 ? 64000 : 112000, null);
                var encode = te.GetMethod("Encode", new[] { typeof(short[]), typeof(int), typeof(int), typeof(byte[]), typeof(int), typeof(int) });
                var finalRange = te.GetProperty("FinalRange");
                int lookahead = (int)te.GetProperty("Lookahead").GetValue(enc, null);

                short[] audio = ToChannelsRate(pcm, info.Channels);
                int samples = audio.Length / info.Channels;
                // encoder delay: prepend lookahead silence so the pre-skip removes it
                int pre = lookahead;
                var input = new short[(pre + samples) * info.Channels];
                Array.Copy(audio, 0, input, pre * info.Channels, audio.Length);
                int total = pre + samples;
                int packets = (total + frame - 1) / frame;
                var body = new MemoryStream();
                var pkt = new byte[4000];
                var one = new short[frame * info.Channels];
                int fixedLen = -1;
                for (int p = 0; p < packets; p++)
                {
                    Array.Clear(one, 0, one.Length);
                    int avail = Math.Min(frame, total - p * frame);
                    Array.Copy(input, p * frame * info.Channels, one, 0, avail * info.Channels);
                    int n = (int)encode.Invoke(enc, new object[] { one, 0, frame, pkt, 0, pkt.Length });
                    if (n <= 0) { error = "The Opus encoder failed. Nothing was changed."; return null; }
                    uint range = (uint)finalRange.GetValue(enc, null);
                    byte[] hdr = new byte[8];
                    hdr[0] = (byte)(n >> 24); hdr[1] = (byte)(n >> 16); hdr[2] = (byte)(n >> 8); hdr[3] = (byte)n;
                    hdr[4] = (byte)(range >> 24); hdr[5] = (byte)(range >> 16); hdr[6] = (byte)(range >> 8); hdr[7] = (byte)range;
                    body.Write(hdr, 0, 8);
                    body.Write(pkt, 0, n);
                    if (cbr)
                    {
                        int want = info.FrameBytes - 8;
                        if (n != want) { error = "This OPUS sound uses fixed-size frames of " + info.FrameBytes + " bytes, which this version cannot match exactly. Nothing was changed."; return null; }
                        if (fixedLen < 0) fixedLen = want;
                    }
                }
                byte[] data = body.ToArray();
                int outSamples = samples;
                bool looping = info.LoopEnd > 0 && info.LoopFlag != 0 || info.LoopEnd > 0;
                if (looping && info.LoopEnd > outSamples + pre)
                {
                    // keep loop points only if the new sound is long enough
                    if (info.LoopEnd > outSamples) { error = "This OPUS sound loops up to sample " + info.LoopEnd + ", but the new audio is shorter (" + outSamples + " samples). Choose a longer sound. Nothing was changed."; return null; }
                }
                const int namco = 0x40, std = 0x28;
                var o = new byte[namco + std + data.Length];
                o[0] = (byte)'O'; o[1] = (byte)'P'; o[2] = (byte)'U'; o[3] = (byte)'S';
                WBE32(o, 0x08, outSamples);
                WBE32(o, 0x0C, info.Channels);
                WBE32(o, 0x10, info.SampleRate > 0 ? info.SampleRate : 48000);
                WBE32(o, 0x14, info.LoopStart);
                WBE32(o, 0x18, info.LoopEnd);
                WBE32(o, 0x1C, info.LoopFlag);
                WBE32(o, 0x20, namco);
                WBE32(o, 0x24, std + data.Length);
                int h = namco;
                WLE32(o, h, unchecked((int)0x80000001));
                WLE32(o, h + 4, 0x18);
                o[h + 8] = 0;
                o[h + 9] = (byte)info.Channels;
                WLE16(o, h + 0x0A, cbr ? info.FrameBytes : 0);
                WLE32(o, h + 0x0C, 48000);
                WLE32(o, h + 0x10, 0x20);
                WLE16(o, h + 0x1C, pre);
                WLE32(o, h + 0x20, unchecked((int)0x80000004));
                WLE32(o, h + 0x24, data.Length);
                Array.Copy(data, 0, o, namco + std, data.Length);
                return o;
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                error = "Could not encode Opus: " + inner.Message + ". Nothing was changed.";
                return null;
            }
        }

        // Decodes a Namco OPUS clip with Concentus (for verification). Returns interleaved PCM at 48 kHz, pre-skip removed.
        public static short[] Decode(byte[] c, out int channels)
        {
            channels = 0;
            var info = ReadInfo(c);
            if (info == null) return null;
            Assembly asm = EmbeddedLibsV223.Load("Concentus");
            Type td = asm.GetType("Concentus.Structs.OpusDecoder");
            object dec = Activator.CreateInstance(td, new object[] { 48000, info.Channels });
            var decode = td.GetMethod("Decode", new[] { typeof(byte[]), typeof(int), typeof(int), typeof(short[]), typeof(int), typeof(int), typeof(bool) });
            channels = info.Channels;
            int h = info.HeaderOffset;
            int pos = h + LE32(c, h + 0x10) + 8;
            var all = new List<short>();
            var pcm = new short[5760 * info.Channels];
            while (pos + 8 <= c.Length)
            {
                int n = BE32(c, pos);
                if (n <= 0 || pos + 8 + n > c.Length) break;
                var pkt = new byte[n];
                Array.Copy(c, pos + 8, pkt, 0, n);
                int got = (int)decode.Invoke(dec, new object[] { pkt, 0, n, pcm, 0, 5760, false });
                for (int i = 0; i < got * info.Channels; i++) all.Add(pcm[i]);
                pos += 8 + n;
            }
            int skip = Math.Min(all.Count, info.PreSkip * info.Channels);
            return all.GetRange(skip, all.Count - skip).ToArray();
        }
    }
}
