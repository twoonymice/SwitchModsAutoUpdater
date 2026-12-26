// v1.7.61: ONE shared archive extractor for every install path (Popular Mods, install
// from link/file, drag-drop, Push Updates staging, loadout, replace-mod, kits, firmware,
// payloads, source-link members, self-update).
// .zip native (zip-slip guarded). .7z/.rar/.tar family: Windows tar.exe (libarchive)
// -> embedded SharpCompress (v1.7.71, offline, no installs/downloads)
// -> installed 7-Zip if present. No "install 7-Zip" dead end anywhere.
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
            // 2. Embedded SharpCompress (v1.7.71): pure C#, in the exe, fully
            // offline — RAR4/5, 7z, tar, gz, bz2, xz with no installs/downloads.
            string scErr;
            if (EmbeddedSharpCompressV1771.TryExtract(archivePath, destDir, out scErr)
                && Directory.GetFileSystemEntries(destDir).Length > 0) return true;
            if (scErr.Length > 0) lastErr = scErr;
            // 3. Installed 7-Zip if the user already has it (never required).
            string installed7 = Find7Zip();
            if (installed7.Length > 0)
            {
                lastErr = Run(installed7, "x -y -p\"\" \"-o" + destDir + "\" \"" + archivePath + "\"");
                if (lastErr.Length == 0 && Directory.GetFileSystemEntries(destDir).Length > 0) return true;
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

    }
}
