// v2.1.1: Switch Album / Replays browser core. Works over every Hardware Mode backend
// (Direct SD Card, USB Bridge, MTP, Wi-Fi FTP) through ISwitchFs. Read-only on the Switch.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public enum AlbumKindV211 { Screenshot, Clip, SmashReplayVideo, DumpedSave }

    public sealed class AlbumEntryV211
    {
        public string RelPath = "";
        public string Name = "";
        public string Folder = "";
        public AlbumKindV211 Kind;
        public DateTime Taken;
        public bool HasTaken;
        public long Size;
        public string User = "";          // dumped saves: JKSV / Checkpoint user folder
        public string SaveTool = "";      // "JKSV" or "Checkpoint"
        public string GameHash = "";
        public bool IsSmashMedia;         // album file whose game hash is Super Smash Bros. Ultimate

        public bool IsAlbumTab { get { return Kind == AlbumKindV211.Screenshot || Kind == AlbumKindV211.Clip; } }
        public bool IsReplayTab { get { return Kind == AlbumKindV211.SmashReplayVideo || Kind == AlbumKindV211.DumpedSave; } }
        public bool IsPicture { get { string e = AlbumBrowserV211.Ext(Name); return e == ".jpg" || e == ".jpeg"; } }
        public bool IsVideo { get { return AlbumBrowserV211.Ext(Name) == ".mp4"; } }

        public string TypeLabel
        {
            get
            {
                switch (Kind)
                {
                    case AlbumKindV211.Screenshot: return IsSmashMedia ? "Screenshot (Smash Ultimate)" : "Screenshot";
                    case AlbumKindV211.Clip: return IsSmashMedia ? "Video clip (Smash Ultimate)" : "Video clip";
                    case AlbumKindV211.SmashReplayVideo: return "Smash replay video";
                    default: return "Dumped save (" + SaveTool + ")";
                }
            }
        }

        public string DateText { get { return HasTaken ? Taken.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : ""; } }
        public string SwitchPath { get { return "/" + RelPath; } }
        public string LocationText
        {
            get
            {
                string s = "/" + Folder;
                if (User.Length > 0) s += "  [" + User + "]";
                return s;
            }
        }
        public string SizeText { get { return AlbumBrowserV211.FormatSize(Size); } }
    }

    public static class AlbumBrowserV211
    {
        public const string AlbumRoot = "Nintendo/Album";
        public const string ExtraRoot = "Nintendo/Album/Extra";
        public const string JksvRoot = "JKSV";
        public const string CheckpointRoot = "switch/Checkpoint/saves";
        public const string SmashHash = "E1F771E4C7CE52C71C46A13AB61716EC";
        public const string ButtonLabel = "Switch Album / Replays";
        public const string WindowTitle = "Switch Album & Replays";
        public const string InfoNote =
            "Switch Album screenshots / clips and converted Smash replay videos (/Nintendo/Album/Extra/) are stored together on the SD card and shared across all Switch profiles. " +
            "Raw Smash replay data lives in the console's internal memory (NAND) per Switch user, unless it was backed up to the SD card with JKSV or Checkpoint.";

        public static string Ext(string name)
        {
            string n = name ?? "";
            int dot = n.LastIndexOf('.');
            return dot < 0 ? "" : n.Substring(dot).ToLowerInvariant();
        }

        public static string Norm(string rel)
        {
            string r = (rel ?? "").Replace('\\', '/').Trim();
            while (r.StartsWith("/")) r = r.Substring(1);
            return r.TrimEnd('/');
        }

        static string[] Parts(string rel)
        {
            return Norm(rel).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static bool StartsWithParts(string[] p, string[] prefix)
        {
            if (p.Length < prefix.Length) return false;
            for (int i = 0; i < prefix.Length; i++)
                if (!string.Equals(p[i], prefix[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        public static bool IsSmashTitleFolder(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("smash") || n.Contains("01006a800016e000");
        }

        // Classifies a Switch-relative file path. Returns false when the file is not Album / replay media.
        public static bool Classify(string rel, out AlbumKindV211 kind, out string user, out string tool)
        {
            kind = AlbumKindV211.Screenshot;
            user = "";
            tool = "";
            var p = Parts(rel);
            if (p.Length < 2) return false;
            string ext = Ext(p[p.Length - 1]);
            bool pic = ext == ".jpg" || ext == ".jpeg";
            bool vid = ext == ".mp4";
            if (StartsWithParts(p, new[] { "Nintendo", "Album", "Extra" }))
            {
                if (p.Length < 5 || !(pic || vid)) return false;
                kind = AlbumKindV211.SmashReplayVideo;
                return true;
            }
            if (StartsWithParts(p, new[] { "Nintendo", "Album" }))
            {
                if (p.Length < 4 || !(pic || vid)) return false;
                kind = pic ? AlbumKindV211.Screenshot : AlbumKindV211.Clip;
                return true;
            }
            if (StartsWithParts(p, new[] { "JKSV" }))
            {
                // JKSV/<title>/<user>/<backup>/...
                if (p.Length < 3 || !IsSmashTitleFolder(p[1])) return false;
                kind = AlbumKindV211.DumpedSave;
                tool = "JKSV";
                if (p.Length >= 4) user = p[2];
                return true;
            }
            if (StartsWithParts(p, new[] { "switch", "Checkpoint", "saves" }))
            {
                // switch/Checkpoint/saves/<title>/<backup or user>/...
                if (p.Length < 5 || !IsSmashTitleFolder(p[3])) return false;
                kind = AlbumKindV211.DumpedSave;
                tool = "Checkpoint";
                if (p.Length >= 6) user = p[4];
                return true;
            }
            return false;
        }

        // Switch album names: YYYYMMDDhhmmss + hundredths + "-" + 32-hex game id. Falls back to YYYY/MM/DD folders.
        public static bool ParseTaken(string rel, DateTime modified, out DateTime taken, out string gameHash)
        {
            gameHash = "";
            taken = DateTime.MinValue;
            var p = Parts(rel);
            if (p.Length == 0) return false;
            string name = p[p.Length - 1];
            var m = Regex.Match(name, @"^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})");
            var g = Regex.Match(name, @"[-_]([0-9A-Fa-f]{32})\.[^.]+$");
            if (g.Success) gameHash = g.Groups[1].Value.ToUpperInvariant();
            if (m.Success)
            {
                try
                {
                    taken = new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value),
                        int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value), int.Parse(m.Groups[6].Value));
                    return true;
                }
                catch { }
            }
            for (int i = 0; i + 2 < p.Length - 1; i++)
            {
                if (Regex.IsMatch(p[i], @"^\d{4}$") && Regex.IsMatch(p[i + 1], @"^\d{2}$") && Regex.IsMatch(p[i + 2], @"^\d{2}$"))
                {
                    try { taken = new DateTime(int.Parse(p[i]), int.Parse(p[i + 1]), int.Parse(p[i + 2])); return true; }
                    catch { }
                }
            }
            if (modified != DateTime.MinValue) { taken = modified; return true; }
            return false;
        }

        public static string FormatSize(long b)
        {
            if (b < 0) return "";
            if (b < 1024) return b + " B";
            if (b < 1024 * 1024) return (b / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
            if (b < 1024L * 1024 * 1024) return (b / (1024.0 * 1024)).ToString("0.##", CultureInfo.InvariantCulture) + " MB";
            return (b / (1024.0 * 1024 * 1024)).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
        }

        public static string ConnectionLabel(ISwitchFs fs, string kind)
        {
            if (fs is UsbBridgeFsV210) return "USB Bridge";
            if (fs is MtpFsV210) return "MTP";
            if (fs is FtpFs) return "Wi-Fi FTP";
            if (fs is LocalSdFs) return "SD Card";
            if (kind == "usb") return "USB Bridge";
            if (kind == "mtp") return "MTP";
            if (kind == "ftp") return "Wi-Fi FTP";
            if (kind == "sd") return "SD Card";
            return "Not connected";
        }

        static void Walk(ISwitchFs fs, string dir, int depth, List<AlbumEntryV211> outList, Action<string> progress)
        {
            if (depth > 8) return;
            List<FsEntry> entries;
            try { entries = fs.List(dir) ?? new List<FsEntry>(); } catch { return; }
            foreach (var e in entries)
            {
                if (e == null || string.IsNullOrEmpty(e.Name) || e.Name == "." || e.Name == "..") continue;
                string rel = dir + "/" + e.Name;
                if (e.IsDir) { Walk(fs, rel, depth + 1, outList, progress); continue; }
                AlbumKindV211 kind; string user, tool;
                if (!Classify(rel, out kind, out user, out tool)) continue;
                var it = new AlbumEntryV211 { RelPath = rel, Name = e.Name, Size = e.Size, Kind = kind, User = user, SaveTool = tool };
                int slash = rel.LastIndexOf('/');
                it.Folder = slash > 0 ? rel.Substring(0, slash) : "";
                DateTime taken; string hash;
                it.HasTaken = ParseTaken(rel, e.Modified, out taken, out hash);
                it.Taken = taken;
                it.GameHash = hash;
                it.IsSmashMedia = string.Equals(hash, SmashHash, StringComparison.OrdinalIgnoreCase) || kind == AlbumKindV211.SmashReplayVideo || kind == AlbumKindV211.DumpedSave;
                outList.Add(it);
                if (progress != null && outList.Count % 25 == 0) progress("Found " + outList.Count + " item(s)…");
            }
        }

        public static List<AlbumEntryV211> Scan(ISwitchFs fs, Action<string> progress)
        {
            var res = new List<AlbumEntryV211>();
            if (fs == null) return res;
            foreach (var root in new[] { AlbumRoot, JksvRoot, CheckpointRoot })
            {
                bool exists = false;
                try { exists = fs.Exists(root); } catch { }
                if (!exists)
                {
                    // Some backends report Exists unreliably for folders; listing still works.
                    try { exists = fs.List(root).Count > 0; } catch { }
                }
                if (exists) Walk(fs, root, 0, res, progress);
            }
            return res;
        }

        public static bool InDateRange(AlbumEntryV211 it, string filter, DateTime today)
        {
            if (string.IsNullOrEmpty(filter) || filter == "All Dates") return true;
            if (!it.HasTaken) return false;
            DateTime d = it.Taken.Date;
            today = today.Date;
            if (filter == "Today") return d == today;
            if (filter == "Last 7 Days") return d >= today.AddDays(-6) && d <= today;
            if (filter == "Last 30 Days") return d >= today.AddDays(-29) && d <= today;
            if (filter == "This Year") return d.Year == today.Year;
            return true;
        }

        public static bool MatchesSearch(AlbumEntryV211 it, string query)
        {
            string q = (query ?? "").Trim();
            if (q.Length == 0) return true;
            foreach (var term in q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                bool hit = Contains(it.Name, term) || Contains(it.Folder, term) || Contains(it.User, term) || Contains(it.DateText, term)
                    || Contains(it.TypeLabel, term) || Contains(it.SaveTool, term);
                if (!hit) return false;
            }
            return true;
        }

        static bool Contains(string s, string term)
        {
            return (s ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // media: "All", "Pictures", "Videos" (Switch Album tab only). user: "" or "All Users" = no user filter.
        public static List<AlbumEntryV211> Filter(IEnumerable<AlbumEntryV211> items, bool replayTab, string media, string query, string dateFilter, string user, DateTime today)
        {
            var res = new List<AlbumEntryV211>();
            foreach (var it in items ?? new AlbumEntryV211[0])
            {
                if (it == null) continue;
                if (replayTab ? !it.IsReplayTab : !it.IsAlbumTab) continue;
                if (!replayTab && media == "Pictures" && !it.IsPicture) continue;
                if (!replayTab && media == "Videos" && !it.IsVideo) continue;
                if (replayTab && !string.IsNullOrEmpty(user) && user != "All Users")
                {
                    if (it.Kind == AlbumKindV211.DumpedSave && !string.Equals(it.User, user, StringComparison.OrdinalIgnoreCase)) continue;
                }
                if (!InDateRange(it, dateFilter, today)) continue;
                if (!MatchesSearch(it, query)) continue;
                res.Add(it);
            }
            return res;
        }

        public static List<string> SaveUsers(IEnumerable<AlbumEntryV211> items)
        {
            return (items ?? new AlbumEntryV211[0])
                .Where(i => i != null && i.Kind == AlbumKindV211.DumpedSave && !string.IsNullOrEmpty(i.User))
                .Select(i => i.User).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(u => u, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // key: Name, Date, Type, Size, Location. Default view: Date Taken newest first.
        public static List<AlbumEntryV211> Sort(IEnumerable<AlbumEntryV211> items, string key, bool ascending)
        {
            var list = (items ?? new AlbumEntryV211[0]).ToList();
            Comparison<AlbumEntryV211> byName = (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            list.Sort(delegate(AlbumEntryV211 a, AlbumEntryV211 b)
            {
                int c;
                switch (key)
                {
                    case "Name": c = byName(a, b); break;
                    case "Type": c = string.Compare(a.TypeLabel, b.TypeLabel, StringComparison.OrdinalIgnoreCase); break;
                    case "Size": c = a.Size.CompareTo(b.Size); break;
                    case "Location": c = string.Compare(a.LocationText, b.LocationText, StringComparison.OrdinalIgnoreCase); break;
                    default:
                        if (a.HasTaken != b.HasTaken) return a.HasTaken ? -1 : 1;
                        c = a.Taken.CompareTo(b.Taken);
                        break;
                }
                if (c == 0) c = byName(a, b);
                return ascending ? c : -c;
            });
            return list;
        }

        // Copies one Switch file to a local PC path. Returns false with an error message on failure.
        public static bool DownloadTo(ISwitchFs fs, string rel, string localPath, out string error)
        {
            error = "";
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(localPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var local = fs as LocalSdFs;
                if (local != null)
                {
                    string src = Path.Combine(local.RootPath, rel.Replace('/', '\\'));
                    File.Copy(src, localPath, true);
                    return true;
                }
                var usb = fs as RemoteUsbFsV210;
                if (usb != null)
                {
                    if (usb.Download(rel, localPath)) return true;
                    error = "The " + ConnectionLabel(fs, "") + " connection could not read " + rel + ".";
                    return false;
                }
                byte[] data = fs.ReadBytes(rel, int.MaxValue);
                if (data == null) { error = "Could not read " + rel + " over " + ConnectionLabel(fs, "") + "."; return false; }
                File.WriteAllBytes(localPath, data);
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static byte[] ReadAll(ISwitchFs fs, string rel)
        {
            try
            {
                var local = fs as LocalSdFs;
                if (local != null)
                {
                    string src = Path.Combine(local.RootPath, rel.Replace('/', '\\'));
                    return File.Exists(src) ? File.ReadAllBytes(src) : null;
                }
                return fs.ReadBytes(rel, 64 * 1024 * 1024);
            }
            catch { return null; }
        }

        public static string SafeName(string s)
        {
            string n = s ?? "";
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n.Length == 0 ? "file" : n;
        }

        // Local file name that keeps the Switch folder context for dumped saves (backup folders repeat names).
        public static string LocalNameFor(AlbumEntryV211 it)
        {
            if (it.Kind != AlbumKindV211.DumpedSave) return SafeName(it.Name);
            var p = Parts(it.RelPath);
            string tail = p.Length >= 2 ? p[p.Length - 2] + "_" : "";
            return SafeName((it.SaveTool.Length > 0 ? it.SaveTool + "_" : "") + (it.User.Length > 0 ? it.User + "_" : "") + tail + it.Name);
        }

        public static string UniquePath(string dir, string name)
        {
            string p = Path.Combine(dir, name);
            if (!File.Exists(p)) return p;
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
            for (int i = 2; i < 10000; i++)
            {
                p = Path.Combine(dir, stem + " (" + i + ")" + ext);
                if (!File.Exists(p)) return p;
            }
            return Path.Combine(dir, stem + "_" + Guid.NewGuid().ToString("N") + ext);
        }

        // JPEG dimensions from the SOF marker (no full decode needed).
        public static bool JpegSize(byte[] b, out int w, out int h)
        {
            w = 0; h = 0;
            if (b == null || b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return false;
            int i = 2;
            while (i + 9 < b.Length)
            {
                if (b[i] != 0xFF) { i++; continue; }
                int marker = b[i + 1];
                if (marker == 0xFF) { i++; continue; }
                if (marker == 0xD8 || (marker >= 0xD0 && marker <= 0xD7) || marker == 0x01) { i += 2; continue; }
                int len = (b[i + 2] << 8) | b[i + 3];
                bool sof = (marker >= 0xC0 && marker <= 0xCF) && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                if (sof)
                {
                    h = (b[i + 5] << 8) | b[i + 6];
                    w = (b[i + 7] << 8) | b[i + 8];
                    return w > 0 && h > 0;
                }
                if (marker == 0xDA) return false;
                if (len < 2) return false;
                i += 2 + len;
            }
            return false;
        }
    }
}
