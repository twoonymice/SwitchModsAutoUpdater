// v2.2.2 (Eric): decode mp3 / ogg / flac (and any other format Windows can play) to PCM with the
// built-in Windows Media Foundation. No third-party binaries.
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace SwitchAutoUpdater
{
    public static class MediaFoundationDecodeV222
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MFMediaTypeS { public Guid major; public Guid sub; }

        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSourceReader
        {
            [PreserveSig] int GetStreamSelection(int stream, [MarshalAs(UnmanagedType.Bool)] out bool selected);
            [PreserveSig] int SetStreamSelection(int stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
            [PreserveSig] int GetNativeMediaType(int stream, int index, out IMFMediaType type);
            [PreserveSig] int GetCurrentMediaType(int stream, out IMFMediaType type);
            [PreserveSig] int SetCurrentMediaType(int stream, IntPtr reserved, IMFMediaType type);
            [PreserveSig] int SetCurrentPosition([In] ref Guid format, [In] ref PropVariant pos);
            [PreserveSig] int ReadSample(int stream, int flags, out int actualStream, out int streamFlags, out long timestamp, out IMFSample sample);
            [PreserveSig] int Flush(int stream);
            [PreserveSig] int GetServiceForStream(int stream, [In] ref Guid service, [In] ref Guid riid, out IntPtr obj);
            [PreserveSig] int GetPresentationAttribute(int stream, [In] ref Guid guid, out PropVariant value);
        }

        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaType
        {
            // IMFAttributes
            [PreserveSig] int GetItem([In] ref Guid k, IntPtr v);
            [PreserveSig] int GetItemType([In] ref Guid k, out int t);
            [PreserveSig] int CompareItem([In] ref Guid k, IntPtr v, [MarshalAs(UnmanagedType.Bool)] out bool r);
            [PreserveSig] int Compare(IntPtr o, int t, [MarshalAs(UnmanagedType.Bool)] out bool r);
            [PreserveSig] int GetUINT32([In] ref Guid k, out int v);
            [PreserveSig] int GetUINT64([In] ref Guid k, out long v);
            [PreserveSig] int GetDouble([In] ref Guid k, out double v);
            [PreserveSig] int GetGUID([In] ref Guid k, out Guid v);
            [PreserveSig] int GetStringLength([In] ref Guid k, out int l);
            [PreserveSig] int GetString([In] ref Guid k, IntPtr s, int size, out int l);
            [PreserveSig] int GetAllocatedString([In] ref Guid k, out IntPtr s, out int l);
            [PreserveSig] int GetBlobSize([In] ref Guid k, out int s);
            [PreserveSig] int GetBlob([In] ref Guid k, IntPtr b, int size, out int s);
            [PreserveSig] int GetAllocatedBlob([In] ref Guid k, out IntPtr b, out int s);
            [PreserveSig] int GetUnknown([In] ref Guid k, [In] ref Guid riid, out IntPtr o);
            [PreserveSig] int SetItem([In] ref Guid k, IntPtr v);
            [PreserveSig] int DeleteItem([In] ref Guid k);
            [PreserveSig] int DeleteAllItems();
            [PreserveSig] int SetUINT32([In] ref Guid k, int v);
            [PreserveSig] int SetUINT64([In] ref Guid k, long v);
            [PreserveSig] int SetDouble([In] ref Guid k, double v);
            [PreserveSig] int SetGUID([In] ref Guid k, [In] ref Guid v);
            [PreserveSig] int SetString([In] ref Guid k, [MarshalAs(UnmanagedType.LPWStr)] string v);
            [PreserveSig] int SetBlob([In] ref Guid k, IntPtr b, int size);
            [PreserveSig] int SetUnknown([In] ref Guid k, [MarshalAs(UnmanagedType.IUnknown)] object o);
            [PreserveSig] int LockStore();
            [PreserveSig] int UnlockStore();
            [PreserveSig] int GetCount(out int c);
            [PreserveSig] int GetItemByIndex(int i, out Guid k, IntPtr v);
            [PreserveSig] int CopyAllItems(IntPtr dest);
            // IMFMediaType
            [PreserveSig] int GetMajorType(out Guid g);
            [PreserveSig] int IsCompressedFormat([MarshalAs(UnmanagedType.Bool)] out bool c);
            [PreserveSig] int IsEqual(IMFMediaType o, out int flags);
            [PreserveSig] int GetRepresentation(Guid rep, out IntPtr p);
            [PreserveSig] int FreeRepresentation(Guid rep, IntPtr p);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSample
        {
            [PreserveSig] int GetItem([In] ref Guid k, IntPtr v);
            [PreserveSig] int GetItemType([In] ref Guid k, out int t);
            [PreserveSig] int CompareItem([In] ref Guid k, IntPtr v, [MarshalAs(UnmanagedType.Bool)] out bool r);
            [PreserveSig] int Compare(IntPtr o, int t, [MarshalAs(UnmanagedType.Bool)] out bool r);
            [PreserveSig] int GetUINT32([In] ref Guid k, out int v);
            [PreserveSig] int GetUINT64([In] ref Guid k, out long v);
            [PreserveSig] int GetDouble([In] ref Guid k, out double v);
            [PreserveSig] int GetGUID([In] ref Guid k, out Guid v);
            [PreserveSig] int GetStringLength([In] ref Guid k, out int l);
            [PreserveSig] int GetString([In] ref Guid k, IntPtr s, int size, out int l);
            [PreserveSig] int GetAllocatedString([In] ref Guid k, out IntPtr s, out int l);
            [PreserveSig] int GetBlobSize([In] ref Guid k, out int s);
            [PreserveSig] int GetBlob([In] ref Guid k, IntPtr b, int size, out int s);
            [PreserveSig] int GetAllocatedBlob([In] ref Guid k, out IntPtr b, out int s);
            [PreserveSig] int GetUnknown([In] ref Guid k, [In] ref Guid riid, out IntPtr o);
            [PreserveSig] int SetItem([In] ref Guid k, IntPtr v);
            [PreserveSig] int DeleteItem([In] ref Guid k);
            [PreserveSig] int DeleteAllItems();
            [PreserveSig] int SetUINT32([In] ref Guid k, int v);
            [PreserveSig] int SetUINT64([In] ref Guid k, long v);
            [PreserveSig] int SetDouble([In] ref Guid k, double v);
            [PreserveSig] int SetGUID([In] ref Guid k, [In] ref Guid v);
            [PreserveSig] int SetString([In] ref Guid k, [MarshalAs(UnmanagedType.LPWStr)] string v);
            [PreserveSig] int SetBlob([In] ref Guid k, IntPtr b, int size);
            [PreserveSig] int SetUnknown([In] ref Guid k, [MarshalAs(UnmanagedType.IUnknown)] object o);
            [PreserveSig] int LockStore();
            [PreserveSig] int UnlockStore();
            [PreserveSig] int GetCount(out int c);
            [PreserveSig] int GetItemByIndex(int i, out Guid k, IntPtr v);
            [PreserveSig] int CopyAllItems(IntPtr dest);
            // IMFSample
            [PreserveSig] int GetSampleFlags(out int f);
            [PreserveSig] int SetSampleFlags(int f);
            [PreserveSig] int GetSampleTime(out long t);
            [PreserveSig] int SetSampleTime(long t);
            [PreserveSig] int GetSampleDuration(out long d);
            [PreserveSig] int SetSampleDuration(long d);
            [PreserveSig] int GetBufferCount(out int c);
            [PreserveSig] int GetBufferByIndex(int i, out IMFMediaBuffer b);
            [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer b);
            [PreserveSig] int AddBuffer(IMFMediaBuffer b);
            [PreserveSig] int RemoveBufferByIndex(int i);
            [PreserveSig] int RemoveAllBuffers();
            [PreserveSig] int GetTotalLength(out int l);
            [PreserveSig] int CopyToBuffer(IMFMediaBuffer b);
        }

        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr p, out int maxLen, out int curLen);
            [PreserveSig] int Unlock();
            [PreserveSig] int GetCurrentLength(out int l);
            [PreserveSig] int SetCurrentLength(int l);
            [PreserveSig] int GetMaxLength(out int l);
        }

        [StructLayout(LayoutKind.Explicit)]
        struct PropVariant { [FieldOffset(0)] public short vt; [FieldOffset(8)] public long l; }

        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFShutdown();
        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFCreateMediaType(out IMFMediaType t);
        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr attrs, out IMFSourceReader reader);

        const int FirstAudioStream = unchecked((int)0xFFFFFFFD);
        const int AllStreams = unchecked((int)0xFFFFFFFE);
        const int EndOfStream = 0x2;
        static Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
        static Guid MFAudioFormat_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");
        static Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        static Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        static Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        static Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        static Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");

        // Decodes to 16-bit PCM. Returns null with error text when Windows cannot decode the file.
        public static PcmAudioV221 Decode(string path, out string error)
        {
            error = "";
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            bool started = false;
            IMFSourceReader reader = null;
            try
            {
                int hr = MFStartup(0x20070, 0);
                if (hr < 0) { error = "Windows Media Foundation is not available."; return null; }
                started = true;
                hr = MFCreateSourceReaderFromURL(Path.GetFullPath(path), IntPtr.Zero, out reader);
                if (hr < 0 || reader == null) { error = Unsupported(ext); return null; }
                reader.SetStreamSelection(AllStreams, false);
                reader.SetStreamSelection(FirstAudioStream, true);
                IMFMediaType pcm;
                MFCreateMediaType(out pcm);
                pcm.SetGUID(ref MF_MT_MAJOR_TYPE, ref MFMediaType_Audio);
                pcm.SetGUID(ref MF_MT_SUBTYPE, ref MFAudioFormat_PCM);
                pcm.SetUINT32(ref MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                hr = reader.SetCurrentMediaType(FirstAudioStream, IntPtr.Zero, pcm);
                if (hr < 0) { error = Unsupported(ext); return null; }
                IMFMediaType cur;
                reader.GetCurrentMediaType(FirstAudioStream, out cur);
                int ch, rate;
                cur.GetUINT32(ref MF_MT_AUDIO_NUM_CHANNELS, out ch);
                cur.GetUINT32(ref MF_MT_AUDIO_SAMPLES_PER_SECOND, out rate);
                var ms = new MemoryStream();
                while (true)
                {
                    int actual, flags; long ts; IMFSample sample;
                    hr = reader.ReadSample(FirstAudioStream, 0, out actual, out flags, out ts, out sample);
                    if (hr < 0) { error = "Windows could not decode this " + ext.TrimStart('.').ToUpperInvariant() + " file."; return null; }
                    if (sample != null)
                    {
                        IMFMediaBuffer buf;
                        sample.ConvertToContiguousBuffer(out buf);
                        IntPtr p; int max, len;
                        buf.Lock(out p, out max, out len);
                        var b = new byte[len];
                        Marshal.Copy(p, b, 0, len);
                        buf.Unlock();
                        ms.Write(b, 0, len);
                        Marshal.ReleaseComObject(buf);
                        Marshal.ReleaseComObject(sample);
                    }
                    if ((flags & EndOfStream) != 0) break;
                }
                byte[] data = ms.ToArray();
                if (ch < 1) ch = 1;
                var samples = new short[data.Length / 2];
                Buffer.BlockCopy(data, 0, samples, 0, samples.Length * 2);
                if (ch > 2)
                {
                    // downmix to stereo
                    int frames = samples.Length / ch;
                    var st = new short[frames * 2];
                    for (int i = 0; i < frames; i++) { st[i * 2] = samples[i * ch]; st[i * 2 + 1] = samples[i * ch + 1]; }
                    samples = st; ch = 2;
                }
                if (samples.Length == 0) { error = "The " + ext.TrimStart('.').ToUpperInvariant() + " file contains no audio."; return null; }
                return new PcmAudioV221 { Channels = ch, SampleRate = rate > 0 ? rate : 48000, Samples = samples };
            }
            catch (DllNotFoundException) { error = "Windows Media Foundation is not available on this PC."; return null; }
            catch (Exception ex) { error = "Could not decode this file: " + ex.Message; return null; }
            finally
            {
                try { if (reader != null) Marshal.ReleaseComObject(reader); } catch { }
                try { if (started) MFShutdown(); } catch { }
            }
        }

        static string Unsupported(string ext)
        {
            string f = ext.TrimStart('.').ToUpperInvariant();
            if (ext == ".ogg") return "Windows could not decode this OGG file. Windows decodes OGG only when an OGG codec is installed; convert it to WAV, MP3 or FLAC instead.";
            return "Windows could not decode this " + f + " file. Convert it to WAV instead.";
        }
    }
}
