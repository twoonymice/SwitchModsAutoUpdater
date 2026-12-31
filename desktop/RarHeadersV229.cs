using System;
using System.IO;
using System.Collections.Generic;
using System.Text;

namespace SwitchAutoUpdater
{
    // v2.2.9: list a remote .rar (RAR4 and RAR5) by jumping from header to header with small HTTP Range reads.
    // Only the headers are read, never the packed data. Returns file name -> unpacked size.
    // Gives up (null) for encrypted headers, when the header chain is broken, or when the request cap is reached.
    public static class RarHeadersV229
    {
        public class EntryV2211
        {
            public string Name = "";
            public long Size = -1;
            public uint Crc32;
            public bool HasCrc;
            // v2.2.11: offsets for single-entry range reads (non-solid archives only)
            public long HeaderOffset = -1;
            public long HeaderEnd = -1;
            public long PackedSize = -1;
            public int Method = -1;
            public bool Solid;
            public bool Rar5;
            public long PrefixEnd = -1;   // end of signature + main header (bytes before the first file header block)
        }

        public const int MaxRequests = 200;
        public static int RequestsForTest;
        const int Chunk = 2048;

        class Reader
        {
            public string Url;
            public long Size;
            public int Requests;
            public byte[] Local;   // v2.2.18: whole archive already downloaded, read headers from memory
            public byte[] Buf;
            public long BufStart = -1;
            public byte[] Read(long pos, int len)
            {
                if (pos < 0 || pos >= Size) return null;
                if (Buf != null && pos >= BufStart && pos + len <= BufStart + Buf.Length)
                {
                    var b = new byte[len]; Array.Copy(Buf, pos - BufStart, b, 0, len); return b;
                }
                if (Local != null)
                {
                    if (pos + len > Local.Length) return null;
                    var lb = new byte[len]; Array.Copy(Local, pos, lb, 0, len); return lb;
                }
                if (Requests >= MaxRequests || DeepFileMatchV2211.BudgetExpired) return null;
                int want = (int)Math.Min(Math.Max(len, Chunk), Size - pos);
                Requests++; RequestsForTest++;
                long total;
                var got = SkinIndexV228.GetRange(Url, pos, want, out total);
                if (got == null || got.Length < len) return null;
                Buf = got; BufStart = pos;
                var r = new byte[len]; Array.Copy(got, 0, r, 0, len); return r;
            }
        }

        public static List<KeyValuePair<string, long>> List(string url, long knownSize)
        {
            var l = ListWithCrc(url, knownSize);
            if (l == null) return null;
            var o = new List<KeyValuePair<string, long>>(l.Count);
            foreach (var e in l) o.Add(new KeyValuePair<string, long>(e.Name, e.Size));
            return o;
        }

        // v2.2.18: list a downloaded .rar from disk. Range-reading a large RAR header by header can take well over
        // the scan budget (Dark Bowser: 183 requests, 85-140 s), while one download takes a few seconds.
        public static List<EntryV2211> ListWithCrcFile(string path)
        {
            try
            {
                byte[] all = File.ReadAllBytes(path);
                if (all.Length < 8) return null;
                var rd = new Reader { Local = all, Size = all.Length };
                if (all[0] != 0x52 || all[1] != 0x61 || all[2] != 0x72 || all[3] != 0x21 || all[4] != 0x1A || all[5] != 0x07) return null;
                if (all[6] == 0x01 && all[7] == 0x00) return Rar5(rd);
                if (all[6] == 0x00) return Rar4(rd);
                return null;
            }
            catch { return null; }
        }

        public static List<EntryV2211> ListWithCrc(string url, long knownSize)
        {
            try
            {
                var rd = new Reader { Url = url, Size = knownSize };
                long total;
                rd.Requests++; RequestsForTest++;
                byte[] sig = SkinIndexV228.GetRange(url, 0, 8, out total);
                if (sig == null || sig.Length < 8) return null;
                if (total > 0) rd.Size = total;
                if (rd.Size <= 8) return null;
                if (sig[0] != 0x52 || sig[1] != 0x61 || sig[2] != 0x72 || sig[3] != 0x21 || sig[4] != 0x1A || sig[5] != 0x07) return null;
                if (sig[6] == 0x01 && sig[7] == 0x00) return Rar5(rd);
                if (sig[6] == 0x00) return Rar4(rd);
                return null;
            }
            catch { return null; }
        }

        static long VInt(byte[] b, ref int i)
        {
            long v = 0; int sh = 0;
            for (int k = 0; k < 10; k++)
            {
                if (i >= b.Length) return -1;
                int c = b[i++];
                v |= (long)(c & 0x7F) << sh; sh += 7;
                if ((c & 0x80) == 0) return v;
            }
            return -1;
        }

