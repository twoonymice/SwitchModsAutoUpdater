// v2.1.0: Home-Menu USB Bridge transport.
// Talks to the switchupdater-usb companion sysmodule (bundled with SwitchUpdater.ovl) over WinUSB bulk pipes.
// Uses only Windows' built-in winusb.dll, setupapi.dll and kernel32.dll.
//
// SWBU / SWBR v1 (little-endian):
//   request  : u32 0x55425753 "SWBU", u16 version=1, u16 cmd,    u32 seq, u32 payload_len, payload
//   response : u32 0x52425753 "SWBR", u16 version=1, u16 status, u32 seq, u32 payload_len, payload
//   PING / GET_USERS : empty request, JSON response
//   LIST_DIR / STAT / MKDIR / DELETE : UTF-8 relative path ("" = SD root)
//   STAT response     : "D|size|mtime" or "F|size|mtime"
//   LIST_DIR response : "D|size|mtime|name\n" lines
//   READ_FILE  : u64 offset, u32 count, u16 path_len, path            -> u64 total_size, data
//   WRITE_FILE : u64 offset, u8 flags, u8 reserved, u16 path_len, path, data (flags: 1 truncate, 2 final)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class SwbuV210
    {
        public const uint RequestMagic = 0x55425753;
        public const uint ResponseMagic = 0x52425753;
        public const ushort Version = 1;
        public const int HeaderSize = 16;
        public const int MaxChunk = 256 * 1024;
        public const int MaxPath = 512;
        public const int MaxPayload = MaxChunk + 16 + MaxPath;

        public const ushort Ping = 0x0001, GetUsers = 0x0002, ListDir = 0x0010, Stat = 0x0011, ReadFile = 0x0012, WriteFile = 0x0013, MkDir = 0x0014, Delete = 0x0015;
        public const ushort Ok = 0, ErrIo = 1, ErrNotFound = 2, ErrSmashRunning = 3, ErrPaused = 4, ErrBadArg = 5, ErrUnsupported = 6;
        public const byte FlagTruncate = 1, FlagFinal = 2;

        public static string StatusName(ushort s)
        {
            switch (s)
            {
                case Ok: return "OK";
                case ErrIo: return "ERR_IO";
                case ErrNotFound: return "ERR_NOT_FOUND";
                case ErrSmashRunning: return "ERR_SMASH_RUNNING";
                case ErrPaused: return "ERR_PAUSED";
                case ErrBadArg: return "ERR_BAD_ARG";
                case ErrUnsupported: return "ERR_UNSUPPORTED";
                default: return "ERR_" + s;
            }
        }

        public static string StatusMessage(ushort s)
        {
            switch (s)
            {
                case ErrIo: return "the Switch could not read or write that file";
                case ErrNotFound: return "not found on the Switch";
                case ErrSmashRunning: return "Smash is running on the Switch. Close Smash (return to the Home Menu) and try again";
                case ErrPaused: return "the USB Bridge is paused in SwitchUpdater.ovl";
                case ErrBadArg: return "the USB Bridge refused this path or request";
                case ErrUnsupported: return "this USB Bridge version does not support that command";
                default: return "unexpected USB Bridge status";
            }
        }

        public static void W16(byte[] b, int o, ushort v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
        public static void W32(byte[] b, int o, uint v) { for (int i = 0; i < 4; i++) b[o + i] = (byte)(v >> (8 * i)); }
        public static void W64(byte[] b, int o, ulong v) { W32(b, o, (uint)v); W32(b, o + 4, (uint)(v >> 32)); }
        public static ushort R16(byte[] b, int o) { return (ushort)(b[o] | (b[o + 1] << 8)); }
        public static uint R32(byte[] b, int o) { return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)); }
        public static ulong R64(byte[] b, int o) { return (ulong)R32(b, o) | ((ulong)R32(b, o + 4) << 32); }

        public static byte[] Frame(uint magic, ushort code, uint seq, byte[] payload)
        {
            int n = payload == null ? 0 : payload.Length;
            if (n > MaxPayload) throw new ArgumentException("USB Bridge payload is too large.");
            var f = new byte[HeaderSize + n];
            W32(f, 0, magic); W16(f, 4, Version); W16(f, 6, code); W32(f, 8, seq); W32(f, 12, (uint)n);
            if (n > 0) Buffer.BlockCopy(payload, 0, f, HeaderSize, n);
            return f;
        }

        public static SwbuHeaderV210 ParseHeader(byte[] b, uint expectMagic)
        {
            if (b == null || b.Length < HeaderSize) throw new IOException("USB Bridge frame is too short.");
            var h = new SwbuHeaderV210 { Magic = R32(b, 0), Version = R16(b, 4), Code = R16(b, 6), Seq = R32(b, 8), Length = R32(b, 12) };
            if (h.Magic != expectMagic) throw new IOException("USB Bridge frame has a bad magic.");
            if (h.Version != Version) throw new IOException("USB Bridge protocol version " + h.Version + " is not supported.");
            if (h.Length > MaxPayload) throw new IOException("USB Bridge frame is too large.");
            return h;
        }

        public static byte[] PathBytes(string rel)
        {
            var p = Encoding.UTF8.GetBytes(UsbPathV210.Norm(rel));
            if (p.Length > MaxPath) throw new UsbBridgeExceptionV210(ErrBadArg, rel);
            return p;
        }

        public static byte[] ReadRequest(string rel, long offset, int count)
        {
            var p = PathBytes(rel);
            var b = new byte[14 + p.Length];
            W64(b, 0, (ulong)offset); W32(b, 8, (uint)Math.Min(Math.Max(count, 0), MaxChunk)); W16(b, 12, (ushort)p.Length);
            Buffer.BlockCopy(p, 0, b, 14, p.Length);
            return b;
        }

        public static byte[] WriteRequest(string rel, long offset, byte flags, byte[] data, int dataOff, int count)
        {
            if (count > MaxChunk) throw new ArgumentException("USB Bridge write chunk is too large.");
            var p = PathBytes(rel);
            var b = new byte[12 + p.Length + count];
            W64(b, 0, (ulong)offset); b[8] = flags; b[9] = 0; W16(b, 10, (ushort)p.Length);
            Buffer.BlockCopy(p, 0, b, 12, p.Length);
            if (count > 0) Buffer.BlockCopy(data, dataOff, b, 12 + p.Length, count);
            return b;
        }

        public static DateTime FromUnix(long t)
        {
            if (t <= 0 || t > 253402300799L) return DateTime.MinValue;
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime();
        }

        public static FsEntry ParseEntry(string line, bool withName)
        {
            var parts = (line ?? "").TrimEnd('\r').Split(new[] { '|' }, withName ? 4 : 3);
            if (parts.Length < (withName ? 4 : 3) || (parts[0] != "D" && parts[0] != "F")) throw new IOException("USB Bridge sent an unreadable file entry.");
            long size, mtime;
            if (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out size)) throw new IOException("USB Bridge sent an unreadable file size.");
            long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out mtime);
            return new FsEntry { IsDir = parts[0] == "D", Size = size, Modified = FromUnix(mtime), Name = withName ? parts[3] : "" };
        }

        public static List<FsEntry> ParseList(byte[] payload)
        {
            var res = new List<FsEntry>();
            if (payload == null || payload.Length == 0) return res;
            foreach (var line in Encoding.UTF8.GetString(payload).Split('\n'))
            {
                if (line.Length == 0) continue;
                var e = ParseEntry(line, true);
                if (e.Name.Length > 0) res.Add(e);
            }
            return res;
        }
    }

    public struct SwbuHeaderV210 { public uint Magic; public ushort Version, Code; public uint Seq, Length; }

    public class UsbBridgeExceptionV210 : IOException
    {
        public readonly ushort Status;
        public UsbBridgeExceptionV210(ushort status, string what)
            : base("USB Bridge " + SwbuV210.StatusName(status) + ": " + SwbuV210.StatusMessage(status) + (string.IsNullOrEmpty(what) ? "" : " (" + what + ")") + ".")
        { Status = status; }
    }

    public class UsbBridgeInfoV210
    {
        public string Fw = "", Ams = "", Ovl = "", Sysmod = "";
        public bool SmashRunning, Paused;

        static string Str(string j, string k)
        {
            var m = Regex.Match(j, "\"" + k + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\") : "";
        }
        static bool Bool(string j, string k) { return Regex.IsMatch(j, "\"" + k + "\"\\s*:\\s*true"); }

        public static UsbBridgeInfoV210 Parse(byte[] payload)
        {
            string j = payload == null ? "" : Encoding.UTF8.GetString(payload).TrimStart('\uFEFF').Trim();
            if (!j.StartsWith("{") || j.IndexOf("\"smash_running\"", StringComparison.Ordinal) < 0) throw new IOException("USB Bridge sent an unreadable PING reply.");
            return new UsbBridgeInfoV210 { Fw = Str(j, "fw"), Ams = Str(j, "ams"), Ovl = Str(j, "ovl"), Sysmod = Str(j, "sysmod"), SmashRunning = Bool(j, "smash_running"), Paused = Bool(j, "paused") };
        }
    }

    // Raw bulk pipe pair. Read returns the bytes of one transfer (possibly more than one frame part).
    public interface IUsbPipeV210 : IDisposable
    {
        int PacketSize { get; }
        void Write(byte[] data);
        int Read(byte[] buffer, int count);
    }

    public sealed class UsbBridgeClientV210 : IDisposable
    {
        readonly IUsbPipeV210 pipe;
        readonly object gate = new object();
        readonly byte[] rx = new byte[0x44000];
        int rxLen, rxPos;
        uint seq;
        bool broken;
        public UsbBridgeInfoV210 LastInfo;
        public byte[] LastUsers;
        public string DevicePath = "";

        public UsbBridgeClientV210(IUsbPipeV210 p) { pipe = p; }
        public bool Broken { get { return broken; } }

        // The device sends no zero-length packet, so reads are rounded to whole USB packets
        // and never ask for more than the rest of the current frame.
        void Fill(byte[] dst, int off, int count)
        {
            int empty = 0;
            int mps = Math.Max(16, pipe.PacketSize);
            while (count > 0)
            {
                if (rxPos >= rxLen)
                {
                    rxPos = 0;
                    int want = ((count + mps - 1) / mps) * mps;
                    rxLen = pipe.Read(rx, Math.Min(want, rx.Length));
                    if (rxLen <= 0) { rxLen = 0; if (++empty > 4) throw new IOException("USB Bridge stopped responding."); continue; }
                    empty = 0;
                }
                int n = Math.Min(count, rxLen - rxPos);
                Buffer.BlockCopy(rx, rxPos, dst, off, n);
                rxPos += n; off += n; count -= n;
            }
        }

        public byte[] Call(ushort cmd, byte[] payload, string what)
        {
            lock (gate)
            {
                if (broken) throw new IOException("USB Bridge is disconnected.");
                uint s = ++seq;
                var frame = SwbuV210.Frame(SwbuV210.RequestMagic, cmd, s, payload);
                SwbuHeaderV210 h;
                byte[] body;
                try
                {
                    pipe.Write(frame);
                    var hb = new byte[SwbuV210.HeaderSize];
                    Fill(hb, 0, hb.Length);
                    h = SwbuV210.ParseHeader(hb, SwbuV210.ResponseMagic);
                    if (h.Seq != s) throw new IOException("USB Bridge reply is out of sequence.");
                    body = new byte[h.Length];
                    Fill(body, 0, body.Length);
                }
                catch { broken = true; throw; }
                if (h.Code != SwbuV210.Ok)
                {
                    if (h.Code == SwbuV210.ErrSmashRunning && LastInfo != null) LastInfo.SmashRunning = true;
                    if (h.Code == SwbuV210.ErrPaused && LastInfo != null) LastInfo.Paused = true;
                    throw new UsbBridgeExceptionV210(h.Code, what);
                }
                return body;
            }
        }

        public UsbBridgeInfoV210 Ping() { var i = UsbBridgeInfoV210.Parse(Call(SwbuV210.Ping, null, "PING")); LastInfo = i; return i; }

        // Pulls the live Switch nicknames and applies them to the ARCropolis user labels.
        public Dictionary<string, string> SyncUsers()
        {
            var b = Call(SwbuV210.GetUsers, null, "GET_USERS");
            var parsed = UserNamesV202.ParseV202(Encoding.UTF8.GetString(b));
            if (parsed.Count > 0) { LastUsers = b; UserNamesV202.SetLiveV210(parsed, UsbBridgeFsV210.Description); }
            return parsed;
        }

        public void Dispose() { lock (gate) { broken = true; try { pipe.Dispose(); } catch { } } }
    }

    // ---------------- WinUSB ----------------
    public static class WinUsbBridgeV210
    {
        public static readonly Guid InterfaceGuid = new Guid("8E7A4C10-571C-4B8F-9A2E-6F31B02D1600");
        static readonly Guid UsbDeviceGuid = new Guid("A5DCBF10-6530-11D2-901F-00C04FB951ED");
        public const string VidPid = "VID_057E&PID_3010";

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)]
        struct USB_INTERFACE_DESCRIPTOR { public byte bLength, bDescriptorType, bInterfaceNumber, bAlternateSetting, bNumEndpoints, bInterfaceClass, bInterfaceSubClass, bInterfaceProtocol, iInterface; }
        [StructLayout(LayoutKind.Sequential)]
        struct WINUSB_PIPE_INFORMATION { public int PipeType; public byte PipeId; public ushort MaximumPacketSize; public byte Interval; }

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetClassDevsW")]
        static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string enumerator, IntPtr hwndParent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, int index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int required, IntPtr info);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_Initialize(IntPtr file, out IntPtr handle);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_Free(IntPtr handle);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_QueryInterfaceSettings(IntPtr handle, byte alt, out USB_INTERFACE_DESCRIPTOR desc);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_QueryPipe(IntPtr handle, byte alt, byte index, out WINUSB_PIPE_INFORMATION info);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_ReadPipe(IntPtr handle, byte pipe, byte[] buffer, int length, out int done, IntPtr overlapped);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_WritePipe(IntPtr handle, byte pipe, byte[] buffer, int length, out int done, IntPtr overlapped);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_SetPipePolicy(IntPtr handle, byte pipe, uint policy, uint length, ref uint value);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_FlushPipe(IntPtr handle, byte pipe);

        public static bool IsFallbackPath(string path) { return (path ?? "").IndexOf(VidPid, StringComparison.OrdinalIgnoreCase) >= 0; }

        static List<string> PathsFor(Guid g)
        {
            var res = new List<string>();
            IntPtr set = SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x02 | 0x10);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return res;
            try
            {
                for (int i = 0; i < 256; i++)
                {
                    var d = new SP_DEVICE_INTERFACE_DATA();
                    d.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d)) break;
                    int need;
                    SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out need, IntPtr.Zero);
                    if (need <= 4) continue;
                    IntPtr buf = Marshal.AllocHGlobal(need);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref d, buf, need, out need, IntPtr.Zero))
                            res.Add(Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4)));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return res;
        }

        static List<Guid> FallbackGuids()
        {
            var res = new List<Guid>();
            try
            {
                using (var usb = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB"))
                {
                    if (usb != null)
                        foreach (string dev in usb.GetSubKeyNames())
                        {
                            if (!dev.StartsWith(VidPid, StringComparison.OrdinalIgnoreCase)) continue;
                            using (var k = usb.OpenSubKey(dev))
                            {
                                if (k == null) continue;
                                foreach (string inst in k.GetSubKeyNames())
                                    using (var dp = k.OpenSubKey(inst + @"\Device Parameters"))
                                    {
                                        if (dp == null) continue;
                                        foreach (var name in new[] { "DeviceInterfaceGUIDs", "DeviceInterfaceGUID" })
                                            foreach (var g in UsbInterfacePaths.ParseGuidValues(dp.GetValue(name)))
                                                if (g != InterfaceGuid && !res.Contains(g)) res.Add(g);
                                    }
                            }
                        }
                }
            }
            catch { }
            if (!res.Contains(UsbDeviceGuid)) res.Add(UsbDeviceGuid);
            return res;
        }

        public const string DriverHint = "The USB Bridge needs a one-time WinUSB driver for USB device 057E:3010. Click Install USB Bridge Driver to set it up in one click.";

        // "\\?\usb#vid_057e&pid_3010#swbu0100#{guid}" -> "USB\VID_057E&PID_3010\SWBU0100"
        public static string InstanceIdFromPath(string path)
        {
            var parts = (path ?? "").Split('#');
            if (parts.Length < 3) return "";
            return ("USB\\" + parts[1] + "\\" + parts[2]).ToUpperInvariant();
        }

        public static bool DriverMissing(bool present, string service, int configError)
        {
            if (!present) return false;
            return RcmDriverStates.Classify(true, service, configError) != RcmDriverKind.WinUsbReady || configError > 0;
        }

        // True when 057E:3010 is plugged in and has no driver, or a driver other than WinUSB.
        public static bool NeedsWinUsb(List<string> paths)
        {
            if (paths == null || paths.Count == 0) return false;
            string inst = InstanceIdFromPath(paths[0]);
            if (inst.Length == 0) return false;
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + inst))
                {
                    if (k == null) return false;
                    string svc = Convert.ToString(k.GetValue("Service") ?? "");
                    return DriverMissing(true, svc, 0);
                }
            }
            catch { return false; }
        }

        public static bool IsBridgeInterface(byte cls, byte sub, byte proto) { return cls == 0xFF && sub == 0x53 && proto == 0x55; }

        // WinUSB interfaces registered for VID_057E&PID_3010 (Zadig or an INF), the custom GUID, and the generic USB device interface.
        public static List<string> FindPaths()
        {
            var res = new List<string>();
            try
            {
                var guids = new List<Guid> { InterfaceGuid };
                foreach (var g in FallbackGuids()) if (!guids.Contains(g)) guids.Add(g);
                foreach (var g in guids)
                    foreach (var p in PathsFor(g))
                        if (IsFallbackPath(p) && !res.Contains(p, StringComparer.OrdinalIgnoreCase)) res.Add(p);
            }
            catch { }
            return res;
        }

        sealed class Pipe : IUsbPipeV210
        {
            IntPtr file, handle;
            byte pin, pout;
            int mps;
            public Pipe(IntPtr f, IntPtr h, byte i, byte o, int m) { file = f; handle = h; pin = i; pout = o; mps = m; }
            public int PacketSize { get { return mps; } }
            public void Write(byte[] data)
            {
                int done;
                if (!WinUsb_WritePipe(handle, pout, data, data.Length, out done, IntPtr.Zero) || done != data.Length)
                    throw new IOException("USB Bridge write failed (Windows error " + Marshal.GetLastWin32Error() + ").");
            }
            public int Read(byte[] buffer, int count)
            {
                int done;
                if (!WinUsb_ReadPipe(handle, pin, buffer, count, out done, IntPtr.Zero))
                    throw new IOException("USB Bridge read failed (Windows error " + Marshal.GetLastWin32Error() + ").");
                return done;
            }
            public void Dispose()
            {
                if (handle != IntPtr.Zero) { WinUsb_Free(handle); handle = IntPtr.Zero; }
                if (file != IntPtr.Zero) { CloseHandle(file); file = IntPtr.Zero; }
            }
        }

        public static IUsbPipeV210 Open(string path)
        {
            IntPtr file = CreateFile(path, 0xC0000000u, 3, IntPtr.Zero, 3, 0x40000000u, IntPtr.Zero);
            if (file == IntPtr.Zero || file == new IntPtr(-1)) return null;
            IntPtr h;
            if (!WinUsb_Initialize(file, out h)) { CloseHandle(file); return null; }
            USB_INTERFACE_DESCRIPTOR desc;
            if (!WinUsb_QueryInterfaceSettings(h, 0, out desc) || !IsBridgeInterface(desc.bInterfaceClass, desc.bInterfaceSubClass, desc.bInterfaceProtocol))
            { WinUsb_Free(h); CloseHandle(file); return null; }
            byte pin = 0, pout = 0; bool haveOut = false; int mps = 512;
            for (byte i = 0; i < 16; i++)
            {
                WINUSB_PIPE_INFORMATION info;
                if (!WinUsb_QueryPipe(h, 0, i, out info)) break;
                if (info.PipeType != 2) continue;
                if (info.PipeId == 0x81) { pin = info.PipeId; if (info.MaximumPacketSize > 0) mps = info.MaximumPacketSize; }
                else if (info.PipeId == 0x01) { pout = info.PipeId; haveOut = true; }
            }
            if (pin == 0 || !haveOut) { WinUsb_Free(h); CloseHandle(file); return null; }
            uint timeout = 15000;
            WinUsb_SetPipePolicy(h, pin, 3, 4, ref timeout);
            WinUsb_SetPipePolicy(h, pout, 3, 4, ref timeout);
            WinUsb_FlushPipe(h, pin);
            return new Pipe(file, h, pin, pout, mps);
        }
    }

    // ---------------- shared remote filesystem ----------------
    public static class UsbPathV210
    {
        public static string Norm(string rel)
        {
            string r = (rel ?? "").Replace('\\', '/').Trim();
            if (r.StartsWith("sdmc:/", StringComparison.OrdinalIgnoreCase)) r = r.Substring(6);
            else if (r.StartsWith("sd:/", StringComparison.OrdinalIgnoreCase)) r = r.Substring(4);
            var parts = r.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".").ToArray();
            return string.Join("/", parts);
        }
        public static string DirOf(string rel) { rel = Norm(rel); int i = rel.LastIndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }
        public static string NameOf(string rel) { rel = Norm(rel); int i = rel.LastIndexOf('/'); return i < 0 ? rel : rel.Substring(i + 1); }
        public static string Join(string dir, string name) { dir = Norm(dir); return dir.Length == 0 ? name : dir + "/" + name; }
        public static void CheckWritable(string rel)
        {
            string r = Norm(rel);
            if (r.Length == 0 || r.Contains(":")) throw new IOException("Refusing to change an invalid SD path: " + rel);
            foreach (var p in r.Split('/'))
            {
                if (p == "..") throw new IOException("Refusing to change an invalid SD path: " + rel);
                if (p.Equals("emuMMC", StringComparison.OrdinalIgnoreCase)) throw new IOException("emuMMC data is never changed by this app.");
            }
        }
    }

    // One remote SD-card view shared by the USB Bridge and MTP transports.
    public abstract class RemoteUsbFsV210 : ISwitchFs
    {
        protected readonly object Gate = new object();
        readonly Dictionary<string, KeyValuePair<DateTime, List<FsEntry>>> listCache = new Dictionary<string, KeyValuePair<DateTime, List<FsEntry>>>(StringComparer.OrdinalIgnoreCase);
        protected int CacheMs = 1500;

        public abstract string Kind { get; }
        public abstract string Describe();
        public abstract bool Alive();
        protected abstract List<FsEntry> ListCore(string dir);
        protected abstract FsEntry StatCore(string rel);
        protected abstract void ReadCore(string rel, long offset, long count, Stream dst);
        protected abstract void WriteCore(string rel, Stream src, long length);
        protected abstract void MkDirCore(string rel);
        protected abstract void DeleteCore(string rel, bool dir);
        protected virtual void GuardWrite(string rel) { }
        protected virtual void InvalidateCore() { }
        protected virtual bool MoveCore(string from, string to, bool dir) { return false; }

        protected void Invalidate() { lock (Gate) { listCache.Clear(); InvalidateCore(); } }

        List<FsEntry> ListCached(string dir)
        {
            KeyValuePair<DateTime, List<FsEntry>> hit;
            if (listCache.TryGetValue(dir, out hit) && (DateTime.UtcNow - hit.Key).TotalMilliseconds < CacheMs) return hit.Value;
            var l = ListCore(dir) ?? new List<FsEntry>();
            listCache[dir] = new KeyValuePair<DateTime, List<FsEntry>>(DateTime.UtcNow, l);
            return l;
        }

        public FsEntry Stat(string rel)
        {
            string r = UsbPathV210.Norm(rel);
            if (r.Length == 0) return new FsEntry { Name = "", IsDir = true };
            lock (Gate)
            {
                try
                {
                    KeyValuePair<DateTime, List<FsEntry>> hit;
                    string dir = UsbPathV210.DirOf(r), name = UsbPathV210.NameOf(r);
                    if (listCache.TryGetValue(dir, out hit) && (DateTime.UtcNow - hit.Key).TotalMilliseconds < CacheMs)
                    {
                        var e = hit.Value.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                        if (e != null) return e;
                    }
                    var s = StatCore(r);
                    if (s != null && string.IsNullOrEmpty(s.Name)) s.Name = name;
                    return s;
                }
                catch { return null; }
            }
        }

        public bool Exists(string rel) { return Stat(rel) != null; }

        public List<FsEntry> List(string relDir)
        {
            lock (Gate)
            {
                try { return new List<FsEntry>(ListCached(UsbPathV210.Norm(relDir))); }
                catch { return new List<FsEntry>(); }
            }
        }

        public byte[] ReadBytes(string rel, int maxBytes) { return ReadRange(rel, 0, maxBytes); }

        public byte[] ReadRange(string rel, long offset, int count)
        {
            string r = UsbPathV210.Norm(rel);
            if (r.Length == 0) return null;
            lock (Gate)
            {
                try
                {
                    using (var ms = new MemoryStream())
                    {
                        ReadCore(r, Math.Max(0, offset), Math.Max(0, count), ms);
                        return ms.ToArray();
                    }
                }
                catch { return null; }
            }
        }

        // v2.2.12: one read-only transfer, streamed to the caller in chunks.
        public bool StreamReadV2212(string rel, long count, Action<byte[], int, int> sink, System.Threading.CancellationToken ct)
        {
            string r = UsbPathV210.Norm(rel);
            if (r.Length == 0) return false;
            ct.ThrowIfCancellationRequested();
            lock (Gate)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    ReadCore(r, 0, count, new SinkStreamV2212((b, o, n) => { ct.ThrowIfCancellationRequested(); sink(b, o, n); }));
                    ct.ThrowIfCancellationRequested();
                    return true;
                }
                catch
                {
                    ct.ThrowIfCancellationRequested();
                    throw;
                }
            }
        }

        public bool Download(string rel, string localFile)
        {
            string r = UsbPathV210.Norm(rel);
            lock (Gate)
            {
                try
                {
                    var st = StatCore(r);
                    if (st == null || st.IsDir) return false;
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(localFile)));
                    using (var f = File.Create(localFile)) ReadCore(r, 0, long.MaxValue, f);
                    return true;
                }
                catch { try { if (File.Exists(localFile)) File.Delete(localFile); } catch { } return false; }
            }
        }

        public void Upload(string rel, string localFile)
        {
            string r = UsbPathV210.Norm(rel);
            UsbPathV210.CheckWritable(r);
            lock (Gate)
            {
                GuardWrite(r);
                try
                {
                    string dir = UsbPathV210.DirOf(r);
                    if (dir.Length > 0) MakeDirLocked(dir);
                    using (var f = File.OpenRead(localFile)) WriteCore(r, f, f.Length);
                }
                finally { Invalidate(); }
            }
        }

        void MakeDirLocked(string r)
        {
            var st = StatCore(r);
            if (st != null && st.IsDir) return;
            GuardWrite(r);
            MkDirCore(r);
        }

        public void MakeDir(string rel)
        {
            string r = UsbPathV210.Norm(rel);
            if (r.Length == 0) return;
            UsbPathV210.CheckWritable(r);
            lock (Gate) { try { MakeDirLocked(r); } finally { Invalidate(); } }
        }

        public void Remove(string rel, bool dir)
        {
            string r = UsbPathV210.Norm(rel);
            UsbPathV210.CheckWritable(r);
            lock (Gate)
            {
                var st = StatCore(r);
                if (st == null) return;
                if (st.IsDir != dir) throw new IOException((dir ? "Not a folder: " : "Not a file: ") + r);
                if (dir && ListCore(r).Count > 0) throw new IOException("Folder is not empty: " + r);
                GuardWrite(r);
                try { DeleteCore(r, dir); } finally { Invalidate(); }
            }
        }

        public bool DeleteFile(string rel)
        {
            try
            {
                var st = Stat(rel);
                if (st == null || st.IsDir) return false;
                Remove(rel, false);
                return true;
            }
            catch { return false; }
        }

        // No rename command on the USB Bridge: copy, verify, then remove the original.
        public void Move(string from, string to)
        {
            string a = UsbPathV210.Norm(from), b = UsbPathV210.Norm(to);
            UsbPathV210.CheckWritable(a); UsbPathV210.CheckWritable(b);
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return;
            if (b.StartsWith(a + "/", StringComparison.OrdinalIgnoreCase)) throw new IOException("Cannot move a folder into itself.");
            lock (Gate)
            {
                GuardWrite(a); GuardWrite(b);
                try
                {
                    var src = StatCore(a);
                    if (src == null) throw new FileNotFoundException("Not found on the Switch: " + a);
                    if (StatCore(b) != null) throw new IOException("Already exists on the Switch: " + b);
                    string dir = UsbPathV210.DirOf(b);
                    if (dir.Length > 0) MakeDirLocked(dir);
                    if (MoveCore(a, b, src.IsDir)) return;
                    CopyTree(a, b, src.IsDir, 0);
                    try { DeleteTree(a, src.IsDir, 0); }
                    catch
                    {
                        // Keep the original intact when it cannot be removed.
                        if (StatCore(a) != null && !src.IsDir) { try { DeleteCore(b, false); } catch { } }
                        throw;
                    }
                }
                finally { Invalidate(); }
            }
        }

        void CopyTree(string a, string b, bool dir, int depth)
        {
            if (depth > 32) throw new IOException("Folder is nested too deeply: " + a);
            if (dir)
            {
                MkDirCore(b);
                foreach (var e in ListCore(a)) CopyTree(UsbPathV210.Join(a, e.Name), UsbPathV210.Join(b, e.Name), e.IsDir, depth + 1);
                return;
            }
            string tmp = Path.Combine(Path.GetTempPath(), "sua_usbmove_" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.ReadWrite))
                {
                    ReadCore(a, 0, long.MaxValue, f);
                    f.Position = 0;
                    WriteCore(b, f, f.Length);
                    var st = StatCore(b);
                    if (st == null || st.Size != f.Length) throw new IOException("Copy verification failed for " + b);
                }
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        void DeleteTree(string a, bool dir, int depth)
        {
            if (depth > 32) throw new IOException("Folder is nested too deeply: " + a);
            if (dir) foreach (var e in ListCore(a)) DeleteTree(UsbPathV210.Join(a, e.Name), e.IsDir, depth + 1);
            DeleteCore(a, dir);
        }
    }

    public sealed class UsbBridgeFsV210 : RemoteUsbFsV210
    {
        public const string Description = "USB Bridge (Home Menu)";
        public readonly UsbBridgeClientV210 Client;
        DateTime lastGuard = DateTime.MinValue;

        public UsbBridgeFsV210(UsbBridgeClientV210 c) { Client = c; }
        public override string Kind { get { return "usb"; } }
        public override string Describe() { return Description; }

        public override bool Alive()
        {
            try { return !Client.Broken && !Client.Ping().Paused; }
            catch { return false; }
        }

        static bool Missing(UsbBridgeExceptionV210 e) { return e.Status == SwbuV210.ErrNotFound || e.Status == SwbuV210.ErrBadArg; }

        protected override List<FsEntry> ListCore(string dir)
        {
            try { return SwbuV210.ParseList(Client.Call(SwbuV210.ListDir, SwbuV210.PathBytes(dir), dir)); }
            catch (UsbBridgeExceptionV210 e) { if (Missing(e)) return new List<FsEntry>(); throw; }
        }

        protected override FsEntry StatCore(string rel)
        {
            try { return SwbuV210.ParseEntry(Encoding.UTF8.GetString(Client.Call(SwbuV210.Stat, SwbuV210.PathBytes(rel), rel)), false); }
            catch (UsbBridgeExceptionV210 e) { if (Missing(e)) return null; throw; }
        }

        protected override void ReadCore(string rel, long offset, long count, Stream dst)
        {
            long done = 0;
            while (true)
            {
                int want = (int)Math.Min(SwbuV210.MaxChunk, count - done);
                byte[] r;
                try { r = Client.Call(SwbuV210.ReadFile, SwbuV210.ReadRequest(rel, offset + done, want), rel); }
                catch (UsbBridgeExceptionV210 e)
                {
                    if (e.Status == SwbuV210.ErrBadArg && offset > 0 && done == 0)
                    {
                        var st = StatCore(rel);
                        if (st != null && !st.IsDir && offset > st.Size) return;
                    }
                    throw;
                }
                if (r.Length < 8) throw new IOException("USB Bridge sent a short read reply.");
                long total = (long)SwbuV210.R64(r, 0);
                int n = r.Length - 8;
                if (n > want) throw new IOException("USB Bridge sent more data than requested.");
                if (n > 0) dst.Write(r, 8, n);
                done += n;
                if (n == 0 || done >= count || offset + done >= total) return;
            }
        }

        protected override void GuardWrite(string rel)
        {
            var info = Client.LastInfo;
            if (info == null || (DateTime.UtcNow - lastGuard).TotalMilliseconds > 2000)
            {
                info = Client.Ping();
                lastGuard = DateTime.UtcNow;
            }
            if (info.Paused) throw new UsbBridgeExceptionV210(SwbuV210.ErrPaused, rel);
            if (info.SmashRunning) throw new UsbBridgeExceptionV210(SwbuV210.ErrSmashRunning, rel);
        }

        protected override void WriteCore(string rel, Stream src, long length)
        {
            var buf = new byte[SwbuV210.MaxChunk];
            long off = 0;
            do
            {
                int n = 0;
                while (n < buf.Length) { int k = src.Read(buf, n, buf.Length - n); if (k <= 0) break; n += k; }
                byte flags = 0;
                if (off == 0) flags |= SwbuV210.FlagTruncate;
                if (off + n >= length) flags |= SwbuV210.FlagFinal;
                Client.Call(SwbuV210.WriteFile, SwbuV210.WriteRequest(rel, off, flags, buf, 0, n), rel);
                off += n;
                if (n == 0 && off < length) throw new IOException("Local file ended early while writing " + rel);
            } while (off < length);
        }

        protected override void MkDirCore(string rel) { Client.Call(SwbuV210.MkDir, SwbuV210.PathBytes(rel), rel); }
        protected override void DeleteCore(string rel, bool dir) { Client.Call(SwbuV210.Delete, SwbuV210.PathBytes(rel), rel); }
    }

    public sealed class RemoteUsbPushTargetV210 : IPushTarget, IRenameTarget
    {
        public readonly RemoteUsbFsV210 Fs;
        public RemoteUsbPushTargetV210(RemoteUsbFsV210 fs) { Fs = fs; }
        public string Describe() { return Fs.Describe(); }
        public void MakeDir(string rel) { Fs.MakeDir(rel); }
        public void Put(string rel, string localFile) { Fs.Upload(rel, localFile); }
        public long Size(string rel) { var s = Fs.Stat(rel); return s != null && !s.IsDir ? s.Size : -1; }
        public string ReadText(string rel) { var b = Fs.ReadBytes(rel, 65536); return b == null ? null : Encoding.UTF8.GetString(b); }
        public bool Exists(string rel) { return Fs.Exists(rel); }
        public bool IsDir(string rel) { var s = Fs.Stat(rel); return s != null && s.IsDir; }
        public bool Get(string rel, string localFile) { return Fs.Download(rel, localFile); }
        public List<FsEntry> List(string rel) { return Fs.List(rel); }
        public void DeleteFile(string rel) { Fs.Remove(rel, false); }
        public void DeleteDir(string rel) { Fs.Remove(rel, true); }
        public void Rename(string from, string to) { Fs.Move(from, to); }
    }

    // ---------------- connection priority + shared sessions ----------------
    public static class UsbConnectionsV210
    {
        public const string Usb = "usb", Mtp = "mtp";
        static readonly object gate = new object();
        static UsbBridgeFsV210 usb;
        static MtpFsV210 mtp;
        static DateTime mtpCheckedAt = DateTime.MinValue;

        // Self-test hooks replace hardware discovery.
        public static Func<UsbBridgeFsV210> UsbHookForTest;
        public static Func<MtpFsV210> MtpHookForTest;

        public static bool IsUsbKind(string kind) { return kind == Usb || kind == Mtp; }
        public static bool IsUsbState(ConnKindV1438 s) { return s == ConnKindV1438.UsbBridge || s == ConnKindV1438.Mtp; }

        // 1. Direct SD Card  2. USB Bridge (Home Menu)  3. MTP (Sphaira / DBI)  4. Wi-Fi FTP
        public static string Choose(bool sd, bool usbBridge, bool mtpOn, bool ftp)
        {
            if (sd) return "sd";
            if (usbBridge) return Usb;
            if (mtpOn) return Mtp;
            if (ftp) return "ftp";
            return "";
        }

        public static ConnKindV1438 StateFor(string kind)
        {
            switch (kind)
            {
                case "sd": return ConnKindV1438.Sd;
                case Usb: return ConnKindV1438.UsbBridge;
                case Mtp: return ConnKindV1438.Mtp;
                case "ftp": return ConnKindV1438.Ftp;
                default: return ConnKindV1438.Offline;
            }
        }

        public static string Label(ConnKindV1438 s)
        {
            if (s == ConnKindV1438.UsbBridge) return "Switch connected (USB Bridge)";
            if (s == ConnKindV1438.Mtp) return "Switch connected (MTP)";
            return "";
        }

        public static bool Allowed
        {
            get
            {
                if (EmulatorModeV200.On) return false;
                if (Program.SelfTestRunV1422 && UsbHookForTest == null && MtpHookForTest == null) return false;
                return true;
            }
        }

        public static volatile bool NeedsDriver;   // 057E:3010 is plugged in but WinUSB is not bound to it
        public static UsbBridgeFsV210 CurrentUsb { get { lock (gate) return usb; } }
        public static MtpFsV210 CurrentMtp { get { lock (gate) return mtp; } }

        public static UsbBridgeFsV210 FindUsb()
        {
            if (!Allowed) return null;
            lock (gate)
            {
                if (usb != null)
                {
                    if (usb.Alive()) { NeedsDriver = false; return usb; }
                    usb.Client.Dispose(); usb = null;
                }
                UsbBridgeFsV210 found = null;
                if (UsbHookForTest != null) found = UsbHookForTest();
                else if (!Program.SelfTestRunV1422)
                {
                    var paths = WinUsbBridgeV210.FindPaths();
                    bool opened = false;
                    foreach (var path in paths)
                    {
                        IUsbPipeV210 pipe = null;
                        try { pipe = WinUsbBridgeV210.Open(path); } catch { }
                        if (pipe == null) continue;
                        opened = true;
                        var c = new UsbBridgeClientV210(pipe) { DevicePath = path };
                        var fs = new UsbBridgeFsV210(c);
                        if (fs.Alive()) { found = fs; break; }
                        c.Dispose();
                    }
                    NeedsDriver = !opened && WinUsbBridgeV210.NeedsWinUsb(paths);
                }
                if (found == null) return null;
                usb = found;
                try { found.Client.SyncUsers(); } catch { }
                return usb;
            }
        }

        public static MtpFsV210 FindMtp()
        {
            if (!Allowed) return null;
            lock (gate)
            {
                if (mtp != null)
                {
                    if (mtp.Alive()) return mtp;
                    mtp.Dispose(); mtp = null;
                }
                if (MtpHookForTest != null) { mtp = MtpHookForTest(); return mtp; }
                if (Program.SelfTestRunV1422) return null;
                if ((DateTime.UtcNow - mtpCheckedAt).TotalMilliseconds < 3000) return null;
                mtpCheckedAt = DateTime.UtcNow;
                try { mtp = MtpFsV210.Discover(); } catch { mtp = null; }
                return mtp;
            }
        }

        public static RemoteUsbFsV210 FindBest(out string kind)
        {
            kind = "";
            var u = FindUsb();
            if (u != null) { kind = Usb; return u; }
            var m = FindMtp();
            if (m != null) { kind = Mtp; return m; }
            return null;
        }

        public static void Release()
        {
            lock (gate)
            {
                if (usb != null) { usb.Client.Dispose(); usb = null; }
                if (mtp != null) { mtp.Dispose(); mtp = null; }
                mtpCheckedAt = DateTime.MinValue;
            }
        }
    }
}
