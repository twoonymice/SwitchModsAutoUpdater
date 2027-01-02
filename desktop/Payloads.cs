// v1.2.3: "Payloads / TegraRcmGUI" — downloads the latest official Hekate (hekate_ctcaer_*.bin) and Atmosphère (fusee.bin)
// payloads into payloads\ next to the app, opens that folder, and launches TegraRcmGUI if it is installed.
// This app never talks to the Switch over USB and contains no RCM injection code.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class Payloads
    {
        public class Result
        {
            public List<string> Saved = new List<string>();
            public List<string> Problems = new List<string>();
            public List<string> Log = new List<string>();
            public string Folder = "";
                    }

        public static string FolderOverrideForTest;
        public static string Folder { get { return !string.IsNullOrEmpty(FolderOverrideForTest) ? FolderOverrideForTest : Path.Combine(Program.BaseDir, "payloads"); } }

        static void Download(string url, string dest)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 30000; req.ReadWriteTimeout = 180000;
            using (var r = req.GetResponse())
            using (var s = r.GetResponseStream())
            using (var f = File.Create(dest))
                s.CopyTo(f);
        }

        static string Name(string url) { return OfflineBundle.AssetName(url); }

        // Extracts the first zip entry whose file name matches; returns saved path or null.
        static string ExtractMatch(string zipPath, Func<string, bool> match, string folder, List<string> log)
        {
            if (ArchiveExtractV1761.DetectFormat(zipPath) != "zip")
            {
                // v1.7.70: .rar/.7z payload packages via the shared extractor.
                string tmp = Path.Combine(Path.GetTempPath(), "sua_payload_" + Guid.NewGuid().ToString("N"));
                try
                {
                    string err;
                    if (!ArchiveExtractV1761.TryExtract(zipPath, tmp, out err)) { log.Add("Could not extract " + Path.GetFileName(zipPath) + ": " + err); return null; }
                    foreach (string f in Directory.GetFiles(tmp, "*", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(f);
                        if (!match(name.ToLowerInvariant())) continue;
                        string dest = Path.Combine(folder, name);
                        File.Copy(f, dest, true);
                        log.Add("Saved " + dest + " (" + new FileInfo(dest).Length.ToString("N0") + " bytes)");
                        return dest;
                    }
                    return null;
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            }
            using (var z = ZipFile.OpenRead(zipPath))
            {
                foreach (var e in z.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name) || !match(e.Name.ToLowerInvariant())) continue;
                    string dest = Path.Combine(folder, e.Name);
                    e.ExtractToFile(dest, true);
                    log.Add("Saved " + dest + " (" + new FileInfo(dest).Length.ToString("N0") + " bytes)");
                    return dest;
                }
            }
            return null;
        }

        static void GetHekate(string folder, string work, Result res)
        {
            const string repo = "CTCaer/hekate";
            string tag = OfflineBundle.LatestTag(repo);
            if (tag.Length == 0) tag = ReleaseChecker.Latest(repo)[0];
            if (tag.Length == 0) { res.Problems.Add("Hekate: could not find the latest release."); return; }
            var assets = OfflineBundle.AssetUrls(repo, tag);
            string bin = assets.FirstOrDefault(a => IsStandardHekateFileNameV2226(Name(a)))
                         ?? assets.FirstOrDefault(a => Regex.IsMatch(Name(a), @"^hekate_ctcaer_.*\.bin$", RegexOptions.IgnoreCase) && Name(a).IndexOf("ram8gb", StringComparison.OrdinalIgnoreCase) < 0);
            string zip = assets.FirstOrDefault(a => Name(a).EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !Name(a).ToLowerInvariant().Contains("src"));
            try
            {
                string saved = null;
                if (bin != null)
                {
                    saved = Path.Combine(folder, Name(bin));
                    res.Log.Add("Downloading Hekate " + tag + ": " + Name(bin));
                    Download(bin, saved);
                    res.Log.Add("Saved " + saved + " (" + new FileInfo(saved).Length.ToString("N0") + " bytes)");
                }
                else if (zip != null)
                {
                    res.Log.Add("Downloading Hekate " + tag + ": " + Name(zip));
                    string local = Path.Combine(work, "hekate.zip");
                    Download(zip, local);
                    saved = ExtractMatch(local, n => n.StartsWith("hekate_ctcaer_") && n.EndsWith(".bin") && !n.Contains("ram8gb"), folder, res.Log);
                }
                if (saved != null) res.Saved.Add(saved);
                else res.Problems.Add("Hekate " + tag + ": no hekate_ctcaer_*.bin found in the release. See https://github.com/" + repo + "/releases");
            }
            catch (Exception ex) { res.Problems.Add("Hekate download failed: " + ex.Message); }
        }

        static void GetFusee(string folder, string work, Result res)
        {
            const string repo = "Atmosphere-NX/Atmosphere";
            string tag = OfflineBundle.LatestTag(repo);
            if (tag.Length == 0) tag = ReleaseChecker.Latest(repo)[0];
            if (tag.Length == 0) { res.Problems.Add("Atmosphère: could not find the latest release."); return; }
            var assets = OfflineBundle.AssetUrls(repo, tag);
            string bin = assets.FirstOrDefault(a => Name(a).Equals("fusee.bin", StringComparison.OrdinalIgnoreCase));
            string zip = assets.FirstOrDefault(a => Name(a).StartsWith("atmosphere-", StringComparison.OrdinalIgnoreCase) && Name(a).EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
            try
            {
                string saved = null;
                if (bin != null)
                {
                    saved = Path.Combine(folder, "fusee.bin");
                    res.Log.Add("Downloading Atmosphère " + tag + ": fusee.bin");
                    Download(bin, saved);
                    res.Log.Add("Saved " + saved + " (" + new FileInfo(saved).Length.ToString("N0") + " bytes)");
                }
                else if (zip != null)
                {
                    res.Log.Add("Downloading Atmosphère " + tag + ": " + Name(zip));
                    string local = Path.Combine(work, "atmosphere.zip");
                    Download(zip, local);
                    saved = ExtractMatch(local, n => n == "fusee.bin", folder, res.Log);
                }
                if (saved != null) res.Saved.Add(saved);
                else res.Problems.Add("Atmosphère " + tag + ": no fusee.bin found in the release. See https://github.com/" + repo + "/releases");
            }
            catch (Exception ex) { res.Problems.Add("Atmosphère download failed: " + ex.Message); }
        }
        public static Result Fetch(Action<string> progress)
        {
            var res = new Result { Folder = Folder };
            Directory.CreateDirectory(Folder);
            string work = Path.Combine(Path.GetTempPath(), "sua_payloads_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                GetHekate(Folder, work, res);
                GetFusee(Folder, work, res);
            }
            finally { try { Directory.Delete(work, true); } catch { } }
            foreach (var l in res.Log) if (progress != null) progress(l);
            foreach (var p in res.Problems) if (progress != null) progress(p);
            return res;
        }

        // v2.2.26: background startup check for the latest standard CTCaer/hekate RCM payload.
        public static Func<string, string> LatestTagHookForTestV2226;
        public static Func<string, string, List<string>> AssetUrlsHookForTestV2226;
        public static Func<string, byte[]> DownloadBytesHookForTestV2226;
        public static Func<bool> EmulatorSkipHookForTestV2226;
        static readonly object hekateGateV2226 = new object();
        static System.Threading.ManualResetEventSlim hekateDoneV2226;
        static bool hekateStartedV2226;

        public static bool IsStandardHekateFileNameV2226(string fileName)
        {
            string n = Path.GetFileName(fileName ?? "");
            if (n.Length == 0 || n.IndexOf("ram8gb", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return Regex.IsMatch(n, @"^hekate_ctcaer_\d+(?:\.\d+)+\.bin$", RegexOptions.IgnoreCase);
        }

        public static string HekateVersionFromFileNameV2226(string path)
        {
            string n = Path.GetFileName(path ?? "");
            if (!IsStandardHekateFileNameV2226(n)) return "";
            var m = Regex.Match(n, @"^hekate_ctcaer_(\d+(?:\.\d+)+)\.bin$", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }

        public static int CompareVersionsV2226(string a, string b)
        {
            var pa = (a ?? "").TrimStart('v', 'V').Split('.');
            var pb = (b ?? "").TrimStart('v', 'V').Split('.');
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                int va = 0, vb = 0;
                if (i < pa.Length) int.TryParse(Regex.Match(pa[i], @"^\d+").Value, out va);
                if (i < pb.Length) int.TryParse(Regex.Match(pb[i], @"^\d+").Value, out vb);
                if (va != vb) return va.CompareTo(vb);
            }
            return 0;
        }

        public static bool IsValidHekatePayloadV2226(byte[] data)
        {
            if (data == null || data.Length < 4096 || data.Length > RcmPayloadFraming.MaxPayloadSize) return false;
            int limit = Math.Min(data.Length - 4, 512);
            for (int i = 0; i <= limit; i++)
                if (data[i] == (byte)'I' && data[i + 1] == (byte)'C' && data[i + 2] == (byte)'T' && data[i + 3] == (byte)'C') return true;
            return false;
        }

        public static string CurrentHekateVersionV2226()
        {
            try
            {
                if (!Directory.Exists(Folder)) return "";
                string best = "";
                foreach (var f in Directory.GetFiles(Folder, "hekate_ctcaer_*.bin"))
                {
                    string v = HekateVersionFromFileNameV2226(f);
                    if (v.Length > 0 && (best.Length == 0 || CompareVersionsV2226(v, best) > 0)) best = v;
                }
                return best;
            }
            catch { return ""; }
        }

        static byte[] DownloadBytesV2226(string url)
        {
            if (DownloadBytesHookForTestV2226 != null) return DownloadBytesHookForTestV2226(url);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 15000; req.ReadWriteTimeout = 30000;
            using (var r = req.GetResponse())
            using (var s = r.GetResponseStream())
            using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
        }

        public static bool CheckAndUpdateHekateV2226(Action<string> log)
        {
            if (EmulatorSkipHookForTestV2226 != null ? EmulatorSkipHookForTestV2226() : EmulatorModeV200.On) return false;
            const string repo = "CTCaer/hekate";
            try
            {
                string tag = LatestTagHookForTestV2226 != null ? (LatestTagHookForTestV2226(repo) ?? "") : OfflineBundle.LatestTag(repo);
                if (tag.Length == 0 && LatestTagHookForTestV2226 == null) tag = ReleaseChecker.Latest(repo)[0] ?? "";
                tag = tag.Trim();
                if (tag.Length == 0) return false;
                if (Regex.IsMatch(tag, @"-(?:rc|alpha|beta|pre)", RegexOptions.IgnoreCase)) return false;
                var vm = Regex.Match(tag, @"\d+(?:\.\d+)+");
                if (!vm.Success) return false;
                string remoteVer = vm.Value;
                string localVer = CurrentHekateVersionV2226();
                if (localVer.Length > 0 && CompareVersionsV2226(remoteVer, localVer) <= 0) return false;
                var assets = AssetUrlsHookForTestV2226 != null ? (AssetUrlsHookForTestV2226(repo, tag) ?? new List<string>()) : OfflineBundle.AssetUrls(repo, tag);
                if (assets == null || assets.Count == 0) return false;
                string binUrl = assets.FirstOrDefault(a => IsStandardHekateFileNameV2226(Name(a)));
                byte[] payload = null;
                string destName = "hekate_ctcaer_" + remoteVer + ".bin";
                if (!string.IsNullOrEmpty(binUrl))
                {
                    destName = Name(binUrl);
                    payload = DownloadBytesV2226(binUrl);
                }
                else
                {
                    string zipUrl = assets.FirstOrDefault(a => Name(a).EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && Name(a).IndexOf("hekate", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (string.IsNullOrEmpty(zipUrl)) return false;
                    byte[] zipBytes = DownloadBytesV2226(zipUrl);
                    if (zipBytes == null || zipBytes.Length == 0) return false;
                    using (var zms = new MemoryStream(zipBytes))
                    using (var z = new ZipArchive(zms, ZipArchiveMode.Read))
                    {
                        var entry = z.Entries.FirstOrDefault(e => IsStandardHekateFileNameV2226(e.Name));
                        if (entry == null) return false;
                        destName = entry.Name;
                        using (var es = entry.Open())
                        using (var outMs = new MemoryStream()) { es.CopyTo(outMs); payload = outMs.ToArray(); }
                    }
                }
                if (!IsStandardHekateFileNameV2226(destName) || !IsValidHekatePayloadV2226(payload)) return false;
                Directory.CreateDirectory(Folder);
                string dest = Path.Combine(Folder, destName);
                string tmp = dest + ".tmp." + Guid.NewGuid().ToString("N");
                File.WriteAllBytes(tmp, payload);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                if (log != null) log("Updated Hekate RCM payload to " + destName + " (" + payload.Length.ToString("N0") + " bytes).");
                return true;
            }
            catch { return false; }
        }

        public static void StartHekateStartupCheckV2226(Action<string> log = null)
        {
            if (EmulatorModeV200.On || Program.SelfTestRunV1422) return;
            lock (hekateGateV2226)
            {
                if (hekateStartedV2226) return;
                hekateStartedV2226 = true;
                hekateDoneV2226 = new System.Threading.ManualResetEventSlim(false);
            }
            var t = new System.Threading.Thread(() =>
            {
                try { CheckAndUpdateHekateV2226(log); }
                catch { }
                finally { try { hekateDoneV2226.Set(); } catch { } }
            });
            t.IsBackground = true;
            t.Name = "HekatePayloadCheckV2226";
            t.Start();
        }

        public static void WaitForHekateStartupCheckV2226(int maxMs = 4000)
        {
            var ev = hekateDoneV2226;
            if (ev == null || ev.IsSet) return;
            try { ev.Wait(Math.Max(0, Math.Min(maxMs, 6000))); } catch { }
        }
    }
}
