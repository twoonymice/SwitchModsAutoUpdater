// v2.2.13 (Eric): user-adjustable Deep Scan file size limits per connection type.
// "SD card / USB" applies to a plugged-in SD card, Emulator Mode folders, USB Bridge and USB (MTP).
// "Wi-Fi (FTP)" applies to Wi-Fi FTP. Stored in ui_prefs.json as whole MB; 0 = No limit (SD card / USB only).
using System;
using System.Globalization;

namespace SwitchAutoUpdater
{
    public static class FileReadLimitV2213
    {
        public const int DefaultSdUsbMb = 100;
        public const int MinSdUsbMb = 4;
        public const int MaxSdUsbMb = 512;
        public const int NoLimit = 0;
        public const int DefaultWifiMb = 4;
        public const int MinWifiMb = 1;
        public const int MaxWifiMb = 100;
        const long MB = 1024L * 1024L;

        public const string SdUsbExplainer = "Largest file Deep Scan will read from your SD card or USB to compare. These connections are fast, so this can be high.";
        public const string WifiExplainer = "Largest file Deep Scan will download over Wi-Fi to compare; bigger files are compared by size only. Keep low because Switch Wi-Fi FTP is slow.";
        public const string SdUsbDetails = "Deep Scan gives each mod up to 120 seconds. Reading from a plugged-in SD card, an emulator folder or USB is fast, so a high limit rarely slows a scan. A higher limit lets Deep Scan compare bigger files, such as a 60 MB layout.arc, which can make matches more accurate. Move the slider past 512 MB for No limit.";
        public const string WifiDetails = "Deep Scan gives each mod up to 120 seconds, and Switch Wi-Fi FTP is slow, so a large file like a 60 MB layout.arc can use up most of that time. A higher limit can make matches more accurate, but scans can take longer. Files over the limit are compared by size only, and Full check can still read them when you ask.";

        public static int ClampSdUsb(double mb)
        {
            int v = (int)Math.Round(mb);
            if (v == NoLimit) return NoLimit;
            if (v < MinSdUsbMb) return MinSdUsbMb;
            if (v > MaxSdUsbMb) return MaxSdUsbMb;
            return v;
        }

        public static int ClampWifi(double mb)
        {
            int v = (int)Math.Round(mb);
            if (v < MinWifiMb) return MinWifiMb;
            if (v > MaxWifiMb) return MaxWifiMb;
            return v;
        }

        public static int SdUsbMb
        {
            get { return AutoLimitsV2218.EffectiveSdUsbMb(ClampSdUsb(UiPrefsV166.DeepScanSdUsbLimitMbV2213)); }   // v2.2.18 auto default unless user-set
            set { UiPrefsV166.DeepScanSdUsbLimitMbV2213 = ClampSdUsb(value); }
        }

        public static int WifiMb
        {
            get { return AutoLimitsV2218.EffectiveWifiMb(ClampWifi(UiPrefsV166.DeepScanWifiLimitMbV2213)); }   // v2.2.18
            set { UiPrefsV166.DeepScanWifiLimitMbV2213 = ClampWifi(value); }
        }

        // Slider position: 4..512 MB, then 513 = No limit.
        public static double SdUsbSliderFromMb(int mb) { return mb == NoLimit ? MaxSdUsbMb + 1 : ClampSdUsb(mb); }
        public static int SdUsbMbFromSlider(double pos) { return pos >= MaxSdUsbMb + 1 ? NoLimit : ClampSdUsb(pos); }

        public static string Label(int mb) { return mb == NoLimit ? "No limit" : mb.ToString(CultureInfo.InvariantCulture) + " MB"; }

        public static bool IsUsb(ISwitchFs fs) { return fs is RemoteUsbFsV210; }   // MtpFsV210 derives from RemoteUsbFsV210

        // Connection limit in MB for a remote file system (0 = No limit).
        public static int RemoteLimitMb(ISwitchFs fs) { return IsUsb(fs) ? SdUsbMb : WifiMb; }

        public static long ToBytes(int mb) { return mb == NoLimit ? long.MaxValue : mb * MB; }

        public static long RemoteLimitBytes(ISwitchFs fs) { return ToBytes(RemoteLimitMb(fs)); }

        public static long LocalLimitBytes { get { return ToBytes(SdUsbMb); } }

        // Checksum file-count cap: scales with the Wi-Fi limit (4 files at the default 4 MB); none for USB.
        public static int RemoteMaxCrcFiles(ISwitchFs fs)
        {
            if (IsUsb(fs)) return int.MaxValue;
            return Math.Max(4, WifiMb);
        }

        // Largest remote file the streamed reader accepts: at least the old 128 MB Full check ceiling,
        // more when the connection limit is higher, unlimited when the connection has No limit.
        public static long StreamCapBytes(ISwitchFs fs)
        {
            long lim = RemoteLimitBytes(fs);
            return Math.Max(DeepFileMatchV2211.MaxLocalCrcFileBytes, lim);
        }

        public static string LimitText(ISwitchFs fs) { return Label(RemoteLimitMb(fs)); }
    }
}
