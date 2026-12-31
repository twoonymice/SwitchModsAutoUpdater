// v2.2.12 (Eric): visible Wi-Fi / USB read limits and user-requested full checks.
// Read-only on the Switch: files are only read; CRCs and markers are cached on this PC.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SwitchAutoUpdater
{
    public class WifiLimitFileV2212
    {
        public string Path = "";
        public long Size;
    }

    public class WifiLimitInfoV2212
    {
        public List<WifiLimitFileV2212> Files = new List<WifiLimitFileV2212>();
        public string Connection = "Wi-Fi";
        public string Base = "";
        public string LimitTextV2213;   // v2.2.13 optional; display uses the current limit when empty

        public long Total() { return Files == null ? 0 : Files.Where(f => f != null).Sum(f => f.Size); }
        public int Count() { return Files == null ? 0 : Files.Count; }
        // v2.2.13: Full check ceiling follows the connection limit (never below the old 128 MB).
        public long FullCap() { return WifiLimitV2212.FullCapForConnection(Connection); }
        public long Downloadable() { return Files == null ? 0 : Files.Where(f => f != null && f.Size <= FullCap()).Sum(f => f.Size); }
        public bool HasReadable() { return Files != null && Files.Any(f => f != null && f.Size >= 0 && f.Size <= FullCap()); }
        public int Oversized() { return Files == null ? 0 : Files.Count(f => f != null && f.Size > FullCap()); }

        public string Marker()
        {
            int n = Count();
            string lim = LimitTextV2213 != null && LimitTextV2213.Length > 0 ? LimitTextV2213 : WifiLimitV2212.LimitTextForConnection(Connection);
            string s = Connection + " limit (" + lim + "): " + n + (n == 1 ? " file (" : " files (") + WifiLimitV2212.Size(Total()) + ") checked by size only";
            if (Oversized() > 0) s += " · " + Oversized() + " over " + WifiLimitV2212.Size(FullCap());
            return s;
        }
    }

    public sealed class FullCheckRequestV2212
    {
        public WifiLimitInfoV2212 Info;
        public CancellationToken Ct;
        public long Done, Total;
        public string Error = "";
        public int LastPercent = -1;
    }

    public sealed class SinkStreamV2212 : Stream
    {
        readonly Action<byte[], int, int> sink;
        public SinkStreamV2212(Action<byte[], int, int> sink) { this.sink = sink; }
        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { if (count > 0) sink(buffer, offset, count); }
    }

    public static class WifiLimitV2212
    {
        [ThreadStatic] public static FullCheckRequestV2212 Full;
        [ThreadStatic] public static WifiLimitInfoV2212 Last;
        public static string DirOverrideForTest;
        public static Func<string, bool> ConfirmForTest;

        static readonly object gate = new object();
        static readonly Dictionary<string, uint> memory = new Dictionary<string, uint>(StringComparer.Ordinal);
        static readonly ConditionalWeakTable<List<BulkCandV2200>, WifiLimitInfoV2212> lists = new ConditionalWeakTable<List<BulkCandV2200>, WifiLimitInfoV2212>();

        public static void Attach(List<BulkCandV2200> list, WifiLimitInfoV2212 info)
        {
            if (list == null || info == null || info.Count() == 0) return;
            lock (gate) { lists.Remove(list); lists.Add(list, info); }
        }

        public static WifiLimitInfoV2212 Of(List<BulkCandV2200> list)
        {
            WifiLimitInfoV2212 info = null;
            if (list != null) lock (gate) lists.TryGetValue(list, out info);
            return info;
        }

        public static string Size(long bytes)
        {
            if (bytes <= 0) return "0 MB";
            if (bytes < 1024 * 1024) return Math.Max(1, (int)Math.Ceiling(bytes / 1024.0)).ToString(CultureInfo.InvariantCulture) + " KB";
            return (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        public static string Connection(ISwitchFs fs)
        {
            if (fs == null || fs is LocalSdFs || EmulatorModeV200.On) return "";
            if (fs is MtpFsV210) return "USB (MTP)";
            if (fs is RemoteUsbFsV210) return "USB Bridge";
            if (fs is FtpFs) return "Wi-Fi";
            return "Wi-Fi / USB";
        }

        public static bool IsUsbConnectionName(string c) { return c != null && c.StartsWith("USB", StringComparison.Ordinal); }
        public static string LimitTextForConnection(string c)
        {
            return FileReadLimitV2213.Label(IsUsbConnectionName(c) ? FileReadLimitV2213.SdUsbMb : FileReadLimitV2213.WifiMb);
        }
        public static long FullCapForConnection(string c)
        {
            int mb = IsUsbConnectionName(c) ? FileReadLimitV2213.SdUsbMb : FileReadLimitV2213.WifiMb;
            return Math.Max(DeepFileMatchV2211.MaxLocalCrcFileBytes, FileReadLimitV2213.ToBytes(mb));
        }

        public static string Notice(ISwitchFs fs)
        {
            string c = Connection(fs);
            if (c.Length == 0) return "";
            string over = c == "Wi-Fi" ? "Wi-Fi FTP" : c;
            // v2.2.13: report the user's current limit for this connection type.
            bool usb = fs is RemoteUsbFsV210;
            int mb = FileReadLimitV2213.RemoteLimitMb(fs);
            if (mb == FileReadLimitV2213.NoLimit)
                return over + ": Deep Scan has no file size limit (SD card / USB limit is set to No limit). Use Full check on a marked mod to read any files that were skipped.";
            string files = usb ? "" : " (and up to " + FileReadLimitV2213.RemoteMaxCrcFiles(fs) + " files for checksums)";
            return over + ": Deep Scan only reads up to " + FileReadLimitV2213.Label(mb) + " of each mod's files" + files + ". Larger files and files beyond this limit are compared by size only. Use Full check on a marked mod to read the rest. You can change this limit in Settings.";
        }

        public static ISwitchFs RemoteFor(ComponentRow row)
        {
            try
            {
                if (EmulatorModeV200.On) return null;
                var fs = RemoteModScanV221.RemoteSource(null);
                if (fs == null || fs is LocalSdFs) return null;
                if (row != null && SourceRankerV2200.ResolveDir(row).Length > 0) return null;
                return fs;
            }
            catch { return null; }
        }

        public static WifiLimitInfoV2212 Visible(BulkLinkItemV2125 it)
        {
            if (it == null || it.Row == null || it.WifiLimitV2212 == null || it.WifiLimitV2212.Count() == 0) return null;
            return RemoteFor(it.Row) != null ? it.WifiLimitV2212 : null;
        }

        public static string ConfirmText(IList<BulkLinkItemV2125> targets) { return ConfirmText(targets, null); }

        public static string ConfirmText(IList<BulkLinkItemV2125> targets, ISwitchFs preferred)
        {
            long total = 0, download = 0; int files = 0, over = 0;
            foreach (var it in targets)
            {
                var m = it.WifiLimitV2212; if (m == null) continue;
                total += m.Downloadable();
                foreach (var f in m.Files)
                {
                    files++;
                    if (f.Size > m.FullCap()) { over++; continue; }
                }
                RemoteModTreeV221 rt = null;
                try { rt = RemoteModScanV221.OpenFor(it.Row, preferred); } catch { }
                foreach (var f in m.Files)
                {
                    if (f.Size > m.FullCap()) continue;
                    uint crc;
                    if (rt == null || !TryCached(rt, f.Path, out crc)) download += f.Size;
                }
            }
            string who = targets.Count == 1 ? "\"" + targets[0].ModName + "\"" : targets.Count + " mods";
            string s = "Full check " + who + "?\n\nDownload size: " + Size(download) + " (" + files + (files == 1 ? " file" : " files") + ").";
            if (download < total) s += "\n" + Size(total - download) + " is already cached and will not be downloaded again.";
            if (over > 0) s += "\n" + over + (over == 1 ? " file is" : " files are") + " too large for Full check and will still be compared by size only.";
            return s + "\n\nRead-only: nothing on the Switch is changed. You can cancel at any time.";
        }

        public static bool Confirm(System.Windows.Window owner, string text)
        {
            if (ConfirmForTest != null) return ConfirmForTest(text);
            if (Program.SelfTestRunV1422) return true;
            try
            {
                var r = owner != null && owner.IsVisible
                    ? System.Windows.MessageBox.Show(owner, text, "Full check", System.Windows.MessageBoxButton.OKCancel, System.Windows.MessageBoxImage.Question)
                    : System.Windows.MessageBox.Show(text, "Full check", System.Windows.MessageBoxButton.OKCancel, System.Windows.MessageBoxImage.Question);
                return r == System.Windows.MessageBoxResult.OK;
            }
            catch { return false; }
        }

        public static string Dir
        {
            get
            {
                if (DirOverrideForTest != null) return DirOverrideForTest;
                if (ScanResultCacheV226.DirOverrideForTest != null) return Path.Combine(ScanResultCacheV226.DirOverrideForTest, "fullcrc_v2212");
                return Path.Combine(Program.BaseDir ?? ".", "scan_cache_v226", "fullcrc_v2212");
            }
        }

        public static string Hash(string s)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""))).Replace("-", "").Substring(0, 32);
        }

        public static string CachePath(RemoteModTreeV221 rt, string rel)
        {
            if (rt == null) return null;
            var e = rt.FindV2212(rel);
            if (e == null || e.IsDir) return null;
            // Describe() identifies the connection and never contains credentials.
            string key = Connection(rt.Fs) + "|" + rt.Fs.Describe() + "|" + rt.Base.ToLowerInvariant() + "|" + (rel ?? "").Trim('/').ToLowerInvariant() + "|" + e.Size + "|" + e.Modified.Ticks;
            return Path.Combine(Dir, Hash(key) + ".crc");
        }

        public static bool TryCached(RemoteModTreeV221 rt, string rel, out uint crc)
        {
            crc = 0;
            try
            {
                string p = CachePath(rt, rel);
                if (p == null) return false;
                lock (gate)
                {
                    if (memory.TryGetValue(p, out crc) && File.Exists(p)) return true;
                    if (!File.Exists(p)) return false;
                    if (uint.TryParse(File.ReadAllText(p).Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out crc))
                    {
                        if (memory.Count > 20000) memory.Clear();
                        memory[p] = crc;
                        return true;
                    }
                }
            }
            catch { }
            crc = 0;
            return false;
        }

        static void WriteCache(string p, uint crc)
        {
            try
            {
                lock (gate)
                {
                    if (StorageJanitorV2218.SkipOptionalCaching) return;   // v2.2.18: low disk, skip optional caching
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    File.WriteAllText(p, crc.ToString("x8", CultureInfo.InvariantCulture));
                    memory[p] = crc;
                }
            }
            catch { }
        }

        // Reads and checksums one remote file in 64 KB chunks. Content is cached only on the PC, and only small
        // excerpts (small text files or layout signatures) are kept so later steps do not download it again.
        public static bool Check(RemoteModTreeV221 rt, string rel, bool layout, CancellationToken ct, out uint crc)
        {
            crc = 0;
            if (TryCached(rt, rel, out crc)) return true;
            if (rt == null) return false;
            var e = rt.FindV2212(rel);
            if (e == null || e.IsDir || e.Size < 0 || e.Size > FileReadLimitV2213.StreamCapBytes(rt.Fs)) return false;
            string cp = CachePath(rt, rel);
            if (cp == null) return false;
            uint c = 0xFFFFFFFFu;
            long got = 0;
            string tmp = null;
            FileStream spool = null;
            MemoryStream small = e.Size <= DeepFileMatchV2211.MaxSmallFileBytes ? new MemoryStream() : null;
            var req = Full;
            try
            {
                ct.ThrowIfCancellationRequested();
                if (layout && e.Size > 0 && e.Size <= LayoutContentMatchV2211.MaxEntryBytes && small == null)
                {
                    Directory.CreateDirectory(Dir);
                    tmp = Path.Combine(Dir, "tmp_" + Guid.NewGuid().ToString("N") + ".bin");
                    spool = new FileStream(tmp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                }
                bool ok = rt.StreamFullV2212(rel, (buf, off, n) =>
                {
                    ct.ThrowIfCancellationRequested();
                    got += n;
                    if (got > e.Size || got > FileReadLimitV2213.StreamCapBytes(rt.Fs)) throw new IOException("The file on the Switch changed size.");
                    c = DeepFileMatchV2211.CrcUpdateV2212(c, buf, off, n);
                    if (small != null) small.Write(buf, off, n);
                    if (spool != null) spool.Write(buf, off, n);
                    if (req != null)
                    {
                        req.Done += n;
                        int pct = req.Total > 0 ? (int)Math.Min(100, req.Done * 100 / req.Total) : 100;
                        if (pct != req.LastPercent)
                        {
                            req.LastPercent = pct;
                            ScanProgressV2210.Report(pct, 100, "Full check: downloaded " + Size(req.Done) + " of " + Size(req.Total));
                        }
                    }
                }, ct);
                ct.ThrowIfCancellationRequested();
                if (!ok || got != e.Size) return false;
                crc = c ^ 0xFFFFFFFFu;
                try
                {
                    if (small != null)
                    {
                        if (!StorageJanitorV2218.SkipOptionalCaching)
                        {
                        Directory.CreateDirectory(Dir);
                        byte[] sb = small.ToArray();
                        File.WriteAllBytes(cp + ".small", sb);
                        if (layout) LayoutContentMatchV2211.SaveSig(cp + ".sig", LayoutContentMatchV2211.Extract(rel, sb));
                        }
                    }
                    else if (spool != null)
                    {
                        spool.Position = 0;
                        var data = new byte[got];
                        int o = 0;
                        while (o < data.Length) { int n = spool.Read(data, o, data.Length - o); if (n <= 0) break; o += n; }
                        LayoutContentMatchV2211.SaveSig(cp + ".sig", LayoutContentMatchV2211.Extract(rel, data));
                    }
                }
                catch { }
                WriteCache(cp, crc);
                return true;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                ct.ThrowIfCancellationRequested();
                if (req != null) req.Error = RemoteModScanV221.DescribeError(ex);
                return false;
            }
            finally
            {
                if (spool != null) try { spool.Dispose(); } catch { }
                if (tmp != null) try { File.Delete(tmp); } catch { }
            }
        }

        public static byte[] CachedSmall(RemoteModTreeV221 rt, string rel)
        {
            try
            {
                string p = CachePath(rt, rel);
                if (p != null && File.Exists(p + ".small")) return File.ReadAllBytes(p + ".small");
            }
            catch { }
            return null;
        }

        public static LayoutContentMatchV2211.LayoutSig CachedSig(RemoteModTreeV221 rt, string rel)
        {
            try
            {
                string p = CachePath(rt, rel);
                return p == null ? null : LayoutContentMatchV2211.LoadSig(p + ".sig");
            }
            catch { return null; }
        }

        public static bool IsFull { get { return Full != null; } }
    }
}
