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
            public string TegraRcmGui = "";
            public bool TegraLaunched;
        }

        public static string Folder { get { return Path.Combine(Program.BaseDir, "payloads"); } }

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
            string bin = assets.FirstOrDefault(a => Regex.IsMatch(Name(a), @"^hekate_ctcaer_[^_]*\.bin$", RegexOptions.IgnoreCase))
                         ?? assets.FirstOrDefault(a => Regex.IsMatch(Name(a), @"^hekate_ctcaer_.*\.bin$", RegexOptions.IgnoreCase));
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

        public static string FindTegraRcmGui()
        {
            var roots = new List<string>();
            foreach (var f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.DesktopDirectory })
            {
                try { string p = Environment.GetFolderPath(f); if (!string.IsNullOrEmpty(p)) roots.Add(p); } catch { }
            }
            try { string up = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); if (up.Length > 0) roots.Add(Path.Combine(up, "Programs")); } catch { }
            roots.Add(@"C:\SwitchModding");
            foreach (var r in roots.Distinct())
                foreach (var sub in new[] { "TegraRcmGUI", "TegraRcmGUI_v2.6_portable", "" })
                {
                    try
                    {
                        string exe = Path.Combine(r, sub, "TegraRcmGUI.exe");
                        if (File.Exists(exe)) return exe;
                    }
                    catch { }
                }
            return "";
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
            res.TegraRcmGui = FindTegraRcmGui();
            return res;
        }
    }
}
