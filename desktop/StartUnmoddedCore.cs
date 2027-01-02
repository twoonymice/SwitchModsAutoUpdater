// Start Unmodded + Inject Payload core — MERGED module (Zip #1 UI contract + Zip #2 payload builder / WMI detection).
// Targets Switch Mods Auto-Updater v1.4.36+ (built and verified against v1.4.37, commit d4a28e4).
//
//  - RCM detection: live WMI query (Win32_PnPEntity, USB\VID_0955&PID_7321). Win32_PnPEntity only lists devices that
//    are present right now, so there is no stale-registry fallback that could report RCM after the Switch was unplugged.
//    The same query reads the bound driver Service (WinUSB / libusbK / none) for the driver-state message.
//  - Payload buffer: TegraRcmSmash-compatible layout (length prefix 0x30298, 680-byte header, stack-smash fill of
//    0x4001F000, the 92-byte intermezzo stub at 0xF2A8, user payload at 0x102A8, padded to whole 0x1000 packets,
//    plus one extra zero parity packet when the packet count is even).
//  - Transport (v1.5.3): libusbK (libusbK.dll, bound by the one-click libwdi installer with -t 2). Microsoft WinUSB
//    rejects control transfers larger than 4,096 bytes (ERROR_INVALID_PARAMETER), so the 0x7000-byte Fusée Gelée
//    trigger failed; libusbK supports the full 0x7000-byte control transfer and is what TegraRcmGUI uses.
//    The older overlapped WinUSB transport is kept in the source for reference only.
//  - Device interface: any present device interface whose path contains vid_0955&pid_7321 (SetupAPI, all interface
//    classes), so a WinUSB binding made with Zadig or any other tool works, not only one custom GUID.
//
// Third-party attribution: the 92-byte intermezzo stub (BuiltinIntermezzo) is BUILTIN_INTERMEZZO from TegraRcmSmash
// by rajkosto (https://github.com/rajkosto/TegraRcmSmash), licensed GPL-3.0, reproduced byte-for-byte.
//
// C# 5 only (compiled with the .NET Framework csc.exe together with desktop/*.cs).
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SwitchAutoUpdater
{
    public enum RcmState
    {
        NotDetected,
        Detected
    }

    // Driver bound to the RCM device (USB\VID_0955&PID_7321) in Windows.
    public enum RcmDriverKind
    {
        Disconnected,   // no RCM device present right now
        WinUsbReady,    // WinUSB bound — v1.5.3: NOT usable (WinUSB caps control transfers at 4,096 bytes); offer libusbK install
        LibusbK,        // libusbK bound (what TegraRcmGUI installs) — v1.5.3: the Ready / green state
        NoDriver,       // present but no driver bound (Device Manager code 28)
        OtherDriver,    // present with some other driver
        Unknown         // WMI unavailable
    }

    public class RcmDeviceInfo
    {
        public string DevicePath = "";
        public string Description = "";
        public string InstanceId = "";
        public string Service = "";
        public int ConfigManagerErrorCode = -1;
        public bool ViaInterface;
        public RcmDriverKind Driver = RcmDriverKind.Unknown;
        public RcmState State { get { return RcmState.Detected; } }
        public override string ToString() { return Description.Length > 0 ? Description : "Nintendo Switch in RCM (VID 0955, PID 7321)"; }
    }

    public static class RcmDriverStates
    {
        public const string ZadigUrl = "https://zadig.akeo.ie/";

        public static RcmDriverKind Classify(bool present, string service, int configManagerErrorCode)
        {
            if (!present) return RcmDriverKind.Disconnected;
            string s = (service ?? "").Trim().ToLowerInvariant();
            if (s == "winusb") return RcmDriverKind.WinUsbReady;
            if (s.StartsWith("libusbk", StringComparison.Ordinal)) return RcmDriverKind.LibusbK;
            if (s.StartsWith("libusb0", StringComparison.Ordinal)) return RcmDriverKind.OtherDriver;   // v1.5.3: libusb-win32 is not libusbK
            if (s.Length == 0 || configManagerErrorCode == 28) return RcmDriverKind.NoDriver;
            return RcmDriverKind.OtherDriver;
        }

        public static string ShortName(RcmDriverKind k)
        {
            switch (k)
            {
                case RcmDriverKind.Disconnected: return "Disconnected";
                case RcmDriverKind.WinUsbReady: return "WinUSB bound (needs libusbK)";
                case RcmDriverKind.LibusbK: return "libusbK ready (TegraRcmGUI-compatible)";
                case RcmDriverKind.NoDriver: return "No driver bound";
                case RcmDriverKind.OtherDriver: return "Other driver bound";
                default: return "Unknown";
            }
        }

        // One-line explanation + what to do. Never claims a payload was sent.
        public static string Describe(RcmDriverKind k)
        {
            switch (k)
            {
                case RcmDriverKind.Disconnected:
                    return "No Switch in RCM mode is connected right now.";
                case RcmDriverKind.WinUsbReady:
                    return "Driver: WinUSB is bound, but WinUSB cannot send the 0x7000-byte trigger — click Install APX Driver below to switch to libusbK (TegraRcmGUI-compatible, one-time, no Zadig needed).";
                case RcmDriverKind.LibusbK:
                    return "Driver: libusbK (TegraRcmGUI-compatible) ready — this app can inject payloads.";
                case RcmDriverKind.NoDriver:
                    return "Driver: none bound yet — click Install APX Driver below to install libusbK (TegraRcmGUI-compatible) for APX (VID 0955, PID 7321) in one click (or use Zadig with libusbK).";
                case RcmDriverKind.OtherDriver:
                    return "Driver: another driver is bound — click Install APX Driver below to replace it with libusbK (TegraRcmGUI-compatible, or use Zadig).";
                default:
                    return "Driver: could not be checked (Windows WMI unavailable).";
            }
        }

        // v1.5.3: true when the bound driver is not libusbK (WinUSB, none, other) — the driver panel then offers
        // the one-click libusbK install and the manual Zadig fallback link.
        public static bool NeedsZadig(RcmDriverKind k)
        {
            return k == RcmDriverKind.WinUsbReady || k == RcmDriverKind.NoDriver || k == RcmDriverKind.OtherDriver;
        }

        // v1.5.3: libusbK is the only driver this app injects through.
        public static bool IsReady(RcmDriverKind k) { return k == RcmDriverKind.LibusbK; }
    }

    public static class RcmDetector
    {
        public const string VendorId = "0955";
        public const string ProductId = "7321";
        public const string HardwareIdFragment = "VID_0955&PID_7321";

        // Self-tests (and only self-tests) may substitute detection so no physical Switch is required.
        public static Func<RcmDeviceInfo> DetectHookForTest = null;

        public static bool LooksLikeRcmHardwareId(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf(HardwareIdFragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Live detection through WMI. Returns null when no RCM device is present right now.
        public static RcmDeviceInfo Detect()
        {
            if (DetectHookForTest != null) return DetectHookForTest();
            RcmDeviceInfo info = WmiRcmScan.Query();
            if (info == null) return null;
            try
            {
                string path = UsbInterfacePaths.FindRcmInterfacePath();
                if (!string.IsNullOrEmpty(path)) { info.DevicePath = path; info.ViaInterface = true; }
            }
            catch { }
            return info;
        }

        public static bool IsPresent() { return Detect() != null; }
    }

    // Live enumeration of present PnP devices via WMI (in-box, System.Management is in the default csc.rsp).
    static class WmiRcmScan
    {
        

        public static RcmDeviceInfo Query()
        {
            try
            {
                using (var searcher = new System.Management.ManagementObjectSearcher(
                    @"SELECT Name, PNPDeviceID, Service, ConfigManagerErrorCode, Status FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB\\VID_0955&PID_7321%'"))
                using (var results = searcher.Get())
                {
                    foreach (System.Management.ManagementObject mo in results)
                    {
                        var info = new RcmDeviceInfo();
                        info.Description = "Nintendo Switch in RCM (VID 0955, PID 7321)";
                        try { info.InstanceId = Convert.ToString(mo["PNPDeviceID"]) ?? ""; } catch { }
                        try { object svc = mo["Service"]; info.Service = svc == null ? "" : Convert.ToString(svc); } catch { }
                        try { object code = mo["ConfigManagerErrorCode"]; info.ConfigManagerErrorCode = code == null ? -1 : Convert.ToInt32(code); } catch { }
                        info.Driver = RcmDriverStates.Classify(true, info.Service, info.ConfigManagerErrorCode);
                        return info;
                    }
                }
            }
            catch { }
            return null;
        }
    }

    // SetupAPI device-interface lookup for the RCM (APX) device.
    // v1.5.1 FIX: SetupDiEnumDeviceInterfaces requires a real interface-class GUID. Passing NULL (IntPtr.Zero) for
    // InterfaceClassGuid fails with ERROR_INVALID_PARAMETER (87) on every call, so 1.5.0 never found any path even when
    // WinUSB was bound ("Windows offers no USB device interface for it that this app can open").
    // The interface-class GUIDs are read from the registry: every
    //   HKLM\SYSTEM\CurrentControlSet\Enum\USB\VID_0955&PID_7321\<instance>\Device Parameters
    // value DeviceInterfaceGUIDs (REG_MULTI_SZ) and DeviceInterfaceGUID (REG_SZ) — libwdi / wdi-simple registers its own GUID
    // there, Zadig can register another — plus the standard GUID_DEVINTERFACE_USB_DEVICE as a deduplicated fallback.
    // Each GUID is enumerated with SetupDiGetClassDevs(ref guid, ..., DIGCF_PRESENT | DIGCF_DEVICEINTERFACE) and
    // SetupDiEnumDeviceInterfaces(..., ref guid, ...), and only paths naming vid_0955 & pid_7321 are kept.
    static class UsbInterfacePaths
    {
        const int DIGCF_PRESENT = 0x00000002;
        const int DIGCF_DEVICEINTERFACE = 0x00000010;
        public const string UsbDeviceInterfaceGuid = "A5DCBF10-6530-11D2-901F-00C04FB951ED";   // GUID_DEVINTERFACE_USB_DEVICE
        public const string ApxEnumKey = @"SYSTEM\CurrentControlSet\Enum\USB\VID_0955&PID_7321";

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetClassDevsW")]
        static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true, EntryPoint = "SetupDiEnumDeviceInterfaces")]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, int deviceInterfaceDetailDataSize, out int requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize = offsetof(DevicePath) + sizeof(WCHAR):
        //   64-bit: 8 (4-byte DWORD + 2-byte WCHAR, padded to the struct's 4-byte? -> documented value 8)
        //   32-bit Unicode: 6 (4 + 2). The app is AnyCPU; IntPtr.Size tells which it runs as.
        public static int DetailDataCbSize { get { return DetailDataCbSizeFor(IntPtr.Size); } }
        public static int DetailDataCbSizeFor(int pointerSize) { return pointerSize == 8 ? 8 : 6; }

        // Parses "{GUID}" / "GUID" strings (REG_MULTI_SZ arrives as string[], REG_SZ as string). Invalid entries are skipped.
        public static List<Guid> ParseGuidValues(object value)
        {
            var list = new List<Guid>();
            if (value == null) return list;
            var items = new List<string>();
            var arr = value as string[];
            if (arr != null) items.AddRange(arr);
            else if (value is string) items.Add((string)value);
            else if (value is object[]) { foreach (object o in (object[])value) if (o != null) items.Add(o.ToString()); }
            foreach (string raw in items)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string t = raw.Trim().Trim('{', '}').Trim();
                Guid g;
                try { g = new Guid(t); } catch { continue; }
                if (g == Guid.Empty) continue;
                if (!list.Contains(g)) list.Add(g);
            }
            return list;
        }

        // Test hook: replaces the registry read (returns raw values as the registry would).
        public static Func<List<object>> RegistryValuesHookForTest = null;

        static List<object> ReadRegistryGuidValues()
        {
            var vals = new List<object>();
            if (RegistryValuesHookForTest != null) return RegistryValuesHookForTest() ?? vals;
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ApxEnumKey))
                {
                    if (k == null) return vals;
                    foreach (string sub in k.GetSubKeyNames())
                    {
                        try
                        {
                            using (var dp = k.OpenSubKey(sub + @"\Device Parameters"))
                            {
                                if (dp == null) continue;
                                object multi = dp.GetValue("DeviceInterfaceGUIDs");
                                if (multi != null) vals.Add(multi);
                                object single = dp.GetValue("DeviceInterfaceGUID");
                                if (single != null) vals.Add(single);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return vals;
        }

        // Registry GUIDs first (in registry order), then GUID_DEVINTERFACE_USB_DEVICE; deduplicated.
        public static List<Guid> CandidateInterfaceGuids()
        {
            var list = new List<Guid>();
            foreach (object v in ReadRegistryGuidValues())
                foreach (Guid g in ParseGuidValues(v))
                    if (!list.Contains(g)) list.Add(g);
            var usb = new Guid(UsbDeviceInterfaceGuid);
            if (!list.Contains(usb)) list.Add(usb);
            return list;
        }

        public static List<string> LastGuidsTriedForTest = new List<string>();

        public static List<string> ListPresentInterfacePaths(Guid interfaceClass)
        {
            var list = new List<string>();
            if (interfaceClass == Guid.Empty) return list;   // never enumerate with an empty GUID
            Guid g = interfaceClass;
            IntPtr set = SetupDiGetClassDevs(ref g, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;
            try
            {
                for (int i = 0; i < 20000; i++)
                {
                    var iface = new SP_DEVICE_INTERFACE_DATA();
                    iface.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref iface)) break;
                    int needed;
                    SetupDiGetDeviceInterfaceDetail(set, ref iface, IntPtr.Zero, 0, out needed, IntPtr.Zero);
                    if (needed <= 4) continue;
                    IntPtr detail = Marshal.AllocHGlobal(needed + 2);
                    try
                    {
                        Marshal.WriteInt32(detail, DetailDataCbSize);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref iface, detail, needed, out needed, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(detail.ToInt64() + 4));
                        if (!string.IsNullOrEmpty(path)) list.Add(path);
                    }
                    finally { Marshal.FreeHGlobal(detail); }
                }
            }
            finally { try { SetupDiDestroyDeviceInfoList(set); } catch { } }
            return list;
        }

        public static bool LooksLikeRcmDevicePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            string l = p.ToLowerInvariant();
            return l.Contains("vid_0955") && l.Contains("pid_7321");
        }

        public static List<string> FindRcmInterfacePaths()
        {
            var hits = new List<string>();
            var tried = new List<string>();
            foreach (Guid g in CandidateInterfaceGuids())
            {
                tried.Add(g.ToString("B").ToUpperInvariant());
                List<string> paths;
                try { paths = ListPresentInterfacePaths(g); } catch { continue; }
                foreach (string p in paths)
                    if (LooksLikeRcmDevicePath(p) && !hits.Exists(h => string.Equals(h, p, StringComparison.OrdinalIgnoreCase))) hits.Add(p);
            }
            LastGuidsTriedForTest = tried;
            return hits;
        }

        public static string FindRcmInterfacePath()
        {
            var hits = FindRcmInterfacePaths();
            return hits.Count > 0 ? hits[0] : "";
        }
    }

    public class PayloadChoice
    {
        public string Kind = "";          // hekate | fusee | custom
        public string DisplayName = "";
        public string Path = "";
        public long Size;
        public bool Exists { get { return !string.IsNullOrEmpty(Path) && File.Exists(Path); } }
        public override string ToString()
        {
            if (Kind == "custom") return DisplayName + (Exists ? "  (" + new FileInfo(Path).Length.ToString("N0") + " bytes)" : "  (file not found)");
            return DisplayName + (Exists ? "  (" + new FileInfo(Path).Length.ToString("N0") + " bytes)" : "  (not downloaded yet)");
        }
    }

    public static class InjectPayloadCatalog
    {
        public static string PayloadFolder { get { return Payloads.Folder; } }

        public static List<PayloadChoice> ListDownloaded()
        {
            var list = new List<PayloadChoice>();
            string hekate = FindHekate();
            list.Add(new PayloadChoice { Kind = "hekate", DisplayName = "Hekate (latest downloaded)", Path = hekate ?? "", Size = FileSize(hekate) });
            string fusee = Path.Combine(Payloads.Folder, "fusee.bin");
            list.Add(new PayloadChoice { Kind = "fusee", DisplayName = "Atmosphère fusee.bin", Path = File.Exists(fusee) ? fusee : "", Size = FileSize(fusee) });
            return list;
        }

        public static PayloadChoice Custom(string path)
        {
            return new PayloadChoice { Kind = "custom", DisplayName = "Custom: " + Path.GetFileName(path ?? ""), Path = path ?? "", Size = FileSize(path) };
        }

        public static string FindHekate()
        {
            try
            {
                Payloads.WaitForHekateStartupCheckV2226(4000);
                if (!Directory.Exists(Payloads.Folder)) return null;
                var all = Directory.GetFiles(Payloads.Folder, "hekate_ctcaer_*.bin");
                var std = all.Where(f => Payloads.IsStandardHekateFileNameV2226(f)).ToList();
                if (std.Count > 0)
                {
                    std.Sort((a, b) =>
                    {
                        int c = Payloads.CompareVersionsV2226(Payloads.HekateVersionFromFileNameV2226(b), Payloads.HekateVersionFromFileNameV2226(a));
                        return c != 0 ? c : File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                    });
                    return std[0];
                }
                var fallback = all.Where(f => Path.GetFileName(f).IndexOf("ram8gb", StringComparison.OrdinalIgnoreCase) < 0)
                    .OrderByDescending(f => File.GetLastWriteTimeUtc(f)).ToList();
                return fallback.Count > 0 ? fallback[0] : null;
            }
            catch { return null; }
        }

        static long FileSize(string p)
        {
            try { return !string.IsNullOrEmpty(p) && File.Exists(p) ? new FileInfo(p).Length : 0; } catch { return 0; }
        }

        public static Payloads.Result EnsureDownloaded(Action<string> progress)
        {
            return Payloads.Fetch(progress);
        }
    }

    // TegraRcmSmash-compatible RCM transfer image.
    public static class RcmPayloadFraming
    {
        public const int TotalLength = 0x30298;           // length prefix the bootrom expects
        public const int ChunkSize = 0x1000;
        public const int HeaderPadTo = 680;
        public const uint StackSprayValue = 0x4001F000;   // INTERMEZZO_LOCATION
        public const int StackSprayBytes = 0xF000;
        public const int IntermezzoOffset = 680 + 0xF000; // 0xF2A8
        public const int IntermezzoSize = 92;
        public const int PayloadOffset = 0x102A8;         // user payload lands at IRAM 0x40020000
        public const int MaxTotalSize = 0x30000;          // 192 KiB
        public const int MaxPayloadSize = MaxTotalSize - PayloadOffset;
        // Kept for compatibility with earlier callers: the load block the intermezzo relocates the payload to.
        public const uint PayloadLoadBlock = 0x40020000;

        // 92-byte BUILTIN_INTERMEZZO from TegraRcmSmash (rajkosto), GPL-3.0.
        public static byte[] BuiltinIntermezzo()
        {
            return new byte[]
            {
                0x44, 0x00, 0x9F, 0xE5, 0x01, 0x11, 0xA0, 0xE3, 0x40, 0x20, 0x9F, 0xE5, 0x00, 0x20, 0x42, 0xE0,
                0x08, 0x00, 0x00, 0xEB, 0x01, 0x01, 0xA0, 0xE3, 0x10, 0xFF, 0x2F, 0xE1, 0x00, 0x00, 0xA0, 0xE1,
                0x2C, 0x00, 0x9F, 0xE5, 0x2C, 0x10, 0x9F, 0xE5, 0x02, 0x28, 0xA0, 0xE3, 0x01, 0x00, 0x00, 0xEB,
                0x20, 0x00, 0x9F, 0xE5, 0x10, 0xFF, 0x2F, 0xE1, 0x04, 0x30, 0x90, 0xE4, 0x04, 0x30, 0x81, 0xE4,
                0x04, 0x20, 0x52, 0xE2, 0xFB, 0xFF, 0xFF, 0x1A, 0x1E, 0xFF, 0x2F, 0xE1, 0x20, 0xF0, 0x01, 0x40,
                0x5C, 0xF0, 0x01, 0x40, 0x00, 0x00, 0x02, 0x40, 0x00, 0x00, 0x01, 0x40
            };
        }

        public static byte[] BuildImage(byte[] payload)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            if (payload.Length == 0) throw new InvalidOperationException("The payload file is empty.");
            if (payload.Length > MaxPayloadSize)
                throw new InvalidOperationException("The payload is too large for one RCM transfer (" + payload.Length.ToString("N0") + " bytes; limit " + MaxPayloadSize.ToString("N0") + ").");

            var buf = new List<byte>(MaxTotalSize);
            byte[] prefix = Le32((uint)TotalLength);
            buf.AddRange(prefix);
            while (buf.Count < HeaderPadTo) buf.Add(0);
            byte[] spray = Le32(StackSprayValue);
            for (int i = 0; i < StackSprayBytes / 4; i++) buf.AddRange(spray);
            buf.AddRange(BuiltinIntermezzo());
            while (buf.Count < PayloadOffset) buf.Add(0);
            buf.AddRange(payload);
            if (buf.Count < MaxTotalSize)
            {
                while (buf.Count % ChunkSize != 0) buf.Add(0);
            }
            else if (buf.Count > MaxTotalSize)
            {
                buf.RemoveRange(MaxTotalSize, buf.Count - MaxTotalSize);
            }
            return buf.ToArray();
        }

        public static int ChunkCount(byte[] image) { return image == null ? 0 : image.Length / ChunkSize; }

        // The RCM backend alternates two DMA buffers per packet; the smash must trigger from the higher one.
        // TegraRcmSmash appends one extra zero packet when the packet count is even.
        public static bool NeedsParityPacket(byte[] image) { return (ChunkCount(image) % 2) == 0; }

        public static List<byte[]> ToChunks(byte[] image)
        {
            var chunks = new List<byte[]>();
            if (image == null) return chunks;
            for (int off = 0; off + ChunkSize <= image.Length; off += ChunkSize)
            {
                var c = new byte[ChunkSize];
                Buffer.BlockCopy(image, off, c, 0, ChunkSize);
                chunks.Add(c);
            }
            return chunks;
        }

        static byte[] Le32(uint v)
        {
            return new byte[] { (byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF), (byte)((v >> 24) & 0xFF) };
        }

        public static uint ReadLe32(byte[] buf, int off)
        {
            if (buf == null || off + 4 > buf.Length) return 0;
            return (uint)(buf[off] | (buf[off + 1] << 8) | (buf[off + 2] << 16) | (buf[off + 3] << 24));
        }
    }

    public interface IRcmTransport : IDisposable
    {
        string OpenError { get; }
        bool ReadDeviceId(byte[] buffer16, Action<string> progress);
        bool WriteChunk(byte[] chunk, Action<string> progress);
        bool TriggerExploit(Action<string> progress);
    }

    public class InjectResult
    {
        public bool Ok;
        public bool DeviceSeen;
        public string Message = "";
        public string PayloadPath = "";
        public int BytesSent;
        public bool DeviceIdRead;
        public bool ParityPacketSent;
        public bool TriggerOk;
        public RcmDriverKind Driver = RcmDriverKind.Unknown;
        public List<string> Log = new List<string>();
    }

    public static class PayloadInjector
    {
        // Self-tests substitute a fake transport; production uses libusbK (v1.5.3).
        public static Func<RcmDeviceInfo, IRcmTransport> TransportFactoryForTest = null;

        // v1.5.12: CTCaer's official payload storage (boot_cfg_t at 0x94) — boot straight into Nyx USB Tools → SD Card (UMS).
        public static byte[] PatchHekateForUsbSdMode(byte[] payload)
        {
            if (payload == null) return null;
            byte[] buf = (byte[])payload.Clone();   // cached .bin on disk and the caller's array stay untouched
            if (buf.Length > 0x98)
            {
                buf[0x94] = 0x01;   // BOOT_CFG_AUTOBOOT_EN — Force AutoBoot
                buf[0x95] = 0x00;   // autoboot = 0 — Force go to Nyx menu
                buf[0x96] = 0x00;   // autoboot_list = 0
                buf[0x97] = 0x20;   // EXTRA_CFG_NYX_UMS — Run UMS
                buf[0x98] = 0x00;   // NYX_UMS_SD_CARD — mount SD Card over USB
            }
            return buf;
        }

        // v1.5.12: true only when an SD card is mounted and confirmed missing bootloader/sys/nyx.bin (Nyx can't open USB Tools then).
        public static bool SdMissingNyxV1512(string sdRoot)
        {
            try
            {
                if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) return false;
                return !File.Exists(Path.Combine(sdRoot, "bootloader", "sys", "nyx.bin"));
            }
            catch { return false; }
        }

        // Label / mode for the Hekate USB Tools buttons: unpatched "Inject Hekate" only when a mounted SD lacks nyx.bin.
        public static bool UseUsbToolsModeV1512()
        {
            string root = "";
            try { root = PostHekateSd.FindSdRoot(); } catch { }
            return !SdMissingNyxV1512(root);
        }
        public static string HekateUsbToolsLabelV1512(bool usbTools) { return usbTools ? "Inject Hekate USB Tools" : "Inject Hekate"; }

        public static byte[] LastSentPayloadForTestV1512;   // v1.5.12: bytes last framed for sending (self-tests)

        // v1.5.12: Hekate injected with the in-memory UMS SD-Card patch.
        public static InjectResult InjectHekateUsbSd(string payloadPath, Action<string> progress)
        {
            return InjectCore(payloadPath, progress, true);
        }

        public static InjectResult Inject(string payloadPath, Action<string> progress)
        {
            return InjectCore(payloadPath, progress, false);
        }

        static InjectResult InjectCore(string payloadPath, Action<string> progress, bool usbSdPatchV1512)
        {
            var res = new InjectResult { PayloadPath = payloadPath ?? "" };
            Action<string> log = delegate(string m) { res.Log.Add(m); if (progress != null) progress(m); };
            try
            {
                if (string.IsNullOrEmpty(payloadPath) || !File.Exists(payloadPath))
                {
                    res.Message = "No payload file is selected. Download the payloads first, or browse to a .bin file.";
                    log(res.Message);
                    return res;
                }
                byte[] payload = File.ReadAllBytes(payloadPath);
                if (usbSdPatchV1512) { payload = PatchHekateForUsbSdMode(payload); log("Patched Hekate in memory for USB Tools → SD Card (UMS)."); }   // v1.5.12
                LastSentPayloadForTestV1512 = payload;
                byte[] image = RcmPayloadFraming.BuildImage(payload);
                var chunks = RcmPayloadFraming.ToChunks(image);
                bool parity = RcmPayloadFraming.NeedsParityPacket(image);
                log("Prepared " + Path.GetFileName(payloadPath) + " (" + payload.Length.ToString("N0") + " bytes) as " + chunks.Count + " RCM packets of 0x1000" + (parity ? " plus one parity packet" : "") + ".");

                var device = RcmDetector.Detect();
                if (device == null)
                {
                    res.Driver = RcmDriverKind.Disconnected;
                    res.Message = "No RCM device was detected. Put the Switch into RCM mode first (the detector above must turn green), then inject.";
                    log(res.Message);
                    return res;
                }
                res.DeviceSeen = true;
                res.Driver = device.Driver;
                log("RCM device detected: " + device.Description + " — " + RcmDriverStates.ShortName(device.Driver));

                if (TransportFactoryForTest == null && device.Driver != RcmDriverKind.LibusbK && device.Driver != RcmDriverKind.Unknown)
                {
                    res.Message = "The Switch is in RCM, but no payload was sent. " + RcmDriverStates.Describe(device.Driver);
                    log(res.Message);
                    return res;
                }

                IRcmTransport transport = TransportFactoryForTest != null ? TransportFactoryForTest(device) : LibUsbKRcmTransport.OpenBest(device);
                using (transport)
                {
                    if (!string.IsNullOrEmpty(transport.OpenError))
                    {
                        res.Message = transport.OpenError;
                        log(res.Message);
                        return res;
                    }
                    var id = new byte[16];
                    if (!transport.ReadDeviceId(id, log))
                    {
                        res.Message = "The RCM device did not answer the device-ID read. Unplug the Switch, re-enter RCM, and try again. Nothing was sent.";
                        log(res.Message);
                        return res;
                    }
                    res.DeviceIdRead = true;
                    log("Device ID read (" + BitConverter.ToString(id).Replace("-", "") + "). Sending payload…");
                    foreach (var chunk in chunks)
                    {
                        if (!transport.WriteChunk(chunk, log))
                        {
                            res.Message = "Sending the payload stopped part-way (" + res.BytesSent.ToString("N0") + " bytes sent). The Switch may be patched, the cable may have dropped, or the USB driver stopped responding. Nothing was booted.";
                            log(res.Message);
                            return res;
                        }
                        res.BytesSent += chunk.Length;
                    }
                    if (parity)
                    {
                        if (!transport.WriteChunk(new byte[RcmPayloadFraming.ChunkSize], log))
                        {
                            res.Message = "The payload was sent, but the final parity packet failed. Hold Power for about 12 seconds, re-enter RCM, and try again.";
                            log(res.Message);
                            return res;
                        }
                        res.ParityPacketSent = true;
                        res.BytesSent += RcmPayloadFraming.ChunkSize;
                    }
                    if (!transport.TriggerExploit(log))
                    {
                        res.Message = "The payload was sent, but the final trigger transfer failed. If the screen stays black, hold Power for about 12 seconds, re-enter RCM, and try again.";
                        log(res.Message);
                        return res;
                    }
                    res.TriggerOk = true;
                }
                res.Ok = true;
                res.Message = "Payload sent to the Switch in RCM (" + res.BytesSent.ToString("N0") + " bytes). Watch the Switch screen — Hekate (or the chosen payload) should now appear.";
                log(res.Message);
                return res;
            }
            catch (Exception ex)
            {
                res.Message = "Injection failed: " + ex.Message;
                log(res.Message);
                return res;
            }
        }
    }

    // v1.5.3: libusbK transport (libusbK.dll). libusbK passes the full 0x7000-byte control transfer that triggers
    // Fusée Gelée; Microsoft WinUSB rejects anything over 4,096 bytes with ERROR_INVALID_PARAMETER (87).
    // Calls are synchronous; timeouts come from the PIPE_TRANSFER_TIMEOUT pipe policy.
    public class LibUsbKRcmTransport : IRcmTransport
    {
        public const int IoTimeoutMs = 5000;
        public const int TriggerTimeoutMs = 3000;
        public const int TriggerLength = 0x7000;
        const uint PIPE_TRANSFER_TIMEOUT = 0x03;
        const byte BulkIn = 0x81;
        const byte BulkOut = 0x01;
        const byte ControlPipe = 0x00;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct WINUSB_SETUP_PACKET
        {
            public byte RequestType;
            public byte Request;
            public ushort Value;
            public ushort Index;
            public ushort Length;
        }

        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool LstK_Init(out IntPtr deviceList, uint flags);
        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool LstK_FindByVidPid(IntPtr deviceList, int vid, int pid, out IntPtr devInfo);
        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool LstK_Free(IntPtr deviceList);
        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool UsbK_Init(out IntPtr usbHandle, IntPtr devInfo);
        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool UsbK_Free(IntPtr usbHandle);
        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool UsbK_SetPipePolicy(IntPtr usbHandle, byte pipeId, uint policyType, uint valueLength, ref uint value);
        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool UsbK_ReadPipe(IntPtr usbHandle, byte pipeId, byte[] buffer, uint bufferLength, out uint lengthTransferred, IntPtr overlapped);
        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool UsbK_WritePipe(IntPtr usbHandle, byte pipeId, byte[] buffer, uint bufferLength, out uint lengthTransferred, IntPtr overlapped);
        [DllImport("libusbK.dll", CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        static extern bool UsbK_ControlTransfer(IntPtr usbHandle, WINUSB_SETUP_PACKET setupPacket, byte[] buffer, uint bufferLength, out uint lengthTransferred, IntPtr overlapped);

        IntPtr handle = IntPtr.Zero;
        bool disposed;
        public string OpenError { get; private set; }
        public int LastTriggerError { get; private set; }
        public bool LastTriggerReturned { get; private set; }
        public uint LastTriggerTransferred { get; private set; }

        LibUsbKRcmTransport() { OpenError = ""; }

        // Locates libusbK.dll the way the loader does (exe folder, then System32 / SysWOW64 for this process bitness).
        public static string FindLibUsbKDll()
        {
            try
            {
                string local = Path.Combine(Program.BaseDir ?? ".", "libusbK.dll");
                if (File.Exists(local)) return local;
            }
            catch { }
            try
            {
                string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                string p = Path.Combine(sys, "libusbK.dll");
                if (File.Exists(p)) return p;
            }
            catch { }
            return null;
        }

        public static LibUsbKRcmTransport OpenBest(RcmDeviceInfo device)
        {
            var t = new LibUsbKRcmTransport();
            IntPtr list = IntPtr.Zero;
            try
            {
                if (!LstK_Init(out list, 0) || list == IntPtr.Zero)
                {
                    int e = Marshal.GetLastWin32Error();
                    t.OpenError = "libusbK could not list USB devices (Windows error " + e + "). Unplug the Switch, re-enter RCM, and try again.";
                    return t;
                }
                IntPtr devInfo;
                if (!LstK_FindByVidPid(list, 0x0955, 0x7321, out devInfo) || devInfo == IntPtr.Zero)
                {
                    int e = Marshal.GetLastWin32Error();
                    t.OpenError = "The Switch is in RCM, but libusbK does not see a libusbK-bound APX device (VID 0955, PID 7321; Windows error " + e + "). " +
                        "Click Install APX Driver to bind libusbK (TegraRcmGUI-compatible), then unplug the Switch, re-enter RCM, and inject again.";
                    return t;
                }
                IntPtr h;
                if (!UsbK_Init(out h, devInfo) || h == IntPtr.Zero)
                {
                    int e = Marshal.GetLastWin32Error();
                    t.OpenError = "The Switch is in RCM, but libusbK could not open it (Windows error " + e + "). Unplug the Switch, re-enter RCM, and try again.";
                    return t;
                }
                t.handle = h;
                uint io = IoTimeoutMs, trig = TriggerTimeoutMs;
                UsbK_SetPipePolicy(h, BulkIn, PIPE_TRANSFER_TIMEOUT, 4, ref io);
                UsbK_SetPipePolicy(h, BulkOut, PIPE_TRANSFER_TIMEOUT, 4, ref io);
                UsbK_SetPipePolicy(h, ControlPipe, PIPE_TRANSFER_TIMEOUT, 4, ref trig);
                return t;
            }
            catch (DllNotFoundException)
            {
                t.OpenError = "libusbK.dll is not installed on this PC yet. Click Install APX Driver to install the libusbK driver (TegraRcmGUI-compatible) for APX, then try again.";
                return t;
            }
            catch (BadImageFormatException)
            {
                t.OpenError = "libusbK.dll on this PC does not match this app's " + (Environment.Is64BitProcess ? "64-bit" : "32-bit") + " build. Click Install APX Driver to reinstall the libusbK driver (TegraRcmGUI-compatible), then try again.";
                return t;
            }
            catch (EntryPointNotFoundException ex)
            {
                t.OpenError = "The installed libusbK.dll is too old or incomplete (" + ex.Message + "). Click Install APX Driver to reinstall libusbK, then try again.";
                return t;
            }
            finally
            {
                try { if (list != IntPtr.Zero) LstK_Free(list); } catch { }
            }
        }

        public bool ReadDeviceId(byte[] buffer16, Action<string> progress)
        {
            if (handle == IntPtr.Zero || buffer16 == null || buffer16.Length < 16) return false;
            var buf = new byte[16];
            uint got;
            bool ok = UsbK_ReadPipe(handle, BulkIn, buf, (uint)buf.Length, out got, IntPtr.Zero);
            int err = ok ? 0 : Marshal.GetLastWin32Error();
            if (!ok || got == 0)
            {
                if (progress != null) progress("Device-ID read failed (Windows error " + err + ").");
                return false;
            }
            Buffer.BlockCopy(buf, 0, buffer16, 0, (int)Math.Min(16, got));
            return true;
        }

        public bool WriteChunk(byte[] chunk, Action<string> progress)
        {
            if (handle == IntPtr.Zero || chunk == null) return false;
            uint sent;
            bool ok = UsbK_WritePipe(handle, BulkOut, chunk, (uint)chunk.Length, out sent, IntPtr.Zero);
            int err = ok ? 0 : Marshal.GetLastWin32Error();
            if (!ok || sent != chunk.Length)
            {
                if (progress != null) progress("Packet write failed (" + sent + " of " + chunk.Length + " bytes, Windows error " + err + ").");
                return false;
            }
            return true;
        }

        // Errors that mean the trigger fired and the device reset / disconnected right afterwards.
        public static bool IsExpectedTriggerError(int err)
        {
            return WinUsbRcmTransport.IsExpectedTriggerError(err);
        }

        public bool TriggerExploit(Action<string> progress)
        {
            if (handle == IntPtr.Zero) return false;
            var pkt = new WINUSB_SETUP_PACKET { RequestType = 0x82, Request = 0x00, Value = 0, Index = 0, Length = 0x7000 };
            var buf = new byte[TriggerLength];
            uint got = 0;
            bool ok = UsbK_ControlTransfer(handle, pkt, buf, (uint)buf.Length, out got, IntPtr.Zero);
            int err = ok ? 0 : Marshal.GetLastWin32Error();
            LastTriggerReturned = ok;
            LastTriggerError = err;
            LastTriggerTransferred = got;
            if (ok)
            {
                if (progress != null) progress("Trigger transfer completed (" + got + " bytes, libusbK).");
                return true;
            }
            if (IsExpectedTriggerError(err))
            {
                if (progress != null) progress("Trigger fired (device reset / stopped answering, Windows code " + err + ").");
                return true;
            }
            if (progress != null) progress("Trigger transfer failed with Windows error " + err + " (libusbK, " + got + " bytes transferred).");
            return false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { if (handle != IntPtr.Zero) UsbK_Free(handle); } catch { }
            handle = IntPtr.Zero;
        }
    }

    // Overlapped WinUSB transport.
    public class WinUsbRcmTransport : IRcmTransport
    {
        public const int IoTimeoutMs = 5000;
        public const int TriggerTimeoutMs = 3000;

        const uint GENERIC_READ = 0x80000000;
        const uint GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_READ = 0x00000001;
        const uint FILE_SHARE_WRITE = 0x00000002;
        const uint OPEN_EXISTING = 3;
        const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        const int ERROR_IO_PENDING = 997;
        const uint WAIT_OBJECT_0 = 0;
        const uint WAIT_TIMEOUT = 258;

        IntPtr fileHandle = new IntPtr(-1);
        IntPtr handle = IntPtr.Zero;
        byte bulkOut = 0x01;
        byte bulkIn = 0x81;
        bool disposed;
        public int LastTriggerError { get; private set; }
        public bool LastTriggerReturned { get; private set; }

        public string OpenError { get; private set; }

        [StructLayout(LayoutKind.Sequential)]
        public struct OVERLAPPED
        {
            public IntPtr Internal;
            public IntPtr InternalHigh;
            public uint Offset;
            public uint OffsetHigh;
            public IntPtr hEvent;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINUSB_SETUP_PACKET
        {
            public byte RequestType;
            public byte Request;
            public ushort Value;
            public ushort Index;
            public ushort Length;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINUSB_PIPE_INFORMATION
        {
            public int PipeType;
            public byte PipeId;
            public ushort MaximumPacketSize;
            public byte Interval;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateEvent(IntPtr attributes, bool manualReset, bool initialState, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CancelIo(IntPtr handle);

        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_Initialize(IntPtr deviceHandle, out IntPtr interfaceHandle);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_Free(IntPtr interfaceHandle);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_QueryPipe(IntPtr interfaceHandle, byte alternateInterfaceNumber, byte pipeIndex, out WINUSB_PIPE_INFORMATION pipeInformation);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_ReadPipe(IntPtr interfaceHandle, byte pipeId, byte[] buffer, int bufferLength, out int lengthTransferred, ref OVERLAPPED overlapped);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_WritePipe(IntPtr interfaceHandle, byte pipeId, byte[] buffer, int bufferLength, out int lengthTransferred, ref OVERLAPPED overlapped);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_ControlTransfer(IntPtr interfaceHandle, WINUSB_SETUP_PACKET setupPacket, byte[] buffer, int bufferLength, out int lengthTransferred, ref OVERLAPPED overlapped);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_GetOverlappedResult(IntPtr interfaceHandle, ref OVERLAPPED overlapped, out int numberOfBytesTransferred, bool wait);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_AbortPipe(IntPtr interfaceHandle, byte pipeId);

        public static int OverlappedStructSize { get { return Marshal.SizeOf(typeof(OVERLAPPED)); } }

        WinUsbRcmTransport() { OpenError = ""; }

        // Tries every present interface path that names the RCM device and keeps the first one WinUSB can open.
        public static WinUsbRcmTransport OpenBest(RcmDeviceInfo device)
        {
            var paths = new List<string>();
            try { paths = UsbInterfacePaths.FindRcmInterfacePaths(); } catch { }
            if (device != null && !string.IsNullOrEmpty(device.DevicePath) && !paths.Contains(device.DevicePath)) paths.Insert(0, device.DevicePath);
            if (paths.Count == 0)
            {
                var t0 = new WinUsbRcmTransport();
                t0.OpenError = "The Switch is in RCM, but Windows offers no USB device interface for it that this app can open. " +
                    (device != null ? RcmDriverStates.Describe(device.Driver) + " " : "") +
                    "Bind the APX device (VID 0955, PID 7321) to WinUSB with Zadig (https://zadig.akeo.ie/), re-enter RCM, and try again.";
                return t0;
            }
            WinUsbRcmTransport last = null;
            foreach (string p in paths)
            {
                var t = new WinUsbRcmTransport();
                t.Open(p);
                if (string.IsNullOrEmpty(t.OpenError)) { if (last != null) last.Dispose(); return t; }
                if (last != null) last.Dispose();
                last = t;
            }
            return last;
        }

        void Open(string path)
        {
            try
            {
                fileHandle = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                if (fileHandle == IntPtr.Zero || fileHandle == new IntPtr(-1))
                {
                    OpenError = DriverHint(Marshal.GetLastWin32Error());
                    return;
                }
                IntPtr h;
                if (!WinUsb_Initialize(fileHandle, out h) || h == IntPtr.Zero)
                {
                    OpenError = DriverHint(Marshal.GetLastWin32Error());
                    return;
                }
                handle = h;
                DiscoverPipes();
            }
            catch (DllNotFoundException)
            {
                OpenError = "WinUSB is not available on this Windows install, so the app cannot send a payload from this PC.";
            }
            catch (Exception ex)
            {
                OpenError = "Could not open the RCM device: " + ex.Message;
            }
        }

        void DiscoverPipes()
        {
            try
            {
                for (byte i = 0; i < 16; i++)
                {
                    WINUSB_PIPE_INFORMATION info;
                    if (!WinUsb_QueryPipe(handle, 0, i, out info)) break;
                    if (info.PipeType != 2) continue;
                    if ((info.PipeId & 0x80) != 0) bulkIn = info.PipeId; else bulkOut = info.PipeId;
                }
            }
            catch { }
        }

        static string DriverHint(int win32Error)
        {
            return "The Switch is in RCM, but Windows would not open it through WinUSB (Windows error " + win32Error + "), so no payload was sent. " +
                   "Bind the APX device (VID 0955, PID 7321) to WinUSB with Zadig (https://zadig.akeo.ie/), then unplug the Switch, re-enter RCM, and inject again.";
        }

        delegate bool OverlappedOp(ref OVERLAPPED ov, out int transferred);

        // Runs one overlapped WinUSB operation to completion with a timeout.
        bool RunOverlapped(OverlappedOp op, byte pipeForAbort, int timeoutMs, out int transferred, out int error)
        {
            transferred = 0;
            error = 0;
            IntPtr ev = CreateEvent(IntPtr.Zero, true, false, null);
            if (ev == IntPtr.Zero) { error = Marshal.GetLastWin32Error(); return false; }
            try
            {
                var ov = new OVERLAPPED();
                ov.hEvent = ev;
                int immediate;
                bool started = op(ref ov, out immediate);
                if (started)
                {
                    // Completed synchronously; still ask for the transferred count.
                    int got;
                    if (WinUsb_GetOverlappedResult(handle, ref ov, out got, false)) { transferred = got; return true; }
                    transferred = immediate;
                    return true;
                }
                int err = Marshal.GetLastWin32Error();
                if (err != ERROR_IO_PENDING) { error = err; return false; }
                uint w = WaitForSingleObject(ev, (uint)timeoutMs);
                if (w == WAIT_TIMEOUT)
                {
                    try { if (pipeForAbort != 0) WinUsb_AbortPipe(handle, pipeForAbort); } catch { }
                    try { CancelIo(fileHandle); } catch { }
                    int dummy;
                    WinUsb_GetOverlappedResult(handle, ref ov, out dummy, true);   // wait for the cancellation to finish before freeing
                    error = 121;   // ERROR_SEM_TIMEOUT
                    return false;
                }
                if (w != WAIT_OBJECT_0) { error = Marshal.GetLastWin32Error(); return false; }
                int n;
                if (!WinUsb_GetOverlappedResult(handle, ref ov, out n, false))
                {
                    error = Marshal.GetLastWin32Error();
                    return false;
                }
                transferred = n;
                return true;
            }
            finally
            {
                try { CloseHandle(ev); } catch { }
            }
        }

        public bool ReadDeviceId(byte[] buffer16, Action<string> progress)
        {
            if (handle == IntPtr.Zero || buffer16 == null || buffer16.Length < 16) return false;
            var buf = new byte[16];
            int got, err;
            byte pipe = bulkIn;
            bool ok = RunOverlapped(delegate(ref OVERLAPPED ov, out int t) { return WinUsb_ReadPipe(handle, pipe, buf, buf.Length, out t, ref ov); }, bulkIn, IoTimeoutMs, out got, out err);
            if (!ok || got <= 0)
            {
                if (progress != null) progress("Device-ID read failed (Windows error " + err + ").");
                return false;
            }
            Buffer.BlockCopy(buf, 0, buffer16, 0, Math.Min(16, got));
            return true;
        }

        public bool WriteChunk(byte[] chunk, Action<string> progress)
        {
            if (handle == IntPtr.Zero || chunk == null) return false;
            int sent, err;
            byte pipe = bulkOut;
            byte[] data = chunk;
            bool ok = RunOverlapped(delegate(ref OVERLAPPED ov, out int t) { return WinUsb_WritePipe(handle, pipe, data, data.Length, out t, ref ov); }, bulkOut, IoTimeoutMs, out sent, out err);
            if (!ok || sent != chunk.Length)
            {
                if (progress != null) progress("Packet write failed (" + sent + " of " + chunk.Length + " bytes, Windows error " + err + ").");
                return false;
            }
            return true;
        }

        // Errors that mean the trigger fired and the device reset / disconnected right afterwards.
        public static bool IsExpectedTriggerError(int err)
        {
            return err == 31     // ERROR_GEN_FAILURE
                || err == 121    // ERROR_SEM_TIMEOUT (device stopped answering because it is running the payload)
                || err == 433    // ERROR_NO_SUCH_DEVICE
                || err == 995    // ERROR_OPERATION_ABORTED
                || err == 1167;  // ERROR_DEVICE_NOT_CONNECTED
        }

        public bool TriggerExploit(Action<string> progress)
        {
            if (handle == IntPtr.Zero) return false;
            var pkt = new WINUSB_SETUP_PACKET { RequestType = 0x82, Request = 0, Value = 0, Index = 0, Length = 0x7000 };
            var buf = new byte[0x7000];
            int got, err;
            bool ok = RunOverlapped(delegate(ref OVERLAPPED ov, out int t) { return WinUsb_ControlTransfer(handle, pkt, buf, buf.Length, out t, ref ov); }, 0, TriggerTimeoutMs, out got, out err);
            LastTriggerReturned = ok;
            LastTriggerError = err;
            if (ok)
            {
                if (progress != null) progress("Trigger transfer completed.");
                return true;
            }
            // Our own wait timeout (121) is also treated as the expected 'device stopped answering' case.
            if (IsExpectedTriggerError(err))
            {
                if (progress != null) progress("Trigger fired (device reset / stopped answering, Windows code " + err + ").");
                return true;
            }
            if (progress != null) progress("Trigger transfer failed with Windows error " + err + ".");
            return false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { if (handle != IntPtr.Zero) WinUsb_Free(handle); } catch { }
            try { if (fileHandle != IntPtr.Zero && fileHandle != new IntPtr(-1)) CloseHandle(fileHandle); } catch { }
            handle = IntPtr.Zero;
            fileHandle = new IntPtr(-1);
        }
    }

    public class SdWatchResult
    {
        public bool Found;
        public string Root = "";
        public List<StarterEssential> Essentials = new List<StarterEssential>();
        public List<string> MissingNames = new List<string>();
        public string Message = "";
        public bool AllEssentialsInstalled { get { return Found && MissingNames.Count == 0; } }
    }

    public static class PostHekateSd
    {
        public static Func<string> SdRootHookForTest = null;

        public static string FindSdRoot()
        {
            if (SdRootHookForTest != null) return SdRootHookForTest() ?? "";
            try
            {
                string root = OpenSdCard.FindLocalSdRoot(AppSettings.Load(), "");
                return root ?? "";
            }
            catch { return ""; }
        }

        public static SdWatchResult Inspect(string root)
        {
            var res = new SdWatchResult { Root = root ?? "" };
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                res.Message = "No Switch SD card is mounted on this PC yet.";
                return res;
            }
            res.Found = true;
            try
            {
                res.Essentials = StarterEssentials.Detect(new SdPushTarget(root));
                foreach (var e in res.Essentials)
                    if (!e.Installed) res.MissingNames.Add(e.Name);
            }
            catch (Exception ex) { res.Message = "The SD card appeared, but reading it failed: " + ex.Message; return res; }
            res.Message = res.MissingNames.Count == 0
                ? "SD card detected at " + root + " — every Starter Essential is already installed."
                : "SD card detected at " + root + " — missing Starter Essentials: " + string.Join(", ", res.MissingNames.ToArray()) + ".";
            return res;
        }
    }

    public class ApxDriverInstallResult
    {
        public bool Ok;
        public bool Cancelled;
        public int ExitCode;
        public string Message = "";
    }

    // v1.5.0: One-click driver installer (v1.5.3: installs libusbK, -t 2) for Nintendo Switch APX (VID 0955, PID 7321)
    // powered by official libwdi wdi-simple.exe (LGPL-3.0, redistributed by Raspberry Pi Ltd).
    public static class ApxDriverInstaller
    {
        public const string WdiSimpleUrl = "https://raw.githubusercontent.com/raspberrypi/usbboot/master/win32/redist/wdi-simple.exe";
        public const string WdiSimpleSha256 = "e5c3c51396e5aeacc5b63d2991623894eb5a6a8981b7aef680e1d0d8af8a4387";
        public static Func<Action<string>, ApxDriverInstallResult> InstallHookForTest = null;

        public static string CachedExePath
        {
            get { return Path.Combine(Program.BaseDir, "tools", "wdi-simple.exe"); }
        }

        public static string BuildArguments(string destDir)
        {
            string d = string.IsNullOrEmpty(destDir) ? Path.Combine(Path.GetTempPath(), "SwitchAutoUpdater_apx_driver") : destDir;
            return "-n \"APX\" -m \"Nintendo\" -v 0x0955 -p 0x7321 -t 2 -d \"" + d + "\" -s";   // v1.5.3: -t 2 = libusbK
        }

        static string ComputeSha256(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        // v2.1.0: WinUSB (-t 0) for the SwitchUpdater USB Bridge.
        public static string BuildUsbBridgeArgumentsV210(string destDir)
        {
            string d = string.IsNullOrEmpty(destDir) ? Path.Combine(Path.GetTempPath(), "SwitchAutoUpdater_usbbridge_driver") : destDir;
            return "-n \"SwitchUpdater USB Bridge\" -m \"Nintendo\" -v 0x057E -p 0x3010 -t 0 -d \"" + d + "\" -s";
        }

        public static ApxDriverInstallResult InstallUsbBridgeWinUsbV210(Action<string> progress)
        {
            if (InstallHookForTest != null) return InstallHookForTest(progress) ?? new ApxDriverInstallResult { Ok = false, Message = "Hook returned null." };
            string workDir = Path.Combine(Path.GetTempPath(), "SwitchAutoUpdater_usbbridge_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            return RunWdiV210(progress, workDir, BuildUsbBridgeArgumentsV210(workDir),
                "Waiting for Windows administrator prompt to install WinUSB for the USB Bridge…",
                "Installing WinUSB driver for SwitchUpdater USB Bridge (VID 057E, PID 3010)…",
                "USB Bridge driver installed! Connecting over USB…",
                "Driver installer timed out after 90 seconds. Unplug and replug the Switch, then try again.",
                "Make sure the Switch is on the Home Menu with USB plugged in, then try again.");
        }

        static string EnsureWdiSimple(Action<string> progress)
        {
            string exe = CachedExePath;
            if (File.Exists(exe))
            {
                try
                {
                    if (string.Equals(ComputeSha256(exe), WdiSimpleSha256, StringComparison.OrdinalIgnoreCase))
                        return exe;
                }
                catch { }
            }
            if (progress != null) progress("Downloading official libwdi driver helper…");
            string dir = Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = exe + ".tmp";
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(WdiSimpleUrl);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 120000;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var fs = File.Create(tmp))
                s.CopyTo(fs);
            string got = ComputeSha256(tmp);
            if (!string.Equals(got, WdiSimpleSha256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(tmp); } catch { }
                throw new InvalidOperationException("Downloaded wdi-simple.exe failed SHA-256 verification.");
            }
            if (File.Exists(exe)) File.Delete(exe);
            File.Move(tmp, exe);
            return exe;
        }

        public static ApxDriverInstallResult InstallLibusbK(Action<string> progress)
        {
            if (InstallHookForTest != null) return InstallHookForTest(progress) ?? new ApxDriverInstallResult { Ok = false, Message = "Hook returned null." };
            string workDir = Path.Combine(Path.GetTempPath(), "SwitchAutoUpdater_apx_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            return RunWdiV210(progress, workDir, BuildArguments(workDir),
                "Waiting for Windows administrator prompt to install libusbK for APX…",
                "Installing libusbK driver (TegraRcmGUI-compatible) for Nintendo APX (VID 0955, PID 7321)…",
                "libusbK APX driver installed! Re-checking RCM connection…",
                "Driver installer timed out after 90 seconds. Try unplugging/replugging or use Zadig below.",
                "Make sure the Switch is in RCM, or use Zadig (manual fallback).");
        }

        // Shared wdi-simple + UAC flow for the APX and USB Bridge driver installers.
        static ApxDriverInstallResult RunWdiV210(Action<string> progress, string workDir, string args, string waitMsg, string runMsg, string okMsg, string timeoutMsg, string failHint)
        {
            try
            {
                string exe = EnsureWdiSimple(progress);
                Directory.CreateDirectory(workDir);
                if (progress != null) progress(waitMsg);
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                        return new ApxDriverInstallResult { Ok = false, ExitCode = -1, Message = "Could not launch the driver installer." };
                    if (progress != null) progress(runMsg);
                    if (!proc.WaitForExit(90000))
                    {
                        try { proc.Kill(); } catch { }
                        return new ApxDriverInstallResult { Ok = false, ExitCode = -2, Message = timeoutMsg };
                    }
                    int code = proc.ExitCode;
                    if (code == 0)
                        return new ApxDriverInstallResult { Ok = true, ExitCode = 0, Message = okMsg };
                    return new ApxDriverInstallResult { Ok = false, ExitCode = code, Message = "Driver installer returned code " + code + ". " + failHint };
                }
            }
            catch (Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223)
                    return new ApxDriverInstallResult { Ok = false, Cancelled = true, ExitCode = 1223, Message = "Driver install cancelled at the Windows admin prompt." };
                return new ApxDriverInstallResult { Ok = false, ExitCode = wex.NativeErrorCode, Message = "Driver install failed: " + wex.Message };
            }
            catch (Exception ex)
            {
                return new ApxDriverInstallResult { Ok = false, ExitCode = -1, Message = "Driver install failed: " + ex.Message };
            }
            finally
            {
                try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
            }
        }
    }

    public static class StartUnmoddedAssets
    {
        public const string JigAnimResource = "rcm_jig_anim.gif";            // v1.5.1
        public const string PaperclipAnimResource = "rcm_paperclip_anim.gif";   // v1.5.1

        public static byte[] ReadEmbeddedBytesV151(string resourceName)
        {
            try
            {
                using (var src = typeof(StartUnmoddedAssets).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (src == null) return null;
                    var ms = new MemoryStream();
                    src.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        // v1.5.1: fully composited GIF frames (same decoder as the animated Discord avatar badge).
        public static System.Windows.Media.Imaging.BitmapSource[] DecodeEmbeddedGifV151(string resourceName, out int[] delaysMs)
        {
            delaysMs = null;
            byte[] data = ReadEmbeddedBytesV151(resourceName);
            if (data == null) return null;
            try { return MainWindow.DecodeGifBytesV151(data, out delaysMs); }
            catch { delaysMs = null; return null; }
        }

        public const string JigPhotoResource = "rcm_jig_photo.jpg";
        public const string PaperclipPhotoResource = "rcm_paperclip_photo.jpg";

        public static System.Windows.Media.Imaging.BitmapSource LoadEmbeddedPhoto(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName)) return null;
            try
            {
                var asm = typeof(StartUnmoddedAssets).Assembly;
                using (var s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s == null) return null;
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    ms.Position = 0;
                    var bi = new System.Windows.Media.Imaging.BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bi.StreamSource = ms;
                    bi.EndInit();
                    bi.Freeze();
                    return bi.PixelWidth > 0 && bi.PixelHeight > 0 ? bi : null;
                }
            }
            catch { return null; }
        }
    }

}
