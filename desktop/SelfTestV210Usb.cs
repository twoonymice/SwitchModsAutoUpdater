// v2.1.0: USB Bridge and MTP self-tests. Uses only simulated devices and temporary folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        // In-memory switchupdater-usb device that follows PROTOCOL.md.
        class FakeUsbV210 : IUsbPipeV210
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<byte> WriteFlags = new List<byte>();
            public bool Smash, Paused, BadRead;
            public ushort ForceStatus;
            public string Users = "{\"1234567890123456789/42\":\"MoonySB\"}";
            byte[] resp; int pos;
            public int PacketSize { get { return 512; } }
            public void Dispose() { }

            public void Mk(string d)
            {
                string cur = "";
                foreach (var p in d.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) { cur = UsbPathV210.Join(cur, p); Dirs.Add(cur); }
            }
            public void Put(string f, byte[] b) { Mk(UsbPathV210.DirOf(f)); Files[f] = b; }
            static string StatOf(bool dir, long size) { return (dir ? "D|0|0" : "F|" + size + "|1700000000"); }

            public void Write(byte[] data)
            {
                var h = SwbuV210.ParseHeader(data, SwbuV210.RequestMagic);
                var pl = new byte[h.Length];
                Buffer.BlockCopy(data, 16, pl, 0, pl.Length);
                ushort st = ForceStatus; byte[] o = new byte[0];
                string arg = Encoding.UTF8.GetString(pl);
                if (st == 0 && Paused) st = SwbuV210.ErrPaused;
                if (st == 0) switch (h.Code)
                {
                    case SwbuV210.Ping: o = Encoding.UTF8.GetBytes("{\"proto\":1,\"ovl\":\"1.6.0\",\"sysmod\":\"1.0.0\",\"fw\":\"23.6.0\",\"ams\":\"1.10.0\",\"smash_running\":" + (Smash ? "true" : "false") + ",\"paused\":false}"); break;
                    case SwbuV210.GetUsers: o = Encoding.UTF8.GetBytes(Users); break;
                    case SwbuV210.Stat:
                        if (arg.Length == 0 || Dirs.Contains(arg)) o = Encoding.UTF8.GetBytes(StatOf(true, 0));
                        else if (Files.ContainsKey(arg)) o = Encoding.UTF8.GetBytes(StatOf(false, Files[arg].Length));
                        else st = SwbuV210.ErrNotFound;
                        break;
                    case SwbuV210.ListDir:
                        if (arg.Length > 0 && !Dirs.Contains(arg)) { st = SwbuV210.ErrNotFound; break; }
                        var sb = new StringBuilder();
                        foreach (var d in Dirs.Where(x => UsbPathV210.DirOf(x) == arg)) sb.Append(StatOf(true, 0) + "|" + UsbPathV210.NameOf(d) + "\n");
                        foreach (var f in Files.Where(x => UsbPathV210.DirOf(x.Key) == arg)) sb.Append(StatOf(false, f.Value.Length) + "|" + UsbPathV210.NameOf(f.Key) + "\n");
                        o = Encoding.UTF8.GetBytes(sb.ToString());
                        break;
                    case SwbuV210.ReadFile:
                        {
                            long off = (long)SwbuV210.R64(pl, 0); int want = (int)SwbuV210.R32(pl, 8);
                            string p = Encoding.UTF8.GetString(pl, 14, SwbuV210.R16(pl, 12));
                            byte[] b;
                            if (!Files.TryGetValue(p, out b)) { st = SwbuV210.ErrNotFound; break; }
                            if (off > b.Length || want > SwbuV210.MaxChunk) { st = SwbuV210.ErrBadArg; break; }
                            int n = (int)Math.Min(want, b.Length - off);
                            o = new byte[8 + n]; SwbuV210.W64(o, 0, (ulong)b.Length); Buffer.BlockCopy(b, (int)off, o, 8, n);
                            break;
                        }
                    case SwbuV210.WriteFile:
                        {
                            if (Smash) { st = SwbuV210.ErrSmashRunning; break; }
                            long off = (long)SwbuV210.R64(pl, 0); byte fl = pl[8]; int plen = SwbuV210.R16(pl, 10);
                            string p = Encoding.UTF8.GetString(pl, 12, plen), tmp = p + ".swbu-part";
                            WriteFlags.Add(fl);
                            if ((fl & 1) != 0) Put(tmp, new byte[0]);
                            var cur = Files[tmp]; int n = pl.Length - 12 - plen;
                            Array.Resize(ref cur, (int)off + n); Buffer.BlockCopy(pl, 12 + plen, cur, (int)off, n); Files[tmp] = cur;
                            if ((fl & 2) != 0) { Files.Remove(tmp); Files[p] = cur; }
                            break;
                        }
                    case SwbuV210.MkDir: if (Smash) st = SwbuV210.ErrSmashRunning; else Mk(arg); break;
                    case SwbuV210.Delete:
                        if (Smash) st = SwbuV210.ErrSmashRunning;
                        else if (!Files.Remove(arg) && !Dirs.Remove(arg)) st = SwbuV210.ErrNotFound;
                        break;
                    default: st = SwbuV210.ErrUnsupported; break;
                }
                resp = SwbuV210.Frame(SwbuV210.ResponseMagic, st, h.Seq, st == 0 ? o : null);
                pos = 0;
            }

            public int Read(byte[] buffer, int count)
            {
                int left = resp.Length - pos;
                // No zero-length packet: an oversized read on a packet-aligned end would hang on real hardware.
                if (count % 512 != 0 || (count > left && left % 512 == 0)) BadRead = true;
                int n = Math.Min(count, left);
                Buffer.BlockCopy(resp, pos, buffer, 0, n); pos += n;
                return n;
            }
        }

        class FakeMtpV210 : IMtpBackendV210
        {
            class N { public string Id, Parent, Name; public bool Dir; public byte[] Data = new byte[0]; }
            readonly Dictionary<string, N> all = new Dictionary<string, N>();
            int next = 1;
            public bool CanRename = true;
            public string RootId { get { return "s1"; } }
            public string DeviceName { get { return "Nintendo Switch"; } }
            public bool Present() { return true; }
            public void Dispose() { }
            public List<MtpNodeV210> Children(string p) { return all.Values.Where(n => n.Parent == p).Select(n => new MtpNodeV210 { Id = n.Id, Name = n.Name, IsDir = n.Dir, Size = n.Data.Length }).ToList(); }
            public void Read(string id, long off, long count, Stream dst) { var d = all[id].Data; int n = (int)Math.Max(0, Math.Min(count, d.Length - off)); if (n > 0) dst.Write(d, (int)off, n); }
            string Add(string p, string name, bool dir, byte[] data)
            {
                if (all.Values.Any(n => n.Parent == p && n.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new IOException("exists");
                var x = new N { Id = "o" + (next++), Parent = p, Name = name, Dir = dir, Data = data }; all[x.Id] = x; return x.Id;
            }
            public string CreateFile(string p, string name, Stream src, long len) { var ms = new MemoryStream(); src.CopyTo(ms); return Add(p, name, false, ms.ToArray()); }
            public string CreateFolder(string p, string name) { return Add(p, name, true, new byte[0]); }
            public void Delete(string id) { if (all.Values.Any(n => n.Parent == id)) throw new IOException("not empty"); all.Remove(id); }
            public bool Rename(string id, string name) { if (!CanRename) return false; all[id].Name = name; return true; }
            public bool MoveTo(string id, string p) { all[id].Parent = p; return true; }
        }

        static void RunUsbTestsV210(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v210_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                try
                {
                    var req = SwbuV210.Frame(SwbuV210.RequestMagic, SwbuV210.ListDir, 0x01020304, Encoding.UTF8.GetBytes("ab"));
                    bool frame = Encoding.ASCII.GetString(req, 0, 4) == "SWBU" && req[4] == 1 && req[5] == 0 && req[6] == 0x10 && req[7] == 0
                        && req[8] == 4 && req[11] == 1 && req[12] == 2 && req.Length == 18;
                    var rsp = SwbuV210.Frame(SwbuV210.ResponseMagic, SwbuV210.ErrSmashRunning, 9, null);
                    var h = SwbuV210.ParseHeader(rsp, SwbuV210.ResponseMagic);
                    bool resp = Encoding.ASCII.GetString(rsp, 0, 4) == "SWBR" && h.Code == 3 && h.Seq == 9 && h.Length == 0;
                    bool badMagic = false; try { SwbuV210.ParseHeader(req, SwbuV210.ResponseMagic); } catch (IOException) { badMagic = true; }

                    var dev = new FakeUsbV210();
                    var c = new UsbBridgeClientV210(dev);
                    var info = c.Ping();
                    bool ping = info.Fw == "23.6.0" && info.Ams == "1.10.0" && !info.SmashRunning && !info.Paused && info.Sysmod == "1.0.0";
                    bool errs = true;
                    for (ushort s = 1; s <= 6; s++)
                    {
                        dev.ForceStatus = s;
                        try { c.Call(SwbuV210.Ping, null, "x"); errs = false; }
                        catch (UsbBridgeExceptionV210 e) { if (e.Status != s || !e.Message.Contains(SwbuV210.StatusName(s))) errs = false; }
                    }
                    dev.ForceStatus = 0;
                    errs = errs && SwbuV210.StatusName(3) == "ERR_SMASH_RUNNING" && !c.Broken;

                    dev.Mk("atmosphere");
                    var fs = new UsbBridgeFsV210(c);
                    var t = PushEngine.Wrap(fs, null);
                    var big = new byte[600 * 1024]; for (int i = 0; i < big.Length; i++) big[i] = (byte)(i * 7);
                    string local = Path.Combine(tmp, "big.bin"); File.WriteAllBytes(local, big);
                    t.Put("switch/test/big.bin", local);
                    bool chunks = dev.WriteFlags.SequenceEqual(new byte[] { 1, 0, 2 }) && t.Size("switch/test/big.bin") == big.Length && !dev.Files.ContainsKey("switch/test/big.bin.swbu-part");
                    string back = Path.Combine(tmp, "back.bin");
                    bool io = t.Get("switch/test/big.bin", back) && File.ReadAllBytes(back).SequenceEqual(big) && fs.ReadRange("switch/test/big.bin", 1000, 10).SequenceEqual(big.Skip(1000).Take(10))
                        && fs.List("").Any(e => e.Name == "atmosphere" && e.IsDir) && fs.Exists("switch/test") && fs.ReadBytes("nope.txt", 10) == null;
                    // 16 + 8 + 488 = 512: a packet-aligned response.
                    dev.Put("switch/aligned.bin", new byte[488]);
                    io = io && fs.ReadBytes("switch/aligned.bin", 4096).Length == 488 && !dev.BadRead;
                    ((IRenameTarget)t).Rename("switch/test", "switch/moved");
                    bool moved = !t.Exists("switch/test") && t.Size("switch/moved/big.bin") == big.Length;
                    t.DeleteFile("switch/moved/big.bin"); t.DeleteDir("switch/moved");
                    moved = moved && !t.Exists("switch/moved");

                    dev.Smash = true;
                    bool guard = PushEngine.HeartbeatState(t) == 1;
                    try { t.Put("switch/x.bin", local); guard = false; } catch (UsbBridgeExceptionV210 e) { guard = guard && e.Status == SwbuV210.ErrSmashRunning; }
                    guard = guard && !dev.Files.ContainsKey("switch/x.bin");
                    bool ident = WinUsbBridgeV210.IsFallbackPath(@"\\?\usb#vid_057e&pid_3010#swbu0100#{a5dcbf10}") && !WinUsbBridgeV210.IsFallbackPath(@"\\?\usb#vid_057e&pid_3000#x")
                        && WinUsbBridgeV210.IsBridgeInterface(0xFF, 0x53, 0x55) && !WinUsbBridgeV210.IsBridgeInterface(0x06, 0x01, 0x01);
                    check("139. USB Bridge SWBU/SWBR framing, error codes, chunked transfers and Smash write guard",
                        frame && resp && badMagic && ping && errs && chunks && io && moved && guard && ident,
                        "frame=" + frame + " resp=" + resp + " magic=" + badMagic + " ping=" + ping + " errs=" + errs + " chunks=" + chunks + " io=" + io + " moved=" + moved + " guard=" + guard + " ident=" + ident);
                }
                catch (Exception ex) { check("139. USB Bridge protocol", false, ex.ToString()); }

                try
                {
                    UserNamesV202.SetForTestV202(null);
                    var dev = new FakeUsbV210();
                    var fs = new UsbBridgeFsV210(new UsbBridgeClientV210(dev));
                    UsbConnectionsV210.UsbHookForTest = () => fs;
                    var found = UsbConnectionsV210.FindUsb();
                    string dir = "ultimate/arcropolis/config/1234567890123456789/42";
                    bool synced = found == fs && UserNamesV202.NicknameForV202(dir) == "MoonySB" && UserNamesV202.LoadedFromV202 == UsbBridgeFsV210.Description;
                    UserNamesV202.SetForTestV202(null);
                    UserNamesV202.LoadFromV202(fs);
                    bool kept = UserNamesV202.NicknameForV202(dir) == "MoonySB";
                    check("140. USB Bridge GET_USERS syncs Switch nicknames on connect", synced && kept, "synced=" + synced + " kept=" + kept);
                }
                catch (Exception ex) { check("140. USB Bridge GET_USERS", false, ex.ToString()); }
                finally { UsbConnectionsV210.Release(); UsbConnectionsV210.UsbHookForTest = null; UserNamesV202.SetForTestV202(null); }

                try
                {
                    Func<string, string, string, string[], MtpDeviceV210> D = (id, name, man, roots) =>
                    {
                        var d = new MtpDeviceV210 { Id = id, FriendlyName = name, Manufacturer = man };
                        d.Storages.Add(new MtpStorageV210 { Id = "s1", Label = "SD Card", RootNames = roots.ToList() });
                        return d;
                    };
                    var sw = new[] { "atmosphere", "switch" };
                    bool phones = MtpFilterV210.PickStorage(D(@"\\?\usb#vid_05ac&pid_12a8#1", "Apple iPhone", "Apple Inc.", sw)) == null
                        && MtpFilterV210.PickStorage(D(@"\\?\usb#vid_18d1&pid_4ee1#1", "Pixel 8", "Google", sw)) == null
                        && MtpFilterV210.PickStorage(D(@"\\?\usb#vid_04e8&pid_6860#1", "Galaxy S24", "Samsung", sw)) == null
                        && MtpFilterV210.PickStorage(D(@"\\?\usb#vid_1234&pid_0001#1", "Media Player", "Acme", sw)) == null;
                    var dbi = new MtpDeviceV210 { Id = @"\\?\usb#vid_057e&pid_3000#1", FriendlyName = "Switch", Manufacturer = "Nintendo" };
                    dbi.Storages.Add(new MtpStorageV210 { Id = "a", Label = "5: SD Card install" });
                    dbi.Storages.Add(new MtpStorageV210 { Id = "b", Label = "3: NAND USER" });
                    dbi.Storages.Add(new MtpStorageV210 { Id = "c", Label = "1: SD Card", RootNames = sw.ToList() });
                    var sph = new MtpDeviceV210 { Id = "x", FriendlyName = "Nintendo Switch", Manufacturer = "Nintendo" };
                    sph.Storages.Add(new MtpStorageV210 { Id = "m", Label = "Contents (microSD card)" });
                    sph.Storages.Add(new MtpStorageV210 { Id = "n", Label = "microSD card" });
                    bool picks = MtpFilterV210.PickStorage(dbi).Id == "c" && MtpFilterV210.PickStorage(sph).Id == "n";

                    var be = new FakeMtpV210();
                    be.CreateFolder("s1", "atmosphere");
                    var mfs = new MtpFsV210(be);
                    var t = PushEngine.Wrap(mfs, null);
                    string l1 = Path.Combine(tmp, "m1"), l2 = Path.Combine(tmp, "m2");
                    File.WriteAllText(l1, "one"); File.WriteAllText(l2, "second");
                    t.Put("ultimate/a/f.txt", l1); t.Put("ultimate/a/f.txt", l2);
                    bool ops = t.ReadText("ultimate/a/f.txt") == "second" && t.Size("ultimate/a/f.txt") == 6 && t.IsDir("ultimate/a") && t.List("ultimate/a").Count == 1;
                    be.CanRename = false; t.Put("ultimate/a/f.txt", l1); be.CanRename = true;
                    ops = ops && t.ReadText("ultimate/a/f.txt") == "one" && t.List("ultimate/a").Count == 1 && Encoding.ASCII.GetString(mfs.ReadRange("ultimate/a/f.txt", 1, 2)) == "ne";
                    ((IRenameTarget)t).Rename("ultimate/a/f.txt", "ultimate/b/f.txt");
                    ops = ops && t.Exists("ultimate/b/f.txt") && !t.Exists("ultimate/a/f.txt");
                    t.DeleteFile("ultimate/b/f.txt"); t.DeleteDir("ultimate/b");
                    ops = ops && !t.Exists("ultimate/b");

                    // Real WPD helper objects: proves the COM vtable layout.
                    bool com = true; string comDetail = "ok";
                    try
                    {
                        var v = (IPortableDeviceValues)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("0C15D503-D017-47CE-9016-7B3F978721CC")));
                        var k = new WpdKeyV210("EF6B490D-5CD8-437A-AFFC-DA8B60EE4A3C", 11);
                        var kg = new WpdKeyV210("EF6B490D-5CD8-437A-AFFC-DA8B60EE4A3C", 7);
                        var ks = new WpdKeyV210("EF6B490D-5CD8-437A-AFFC-DA8B60EE4A3C", 4);
                        Guid g = Guid.NewGuid(), g2; ulong u; IntPtr sp = IntPtr.Zero;
                        v.SetUnsignedLargeIntegerValue(ref k, 123456789012UL); v.SetGuidValue(ref kg, ref g); v.SetStringValue(ref ks, "switch");
                        com = v.GetUnsignedLargeIntegerValue(ref k, out u) == 0 && u == 123456789012UL && v.GetGuidValue(ref kg, out g2) == 0 && g2 == g && v.GetStringValue(ref ks, out sp) == 0;
                        if (com) { com = Marshal.PtrToStringUni(sp) == "switch"; Marshal.FreeCoTaskMem(sp); }
                        Marshal.ReleaseComObject(v);
                        var m = (IPortableDeviceManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(WpdBackendV210.ManagerClsid)));
                        uint n = 0; com = com && m.GetDevices(IntPtr.Zero, ref n) >= 0;
                        Marshal.ReleaseComObject(m);
                    }
                    catch (COMException ex) { comDetail = ex.Message; com = false; }
                    check("141. MTP picks only Switch SD storage, ignores phones, and supports file operations", phones && picks && ops && com,
                        "phones=" + phones + " picks=" + picks + " ops=" + ops + " com=" + com + " " + comDetail);
                }
                catch (Exception ex) { check("141. MTP transport", false, ex.ToString()); }

                MainWindow w = null;
                try
                {
                    bool order = UsbConnectionsV210.Choose(true, true, true, true) == "sd" && UsbConnectionsV210.Choose(false, true, true, true) == "usb"
                        && UsbConnectionsV210.Choose(false, false, true, true) == "mtp" && UsbConnectionsV210.Choose(false, false, false, true) == "ftp"
                        && UsbConnectionsV210.Choose(false, false, false, false) == "";
                    var core = new ConnMonitorCoreV1438();
                    core.NoteFtp("10.0.0.2:5000");
                    core.Apply(new ConnProbeResultV1438 { MtpPresent = true, FtpTargetKnown = true, FtpReachable = true });
                    bool s1 = core.State == ConnKindV1438.Mtp;
                    core.Apply(new ConnProbeResultV1438 { UsbBridgePresent = true, MtpPresent = true });
                    bool s2 = core.State == ConnKindV1438.UsbBridge;
                    core.Apply(new ConnProbeResultV1438 { SdPresent = true, SdRoot = "E:\\", UsbBridgePresent = true });
                    bool s3 = core.State == ConnKindV1438.Sd;
                    core.Apply(new ConnProbeResultV1438 { UsbBridgePresent = true });
                    core.Apply(new ConnProbeResultV1438 { FtpTargetKnown = true, FtpReachable = true, FtpEndpoint = "10.0.0.2:5000" });
                    bool s4 = core.State == ConnKindV1438.Ftp;

                    w = new MainWindow(true);
                    w.ConnCoreForTestV1438.NoteUsbV210("usb");
                    w.ApplyUsbHeaderV210(ConnKindV1438.UsbBridge, 1);
                    bool ui = w.LinkTextForTestV1438.Text.Contains("Switch connected (USB Bridge)") && w.HeartbeatTextForTestV158.Text == "Smash heartbeat: Smash running (USB Bridge)"
                        && MainWindow.IsHeartbeatConfirmedActiveV181(w.HeartbeatTextForTestV158.Text) && Convert.ToString(w.LinkTextForTestV1438.ToolTip).Contains("057E:3010");
                    w.ConnCoreForTestV1438.NoteUsbV210("mtp");
                    w.ApplyUsbHeaderV210(ConnKindV1438.Mtp, -2);
                    ui = ui && w.LinkTextForTestV1438.Text.Contains("Switch connected (MTP)");

                    string args = ApxDriverInstaller.BuildUsbBridgeArgumentsV210("C:\\drv");
                    bool drv = args.Contains("-n \"SwitchUpdater USB Bridge\"") && args.Contains("-v 0x057E -p 0x3010 -t 0") && ApxDriverInstaller.BuildArguments("C:\\drv").Contains("-t 2")
                        && WinUsbBridgeV210.DriverMissing(true, "", 28) && WinUsbBridgeV210.DriverMissing(true, "libusbK", 0) && !WinUsbBridgeV210.DriverMissing(true, "WinUSB", 0) && !WinUsbBridgeV210.DriverMissing(false, "", 0)
                        && WinUsbBridgeV210.InstanceIdFromPath(@"\\?\usb#vid_057e&pid_3010#swbu0100#{a5dcbf10}") == @"USB\VID_057E&PID_3010\SWBU0100";
                    var prevHook = ApxDriverInstaller.InstallHookForTest;
                    try
                    {
                        int calls = 0;
                        ApxDriverInstaller.InstallHookForTest = p => { calls++; return new ApxDriverInstallResult { Ok = true, Message = "installed" }; };
                        w.UpdateUsbDriverButtonV210(true);
                        var btn = w.UsbDriverButtonForTestV210;
                        drv = drv && btn != null && Convert.ToString(btn.Content) == "Install USB Bridge Driver" && btn.Visibility == System.Windows.Visibility.Visible;
                        if (btn != null) btn.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        drv = drv && calls == 1 && w.LastUsbDriverResultForTestV210 != null && btn.Visibility == System.Windows.Visibility.Collapsed;
                    }
                    finally { ApxDriverInstaller.InstallHookForTest = prevHook; }
                    ui = ui && drv;

                    bool emu;
                    UsbConnectionsV210.UsbHookForTest = () => new UsbBridgeFsV210(new UsbBridgeClientV210(new FakeUsbV210()));
                    EmulatorModeV200.Enter(new EmulatorTargetV200 { Name = "Test", SdRoot = tmp, ModsRoot = tmp });
                    try { emu = UsbConnectionsV210.FindUsb() == null && UsbConnectionsV210.FindMtp() == null; }
                    finally { EmulatorModeV200.Leave(); }

                    string bdir = Path.Combine(tmp, "bundle");
                    UsbBridgeBundleV210.FetchHookForTest = rel => rel == "version.json" ? Encoding.UTF8.GetBytes("{\"ovl\":\"1.6.0\",\"hud\":\"1.4.0\",\"usb_bridge\":\"1.0.0\"}")
                        : rel == UsbBridgeBundleV210.Nsp ? Encoding.ASCII.GetBytes("PFS0xxxx") : rel == UsbBridgeBundleV210.Toolbox ? Encoding.UTF8.GetBytes("{}") : rel == UsbBridgeBundleV210.BootFlag ? new byte[0] : null;
                    var staged = UsbBridgeBundleV210.Stage(bdir, "", null);
                    bool bundle = staged.Count == 3 && staged.All(r => File.Exists(Path.Combine(bdir, r.Replace('/', '\\')))) && UsbBridgeBundleV210.VersionFrom("{\"usb_bridge\":\"1.0.0\"}") == "1.0.0"
                        && UsbBridgeBundleV210.IsOverlayItem(new BundleItem { Repo = UsbBridgeBundleV210.Repo, Asset = "SwitchUpdater.ovl" })
                        && !UsbBridgeBundleV210.IsOverlayItem(new BundleItem { Repo = UsbBridgeBundleV210.Repo, Asset = "libswitch_updater_hud.nro" });
                    W(bdir, UsbBridgeBundleV210.BootOff, "");
                    bundle = bundle && UsbBridgeBundleV210.KeepDisabled(new SdPushTarget(bdir), UsbBridgeBundleV210.BootFlag);
                    UsbBridgeBundleV210.FetchHookForTest = rel => null;
                    bundle = bundle && UsbBridgeBundleV210.Stage(Path.Combine(tmp, "none"), "", null).Count == 0;
                    check("142. Connection priority SD > USB Bridge > MTP > FTP, USB header status, and bundled USB Bridge sysmodule",
                        order && s1 && s2 && s3 && s4 && ui && emu && bundle,
                        "order=" + order + " states=" + s1 + s2 + s3 + s4 + " ui=" + ui + " emu=" + emu + " bundle=" + bundle);
                }
                catch (Exception ex) { check("142. USB connection priority", false, ex.ToString()); }
                finally
                {
                    if (w != null) try { w.Close(); } catch { }
                    UsbConnectionsV210.Release(); UsbConnectionsV210.UsbHookForTest = null; UsbBridgeBundleV210.FetchHookForTest = null; UserNamesV202.SetForTestV202(null);
                }
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
    }
}
