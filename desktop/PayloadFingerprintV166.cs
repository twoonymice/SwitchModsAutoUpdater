// v1.6.6: Shared RCM payload fingerprinter / version detector, upstream version freshness checker,
// per-slot RCM dongle payload assignments, generalized auto-push sync event, and master Update All Payloads.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SwitchAutoUpdater
{
    public enum PayloadKindV166
    {
        Empty = 0,
        Hekate = 1,
        Fusee = 2,
        LockpickRcm = 3,
        TegraExplorer = 4,
        ReiNx = 5,
        SxOs = 6,
        Custom = 7
    }

    public sealed class PayloadInfoV166
    {
        public const int MaxTegraRcmBytes = 129024; // 126 KB (126 * 1024)
        public string FilePath = "";
        public string FileName = "";
        public long SizeBytes;
        public bool Exists;
        public bool HasBinExtension;
        public bool SizeValid;
        public PayloadKindV166 Kind = PayloadKindV166.Empty;
        public string DisplayName = "Empty";
        public string DetectedVersion = "";
        public string SizeNote = "";

        public bool IsUpdatable { get { return Kind == PayloadKindV166.Hekate || Kind == PayloadKindV166.Fusee; } }

        public string ShortBadge()
        {
            if (Kind == PayloadKindV166.Empty) return "Empty";
            if (!string.IsNullOrEmpty(DetectedVersion)) return DisplayName + " detected (v" + DetectedVersion + ")";
            return DisplayName + " detected";
        }
    }

    public sealed class PayloadFreshnessV166
    {
        public bool Checked;
        public bool HasUpstream;
        public bool IsOutdated;
        public string LocalVersion = "";
        public string LatestVersion = "";
        public string StatusText = "";
    }

    public static class PayloadFingerprintV166
    {
        // Test hook: (PayloadKindV166 kind) => latest version string like "6.5.6" or "1.9.1" (null/empty = unavailable)
        public static Func<PayloadKindV166, string> LatestVersionHookForTest;

        public static PayloadInfoV166 InspectFile(string path)
        {
            var info = new PayloadInfoV166
            {
                FilePath = path ?? "",
                FileName = string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path)
            };
            info.HasBinExtension = info.FileName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                info.Kind = PayloadKindV166.Empty;
                info.DisplayName = "Empty";
                info.SizeNote = "File does not exist.";
                return info;
            }
            try
            {
                var fi = new FileInfo(path);
                info.Exists = true;
                info.SizeBytes = fi.Length;
                if (fi.Length == 0)
                {
                    info.Kind = PayloadKindV166.Empty;
                    info.DisplayName = "Empty";
                    info.SizeValid = false;
                    info.SizeNote = "Empty file (0 bytes) — not a valid RCM payload.";
                    return info;
                }
                info.SizeValid = fi.Length > 0 && fi.Length <= PayloadInfoV166.MaxTegraRcmBytes;
                info.SizeNote = info.SizeValid
                    ? string.Format("{0:N0} bytes ({1:0.#} KB) — valid Tegra X1 RCM payload size (≤ 126 KB).", fi.Length, fi.Length / 1024.0)
                    : string.Format("{0:N0} bytes ({1:0.#} KB) — exceeds 126 KB Tegra X1 RCM limit!", fi.Length, fi.Length / 1024.0);

                int toRead = (int)Math.Min(fi.Length, 256 * 1024);
                byte[] data = new byte[toRead];
                using (var fs = File.OpenRead(path))
                {
                    int got = fs.Read(data, 0, toRead);
                    if (got < toRead) Array.Resize(ref data, got);
                }
                IdentifyBytes(data, info);
            }
            catch (Exception ex)
            {
                info.Kind = PayloadKindV166.Custom;
                info.DisplayName = "Custom payload";
                info.SizeNote = "Could not inspect file: " + ex.Message;
            }
            return info;
        }

        public static PayloadInfoV166 InspectBytes(byte[] data, string fileName = "payload.bin")
        {
            var info = new PayloadInfoV166
            {
                FileName = fileName ?? "payload.bin",
                HasBinExtension = (fileName ?? "").EndsWith(".bin", StringComparison.OrdinalIgnoreCase),
                Exists = data != null && data.Length > 0,
                SizeBytes = data == null ? 0 : data.Length
            };
            if (data == null || data.Length == 0)
            {
                info.Kind = PayloadKindV166.Empty;
                info.DisplayName = "Empty";
                info.SizeValid = false;
                info.SizeNote = "Empty file (0 bytes).";
                return info;
            }
            info.SizeValid = data.Length > 0 && data.Length <= PayloadInfoV166.MaxTegraRcmBytes;
            info.SizeNote = info.SizeValid
                ? string.Format("{0:N0} bytes ({1:0.#} KB) — valid Tegra X1 RCM payload size (≤ 126 KB).", data.Length, data.Length / 1024.0)
                : string.Format("{0:N0} bytes ({1:0.#} KB) — exceeds 126 KB Tegra X1 RCM limit!", data.Length, data.Length / 1024.0);
            IdentifyBytes(data, info);
            return info;
        }

        static string ExtractAscii(byte[] data)
        {
            var sb = new StringBuilder(data.Length / 2);
            int run = 0;
            for (int i = 0; i < data.Length; i++)
            {
                byte b = data[i];
                if (b >= 32 && b <= 126)
                {
                    sb.Append((char)b);
                    run++;
                }
                else if (run > 0)
                {
                    sb.Append(' ');
                    run = 0;
                }
            }
            return sb.ToString();
        }

        static void IdentifyBytes(byte[] data, PayloadInfoV166 info)
        {
            string ascii = ExtractAscii(data);
            string low = ascii.ToLowerInvariant();
            string fnLow = (info.FileName ?? "").ToLowerInvariant();

            // 1. Hekate (CTCaer)
            if (low.Contains("hekate") || low.Contains("ctcaer") || (low.Contains("nyx") && low.Contains("bootloader")))
            {
                info.Kind = PayloadKindV166.Hekate;
                info.DisplayName = "Hekate";
                info.DetectedVersion = ExtractVersion(ascii, new[]
                {
                    @"hekate[_\-\s]*ctcaer[_\-\s]*v?(\d+\.\d+\.\d+)",
                    @"hekate[_\-\s]+v?(\d+\.\d+\.\d+)",
                    @"ICTC.{0,12}?(\d+\.\d+\.\d+)",
                    @"v?([5-9].d+.d+)"
                });
                if (string.IsNullOrEmpty(info.DetectedVersion))
                {
                    var fm = Regex.Match(fnLow, @"hekate[^0-9]*(\d+\.\d+\.\d+)");
                    if (fm.Success) info.DetectedVersion = fm.Groups[1].Value;
                }
                return;
            }

            // 2. Fusee (Atmosphere)
            if (low.Contains("fusee") || low.Contains("atmosphère") || low.Contains("atmosphere") || low.Contains("sciresm"))
            {
                info.Kind = PayloadKindV166.Fusee;
                info.DisplayName = "Fusee (Atmosphère)";
                info.DetectedVersion = ExtractVersion(ascii, new[]
                {
                    @"fusee[_\-\s]*v?(\d+\.\d+\.\d+)",
                    @"atmosphere[_\-\s]*v?(\d+\.\d+\.\d+)",
                    @"AMS[_\-\s]*v?(\d+\.\d+\.\d+)",
                    @"v?([0-2].d+.d+)"
                });
                if (string.IsNullOrEmpty(info.DetectedVersion))
                {
                    var fm = Regex.Match(fnLow, @"fusee[^0-9]*(\d+\.\d+\.\d+)");
                    if (fm.Success) info.DetectedVersion = fm.Groups[1].Value;
                }
                return;
            }

            // 3. Lockpick_RCM
            if (low.Contains("lockpick_rcm") || low.Contains("lockpick") || low.Contains("shchmue"))
            {
                info.Kind = PayloadKindV166.LockpickRcm;
                info.DisplayName = "Lockpick_RCM";
                info.DetectedVersion = ExtractVersion(ascii, new[]
                {
                    @"lockpick[_\-\s]*rcm[_\-\s]*v?(\d+\.\d+\.\d+)",
                    @"v?(d+.d+.d+)"
                });
                return;
            }

            // 4. TegraExplorer
            if (low.Contains("tegraexplorer") || low.Contains("suchmeme"))
            {
                info.Kind = PayloadKindV166.TegraExplorer;
                info.DisplayName = "TegraExplorer";
                info.DetectedVersion = ExtractVersion(ascii, new[]
                {
                    @"tegraexplorer[_\-\s]*v?(\d+\.\d+\.\d+)",
                    @"v?(d+.d+.d+)"
                });
                return;
            }

            // 5. ReiNX
            if (low.Contains("reinx") || low.Contains("reisyukaku"))
            {
                info.Kind = PayloadKindV166.ReiNx;
                info.DisplayName = "ReiNX";
                info.DetectedVersion = ExtractVersion(ascii, new[] { @"reinx[_\-\s]*v?(\d+\.\d+(?:\.\d+)?)" });
                return;
            }

            // 6. SX OS
            if (low.Contains("sx os") || low.Contains("sxos") || low.Contains("team-xecuter") || (low.Contains("boot.dat") && low.Contains("tx")))
            {
                info.Kind = PayloadKindV166.SxOs;
                info.DisplayName = "SX OS";
                return;
            }

            info.Kind = PayloadKindV166.Custom;
            info.DisplayName = "Custom payload";
        }

        static string ExtractVersion(string text, string[] patterns)
        {
            foreach (var pat in patterns)
            {
                var m = Regex.Match(text, pat, RegexOptions.IgnoreCase);
                if (m.Success && m.Groups.Count > 1) return m.Groups[1].Value.TrimStart('v', 'V');
            }
            return "";
        }

        public static string FetchLatestVersion(PayloadKindV166 kind)
        {
            if (LatestVersionHookForTest != null) return LatestVersionHookForTest(kind) ?? "";
            if (Program.SelfTestRunV1422) return "";
            string repo = kind == PayloadKindV166.Hekate ? "CTCaer/hekate"
                : kind == PayloadKindV166.Fusee ? "Atmosphere-NX/Atmosphere"
                : kind == PayloadKindV166.TegraExplorer ? "suchmememanyskill/TegraExplorer"
                : "";
            if (string.IsNullOrEmpty(repo)) return "";
            try
            {
                string json = ""; using (var wc = new System.Net.WebClient()) { wc.Headers.Add("User-Agent", "SwitchAutoUpdater/" + RemoteSources.AppVersion); json = wc.DownloadString("https://api.github.com/repos/" + repo + "/releases/latest"); }
                if (string.IsNullOrEmpty(json)) return "";
                var m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                if (!m.Success) return "";
                string tag = m.Groups[1].Value.Trim();
                var vm = Regex.Match(tag, @"(\d+\.\d+(?:\.\d+)?)");
                return vm.Success ? vm.Groups[1].Value : tag.TrimStart('v', 'V');
            }
            catch { return ""; }
        }

        public static PayloadFreshnessV166 EvaluateFreshness(PayloadInfoV166 info)
        {
            var res = new PayloadFreshnessV166 { Checked = true, LocalVersion = info != null ? info.DetectedVersion : "" };
            if (info == null || info.Kind == PayloadKindV166.Empty)
            {
                res.StatusText = "No payload file.";
                return res;
            }
            if (info.Kind == PayloadKindV166.Custom)
            {
                res.StatusText = "Unknown custom payload — version cannot be checked online.";
                return res;
            }
            string latest = FetchLatestVersion(info.Kind);
            if (string.IsNullOrEmpty(latest))
            {
                res.StatusText = string.IsNullOrEmpty(info.DetectedVersion)
                    ? info.DisplayName + " (could not check latest version online)."
                    : info.DisplayName + " v" + info.DetectedVersion + " (offline or upstream unavailable).";
                return res;
            }
            res.HasUpstream = true;
            res.LatestVersion = latest;
            if (string.IsNullOrEmpty(info.DetectedVersion))
            {
                res.StatusText = info.DisplayName + " (latest upstream: v" + latest + ").";
                return res;
            }
            int cmp = ReleaseChecker.Compare(latest, info.DetectedVersion) ?? 0;
            if (cmp > 0)
            {
                res.IsOutdated = true;
                res.StatusText = "Outdated (v" + info.DetectedVersion + " → v" + latest + " available)";
            }
            else
            {
                res.IsOutdated = false;
                res.StatusText = "Up to date (v" + info.DetectedVersion + ")";
            }
            return res;
        }
    }

    // ---------------- Generalized RCM Dongle Auto-Sync event & per-slot target assignments ----------------
    public static class DongleAutoSyncSyncV166
    {
        public static event Action Changed;
        public static int NotifyCountForTest;
        internal static void Raise()
        {
            NotifyCountForTest++;
            var h = Changed;
            if (h != null) { try { h(); } catch { } }
        }
    }

    public static class DongleSlotTargetsV166
    {
        public const string TargetHekate = "hekate";
        public const string TargetFusee = "fusee";
        public const string TargetNone = "none";
        public const string TargetCustomPrefix = "custom:";

        public static string OverridePathForTest;
        public static Func<string> FuseeProviderForTest;

        static string Path_()
        {
            if (OverridePathForTest != null) return OverridePathForTest;
            if (DongleAutoSyncSettingV162.OverridePathForTest != null)
                return Path.Combine(Path.GetDirectoryName(DongleAutoSyncSettingV162.OverridePathForTest) ?? ".", "dongle_slot_targets_v166.json");
            return Path.Combine(Program.BaseDir ?? ".", "dongle_slot_targets_v166.json");
        }

        public static Dictionary<string, string> LoadAll()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string p = Path_();
                if (!File.Exists(p)) return d;
                string txt = File.ReadAllText(p, Encoding.UTF8);
                foreach (Match m in Regex.Matches(txt, "\"((?:[^\"\\\\]|\\\\.)*)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                {
                    string k = Regex.Unescape(m.Groups[1].Value);
                    string v = Regex.Unescape(m.Groups[2].Value);
                    if (!string.IsNullOrEmpty(k)) d[k] = v;
                }
            }
            catch { }
            return d;
        }

        public static void SaveAll(Dictionary<string, string> map)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("{");
                int i = 0;
                foreach (var kv in map.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                {
                    sb.Append("  \"").Append(Escape(kv.Key)).Append("\": \"").Append(Escape(kv.Value ?? TargetNone)).Append("\"");
                    if (++i < map.Count) sb.Append(",");
                    sb.AppendLine();
                }
                sb.AppendLine("}");
                File.WriteAllText(Path_(), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        public static string GetTarget(string slotName)
        {
            var all = LoadAll();
            string v;
            return all.TryGetValue(slotName ?? "", out v) ? (v ?? "") : "";
        }

        public static void SetTarget(string slotName, string target)
        {
            if (string.IsNullOrEmpty(slotName)) return;
            var all = LoadAll();
            if (string.IsNullOrEmpty(target)) all.Remove(slotName);
            else all[slotName] = target;
            SaveAll(all);
        }

        public static string DescribeTarget(string target)
        {
            if (string.IsNullOrEmpty(target)) return "(auto-detect)";
            if (target.Equals(TargetHekate, StringComparison.OrdinalIgnoreCase)) return "Hekate (Latest)";
            if (target.Equals(TargetFusee, StringComparison.OrdinalIgnoreCase)) return "Fusee (Atmosphère Latest)";
            if (target.Equals(TargetNone, StringComparison.OrdinalIgnoreCase)) return "None / Skip";
            if (target.StartsWith(TargetCustomPrefix, StringComparison.OrdinalIgnoreCase))
                return "Custom: " + Path.GetFileName(target.Substring(TargetCustomPrefix.Length));
            return target;
        }

        // Effective target for a slot: explicit assignment if set, else inferred from detected payload.
        public static string ResolveEffectiveTarget(string slotName, PayloadInfoV166 detected)
        {
            string assigned = GetTarget(slotName);
            if (!string.IsNullOrEmpty(assigned)) return assigned;
            if (detected != null)
            {
                if (detected.Kind == PayloadKindV166.Hekate) return TargetHekate;
                if (detected.Kind == PayloadKindV166.Fusee) return TargetFusee;
            }
            return "";
        }

        public static bool IsUpdatableTarget(string effectiveTarget)
        {
            if (string.IsNullOrEmpty(effectiveTarget)) return false;
            return effectiveTarget.Equals(TargetHekate, StringComparison.OrdinalIgnoreCase)
                || effectiveTarget.Equals(TargetFusee, StringComparison.OrdinalIgnoreCase)
                || effectiveTarget.StartsWith(TargetCustomPrefix, StringComparison.OrdinalIgnoreCase);
        }

        public static string ResolvePayloadFileForTarget(string target, out string label, out string error)
        {
            label = ""; error = "";
            if (string.IsNullOrEmpty(target) || target.Equals(TargetNone, StringComparison.OrdinalIgnoreCase))
            {
                error = "Slot is skipped / unassigned.";
                return "";
            }
            if (target.Equals(TargetHekate, StringComparison.OrdinalIgnoreCase))
            {
                label = "Hekate";
                string p = "";
                try { p = DongleAutoSyncV162.HekateProviderForTest != null ? DongleAutoSyncV162.HekateProviderForTest() : HekateFreshnessV158.EnsureLatestOrCached(null); } catch { }
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) { error = "No Hekate payload available."; return ""; }
                return p;
            }
            if (target.Equals(TargetFusee, StringComparison.OrdinalIgnoreCase))
            {
                label = "Fusee";
                string p = "";
                try { p = FuseeProviderForTest != null ? FuseeProviderForTest() : EnsureFuseeLatestOrCached(); } catch { }
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) { error = "No Fusee payload available."; return ""; }
                return p;
            }
            if (target.StartsWith(TargetCustomPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string cp = target.Substring(TargetCustomPrefix.Length);
                label = Path.GetFileName(cp);
                if (string.IsNullOrEmpty(cp) || !File.Exists(cp)) { error = "Custom payload file not found: " + cp; return ""; }
                return cp;
            }
            error = "Unknown target: " + target;
            return "";
        }

        public static string EnsureFuseeLatestOrCached()
        {
            string cacheDir = Path.Combine(Program.BaseDir ?? ".", "payloads");
            Directory.CreateDirectory(cacheDir);
            string cached = Path.Combine(cacheDir, "fusee.bin");
            if (Program.SelfTestRunV1422) return File.Exists(cached) ? cached : "";
            try
            {
                string json = ""; using (var wc = new System.Net.WebClient()) { wc.Headers.Add("User-Agent", "SwitchAutoUpdater/" + RemoteSources.AppVersion); json = wc.DownloadString("https://api.github.com/repos/Atmosphere-NX/Atmosphere/releases/latest"); }
                if (!string.IsNullOrEmpty(json))
                {
                    var m = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*fusee\\.bin)\"", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        string tmp = cached + ".tmp";
                        using (var wc = new System.Net.WebClient())
                        {
                            wc.Headers.Add("User-Agent", "SwitchAutoUpdater/" + RemoteSources.AppVersion);
                            wc.DownloadFile(m.Groups[1].Value, tmp);
                        }
                        if (File.Exists(tmp) && new FileInfo(tmp).Length > 0)
                        {
                            File.Copy(tmp, cached, true);
                            try { File.Delete(tmp); } catch { }
                            return cached;
                        }
                    }
                }
            }
            catch { }
            return File.Exists(cached) ? cached : "";
        }

        public static string UpdateSingleSlot(string root, string slotName, string target)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return "No RCM dongle detected.";
            if (string.IsNullOrEmpty(slotName) || slotName.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 || slotName == "..") return "Invalid slot name.";
            string label, err;
            string src = ResolvePayloadFileForTarget(target, out label, out err);
            if (string.IsNullOrEmpty(src)) return slotName + ": " + err;

            string dir = Path.Combine(root, slotName);
            Directory.CreateDirectory(dir);
            string dst = Path.Combine(dir, "payload.bin");
            string bkDir = "";
            if (File.Exists(dst))
            {
                bkDir = Path.Combine(root, "payload_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                Directory.CreateDirectory(bkDir);
                File.Copy(dst, Path.Combine(bkDir, slotName + "_payload.bin.bak"), true);
            }
            File.Copy(src, dst, true);
            return "Updated " + slotName + " to " + label + " (" + Path.GetFileName(src) + ")" + (bkDir.Length > 0 ? " (backed up previous payload)" : "") + ".";
        }

        // Master Update All: updates every slot that has an updatable assigned or detected payload, leaving None/unassigned untouched.
        public static string UpdateAllAssignedSlots(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return "No RCM dongle detected.";
            var slots = DongleSlotsV162.ListSlots(root);
            if (slots.Count == 0) return "No slot folders found on RCM dongle.";
            string bkDir = Path.Combine(root, "payload_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            int updated = 0, skipped = 0;
            var details = new List<string>();
            var errors = new List<string>();

            foreach (var sl in slots)
            {
                var detected = sl.HasPayload ? PayloadFingerprintV166.InspectFile(Path.Combine(sl.Path, "payload.bin")) : new PayloadInfoV166();
                string eff = ResolveEffectiveTarget(sl.Name, detected);
                if (!IsUpdatableTarget(eff)) { skipped++; continue; }
                string label, err;
                string src = ResolvePayloadFileForTarget(eff, out label, out err);
                if (string.IsNullOrEmpty(src)) { errors.Add(sl.Name + ": " + err); continue; }
                Directory.CreateDirectory(sl.Path);
                string dst = Path.Combine(sl.Path, "payload.bin");
                if (File.Exists(dst))
                {
                    Directory.CreateDirectory(bkDir);
                    File.Copy(dst, Path.Combine(bkDir, sl.Name + "_payload.bin.bak"), true);
                }
                File.Copy(src, dst, true);
                updated++;
                details.Add(sl.Name + "→" + label);
            }
            if (updated == 0 && errors.Count == 0)
                return "No updatable slots found (assign a payload or place Hekate/Fusee in a slot first).";
            string msg = "Updated " + updated + " slot(s) [" + string.Join(", ", details.ToArray()) + "]";
            if (skipped > 0) msg += ", " + skipped + " untouched";
            if (errors.Count > 0) msg += " (" + errors.Count + " error(s): " + string.Join("; ", errors.ToArray()) + ")";
            return msg + ".";
        }
    }
}
