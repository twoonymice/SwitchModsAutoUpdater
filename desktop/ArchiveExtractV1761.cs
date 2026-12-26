// v1.7.61: ONE shared archive extractor for every install path (Popular Mods, install
// from link/file, drag-drop, Push Updates staging, loadout, replace-mod, kits, firmware,
// payloads, source-link members, self-update).
// .zip native (zip-slip guarded). .7z/.rar/.tar family: Windows tar.exe (libarchive)
// -> installed 7-Zip -> downloaded PORTABLE full 7-Zip (official MSI, administratively
// extracted to the tools cache; 7z.exe+7z.dll, so RAR works) -> downloaded 7zr.exe
// (non-RAR only; 7zr/7za cannot unpack RAR). No "install 7-Zip" dead end anywhere.
// Format detected by magic bytes, extension as fallback.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;

namespace SwitchAutoUpdater
{
    public static class ArchiveExtractV1761
    {
        public static string DetectFormat(string path)
        {
            try
            {
                using (var f = File.OpenRead(path))
                {
                    var b = new byte[8];
                    int n = f.Read(b, 0, 8);
                    if (n >= 4 && b[0] == 'P' && b[1] == 'K' && b[2] == 3 && b[3] == 4) return "zip";
                    if (n >= 6 && b[0] == 0x37 && b[1] == 0x7A && b[2] == 0xBC && b[3] == 0xAF && b[4] == 0x27 && b[5] == 0x1C) return "7z";
                    if (n >= 7 && b[0] == 'R' && b[1] == 'a' && b[2] == 'r' && b[3] == '!' && b[4] == 0x1A && b[5] == 0x07) return "rar";
                    if (n >= 3 && b[0] == 0x1F && b[1] == 0x8B) return "gz";
                    if (n >= 6 && b[0] == 0xFD && b[1] == '7' && b[2] == 'z' && b[3] == 'X' && b[4] == 'Z') return "xz";
                }
            }
            catch { }
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant().TrimStart('.');
            if (ext == "zip" || ext == "7z" || ext == "rar" || ext == "tar" || ext == "gz" || ext == "xz" || ext == "bz2") return ext;
            if (ext == "tgz") return "gz";
            return ext;
        }

        public static bool IsSupportedArchive(string path)
        {
            string f = DetectFormat(path);
            return f == "zip" || f == "7z" || f == "rar" || f == "tar" || f == "gz" || f == "xz" || f == "bz2";
        }

        public static bool TryExtract(string archivePath, string destDir, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
            {
                error = "Archive file was not found on disk.";
                return false;
            }
            Directory.CreateDirectory(destDir);
            string fmt = DetectFormat(archivePath);
            if (fmt == "zip") return ExtractZipSafe(archivePath, destDir, out error);
            if (fmt != "7z" && fmt != "rar" && fmt != "tar" && fmt != "gz" && fmt != "xz" && fmt != "bz2")
            {
                error = "Unsupported archive format: ." + fmt + ". Please use a .zip, .7z, or .rar archive.";
                return false;
            }
            string lastErr = "";
            // 1. Windows tar.exe (libarchive: rar, tar family, some 7z — lacks LZMA).
            string tarExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");
            if (File.Exists(tarExe))
            {
                lastErr = Run(tarExe, "-xf \"" + archivePath + "\" -C \"" + destDir + "\"");
                if (lastErr.Length == 0 && Directory.GetFileSystemEntries(destDir).Length > 0) return true;
            }
            // 2. Installed 7-Zip, then 3. portable full 7-Zip downloaded to the tools
            // cache (v1.7.70: this is what makes RAR work with no 7-Zip installed —
            // the old chain skipped the download for .rar and dead-ended).
            string installed7 = Find7Zip();
            foreach (string seven in new[] { installed7, installed7.Length > 0 ? "" : EnsurePortable7ZipV1770() })
            {
                if (string.IsNullOrEmpty(seven)) continue;
                // -p"" = empty password: fail fast instead of hanging on a prompt.
                lastErr = Run(seven, "x -y -p\"\" \"-o" + destDir + "\" \"" + archivePath + "\"");
                if (lastErr.Length == 0 && Directory.GetFileSystemEntries(destDir).Length > 0) return true;
            }
            // 4. Downloaded standalone 7zr (cached) — 7z/xz/bz2/gz/tar only, not rar.
            if (fmt != "rar")
            {
                string zr = "";
                try { zr = Ensure7zr(); } catch (Exception ex) { lastErr = "could not download the 7z helper: " + ex.Message; }
                if (zr.Length > 0)
                {
                    lastErr = Run(zr, "x -y -p\"\" \"-o" + destDir + "\" \"" + archivePath + "\"");
                    if (lastErr.Length == 0 && Directory.GetFileSystemEntries(destDir).Length > 0) return true;
                }
            }
            error = "Could not extract " + Path.GetFileName(archivePath) + " (." + fmt + ")"
                + (lastErr.Length > 0 ? ": " + lastErr : ".")
                + " The archive may be corrupt or password-protected.";
            return false;
        }

