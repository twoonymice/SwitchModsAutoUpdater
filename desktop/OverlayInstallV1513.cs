// v1.5.13: Overlay-side non-core mod install flow (install_request.txt / install_status.txt),
// strict non-core allowlist & core/firmware hard-refusal, large-pack Hekate USB guard,
// and temp-file upload + atomic rename over Wi-Fi FTP.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static class FirmwareExclusionGuardV1513
    {
        public static bool IsSwitchFirmware(string category, string catalogId, string name)
        {
            string c = (category ?? "").Trim().ToLowerInvariant();
            string id = (catalogId ?? "").Trim().ToLowerInvariant();
            string n = (name ?? "").Trim().ToLowerInvariant();
            if (c == "firmware" || c == "system firmware" || c == "switch firmware" || c == "hos firmware") return true;
            if (id == "firmware" || id == "switch-firmware" || id == "hos-firmware" || id == "system-firmware") return true;
            if (n == "firmware" || n == "switch firmware" || n == "system firmware" || n == "hos firmware" || n == "nintendo switch firmware") return true;
            if ((n.Contains("switch firmware") || n.Contains("system firmware") || n.Contains("hos firmware")) && !n.Contains("checker") && !n.Contains("daybreak")) return true;
            return false;
        }

        public static bool IsSwitchFirmware(PushItem item)
        {
            if (item == null) return false;
            return IsSwitchFirmware(item.Category, item.CatalogId, item.Name);
        }

        public static bool IsSwitchFirmware(BundleItem item)
        {
            if (item == null) return false;
            return IsSwitchFirmware(item.Category, "", item.Name);
        }

        public static bool IsSwitchFirmware(StarterEssential item)
        {
            if (item == null) return false;
            return IsSwitchFirmware(item.Category, item.Id, item.Name);
        }

        // Strict manual local-install suggestion with ZERO web download links.
        public static string ManualLocalSuggestion(string version)
        {
            string v = string.IsNullOrEmpty(version) ? "newer Switch firmware" : ("Switch firmware " + version);
            return "Manual local install only (" + v + "): Switch system firmware is never downloaded or included in automatic update kits. "
                + "Once Atmosphère, Hekate, and sys-patch support it, install from your own local firmware folder on your PC or SD card via Stage Firmware for Daybreak (or Install from File/Folder...) and Daybreak on the Switch.";
        }
    }

    public static class OverlayInstallPathsV1513
    {
        public const string Dir = "ultimate/autoupdater";
        public const string RequestFileName = "install_request.txt";
        public const string StatusFileName = "install_status.txt";
        public const string RequestPath = "ultimate/autoupdater/install_request.txt";
        public const string StatusPath = "ultimate/autoupdater/install_status.txt";
        public const string TempSuffix = ".tmp_autoupdater";
    }

    public class OverlayInstallRequestV1513
    {
        public string Version = "";
        public string RequestId = "";
        public string Timestamp = "";
        public string Mode = "";
        public string HomeMenuVerified = "";
        public string Scope = "";
        public string Source = "";
        public List<string> Items = new List<string>();
        public string Raw = "";

        public string EffectiveId
        {
            get
            {
                if (!string.IsNullOrEmpty(RequestId)) return RequestId;
                if (!string.IsNullOrEmpty(Timestamp)) return Timestamp;
                return Raw ?? "";
            }
        }

        public static OverlayInstallRequestV1513 Parse(string text)
        {
            var req = new OverlayInstallRequestV1513 { Raw = text ?? "" };
            if (string.IsNullOrEmpty(text)) return req;
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (var rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                string v = line.Substring(eq + 1).Trim();
                if (k == "version") req.Version = v;
                else if (k == "request_id") req.RequestId = v;
                else if (k == "timestamp") req.Timestamp = v;
                else if (k == "mode") req.Mode = v.ToLowerInvariant();
                else if (k == "home_menu_verified") req.HomeMenuVerified = v;
                else if (k == "scope") req.Scope = v.ToLowerInvariant();
                else if (k == "source") req.Source = v;
                else if (k == "items" && v.Length > 0)
                {
                    foreach (var part in v.Split(','))
                    {
                        string p = part.Trim();
                        if (p.Length > 0) req.Items.Add(p);
                    }
                }
            }
            return req;
        }

        public bool Validate(bool gameRunningFromHeartbeat, out string error)
        {
            if (HomeMenuVerified != "1")
            {
                error = "Close game and return to Home Menu before installing (Home Menu not verified by overlay).";
                return false;
            }
            if (gameRunningFromHeartbeat)
            {
                error = "Close game and return to Home Menu before installing.";
                return false;
            }
            if (!string.IsNullOrEmpty(Mode) && Mode != "non_core_only")
            {
                error = "Unsupported install mode '" + Mode + "' — only non_core_only is permitted over Wi-Fi FTP.";
                return false;
            }
            error = "";
            return true;
        }
    }

    public enum OverlayInstallDecisionV1513
    {
        Allow,
        RefuseCore,
        RefuseSelfOverlay,
        RefuseFirmware,
        RefuseLargePack
    }

    public class OverlayInstallClassificationV1513
    {
        public OverlayInstallDecisionV1513 Decision;
        public string Reason = "";
    }

    public static class OverlayInstallPolicyV1513
    {
        public const long LargePackThresholdBytes = 200L * 1024 * 1024;   // 200 MB threshold for Wi-Fi FTP vs Hekate USB

        public static bool IsSelfOverlay(string catalogId, string name, string targetPath, string switchPath)
        {
            string id = (catalogId ?? "").ToLowerInvariant();
            string n = (name ?? "").ToLowerInvariant();
            string tp = (targetPath ?? "").ToLowerInvariant();
            string sp = (switchPath ?? "").ToLowerInvariant();
            if (id == "switchupdater" || id == "switch-updater" || id == "switchupdater-overlay") return true;
            if (n.Contains("switchupdater") || n.Contains("switch auto-updater")) return true;
            if (tp.Contains("switchupdater.ovl") || sp.Contains("switchupdater.ovl")) return true;
            return false;
        }

        public static bool IsAllowedNonCoreCategory(string category, string switchPath, string targetPath)
        {
            string c = (category ?? "").Trim().ToLowerInvariant();
            string sp = (switchPath ?? "").Trim().ToLowerInvariant();
            string tp = (targetPath ?? "").Trim().ToLowerInvariant();

            if (c == "smash plugin" || c == "skyline plugin" || c == "plugin" ||
                c == "smash mod" || c == "arcropolis mod" || c == "gamebanana" || c == "gamebanana mod" ||
                c == "homebrew" || c == "homebrew app" || c == "app" ||
                c == "overlay" || c == "tesla overlay")
            {
                return true;
            }

            // Path-based allowlist fallback when category is blank
            if (c.Length == 0)
            {
                if (sp.Contains("skyline/plugins/") || tp.Contains("skyline/plugins/")) return true;
                if (sp.StartsWith("ultimate/mods/", StringComparison.Ordinal) || tp.StartsWith("ultimate/mods/", StringComparison.Ordinal)) return true;
                if (sp.StartsWith("switch/.overlays/", StringComparison.Ordinal) || tp.StartsWith("switch/.overlays/", StringComparison.Ordinal)) return true;
                if (sp.StartsWith("switch/", StringComparison.Ordinal) && sp.EndsWith(".nro", StringComparison.Ordinal)) return true;
                if (tp.StartsWith("switch/", StringComparison.Ordinal) && tp.EndsWith(".nro", StringComparison.Ordinal)) return true;
            }

            return false;
        }

        public static OverlayInstallClassificationV1513 Classify(PushItem item, long estimatedBytes)
        {
            if (item == null)
                return new OverlayInstallClassificationV1513 { Decision = OverlayInstallDecisionV1513.RefuseCore, Reason = "Null item." };

            if (FirmwareExclusionGuardV1513.IsSwitchFirmware(item))
                return new OverlayInstallClassificationV1513 { Decision = OverlayInstallDecisionV1513.RefuseFirmware, Reason = FirmwareExclusionGuardV1513.ManualLocalSuggestion(item.Latest) };

            if (IsSelfOverlay(item.CatalogId, item.Name, item.TargetPath, item.SwitchPath))
                return new OverlayInstallClassificationV1513
                {
                    Decision = OverlayInstallDecisionV1513.RefuseSelfOverlay,
                    Reason = "SwitchUpdater.ovl cannot overwrite itself while open in memory — use Reboot to Hekate Tools (USB SD Card mode) or push from PC with the overlay closed."
                };

            if (LiveFtpGuardV1511.IsFtpsrv(item.CatalogId, item.Name) ||
                LiveFtpGuardV1511.IsCoreSystem(item.Category, item.CatalogId, item.Name))
                return new OverlayInstallClassificationV1513
                {
                    Decision = OverlayInstallDecisionV1513.RefuseCore,
                    Reason = "Core system file (" + item.Name + ") is hard-refused over overlay Wi-Fi FTP — use Reboot to Hekate Tools (USB SD Card mode)."
                };

            if (!IsAllowedNonCoreCategory(item.Category, item.SwitchPath, item.TargetPath))
                return new OverlayInstallClassificationV1513
                {
                    Decision = OverlayInstallDecisionV1513.RefuseCore,
                    Reason = "Category '" + (item.Category ?? "") + "' is not in the non-core Wi-Fi allowlist — use Reboot to Hekate Tools (USB SD Card mode)."
                };

            if (estimatedBytes >= LargePackThresholdBytes)
                return new OverlayInstallClassificationV1513
                {
                    Decision = OverlayInstallDecisionV1513.RefuseLargePack,
                    Reason = item.Name + " (" + (estimatedBytes / (1024.0 * 1024.0)).ToString("0.#") + " MB) exceeds the 200 MB Wi-Fi FTP limit — push via Hekate USB Tools instead."
                };

            return new OverlayInstallClassificationV1513 { Decision = OverlayInstallDecisionV1513.Allow, Reason = "" };
        }
    }

    public class OverlayInstallStatusV1513
    {
        public string State = "done";      // pending | in_progress | done | error
        public string RequestId = "";
        public string CurrentItem = "";
        public int Completed = 0;
        public int Total = 0;
        public int Percent = 0;
        public string Message = "";
        public List<string> SkippedCore = new List<string>();
        public List<string> SkippedLarge = new List<string>();
        public string UpdatedUtc = "";

        public string Format()
        {
            string utc = string.IsNullOrEmpty(UpdatedUtc) ? DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") : UpdatedUtc;
            var sb = new StringBuilder();
            sb.Append("state=").AppendLine(San(State));
            if (!string.IsNullOrEmpty(RequestId)) sb.Append("request_id=").AppendLine(San(RequestId));
            if (!string.IsNullOrEmpty(CurrentItem)) sb.Append("current_item=").AppendLine(San(CurrentItem));
            sb.Append("completed=").Append(Completed).AppendLine();
            sb.Append("total=").Append(Total).AppendLine();
            sb.Append("percent=").Append(Math.Max(0, Math.Min(100, Percent))).AppendLine();
            sb.Append("message=").AppendLine(San(Message));
            if (SkippedCore != null && SkippedCore.Count > 0)
                sb.Append("skipped_core=").AppendLine(San(string.Join(", ", SkippedCore.ToArray())));
            if (SkippedLarge != null && SkippedLarge.Count > 0)
                sb.Append("skipped_large=").AppendLine(San(string.Join(", ", SkippedLarge.ToArray())));
            sb.Append("updated_utc=").AppendLine(San(utc));
            return sb.ToString();
        }

        static string San(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); }

        public static void WriteToTarget(IPushTarget target, OverlayInstallStatusV1513 status, Action<string> log)
        {
            if (target == null || status == null) return;
            string tmpLocal = Path.Combine(Path.GetTempPath(), "switch_install_status_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                target.MakeDir(OverlayInstallPathsV1513.Dir);
                File.WriteAllText(tmpLocal, status.Format(), new UTF8Encoding(false));
                AtomicFtpUploadV1513.UploadAtomic(target, OverlayInstallPathsV1513.StatusPath, tmpLocal, log);
            }
            catch (Exception ex)
            {
                if (log != null) log("Overlay install_status.txt write failed: " + ex.Message);
            }
            finally
            {
                try { if (File.Exists(tmpLocal)) File.Delete(tmpLocal); } catch { }
            }
        }
    }

    // v2.1.0: SwitchUpdater.ovl ships with the switchupdater-usb companion sysmodule in twoonymice/SwitchUpdaterOverlay.
    public static class UsbBridgeBundleV210
    {
        public const string Repo = "twoonymice/SwitchUpdaterOverlay";
        public const string RawBase = "https://raw.githubusercontent.com/twoonymice/SwitchUpdaterOverlay/";
        public const string Dir = "atmosphere/contents/0100000000005755";
        public const string Nsp = Dir + "/exefs.nsp";
        public const string Toolbox = Dir + "/toolbox.json";
        public const string BootFlag = Dir + "/flags/boot2.flag";
        public const string BootOff = Dir + "/flags/boot2.flag.disabled";

        // Returns the bytes at a repo-relative path, or null when that file is not published.
        public static Func<string, byte[]> FetchHookForTest;

        static byte[] Fetch(string gitRef, string rel)
        {
            if (FetchHookForTest != null) return FetchHookForTest(rel);
            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(RawBase + gitRef + "/" + rel);
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 30000; req.ReadWriteTimeout = 120000;
            try
            {
                using (var r = req.GetResponse())
                using (var s = r.GetResponseStream())
                using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
            }
            catch (System.Net.WebException we)
            {
                var hr = we.Response as System.Net.HttpWebResponse;
                if (hr != null && hr.StatusCode == System.Net.HttpStatusCode.NotFound) { hr.Close(); return null; }
                throw;
            }
        }

        public static bool IsOverlayItem(BundleItem it)
        {
            if (it == null) return false;
            string repo = it.Repo ?? "";
            if (repo.Length > 0 && !repo.Equals(Repo, StringComparison.OrdinalIgnoreCase)) return false;
            return (it.Asset ?? "").Equals("SwitchUpdater.ovl", StringComparison.OrdinalIgnoreCase)
                || (it.TargetPath ?? "").EndsWith("SwitchUpdater.ovl", StringComparison.OrdinalIgnoreCase);
        }

        public static string VersionFrom(string json)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json ?? "", "\"usb_bridge\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        // Adds the sysmodule files to an SD-layout staging folder. Does nothing when they are not published.
        public static List<string> Stage(string bundle, string tagOverride, Action<string> log)
        {
            var staged = new List<string>();
            if (EmulatorModeV200.On) return staged;
            if (Program.SelfTestRunV1422 && FetchHookForTest == null) return staged;
            string gitRef = string.IsNullOrEmpty(tagOverride) ? "main" : Uri.EscapeDataString(tagOverride);
            try
            {
                var ver = Fetch(gitRef, "version.json");
                string version = ver == null ? "" : VersionFrom(Encoding.UTF8.GetString(ver));
                var nsp = Fetch(gitRef, Nsp);
                if (nsp == null) return staged;
                if (nsp.Length < 4 || Encoding.ASCII.GetString(nsp, 0, 4) != "PFS0") throw new IOException("exefs.nsp is not a valid sysmodule");
                var files = new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>(Nsp, nsp) };
                var tb = Fetch(gitRef, Toolbox);
                if (tb != null) files.Add(new KeyValuePair<string, byte[]>(Toolbox, tb));
                var flag = Fetch(gitRef, BootFlag);
                if (flag != null) files.Add(new KeyValuePair<string, byte[]>(BootFlag, flag));
                foreach (var f in files)
                {
                    string dst = Path.Combine(bundle, f.Key.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.WriteAllBytes(dst, f.Value);
                    staged.Add(f.Key);
                }
                if (log != null) log("Bundled the USB Bridge sysmodule" + (version.Length > 0 ? " " + version : "") + " (" + staged.Count + " file(s)). " + WinUsbBridgeV210.DriverHint);
            }
            catch (Exception ex)
            {
                if (log != null) log("USB Bridge sysmodule was not bundled: " + ex.Message);
            }
            return staged;
        }

        // Keep the user's choice when the sysmodule was switched off.
        public static bool KeepDisabled(IPushTarget t, string rel)
        {
            if (t == null || !string.Equals((rel ?? "").Trim('/'), BootFlag, StringComparison.OrdinalIgnoreCase)) return false;
            try { return t.Exists(BootOff); } catch { return false; }
        }
    }

    public static class AtomicFtpUploadV1513
    {
        // Uploads localFile to <rel>.tmp_autoupdater, verifies remote size, then atomically renames
        // onto <rel>. On failure or mid-transfer disconnect, deletes the .tmp_autoupdater file.
        public static void UploadAtomic(IPushTarget target, string rel, string localFile, Action<string> log)
        {
            if (target == null) throw new ArgumentNullException("target");
            string cleanRel = (rel ?? "").Trim('/');
            if (cleanRel.Length == 0) throw new ArgumentException("Target relative path is empty.", "rel");
            string tmpRel = cleanRel + OverlayInstallPathsV1513.TempSuffix;
            long expectedLen = new FileInfo(localFile).Length;

            try
            {
                target.Put(tmpRel, localFile);
                long remoteSize = target.Size(tmpRel);
                if (remoteSize >= 0 && remoteSize != expectedLen)
                    throw new IOException("Temp upload size mismatch for " + tmpRel + " (local " + expectedLen + ", remote " + remoteSize + ").");

                var ren = target as IRenameTarget;
                if (ren != null)
                {
                    try
                    {
                        ren.Rename(tmpRel, cleanRel);
                    }
                    catch (Exception rEx)
                    {
                        // Some FTP servers reject RNTO onto an existing target; only delete target AFTER .tmp upload succeeded & size-verified.
                        if (target.Exists(cleanRel))
                        {
                            if (log != null) log("Atomic FTP rename fallback: replacing existing " + cleanRel + " after verified .tmp upload (" + rEx.Message + ")");
                            target.DeleteFile(cleanRel);
                            ren.Rename(tmpRel, cleanRel);
                        }
                        else throw;
                    }
                }
                else
                {
                    // Fallback for custom test targets that do not implement IRenameTarget.
                    target.Put(cleanRel, localFile);
                    try { target.DeleteFile(tmpRel); } catch { }
                }
            }
            catch
            {
                try { if (target.Exists(tmpRel)) target.DeleteFile(tmpRel); } catch { }
                throw;
            }
        }
    }

    public partial class MainWindow
    {
        bool overlayInstallPollBusyV1513 = false;
        bool overlayInstallActiveV1513 = false;
        string lastOverlayInstallReqIdV1513 = "";

        public bool OverlayInstallActiveForTestV1513 { get { return overlayInstallActiveV1513; } }

        // Read-only check for install_request.txt. Never sets write-busy state.
        public static OverlayInstallRequestV1513 TakeOverlayInstallRequestV1513(ISwitchFs fs, List<string> log)
        {
            if (fs == null) return null;
            try
            {
                bool present = fs.List(OverlayInstallPathsV1513.Dir)
                    .Any(e => !e.IsDir && string.Equals(e.Name, OverlayInstallPathsV1513.RequestFileName, StringComparison.OrdinalIgnoreCase));
                if (!present) return null;

                string text = "";
                try
                {
                    var b = fs.ReadBytes(OverlayInstallPathsV1513.RequestPath, 8192);
                    if (b != null) text = Encoding.UTF8.GetString(b);
                }
                catch { }
                bool deleted = fs.DeleteFile(OverlayInstallPathsV1513.RequestPath);
                if (log != null)
                    log.Add("Overlay non-core install request detected (" + fs.Describe() + ")" + (deleted ? " — request file cleared." : " — could not clear request file."));
                return OverlayInstallRequestV1513.Parse(text);
            }
            catch { return null; }
        }

        // Read-only polling hook called from checkRequestTimer alongside PollCheckRequestAsync.
        // MUST NEVER trigger write-busy (Safely Eject red warning) while polling.
        internal void PollOverlayInstallRequestAsyncV1513()
        {
            if (EmulatorModeV200.On) return;   // v2.0.0
            if (busy || externalWriteV1435 || overlayInstallPollBusyV1513 || overlayInstallActiveV1513) return;
            overlayInstallPollBusyV1513 = true;
            string modeOverride = scanModeOverride;
            Task.Factory.StartNew(() =>
            {
                OverlayInstallRequestV1513 req = null;
                var log = new List<string>();
                try
                {
                    string kind;
                    var fs = SwitchScanner.OpenSource(AppSettings.Load(), modeOverride, log, out kind);
                    if (fs is FtpFs || fs is UsbBridgeFsV210)   // v2.1.0
                        req = TakeOverlayInstallRequestV1513(fs, log);
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    overlayInstallPollBusyV1513 = false;
                    if (req == null) return;
                    foreach (var l in log) AppendLog(l);
                    string reqId = req.EffectiveId;
                    if (!string.IsNullOrEmpty(reqId) && reqId == lastOverlayInstallReqIdV1513)
                    {
                        AppendLog("Overlay install request " + reqId + " already handled — ignoring duplicate.");
                        return;
                    }
                    lastOverlayInstallReqIdV1513 = reqId;
                    StartOverlayNonCoreInstallAsyncV1513(req);
                }));
            });
        }

        List<PushItem> CollectPendingItemsForOverlayV1513()
        {
            var cat = Catalog.Load();
            var combined = new List<ComponentRow>();
            if (switchRows != null) combined.AddRange(switchRows);
            if (smashRows != null)
            {
                foreach (var r in smashRows)
                    if (!combined.Any(x => string.Equals(x.Component, r.Component, StringComparison.OrdinalIgnoreCase)))
                        combined.Add(r);
            }
            var updates = combined.Where(r => (r.Status ?? "").StartsWith("Update available", StringComparison.OrdinalIgnoreCase)).ToList();
            var items = new List<PushItem>();
            foreach (var r in updates)
            {
                var e = cat.FirstOrDefault(c => c.Name.Equals(r.Component ?? "", StringComparison.OrdinalIgnoreCase) || ReleaseChecker.Norm(c.Name) == ReleaseChecker.Norm(r.Component ?? ""));
                bool custom = (r.Component ?? "").Contains("(Custom / Local)");
                var eff = SourceLinks.ResolveRow(r);
                if (eff.Managed && !eff.Unlinked) { items.Add(SourceLinks.MakePushItem(r, cat)); continue; }
                items.Add(new PushItem
                {
                    Name = r.Component ?? "",
                    Category = CategoryOf(r, cat),
                    Installed = r.Installed ?? "",
                    Latest = r.Latest ?? "",
                    Repo = !string.IsNullOrEmpty(r.Repo) ? r.Repo : ((e != null && !custom) ? e.Repo : ""),
                    UpdateType = r.UpdateType ?? "",
                    Asset = e != null ? e.Asset : "",
                    TargetPath = e != null ? e.TargetPath : "",
                    CatalogId = r.CatalogId ?? "",
                    SwitchPath = r.SwitchPath ?? "",
                    BeforeSafety = SafetyClassifier.AssessRow(r)
                });
            }
            return items;
        }

        void StartOverlayNonCoreInstallAsyncV1513(OverlayInstallRequestV1513 req)
        {
            if (overlayInstallActiveV1513 || busy || externalWriteV1435) return;
            overlayInstallActiveV1513 = true;
            var candidateItems = CollectPendingItemsForOverlayV1513();
            string modeOverride = scanModeOverride;

            // Mark write-busy ONLY now that an actual install transfer is starting.
            BeginExternalWriteV1435("Overlay Wi-Fi mod install");
            AppendLog("Starting overlay-requested non-core Wi-Fi FTP install (request_id=" + req.EffectiveId + ", candidates=" + candidateItems.Count + ").");

            Task.Factory.StartNew(() =>
            {
                var runLog = new List<string>();
                string summaryMsg = "";
                try
                {
                    string kind;
                    var fs = SwitchScanner.OpenSource(AppSettings.Load(), modeOverride, runLog, out kind);
                    var target = PushEngine.Wrap(fs, null);
                    if (target == null || !(target is FtpPushTarget || (fs is UsbBridgeFsV210 && target is RemoteUsbPushTargetV210)))   // v2.1.0
                    {
                        summaryMsg = "Live Wi-Fi FTP connection unavailable for overlay install.";
                        runLog.Add(summaryMsg);
                        return;
                    }

                    // Double-check Home Menu & Smash heartbeat on PC side.
                    int hb = PushEngine.HeartbeatState(target);
                    string valErr;
                    if (!req.Validate(hb == 1, out valErr))
                    {
                        runLog.Add("Overlay install refused: " + valErr);
                        OverlayInstallStatusV1513.WriteToTarget(target, new OverlayInstallStatusV1513
                        {
                            State = "error",
                            RequestId = req.EffectiveId,
                            Percent = 0,
                            Message = valErr
                        }, l => runLog.Add(l));
                        summaryMsg = valErr;
                        return;
                    }

                    // Filter candidates through strict non-core allowlist & core/self-overlay/firmware refusal.
                    var allowed = new List<PushItem>();
                    var skippedCore = new List<string>();
                    var skippedLarge = new List<string>();

                    foreach (var it in candidateItems)
                    {
                        if (req.Items.Count > 0 && !req.Items.Any(n => string.Equals(n, it.Name, StringComparison.OrdinalIgnoreCase)))
                            continue;
                        var cls = OverlayInstallPolicyV1513.Classify(it, 0);
                        if (cls.Decision == OverlayInstallDecisionV1513.Allow)
                        {
                            if (!it.Manual) allowed.Add(it);
                        }
                        else if (cls.Decision == OverlayInstallDecisionV1513.RefuseLargePack)
                        {
                            skippedLarge.Add(it.Name);
                            runLog.Add("Overlay install skipped large pack: " + cls.Reason);
                        }
                        else
                        {
                            skippedCore.Add(it.Name);
                            runLog.Add("Overlay install refused core/restricted item: " + cls.Reason);
                        }
                    }

                    if (allowed.Count == 0)
                    {
                        string msg = skippedCore.Count > 0
                            ? "No Wi-Fi-eligible non-core updates. Core updates must use Reboot to Hekate Tools (USB)."
                            : "No non-core updates pending.";
                        OverlayInstallStatusV1513.WriteToTarget(target, new OverlayInstallStatusV1513
                        {
                            State = "done",
                            RequestId = req.EffectiveId,
                            Completed = 0,
                            Total = 0,
                            Percent = 100,
                            Message = msg,
                            SkippedCore = skippedCore,
                            SkippedLarge = skippedLarge
                        }, l => runLog.Add(l));
                        summaryMsg = msg;
                        return;
                    }

                    string stageRoot = Path.Combine(Program.BaseDir, "overlay_install_stage_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                    string workDir = Path.Combine(stageRoot, "_work");
                    Directory.CreateDirectory(workDir);
                    int okItems = 0, failedItems = 0;

                    try
                    {
                        for (int idx = 0; idx < allowed.Count; idx++)
                        {
                            var it = allowed[idx];
                            int pct = (idx * 100) / Math.Max(1, allowed.Count);
                            OverlayInstallStatusV1513.WriteToTarget(target, new OverlayInstallStatusV1513
                            {
                                State = "in_progress",
                                RequestId = req.EffectiveId,
                                CurrentItem = it.Name,
                                Completed = idx,
                                Total = allowed.Count,
                                Percent = pct,
                                Message = "Downloading & staging " + it.Name + "...",
                                SkippedCore = skippedCore,
                                SkippedLarge = skippedLarge
                            }, l => runLog.Add(l));

                            string itemDir = Path.Combine(stageRoot, ReleaseChecker.Norm(it.Name));
                            Directory.CreateDirectory(itemDir);
                            var bi = new BundleItem { Name = it.Name, Category = it.Category ?? "", Repo = it.Repo, Asset = it.Asset ?? "", TargetPath = it.TargetPath ?? "", Latest = it.Latest ?? "" };
                            var skippedProt = new List<string>();
                            BundleOutcome staged = (it.SourceManaged && it.Source != null && it.MemberFile.Length > 0)
                                ? SourceLinks.StageMember(it.Source, it.MemberFile, it.Name, it.Category ?? "", it.SwitchPath ?? "", itemDir, workDir)
                                : OfflineBundle.BuildOne(bi, itemDir, workDir, skippedProt, m => runLog.Add("    " + m));

                            var stagedFileCount = Directory.GetFiles(itemDir, "*", SearchOption.AllDirectories).Length;
                            if (!staged.Ok || stagedFileCount == 0)
                            {
                                failedItems++;
                                runLog.Add("Overlay install stage failed for " + it.Name + ": " + staged.Detail);
                                continue;
                            }

                            long stagedBytes = SdPreflightV159.DirectorySize(itemDir);
                            var sizeCheck = OverlayInstallPolicyV1513.Classify(it, stagedBytes);
                            if (sizeCheck.Decision == OverlayInstallDecisionV1513.RefuseLargePack)
                            {
                                skippedLarge.Add(it.Name);
                                runLog.Add("Overlay install skipped large pack after staging: " + sizeCheck.Reason);
                                continue;
                            }

                            OverlayInstallStatusV1513.WriteToTarget(target, new OverlayInstallStatusV1513
                            {
                                State = "in_progress",
                                RequestId = req.EffectiveId,
                                CurrentItem = it.Name,
                                Completed = idx,
                                Total = allowed.Count,
                                Percent = Math.Min(99, pct + (50 / Math.Max(1, allowed.Count))),
                                Message = "Uploading " + it.Name + " (" + stagedFileCount + " file(s)) over Wi-Fi FTP...",
                                SkippedCore = skippedCore,
                                SkippedLarge = skippedLarge
                            }, l => runLog.Add(l));

                            var files = Directory.GetFiles(itemDir, "*", SearchOption.AllDirectories);
                            bool itemOk = true;
                            foreach (var local in files)
                            {
                                string rel = local.Substring(itemDir.Length).TrimStart('\\', '/').Replace('\\', '/');
                                string dir = rel.Contains("/") ? rel.Substring(0, rel.LastIndexOf('/')) : "";
                                try
                                {
                                    if (dir.Length > 0) target.MakeDir(dir);
                                    AtomicFtpUploadV1513.UploadAtomic(target, rel, local, l => runLog.Add(l));
                                }
                                catch (Exception uEx)
                                {
                                    itemOk = false;
                                    runLog.Add("Overlay install upload failed for " + rel + ": " + uEx.Message);
                                    break;
                                }
                            }
                            if (itemOk) { okItems++; runLog.Add("Overlay install pushed " + it.Name + " (" + files.Length + " file(s) atomically)."); }
                            else failedItems++;
                        }
                    }
                    finally
                    {
                        try { if (Directory.Exists(stageRoot)) Directory.Delete(stageRoot, true); } catch { }
                    }

                    summaryMsg = okItems + " non-core update(s) installed over Wi-Fi FTP" + (failedItems > 0 ? (", " + failedItems + " failed") : "") + ".";
                    OverlayInstallStatusV1513.WriteToTarget(target, new OverlayInstallStatusV1513
                    {
                        State = failedItems > 0 && okItems == 0 ? "error" : "done",
                        RequestId = req.EffectiveId,
                        Completed = okItems,
                        Total = allowed.Count,
                        Percent = 100,
                        Message = summaryMsg,
                        SkippedCore = skippedCore,
                        SkippedLarge = skippedLarge
                    }, l => runLog.Add(l));
                }
                catch (Exception ex)
                {
                    summaryMsg = "Overlay install error: " + ex.Message;
                    runLog.Add(summaryMsg);
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        foreach (var l in runLog) AppendLog(l);
                        overlayInstallActiveV1513 = false;
                        EndExternalWriteV1435();
                    }));
                }
            });
        }
    }

    public class FirmwareCompatEntryV1513
    {
        public string Name = "";
        public string SupportedUpTo = "";
        public string Status = "unconfirmed";   // compatible | incompatible | unconfirmed
    }

    public class FirmwareCompatVerdictV1513
    {
        public string TargetFirmware = "";
        public bool IsCompatible = false;
        public string Headline = "";
        public List<FirmwareCompatEntryV1513> Entries = new List<FirmwareCompatEntryV1513>();
        public List<string> CompatibleNames = new List<string>();
        public List<string> IncompatibleNames = new List<string>();
        public List<string> UnconfirmedNames = new List<string>();
    }

    public static class FirmwareCompatEvaluatorV1513
    {
        static readonly string[] CoreBaseline = new[] { "Atmosphère", "Hekate", "sys-patch", "sigpatches", "nx-ovlloader" };

        static string LookupSupported(Dictionary<string, string> map, string name)
        {
            if (map == null || string.IsNullOrEmpty(name)) return "";
            string val;
            if (map.TryGetValue(name, out val)) return val ?? "";
            string norm = ReleaseChecker.Norm(name);
            foreach (var kv in map)
            {
                if (ReleaseChecker.Norm(kv.Key) == norm) return kv.Value ?? "";
                if (norm == "atmosphere" && ReleaseChecker.Norm(kv.Key).StartsWith("atmosph", StringComparison.Ordinal)) return kv.Value ?? "";
            }
            return "";
        }

        public static FirmwareCompatVerdictV1513 Evaluate(string targetFirmware, Dictionary<string, string> supportedFwMap, IEnumerable<string> extraInstalledSysmodules)
        {
            var v = new FirmwareCompatVerdictV1513 { TargetFirmware = targetFirmware ?? "" };
            var names = new List<string>(CoreBaseline);
            if (extraInstalledSysmodules != null)
            {
                foreach (var m in extraInstalledSysmodules)
                {
                    if (string.IsNullOrEmpty(m)) continue;
                    if (!names.Any(x => ReleaseChecker.Norm(x) == ReleaseChecker.Norm(m)))
                        names.Add(m);
                }
            }

            foreach (var name in names)
            {
                string sup = LookupSupported(supportedFwMap, name);
                var entry = new FirmwareCompatEntryV1513 { Name = name, SupportedUpTo = sup };
                if (string.IsNullOrEmpty(sup) || string.IsNullOrEmpty(v.TargetFirmware))
                {
                    entry.Status = "unconfirmed";
                    v.UnconfirmedNames.Add(name);
                }
                else
                {
                    int? cmp = ReleaseChecker.Compare(sup, v.TargetFirmware);
                    if (cmp.HasValue && cmp.Value >= 0)
                    {
                        entry.Status = "compatible";
                        v.CompatibleNames.Add(name);
                    }
                    else
                    {
                        entry.Status = "incompatible";
                        v.IncompatibleNames.Add(name);
                    }
                }
                v.Entries.Add(entry);
            }

            v.IsCompatible = v.Entries.Count > 0 && v.IncompatibleNames.Count == 0 && v.UnconfirmedNames.Count == 0;
            v.Headline = v.IsCompatible
                ? ("Compatible — All core system mods support Switch firmware " + v.TargetFirmware)
                : ("Incompatible — Do Not Update Yet" + (v.TargetFirmware.Length > 0 ? " (Switch firmware " + v.TargetFirmware + ")" : ""));
            return v;
        }
    }


    public static class DaybreakInstallerV1513
    {
        public const string DaybreakRelPath = "switch/daybreak.nro";
        public static Func<string> AtmosphereZipPathHookForTest;

        public static bool IsPresent(IPushTarget target)
        {
            if (target == null) return false;
            try { return target.Exists(DaybreakRelPath); } catch { return false; }
        }

        public static bool ExtractDaybreakOnlyFromZip(string zipPath, string outLocalFile)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) return false;
            if (ArchiveExtractV1761.DetectFormat(zipPath) != "zip")
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_daybreak_" + Guid.NewGuid().ToString("N"));
                try
                {
                    string err;
                    if (!ArchiveExtractV1761.TryExtract(zipPath, tmp, out err)) return false;
                    foreach (string f in Directory.GetFiles(tmp, "daybreak.nro", SearchOption.AllDirectories))
                    {
                        string rel = f.Substring(tmp.Length).Replace('\\', '/').TrimStart('/');
                        if (!rel.Equals(DaybreakRelPath, StringComparison.OrdinalIgnoreCase)
                            && !rel.EndsWith("/" + DaybreakRelPath, StringComparison.OrdinalIgnoreCase)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(outLocalFile));
                        File.Copy(f, outLocalFile, true);
                        return new FileInfo(outLocalFile).Length > 0;
                    }
                    return false;
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            }
            using (var za = System.IO.Compression.ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in za.Entries)
                {
                    string norm = (entry.FullName ?? "").Replace('\\', '/').TrimStart('/');
                    if (string.Equals(norm, DaybreakRelPath, StringComparison.OrdinalIgnoreCase) ||
                        norm.EndsWith("/" + DaybreakRelPath, StringComparison.OrdinalIgnoreCase))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(outLocalFile));
                        using (var src = entry.Open())
                        using (var dst = File.Create(outLocalFile))
                            src.CopyTo(dst);
                        return new FileInfo(outLocalFile).Length > 0;
                    }
                }
            }
            return false;
        }

        static string DownloadLatestAtmosphereZip(string workDir, Action<string> log)
        {
            string json = GitHubApiCacheV169.GetString("https://api.github.com/repos/Atmosphere-NX/Atmosphere/releases/latest");   // v1.6.9
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
            var root = ser.DeserializeObject(json) as Dictionary<string, object>;
            var assets = root != null && root.ContainsKey("assets") ? root["assets"] as object[] : null;
            string bestName = "", bestUrl = "";
            if (assets != null)
            {
                foreach (var obj in assets)
                {
                    var d = obj as Dictionary<string, object>;
                    if (d == null) continue;
                    string n = d.ContainsKey("name") && d["name"] != null ? d["name"].ToString() : "";
                    string u = d.ContainsKey("browser_download_url") && d["browser_download_url"] != null ? d["browser_download_url"].ToString() : "";
                    if (n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(u))
                    {
                        if (n.StartsWith("atmosphere-", StringComparison.OrdinalIgnoreCase)) { bestName = n; bestUrl = u; break; }
                        if (bestUrl.Length == 0) { bestName = n; bestUrl = u; }
                    }
                }
            }
            if (string.IsNullOrEmpty(bestUrl))
                throw new IOException("Atmosphere-NX/Atmosphere latest release did not contain a .zip asset.");
            string zipPath = Path.Combine(workDir, bestName);
            if (log != null) log("Downloading " + bestName + " from Atmosphere-NX/Atmosphere to extract switch/daybreak.nro only...");
            using (var wc = new System.Net.WebClient())
            {
                wc.Headers.Add("User-Agent", "SwitchAutoUpdater/" + RemoteSources.AppVersion);
                wc.DownloadFile(bestUrl, zipPath);
            }
            return zipPath;
        }

        // Extracts ONLY switch/daybreak.nro from the official Atmosphere-NX/Atmosphere release zip
        // and deploys it atomically to sd:/switch/daybreak.nro.
        public static bool InstallDaybreakOnly(IPushTarget target, Action<string> log, out string message)
        {
            if (target == null) { message = "No Switch / SD card connected."; return false; }
            string workDir = Path.Combine(Path.GetTempPath(), "daybreak_only_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);
            try
            {
                string zipPath = AtmosphereZipPathHookForTest != null
                    ? AtmosphereZipPathHookForTest()
                    : DownloadLatestAtmosphereZip(workDir, log);
                string localNro = Path.Combine(workDir, "daybreak.nro");
                if (!ExtractDaybreakOnlyFromZip(zipPath, localNro))
                {
                    message = "switch/daybreak.nro was not found inside the Atmosphere release zip.";
                    return false;
                }
                target.MakeDir("switch");
                AtomicFtpUploadV1513.UploadAtomic(target, DaybreakRelPath, localNro, log);
                if (!target.Exists(DaybreakRelPath))
                {
                    message = "switch/daybreak.nro upload could not be verified.";
                    return false;
                }
                message = "Installed switch/daybreak.nro (" + new FileInfo(localNro).Length.ToString("N0") + " bytes) to " + target.Describe() + ".";
                if (log != null) log("Daybreak installer: " + message);
                return true;
            }
            catch (Exception ex)
            {
                message = "Daybreak install failed: " + ex.Message;
                if (log != null) log("Daybreak installer error: " + ex.Message);
                return false;
            }
            finally
            {
                try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
            }
        }
    }

    public partial class MainWindow
    {
        public Window BuildDaybreakUpgradeDialogV1513(string targetFirmware, FirmwareCompatVerdictV1513 verdict, bool forTest, IPushTarget targetOverride = null)
        {
            if (verdict == null) verdict = FirmwareCompatEvaluatorV1513.Evaluate(targetFirmware, lastFwSupportedMapV1513, CollectInstalledSysmoduleNamesV1513());
            var w = new Window
            {
                Title = "Upgrade Firmware (Daybreak) — Local Manual Guide",
                Width = 650,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = (this.IsVisible && !forTest) ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x12, 0x15, 0x1C)),
                Foreground = System.Windows.Media.Brushes.White,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 13
            };
            if (this.IsVisible && !forTest) w.Owner = this;
            if (forTest)
            {
                w.ShowInTaskbar = false;
                w.Opacity = 0;
                w.Left = -32000;
                w.Top = -32000;
            }

            var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(18) };

            // 1. Color-coded Compatible / Incompatible verdict card
            var verdictBorder = new System.Windows.Controls.Border
            {
                Tag = verdict.IsCompatible ? "DaybreakVerdictCompatibleV1513" : "DaybreakVerdictIncompatibleV1513",
                Background = new System.Windows.Media.SolidColorBrush(verdict.IsCompatible
                    ? System.Windows.Media.Color.FromRgb(0x13, 0x2A, 0x1B)
                    : System.Windows.Media.Color.FromRgb(0x33, 0x19, 0x18)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(verdict.IsCompatible
                    ? System.Windows.Media.Color.FromRgb(0x36, 0xB3, 0x68)
                    : System.Windows.Media.Color.FromRgb(0xE0, 0x5A, 0x4F)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            var vsp = new System.Windows.Controls.StackPanel();
            vsp.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = (verdict.IsCompatible ? "✓ " : "⚠ ") + verdict.Headline,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = new System.Windows.Media.SolidColorBrush(verdict.IsCompatible
                    ? System.Windows.Media.Color.FromRgb(0x63, 0xE6, 0x8C)
                    : System.Windows.Media.Color.FromRgb(0xFF, 0x8A, 0x80)),
                TextWrapping = TextWrapping.Wrap
            });
            vsp.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = "Do NOT update Switch firmware unless all installed core system mods and modules (Atmosphère, Hekate, sys-patch, sigpatches, nx-ovlloader, and any active sysmodules) are confirmed compatible with the target firmware.",
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xD7, 0xA8)),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.2,
                Margin = new Thickness(0, 6, 0, 6)
            });

            foreach (var e in verdict.Entries)
            {
                string prefix = e.Status == "compatible" ? "✓ " : (e.Status == "incompatible" ? "✕ " : "? ");
                string detail = e.Status == "compatible"
                    ? (e.Name + ": Compatible (supports up to " + e.SupportedUpTo + ")")
                    : (e.Status == "incompatible"
                        ? (e.Name + ": Incompatible (supports up to " + e.SupportedUpTo + ", target " + verdict.TargetFirmware + ")")
                        : (e.Name + ": Unconfirmed for " + (verdict.TargetFirmware.Length > 0 ? verdict.TargetFirmware : "target firmware")));
                var col = e.Status == "compatible"
                    ? System.Windows.Media.Color.FromRgb(0x7B, 0xE8, 0x9E)
                    : (e.Status == "incompatible"
                        ? System.Windows.Media.Color.FromRgb(0xFF, 0x8A, 0x80)
                        : System.Windows.Media.Color.FromRgb(0xFF, 0xC8, 0x6B));
                vsp.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = prefix + detail,
                    Foreground = new System.Windows.Media.SolidColorBrush(col),
                    FontSize = 12,
                    Margin = new Thickness(4, 1, 0, 1)
                });
            }
            verdictBorder.Child = vsp;
            root.Children.Add(verdictBorder);


            // 1b. Automatic switch/daybreak.nro presence check + one-click Install Daybreak button
            IPushTarget activeTarget = targetOverride;
            if (activeTarget == null && !forTest)
            {
                try
                {
                    var tmpLog = new List<string>(); string tmpKind;
                    var fsNow = SwitchScanner.OpenSource(AppSettings.Load(), scanModeOverride, tmpLog, out tmpKind);
                    activeTarget = PushEngine.Wrap(fsNow, null);
                }
                catch { }
            }
            bool daybreakPresent = DaybreakInstallerV1513.IsPresent(activeTarget);
            var dbBorder = new System.Windows.Controls.Border
            {
                Tag = daybreakPresent ? "DaybreakPresentCardV1513" : "DaybreakMissingCardV1513",
                Background = new System.Windows.Media.SolidColorBrush(daybreakPresent
                    ? System.Windows.Media.Color.FromRgb(0x13, 0x26, 0x1A)
                    : System.Windows.Media.Color.FromRgb(0x2E, 0x23, 0x12)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(daybreakPresent
                    ? System.Windows.Media.Color.FromRgb(0x36, 0xB3, 0x68)
                    : System.Windows.Media.Color.FromRgb(0xD9, 0x8A, 0x2B)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 12)
            };
            var dbGrid = new System.Windows.Controls.Grid();
            dbGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dbGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
            var dbText = new System.Windows.Controls.TextBlock
            {
                Tag = "DaybreakStatusTextV1513",
                Text = daybreakPresent
                    ? "✓ Daybreak detected (switch/daybreak.nro)"
                    : (activeTarget != null
                        ? "⚠ Daybreak (switch/daybreak.nro) is missing on your Switch / SD card."
                        : "⚠ Connect your Switch or SD card to verify or install switch/daybreak.nro."),
                Foreground = new System.Windows.Media.SolidColorBrush(daybreakPresent
                    ? System.Windows.Media.Color.FromRgb(0x7B, 0xE8, 0x9E)
                    : System.Windows.Media.Color.FromRgb(0xFF, 0xD5, 0x8A)),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.2,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Controls.Grid.SetColumn(dbText, 0);
            dbGrid.Children.Add(dbText);
            if (!daybreakPresent)
            {
                var installDbBtn = new System.Windows.Controls.Button
                {
                    Tag = "InstallDaybreakBtnV1513",
                    Content = "Install Daybreak",
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(10, 0, 0, 0),
                    IsEnabled = activeTarget != null && !busy && !externalWriteV1435,
                    ToolTip = "Downloads official Atmosphere-NX/Atmosphere release and extracts ONLY switch/daybreak.nro to your SD card."
                };
                installDbBtn.Click += (s, e) =>
                {
                    if (activeTarget == null) return;
                    installDbBtn.IsEnabled = false;
                    dbText.Text = "⏳ Installing switch/daybreak.nro from Atmosphere-NX/Atmosphere...";
                    BeginExternalWriteV1435("Installing Daybreak (switch/daybreak.nro)");
                    Task.Factory.StartNew(() =>
                    {
                        var logs = new List<string>();
                        string msg;
                        bool ok = DaybreakInstallerV1513.InstallDaybreakOnly(activeTarget, l => logs.Add(l), out msg);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            foreach (var l in logs) AppendLog(l);
                            EndExternalWriteV1435();
                            if (ok)
                            {
                                dbText.Text = "✓ Daybreak detected (switch/daybreak.nro)";
                                dbText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x7B, 0xE8, 0x9E));
                                dbBorder.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x13, 0x26, 0x1A));
                                dbBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x36, 0xB3, 0x68));
                                installDbBtn.Visibility = Visibility.Collapsed;
                            }
                            else
                            {
                                dbText.Text = "✕ " + msg;
                                installDbBtn.IsEnabled = true;
                            }
                        }));
                    });
                };
                System.Windows.Controls.Grid.SetColumn(installDbBtn, 1);
                dbGrid.Children.Add(installDbBtn);
            }
            dbBorder.Child = dbGrid;
            root.Children.Add(dbBorder);
            // 1c. v1.6.0 Home Menu Theme Guard reminder when custom 0100000000001000 theme is detected
            if (BootLogoAndThemeV160.HasCustomHomeMenuTheme(activeTarget))
            {
                var themeBorder = new System.Windows.Controls.Border
                {
                    Tag = "ThemeGuardBannerV160",
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x33, 0x22, 0x10)),
                    BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 12)
                };
                themeBorder.Child = new System.Windows.Controls.TextBlock
                {
                    Text = "⚠ Custom Home Menu theme detected (atmosphere/contents/0100000000001000). Clear it via Tools ▾ → Boot Logo Converter & Home Menu Theme Guard BEFORE running Daybreak to avoid a post-update boot crash!",
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFD, 0xE6, 0x8A)),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                };
                root.Children.Add(themeBorder);
            }

            // 2. Local manual Daybreak instructions (ZERO web download links!)
            root.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = "Manual Local Firmware Upgrade Steps (Daybreak)",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD8, 0xE4, 0xF8)),
                Margin = new Thickness(0, 0, 0, 6)
            });
            string[] steps = new[]
            {
                "1. Update core CFW and patches (Atmosphère, Hekate, sys-patch, sigpatches, nx-ovlloader) first once they support the new firmware.",
                "2. Copy your own local firmware folder onto your Switch SD card (for example, sd:/firmware/" + (string.IsNullOrEmpty(verdict.TargetFirmware) ? "<version>" : verdict.TargetFirmware) + "/). Switch Mods Auto-Updater never downloads or bundles Nintendo firmware.",
                "3. On your Switch, open Homebrew Menu -> launch Daybreak -> Install -> pick your firmware folder -> Continue -> Preserve settings -> Install (FAT32 + exFAT) -> Continue -> Reboot."
            };
            foreach (var s in steps)
            {
                root.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = s,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD0, 0xD6, 0xE2)),
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12.5,
                    Margin = new Thickness(0, 0, 0, 6)
                });
            }

            var btnRow = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            var stageBtn = new System.Windows.Controls.Button
            {
                Content = "Stage Local Firmware Folder to SD…",
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                IsEnabled = SwitchConnectedV1510 && !busy && !externalWriteV1435,
                ToolTip = "Pick your own local firmware folder or .zip on this PC and copy it to sd:/firmware/<version>/."
            };
            stageBtn.Click += (s, e) => { w.Close(); try { StageFirmware(); } catch { } };
            var closeBtn = new System.Windows.Controls.Button
            {
                Content = "Close",
                Padding = new Thickness(14, 6, 14, 6),
                IsDefault = true,
                IsCancel = true
            };
            closeBtn.Click += (s, e) => w.Close();
            btnRow.Children.Add(stageBtn);
            btnRow.Children.Add(closeBtn);
            root.Children.Add(btnRow);

            w.Content = root;
            return w;
        }

        List<string> CollectInstalledSysmoduleNamesV1513()
        {
            var outList = new List<string>();
            try
            {
                if (switchRows != null)
                {
                    foreach (var r in switchRows)
                    {
                        if (r == null || r.OnSwitch != "yes") continue;
                        string cat = (r.Category ?? "").Trim().ToLowerInvariant();
                        if (cat == "sysmodule" || cat == "sysmodules" || cat == "cfw" || cat == "patches")
                            if (!string.IsNullOrEmpty(r.Component)) outList.Add(r.Component);
                    }
                }
            }
            catch { }
            return outList;
        }
    }

}
