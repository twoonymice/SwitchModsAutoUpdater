// v1.7.61: ONE shared archive extractor for every install path (Popular Mods, install
// from link/file, drag-drop, Push Updates staging, loadout, replace-mod).
// .zip native (zip-slip guarded). .7z/.rar/.tar family: Windows tar.exe (libarchive)
// -> installed 7-Zip -> downloaded standalone 7zr.exe (cached, .7z/.xz/.bz2/.gz/.tar).
// No "install 7-Zip" dead end. Format detected by magic bytes, extension as fallback.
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
            // 2. Installed 7-Zip.
            string seven = Find7Zip();
            if (seven.Length > 0)
            {
                lastErr = Run(seven, "x -y \"-o" + destDir + "\" \"" + archivePath + "\"");
                if (lastErr.Length == 0) return true;
            }
            // 3. Downloaded standalone 7zr (cached) — handles 7z/xz/bz2/gz/tar, not rar.
            if (fmt != "rar")
            {
                string zr = "";
                try { zr = Ensure7zr(); } catch (Exception ex) { lastErr = "could not download the 7z helper: " + ex.Message; }
                if (zr.Length > 0)
                {
                    lastErr = Run(zr, "x -y \"-o" + destDir + "\" \"" + archivePath + "\"");
                    if (lastErr.Length == 0) return true;
                }
            }
            error = "Could not extract " + Path.GetFileName(archivePath) + " (." + fmt + ")"
                + (lastErr.Length > 0 ? ": " + lastErr : ".")
                + (fmt == "rar" ? " RAR extraction needs Windows tar or 7-Zip; if this keeps failing, pick a .zip/.7z download from the mod page." : " The archive may be corrupt or password-protected.");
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
                    p.OutputDataReceived += delegate { };
                    p.BeginOutputReadLine();
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(180000);
                    if (!p.HasExited) { try { p.Kill(); } catch { } return "extraction timed out"; }
                    return p.ExitCode == 0 ? "" : (err.Trim().Length > 0 ? err.Trim() : "exit " + p.ExitCode);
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
