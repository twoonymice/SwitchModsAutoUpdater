// v2.2.23: lean self-test for the read-only Verify files check.
using System;
using System.IO;
using System.IO.Compression;

namespace SwitchAutoUpdater
{
    public static class SelfTestVerifyV2223
    {
        static byte[] ZipWith(string name, byte[] data)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    var e = zip.CreateEntry(name);
                    using (var s = e.Open()) s.Write(data, 0, data.Length);
                }
                return ms.ToArray();
            }
        }

        public static void Run(Action<string, bool, string> check)
        {
            var prevDl = VerifyFilesV2223.DownloadHookForTest;
            var prevIn = VerifyFilesV2223.InstalledHookForTest;
            var prevAssets = VerifyFilesV2223.AssetUrlsHookForTest;
            try
            {
                byte[] official = new byte[] { 1, 2, 3, 4, 5 };
                byte[] zip = ZipWith("switch/ftpd/ftpd.nro", official);
                VerifyFilesV2223.AssetUrlsHookForTest = (repo, tag) => new System.Collections.Generic.List<string> { "https://github.com/" + repo + "/releases/download/" + tag + "/ftpd.zip" };
                VerifyFilesV2223.DownloadHookForTest = (url, tag) => zip;
                var same = new ComponentRow { Component = "ftpd", Category = "Homebrew App", Repo = "mtheall/ftpd", Installed = "3.1.0", SwitchPath = "switch/ftpd/ftpd.nro" };
                var diff = new ComponentRow { Component = "ftpd custom", Category = "Homebrew App", Repo = "mtheall/ftpd", Installed = "3.1.0", SwitchPath = "switch/ftpd/ftpd.nro" };
                var unknown = new ComponentRow { Component = "PIA", Category = "Smash Plugin", Repo = "project-ultelier/ssbu-pia-interface", Installed = "Installed", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libssbu_pia_manager.nro" };
                VerifyFilesV2223.InstalledHookForTest = r => official;
                var a = VerifyFilesV2223.VerifyRow(same, null);
                VerifyFilesV2223.InstalledHookForTest = r => new byte[] { 9, 9, 9 };
                var b = VerifyFilesV2223.VerifyRow(diff, null);
                var c = VerifyFilesV2223.VerifyRow(unknown, null);
                bool ok = a.Result == VerifyFilesV2223.Verified && b.Result == VerifyFilesV2223.Differs && c.Result == VerifyFilesV2223.Couldnt;
                check("261. v2.2.23: Verify files reports Verified, Differs from official, and Couldn't verify without writing to the Switch", ok,
                    "same=" + a.Result + " diff=" + b.Result + " unknown=" + c.Result + " detail=" + a.Detail);
            }
            catch (Exception ex) { check("261. v2.2.23: Verify files", false, ex.ToString()); }
            finally
            {
                VerifyFilesV2223.DownloadHookForTest = prevDl;
                VerifyFilesV2223.InstalledHookForTest = prevIn;
                VerifyFilesV2223.AssetUrlsHookForTest = prevAssets;
            }
        }
    }
}
