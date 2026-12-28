// v2.1.0: MTP transport for Sphaira / DBI over Windows Portable Devices (WPD).
// Explicit COM interop only, so the app stays a single standalone .exe.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class MtpStorageV210
    {
        public string Id = "", Label = "";
        public List<string> RootNames = new List<string>();
    }

    public class MtpDeviceV210
    {
        public string Id = "", FriendlyName = "", Description = "", Manufacturer = "";
        public List<MtpStorageV210> Storages = new List<MtpStorageV210>();
    }

    public static class MtpFilterV210
    {
        static readonly string[] PhoneWords = { "iphone", "ipad", "ipod", "apple", "android", "samsung", "galaxy", "pixel", "google", "xiaomi", "redmi", "oneplus", "motorola", "huawei", "honor", "oppo", "vivo", "nokia", "sony", "xperia", "lg ", "htc", "kindle", "amazon", "camera", "canon", "nikon", "gopro", "phone" };
        static readonly string[] PhoneVids = { "vid_05ac", "vid_18d1", "vid_04e8", "vid_2717", "vid_22b8", "vid_12d1", "vid_2a70", "vid_1004", "vid_0fce", "vid_0bb4", "vid_22d9", "vid_2d95", "vid_1949" };
        static readonly string[] NotSdWords = { "install", "nand", "system", "user", "contents", "album", "save", "game", "mount", "devnull", "speed", "usb", "romfs", "safe" };

        static string Text(MtpDeviceV210 d) { return ((d.FriendlyName ?? "") + " " + (d.Description ?? "") + " " + (d.Manufacturer ?? "") + " ").ToLowerInvariant(); }

        // Only Nintendo Switch MTP responders (Sphaira, DBI, Haze) are ever opened.
        public static bool IsSwitchDevice(MtpDeviceV210 d)
        {
            if (d == null) return false;
            string t = Text(d), id = (d.Id ?? "").ToLowerInvariant();
            foreach (var v in PhoneVids) if (id.Contains(v)) return false;
            foreach (var w in PhoneWords) if (t.Contains(w)) return false;
            if (id.Contains("vid_057e")) return true;
            return t.Contains("nintendo") || t.Contains("sphaira") || t.Contains("haze") || Regex.IsMatch(t, @"\b(switch|dbi)\b");
        }

        public static bool IsSdLabel(string label)
        {
            string l = (label ?? "").ToLowerInvariant();
            foreach (var w in NotSdWords) if (l.Contains(w)) return false;
            return l.Contains("sd card") || l.Contains("sdcard") || l.Contains("microsd") || l.Contains("sdmc") || Regex.IsMatch(l, @"\bsd\b");
        }

        static bool Excluded(string label)
        {
            string l = (label ?? "").ToLowerInvariant();
            foreach (var w in NotSdWords) if (l.Contains(w)) return true;
            return false;
        }

        public static bool HasSwitchRoot(MtpStorageV210 s)
        {
            return s != null && s.RootNames != null && s.RootNames.Any(n => string.Equals(n, "atmosphere", StringComparison.OrdinalIgnoreCase) || string.Equals(n, "ultimate", StringComparison.OrdinalIgnoreCase));
        }

        public static bool MayBeSd(string label) { return !Excluded(label); }

        public static MtpStorageV210 PickStorage(MtpDeviceV210 d)
        {
            if (!IsSwitchDevice(d) || d.Storages == null) return null;
            var ok = d.Storages.Where(s => s != null && !Excluded(s.Label)).ToList();
            var best = ok.FirstOrDefault(s => HasSwitchRoot(s) && IsSdLabel(s.Label));
            if (best != null) return best;
            best = ok.FirstOrDefault(HasSwitchRoot);
            if (best != null) return best;
            return ok.FirstOrDefault(s => IsSdLabel(s.Label));
        }
    }

    // Object-tree operations of one MTP storage (WPD on Windows, an in-memory tree in self-tests).
    public class MtpNodeV210 { public string Id, Name; public bool IsDir; public long Size; public DateTime Modified; }

    public interface IMtpBackendV210 : IDisposable
    {
        string RootId { get; }
        string DeviceName { get; }
        bool Present();
        List<MtpNodeV210> Children(string parentId);
        void Read(string id, long offset, long count, Stream dst);
        string CreateFile(string parentId, string name, Stream src, long length);
        string CreateFolder(string parentId, string name);
        void Delete(string id);
        bool Rename(string id, string newName);
        bool MoveTo(string id, string parentId);
    }

    public sealed class MtpFsV210 : RemoteUsbFsV210, IDisposable
    {
        public const string Description = "MTP (Sphaira / DBI)";
        public readonly IMtpBackendV210 Backend;
        readonly Dictionary<string, KeyValuePair<DateTime, List<MtpNodeV210>>> nodes = new Dictionary<string, KeyValuePair<DateTime, List<MtpNodeV210>>>();
        string rangeId; byte[] rangeData;

        public MtpFsV210(IMtpBackendV210 b) { Backend = b; CacheMs = 4000; }
        public override string Kind { get { return "mtp"; } }
        public override string Describe() { return Description; }
        public override bool Alive() { try { return Backend.Present(); } catch { return false; } }
        public void Dispose() { lock (Gate) { try { Backend.Dispose(); } catch { } } }

        public static MtpFsV210 Discover()
        {
            var b = WpdBackendV210.Discover();
            return b == null ? null : new MtpFsV210(b);
        }

        protected override void InvalidateCore() { nodes.Clear(); rangeId = null; rangeData = null; }

        List<MtpNodeV210> Kids(string id)
        {
            KeyValuePair<DateTime, List<MtpNodeV210>> hit;
            if (nodes.TryGetValue(id, out hit) && (DateTime.UtcNow - hit.Key).TotalMilliseconds < CacheMs) return hit.Value;
            var l = Backend.Children(id) ?? new List<MtpNodeV210>();
            nodes[id] = new KeyValuePair<DateTime, List<MtpNodeV210>>(DateTime.UtcNow, l);
            return l;
        }

        MtpNodeV210 Find(string rel)
        {
            var cur = new MtpNodeV210 { Id = Backend.RootId, Name = "", IsDir = true };
            if (rel.Length == 0) return cur;
            foreach (var part in rel.Split('/'))
            {
                if (!cur.IsDir) return null;
                cur = Kids(cur.Id).FirstOrDefault(n => string.Equals(n.Name, part, StringComparison.OrdinalIgnoreCase));
                if (cur == null) return null;
            }
            return cur;
        }

        static FsEntry Entry(MtpNodeV210 n) { return new FsEntry { Name = n.Name, IsDir = n.IsDir, Size = n.IsDir ? 0 : n.Size, Modified = n.Modified }; }

        protected override List<FsEntry> ListCore(string dir)
        {
            var n = Find(dir);
            if (n == null || !n.IsDir) return new List<FsEntry>();
            return Kids(n.Id).Where(k => !string.Equals(k.Name, "emuMMC", StringComparison.OrdinalIgnoreCase)).Select(Entry).ToList();
        }

        protected override FsEntry StatCore(string rel) { var n = Find(rel); return n == null ? null : Entry(n); }

        protected override void ReadCore(string rel, long offset, long count, Stream dst)
        {
            var n = Find(rel);
            if (n == null || n.IsDir) throw new FileNotFoundException("Not found over MTP: " + rel);
            if (offset >= n.Size && n.Size > 0) return;
            // Small metadata reads of the same file reuse one transfer.
            if (offset > 0 && n.Size <= 16L * 1024 * 1024)
            {
                if (rangeId != n.Id || rangeData == null)
                {
                    using (var ms = new MemoryStream()) { Backend.Read(n.Id, 0, long.MaxValue, ms); rangeData = ms.ToArray(); rangeId = n.Id; }
                }
                int take = (int)Math.Max(0, Math.Min(count, rangeData.Length - offset));
                if (take > 0) dst.Write(rangeData, (int)offset, take);
                return;
            }
            Backend.Read(n.Id, offset, count, dst);
        }

        MtpNodeV210 Parent(string rel)
        {
            var p = Find(UsbPathV210.DirOf(rel));
            if (p == null || !p.IsDir) throw new DirectoryNotFoundException("Folder not found over MTP: " + UsbPathV210.DirOf(rel));
            return p;
        }

        protected override void WriteCore(string rel, Stream src, long length)
        {
            var parent = Parent(rel);
            string name = UsbPathV210.NameOf(rel);
            var old = Find(rel);
            if (old != null && old.IsDir) throw new IOException("A folder with that name already exists: " + rel);
            try
            {
                if (old == null) { Backend.CreateFile(parent.Id, name, src, length); return; }
                // Upload beside the old file first, so a failed transfer never loses it.
                string tmpName = name + ".sua_mtp_tmp";
                var stale = Kids(parent.Id).FirstOrDefault(k => string.Equals(k.Name, tmpName, StringComparison.OrdinalIgnoreCase));
                if (stale != null) Backend.Delete(stale.Id);
                long start = src.Position;
                string tmpId = Backend.CreateFile(parent.Id, tmpName, src, length);
                Backend.Delete(old.Id);
                bool renamed = false;
                try { renamed = Backend.Rename(tmpId, name); } catch { }
                if (!renamed)
                {
                    src.Position = start;
                    Backend.CreateFile(parent.Id, name, src, length);
                    Backend.Delete(tmpId);
                }
            }
            finally { InvalidateCore(); }
        }

        protected override void MkDirCore(string rel)
        {
            var cur = new MtpNodeV210 { Id = Backend.RootId, Name = "", IsDir = true };
            try
            {
                foreach (var part in rel.Split('/'))
                {
                    var next = Kids(cur.Id).FirstOrDefault(k => string.Equals(k.Name, part, StringComparison.OrdinalIgnoreCase));
                    if (next == null)
                    {
                        string id = Backend.CreateFolder(cur.Id, part);
                        nodes.Remove(cur.Id);
                        next = Kids(cur.Id).FirstOrDefault(k => k.Id == id || string.Equals(k.Name, part, StringComparison.OrdinalIgnoreCase));
                        if (next == null) throw new IOException("Could not create folder over MTP: " + rel);
                    }
                    if (!next.IsDir) throw new IOException("A file is in the way of " + rel);
                    cur = next;
                }
            }
            finally { InvalidateCore(); }
        }

        protected override void DeleteCore(string rel, bool dir)
        {
            var n = Find(rel);
            if (n == null) return;
            try { Backend.Delete(n.Id); } finally { InvalidateCore(); }
        }

        protected override bool MoveCore(string from, string to, bool dir)
        {
            var n = Find(from);
            if (n == null) return false;
            string a = UsbPathV210.DirOf(from), b = UsbPathV210.DirOf(to);
            string an = UsbPathV210.NameOf(from), bn = UsbPathV210.NameOf(to);
            try
            {
                if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return Backend.Rename(n.Id, bn);
                if (string.Equals(an, bn, StringComparison.Ordinal)) return Backend.MoveTo(n.Id, Parent(to).Id);
                return false;
            }
            catch { return false; }
            finally { InvalidateCore(); }
        }
    }

    // ---------------- WPD COM ----------------
    [StructLayout(LayoutKind.Sequential)]
    public struct WpdKeyV210
    {
        public Guid fmtid; public uint pid;
        public WpdKeyV210(string g, uint p) { fmtid = new Guid(g); pid = p; }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct WpdPropVariantV210
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr ptr;
        [FieldOffset(8)] public double dbl;
        [FieldOffset(8)] public long i64;
    }

    [ComImport, Guid("a1567595-4c2f-4574-a6fa-ecef917b9a40"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDeviceManager
    {
        [PreserveSig] int GetDevices(IntPtr ids, ref uint count);
        [PreserveSig] int RefreshDeviceList();
        [PreserveSig] int GetDeviceFriendlyName([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr buf, ref uint len);
        [PreserveSig] int GetDeviceDescription([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr buf, ref uint len);
        [PreserveSig] int GetDeviceManufacturer([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr buf, ref uint len);
    }

    [ComImport, Guid("625e2df8-6392-4cf0-9ad1-3cfa5f17775c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDevice
    {
        [PreserveSig] int Open([MarshalAs(UnmanagedType.LPWStr)] string id, IPortableDeviceValues clientInfo);
        [PreserveSig] int SendCommand(uint flags, IPortableDeviceValues p, out IPortableDeviceValues r);
        [PreserveSig] int Content(out IPortableDeviceContent content);
        [PreserveSig] int Capabilities(out IntPtr caps);
        [PreserveSig] int Cancel();
        [PreserveSig] int Close();
    }

    [ComImport, Guid("6a96ed84-7c73-4480-9938-bf5af477d426"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDeviceContent
    {
        [PreserveSig] int EnumObjects(uint flags, [MarshalAs(UnmanagedType.LPWStr)] string parent, IPortableDeviceValues filter, out IEnumPortableDeviceObjectIDs e);
        [PreserveSig] int Properties(out IPortableDeviceProperties props);
        [PreserveSig] int Transfer(out IPortableDeviceResources res);
        [PreserveSig] int CreateObjectWithPropertiesOnly(IPortableDeviceValues values, out IntPtr id);
        [PreserveSig] int CreateObjectWithPropertiesAndData(IPortableDeviceValues values, out IStream data, ref uint optimal, IntPtr cookie);
        [PreserveSig] int Delete(uint options, IPortableDevicePropVariantCollection ids, IntPtr results);
        [PreserveSig] int GetObjectIDsFromPersistentUniqueIDs(IPortableDevicePropVariantCollection a, out IPortableDevicePropVariantCollection b);
        [PreserveSig] int Cancel();
        [PreserveSig] int Move(IPortableDevicePropVariantCollection ids, [MarshalAs(UnmanagedType.LPWStr)] string dest, IntPtr results);
    }

    [ComImport, Guid("10ece955-cf41-4728-bfa0-41eedf1bbf19"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumPortableDeviceObjectIDs
    {
        [PreserveSig] int Next(uint count, IntPtr ids, ref uint fetched);
        [PreserveSig] int Skip(uint count);
        [PreserveSig] int Reset();
    }

    [ComImport, Guid("7f6d695c-03df-4439-a809-59266beee3a6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDeviceProperties
    {
        [PreserveSig] int GetSupportedProperties([MarshalAs(UnmanagedType.LPWStr)] string id, out IPortableDeviceKeyCollection keys);
        [PreserveSig] int GetPropertyAttributes([MarshalAs(UnmanagedType.LPWStr)] string id, ref WpdKeyV210 key, out IPortableDeviceValues attrs);
        [PreserveSig] int GetValues([MarshalAs(UnmanagedType.LPWStr)] string id, IPortableDeviceKeyCollection keys, out IPortableDeviceValues values);
        [PreserveSig] int SetValues([MarshalAs(UnmanagedType.LPWStr)] string id, IPortableDeviceValues values, out IPortableDeviceValues results);
    }

    [ComImport, Guid("fd8878ac-d841-4d17-891c-e6829cdb6934"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDeviceResources
    {
        [PreserveSig] int GetSupportedResources([MarshalAs(UnmanagedType.LPWStr)] string id, out IPortableDeviceKeyCollection keys);
        [PreserveSig] int GetResourceAttributes([MarshalAs(UnmanagedType.LPWStr)] string id, ref WpdKeyV210 key, out IPortableDeviceValues attrs);
        [PreserveSig] int GetStream([MarshalAs(UnmanagedType.LPWStr)] string id, ref WpdKeyV210 key, uint mode, ref uint optimal, out IStream stream);
    }

    [ComImport, Guid("88e04db3-1012-4d64-9996-f703a950d3f4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDeviceDataStream
    {
        // IStream slots (ISequentialStream + IStream), declared in vtable order.
        [PreserveSig] int Read(IntPtr pv, uint cb, IntPtr read);
        [PreserveSig] int Write(IntPtr pv, uint cb, IntPtr written);
        [PreserveSig] int Seek(long move, uint origin, IntPtr pos);
        [PreserveSig] int SetSize(ulong size);
        [PreserveSig] int CopyTo(IntPtr s, ulong cb, IntPtr r, IntPtr w);
        [PreserveSig] int Commit(uint flags);
        [PreserveSig] int Revert();
        [PreserveSig] int LockRegion(ulong o, ulong cb, uint t);
        [PreserveSig] int UnlockRegion(ulong o, ulong cb, uint t);
        [PreserveSig] int Stat(IntPtr s, uint f);
        [PreserveSig] int Clone(out IntPtr s);
        [PreserveSig] int GetObjectID(out IntPtr id);
        [PreserveSig] int Cancel();
    }

    [ComImport, Guid("6848f6f2-3155-4f86-b6f5-263eeeab3143"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDeviceValues
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, ref WpdKeyV210 k, ref WpdPropVariantV210 v);
        [PreserveSig] int SetValue(ref WpdKeyV210 k, ref WpdPropVariantV210 v);
        [PreserveSig] int GetValue(ref WpdKeyV210 k, ref WpdPropVariantV210 v);
        [PreserveSig] int SetStringValue(ref WpdKeyV210 k, [MarshalAs(UnmanagedType.LPWStr)] string v);
        [PreserveSig] int GetStringValue(ref WpdKeyV210 k, out IntPtr v);
        [PreserveSig] int SetUnsignedIntegerValue(ref WpdKeyV210 k, uint v);
        [PreserveSig] int GetUnsignedIntegerValue(ref WpdKeyV210 k, out uint v);
        [PreserveSig] int SetSignedIntegerValue(ref WpdKeyV210 k, int v);
        [PreserveSig] int GetSignedIntegerValue(ref WpdKeyV210 k, out int v);
        [PreserveSig] int SetUnsignedLargeIntegerValue(ref WpdKeyV210 k, ulong v);
        [PreserveSig] int GetUnsignedLargeIntegerValue(ref WpdKeyV210 k, out ulong v);
        [PreserveSig] int SetSignedLargeIntegerValue(ref WpdKeyV210 k, long v);
        [PreserveSig] int GetSignedLargeIntegerValue(ref WpdKeyV210 k, out long v);
        [PreserveSig] int SetFloatValue(ref WpdKeyV210 k, float v);
        [PreserveSig] int GetFloatValue(ref WpdKeyV210 k, out float v);
        [PreserveSig] int SetErrorValue(ref WpdKeyV210 k, int v);
        [PreserveSig] int GetErrorValue(ref WpdKeyV210 k, out int v);
        [PreserveSig] int SetKeyValue(ref WpdKeyV210 k, ref WpdKeyV210 v);
        [PreserveSig] int GetKeyValue(ref WpdKeyV210 k, out WpdKeyV210 v);
        [PreserveSig] int SetBoolValue(ref WpdKeyV210 k, int v);
        [PreserveSig] int GetBoolValue(ref WpdKeyV210 k, out int v);
        [PreserveSig] int SetIUnknownValue(ref WpdKeyV210 k, IntPtr v);
        [PreserveSig] int GetIUnknownValue(ref WpdKeyV210 k, out IntPtr v);
        [PreserveSig] int SetGuidValue(ref WpdKeyV210 k, ref Guid v);
        [PreserveSig] int GetGuidValue(ref WpdKeyV210 k, out Guid v);
    }

    [ComImport, Guid("dada2357-e0ad-492e-98db-dd61c53ba353"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDeviceKeyCollection
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, out WpdKeyV210 k);
        [PreserveSig] int Add(ref WpdKeyV210 k);
        [PreserveSig] int Clear();
    }

    [ComImport, Guid("89b2e422-4f1b-4316-bcef-a44afea83eb3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPortableDevicePropVariantCollection
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, ref WpdPropVariantV210 v);
        [PreserveSig] int Add(ref WpdPropVariantV210 v);
    }

    public sealed class WpdBackendV210 : IMtpBackendV210
    {
        public const string ManagerClsid = "0AF10CEC-2ECD-4B92-9581-34F6AE0637F3";
        const string DeviceFtmClsid = "F7C0039A-4762-488A-B4B3-760EF9A1BA9B";
        const string DeviceClsid = "728A21C5-3D9E-48D7-9810-864848F0F404";
        const string ValuesClsid = "0C15D503-D017-47CE-9016-7B3F978721CC";
        const string KeysClsid = "DE2D022D-2480-43BE-97F0-D1FA2CF98F4F";
        const string PvCollClsid = "08A99E2F-6D6D-4B80-AF5A-BAF2BCBE4CB9";
        const string Obj = "EF6B490D-5CD8-437A-AFFC-DA8B60EE4A3C";
        const string Client = "204D9F0C-2292-4080-9F42-40664E70F859";

        static readonly WpdKeyV210 KParent = new WpdKeyV210(Obj, 3), KName = new WpdKeyV210(Obj, 4), KFormat = new WpdKeyV210(Obj, 6),
            KType = new WpdKeyV210(Obj, 7), KSize = new WpdKeyV210(Obj, 11), KFile = new WpdKeyV210(Obj, 12), KModified = new WpdKeyV210(Obj, 19),
            KCategory = new WpdKeyV210("8F052D93-ABCA-4FC5-A5AC-B01DF4DBE598", 2), KStorageDesc = new WpdKeyV210("01A3057A-74D6-4E80-BEA7-DC4C212CE50A", 7),
            KResource = new WpdKeyV210("E81E79BE-34F0-41BF-B53F-F1A06AE87842", 0);
        static readonly Guid TFolder = new Guid("27E2E392-A111-48E0-AB0C-E17705A05F85"), TFile = new Guid("0085E0A6-8D34-45D7-BC5C-447E59C73D48"),
            TFunctional = new Guid("99ED0160-17FF-4C44-9D98-1D7A6F941921"), CStorage = new Guid("23F05BBC-15DE-4C2A-A55B-A9AF5CE412EF"),
            FProps = new Guid("30010000-AE6C-4804-98BA-C57B46965FE7"), FUnspec = new Guid("30000000-AE6C-4804-98BA-C57B46965FE7");

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref WpdPropVariantV210 pv);

        IPortableDevice device;
        IPortableDeviceContent content;
        IPortableDeviceProperties props;
        IPortableDeviceResources res;
        IPortableDeviceKeyCollection nodeKeys;
        string deviceId, rootId, name;

        public string RootId { get { return rootId; } }
        public string DeviceName { get { return name; } }

        static T Make<T>(string clsid) where T : class { return (T)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid))); }
        static void Free(object o) { if (o != null && Marshal.IsComObject(o)) { try { Marshal.ReleaseComObject(o); } catch { } } }
        static void Check(int hr, string what) { if (hr < 0) throw new IOException("MTP " + what + " failed (0x" + hr.ToString("X8") + ")."); }
        static string Take(IntPtr p) { if (p == IntPtr.Zero) return ""; try { return Marshal.PtrToStringUni(p) ?? ""; } finally { Marshal.FreeCoTaskMem(p); } }

        static string Str(IPortableDeviceValues v, WpdKeyV210 k) { IntPtr p; return v.GetStringValue(ref k, out p) >= 0 ? Take(p) : ""; }
        static Guid Gid(IPortableDeviceValues v, WpdKeyV210 k) { Guid g; return v.GetGuidValue(ref k, out g) >= 0 ? g : Guid.Empty; }
        static void SetS(IPortableDeviceValues v, WpdKeyV210 k, string s) { Check(v.SetStringValue(ref k, s), "property"); }
        static void SetG(IPortableDeviceValues v, WpdKeyV210 k, Guid g) { Check(v.SetGuidValue(ref k, ref g), "property"); }
        static void SetU(IPortableDeviceValues v, WpdKeyV210 k, uint u) { v.SetUnsignedIntegerValue(ref k, u); }

        static List<string> DeviceIds(IPortableDeviceManager m)
        {
            var list = new List<string>();
            m.RefreshDeviceList();
            uint n = 0;
            if (m.GetDevices(IntPtr.Zero, ref n) < 0 || n == 0) return list;
            IntPtr arr = Marshal.AllocCoTaskMem((int)n * IntPtr.Size);
            try
            {
                for (int i = 0; i < n; i++) Marshal.WriteIntPtr(arr, i * IntPtr.Size, IntPtr.Zero);
                if (m.GetDevices(arr, ref n) >= 0)
                    for (int i = 0; i < n; i++) { string s = Take(Marshal.ReadIntPtr(arr, i * IntPtr.Size)); if (s.Length > 0) list.Add(s); }
            }
            finally { Marshal.FreeCoTaskMem(arr); }
            return list;
        }

        delegate int InfoFn(string id, IntPtr buf, ref uint len);
        static string Info(InfoFn f, string id)
        {
            uint len = 0;
            if (f(id, IntPtr.Zero, ref len) < 0 || len == 0) return "";
            IntPtr buf = Marshal.AllocCoTaskMem((int)(len + 1) * 2);
            try { return f(id, buf, ref len) >= 0 ? (Marshal.PtrToStringUni(buf) ?? "") : ""; }
            finally { Marshal.FreeCoTaskMem(buf); }
        }

        public static WpdBackendV210 Discover()
        {
            IPortableDeviceManager m = null;
            try
            {
                m = Make<IPortableDeviceManager>(ManagerClsid);
                foreach (var id in DeviceIds(m))
                {
                    var d = new MtpDeviceV210 { Id = id, FriendlyName = Info(m.GetDeviceFriendlyName, id), Description = Info(m.GetDeviceDescription, id), Manufacturer = Info(m.GetDeviceManufacturer, id) };
                    if (!MtpFilterV210.IsSwitchDevice(d)) continue;
                    var b = new WpdBackendV210();
                    try
                    {
                        b.Open(id);
                        foreach (var sid in b.Ids("DEVICE"))
                        {
                            var st = b.Storage(sid);
                            if (st == null) continue;
                            if (MtpFilterV210.MayBeSd(st.Label)) st.RootNames = b.Children(sid).Select(c => c.Name).ToList();
                            d.Storages.Add(st);
                        }
                        var pick = MtpFilterV210.PickStorage(d);
                        if (pick != null) { b.rootId = pick.Id; b.name = d.FriendlyName.Length > 0 ? d.FriendlyName : d.Description; return b; }
                    }
                    catch { }
                    b.Dispose();
                }
            }
            catch { }
            finally { Free(m); }
            return null;
        }

        void Open(string id)
        {
            deviceId = id;
            try { device = Make<IPortableDevice>(DeviceFtmClsid); } catch { device = Make<IPortableDevice>(DeviceClsid); }
            var ci = Make<IPortableDeviceValues>(ValuesClsid);
            try
            {
                SetS(ci, new WpdKeyV210(Client, 2), "Switch Mods Auto-Updater");
                SetU(ci, new WpdKeyV210(Client, 3), 2);
                SetU(ci, new WpdKeyV210(Client, 4), 1);
                SetU(ci, new WpdKeyV210(Client, 5), 0);
                SetU(ci, new WpdKeyV210(Client, 8), 2);   // SECURITY_IMPERSONATION
                Check(device.Open(id, ci), "open");
            }
            finally { Free(ci); }
            Check(device.Content(out content), "content");
            Check(content.Properties(out props), "properties");
            Check(content.Transfer(out res), "transfer");
            nodeKeys = Make<IPortableDeviceKeyCollection>(KeysClsid);
            foreach (var k0 in new[] { KName, KFile, KType, KSize, KModified }) { var k = k0; nodeKeys.Add(ref k); }
        }

        public bool Present()
        {
            if (device == null) return false;
            IPortableDeviceManager m = null;
            try
            {
                m = Make<IPortableDeviceManager>(ManagerClsid);
                if (!DeviceIds(m).Contains(deviceId, StringComparer.OrdinalIgnoreCase)) return false;
                IPortableDeviceValues v;
                int hr = props.GetValues(rootId, nodeKeys, out v);
                Free(v);
                return hr >= 0;
            }
            catch { return false; }
            finally { Free(m); }
        }

        List<string> Ids(string parent)
        {
            var list = new List<string>();
            IEnumPortableDeviceObjectIDs e;
            Check(content.EnumObjects(0, parent, null, out e), "listing");
            const int batch = 64;
            IntPtr arr = Marshal.AllocCoTaskMem(batch * IntPtr.Size);
            try
            {
                while (true)
                {
                    uint got = 0;
                    int hr = e.Next(batch, arr, ref got);
                    Check(hr, "listing");
                    for (int i = 0; i < got; i++) list.Add(Take(Marshal.ReadIntPtr(arr, i * IntPtr.Size)));
                    if (hr != 0 || got == 0) break;
                }
            }
            finally { Marshal.FreeCoTaskMem(arr); Free(e); }
            return list;
        }

        MtpStorageV210 Storage(string id)
        {
            IPortableDeviceValues v;
            if (props.GetValues(id, null, out v) < 0 || v == null) return null;
            try
            {
                if (Gid(v, KType) != TFunctional || Gid(v, KCategory) != CStorage) return null;
                string label = Str(v, KName), desc = Str(v, KStorageDesc);
                if (label.Length == 0) label = desc;
                else if (desc.Length > 0 && label.IndexOf(desc, StringComparison.OrdinalIgnoreCase) < 0) label += " " + desc;
                return new MtpStorageV210 { Id = id, Label = label };
            }
            finally { Free(v); }
        }

        public List<MtpNodeV210> Children(string parentId)
        {
            var list = new List<MtpNodeV210>();
            foreach (var id in Ids(parentId))
            {
                IPortableDeviceValues v;
                if (props.GetValues(id, nodeKeys, out v) < 0 || v == null) continue;
                try
                {
                    string n = Str(v, KFile);
                    if (n.Length == 0) n = Str(v, KName);
                    if (n.Length == 0) continue;
                    var node = new MtpNodeV210 { Id = id, Name = n, IsDir = Gid(v, KType) == TFolder };
                    var ks = KSize; ulong size;
                    if (!node.IsDir && v.GetUnsignedLargeIntegerValue(ref ks, out size) >= 0) node.Size = (long)size;
                    var km = KModified; var pv = new WpdPropVariantV210();
                    if (v.GetValue(ref km, ref pv) >= 0)
                    {
                        try
                        {
                            if (pv.vt == 7) node.Modified = DateTime.FromOADate(pv.dbl);
                            else if (pv.vt == 64) node.Modified = DateTime.FromFileTime(pv.i64);
                        }
                        catch { }
                        finally { PropVariantClear(ref pv); }
                    }
                    list.Add(node);
                }
                finally { Free(v); }
            }
            return list;
        }

        public void Read(string id, long offset, long count, Stream dst)
        {
            var k = KResource; uint optimal = 0; IStream s;
            Check(res.GetStream(id, ref k, 0, ref optimal, out s), "read");
            IntPtr pRead = Marshal.AllocCoTaskMem(4);
            try
            {
                var buf = new byte[Math.Max(65536, Math.Min((int)optimal, 1024 * 1024))];
                long skip = offset, done = 0;
                while (done < count)
                {
                    Marshal.WriteInt32(pRead, 0);
                    s.Read(buf, buf.Length, pRead);
                    int n = Marshal.ReadInt32(pRead);
                    if (n <= 0) break;
                    int off = 0;
                    if (skip > 0) { int d = (int)Math.Min(skip, n); skip -= d; off = d; }
                    int take = (int)Math.Min(n - off, count - done);
                    if (take > 0) { dst.Write(buf, off, take); done += take; }
                }
            }
            finally { Marshal.FreeCoTaskMem(pRead); Free(s); }
        }

        public string CreateFile(string parentId, string fileName, Stream src, long length)
        {
            var v = Make<IPortableDeviceValues>(ValuesClsid);
            IStream s = null;
            IntPtr pWritten = Marshal.AllocCoTaskMem(4);
            try
            {
                SetS(v, KParent, parentId);
                var ks = KSize; Check(v.SetUnsignedLargeIntegerValue(ref ks, (ulong)length), "size");
                SetS(v, KFile, fileName);
                SetS(v, KName, fileName);
                SetG(v, KType, TFile);
                SetG(v, KFormat, FUnspec);
                uint optimal = 0;
                Check(content.CreateObjectWithPropertiesAndData(v, out s, ref optimal, IntPtr.Zero), "create file");
                var buf = new byte[Math.Max(65536, Math.Min((int)optimal, 1024 * 1024))];
                long left = length;
                while (left > 0)
                {
                    int n = src.Read(buf, 0, (int)Math.Min(buf.Length, left));
                    if (n <= 0) throw new IOException("Local file ended early while writing " + fileName);
                    Marshal.WriteInt32(pWritten, 0);
                    s.Write(buf, n, pWritten);
                    if (Marshal.ReadInt32(pWritten) != n) throw new IOException("MTP write was incomplete for " + fileName);
                    left -= n;
                }
                s.Commit(0);
                var ds = (IPortableDeviceDataStream)s;
                IntPtr idp;
                Check(ds.GetObjectID(out idp), "new file id");
                return Take(idp);
            }
            catch
            {
                if (s != null) { try { ((IPortableDeviceDataStream)s).Cancel(); } catch { } }
                throw;
            }
            finally { Marshal.FreeCoTaskMem(pWritten); Free(s); Free(v); }
        }

        public string CreateFolder(string parentId, string folderName)
        {
            var v = Make<IPortableDeviceValues>(ValuesClsid);
            try
            {
                SetS(v, KParent, parentId);
                SetS(v, KName, folderName);
                SetS(v, KFile, folderName);
                SetG(v, KType, TFolder);
                SetG(v, KFormat, FProps);
                IntPtr idp;
                Check(content.CreateObjectWithPropertiesOnly(v, out idp), "create folder");
                return Take(idp);
            }
            finally { Free(v); }
        }

        static IPortableDevicePropVariantCollection One(string id)
        {
            var c = Make<IPortableDevicePropVariantCollection>(PvCollClsid);
            var pv = new WpdPropVariantV210 { vt = 31, ptr = Marshal.StringToCoTaskMemUni(id) };
            try { Check(c.Add(ref pv), "object list"); }
            catch { Free(c); throw; }
            finally { PropVariantClear(ref pv); }
            return c;
        }

        public void Delete(string id)
        {
            var c = One(id);
            try { Check(content.Delete(0, c, IntPtr.Zero), "delete"); }
            finally { Free(c); }
        }

        public bool Rename(string id, string newName)
        {
            var v = Make<IPortableDeviceValues>(ValuesClsid);
            IPortableDeviceValues r = null;
            try
            {
                SetS(v, KFile, newName);
                int hr = props.SetValues(id, v, out r);
                if (hr != 0) return false;
                if (r != null) { var k = KFile; int e; if (r.GetErrorValue(ref k, out e) >= 0 && e < 0) return false; }
                return true;
            }
            finally { Free(r); Free(v); }
        }

        public bool MoveTo(string id, string parentId)
        {
            var c = One(id);
            try { return content.Move(c, parentId, IntPtr.Zero) == 0; }
            finally { Free(c); }
        }

        public void Dispose()
        {
            Free(nodeKeys); nodeKeys = null;
            Free(res); res = null;
            Free(props); props = null;
            Free(content); content = null;
            if (device != null) { try { device.Close(); } catch { } Free(device); device = null; }
        }
    }
}
