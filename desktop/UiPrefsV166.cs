// v1.6.6: Persisted Appearance & QoL preferences stored inside ui_prefs.json without clobbering existing keys.
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class UiPrefsV166
    {
        public static string OverridePathForTest;
        static string Path_() { return OverridePathForTest ?? Path.Combine(Program.BaseDir ?? ".", "ui_prefs.json"); }

        public static string StartupPage
        {
            get { return ReadString("startup_page", "switch"); }
            set { WriteString("startup_page", string.IsNullOrEmpty(value) ? "switch" : value); }
        }

        public static string LastPage
        {
            get { return ReadString("last_page", "switch"); }
            set { WriteString("last_page", value == "smash" ? "smash" : "switch"); }
        }

        public static bool BackgroundPreloadEnabled
        {
            get { return ReadBool("background_preload_enabled", true); }
            set { WriteBool("background_preload_enabled", value); }
        }

        public static double BgArtworkOpacity
        {
            get
            {
                double v = ReadDouble("bg_artwork_opacity", 0.30);
                if (v < 0.05) v = 0.05;
                if (v > 0.85) v = 0.85;
                return v;
            }
            set
            {
                double v = value < 0.05 ? 0.05 : value > 0.85 ? 0.85 : value;
                WriteDouble("bg_artwork_opacity", v);
            }
        }

        public static bool CompactRowDensity
        {
            get { return ReadBool("compact_mode", false); }
            set { WriteBool("compact_mode", value); }
        }

        // v2.1.4: Utilities section minimized (false / expanded by default on first launch).
        public static bool UtilitiesMinimizedV214
        {
            get { return ReadBool("utilities_minimized", false); }
            set { WriteBool("utilities_minimized", value); }
        }

        // v2.1.6: Switch Album / Replays view. Gallery by default on first launch; remembers the last choice.
        public static bool AlbumGalleryViewV216
        {
            get { return ReadBool("album_gallery_view", true); }
            set { WriteBool("album_gallery_view", value); }
        }

        // v2.1.6: Smash Stage Mod Manager view (Gallery by default).
        public static bool StageGalleryViewV216
        {
            get { return ReadBool("stage_manager_gallery_view", true); }
            set { WriteBool("stage_manager_gallery_view", value); }
        }

        // v2.1.6: Smash Music Tracks view (Gallery by default).
        public static bool MusicGalleryViewV216
        {
            get { return ReadBool("music_tracks_gallery_view", true); }
            set { WriteBool("music_tracks_gallery_view", value); }
        }

        // v1.7.80: main-list gallery view toggle.
        public static bool GalleryViewV1780
        {
            get { return ReadBool("gallery_view", false); }
            set { WriteBool("gallery_view", value); }
        }

        // v1.7.97: Details toggle next to Gallery for the regular list
        // view (Update Type / safety / Conflicts / Compatibility columns).
        // ON by default so existing users keep the columns they have.
        public static bool ListDetailsV1797
        {
            get { return ReadBool("list_details", true); }
            set { WriteBool("list_details", value); }
        }

        // v1.7.111 (Eric): default to Gallery view on first launch;
        // afterwards remember the last used List View (Gallery /
        // Details / neither = plain list). First launch = neither
        // view key has ever been saved. A lone saved key keeps its
        // old meaning (gallery off -> Details columns on; details
        // saved -> gallery off). Both saved: as saved, Gallery wins
        // if both are somehow on (exclusive toggles).
        public static bool HasBoolPrefV17111(string key)
        {
            try { return Regex.IsMatch(ReadRaw(), "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase); }
            catch { return false; }
        }
        public static string InitialListViewV17111()
        {
            bool hasGallery = HasBoolPrefV17111("gallery_view");
            bool hasDetails = HasBoolPrefV17111("list_details");
            if (!hasGallery && !hasDetails) return "gallery";   // first launch
            if (hasGallery && GalleryViewV1780) return "gallery";
            if (hasDetails) return ListDetailsV1797 ? "details" : "plain";
            return "details";   // only gallery_view=false saved (pre-Details-toggle users)
        }

        // v1.7.82: auto-update on start; ON by default for everyone
        // (including existing users) until they untick it next to Update App.
        public static bool AutoUpdateOnStartV1782
        {
            get { return ReadBool("auto_update_on_start", true); }
            set { WriteBool("auto_update_on_start", value); }
        }

        // v1.7.92: auto-update loop guard - last tag we attempted to swap to + when (UTC ISO).
        public static string AutoUpdateAttemptTagV1792
        {
            get { return ReadString("auto_update_attempt_tag", ""); }
            set { WriteString("auto_update_attempt_tag", value ?? ""); }
        }
        public static string AutoUpdateAttemptUtcV1792
        {
            get { return ReadString("auto_update_attempt_utc", ""); }
            set { WriteString("auto_update_attempt_utc", value ?? ""); }
        }

        public static bool AutoCheckAppUpdates
        {
            get { return ReadBool("auto_check_app_updates", true); }
            set { WriteBool("auto_check_app_updates", value); }
        }

        public static bool RememberWindowBounds
        {
            get { return ReadBool("remember_window_bounds", true); }
            set { WriteBool("remember_window_bounds", value); }
        }

        // v2.2.15 (Eric): shrink maximized/tall windows when an auto-hidden Windows taskbar pops up.
        public static bool AutoHideTaskbarRoomV2215
        {
            get { return ReadBool("auto_hide_taskbar_room", true); }
            set { WriteBool("auto_hide_taskbar_room", value); }
        }

        public static double SavedWindowWidth { get { return ReadDouble("window_width", 0); } set { WriteDouble("window_width", value); } }
        public static double SavedWindowHeight { get { return ReadDouble("window_height", 0); } set { WriteDouble("window_height", value); } }
        public static double SavedWindowLeft { get { return ReadDouble("window_left", double.NaN); } set { WriteDouble("window_left", value); } }
        public static double SavedWindowTop { get { return ReadDouble("window_top", double.NaN); } set { WriteDouble("window_top", value); } }

        // v1.6.9: last fighter selected in the Fighter Slots (c00-c07+) dropdown; empty = none saved (first fighter).
        public static string LastFighterSlotsFighterV169 { get { return ReadString("last_fighter_slots_fighter", ""); } set { WriteString("last_fighter_slots_fighter", value ?? ""); } }

        // v2.1.21: shared media player volume (-1 = never set) and mute state.
        public static double MediaVolumeV2121 { get { return ReadDouble("media_volume", -1); } set { WriteDouble("media_volume", value); } }
        public static bool MediaMutedV2121 { get { return ReadBool("media_muted", false); } set { WriteBool("media_muted", value); } }

        // v2.1.25: shared remembered bulk Link Sources confidence threshold (percent) and last bulk-link undo marker.
        public static double BulkLinkThresholdV2125 { get { return ReadDouble("bulk_link_threshold", 85); } set { WriteDouble("bulk_link_threshold", value); } }

        // v2.2.13: Deep Scan file size limits (MB). SD card / USB default 100 (0 = No limit); Wi-Fi default 4.
        public static double DeepScanSdUsbLimitMbV2213 { get { return ReadDouble("deep_scan_sd_usb_limit_mb", 100); } set { WriteDouble("deep_scan_sd_usb_limit_mb", value); } }
        public static double DeepScanWifiLimitMbV2213 { get { return ReadDouble("deep_scan_wifi_limit_mb", 4); } set { WriteDouble("deep_scan_wifi_limit_mb", value); } }

        // v2.2.17: historical scan rates for the ETA estimator.
        public static double ReadNumberV2217(string key, double def) { return ReadDouble(key, def); }
        public static void WriteNumberV2217(string key, double value) { UpsertToken(key, value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)); }

        static readonly object prefGateV181 = new object();
        static string cachedPathV181 = null;
        static string cachedRawV181 = null;

        static string ReadRaw()
        {
            try
            {
                string p = Path_();
                lock (prefGateV181)
                {
                    if (OverridePathForTest == null && cachedPathV181 == p && cachedRawV181 != null)
                        return cachedRawV181;
                }
                string raw = File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : "{}";
                lock (prefGateV181)
                {
                    cachedPathV181 = p;
                    cachedRawV181 = raw;
                }
                return raw;
            }
            catch { return "{}"; }
        }

        static string ReadString(string key, string def)
        {
            try
            {
                string raw = ReadRaw();
                var m = Regex.Match(raw, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                return m.Success ? Regex.Unescape(m.Groups[1].Value) : def;
            }
            catch { return def; }
        }

        public static bool ReadBoolPublicV2223(string key, bool def) { return ReadBool(key, def); }
        public static void WriteBoolPublicV2223(string key, bool val) { WriteBool(key, val); }

        static bool ReadBool(string key, bool def)
        {
            try
            {
                string raw = ReadRaw();
                var m = Regex.Match(raw, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                return m.Success ? m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase) : def;
            }
            catch { return def; }
        }

        static double ReadDouble(string key, double def)
        {
            try
            {
                string raw = ReadRaw();
                var m = Regex.Match(raw, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?)");
                double v;
                return m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : def;
            }
            catch { return def; }
        }

        static void UpsertToken(string key, string jsonValue)
        {
            try
            {
                string p = Path_();
                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string updated;
                lock (prefGateV181)
                {
                    string raw = (OverridePathForTest == null && cachedPathV181 == p && cachedRawV181 != null)
                        ? cachedRawV181
                        : (File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : "{}");
                    if (string.IsNullOrWhiteSpace(raw) || !raw.TrimStart().StartsWith("{")) raw = "{}";
                    var rx = new Regex("\"" + Regex.Escape(key) + "\"\\s*:\\s*(?:\"((?:[^\"\\\\]|\\\\.)*)\"|true|false|-?\\d+(?:\\.\\d+)?)", RegexOptions.IgnoreCase);
                    string pair = "\"" + key + "\": " + jsonValue;
                    if (rx.IsMatch(raw))
                    {
                        updated = rx.Replace(raw, pair, 1);
                    }
                    else
                    {
                        int close = raw.LastIndexOf('}');
                        if (close < 0) updated = "{\n  " + pair + "\n}\n";
                        else
                        {
                            string before = raw.Substring(0, close).TrimEnd();
                            bool empty = before.EndsWith("{");
                            updated = before + (empty ? "\n  " : ",\n  ") + pair + "\n}\n";
                        }
                    }
                    cachedPathV181 = p;
                    cachedRawV181 = updated;
                }
                if (OverridePathForTest != null)
                {
                    File.WriteAllText(p, updated, new UTF8Encoding(false));
                }
                else
                {
                    string pCopy = p, uCopy = updated;
                    System.Threading.Tasks.Task.Factory.StartNew(() =>
                    {
                        lock (prefGateV181)
                        {
                            try { File.WriteAllText(pCopy, uCopy, new UTF8Encoding(false)); } catch { }
                        }
                    });
                }
            }
            catch { }
        }

        static void WriteString(string key, string val)
        {
            string esc = (val ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
            UpsertToken(key, "\"" + esc + "\"");
        }

        static void WriteBool(string key, bool val) { UpsertToken(key, val ? "true" : "false"); }

        static void WriteDouble(string key, double val)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return;
            UpsertToken(key, val.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
