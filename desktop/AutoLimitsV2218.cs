// v2.2.18 (Eric): dynamic default Deep Scan file size limits and GameBanana download caps,
// based on measured transfer speeds. The 60 s per-mod ceiling is a worst-case ceiling for the rare
// scans that need a big read or download, so the auto defaults are sized generously.
using System;
using System.Diagnostics;
using System.Globalization;

namespace SwitchAutoUpdater
{
    public static class AutoLimitsV2218
    {
        public const double CeilingSeconds = 60;          // per-mod worst-case ceiling
        public const double ReservedOtherWorkSeconds = 12; // search, candidate compare, image matching
        public const int MinSamples = 3;
        public const long MinSampleBytes = 256 * 1024;
        const long MB = 1024L * 1024L;
        public const long FallbackDownloadCap = 25L * 1024 * 1024;
        public const long MinDownloadCap = 10L * 1024 * 1024;
        public const long MaxDownloadCap = 250L * 1024 * 1024;

        public static bool NoPersistForTest;
        static readonly System.Collections.Generic.Dictionary<string, double> mem = new System.Collections.Generic.Dictionary<string, double>();

        static double Read(string key, double def)
        {
            if (NoPersistForTest) { double v; return mem.TryGetValue(key, out v) ? v : def; }
            try { return UiPrefsV166.ReadNumberV2217(key, def); } catch { return def; }
        }
        static void Write(string key, double value)
        {
            if (NoPersistForTest) { mem[key] = value; return; }
            try { UiPrefsV166.WriteNumberV2217(key, value); } catch { }
        }
        public static void ClearForTest() { mem.Clear(); }

        // ---------------- speed samples ----------------
        // kind: "sd", "usb", "emulator", "wifi" (connection reads) or "net" (GameBanana downloads).
        public static void RecordSample(string kind, long bytes, double seconds)
        {
            if (bytes < MinSampleBytes || seconds <= 0.02 || string.IsNullOrEmpty(kind)) return;
            double bps = bytes / seconds;
            if (bps <= 0 || double.IsInfinity(bps) || double.IsNaN(bps)) return;
            double old = Read("xfer_bps_" + kind, 0);
            double v = old > 0 ? 0.3 * bps + 0.7 * old : bps;   // smoothed
            Write("xfer_bps_" + kind, v);
            Write("xfer_n_" + kind, Read("xfer_n_" + kind, 0) + 1);
        }

        public static double SpeedBps(string kind) { return Read("xfer_bps_" + kind, 0); }
        public static int SampleCount(string kind) { return (int)Read("xfer_n_" + kind, 0); }
        public static bool SpeedKnown(string kind) { return SampleCount(kind) >= MinSamples && SpeedBps(kind) > 0; }

        public static string CurrentReadKind()
        {
            try { return ScanEtaV2217.CurrentConnection(); } catch { return "sd"; }
        }

        public static Stopwatch StartTimer() { return Stopwatch.StartNew(); }

        public static void RecordRead(long bytes, Stopwatch sw)
        {
            try { if (sw != null) RecordSample(CurrentReadKind(), bytes, sw.Elapsed.TotalSeconds); } catch { }
        }

        public static void RecordDownload(long bytes, Stopwatch sw)
        {
            try { if (sw != null) RecordSample("net", bytes, sw.Elapsed.TotalSeconds); } catch { }
        }

        // ---------------- user-set flags ----------------
        // -1 = not decided yet. A limit saved before 2.2.18 that differs from the old fixed default was set by the user.
        public static bool SdUsbUserSet
        {
            get
            {
                double f = Read("deep_scan_sd_usb_limit_user_set", -1);
                if (f >= 0) return f > 0;
                try { return FileReadLimitV2213.ClampSdUsb(UiPrefsV166.DeepScanSdUsbLimitMbV2213) != FileReadLimitV2213.DefaultSdUsbMb; } catch { return false; }
            }
            set { Write("deep_scan_sd_usb_limit_user_set", value ? 1 : 0); }
        }
        public static bool WifiUserSet
        {
            get
            {
                double f = Read("deep_scan_wifi_limit_user_set", -1);
                if (f >= 0) return f > 0;
                try { return FileReadLimitV2213.ClampWifi(UiPrefsV166.DeepScanWifiLimitMbV2213) != FileReadLimitV2213.DefaultWifiMb; } catch { return false; }
            }
            set { Write("deep_scan_wifi_limit_user_set", value ? 1 : 0); }
        }

