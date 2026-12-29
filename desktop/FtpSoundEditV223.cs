// v2.2.3 (Eric): sound editing over Wi-Fi FTP. The Switch mods are mirrored into a local folder in the app
// folder, edited there with the existing code, and each change is uploaded only after an in-app confirmation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static partial class FtpSoundEditV223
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
            return n.EndsWith(".bak") || n.EndsWith(".tmp221") || n.EndsWith(".thumb225");
        }

        // v2.2.4: remote listing per file: "size|mtime ticks". Used to reuse or invalidate the per-mod cache.
        static readonly Dictionary<string, string> remoteStamp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> cachedStamp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> fetched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static int DownloadsForTest;

        static string StampFile { get { return Path.Combine(mirrorRoot ?? MirrorRoot, ".cache_stamps_v224.txt"); } }

        static void LoadStamps()
        {
            cachedStamp.Clear();
            try
            {
                if (!File.Exists(StampFile)) return;
                foreach (string l in File.ReadAllLines(StampFile))
                {
                    int i = l.IndexOf('\t');
                    if (i > 0) cachedStamp[l.Substring(0, i)] = l.Substring(i + 1);
                }
            }
            catch { }
        }

        static void SaveStamps()
        {
            try { File.WriteAllLines(StampFile, cachedStamp.Select(kv => kv.Key + "\t" + kv.Value).ToArray()); } catch { }
        }

        static string Stamp(FsEntry e) { return e.Size + "|" + e.Modified.Ticks; }

        // Listing only: creates folders and empty placeholder files. No file is downloaded.
        static void ListDir(string rel, string local, int depth)
        {
            if (depth > 24) return;
            Directory.CreateDirectory(local);
            string err;
            var list = ftp.ListCheckedV221(rel, out err);
            if (err != null && err.Length > 0) throw new IOException(err);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in list ?? new List<FsEntry>())
            {
                if (e.Name == "." || e.Name == ".." || Skip(e.Name)) continue;
                seen.Add(e.Name);
                string r = rel + "/" + e.Name;
                string l = Path.Combine(local, e.Name);
                if (e.IsDir) { ListDir(r, l, depth + 1); continue; }
                remoteStamp[r] = Stamp(e);
                string have;
                bool cached = File.Exists(l) && fetched.Contains(r) && cachedStamp.TryGetValue(r, out have) && have == Stamp(e)
                    && new FileInfo(l).Length == e.Size;
                if (cached) continue;
                if (File.Exists(l)) File.Delete(l);
                fetched.Remove(r);
                File.WriteAllBytes(l, new byte[0]);   // placeholder: listed, not downloaded
                try { File.SetLastWriteTimeUtc(l, new DateTime(2000, 1, 1)); } catch { }
            }
            // remove local entries that no longer exist remotely
            foreach (string l in Directory.GetFileSystemEntries(local))
            {
                string n = Path.GetFileName(l);
                if (n.StartsWith(".cache_stamps", StringComparison.OrdinalIgnoreCase) || seen.Contains(n)) continue;
                try { if (Directory.Exists(l)) Directory.Delete(l, true); else File.Delete(l); } catch { }
            }
        }

        // v2.2.4: builds the local listing mirror of ultimate/mods and ultimate/disabled_mods without downloading files.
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
                bool sameRoot = mirrorRoot != null && string.Equals(mirrorRoot, MirrorRoot, StringComparison.OrdinalIgnoreCase);
                mirrorRoot = MirrorRoot;
                if (!sameRoot || !Directory.Exists(mirrorRoot))
                {
                    fetched.Clear();
                    LoadStamps();
                    // files downloaded in an earlier run stay cached if their size still matches the saved stamp
                    foreach (var kv in cachedStamp)
                    {
                        try
                        {
                            string lf = Path.Combine(mirrorRoot, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                            int b = kv.Value.IndexOf('|');
                            if (b > 0 && File.Exists(lf) && new FileInfo(lf).Length.ToString() == kv.Value.Substring(0, b)) fetched.Add(kv.Key);
                        }
                        catch { }
                    }
                }
                remoteStamp.Clear();
                foreach (string sub in new[] { "mods", "disabled_mods" })
                {
                    string rel = "ultimate/" + sub;
                    if (ftp.Exists(rel)) ListDir(rel, Path.Combine(mirrorRoot, "ultimate", sub), 0);
                }
                Directory.CreateDirectory(Path.Combine(mirrorRoot, "ultimate", "mods"));
                SaveStamps();
                return mirrorRoot;
            }
            catch (Exception ex)
            {
                LastError = "Could not read the mods over Wi-Fi FTP: " + Clean(ex.Message);
                return "";
            }
        }

        static bool IsSoundName(string n)
        {
            string e = (Path.GetExtension(n) ?? "").ToLowerInvariant();
            if (e.Length == 0 && n.StartsWith(".")) e = (Path.GetExtension(n.Substring(1)) ?? "").ToLowerInvariant();
            return SoundAudioDiscoveryV2118.RecognizedAudioExtsV2119.Contains(e);
        }

        static bool IsSmallNeeded(string relInMod)
        {
            string n = Path.GetFileName(relInMod).ToLowerInvariant();
            if (n == "info.toml" || n == "config.toml") return true;
            bool top = relInMod.IndexOf('/') < 0 && relInMod.IndexOf('\\') < 0;
            return top && n.StartsWith("preview.");
        }

        public static bool IsFetched(string localFile)
        {
            try { return fetched.Contains(RemoteRel(localFile)); } catch { return false; }
        }

        // Downloads one file of the mirror if it is not cached. Returns "" or an error.
        public static string EnsureFile(string localFile)
        {
            if (!IsMirrorPath(localFile)) return "";
            try
            {
                string r = RemoteRel(localFile);
                string st;
                if (fetched.Contains(r) && File.Exists(localFile)) return "";
                Directory.CreateDirectory(Path.GetDirectoryName(localFile));
                DownloadsForTest++;
                if (!target.Get(r, localFile)) return "Could not download " + r + " over Wi-Fi FTP.";
                fetched.Add(r);
                if (remoteStamp.TryGetValue(r, out st)) cachedStamp[r] = st;
                SaveStamps();
                return "";
            }
            catch (Exception ex) { return "Could not download over Wi-Fi FTP: " + Clean(ex.Message); }
        }

        // Downloads one mod's sound files plus info.toml. Returns "" or an error.
        public static string EnsureMod(string modDir)
        {
            if (!IsMirrorPath(modDir) || !Directory.Exists(modDir)) return "";
            var errs = new List<string>();
            foreach (string f in Directory.GetFiles(modDir, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(modDir.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (!IsSoundName(Path.GetFileName(f)) && !IsSmallNeeded(rel)) continue;
                string e = EnsureFile(f);
                if (e.Length > 0) errs.Add(e);
            }
            SoundBankV2120.ClearCache();
            return errs.Count == 0 ? "" : string.Join(" ", errs.ToArray());
        }

        // v2.2.4: list Play downloads just the selected track (and its mod's info.toml).
        public static void EnsureTrackForPlayV224(object li)
        {
            try
            {
                var item = li as System.Windows.Controls.ListBoxItem;
                if (item == null) return;
                string f = "";
                var m = item.Tag as BgmTrackV1514;
                var sx = item.Tag as SfxEntryV217;
                var st = item.Tag as StageModEntryV160;
                if (m != null) f = m.FilePath;
                else if (sx != null) f = sx.SampleFile;
                else if (st != null && !string.IsNullOrEmpty(st.ModPath)) { EnsureMod(st.ModPath); return; }
                if (string.IsNullOrEmpty(f) || !IsMirrorPath(f)) return;
                EnsureFile(f);
                string d = Path.GetDirectoryName(f);
                for (int i = 0; i < 8 && d != null && IsMirrorPath(d); i++, d = Path.GetDirectoryName(d))
                {
                    string t = Path.Combine(d, "info.toml");
                    if (File.Exists(t)) { EnsureFile(t); break; }
                }
                SoundBankV2120.ClearCache();
            }
            catch { }
        }

        // After an upload, the cached copies match the Switch again; record their new sizes.
        static void MarkUploaded(string localFile)
        {
            try
            {
                string r = RemoteRel(localFile);
                fetched.Add(r);
                string st = new FileInfo(localFile).Length + "|0";
                string old;
                if (remoteStamp.TryGetValue(r, out old)) { int i = old.IndexOf('|'); st = new FileInfo(localFile).Length + old.Substring(i); }
                cachedStamp[r] = st;
                remoteStamp[r] = st;
            }
            catch { }
        }

        static void MarkRemoved(string localFile)
        {
            try { string r = RemoteRel(localFile); fetched.Remove(r); cachedStamp.Remove(r); remoteStamp.Remove(r); } catch { }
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
                    MarkUploaded(f);   // v2.2.4
                }
                foreach (string f in removed)
                {
                    string rel = RemoteRel(f);
                    if (target.Exists(rel)) target.DeleteFile(rel);
                    MarkRemoved(f);   // v2.2.4
                }
                SaveStamps();
                return "";
            }
            catch (Exception ex)
            {
                return "Could not upload the change over Wi-Fi FTP: " + Clean(ex.Message) + " The original is backed up in the app folder.";
            }
        }
    }
}
