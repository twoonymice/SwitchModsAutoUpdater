// v1.4.18: "Open SD Card" button (Switch Mods + Smash Mods pages).
// Opens the Switch SD card root in Windows File Explorer:
//   1. a plugged-in / selected local Switch SD drive (selected SD path, then removable/local drives with atmosphere, bootloader or switch)
//   2. otherwise the Wi-Fi FTP (ftpsrv) connection, via explorer.exe "ftp://..." (never shell-executed, so it never opens a browser)
//   3. otherwise a helpful "no connected Switch detected" message.
// FTP credentials stay in memory only and are never logged, displayed, or written anywhere.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;

namespace SwitchAutoUpdater
{
    public class OpenSdTarget
    {
        public string Kind = "none";          // sd | ftp | none
        public string ExplorerExe = "explorer.exe";
        public string ExplorerArgument = "";  // may contain credentials for FTP — never log or display this
        public string DisplayDescription = ""; // safe to show (no credentials)
        public bool Found { get { return Kind != "none"; } }
    }

    public static class OpenSdCard
    {
        public const string ButtonLabel = "Open SD Card";
        public const string ButtonToolTip = "Open the Switch SD card root in Windows File Explorer — a plugged-in SD card / USB SD drive first, otherwise the Wi-Fi FTP (ftpsrv) connection.";

        public const string NotConnectedTitle = "No connected Switch detected";
        public const string NotConnectedMessage =
            "No connected Switch SD card was detected.\n\nTry one of these:\n" +
            "  •  Plug the Switch's microSD card directly into your PC (card reader).\n" +
            "  •  Connect over USB via Hekate → Tools → USB Tools → SD Card.\n" +
            "  •  Connect over Wi-Fi using ftpsrv — make sure the Switch is on the same Wi-Fi/hotspot and ftpsrv is running, then test/connect in Settings.\n\n" +
            "Then click Open SD Card again.";

        // Test hooks (self-tests never launch Explorer or touch the network).
        public static Func<List<string>> DriveScanHookForTest = null;          // returns candidate drive roots
        public static Func<AppSettings, FtpFs> FtpFinderHookForTest = null;    // returns reachable FTP fs or null
        public static Func<string, string, bool> LaunchHookForTest = null;     // exe, argument -> launched

        public static bool LooksLikeSwitchSdRoot(string root)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return false;
                return Directory.Exists(Path.Combine(root, "atmosphere"))
                    || Directory.Exists(Path.Combine(root, "bootloader"))
                    || Directory.Exists(Path.Combine(root, "switch"));
            }
            catch { return false; }
        }

        static string NormalizeRoot(string p)
        {
            p = (p ?? "").Trim().Trim('"');
            if (p.Length == 0) return "";
            try { p = Path.GetFullPath(p); } catch { }
            if (!p.EndsWith("\\") && !p.EndsWith("/")) p += "\\";
            return p;
        }

        public static List<string> ScanDrives()
        {
            if (DriveScanHookForTest != null) return DriveScanHookForTest();
            var res = new List<string>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady) continue;
                        if (d.DriveType == DriveType.Removable || d.DriveType == DriveType.Fixed)
                            res.Add(d.RootDirectory.FullName);
                    }
                    catch { }
                }
            }
            catch { }
            return res;
        }

        // Local SD drive detection: currently selected SD path first, then drive scan.
        public static string FindLocalSdRoot(AppSettings s, string lastScanLocalRoot)
        {
            if (EmulatorModeV200.On) return EmulatorModeV200.Active.SdRoot;   // v2.0.0
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(lastScanLocalRoot)) candidates.Add(lastScanLocalRoot);
            if (s != null && !string.IsNullOrWhiteSpace(s.SdDrive)) candidates.Add(s.SdDrive);
            foreach (var c in candidates)
                if (LooksLikeSwitchSdRoot(c)) return NormalizeRoot(c);
            foreach (var d in ScanDrives())
                if (LooksLikeSwitchSdRoot(d)) return NormalizeRoot(d);
            return "";
        }

        public static bool IsAnonymousUser(string user)
        {
            string u = (user ?? "").Trim();
            return u.Length == 0 || u.Equals("anonymous", StringComparison.OrdinalIgnoreCase) || u.Equals("anon", StringComparison.OrdinalIgnoreCase);
        }

        // ftp://host:port/ or ftp://user:pass@host:port/ (URI-escaped credentials).
        public static string FormatFtpExplorerUri(string host, int port, string user, string pass)
        {
            string h = (host ?? "").Trim();
            if (port <= 0) port = 5000;
            if (IsAnonymousUser(user))
                return "ftp://" + h + ":" + port + "/";
            string u = Uri.EscapeDataString(user.Trim());
            string p = Uri.EscapeDataString(pass ?? "");
            return "ftp://" + u + ":" + p + "@" + h + ":" + port + "/";
        }

        public static string QuoteLocalPath(string root)
        {
            return "\"" + (root ?? "").Trim('"') + "\"";
        }

        // Pure decision logic given the detected local root and reachable FTP connection (either may be null/empty).
        public static OpenSdTarget BuildOpenSdTarget(string localSdRoot, FtpFs ftp)
        {
            var t = new OpenSdTarget();
            if (!string.IsNullOrEmpty(localSdRoot))
            {
                t.Kind = "sd";
                t.ExplorerArgument = QuoteLocalPath(localSdRoot);
                t.DisplayDescription = "SD card drive " + localSdRoot;
                return t;
            }
            if (ftp != null && !string.IsNullOrEmpty(ftp.Ip))
            {
                var c = ftp.Credential;
                string user = c != null ? c.UserName : "";
                string pass = c != null ? c.Password : "";
                t.Kind = "ftp";
                t.ExplorerArgument = FormatFtpExplorerUri(ftp.Ip, ftp.Port, user, pass);
                t.DisplayDescription = "Wi-Fi FTP (ftpsrv) connection";
                return t;
            }
            return t;
        }

        // Full detection with priority: local SD / USB drive -> Wi-Fi FTP -> none.
        public static OpenSdTarget Detect(AppSettings s, string lastScanLocalRoot, FtpFs activeFtp, List<string> log)
        {
            string local = FindLocalSdRoot(s, lastScanLocalRoot);
            if (local.Length > 0 && EmulatorModeV200.On) { var et = BuildOpenSdTarget(local, null); et.DisplayDescription = EmulatorModeV200.Active.Name + " emulator folder " + local; return et; }   // v2.0.0
            if (local.Length > 0) return BuildOpenSdTarget(local, null);

            FtpFs ftp = null;
            if (activeFtp != null && !string.IsNullOrEmpty(activeFtp.Ip))
            {
                // Reuse the active connection if it still answers.
                try { if (SwitchConnector.TcpOpen(activeFtp.Ip, activeFtp.Port, 1200)) ftp = activeFtp; } catch { }
            }
            if (ftp == null)
            {
                try
                {
                    if (FtpFinderHookForTest != null) ftp = FtpFinderHookForTest(s);
                    else ftp = SwitchConnector.FindFtp(s ?? AppSettings.Load(), log ?? new List<string>());
                }
                catch { ftp = null; }
            }
            return BuildOpenSdTarget(null, ftp);
        }

        // Always launches explorer.exe explicitly with UseShellExecute = false.
        public static bool Launch(OpenSdTarget t)
        {
            if (t == null || !t.Found) return false;
            if (LaunchHookForTest != null) return LaunchHookForTest(t.ExplorerExe, t.ExplorerArgument);
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", t.ExplorerArgument) { UseShellExecute = false });
                return true;
            }
            catch { return false; }
        }
    }
}
