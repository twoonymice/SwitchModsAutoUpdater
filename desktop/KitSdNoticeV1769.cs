// v1.7.69: kit menus (Starter Essentials + Smasher Essentials) warn when a detected
// local SD card is not the app's current connection SD card.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class KitSdNoticeV1769
    {
        // "E:\", "e:/", "E:" and "E:\." all normalize to "E:\".
        public static string NormalizeRoot(string root)
        {
            string r = (root ?? "").Trim().Replace('/', '\\');
            while (r.EndsWith("\\.", StringComparison.Ordinal)) r = r.Substring(0, r.Length - 2);
            r = r.TrimEnd('\\');
            if (r.Length == 0) return "";
            if (r.EndsWith(":", StringComparison.Ordinal)) return r.ToUpperInvariant() + "\\";
            return r;
        }

        public static bool SameRoot(string a, string b)
        {
            string na = NormalizeRoot(a), nb = NormalizeRoot(b);
            return na.Length > 0 && string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
        }

        static string JoinRoots(List<string> roots)
        {
            return string.Join(", ", roots.Select(NormalizeRoot).ToArray());
        }

        // connKind: "sd" | "ftp" | "" (no app connection). detectedRoots: local SD
        // candidate roots found mounted on this PC. Returns "" when there is nothing
        // to warn about (no detected card, or the only detected card IS the connection).
        public static string Evaluate(string connKind, string connRoot, string connDescribe, IEnumerable<string> detectedRoots)
        {
            var detected = new List<string>();
            foreach (var r in detectedRoots ?? new string[0])
            {
                string n = NormalizeRoot(r);
                if (n.Length > 0 && !detected.Any(d => SameRoot(d, n))) detected.Add(n);
            }
            if (detected.Count == 0) return "";
            string kind = (connKind ?? "").Trim().ToLowerInvariant();
            if (kind == "sd")
            {
                var others = detected.Where(d => !SameRoot(d, connRoot)).ToList();
                if (others.Count == 0) return "";
                return "⚠ The app's current connection SD card is " + NormalizeRoot(connRoot) +
                    ". Other detected SD card(s) " + JoinRoots(others) +
                    " are NOT the current connection — this kit installs to " + NormalizeRoot(connRoot) +
                    ", not to " + JoinRoots(others) + ".";
            }
            if (UsbConnectionsV210.IsUsbKind(kind))   // v2.1.0
                return "⚠ The app is connected over " + (string.IsNullOrEmpty(connDescribe) ? "USB" : connDescribe) + ". This kit installs to the SD card inside that Switch, not to " + JoinRoots(detected) + ".";
            if (kind == "ftp")
            {
                string where = string.IsNullOrEmpty(connDescribe) ? "Wi-Fi FTP" : connDescribe;
                return "⚠ The app is connected over " + where +
                    ", which reaches the SD card inside that Switch. Detected local SD card(s) " + JoinRoots(detected) +
                    " are NOT that connection and can't be confirmed as the same card. This kit installs over Wi-Fi " +
                    "(or to a local output folder) — it will not write to " + JoinRoots(detected) + ".";
            }
            return "⚠ Detected SD card(s) " + JoinRoots(detected) +
                " are NOT the app's current connection — the main window has no Switch connected. " +
                "This kit will install to the detected card (" + JoinRoots(detected) +
                "), not to a Switch connected in the main window. Double-check this is the card you want.";
        }
    }
}