        static bool ExtractZipSafe(string archivePath, string destDir, out string error)
        {
            error = "";
            try
            {
                string fullDest = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                using (var za = ZipFile.OpenRead(archivePath))
                {
                    foreach (var entry in za.Entries)
                    {
                        string rel = (entry.FullName ?? "").Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                        if (rel.Length == 0) continue;
                        string target = Path.GetFullPath(Path.Combine(destDir, rel));
                        if (!target.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase)) continue;
                        if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                            Directory.CreateDirectory(target);
                        else
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            entry.ExtractToFile(target, true);
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "Failed to extract .zip archive: " + ex.Message;
                return false;
            }
        }

        static string Run(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    var errBuf = new System.Text.StringBuilder();
                    p.OutputDataReceived += delegate { };
                    p.ErrorDataReceived += delegate(object snd, DataReceivedEventArgs e) { if (e.Data != null) lock (errBuf) errBuf.AppendLine(e.Data); };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(180000)) { try { p.Kill(); } catch { } return "extraction timed out"; }
                    p.WaitForExit();   // flush async readers
                    string err;
                    lock (errBuf) err = errBuf.ToString().Trim();
                    if (err.Length > 600) err = err.Substring(err.Length - 600);
                    return p.ExitCode == 0 ? "" : (err.Length > 0 ? err : "exit " + p.ExitCode);
                }
            }
            catch (Exception ex) { return ex.Message; }
        }

        static string Find7Zip()
        {
            foreach (var c in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe"),
            }) if (File.Exists(c)) return c;
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                string full = Path.Combine(dir.Trim(), "7z.exe");
                if (File.Exists(full)) return full;
            }
            return "";
        }

        public static string ToolsDirV1770()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater", "tools");
        }

        // Official full 7-Zip MSI packages (7z.exe + 7z.dll unpack RAR; the standalone
        // 7zr/7za cannot). Pinned versions, newest first; arch follows the OS.
        public static string[] Portable7ZipUrlsV1770()
        {
            string arch = Environment.Is64BitOperatingSystem ? "-x64" : "";
            return new[]
            {
                "https://www.7-zip.org/a/7z2501" + arch + ".msi",
                "https://www.7-zip.org/a/7z2409" + arch + ".msi",
            };
        }

        static string FindPortable7Zip(string root)
        {
            try
            {
                if (!Directory.Exists(root)) return "";
                foreach (string exe in Directory.GetFiles(root, "7z.exe", SearchOption.AllDirectories))
                    if (File.Exists(Path.Combine(Path.GetDirectoryName(exe), "7z.dll"))) return exe;
            }
            catch { }
            return "";
        }

        // Downloads the official 7-Zip MSI once and extracts it (msiexec administrative
        // install — no admin rights, nothing installed system-wide) into the tools
        // cache. Returns the cached 7z.exe path, or "" if the download/extract failed.
        public static string EnsurePortable7ZipV1770()
        {
            try
            {
                string root = Path.Combine(ToolsDirV1770(), "7zip-portable");
                string cached = FindPortable7Zip(root);
                if (cached.Length > 0) return cached;
                Directory.CreateDirectory(root);
                string msi = Path.Combine(ToolsDirV1770(), "7zip-portable.msi");
                bool got = false;
                foreach (string url in Portable7ZipUrlsV1770())
                {
                    try { DownloadTo(url, msi); got = File.Exists(msi) && new FileInfo(msi).Length > 500000; }
                    catch { got = false; }
                    if (got) break;
                }
                if (!got) return "";
                string msiexec = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe");
                string err = Run(msiexec, "/a \"" + msi + "\" /qn TARGETDIR=\"" + root + "\"");
                try { File.Delete(msi); } catch { }
                if (err.Length > 0) return "";
                return FindPortable7Zip(root);
            }
            catch { return ""; }
        }

        static void DownloadTo(string url, string dest)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 180000;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var f = File.Create(dest))
                s.CopyTo(f);
        }

        static string Ensure7zr()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater", "tools");
            string exe = Path.Combine(dir, "7zr.exe");
            if (File.Exists(exe) && new FileInfo(exe).Length > 100000) return exe;
            Directory.CreateDirectory(dir);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create("https://www.7-zip.org/a/7zr.exe");
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var f = File.Create(exe))
                s.CopyTo(f);
            return File.Exists(exe) && new FileInfo(exe).Length > 100000 ? exe : "";
        }
    }
}
