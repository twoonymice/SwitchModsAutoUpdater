// v1.2.3: "Push Updates to Switch" — downloads every row marked "Update available" into a local staging folder,
// then writes the staged files to the Switch over Wi-Fi FTP or to a plugged-in SD card, after the Smash heartbeat guard.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class PushItem
    {
        public string Name = "", Category = "", Installed = "", Latest = "", Repo = "", UpdateType = "", Asset = "", TargetPath = "";
        public string TagOverride = "";   // v1.7.27: revert to a pinned previous release
        public bool NeedsReboot { get { return PushEngine.NeedsReboot(Category, UpdateType, Name); } }
        public bool Manual { get { return Repo.Length == 0; } }
        // v1.4.8: bundled / linked source — stage only this member file from the release.
        public bool SourceManaged = false;
        public string MemberFile = "", SwitchPath = "";
        public EffectiveSource Source = null;
        // v1.4.15: safety metadata for pre-update Wi-Fi / Online Risk checks
        public string CatalogId = "";
        public SafetyAssessment BeforeSafety = null;
    }

    public class PushItemResult
    {
        public string Name, Version = "", State = "", Detail = "";   // State: ok | failed | manual | skipped
        public int Files, Verified;
        public bool InstalledDisabled = false;   // v1.4.17: true when user chose "Install Disabled (Offline)" on safety warning
        public List<PushedFileRecord> PushedFiles = new List<PushedFileRecord>();   // v1.4.7: SD path + SHA-256 of each pushed file
    }

    public class PushResult
    {
        public bool Refused, Cancelled, NoTarget;
        public string Message = "", Target = "", StageDir = "";
        public List<PushItemResult> Items = new List<PushItemResult>();
        public List<string> Log = new List<string>();
        public List<string> ProtectedSkipped = new List<string>();
        public int Ok { get { return Items.Count(i => i.State == "ok"); } }
    }

    // Write/delete access to a Switch SD card (local drive) or Wi-Fi FTP.
    public interface IPushTarget
    {
        string Describe();
        void MakeDir(string rel);
        void Put(string rel, string localFile);
        long Size(string rel);
        string ReadText(string rel);
        bool Exists(string rel);
        bool IsDir(string rel);
        bool Get(string rel, string localFile);   // v1.3.1: download/copy an existing file (for automatic backups)
        List<FsEntry> List(string rel);
        void DeleteFile(string rel);
        void DeleteDir(string rel);
    }

    public partial class SdPushTarget : IPushTarget
    {
        readonly string root;
        public SdPushTarget(string r) { root = r.TrimEnd('\\', '/') + "\\"; }
        string P(string rel) { if (EmulatorModeV200.On) { string m = EmulatorModeV200.Map(root, rel); if (m != null) return m; } return root + rel.Trim('/').Replace('/', '\\'); }   // v2.0.0
        public string Describe() { return "SD card drive " + root; }
        public void MakeDir(string rel) { Directory.CreateDirectory(P(rel)); }
        public void Put(string rel, string localFile) { string dst = P(rel); if (EmulatorModeV200.On && !dst.StartsWith(root, StringComparison.OrdinalIgnoreCase)) Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.Copy(localFile, dst, true); }
        public long Size(string rel) { return File.Exists(P(rel)) ? new FileInfo(P(rel)).Length : -1; }
        public string ReadText(string rel) { try { return File.Exists(P(rel)) ? File.ReadAllText(P(rel)) : null; } catch { return null; } }
        public bool Exists(string rel) { string p = P(rel); return File.Exists(p) || Directory.Exists(p); }
        public bool IsDir(string rel) { return Directory.Exists(P(rel)); }
        public List<FsEntry> List(string rel)
        {
            var list = new List<FsEntry>();
            string p = P(rel);
            if (!Directory.Exists(p)) return list;
            try
            {
                foreach (var d in Directory.GetDirectories(p)) list.Add(new FsEntry { Name = Path.GetFileName(d), IsDir = true, Size = 0 });
                foreach (var f in Directory.GetFiles(p)) list.Add(new FsEntry { Name = Path.GetFileName(f), IsDir = false, Size = new FileInfo(f).Length });
            }
            catch { }
            return list;
        }
        public bool Get(string rel, string localFile)
        {
            string p = P(rel);
            if (!File.Exists(p)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(localFile));
            File.Copy(p, localFile, true);
            return true;
        }
        public string LocalRoot { get { return root; } }
        public void DeleteFile(string rel) { string p = P(rel); if (File.Exists(p)) File.Delete(p); }
        public void DeleteDir(string rel) { string p = P(rel); if (Directory.Exists(p)) Directory.Delete(p, false); }
    }

    public partial class FtpPushTarget : IPushTarget
    {
        readonly FtpFs fs; readonly string ip; readonly int port; readonly NetworkCredential cred;
        public FtpPushTarget(FtpFs f, NetworkCredential c) { fs = f; ip = f.Ip; port = f.Port; cred = c; }
        internal string FtpIp { get { return ip; } }
        internal int FtpPort { get { return port; } }
        internal NetworkCredential FtpCred { get { return cred; } }
        public string Describe() { return "Wi-Fi FTP " + ip + ":" + port; }
        FtpWebRequest Req(string rel, string method)
        {
            var req = (FtpWebRequest)WebRequest.Create("ftp://" + ip + ":" + port + "/" + rel.TrimStart('/'));
            req.Credentials = cred; req.Method = method; req.UseBinary = true; req.UsePassive = true; req.KeepAlive = false;
            req.Timeout = 15000; req.ReadWriteTimeout = 180000;
            return req;
        }
        static string DirOf(string rel) { rel = rel.Trim('/'); int i = rel.LastIndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }
        static string NameOf(string rel) { rel = rel.Trim('/'); int i = rel.LastIndexOf('/'); return i < 0 ? rel : rel.Substring(i + 1); }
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
            try { var req = Req(rel, WebRequestMethods.Ftp.GetFileSize); using (var r = (FtpWebResponse)req.GetResponse()) if (r.ContentLength >= 0) return r.ContentLength; }
            catch { }
            string d = DirOf(rel), n = NameOf(rel);
            var e = fs.List(d).FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
            return e != null ? e.Size : -1;
        }
        public string ReadText(string rel)
        {
            try { var b = fs.ReadBytes(rel, 65536); return b == null ? null : Encoding.UTF8.GetString(b); } catch { return null; }
        }
        public bool Exists(string rel) { return fs.Exists(rel); }
        public bool IsDir(string rel)
        {
            string d = DirOf(rel), n = NameOf(rel);
            var e = fs.List(d).FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
            return e != null && e.IsDir;
        }
        public List<FsEntry> List(string rel) { return fs.List(rel); }
        public bool Get(string rel, string localFile)
        {
            try
            {
                var req = Req(rel, WebRequestMethods.Ftp.DownloadFile);
                Directory.CreateDirectory(Path.GetDirectoryName(localFile));
                using (var r = req.GetResponse())
                using (var s = r.GetResponseStream())
                using (var f = File.Create(localFile))
                    s.CopyTo(f);
                return true;
            }
            catch { try { if (File.Exists(localFile)) File.Delete(localFile); } catch { } return false; }
        }
        public void DeleteFile(string rel)
        {
            using (var r = Req(rel, WebRequestMethods.Ftp.DeleteFile).GetResponse()) { }
        }
        public void DeleteDir(string rel)
        {
            using (var r = Req(rel, WebRequestMethods.Ftp.RemoveDirectory).GetResponse()) { }
        }
    }

    public static class PushEngine
    {
        public const string HeartbeatPath = "ultimate/autoupdater/smash_heartbeat.txt";

        public static bool NeedsReboot(string category, string updateType, string name)
        {
            if (EmulatorModeV200.On) return false;   // v2.0.0: emulator files apply on the next game launch
            string c = (category ?? "").Trim(), n = (name ?? "").ToLowerInvariant();
            if (c == "CFW" || c == "Patches" || c == "Sysmodule" || c == "Overlay" || c == "Smash Plugin") return true;   // v1.7.25: plugins load at game start
            if ((updateType ?? "").IndexOf("Hekate Reboot", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return n.StartsWith("atmosph") || n.StartsWith("hekate");
        }

        public static IPushTarget Wrap(ISwitchFs fs, NetworkCredential cred)
        {
            var sd = fs as LocalSdFs;
            if (sd != null) return new SdPushTarget(sd.RootPath);
            var usbV210 = fs as RemoteUsbFsV210;   // v2.1.0: USB Bridge / MTP
            if (usbV210 != null) return new RemoteUsbPushTargetV210(usbV210);
            var ftp = fs as FtpFs;
            if (ftp != null)
            {
                if (cred == null) { string s; cred = AppSettings.Load().ResolveCredential(out s); }
                return new FtpPushTarget(ftp, cred);
            }
            return null;
        }

        // Smash heartbeat guard: reads smash_heartbeat.txt twice, 3 s apart. 1 = running, 0 = not, -1 = unknown.
        public static int HeartbeatState(IPushTarget t)
        {
            var usbV210 = t as RemoteUsbPushTargetV210;   // v2.1.0: the USB Bridge reports Smash live
            var bridgeV210 = usbV210 != null ? usbV210.Fs as UsbBridgeFsV210 : null;
            if (bridgeV210 != null)
            {
                try { return bridgeV210.Client.Ping().SmashRunning ? 1 : 0; }
                catch (UsbBridgeExceptionV210 e) { if (e.Status == SwbuV210.ErrSmashRunning) return 1; return -1; }
                catch { return -1; }
            }
            string a = t.ReadText(HeartbeatPath);
            if (a == null) return 0;
            Thread.Sleep(3000);
            string b = t.ReadText(HeartbeatPath);
            if (b == null) return 0;
            return a.Trim() != b.Trim() ? 1 : 0;
        }

        static List<string> FilesUnder(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .Select(f => f.Substring(dir.Length).TrimStart('\\', '/').Replace('\\', '/')).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static bool SafeRel(string rel)
        {
            if (rel.Length == 0 || rel.Contains(":")) return false;
            return !rel.Split('/').Any(s => s == "..");
        }

        // Stages each item into its own folder under stageRoot (SD-root layout), then pushes the staged files.
        // dryRun: stage + heartbeat guard only, never writes to the target.
        public static PushResult Run(List<PushItem> items, IPushTarget target, string stageRoot, Action<string> progress, Func<bool> cancelled, bool dryRun, Func<SafetyWarningContext, SafetyUpdateDecision> safetyPrompt = null)
        {
            var res = new PushResult();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };
            if (target == null) { res.NoTarget = true; res.Message = "No Switch target: connect over Wi-Fi FTP or insert the SD card."; return res; }
            res.Target = target.Describe();
            res.StageDir = stageRoot;
            Directory.CreateDirectory(stageRoot);
            if (items != null)   // v1.5.13: Switch system firmware is NEVER included in any automatic push kit
            {
                var fwBlocked = items.Where(x => FirmwareExclusionGuardV1513.IsSwitchFirmware(x)).ToList();
                if (fwBlocked.Count > 0)
                {
                    items = items.Where(x => !fwBlocked.Contains(x)).ToList();
                    foreach (var fwItem in fwBlocked)
                    {
                        res.Items.Add(new PushItemResult { Name = fwItem.Name, State = "skipped", Detail = FirmwareExclusionGuardV1513.ManualLocalSuggestion(fwItem.Latest) });
                        log("Firmware exclusion guard: skipped " + fwItem.Name + " — " + FirmwareExclusionGuardV1513.ManualLocalSuggestion(fwItem.Latest));
                    }
                    if (items.Count == 0) { res.Message = "Switch system firmware is excluded from automatic push kits (manual local Daybreak install only)."; return res; }
                }
            }
            if (target is FtpPushTarget && items != null)   // v1.5.11: ftpsrv can never be written over live Wi-Fi FTP
            {
                var ftpBlocked = items.Where(x => LiveFtpGuardV1511.IsFtpsrv(x.CatalogId, x.Name)).ToList();
                if (ftpBlocked.Count > 0)
                {
                    items = items.Where(x => !ftpBlocked.Contains(x)).ToList();
                    foreach (var b in ftpBlocked) { res.Items.Add(new PushItemResult { Name = b.Name, State = "skipped", Detail = "Blocked over live Wi-Fi FTP — connect via " + LiveFtpGuardV1511.SdRoute + "." }); log("Live-FTP guard: skipped " + b.Name + " (cannot overwrite the running FTP server). Use " + LiveFtpGuardV1511.SdRoute + "."); }
                }
            }
            SourceLinks.ReleaseCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // v1.4.8: one download per bundle release
            string work = Path.Combine(stageRoot, "_downloads");
            Directory.CreateDirectory(work);
            var staged = new List<KeyValuePair<PushItemResult, List<string>>>();
            var skippedProtected = res.ProtectedSkipped;
            try
            {
                // 1) Stage locally (nothing touches the Switch yet).
                int i = 0;
                foreach (var it in items)
                {
                    if (cancelled != null && cancelled()) { res.Cancelled = true; break; }
                    i++;
                    var ir = new PushItemResult { Name = it.Name };
                    res.Items.Add(ir);
                    if (it.Manual) { ir.State = "manual"; ir.Detail = "No public release source — update it manually."; log("  MANUAL " + it.Name); continue; }
                    string itemDir = Path.Combine(stageRoot, "item" + i);
                    Directory.CreateDirectory(itemDir);
                    log("(" + i + "/" + items.Count + ") Staging " + it.Name + "…");
                    var bi = new BundleItem { Name = it.Name, Category = it.Category ?? "", Repo = it.Repo, Asset = it.Asset ?? "", TargetPath = it.TargetPath ?? "", Latest = it.Latest ?? "", TagOverride = it.TagOverride ?? "" };
                    BundleOutcome o;
                    try
                    {
                        if (it.SourceManaged && it.Source != null && !it.Source.Unlinked)
                        {
                            // v1.4.8: extract only this mod's file (member) from the bundle / linked release.
                            o = SourceLinks.StageMember(it.Source, it.MemberFile, it.Name, it.Category ?? "", it.SwitchPath ?? "", itemDir, work);
                            log("    " + (o.Ok ? "Member " + it.MemberFile + " from " + it.Source.Repo + " " + o.Version + ": " : "") + o.Detail);
                        }
                        else o = OfflineBundle.BuildOne(bi, itemDir, work, skippedProtected, m => log("    " + m));
                    }
                    catch (Exception ex) { o = new BundleOutcome { Name = it.Name, Detail = "Failed: " + ex.Message }; }
                    ir.Version = o.Version;
                    var files = FilesUnder(itemDir).Where(f =>
                    {
                        if (!SafeRel(f)) return false;
                        if (OfflineBundle.IsProtected(f)) { skippedProtected.Add(f); return false; }
                        if (UsbBridgeBundleV210.KeepDisabled(target, f)) return false;   // v2.1.0
                        return true;
                    }).ToList();
                    if (o.Ok && files.Count > 0)
                    {
                        // v1.4.15: pre-update Wi-Fi / Online Safety inspection BEFORE writing anything to the Switch
                        var incoming = SafetyClassifier.AssessIncomingPush(it, files);
                        string warnSum;
                        List<string> riskyFiles;
                        bool installDisabled = false;
                        if (SafetyClassifier.ShouldWarn(it.BeforeSafety, incoming, out warnSum, out riskyFiles))
                        {
                            var prompt = safetyPrompt ?? SafetyWarningDialog.DecisionHookForTest;
                            if (prompt != null)
                            {
                                var ctx = new SafetyWarningContext
                                {
                                    ItemName = it.Name,
                                    Category = it.Category ?? "",
                                    IsSmash = incoming.IsSmash,
                                    Before = it.BeforeSafety,
                                    Incoming = incoming,
                                    Summary = warnSum,
                                    RiskyFiles = riskyFiles,
                                    CanInstallDisabled = true,
                                    DisabledTargetHint = SafetyClassifier.DisabledHintFor(it.Category ?? "", false)
                                };
                                var dec = prompt(ctx);
                                if (dec == SafetyUpdateDecision.Cancel)
                                {
                                    ir.State = "skipped";
                                    ir.Detail = "Cancelled after safety warning — nothing written.";
                                    log("  CANCELLED (safety warning) " + it.Name + " — " + warnSum);
                                    continue;
                                }
                                if (dec == SafetyUpdateDecision.InstallDisabled)
                                {
                                    installDisabled = true;
                                    log("  INSTALL DISABLED (offline) " + it.Name + " — staging into disabled folder");
                                }
                            }
                        }
                        ir.InstalledDisabled = installDisabled;
                        ir.State = "staged"; ir.Files = files.Count; ir.Detail = files.Count + " file(s) staged" + (installDisabled ? " (disabled/offline)" : "");
                        var pairs = files.Select(f =>
                        {
                            string dst = installDisabled ? SafetyClassifier.RewriteRelForDisabled(f) : f;
                            if (!installDisabled && DisabledModsV2223.UpdateDisabledToo)
                                dst = DisabledModsV2223.UpdateDestination(dst, it.SwitchPath ?? "");
                            return itemDir + "|" + f + "|" + dst;
                        }).ToList();
                        staged.Add(new KeyValuePair<PushItemResult, List<string>>(ir, pairs));
                        log("  STAGED " + it.Name + " " + o.Version + " — " + files.Count + " file(s)" + (installDisabled ? " [disabled/offline]" : ""));
                    }
                    else { ir.State = "manual"; ir.Detail = o.Detail.Length > 0 ? o.Detail : "Nothing to install — update it manually."; log("  MANUAL " + it.Name + " — " + ir.Detail); }
                }
                try { Directory.Delete(work, true); } catch { }

                // 2) Smash heartbeat guard right before the first write.
                if (res.Cancelled) { res.Message = "Cancelled before anything was written to the Switch."; foreach (var ir in res.Items) if (ir.State == "staged") ir.State = "skipped"; return res; }
                if (staged.Count == 0) { res.Message = "Nothing could be staged automatically; see the manual items below."; return res; }
                log("Checking the Smash heartbeat guard (two reads, 3 s apart)…");
                int hb = HeartbeatState(target);
                if (hb == 1)
                {
                    res.Refused = true;
                    res.Message = "Push refused: Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was written.";
                    log("REFUSED: Smash heartbeat is changing — Smash is running.");
                    foreach (var ir in res.Items) if (ir.State == "staged") ir.State = "skipped";
                    return res;
                }
                log(hb == 0 ? "Smash heartbeat guard: Smash not running." : "Smash heartbeat guard: state unknown.");
                if (dryRun) { res.Message = "Dry run: " + staged.Count + " component(s) staged; nothing written to " + res.Target + "."; return res; }

                // v1.3.1: automatic backup session for every existing file that will be overwritten.
                var bk = BackupManager.Begin(items.Count == 1 ? "update_" + items[0].Name : "push_updates");
                if (bk != null)
                {
                    bk.Target = res.Target; log("Automatic backup: existing files that get overwritten will be saved to " + bk.Dir);
                    foreach (var kv0 in staged) { var it0 = items.FirstOrDefault(x => x.Name == kv0.Key.Name); bk.Items.Add(kv0.Key.Name + "\t" + (it0 != null ? it0.Installed : "") + "\t" + kv0.Key.Version); }
                }

                // 3) Push staged files, creating remote folders and verifying sizes.
                log("Pushing to " + res.Target + "…");
                foreach (var kv in staged)
                {
                    var ir = kv.Key;
                    if (bk != null) bk.CurrentItem = ir.Name;   // v1.7.27
                    if (cancelled != null && cancelled()) { res.Cancelled = true; ir.State = "skipped"; ir.Detail = "Cancelled before this component was written."; continue; }
                    int ok = 0; string err = "";
                    int fileNo = 0;
                    foreach (var sf in kv.Value)
                    {
                        string[] parts = sf.Split('|');
                        string itemDir = parts[0], srcRel = parts[1], dstRel = parts.Length > 2 ? parts[2] : parts[1];
                        string local = Path.Combine(itemDir, srcRel.Replace('/', Path.DirectorySeparatorChar));
                        try
                        {
                            int slash = dstRel.LastIndexOf('/');
                            if (slash > 0) target.MakeDir(dstRel.Substring(0, slash));
                            long len = new FileInfo(local).Length;
                            BackupManager.BeforeChange(target, dstRel);   // v1.3.1: automatic backup of the file being overwritten
                            fileNo++;
                            log("    Pushing file " + fileNo + "/" + kv.Value.Count + ": " + dstRel + " (" + len.ToString("N0") + " bytes)…");
                            target.Put(dstRel, local);
                            long rs = target.Size(dstRel);
                            if (rs == len) { ok++; log("    OK  " + dstRel + " (" + len.ToString("N0") + " bytes, size verified)"); try { ir.PushedFiles.Add(new PushedFileRecord { Rel = dstRel.Trim('/'), Sha256 = AssetStatus.Sha256Of(File.ReadAllBytes(local)), Size = len }); } catch { } }   // v1.4.7
                            else { err = "size mismatch for " + dstRel + " (local " + len + ", on Switch " + rs + ")"; log("    FAIL " + err); }
                        }
                        catch (Exception ex) { err = dstRel + ": " + ex.Message; log("    FAIL " + err); }
                    }
                    ir.Verified = ok;
                    if (ok == kv.Value.Count) { ir.State = "ok"; ir.Detail = ok + " file(s) pushed and size-verified"; }
                    else { ir.State = "failed"; ir.Detail = ok + " of " + kv.Value.Count + " file(s) verified" + (err.Length > 0 ? " — " + err : ""); }
                    log((ir.State == "ok" ? "  PUSHED " : "  FAILED ") + ir.Name + " " + ir.Version + " — " + ir.Detail);
                }
                PostPushState.RecordPushResults(items, res);   // v1.4.7: remember pushed tag + SHA-256 in installed_versions.json
                int failed = res.Items.Count(x => x.State == "failed");
                res.Message = (res.Cancelled ? "Cancelled. " : "") + res.Ok + " component(s) pushed to " + res.Target + (failed > 0 ? ", " + failed + " failed" : "") + ".";
                string bkMsg = BackupManager.End();
                if (bkMsg.Length > 0) { log(bkMsg); res.Message += " " + bkMsg; }
                return res;
            }
            finally { SourceLinks.ReleaseCache = null; try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { } }
        }
    }

    public partial class PushDialog : Window
    {
        static string CompatWarningFor(List<PushItem> items)
        {
            var cv = MainWindow.LastConsoleVersions;
            if (cv == null) return "";
            if (EmulatorModeV200.On) return cv.SsbuNewerAvailable ? "SSBU " + cv.Ssbu + " is older than the latest " + cv.OfficialSsbu + "." : "";   // v2.0.0
            var warns = new List<string>();
            try
            {
                if (cv.HosNewerAvailable) warns.Add("Switch firmware " + cv.Hos + " is older than the latest official " + cv.OfficialHos + " — update Atmosphère/Hekate/sys-patch before installing newer firmware in Daybreak.");
                if (cv.SsbuNewerAvailable) warns.Add("SSBU " + cv.Ssbu + " is older than the latest " + cv.OfficialSsbu + ".");
            }
            catch { }
            return string.Join(" ", warns.ToArray());
        }

        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));

        readonly List<PushItem> items;
        readonly List<CheckBox> checks = new List<CheckBox>();
        readonly Func<ISwitchFs> resolveTarget;
        readonly Action<string> appLog;
        readonly Action onFinished;
        ISwitchFs targetFs;
        IPushTarget target;
        TextBlock targetText, countText, summaryText;
        Border preflightHost;
        public PreflightReport LastPreflight;
        TextBox logBox;
        ProgressBar progress;
        TextBlock statusTextV1722;   // v1.7.22: live "what file is it on" line
        Button pushBtn, closeBtn, allBtn, noneBtn;
        StackPanel listPanel;
        List<TextBlock> rowStatusV1719 = new List<TextBlock>();
        List<Button> manualBtnV1725 = new List<Button>();   // v1.7.25: "View manual step" next to skipped rows
        volatile bool cancel;
        bool running, finished;
        public bool PushedAnything { get; private set; }
        public PushResult LastResult { get; private set; }   // v1.4.7
        MainWindow ownerV162;   // v1.6.2: for the optional RCM dongle auto-sync
        // v1.7.42: RCM dongle payload update section
        class DonglePushRowV1742 { public string Root, Slot, Target, Label; public CheckBox Check; public TextBlock Status; }
        readonly List<DonglePushRowV1742> dongleRowsV1742 = new List<DonglePushRowV1742>();
        TextBlock dongleEmptyTextV1742;
        ProgressBar dongleProgressV1743; bool dongleHookedV1743;
        ScrollViewer listViewerV1717;
        public double ListMinHeightForTestV1717 { get { return listViewerV1717 == null ? 0 : listViewerV1717.MinHeight; } }

        public PushDialog(Window owner, List<PushItem> items, Func<ISwitchFs> resolveTarget, Action<string> appLog, Action onFinished)
        {
            this.items = items; this.resolveTarget = resolveTarget; this.appLog = appLog; this.onFinished = onFinished;
            Owner = owner; ownerV162 = owner as MainWindow;

            Title = EmulatorModeV200.Words("Push Updates to Switch");
            Width = 860; MinWidth = 660; MinHeight = 520;
            // v1.7.17: use nearly the full work-area height so the updates list
            // panel is long enough to fit the window instead of cut off short.
            Height = SystemParameters.WorkArea.Height * 0.92; Width = Math.Min(980, SystemParameters.WorkArea.Width * 0.9);
            WindowStartupLocation = WindowStartupLocation.CenterScreen; UiThemeV1423.ApplyToWindow(this); // v1.7.18: full-height dialog must not overflow workarea
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;

            var root = new DockPanel { Margin = new Thickness(16) };
            var head = new StackPanel();
            AddUnlinkedNoticeV221(head);   // v2.2.1: mods without a linked source
            head.Children.Add(new TextBlock { Text = EmulatorModeV200.Words("Push Updates to Switch"), FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Fg });
            head.Children.Add(new TextBlock
            {
                Text = EmulatorModeV200.On ? "Tick the updates to install. Each one is downloaded from its public GitHub release and applied to your emulator folders." : "Tick the updates to install. Each one is downloaded from its public GitHub release into a temporary folder on this PC first, then written to the Switch. The Smash heartbeat guard runs right before anything is written, and your personal configs are never overwritten.",
                TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(0, 6, 0, 8)
            });
            targetText = new TextBlock { Text = EmulatorModeV200.Words("Target: looking for your Switch…"), Foreground = Accent, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            head.Children.Add(targetText);
            preflightHost = new Border { Background = Panel, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8) };
            preflightHost.Child = new TextBlock { Text = "Pre-Flight Check: waiting for target…", Foreground = Muted };
            head.Children.Add(preflightHost);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var bottom = new StackPanel();
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            pushBtn = Btn(EmulatorModeV200.Words("Push Selected Updates"), true, (s, e) => ConfirmAndStart());
            pushBtn.IsEnabled = false;
            closeBtn = Btn("Close", false, (s, e) => { if (running) cancel = true; else Close(); });
            btnRow.Children.Add(pushBtn); btnRow.Children.Add(closeBtn);
            bottom.Children.Add(btnRow);
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);

            var body = new DockPanel();
            var selRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var selBtns = new StackPanel { Orientation = Orientation.Horizontal };
            allBtn = Btn("Select All", false, (s, e) => SetAll(true)); allBtn.Margin = new Thickness(0, 0, 8, 0);
            noneBtn = Btn("Select None", false, (s, e) => SetAll(false)); noneBtn.Margin = new Thickness(0);
            selBtns.Children.Add(allBtn); selBtns.Children.Add(noneBtn);
            DockPanel.SetDock(selBtns, Dock.Left); selRow.Children.Add(selBtns);
            countText = new TextBlock { Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            selRow.Children.Add(countText);
            DockPanel.SetDock(selRow, Dock.Top); body.Children.Add(selRow);

            progress = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 4, 0, 6), Foreground = Accent, Background = Panel2, BorderThickness = new Thickness(0) };
            DockPanel.SetDock(progress, Dock.Bottom); body.Children.Add(progress);
            statusTextV1722 = new TextBlock { Text = "", Foreground = Accent, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(statusTextV1722, Dock.Bottom); body.Children.Add(statusTextV1722);
            summaryText = new TextBlock { Foreground = Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
            DockPanel.SetDock(summaryText, Dock.Bottom); body.Children.Add(summaryText);
            logBox = new TextBox { IsReadOnly = true, Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x14)), Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD1, 0xE0)), BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas"), FontSize = 12, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap, Height = 100, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(logBox, Dock.Bottom); body.Children.Add(logBox);

            listPanel = new StackPanel();
            foreach (var it in items)
            {
                var cb = new CheckBox { IsChecked = true, Foreground = Fg, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, 6, 8, 6) };
                cb.Checked += (s, e) => UpdateCount(); cb.Unchecked += (s, e) => UpdateCount();
                checks.Add(cb);
                var text = new StackPanel { Margin = new Thickness(0, 3, 0, 3) };
                // v1.7.35: name + open-in-browser icon + Details button, same as the main list.
                var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
                nameRow.Children.Add(new TextBlock { Text = it.Name, FontWeight = FontWeights.SemiBold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center });
                var rowForItem = ownerV162 != null ? ownerV162.RowForPushItemV1735(it.Name) : null;
                string browserUrl = rowForItem != null ? BrowserLinks.UrlFor(rowForItem) : (it.Repo.Length > 0 ? "https://github.com/" + it.Repo : "");
                if (browserUrl.Length > 0)
                {
                    // v1.7.38: same external-link icon as the mod list (box + arrow Path, #94A3B8).
                    var extPath = new System.Windows.Shapes.Path { Stroke = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)), StrokeThickness = 2.2, StrokeStartLineCap = System.Windows.Media.PenLineCap.Round, StrokeEndLineCap = System.Windows.Media.PenLineCap.Round, StrokeLineJoin = System.Windows.Media.PenLineJoin.Round, Data = System.Windows.Media.Geometry.Parse("M18,13 V19 A2,2 0 0 1 16,21 H5 A2,2 0 0 1 3,19 V8 A2,2 0 0 1 5,6 H11 M15,3 H21 V9 M10,14 L21,3") };
                    var extCanvas = new Canvas { Width = 24, Height = 24 }; extCanvas.Children.Add(extPath);
                    var linkBtn = new Button { Content = new Viewbox { Width = 13, Height = 13, Child = extCanvas }, Width = 16, Height = 18, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(0), ToolTip = "Open in browser: " + browserUrl, Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
                    linkBtn.MouseEnter += (s2, e2) => extPath.Stroke = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                    linkBtn.MouseLeave += (s2, e2) => extPath.Stroke = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
                    string urlCap = browserUrl;
                    linkBtn.Click += (s2, e2) => BrowserLinks.Open(urlCap);
                    nameRow.Children.Add(linkBtn);
                }
                if (rowForItem != null)
                {
                    var detailsBtn = new Button { Content = "Details", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(7, 0, 7, 0), Height = 20, MinWidth = 48, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand, Background = Panel2, BorderThickness = new Thickness(0), Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, ToolTip = "View details, same as the Details button in the mod list" };
                    var rrCap = rowForItem; var itCap = it;
                    detailsBtn.Click += (s2, e2) =>
                    {
                        if (ownerV162 != null) ownerV162.OpenDetailsForRowV1735(rrCap, itCap.NeedsReboot, this);   // v1.7.77: origin-owned, never silent
                        else MainWindow.NotifyDetailsErrorV1777(this, rrCap.Component, new InvalidOperationException("The main window is not available."));
                    };
                    nameRow.Children.Add(detailsBtn);
                }
                text.Children.Add(nameRow);
                string ver = (it.Installed.Length > 0 ? it.Installed : "?") + "  →  " + (it.Latest.Length > 0 ? it.Latest : "?");
                var meta = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap };
                meta.Inlines.Add(new System.Windows.Documents.Run(ver + "    ·    " + (it.Category.Length > 0 ? it.Category : "Other")));
                if (it.NeedsReboot) meta.Inlines.Add(new System.Windows.Documents.Run("    ·    needs a Switch reboot afterwards") { Foreground = Amber });
                if (it.Manual) meta.Inlines.Add(new System.Windows.Documents.Run("    ·    no public auto-download (manual step)") { Foreground = Amber });
                if (it.Asset.Length > 0 && it.TargetPath.Length > 0) meta.Inlines.Add(new System.Windows.Documents.Run("    ·    " + it.Asset + " → sd:/" + it.TargetPath));
                if (it.UpdateType.Length > 0) meta.Inlines.Add(new System.Windows.Documents.Run("    ·    " + it.UpdateType));
                text.Children.Add(meta);
                // v1.7.35: previous versions (local backups now, online releases fetched async).
                var prevText = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
                var localPrev = RevertEngineV1727.LocalFor(it.Name).Select(b => b.FromVersion).Where(v => v.Length > 0).Distinct().ToList();
                prevText.Text = localPrev.Count > 0 ? "Previous versions (backed up): " + string.Join(", ", localPrev.ToArray()) : "";
                text.Children.Add(prevText);
                if (it.Repo.Length > 0)
                {
                    var itCap2 = it; var prevCap = prevText;
                    var th = new Thread(() =>
                    {
                        try
                        {
                            var tags = RevertEngineV1727.FetchReleaseTags(itCap2.Repo);
                            var show = RevertEngineV1727.OnlineToShow(tags, itCap2.Installed, RevertEngineV1727.LocalFor(itCap2.Name)).Where(v => v.TrimStart('v', 'V') != (itCap2.Latest ?? "").TrimStart('v', 'V')).ToList();
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (show.Count == 0) return;
                                string online = "Previous releases online: " + string.Join(", ", show.Take(6).ToArray());
                                prevCap.Text = prevCap.Text.Length > 0 ? prevCap.Text + "    ·    " + online : online;
                            }));
                        }
                        catch { }
                    });
                    th.IsBackground = true; th.Start();
                }
                var rowStatus = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                rowStatusV1719.Add(rowStatus);
                var manualBtn = new Button { Content = "View manual step", Visibility = Visibility.Collapsed, Margin = new Thickness(10, 2, 0, 2), Padding = new Thickness(10, 3, 10, 3), Foreground = Fg, Background = Panel2, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
                manualBtnV1725.Add(manualBtn);
                var statusRow = new StackPanel { Orientation = Orientation.Horizontal };
                statusRow.Children.Add(rowStatus); statusRow.Children.Add(manualBtn);
                text.Children.Add(statusRow);
                var row = new DockPanel();
                DockPanel.SetDock(cb, Dock.Left); row.Children.Add(cb); row.Children.Add(text);
                listPanel.Children.Add(new Border { Child = row, BorderBrush = Panel2, BorderThickness = new Thickness(0, 0, 0, 1) });
            }
            if (!EmulatorModeV200.On) BuildDongleSectionV1742();   // v1.7.42
            listViewerV1717 = new ScrollViewer { Content = listPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Panel, Padding = new Thickness(6), MinHeight = 220 };
            body.Children.Add(listViewerV1717);
            root.Children.Add(body);
            Content = root;
            UpdateCount();
            Closing += (s, e) => { if (running) { cancel = true; e.Cancel = true; } };
            Closed += (s, e) => { if (PushedAnything && onFinished != null) onFinished(); };

            var t = new Thread(() =>
            {
                ISwitchFs fs = null;
                try { fs = resolveTarget(); } catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    targetFs = fs;
                    target = fs == null ? null : PushEngine.Wrap(fs, null);
                    if (target == null) targetText.Text = "Target: not connected — make sure your PC and Switch are on the same Wi-Fi and ftpsrv is running, or insert the Switch SD card into this PC.";
                    else if (EmulatorModeV200.On) targetText.Text = "Target: " + EmulatorModeV200.Active.Name + " emulator (" + EmulatorModeV200.Active.SdRoot + ")";
                    else targetText.Text = "Target: " + target.Describe() + "  (Switch SD card root)";
                    UpdateCount();
                    var tg = target;
                    var pt = new Thread(() =>
                    {
                        PreflightReport rep;
                        try { rep = Preflight.Run(tg, 0, CompatWarningFor(items), true); } catch (Exception ex) { rep = new PreflightReport(); rep.Items.Add(new PreflightItem { Name = "Pre-Flight Check", Level = "warn", Detail = ex.Message }); }
                        Dispatcher.BeginInvoke(new Action(() => { LastPreflight = rep; preflightHost.Child = Preflight.Render(rep); if (rep.Blocked) pushBtn.IsEnabled = false; }));
                    });
                    pt.IsBackground = true; pt.Start();
                }));
            });
            t.IsBackground = true; t.Start();
        }

        Button Btn(string text, bool primary, RoutedEventHandler h)
        {
            var b = new Button { Content = text, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 5, 14, 5), Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += h;
            return b;
        }

        void SetAll(bool on) { foreach (var c in checks) c.IsChecked = on; UpdateCount(); }

        List<PushItem> Selected()
        {
            var r = new List<PushItem>();
            for (int i = 0; i < items.Count; i++) if (checks[i].IsChecked == true) r.Add(items[i]);
            return r;
        }

        void UpdateCount()
        {
            int n = Selected().Count;
            int dn = SelectedDongleRowsV1742().Count;   // v1.7.42 audit: dongle-only push must enable the button
            countText.Text = n + " of " + items.Count + " update(s) selected" + (dn > 0 ? " + " + dn + " dongle payload(s)" : "");
            pushBtn.IsEnabled = (n + dn) > 0 && !running && !finished && (target != null || n == 0);
            pushBtn.Content = EmulatorModeV200.Words((n + dn) > 0 ? "Push Selected Updates (" + (n + dn) + ")" : "Push Selected Updates");
        }

        void Log(string s)
        {
            if (statusTextV1722 != null && s != null && s.Trim().Length > 0)
                statusTextV1722.Text = s.Trim();
            if (logBox.Visibility != Visibility.Visible) logBox.Visibility = Visibility.Visible;
            logBox.AppendText(s + "\r\n"); logBox.ScrollToEnd();
            if (appLog != null) appLog(s);
        }

        // v1.7.25: explain a skipped item and the manual step, with the download page if known.
        void ShowManualStepV1725(PushItem it, PushItemResult rr)
        {
            string detail = (rr.Detail ?? "").Trim();
            string url = "";
            var m = System.Text.RegularExpressions.Regex.Match(detail, "https?://\\S+");
            if (m.Success) url = m.Value.TrimEnd('.', ')');
            string msg = it.Name + " was skipped — nothing was written for it.\n\nWhy: " + (detail.Length > 0 ? detail : "No automatic download was found for it.")
                + "\n\nManual step: download it yourself" + (url.Length > 0 ? " from the page below" : " from the project's release page")
                + ", then copy its files onto the SD card in the same layout as the download (homebrew .nro files go in switch/, overlays in switch/.overlays/, Smash plugins in atmosphere/contents/01006A800016E000/romfs/skyline/plugins/)."
                + (it.NeedsReboot ? "\n\nAfter copying, reboot the Switch (or restart the game for Smash plugins) so it takes effect." : "");
            if (url.Length > 0)
            {
                if (MessageBox.Show(this, msg + "\n\nOpen the download page now?", "Manual step — " + it.Name, MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                { try { System.Diagnostics.Process.Start(url); } catch { } }
            }
            else MessageBox.Show(this, msg, "Manual step — " + it.Name, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // v1.7.42: RCM Dongle section — available payload updates with checkboxes, or "up to date".
        void BuildDongleSectionV1742()
        {
            var head = new TextBlock { Text = "RCM Dongle", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = Fg, Margin = new Thickness(4, 12, 0, 4) };
            listPanel.Children.Add(head);
            dongleEmptyTextV1742 = new TextBlock { Text = "Checking RCM dongle payload versions…", Foreground = Muted, Margin = new Thickness(4, 2, 0, 6) };
            listPanel.Children.Add(dongleEmptyTextV1742);
            dongleProgressV1743 = new ProgressBar { IsIndeterminate = true, Height = 6, Margin = new Thickness(4, 0, 4, 8) };   // v1.7.43
            listPanel.Children.Add(dongleProgressV1743);
            ScanDongleV1743();
            if (!dongleHookedV1743)
            {
                dongleHookedV1743 = true;
                DongleSlotStatusV167.LatestChanged += () => { try { Dispatcher.BeginInvoke(new Action(() => { if (!finished && !running) ScanDongleV1743(); })); } catch { } };
            }
        }

        void ScanDongleV1743()
        {
            var t = new Thread(() =>
            {
                var rows = new List<DonglePushRowV1742>();
                try
                {
                    foreach (var d in RcmDongleSyncV1514.Detect())
                    {
                        foreach (var slot in DongleSlotsV162.ListSlots(d.Root))
                        {
                            string payloadPath = System.IO.Path.Combine(slot.Path, "payload.bin");
                            var detected = slot.HasPayload ? PayloadFingerprintV166.InspectFile(payloadPath) : new PayloadInfoV166();
                            string eff = DongleSlotTargetsV166.ResolveEffectiveTarget(slot.Name, detected);
                            if (!DongleSlotTargetsV166.IsUpdatableTarget(eff)) continue;
                            if (DongleSlotStatusV167.Evaluate(eff, detected) != 2) continue;   // only available updates
                            rows.Add(new DonglePushRowV1742 { Root = d.Root, Slot = slot.Name, Target = eff,
                                Label = slot.Name + "  —  " + detected.ShortBadge() + "  →  " + DongleSlotTargetsV166.DescribeTarget(eff) + " (latest)" });
                        }
                    }
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (DongleSlotStatusV167.AnyPendingV1743) { dongleEmptyTextV1742.Text = "Checking RCM dongle payload versions…"; return; }   // v1.7.43: bar keeps spinning until fetch lands
                    if (dongleProgressV1743 != null) dongleProgressV1743.Visibility = Visibility.Collapsed;
                    if (rows.Count == 0) { dongleEmptyTextV1742.Text = "RCM dongle is up to date"; return; }
                    if (dongleRowsV1742.Count > 0) return;   // already rendered
                    dongleEmptyTextV1742.Visibility = Visibility.Collapsed;
                    foreach (var r in rows)
                    {
                        var cb = new CheckBox { IsChecked = true, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 6, 8, 6) };
                        cb.Checked += (s3, e3) => UpdateCount(); cb.Unchecked += (s3, e3) => UpdateCount();
                        r.Check = cb;
                        var st = new TextBlock { Foreground = Amber, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Text = "Update available" };
                        r.Status = st;
                        var row = new DockPanel { LastChildFill = true };
                        DockPanel.SetDock(cb, Dock.Left); row.Children.Add(cb);
                        DockPanel.SetDock(st, Dock.Right); row.Children.Add(st);
                        row.Children.Add(new TextBlock { Text = r.Label, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                        listPanel.Children.Add(new Border { Child = row, BorderBrush = Panel2, BorderThickness = new Thickness(0, 0, 0, 1) });
                        dongleRowsV1742.Add(r);
                    }
                    UpdateCount();
                }));
            });
            t.IsBackground = true; t.Start();
        }

        List<DonglePushRowV1742> SelectedDongleRowsV1742()
        {
            var r = new List<DonglePushRowV1742>();
            foreach (var d in dongleRowsV1742) if (d.Check != null && d.Check.IsChecked == true) r.Add(d);
            return r;
        }

        void ConfirmAndStart()
        {
            var sel = Selected();
            var dongleSel = SelectedDongleRowsV1742();   // v1.7.42
            if ((sel.Count == 0 && dongleSel.Count == 0) || target == null || running) return;   // v1.7.42
            if (LastPreflight != null && LastPreflight.Blocked) { MessageBox.Show(this, "Pre-Flight Check blocked this push:\n\n" + LastPreflight.Text(), "Pre-Flight Check", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            int reboot = sel.Count(x => x.NeedsReboot), manual = sel.Count(x => x.Manual);
            string msg = (EmulatorModeV200.On ? "Apply " + sel.Count + " update(s) to the emulator?\n\nTarget: " + EmulatorModeV200.Active.SdRoot : "Push " + sel.Count + " update(s) to the Switch?\n\nTarget: " + target.Describe()) + "\n\n"
                + string.Join("\n", sel.Select(x => "  • " + x.Name + "  (" + x.Installed + " → " + x.Latest + ")" + (x.NeedsReboot ? "  [reboot]" : "") + (x.Manual ? "  [manual]" : "")).ToArray())
                + "\n\nExisting files are replaced by the latest versions; personal configs (config.ini, hekate_ipl.ini, atmosphere/config/, bootloader/ini/) are never touched."
                + (reboot > 0 ? "\n" + reboot + " item(s) need a Switch reboot afterwards." : "")
                + (manual > 0 ? "\n" + manual + " item(s) have no public auto-download and will be listed as manual steps." : "")
                + "\n\nNothing is written until you click Yes.";
            if (MessageBox.Show(this, msg, EmulatorModeV200.Words("Confirm Push Updates to Switch"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { Log("Push cancelled by user — nothing written."); return; }
            var sdTgtV159 = target as SdPushTarget;   // v1.5.9: exFAT / low free-space pre-flight check
            if (sdTgtV159 != null && !SdPreflightV159.ConfirmIfNeeded(this, sdTgtV159.LocalRoot, 0, "pushing updates")) { Log("Push cancelled at the SD card check — nothing written."); return; }
            var guardedV1511 = LiveFtpGuardV1511.FilterPushSelection(this, target, sel, m => Log(m));   // v1.5.11: Live-FTP core system push guard
            if (guardedV1511 == null) return;
            sel = guardedV1511;
            Start(sel, dongleSel);   // v1.7.42
        }

        void Start(List<PushItem> sel, List<DonglePushRowV1742> dongleSel = null)
        {
            running = true; cancel = false;
            if (!MainWriteNotifierV1435.TryBegin(Owner, "Pushing updates")) { running = false; pushBtn.IsEnabled = true; closeBtn.Content = "Close"; foreach (var c in checks) c.IsEnabled = true; allBtn.IsEnabled = true; noneBtn.IsEnabled = true; progress.IsIndeterminate = false; MessageBox.Show(this, "⚠ Another SD write is already running. Wait for it to finish, then push again.", "Push Updates", MessageBoxButton.OK, MessageBoxImage.Warning); return; }   // v1.7.37 gate
            allBtn.IsEnabled = false; noneBtn.IsEnabled = false; foreach (var c in checks) c.IsEnabled = false;
            pushBtn.IsEnabled = false; closeBtn.Content = "Cancel";
            progress.IsIndeterminate = true; summaryText.Text = "";
            Log("=== " + EmulatorModeV200.Words("Push Updates to Switch") + " (" + sel.Count + " selected) → " + target.Describe() + " ===");
            string stage = Path.Combine(Path.GetTempPath(), "sua_push_" + Guid.NewGuid().ToString("N"));
            var t = new Thread(() =>
            {
                PushResult res = null; string error = null;
                try
                {
                    if (sel.Count > 0) res = PushEngine.Run(sel, target, stage, m => Dispatcher.BeginInvoke(new Action(() => Log(m))), () => cancel, false, ctx => SafetyWarningDialog.Prompt(this, ctx));
                    else res = new PushResult();
                    // v1.7.42: checked RCM dongle payload updates, via the existing slot updater.
                    if (dongleSel != null) foreach (var dr in dongleSel)
                    {
                        if (cancel) break;
                        var drCap = dr;
                        Dispatcher.BeginInvoke(new Action(() => { Log("Updating RCM dongle slot " + drCap.Slot + "…"); if (drCap.Status != null) drCap.Status.Text = "Updating…"; }));
                        string msg2;
                        try { msg2 = DongleSlotTargetsV166.UpdateSingleSlot(dr.Root, dr.Slot, dr.Target); }
                        catch (Exception ex2) { msg2 = "Failed: " + ex2.Message; }
                        bool ok2 = msg2 != null && msg2.IndexOf("fail", StringComparison.OrdinalIgnoreCase) < 0;
                        Dispatcher.BeginInvoke(new Action(() => { Log("RCM dongle " + drCap.Slot + ": " + msg2); if (drCap.Status != null) { drCap.Status.Text = ok2 ? "✓ Updated" : "✗ Failed"; drCap.Status.Foreground = ok2 ? new SolidColorBrush(Color.FromRgb(0x4C, 0xE0, 0x7A)) : new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)); } }));
                        res.Items.Add(new PushItemResult { Name = "RCM dongle " + dr.Slot, State = ok2 ? "ok" : "failed", Detail = msg2 });
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    MainWriteNotifierV1435.End(Owner);   // v1.7.36
                    running = false;
                    progress.IsIndeterminate = false; progress.Value = 100;
                    closeBtn.Content = "Close";
                    if (error != null) { summaryText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)); summaryText.FontSize = 15; summaryText.FontWeight = FontWeights.Bold; summaryText.Text = "✗ Push failed: " + error; MessageBox.Show(this, "✗ Push failed: " + error, "Push Updates to Switch", MessageBoxButton.OK, MessageBoxImage.Error); Log("Push failed: " + error); finished = true; return; }
                    finished = true;
                    PushedAnything = res.Ok > 0;
                    LastResult = res;   // v1.4.7
                    var sb = new StringBuilder();
                    if (res.Refused) sb.Append(res.Message);
                    else
                    {
                        int failed = res.Items.Count(x => x.State == "failed");
                        int manual = res.Items.Count(x => x.State == "manual");
                        int skipped = res.Items.Count(x => x.State == "skipped");
                        sb.Append(res.Ok + " succeeded");
                        if (failed > 0) sb.Append(", " + failed + " failed");
                        if (manual > 0) sb.Append(", " + manual + " skipped (manual step): " + string.Join(", ", res.Items.Where(x => x.State == "manual").Select(x => x.Name).ToArray()));
                        if (skipped > 0) sb.Append(", " + skipped + " not written");
                        sb.Append(".");
                        if (res.Cancelled) sb.Insert(0, "Cancelled. ");
                        var rebooted = sel.Where(x => x.NeedsReboot && res.Items.Any(r => r.Name == x.Name && r.State == "ok")).Select(x => x.Name).ToList();
                        if (rebooted.Count > 0) sb.Append("\nReboot your Switch (restart Atmosphère / Hekate) so these take effect: " + string.Join(", ", rebooted.ToArray()) + ".");
                        if (res.ProtectedSkipped.Count > 0) sb.Append("\nPersonal config files were left untouched: " + string.Join(", ", res.ProtectedSkipped.Distinct().ToArray()) + ".");
                    }
                    summaryText.Text = sb.ToString();
                    summaryText.FontSize = 15; summaryText.FontWeight = FontWeights.Bold;
                    int badCount = res.Items.Count(x => x.State != "ok");
                    summaryText.Foreground = res.Refused || res.Ok == 0 ? new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B))
                        : badCount > 0 ? Amber : new SolidColorBrush(Color.FromRgb(0x4C, 0xE0, 0x7A));
                    progress.Foreground = summaryText.Foreground;
                    for (int i = 0; i < items.Count && i < rowStatusV1719.Count; i++)
                    {
                        var rr2 = res.Items.FirstOrDefault(x => x.Name == items[i].Name);
                        if (rr2 == null) continue;
                        rowStatusV1719[i].Text = rr2.State == "ok" ? (items[i].NeedsReboot ? "✓ Updated — reboot Switch to apply" : "✓ Updated") : rr2.State == "manual" ? "⚠ Skipped — manual step needed" : "✗ " + rr2.State;
                        if (rr2.State != "ok" && i < manualBtnV1725.Count)
                        {
                            var rrCap = rr2; var itCap = items[i];
                            manualBtnV1725[i].Visibility = Visibility.Visible;
                            manualBtnV1725[i].Click += (s2, e2) => ShowManualStepV1725(itCap, rrCap);
                        }
                        rowStatusV1719[i].Foreground = rr2.State == "ok" ? new SolidColorBrush(Color.FromRgb(0x4C, 0xE0, 0x7A))
                            : rr2.State == "manual" ? Amber : new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
                    }
                    // v1.6.2: optional automatic RCM dongle Hekate sync after a push that installed Hekate.
                    try
                    {
                        if (!res.Refused && ownerV162 != null)
                        {
                            var rr = res;
                            ownerV162.MaybeAutoSyncDongleAfterPushV162(MainWindow.PushedOkNamesV162(rr, sel), note => { summaryText.Text = summaryText.Text + "\n" + note; });
                        }
                    }
                    catch { }
                    Log(sb.ToString().Replace("\n", " "));
                    if (res.Refused) MessageBox.Show(this, "Push refused: Smash is running on the Switch.\n\nClose Smash (return to the Home Menu) and try again. Nothing was written.", "Push Updates to Switch", MessageBoxButton.OK, MessageBoxImage.Warning);
                    else MessageBox.Show(this, (res.Ok > 0 && res.Items.All(x => x.State == "ok") ? "✓ Push finished — everything updated.\n\n" : "Push finished.\n\n") + sb.ToString(),
                        "Push Updates to Switch", MessageBoxButton.OK,
                        res.Ok > 0 && res.Items.All(x => x.State == "ok") ? MessageBoxImage.Information : MessageBoxImage.Warning);
                }));
            });
            t.IsBackground = true; t.Start();
        }
    }
}