        static List<EntryV2211> Rar5(Reader rd)
        {
            var res = new List<EntryV2211>();
            bool archiveSolid = false; long prefixEnd = -1;
            long pos = 8;
            while (pos < rd.Size)
            {
                int len = (int)Math.Min(Chunk, rd.Size - pos);
                byte[] b = rd.Read(pos, Math.Min(len, 64));
                if (b == null) return null;
                // read the full header if it is longer than the first piece
                int i = 4;
                long hsize = VInt(b, ref i);
                if (hsize <= 0) return null;
                int hstart = i;
                if (pos + hstart + hsize > pos + b.Length)
                {
                    b = rd.Read(pos, (int)Math.Min(rd.Size - pos, hstart + hsize));
                    if (b == null || b.Length < hstart + hsize) return null;
                    i = 4; hsize = VInt(b, ref i);
                }
                long htype = VInt(b, ref i);
                long flags = VInt(b, ref i);
                long extra = 0, data = 0;
                if ((flags & 1) != 0) extra = VInt(b, ref i);
                if ((flags & 2) != 0) data = VInt(b, ref i);
                if (htype < 0 || extra < 0 || data < 0) return null;
                if (htype == 4) return null;   // archive encryption header: file headers are encrypted
                if (htype == 1)
                {
                    long af = VInt(b, ref i);
                    if ((af & 4) != 0) archiveSolid = true;   // MHD_SOLID
                    if (prefixEnd < 0) prefixEnd = pos + hstart + hsize;
                }
                if (htype == 2)
                {
                    long ff = VInt(b, ref i);
                    long unp = VInt(b, ref i);
                    VInt(b, ref i);   // attributes
                    if ((ff & 2) != 0) i += 4;
                    uint crc5 = 0; bool hasCrc5 = false;
                    if ((ff & 4) != 0) { if (i + 4 <= b.Length) { crc5 = BitConverter.ToUInt32(b, i); hasCrc5 = true; } i += 4; }
                    long comp5 = VInt(b, ref i);   // compression info: bit 6 = solid, bits 7..9 = method
                    VInt(b, ref i);   // host OS
                    long nl = VInt(b, ref i);
                    if (ff < 0 || nl < 0 || i + nl > b.Length) return null;
                    string name = Encoding.UTF8.GetString(b, i, (int)nl);
                    if ((ff & 1) == 0)
                    {
                        bool sol5 = archiveSolid || (comp5 >= 0 && (comp5 & 0x40) != 0);
                        res.Add(new EntryV2211 { Name = name, Size = (ff & 8) != 0 ? -1 : unp, Crc32 = crc5, HasCrc = hasCrc5,
                            HeaderOffset = pos, HeaderEnd = pos + hstart + hsize, PackedSize = data, Method = comp5 >= 0 ? (int)((comp5 >> 7) & 7) : -1,
                            Solid = sol5, Rar5 = true, PrefixEnd = prefixEnd });
                    }
                }
                if (htype == 5) break;
                long next = pos + hstart + hsize + data;
                if (next <= pos) return null;
                pos = next;
            }
            return res.Count > 0 ? res : null;
        }

        static List<EntryV2211> Rar4(Reader rd)
        {
            var res = new List<EntryV2211>();
            bool archiveSolid = false; long prefixEnd = -1;
            long pos = 7;
            while (pos < rd.Size)
            {
                byte[] b = rd.Read(pos, (int)Math.Min(7, rd.Size - pos));
                if (b == null || b.Length < 7) break;
                int htype = b[2];
                int flags = b[3] | (b[4] << 8);
                int hsize = b[5] | (b[6] << 8);
                if (hsize < 7) return null;
                long add = 0;
                if ((flags & 0x8000) != 0)
                {
                    byte[] a = rd.Read(pos + 7, 4);
                    if (a == null) return null;
                    add = BitConverter.ToUInt32(a, 0);
                }
                if (htype == 0x73 && (flags & 0x0080) != 0) return null;   // encrypted headers
                if (htype == 0x73) { if ((flags & 0x0008) != 0) archiveSolid = true; if (prefixEnd < 0) prefixEnd = pos + hsize; }
                if (htype == 0x74)
                {
                    byte[] h = rd.Read(pos, hsize);
                    if (h == null || h.Length < hsize) return null;
                    long pack = BitConverter.ToUInt32(h, 7);
                    long unp = BitConverter.ToUInt32(h, 11);
                    int nsize = h[26] | (h[27] << 8);
                    int p = 32;
                    long hiP = 0, hiU = 0;
                    if ((flags & 0x0100) != 0) { hiP = BitConverter.ToUInt32(h, p); hiU = BitConverter.ToUInt32(h, p + 4); p += 8; }
                    if (p + nsize > h.Length) return null;
                    string name;
                    if ((flags & 0x0200) != 0)
                    {
                        int z = Array.IndexOf(h, (byte)0, p, nsize);
                        name = Encoding.UTF8.GetString(h, p, z >= 0 ? z - p : nsize);
                    }
                    else name = Encoding.GetEncoding(437).GetString(h, p, nsize);
                    uint crc4 = h.Length >= 20 ? BitConverter.ToUInt32(h, 16) : 0;
                    bool dir = (flags & 0x00E0) == 0x00E0;
                    if (!dir) res.Add(new EntryV2211 { Name = name.Replace('\\', '/'), Size = (hiU << 32) | unp, Crc32 = crc4, HasCrc = h.Length >= 20,
                        HeaderOffset = pos, HeaderEnd = pos + hsize, PackedSize = add, Method = h.Length > 25 ? h[25] - 0x30 : -1,
                        Solid = archiveSolid || (flags & 0x0010) != 0, Rar5 = false, PrefixEnd = prefixEnd });
                    add = (hiP << 32) | pack;
                }
                if (htype == 0x7B) break;
                long next = pos + hsize + add;
                if (next <= pos) return null;
                pos = next;
            }
            return res.Count > 0 ? res : null;
        }
    }
}
