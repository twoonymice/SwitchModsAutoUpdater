// v1.2.0: "Stage Firmware for Daybreak…" — copies Switch firmware .nca files the user already has on this PC
// (a local folder or .zip) to /firmware/<version>/ on the Switch SD card (Wi-Fi FTP or plugged-in SD card),
// then tells the user how to install them with Daybreak on the Switch.
// This app never downloads or bundles Nintendo firmware, and never flashes firmware itself.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class FirmwareSource
    {
        public string SourcePath = "";
        public bool IsZip = false;
        public string TempDir = null;                  // extraction dir for zips (deleted by Cleanup)
        public string RootDir = "";                    // folder that holds the .nca files
        public List<string> NcaFiles = new List<string>();
        public List<string> OtherFiles = new List<string>();
        public string InferredVersion = "";
        public long TotalBytes = 0;
        public string Error = "";
        public bool Ok { get { return Error.Length == 0 && NcaFiles.Count > 0; } }

        public void Cleanup()
        {
            try { if (TempDir != null && Directory.Exists(TempDir)) Directory.Delete(TempDir, true); } catch { }
            TempDir = null;
        }
    }

    public class StageResult
    {
        public bool Ok = false;
        public bool Refused = false;
        public string Message = "";
        public string TargetPath = "";
        public int Uploaded = 0, Verified = 0;
        public List<string> Log = new List<string>();
    }

    public static class FirmwareStaging
    {
        public static bool ValidVersionName(string v)
        {
            return Regex.IsMatch(v ?? "", @"^[A-Za-z0-9][A-Za-z0-9._-]{0,40}$");
        }

        public static string InferVersion(string path)
        {
            string n = Path.GetFileName((path ?? "").TrimEnd('\\', '/'));
            if (n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            var m = Regex.Match(n, @"(\d{1,2}\.\d{1,2}\.\d{1,2})");
            if (m.Success) return m.Groups[1].Value;
            // parent folder name (e.g. ...\Firmware 23.6.0\contents)
            try
            {
                string parent = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(path)) ?? "");
                m = Regex.Match(parent ?? "", @"(\d{1,2}\.\d{1,2}\.\d{1,2})");
                if (m.Success) return m.Groups[1].Value;
            }
            catch { }
            return "";
        }

        public static FirmwareSource Inspect(string path)
        {
            var src = new FirmwareSource { SourcePath = path ?? "" };
            try
            {
                string dir;
                if (File.Exists(path) && ArchiveExtractV1761.IsSupportedArchive(path))
                {
                    // v1.7.70: .zip/.7z/.rar/.tar firmware all extract via the shared extractor.
                    src.IsZip = true;
                    src.TempDir = Path.Combine(Path.GetTempPath(), "smau_fw_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(src.TempDir);
                    string fwErr;
                    if (!ArchiveExtractV1761.TryExtract(path, src.TempDir, out fwErr))
                    { src.Error = "Could not extract the firmware archive: " + fwErr; return src; }
                    dir = src.TempDir;
                }
                else if (Directory.Exists(path)) dir = path;
                else { src.Error = "Select a folder or a .zip/.7z/.rar file that contains the firmware .nca files."; return src; }

                var all = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
                src.NcaFiles = all.Where(f => f.EndsWith(".nca", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                src.OtherFiles = all.Where(f => !f.EndsWith(".nca", StringComparison.OrdinalIgnoreCase)).ToList();
                // Prefer the folder that directly contains the most .nca files (firmware zips often nest a folder).
                var groups = src.NcaFiles.GroupBy(f => Path.GetDirectoryName(f)).OrderByDescending(g => g.Count()).ToList();
                src.RootDir = groups.Count > 0 ? groups[0].Key : dir;
                if (groups.Count > 0) src.NcaFiles = groups[0].OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                src.TotalBytes = src.NcaFiles.Sum(f => new FileInfo(f).Length);
                src.InferredVersion = InferVersion(path);
                if (src.InferredVersion.Length == 0) src.InferredVersion = InferVersion(src.RootDir.TrimEnd('\\') + "\\x");
                if (src.NcaFiles.Count == 0) src.Error = "No .nca files were found in " + path + ". Daybreak needs the extracted firmware .nca files.";
                else
                {
                    var dup = src.NcaFiles.GroupBy(f => Path.GetFileName(f).ToLowerInvariant()).FirstOrDefault(g => g.Count() > 1);
                    if (dup != null) src.Error = "Duplicate firmware file name " + dup.Key + " in the selection.";
                }
            }
            catch (Exception ex) { src.Error = "Could not read the firmware source: " + ex.Message; }
            return src;
        }

        // Components whose rows show "Update available" and that should be updated before a firmware install.
        public static List<string> PreFirmwareUpdates(IEnumerable<ComponentRow> rows)
        {
            var res = new List<string>();
            if (rows == null) return res;
            foreach (var r in rows)
            {
                if (r.StatusKind != "update") continue;
                string n = (r.Component ?? "").Trim().ToLowerInvariant();
                if (n.StartsWith("atmosph") || n.StartsWith("hekate") || n.StartsWith("sys-patch") || n.StartsWith("sigpatch"))
                    res.Add(r.Component + " (" + r.Installed + " → " + r.Latest + ")");
            }
            return res;
        }

        // ---------------- target helpers ----------------
        interface IStageTarget
        {
            string Describe();
            bool DirExists(string rel);
            bool FileExists(string rel);
            List<string> ListFiles(string rel);
            void MakeDir(string rel);
            void Put(string rel, string localFile);
            long Size(string rel);
            string ReadText(string rel);
            void Delete(string rel);
        }

        class SdTarget : IStageTarget
        {
            readonly string root;
            public SdTarget(string r) { root = r.TrimEnd('\\', '/') + "\\"; }
            string P(string rel) { return root + rel.Trim('/').Replace('/', '\\'); }
            public string Describe() { return "SD card drive " + root; }
            public bool DirExists(string rel) { return Directory.Exists(P(rel)); }
            public bool FileExists(string rel) { return File.Exists(P(rel)); }
            public List<string> ListFiles(string rel) { return DirExists(rel) ? Directory.GetFiles(P(rel)).Select(Path.GetFileName).ToList() : new List<string>(); }
            public void MakeDir(string rel) { Directory.CreateDirectory(P(rel)); }
            public void Put(string rel, string localFile) { File.Copy(localFile, P(rel), true); }
            public long Size(string rel) { return new FileInfo(P(rel)).Length; }
            public string ReadText(string rel) { try { return File.Exists(P(rel)) ? File.ReadAllText(P(rel)) : null; } catch { return null; } }
            public void Delete(string rel) { File.Delete(P(rel)); }
        }

        class FtpTarget : IStageTarget
        {
            readonly FtpFs fs; readonly string ip; readonly int port; readonly NetworkCredential cred;
            public FtpTarget(FtpFs f) { fs = f; ip = f.Ip; port = f.Port; string s; cred = AppSettings.Load().ResolveCredential(out s); }
            public string Describe() { return "Wi-Fi FTP " + ip + ":" + port; }
            public bool DirExists(string rel) { return fs.List(rel).Count > 0 || fs.Exists(rel); }
            public List<string> ListFiles(string rel) { return fs.List(rel).Where(e => !e.IsDir).Select(e => e.Name).ToList(); }
            public bool FileExists(string rel) { string d = DirOf(rel), n = NameOf(rel); return fs.List(d).Any(e => !e.IsDir && string.Equals(e.Name, n, StringComparison.OrdinalIgnoreCase)); }
            static string DirOf(string rel) { rel = rel.Trim('/'); int i = rel.LastIndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }
            static string NameOf(string rel) { rel = rel.Trim('/'); int i = rel.LastIndexOf('/'); return i < 0 ? rel : rel.Substring(i + 1); }

            FtpWebRequest Req(string rel, string method)
            {
                var req = (FtpWebRequest)WebRequest.Create("ftp://" + ip + ":" + port + "/" + rel.TrimStart('/'));
                req.Credentials = cred; req.Method = method; req.UseBinary = true; req.UsePassive = true; req.KeepAlive = false;
                req.Timeout = 15000; req.ReadWriteTimeout = 120000;
                return req;
            }
            public void MakeDir(string rel)
            {
                string cur = "";
                foreach (var part in rel.Trim('/').Split('/'))
                {
                    if (part.Length == 0) continue;
                    cur = cur.Length == 0 ? part : cur + "/" + part;
                    try { using (var r = Req(cur, WebRequestMethods.Ftp.MakeDirectory).GetResponse()) { } } catch { }
                }
            }
            public void Put(string rel, string localFile)
            {
                var req = Req(rel, WebRequestMethods.Ftp.UploadFile);
                using (var input = File.OpenRead(localFile))
                using (var output = req.GetRequestStream())
                {
                    var buf = new byte[262144]; int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0) output.Write(buf, 0, n);
                }
                using (var r = req.GetResponse()) { }
            }
            public long Size(string rel)
            {
                try { var req = Req(rel, WebRequestMethods.Ftp.GetFileSize); using (var r = (FtpWebResponse)req.GetResponse()) return r.ContentLength; }
                catch
                {
                    string d = DirOf(rel), n = NameOf(rel);
                    var e = fs.List(d).FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
                    return e != null ? e.Size : -1;
                }
            }
            public string ReadText(string rel)
            {
                try { var b = fs.ReadBytes(rel, 65536); return b == null ? null : System.Text.Encoding.UTF8.GetString(b); } catch { return null; }
            }
            public void Delete(string rel) { try { using (var r = Req(rel, WebRequestMethods.Ftp.DeleteFile).GetResponse()) { } } catch { } }
        }

        // v2.1.0: USB Bridge / MTP
        class UsbTargetV210 : IStageTarget
        {
            public readonly IPushTarget T;
            public UsbTargetV210(RemoteUsbFsV210 fs) { T = new RemoteUsbPushTargetV210(fs); }
            public string Describe() { return T.Describe(); }
            public bool DirExists(string rel) { return T.IsDir(rel); }
            public bool FileExists(string rel) { return T.Exists(rel) && !T.IsDir(rel); }
            public List<string> ListFiles(string rel) { return T.List(rel).Where(e => !e.IsDir).Select(e => e.Name).ToList(); }
            public void MakeDir(string rel) { T.MakeDir(rel); }
            public void Put(string rel, string localFile) { T.Put(rel, localFile); }
            public long Size(string rel) { return T.Size(rel); }
            public string ReadText(string rel) { return T.ReadText(rel); }
            public void Delete(string rel) { try { T.DeleteFile(rel); } catch { } }
        }

        // Smash heartbeat guard: reads smash_heartbeat.txt twice, 3 s apart. 1 = running, 0 = not, -1 = unknown.
        static int HeartbeatState(IStageTarget t)
        {
            var usbV210 = t as UsbTargetV210;
            if (usbV210 != null) return PushEngine.HeartbeatState(usbV210.T);
            const string p = "ultimate/autoupdater/smash_heartbeat.txt";
            string a = t.ReadText(p);
            if (a == null) return 0;
            System.Threading.Thread.Sleep(3000);
            string b = t.ReadText(p);
            if (b == null) return 0;
            return a.Trim() != b.Trim() ? 1 : 0;
        }

        public static string TargetFolder(string version) { return "firmware/" + version; }

        // Copies the .nca files to /firmware/<version>/ on the target and verifies each size.
        public static StageResult Stage(ISwitchFs target, FirmwareSource src, string version, bool replaceExisting, bool ignoreHeartbeat)
        {
            var res = new StageResult();
            res.TargetPath = "/firmware/" + version + "/";
            IStageTarget t;
            var sd = target as LocalSdFs;
            var ftp = target as FtpFs;
            if (sd != null) t = new SdTarget(sd.RootPath);
            else if (ftp != null) t = new FtpTarget(ftp);
            else if (target is RemoteUsbFsV210) t = new UsbTargetV210((RemoteUsbFsV210)target);   // v2.1.0
            else { res.Message = "No Switch target."; return res; }
            res.Log.Add("Firmware staging target: " + t.Describe());
            if (!src.Ok) { res.Message = src.Error.Length > 0 ? src.Error : "No firmware .nca files."; return res; }
            if (!ValidVersionName(version)) { res.Message = "Invalid version folder name."; return res; }

            if (!ignoreHeartbeat)
            {
                int hb = HeartbeatState(t);
                if (hb == 1) { res.Refused = true; res.Message = "Smash is running on the Switch. Close Smash (return to the Home Menu) and try again."; res.Log.Add("REFUSED: Smash heartbeat is changing."); return res; }
                res.Log.Add(hb == 0 ? "Smash heartbeat guard: Smash not running." : "Smash heartbeat guard: state unknown.");
            }

            string folder = TargetFolder(version);
            var existing = t.ListFiles(folder);
            if (existing.Count > 0 && !replaceExisting)
            {
                res.Message = res.TargetPath + " already contains " + existing.Count + " file(s).";
                res.Log.Add(res.Message);
                return res;
            }
            try
            {
                t.MakeDir("firmware");
                t.MakeDir(folder);
                if (existing.Count > 0)
                {
                    foreach (var f in existing) t.Delete(folder + "/" + f);
                    res.Log.Add("Cleared " + existing.Count + " existing file(s) from " + res.TargetPath);
                }
                foreach (var f in src.NcaFiles)
                {
                    string name = Path.GetFileName(f);
                    long len = new FileInfo(f).Length;
                    t.Put(folder + "/" + name, f);
                    res.Uploaded++;
                    long rs = t.Size(folder + "/" + name);
                    if (rs == len) res.Verified++;
                    else res.Log.Add("Size mismatch for " + name + ": local " + len + ", remote " + rs);
                }
                // Remove files Daybreak does not need? Other files are intentionally not copied.
                res.Ok = res.Uploaded == src.NcaFiles.Count && res.Verified == src.NcaFiles.Count;
                res.Message = res.Ok
                    ? res.Verified + " firmware file(s) staged and size-verified in " + res.TargetPath
                    : res.Verified + " of " + src.NcaFiles.Count + " firmware file(s) verified in " + res.TargetPath;
                res.Log.Add(res.Message);
            }
            catch (Exception ex) { res.Message = "Staging failed: " + ex.Message; res.Log.Add(res.Message); }
            return res;
        }

        public static string DaybreakInstructions(string version)
        {
            string p = "/firmware/" + version + "/";
            return "Firmware files are staged on your Switch SD card at:\n\n    " + p + "\n\n" +
                   "To install it with Daybreak:\n" +
                   "  1. Open the Homebrew Menu on your Switch and launch Daybreak\n" +
                   "  2. Tap Install and navigate to " + p + "\n" +
                   "  3. Tap Continue → Preserve settings → Install (FAT32 + exFAT) → Continue → Reboot\n\n" +
                   "Before installing, make sure Atmosphère, Hekate and your patches (sys-patch / sigpatches) support the new firmware.";
        }
    }
}
