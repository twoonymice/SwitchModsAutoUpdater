using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    // v2.2.13: one offline test for the per-connection Deep Scan file size limits.
    public static class SelfTestV2213
    {
        sealed class Usb : RemoteUsbFsV210
        {
            readonly FakeFtpFsV221 f;
            public Usb(FakeFtpFsV221 f) { this.f = f; }
            public override string Kind { get { return "usb"; } }
            public override string Describe() { return "fake USB Bridge"; }
            public override bool Alive() { return true; }
            protected override List<FsEntry> ListCore(string dir) { return f.List(dir); }
            protected override FsEntry StatCore(string rel) { return null; }
            protected override void ReadCore(string rel, long offset, long count, Stream dst)
            {
                var b = f.ReadBytes(rel, int.MaxValue - 1);
                if (b == null) throw new FileNotFoundException(rel);
                for (int o = (int)offset; o < b.Length && o < offset + count; o += 65536)
                    dst.Write(b, o, (int)Math.Min(65536, Math.Min(b.Length - o, offset + count - o)));
            }
            protected override void WriteCore(string rel, Stream src, long length) { throw new IOException("write"); }
            protected override void MkDirCore(string rel) { throw new IOException("write"); }
            protected override void DeleteCore(string rel, bool dir) { throw new IOException("write"); }
        }

        static DeepFileMatchV2211.ArcEntry Entry(string p, byte[] b)
        {
            return new DeepFileMatchV2211.ArcEntry { Path = "Pack/" + p, Size = b.Length, Crc32 = DeepFileMatchV2211.Crc32Bytes(b, 0, b.Length), HasCrc = true };
        }

        static List<FrameworkElement> Find(DependencyObject d, string tag)
        {
            var res = new List<FrameworkElement>();
            if (d == null) return res;
            var fe = d as FrameworkElement;
            if (fe != null && (fe.Tag as string) == tag) res.Add(fe);
            foreach (var c in LogicalTreeHelper.GetChildren(d)) { var dc = c as DependencyObject; if (dc != null) res.AddRange(Find(dc, tag)); }
            return res;
        }

        static WifiLimitInfoV2212 Scan(ISwitchFs fs, string mod, byte[] a, byte[] b2)
        {
            RemoteModScanV221.FsOverrideForTest = fs is FtpFs ? fs : null;
            var tree = new RemoteModTreeV221(fs, "ultimate/mods/" + mod);
            var h = new ScanHintsV2200 { Display = mod, Folder = mod, Kind = "ui", Dir = "remote:/" + tree.Base, TreeV226 = tree, DeepV226 = true };
            DeepFileMatchV2211.RunForNonSkin(h, new List<RankedCandidateV2200> { new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "991313", Name = mod }, Confidence = 40, Order = 40 } }, "", CancellationToken.None, null);
            return h.WifiLimitV2212;
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2213_" + Guid.NewGuid().ToString("N"));
            var prevFs = RemoteModScanV221.FsOverrideForTest;
            string prevRoot = SourceRankerV2200.RootOverride, prevDir = ScanResultCacheV226.DirOverrideForTest, prevPrefs = UiPrefsV166.OverridePathForTest;
            var prevHttp = SourceRankerV2200.HttpHookForTest;
            var prevUps = DeepFileMatchV2211.UploadsHookForTest;
            bool prevIgnore = ScanResultCacheV226.IgnoreCacheV226;
            var windows = new List<Window>();
            const string name = "202. v2.2.13: Deep Scan file size limits default to 100 MB for SD card / USB and 4 MB for Wi-Fi, persist, apply per connection type, and notices and markers show the current limit";
            try
            {
                Directory.CreateDirectory(tmp);
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");
                SourceRankerV2200.RootOverride = Path.Combine(tmp, "none");
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(tmp, "cache");
                ScanResultCacheV226.IgnoreCacheV226 = true;
                SourceRankerV2200.ClearCache();

                // Defaults and persistence.
                bool defaults = FileReadLimitV2213.SdUsbMb == 100 && FileReadLimitV2213.WifiMb == 4;
                FileReadLimitV2213.SdUsbMb = 250;
                FileReadLimitV2213.WifiMb = 12;
                string saved = File.ReadAllText(UiPrefsV166.OverridePathForTest);
                bool persisted = saved.Contains("deep_scan_sd_usb_limit_mb") && saved.Contains("250") && FileReadLimitV2213.SdUsbMb == 250 && FileReadLimitV2213.WifiMb == 12;
                FileReadLimitV2213.SdUsbMb = FileReadLimitV2213.NoLimit;
                bool noLimit = FileReadLimitV2213.SdUsbMb == 0 && FileReadLimitV2213.SdUsbSliderFromMb(0) == 513 && FileReadLimitV2213.SdUsbMbFromSlider(513) == 0;
                FileReadLimitV2213.WifiMb = 500;
                bool clamped = FileReadLimitV2213.WifiMb == 100;
                FileReadLimitV2213.SdUsbMb = 100;
                FileReadLimitV2213.WifiMb = 4;

                var ftp = new FakeFtpFsV221();
                var usb = new Usb(ftp);
                bool selection = FileReadLimitV2213.RemoteLimitMb(ftp) == 4 && FileReadLimitV2213.RemoteLimitMb(usb) == 100
                    && FileReadLimitV2213.RemoteMaxCrcFiles(usb) == int.MaxValue && FileReadLimitV2213.RemoteMaxCrcFiles(ftp) == 4
                    && FileReadLimitV2213.LocalLimitBytes == 100L * 1024 * 1024;

                string wifiNotice = WifiLimitV2212.Notice(ftp);
                string usbNotice = WifiLimitV2212.Notice(usb);
                bool noticeDefault = wifiNotice.Contains("up to 4 MB") && wifiNotice.Contains("4 files") && usbNotice.StartsWith("USB Bridge:") && usbNotice.Contains("up to 100 MB") && !usbNotice.Contains("files for checksums");
                FileReadLimitV2213.WifiMb = 9;
                FileReadLimitV2213.SdUsbMb = 40;
                bool noticeChanged = WifiLimitV2212.Notice(ftp).Contains("up to 9 MB") && WifiLimitV2212.Notice(ftp).Contains("9 files") && WifiLimitV2212.Notice(usb).Contains("up to 40 MB");
                FileReadLimitV2213.WifiMb = 4;
                FileReadLimitV2213.SdUsbMb = 100;

                // 5 MB files: skipped on Wi-Fi at 4 MB, read on USB at the 100 MB default.
                var a = new byte[5 * 1024 * 1024]; for (int i = 0; i < a.Length; i += 4096) a[i] = (byte)(i / 4096 + 3);
                var b2 = new byte[5 * 1024 * 1024 + 17]; b2[123] = 77;
                string mod = "Zenvoria2213";
                ftp.Add("ultimate/mods/" + mod + "/ui/zen_a.dat", a);
                ftp.Add("ultimate/mods/" + mod + "/ui/zen_b.dat", b2);
                SourceRankerV2200.HttpHookForTest = u => u.Contains("ProfilePage") ? "" : "{\"_aRecords\":[{\"_idRow\":991313,\"_sModelName\":\"Mod\",\"_sName\":\"" + mod + "\",\"_aSubmitter\":{\"_sName\":\"ZenAuthor\"}}]}";
                DeepFileMatchV2211.UploadsHookForTest = id => new List<DeepFileMatchV2211.UploadIndex> { new DeepFileMatchV2211.UploadIndex { UploadId = "1", FileName = "z.zip", Url = "https://example.invalid/z2213.zip", FileSize = a.Length + b2.Length,
                    Entries = new List<DeepFileMatchV2211.ArcEntry> { Entry("ui/zen_a.dat", a), Entry("ui/zen_b.dat", b2) } } };

                var wifiMark = Scan(ftp, mod, a, b2);
                bool wifiSkipped = wifiMark != null && wifiMark.Count() == 2 && wifiMark.Marker().Contains("Wi-Fi limit (4 MB)");
                var usbMark = Scan(usb, mod, a, b2);
                bool usbRead = usbMark == null;
                FileReadLimitV2213.SdUsbMb = 4;
                var usbLow = Scan(usb, mod, a, b2);
                bool usbLimited = usbLow != null && usbLow.Marker().Contains("USB Bridge limit (4 MB)");
                FileReadLimitV2213.SdUsbMb = 100;

                // Settings sliders: both in hardware mode, Wi-Fi hidden in Emulator Mode.
                var sw = new SettingsWindow(); windows.Add(sw);
                var sdSlider = sw.SdUsbLimitSliderForTestV2213;
                var wifiSlider = sw.WifiLimitSliderForTestV2213;
                bool settingsUi = sdSlider != null && wifiSlider != null && sdSlider.Value == 100 && wifiSlider.Value == 4
                    && sdSlider.Minimum == 4 && sdSlider.Maximum == 513 && wifiSlider.Minimum == 1 && wifiSlider.Maximum == 100
                    && Find(sw, "SettingsSdUsbLimitHelpV2213").Count == 1 && Find(sw, "SettingsWifiLimitHelpV2213").Count == 1;
                bool emuUi;
                try
                {
                    EmulatorModeV200.Enter(new EmulatorTargetV200 { SdRoot = tmp, ModsRoot = tmp, DataRoot = tmp });
                    var ew = new SettingsWindow(); windows.Add(ew);
                    emuUi = ew.SdUsbLimitSliderForTestV2213 != null && ew.WifiLimitSliderForTestV2213 == null;
                }
                finally { EmulatorModeV200.Leave(); }

                bool ok = defaults && persisted && noLimit && clamped && selection && noticeDefault && noticeChanged && wifiSkipped && usbRead && usbLimited && settingsUi && emuUi;
                check(name, ok, "defaults=" + defaults + " persisted=" + persisted + " nolimit=" + noLimit + " clamped=" + clamped + " selection=" + selection
                    + " notice=" + noticeDefault + " noticeChanged=" + noticeChanged + " wifiSkipped=" + wifiSkipped + " (" + (wifiMark == null ? "none" : wifiMark.Marker()) + ")"
                    + " usbRead=" + usbRead + " usbLimited=" + usbLimited + " (" + (usbLow == null ? "none" : usbLow.Marker()) + ") settings=" + settingsUi + " emu=" + emuUi);
            }
            catch (Exception ex) { check(name, false, ex.ToString()); }
            finally
            {
                foreach (var w in windows) try { w.Close(); } catch { }
                UiPrefsV166.OverridePathForTest = prevPrefs;
                RemoteModScanV221.FsOverrideForTest = prevFs;
                SourceRankerV2200.RootOverride = prevRoot;
                ScanResultCacheV226.DirOverrideForTest = prevDir;
                ScanResultCacheV226.IgnoreCacheV226 = prevIgnore;
                SourceRankerV2200.HttpHookForTest = prevHttp;
                DeepFileMatchV2211.UploadsHookForTest = prevUps;
                SourceRankerV2200.ClearCache();
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