        // ---------------- auto defaults ----------------
        static int Smooth(string key, int target)
        {
            double prev = Read(key, 0);
            if (prev <= 0) { Write(key, target); return target; }
            double maxStep = Math.Max(4, 0.25 * prev);
            double next = prev + Math.Max(-maxStep, Math.Min(maxStep, target - prev));
            int v = (int)Math.Round(next);
            Write(key, v);
            return v;
        }

        // Largest per-file limit so the expected reads fit in the ceiling. expectedFiles accounts for the file-count cap.
        public static int ComputeAutoMb(string kind, int fallback, int min, int max, int expectedFiles)
        {
            if (!SpeedKnown(kind)) return fallback;
            double avail = CeilingSeconds - ReservedOtherWorkSeconds;
            double bytes = SpeedBps(kind) * avail / Math.Max(1, expectedFiles);
            int mb = (int)Math.Floor(bytes / MB);
            if (mb < min) mb = min;
            if (mb > max) mb = max;
            return mb;
        }

        public static int AutoSdUsbMb()
        {
            string kind = CurrentReadKind();
            if (kind == "wifi") kind = "sd";   // the SD card / USB slider also covers emulator folders
            int target = ComputeAutoMb(kind, FileReadLimitV2213.DefaultSdUsbMb, FileReadLimitV2213.MinSdUsbMb, FileReadLimitV2213.MaxSdUsbMb, 2);
            if (!SpeedKnown(kind)) return target;
            return Math.Max(FileReadLimitV2213.MinSdUsbMb, Math.Min(FileReadLimitV2213.MaxSdUsbMb, Smooth("auto_sd_usb_limit_mb", target)));
        }

        public static int AutoWifiMb()
        {
            // Wi-Fi checksum file-count cap is at least 4 files, so size for 4 reads.
            int target = ComputeAutoMb("wifi", FileReadLimitV2213.DefaultWifiMb, FileReadLimitV2213.MinWifiMb, FileReadLimitV2213.MaxWifiMb, 4);
            if (!SpeedKnown("wifi")) return target;
            return Math.Max(FileReadLimitV2213.MinWifiMb, Math.Min(FileReadLimitV2213.MaxWifiMb, Smooth("auto_wifi_limit_mb", target)));
        }

        public static int EffectiveSdUsbMb(int stored)
        {
            if (SdUsbUserSet) return stored;
            return AutoSdUsbMb();
        }

        public static int EffectiveWifiMb(int stored)
        {
            if (WifiUserSet) return stored;
            return AutoWifiMb();
        }

        // ---------------- download caps ----------------
        public static double RemainingSeconds()
        {
            try
            {
                var dl = DeepFileMatchV2211.BudgetDeadlineUtc;
                if (dl == DateTime.MaxValue) return CeilingSeconds - ReservedOtherWorkSeconds;
                double rem = (dl - DateTime.UtcNow).TotalSeconds - 3;
                if (rem < 5) rem = 5;
                return rem;
            }
            catch { return CeilingSeconds - ReservedOtherWorkSeconds; }
        }

        public static long DownloadCapBytes()
        {
            if (!SpeedKnown("net")) return FallbackDownloadCap;
            double cap = SpeedBps("net") * RemainingSeconds();
            if (cap < MinDownloadCap) cap = MinDownloadCap;
            if (cap > MaxDownloadCap) cap = MaxDownloadCap;
            // smooth the shown cap so it doesn't jump between scans
            double prev = Read("auto_dl_cap_mb", 0);
            double mb = cap / MB;
            if (prev > 0) mb = prev + Math.Max(-Math.Max(4, 0.25 * prev), Math.Min(Math.Max(4, 0.25 * prev), mb - prev));
            Write("auto_dl_cap_mb", mb);
            long v = (long)Math.Round(mb * MB);
            if (v < MinDownloadCap) v = MinDownloadCap;
            if (v > MaxDownloadCap) v = MaxDownloadCap;
            return v;
        }

        public static string DownloadCapLabel()
        {
            long c = DownloadCapBytes();
            string s = (c / MB).ToString(CultureInfo.InvariantCulture) + " MB";
            return SpeedKnown("net") ? s : s + " (default until download speed is measured)";
        }

        // ---------------- big download counters ----------------
        public static void CountBigDownload(string kind)
        {
            try { Write("bigdl_count_" + kind, Read("bigdl_count_" + kind, 0) + 1); } catch { }
        }
        public static int BigDownloadCount(string kind) { return (int)Read("bigdl_count_" + kind, 0); }
    }
}
