// v2.2.3 (Eric): sound editing over Wi-Fi FTP. The Switch mods are mirrored into a local folder in the app
// folder, edited there with the existing code, and each change is uploaded only after an in-app confirmation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class FtpSoundEditV223
    {
        public static FtpFs FsOverrideForTest;          // tests: fake FTP
        public static IPushTarget TargetOverrideForTest;
        public static string MirrorOverrideForTest;
        public static Func<string, bool> ConfirmUploadForTest;
        public static string LastError = "";

        static string mirrorRoot;
        static FtpFs ftp;
        static IPushTarget target;

        public static string MirrorRoot
        {
            get { return MirrorOverrideForTest ?? Path.Combine(Program.BaseDir ?? Path.GetTempPath(), "ftp_sounds_mirror"); }
        }

        public static bool IsMirrorPath(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || mirrorRoot == null) return false;
                string m = Path.GetFullPath(mirrorRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                return Path.GetFullPath(path).StartsWith(m, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static bool FtpAvailable()
        {
            if (FsOverrideForTest != null) return true;
            var fs = SwitchScanner.CachedSourceV221 as FtpFs;
            return fs != null && SwitchScanner.CachedKindV221 == "ftp";
        }

        static string RemoteRel(string localPath)
        {
            string m = Path.GetFullPath(mirrorRoot).TrimEnd('\\', '/');
            string p = Path.GetFullPath(localPath);
            return p.Substring(m.Length).TrimStart('\\', '/').Replace('\\', '/');
        }

        static bool Skip(string name)
        {
            string n = name.ToLowerInvariant();
            return n.EndsWith(".bak") || n.EndsWith(".tmp221");
        }

        static void DownloadDir(string rel, string local, int depth)
        {
            if (depth > 24) return;
            Directory.CreateDirectory(local);
            string err;
            var list = ftp.ListCheckedV221(rel, out err);
            if (err != null && err.Length > 0) throw new IOException(err);
            foreach (var e in list ?? new List<FsEntry>())
            {
                if (e.Name == "." || e.Name == ".." || Skip(e.Name)) continue;
                string r = rel + "/" + e.Name;
                string l = Path.Combine(local, e.Name);
                if (e.IsDir) DownloadDir(r, l, depth + 1);
                else if (!target.Get(r, l)) throw new IOException("Could not download " + r + ".");
            }
        }

        // Mirrors ultimate/mods and ultimate/disabled_mods. Returns the mirror root, or "" with LastError.
        public static string PrepareMirror()
        {
            LastError = "";
            try
            {
                if (FsOverrideForTest != null) { ftp = FsOverrideForTest; target = TargetOverrideForTest; }
                else
                {
                    ftp = SwitchScanner.CachedSourceV221 as FtpFs;
                    if (ftp == null) { LastError = "The Switch is not connected over Wi-Fi FTP."; return ""; }
                    target = PushEngine.Wrap(ftp, ftp.Credential);
                }
                mirrorRoot = MirrorRoot;
                if (Directory.Exists(mirrorRoot)) Directory.Delete(mirrorRoot, true);
                foreach (string sub in new[] { "mods", "disabled_mods" })
                {
                    string rel = "ultimate/" + sub;
                    if (ftp.Exists(rel)) DownloadDir(rel, Path.Combine(mirrorRoot, "ultimate", sub), 0);
                }
                Directory.CreateDirectory(Path.Combine(mirrorRoot, "ultimate", "mods"));
                return mirrorRoot;
            }
            catch (Exception ex)
            {
                LastError = "Could not read the mods over Wi-Fi FTP: " + Clean(ex.Message);
                return "";
            }
        }

        static string Clean(string m)
        {
            if (string.IsNullOrEmpty(m)) return "connection error";
            // never surface credentials
            int at = m.IndexOf('@');
            if (m.Contains("://") && at > 0) return "connection error";
            return m;
        }

        static Dictionary<string, long> LocalFiles(string dir)
        {
            var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(dir)) return d;
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                if (!Skip(Path.GetFileName(f))) d[f] = new FileInfo(f).Length;
            return d;
        }

        public static Dictionary<string, byte[]> Snapshot(string modDir)
        {
            var d = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (!IsMirrorPath(modDir) || !Directory.Exists(modDir)) return d;
            foreach (string f in Directory.GetFiles(modDir, "*", SearchOption.AllDirectories)) d[f] = File.ReadAllBytes(f);
            return d;
        }

        static void RestoreSnapshot(string modDir, Dictionary<string, byte[]> snap)
        {
            try
            {
                foreach (string f in Directory.GetFiles(modDir, "*", SearchOption.AllDirectories)) if (!snap.ContainsKey(f)) File.Delete(f);
                foreach (var kv in snap) { Directory.CreateDirectory(Path.GetDirectoryName(kv.Key)); File.WriteAllBytes(kv.Key, kv.Value); }
            }
            catch { }
        }

        static List<string> RemoteFiles(string rel, List<string> outp, int depth)
        {
            if (depth > 24) return outp;
            foreach (var e in target.List(rel) ?? new List<FsEntry>())
            {
                if (e.Name == "." || e.Name == "..") continue;
                if (e.IsDir) RemoteFiles(rel + "/" + e.Name, outp, depth + 1);
                else outp.Add(rel + "/" + e.Name);
            }
            return outp;
        }

        static bool SameContent(string local, string remote)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_ftpcmp_" + Guid.NewGuid().ToString("N"));
            try
            {
                if (!target.Get(remote, tmp)) return false;
                byte[] a = File.ReadAllBytes(local), b = File.ReadAllBytes(tmp);
                return a.Length == b.Length && a.SequenceEqual(b);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        // After a local edit in the mirror: confirm, back up originals, upload changes. Returns "" or a message.
        // cancelled = true when the user declined (the local edit is undone).
        public static string SyncAfterEdit(string modDir, Dictionary<string, byte[]> before, Func<string, bool> confirm, out bool cancelled)
        {
            cancelled = false;
            if (!IsMirrorPath(modDir)) return "";
            try
            {
                var after = Snapshot(modDir);
                var changed = after.Keys.Where(f => !before.ContainsKey(f) || !before[f].SequenceEqual(after[f])).ToList();
                var removed = before.Keys.Where(f => !after.ContainsKey(f)).ToList();
                if (changed.Count == 0 && removed.Count == 0) return "";
                bool ok = confirm != null ? confirm("Upload changed file to Switch?") : true;
                if (!ok)
                {
                    cancelled = true;
                    RestoreSnapshot(modDir, before);
                    return "Upload cancelled. Nothing was changed on the Switch.";
                }
                string modName = Path.GetFileName(modDir.TrimEnd('\\', '/'));
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string localBk = Path.Combine(SoundEditV221.BackupRoot, "ftp", modName, stamp);
                string remoteBk = "ultimate/autoupdater/sound_backups/" + modName + "/" + stamp;
                // back up originals first (local copy in the app folder, plus a remote .bak outside the mods folder)
                foreach (string f in before.Keys.Where(f => removed.Contains(f) || changed.Contains(f)))
                {
                    string rel = f.Substring(modDir.Length).TrimStart('\\', '/');
                    string dst = Path.Combine(localBk, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.WriteAllBytes(dst, before[f]);
                    try
                    {
                        target.MakeDir(remoteBk + "/" + Path.GetDirectoryName(rel).Replace('\\', '/'));
                        target.Put((remoteBk + "/" + rel.Replace('\\', '/')) + ".bak", dst);
                    }
                    catch { }
                }
                foreach (string f in changed)
                {
                    string rel = RemoteRel(f);
                    int slash = rel.LastIndexOf('/');
                    if (slash > 0) target.MakeDir(rel.Substring(0, slash));
                    target.Put(rel, f);
                    if (target.Size(rel) != new FileInfo(f).Length) throw new IOException("Size check failed for " + rel + ".");
                }
                foreach (string f in removed)
                {
                    string rel = RemoteRel(f);
                    if (target.Exists(rel)) target.DeleteFile(rel);
                }
                return "";
            }
            catch (Exception ex)
            {
                return "Could not upload the change over Wi-Fi FTP: " + Clean(ex.Message) + " The original is backed up in the app folder.";
            }
        }
    }
}
