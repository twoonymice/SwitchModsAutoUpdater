// v2.1.2: Emulator Mode support for the Switch Album / Replays browser.
// Presents the active emulator's screenshots folder(s), its virtual SD card (Nintendo/Album, JKSV,
// Checkpoint) and its local NAND Smash Ultimate save data as one read-only ISwitchFs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public sealed class EmulatorAlbumFsV212 : ISwitchFs
    {
        public const string ScreenshotsPrefix = "emu-screenshots";
        public const string SavesPrefix = "emu-saves";
        public const string SmashTitleId = "01006A800016E000";

        public class Mount
        {
            public string Prefix = "";
            public string Dir = "";
            public string Label = "";
        }

        readonly EmulatorTargetV200 target;
        readonly string sdRoot;
        readonly string dataRoot;
        readonly List<Mount> mounts = new List<Mount>();
        readonly List<string> screenshotDirs = new List<string>();
        readonly List<string> saveDirs = new List<string>();

        // Test hooks: when set, replace the Windows Pictures folder / extra Ryujinx screenshot locations.
        public static string PicturesOverrideForTest = null;

        public EmulatorAlbumFsV212(EmulatorTargetV200 t)
        {
            if (t == null) throw new ArgumentNullException("t");
            target = t;
            sdRoot = EmulatorModeV200.Norm(t.SdRoot);
            dataRoot = string.IsNullOrEmpty(t.DataRoot) ? (Path.GetDirectoryName(sdRoot) ?? sdRoot) : EmulatorModeV200.Norm(t.DataRoot);
            DiscoverScreenshots();
            DiscoverSaves();
        }

        public EmulatorTargetV200 Target { get { return target; } }
        public string EmulatorName { get { return string.IsNullOrEmpty(target.Name) ? "Emulator" : target.Name; } }
        public string SdRoot { get { return sdRoot; } }
        public string DataRoot { get { return dataRoot; } }
        public List<string> ScreenshotDirs { get { return screenshotDirs; } }
        public List<string> SaveDirs { get { return saveDirs; } }
        public string ConnectionLabel { get { return "Emulator Mode (" + EmulatorName + ")"; } }

        static void AddDir(List<string> list, string dir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir)) return;
                string d = EmulatorModeV200.Norm(dir.Trim().Trim('"'));
                if (!Directory.Exists(d)) return;
                if (!list.Any(x => EmulatorModeV200.Same(x, d))) list.Add(d);
            }
            catch { }
        }

        static string ReadAllTextSafe(string file)
        {
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 8 * 1024 * 1024) return "";
                return File.ReadAllText(file);
            }
            catch { return ""; }
        }

        // Custom screenshot folders configured by the emulator (yuzu family qt-config.ini, Ryujinx Config.json).
        static List<string> CustomScreenshotDirs(string data)
        {
            var res = new List<string>();
            foreach (var cfg in new[] { "config/qt-config.ini", "qt-config.ini", "config/config.ini" })
            {
                string txt = ReadAllTextSafe(EmulatorModeV200.Join(data, cfg));
                if (txt.Length == 0) continue;
                foreach (Match m in Regex.Matches(txt, @"(?im)^\s*screenshot_?[pP]ath(?:\\default)?\s*=\s*(.+?)\s*$"))
                {
                    string v = m.Groups[1].Value.Trim();
                    if (v.Length > 0 && !string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)) res.Add(v);
                }
            }
            string json = ReadAllTextSafe(Path.Combine(data, "Config.json"));
            if (json.Length > 0)
            {
                foreach (Match m in Regex.Matches(json, @"(?i)""screenshot[a-z_]*""\s*:\s*""([^""]+)"""))
                    res.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            }
            return res;
        }

        void DiscoverScreenshots()
        {
            AddDir(screenshotDirs, Path.Combine(dataRoot, "screenshots"));
            // Portable layouts: <exe dir>\user (yuzu family) or <exe dir>\portable (Ryujinx) is the data root,
            // but some builds keep screenshots next to the executable.
            try
            {
                string leaf = Path.GetFileName(dataRoot.TrimEnd('\\', '/')).ToLowerInvariant();
                string parent = Path.GetDirectoryName(dataRoot.TrimEnd('\\', '/'));
                if ((leaf == "user" || leaf == "portable") && !string.IsNullOrEmpty(parent))
                    AddDir(screenshotDirs, Path.Combine(parent, "screenshots"));
            }
            catch { }
            foreach (var c in CustomScreenshotDirs(dataRoot)) AddDir(screenshotDirs, c);
            if (target.IsRyujinx)
            {
                // Installed Ryujinx saves captures to Pictures\Ryujinx by default.
                try
                {
                    string pics = PicturesOverrideForTest ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                    if (!string.IsNullOrEmpty(pics))
                    {
                        AddDir(screenshotDirs, Path.Combine(pics, "Ryujinx"));
                        if (target.Nextendo) AddDir(screenshotDirs, Path.Combine(pics, "Ryujinx-Nextendo"));
                    }
                }
                catch { }
            }
            for (int i = 0; i < screenshotDirs.Count; i++)
                mounts.Add(new Mount { Prefix = ScreenshotsPrefix + "/" + i, Dir = screenshotDirs[i], Label = "Emulator Screenshots" });
        }

        static string RyujinxExtraTitleId(string saveDir)
        {
            try
            {
                string p = Path.Combine(saveDir, "ExtraData0");
                if (!File.Exists(p)) return "";
                byte[] b = File.ReadAllBytes(p);
                if (b.Length < 8) return "";
                ulong id = BitConverter.ToUInt64(b, 0);
                return id.ToString("X16");
            }
            catch { return ""; }
        }

        void AddSave(string dir, string label)
        {
            int before = saveDirs.Count;
            AddDir(saveDirs, dir);
            if (saveDirs.Count == before) return;
            mounts.Add(new Mount { Prefix = SavesPrefix + "/" + (saveDirs.Count - 1), Dir = saveDirs[saveDirs.Count - 1], Label = label });
        }

        void DiscoverSaves()
        {
            if (target.IsRyujinx)
            {
                // Ryujinx: bis/user/save/<save data id>/ExtraData0 holds the title id (first 8 bytes, little endian).
                string root = Path.Combine(dataRoot, "bis", "user", "save");
                try
                {
                    if (Directory.Exists(root))
                    {
                        foreach (var d in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                        {
                            if (!string.Equals(RyujinxExtraTitleId(d), SmashTitleId, StringComparison.OrdinalIgnoreCase)) continue;
                            string id = Path.GetFileName(d);
                            bool slotted = false;
                            try { slotted = Directory.GetDirectories(d).Any(s => Regex.IsMatch(Path.GetFileName(s), @"^\d+$")); } catch { }
                            if (slotted)
                            {
                                foreach (var s in Directory.GetDirectories(d).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                                    if (Regex.IsMatch(Path.GetFileName(s), @"^\d+$")) AddSave(s, "Slot " + Path.GetFileName(s));
                            }
                            else AddSave(d, "Save " + id);
                        }
                    }
                }
                catch { }
                return;
            }
            // Yuzu family (Yuzu, Citron, Eden, Sudachi): nand/user/save/0000000000000000/<user uid>/01006A800016E000
            foreach (var nand in new[] { Path.Combine(dataRoot, "nand"), Path.Combine(dataRoot, "user", "nand") })
            {
                string save = Path.Combine(nand, "user", "save");
                if (!Directory.Exists(save)) continue;
                try
                {
                    foreach (var a in Directory.GetDirectories(save).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    {
                        string direct = FindChild(a, SmashTitleId);
                        if (direct != null) { AddSave(direct, ShortUid(Path.GetFileName(a))); continue; }
                        foreach (var u in Directory.GetDirectories(a).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                        {
                            string t = FindChild(u, SmashTitleId);
                            if (t != null) AddSave(t, ShortUid(Path.GetFileName(u)));
                        }
                    }
                }
                catch { }
            }
        }

        static string FindChild(string parent, string name)
        {
            try
            {
                string p = Path.Combine(parent, name);
                if (Directory.Exists(p)) return p;
                foreach (var d in Directory.GetDirectories(parent))
                    if (string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase)) return d;
            }
            catch { }
            return null;
        }

        static string ShortUid(string uid)
        {
            string u = uid ?? "";
            if (Regex.IsMatch(u, "^[0-9A-Fa-f]{32}$") && Regex.IsMatch(u, "^0+$")) return "User " + u;
            return u.Length > 16 ? "User " + u.Substring(0, 8) : "User " + u;
        }

        public string LabelFor(string rel)
        {
            string r = AlbumBrowserV211.Norm(rel);
            foreach (var m in mounts)
                if (r.Equals(m.Prefix, StringComparison.OrdinalIgnoreCase) || r.StartsWith(m.Prefix + "/", StringComparison.OrdinalIgnoreCase))
                    return m.Prefix.StartsWith(SavesPrefix + "/", StringComparison.OrdinalIgnoreCase) ? AlbumBrowserV211.SourceEmulatorSave : AlbumBrowserV211.SourceEmulatorScreenshots;
            return "";
        }

        public string UserFor(string rel)
        {
            string r = AlbumBrowserV211.Norm(rel);
            foreach (var m in mounts)
            {
                if (!m.Prefix.StartsWith(SavesPrefix + "/", StringComparison.OrdinalIgnoreCase)) continue;
                if (r.Equals(m.Prefix, StringComparison.OrdinalIgnoreCase) || r.StartsWith(m.Prefix + "/", StringComparison.OrdinalIgnoreCase)) return m.Label;
            }
            return "";
        }

        // Real local path for a virtual relative path, or null.
        public string LocalPath(string rel)
        {
            string r = AlbumBrowserV211.Norm(rel);
            if (r.Length == 0) return null;
            foreach (var m in mounts)
            {
                if (r.Equals(m.Prefix, StringComparison.OrdinalIgnoreCase)) return m.Dir;
                if (r.StartsWith(m.Prefix + "/", StringComparison.OrdinalIgnoreCase))
                    return Path.Combine(m.Dir, r.Substring(m.Prefix.Length + 1).Replace('/', '\\'));
            }
            string top = r.Split('/')[0];
            if (top.Equals(ScreenshotsPrefix, StringComparison.OrdinalIgnoreCase) || top.Equals(SavesPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            if (top.Equals("Nintendo", StringComparison.OrdinalIgnoreCase) || top.Equals("JKSV", StringComparison.OrdinalIgnoreCase) || top.Equals("switch", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(sdRoot, r.Replace('/', '\\'));
            return null;
        }

        public string DefaultFolder(bool replays)
        {
            if (!replays && screenshotDirs.Count > 0) return screenshotDirs[0];
            string extra = Path.Combine(sdRoot, "Nintendo", "Album", "Extra");
            if (replays && Directory.Exists(extra)) return extra;
            if (replays && saveDirs.Count > 0) return saveDirs[0];
            string album = Path.Combine(sdRoot, "Nintendo", "Album");
            if (Directory.Exists(album)) return album;
            if (screenshotDirs.Count > 0) return screenshotDirs[0];
            return Directory.Exists(sdRoot) ? sdRoot : dataRoot;
        }

        public string Describe() { return ConnectionLabel + " " + sdRoot; }

        public bool Exists(string rel)
        {
            string r = AlbumBrowserV211.Norm(rel);
            if (r.Equals(ScreenshotsPrefix, StringComparison.OrdinalIgnoreCase)) return screenshotDirs.Count > 0;
            if (r.Equals(SavesPrefix, StringComparison.OrdinalIgnoreCase)) return saveDirs.Count > 0;
            string p = LocalPath(r);
            return p != null && (File.Exists(p) || Directory.Exists(p));
        }

        public List<FsEntry> List(string relDir)
        {
            var res = new List<FsEntry>();
            string r = AlbumBrowserV211.Norm(relDir);
            if (r.Equals(ScreenshotsPrefix, StringComparison.OrdinalIgnoreCase) || r.Equals(SavesPrefix, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var m in mounts)
                    if (m.Prefix.StartsWith(r + "/", StringComparison.OrdinalIgnoreCase))
                        res.Add(new FsEntry { Name = m.Prefix.Substring(r.Length + 1), IsDir = true });
                return res;
            }
            string d = LocalPath(r);
            if (d == null || !Directory.Exists(d)) return res;
            try
            {
                foreach (var di in new DirectoryInfo(d).GetFileSystemInfos())
                    res.Add(new FsEntry { Name = di.Name, IsDir = (di.Attributes & FileAttributes.Directory) != 0, Size = (di is FileInfo) ? ((FileInfo)di).Length : 0, Modified = di.LastWriteTime });
            }
            catch { }
            return res;
        }

        static byte[] ReadFile(string p, long offset, int maxBytes)
        {
            if (p == null || !File.Exists(p)) return null;
            using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (offset > 0) fs.Seek(offset, SeekOrigin.Begin);
                long avail = Math.Max(0, fs.Length - Math.Max(0, offset));
                int n = (int)Math.Min(maxBytes, avail);
                var buf = new byte[n];
                int off = 0;
                while (off < n) { int k = fs.Read(buf, off, n - off); if (k <= 0) break; off += k; }
                if (off < n) Array.Resize(ref buf, off);
                return buf;
            }
        }

        public byte[] ReadBytes(string rel, int maxBytes)
        {
            try { return ReadFile(LocalPath(rel), 0, maxBytes); } catch { return null; }
        }

        public byte[] ReadRange(string rel, long offset, int count)
        {
            try { return ReadFile(LocalPath(rel), offset, count); } catch { return null; }
        }

        public bool DeleteFile(string rel) { return false; }   // read-only browser
    }
}
