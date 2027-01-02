// Universal Switch setup scanner + sources catalog for Switch Mods Auto-Updater.
// Reads a Switch SD card either over Wi-Fi FTP (ftpsrv) or from a local SD drive letter.
// Never logs or displays FTP passwords.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class CatalogEntry
    {
        public string Id = "", Name = "", Category = "", Repo = "", UpdateType = "", VersionMode = "unknown";
        public string TitleId = "", VersionFile = "", VersionRegex = "", ContentContains = "", Note = "", PatchesStyle = "";
        public List<string> Paths = new List<string>(), ToolboxNames = new List<string>(), Files = new List<string>(), Patterns = new List<string>();
        public bool Enabled = true;
        public bool Custom = false;
        // v1.2.3: single release asset placed at a fixed SD path (e.g. asset "geoip.bin" -> target_path "ultimate/moonydetect/geoip.bin").
        public string Asset = "", TargetPath = "";
        public string CompanionOf = "";
        // v1.7.20: non-GitHub source — direct download URL template, {version}/{tag} substituted.
        public string DownloadUrl = "";
        public string VersionUrl = "", VersionJsonKey = "";   // v1.7.45: latest version from a JSON file instead of release tag   // v1.3.5: catalog id of the parent mod this data/companion file belongs to (bundled into the parent's single row)
        public bool IsAssetComponent { get { return Asset.Length > 0 && TargetPath.Length > 0; } }
    }

    public static class JsonLite
    {
        public static string Str(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            string raw = m.Groups[1].Value;
            // Catalog files may store non-ASCII display names as JSON Unicode escapes (Atmosphère).
            if (raw.IndexOf("\\u", StringComparison.Ordinal) >= 0)
            {
                raw = Regex.Replace(raw, @"\\(u[0-9a-fA-F]{4}|.)", x =>
                {
                    string e = x.Groups[1].Value;
                    if (e.Length == 5 && e[0] == 'u')
                    {
                        char c = (char)Convert.ToInt32(e.Substring(1), 16);
                        // Keep escaped characters that the replacements below still interpret encoded.
                        if (c == '"' || c == '\\' || c == '/')
                        {
                            if (c == '\\') return "\\\\";
                            return "\\" + c;
                        }
                        return c.ToString();
                    }
                    return x.Value;
                });
            }
            return raw.Replace("\\/", "/").Replace("\\\"", "\"").Replace("\\\\", "\\").Trim();
        }
        public static bool Has(string json, string key) { return Regex.IsMatch(json, "\"" + Regex.Escape(key) + "\"\\s*:"); }
        public static bool Bool(string json, string key, bool dflt)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() == "true" : dflt;
        }
        public static List<string> Arr(string json, string key)
        {
            var res = new List<string>();
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (!m.Success) return res;
            foreach (Match s in Regex.Matches(m.Groups[1].Value, "\"((?:[^\"\\\\]|\\\\.)*)\""))
                res.Add(s.Groups[1].Value.Replace("\\/", "/"));
            return res;
        }
        // v1.2.3: top-level members of one {...} object as raw "key": value slices (keeps unknown fields intact).
        public static List<KeyValuePair<string, string>> Members(string obj)
        {
            var res = new List<KeyValuePair<string, string>>();
            int i = obj.IndexOf('{');
            if (i < 0) return res;
            i++;
            while (i < obj.Length)
            {
                while (i < obj.Length && (char.IsWhiteSpace(obj[i]) || obj[i] == ',')) i++;
                if (i >= obj.Length || obj[i] == '}') break;
                if (obj[i] != '"') break;
                int ks = i + 1, ke = ks;
                while (ke < obj.Length && obj[ke] != '"') { if (obj[ke] == '\\') ke++; ke++; }
                string key = obj.Substring(ks, ke - ks);
                i = ke + 1;
                while (i < obj.Length && obj[i] != ':') i++;
                i++;
                while (i < obj.Length && char.IsWhiteSpace(obj[i])) i++;
                int vs = i, depth = 0; bool inStr = false;
                for (; i < obj.Length; i++)
                {
                    char ch = obj[i];
                    if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
                    if (ch == '"') { inStr = true; continue; }
                    if (ch == '{' || ch == '[') depth++;
                    else if (ch == '}' || ch == ']') { if (depth == 0) break; depth--; }
                    else if (ch == ',' && depth == 0) break;
                }
                res.Add(new KeyValuePair<string, string>(key, obj.Substring(vs, i - vs).Trim()));
            }
            return res;
        }

        public static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }

        // Top-level {...} objects inside the array named key.
        public static List<string> Objects(string json, string key)
        {
            var objs = new List<string>();
            int idx = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (idx < 0) return objs;
            int start = json.IndexOf('[', idx);
            if (start < 0) return objs;
            int depth = 0, objStart = -1; bool inStr = false;
            for (int i = start + 1; i < json.Length; i++)
            {
                char ch = json[i];
                if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
                if (ch == '"') { inStr = true; continue; }
                if (ch == '{') { if (depth == 0) objStart = i; depth++; }
                else if (ch == '}') { depth--; if (depth == 0 && objStart >= 0) { objs.Add(json.Substring(objStart, i - objStart + 1)); objStart = -1; } }
                else if (ch == ']' && depth == 0) break;
            }
            return objs;
        }
    }

    public static class Catalog
    {
        public static string Path_ { get { return Path.Combine(Program.BaseDir, "sources_catalog.json"); } }

        public static List<CatalogEntry> Load()
        {
            var list = new List<CatalogEntry>();
            if (!File.Exists(Path_)) return list;
            string json = File.ReadAllText(Path_);
            foreach (var o in JsonLite.Objects(json, "components"))
            {
                var e = new CatalogEntry();
                e.Id = JsonLite.Str(o, "id");
                e.Name = JsonLite.Str(o, "name");
                e.Category = JsonLite.Str(o, "category");
                e.Repo = JsonLite.Str(o, "repo");
                e.UpdateType = JsonLite.Str(o, "update_type");
                e.VersionMode = JsonLite.Str(o, "version"); if (e.VersionMode.Length == 0) e.VersionMode = "unknown";
                e.VersionFile = JsonLite.Str(o, "version_file");
                e.VersionRegex = JsonLite.Str(o, "version_regex");
                e.Note = JsonLite.Str(o, "note");
                e.Enabled = JsonLite.Bool(o, "enabled", true);
                e.Custom = JsonLite.Bool(o, "custom", false);
                e.Asset = JsonLite.Str(o, "asset");
                e.TargetPath = JsonLite.Str(o, "target_path").Replace('\\', '/').TrimStart('/');
                e.CompanionOf = JsonLite.Str(o, "companion_of").Trim();
                e.DownloadUrl = JsonLite.Str(o, "download_url").Trim();
                e.VersionUrl = JsonLite.Str(o, "version_url").Trim();
                e.VersionJsonKey = JsonLite.Str(o, "version_json_key").Trim();
                if (e.CompanionOf.Length == 0 && e.Id == "moonydetect-geoip") e.CompanionOf = "moonydetect";   // v1.3.5: older catalogs without companion_of
                // detect block
                string det = o;
                int di = o.IndexOf("\"detect\"", StringComparison.Ordinal);
                if (di >= 0) det = o.Substring(di);
                e.TitleId = JsonLite.Str(det, "title_id").ToUpperInvariant();
                e.ContentContains = JsonLite.Str(det, "content_contains");
                e.PatchesStyle = JsonLite.Str(det, "patches_style");
                e.Paths = JsonLite.Arr(det, "paths");
                e.ToolboxNames = JsonLite.Arr(det, "toolbox_names");
                e.Files = JsonLite.Arr(det, "files");
                e.Patterns = JsonLite.Arr(det, "patterns");
                if (e.Id.Length == 0) e.Id = e.Name.ToLowerInvariant().Replace(" ", "-");
                list.Add(e);
            }
            return list;
        }

        static readonly HashSet<string> KnownKeys = new HashSet<string>(new[] { "id", "name", "category", "repo", "update_type", "detect", "version", "version_file", "version_regex", "note", "custom", "asset", "target_path", "companion_of", "download_url", "version_url", "version_json_key", "enabled" }, StringComparer.Ordinal);

        public static void Save(List<CatalogEntry> list)
        {
            var sb = new StringBuilder();
            sb.Append("{\r\n  \"_comment\": \"Switch Mods Auto-Updater sources catalog. Edit freely or refresh from a remote manifest (Settings). category: CFW | Patches | Sysmodule | Overlay | Homebrew App | Smash Plugin. enabled=false hides a component.\",\r\n");
            string oldJson = "";
            try { if (File.Exists(Path_)) oldJson = File.ReadAllText(Path_); } catch { }
            string official = "";
            var mo = Regex.Match(oldJson, "\"official_versions\"\\s*:\\s*\\{[^}]*\\}");
            if (mo.Success) official = "  " + mo.Value + ",\r\n";
            string cv = JsonLite.Str(oldJson, "catalog_version"); if (cv.Length == 0) { var mc = Regex.Match(oldJson, "\"catalog_version\"\\s*:\\s*(\\d+)"); cv = mc.Success ? mc.Groups[1].Value : "2"; }
            var oldObjs = JsonLite.Objects(oldJson, "components");
            sb.Append("  \"catalog_version\": " + cv + ",\r\n  \"smash_title_id\": \"01006A800016E000\",\r\n" + official + "  \"components\": [\r\n");
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                sb.Append("    {\"id\":\"" + JsonLite.Esc(e.Id) + "\",\"name\":\"" + JsonLite.Esc(e.Name) + "\",\"category\":\"" + JsonLite.Esc(e.Category) + "\",\"repo\":\"" + JsonLite.Esc(e.Repo) + "\",\"update_type\":\"" + JsonLite.Esc(e.UpdateType) + "\",\"detect\":{");
                var parts = new List<string>();
                if (e.TitleId.Length > 0) parts.Add("\"title_id\":\"" + JsonLite.Esc(e.TitleId) + "\"");
                if (e.ToolboxNames.Count > 0) parts.Add("\"toolbox_names\":[" + string.Join(",", e.ToolboxNames.Select(x => "\"" + JsonLite.Esc(x) + "\"").ToArray()) + "]");
                if (e.Paths.Count > 0) parts.Add("\"paths\":[" + string.Join(",", e.Paths.Select(x => "\"" + JsonLite.Esc(x) + "\"").ToArray()) + "]");
                if (e.Files.Count > 0) parts.Add("\"files\":[" + string.Join(",", e.Files.Select(x => "\"" + JsonLite.Esc(x) + "\"").ToArray()) + "]");
                if (e.Patterns.Count > 0) parts.Add("\"patterns\":[" + string.Join(",", e.Patterns.Select(x => "\"" + JsonLite.Esc(x) + "\"").ToArray()) + "]");
                if (e.ContentContains.Length > 0) parts.Add("\"content_contains\":\"" + JsonLite.Esc(e.ContentContains) + "\"");
                if (e.PatchesStyle.Length > 0) parts.Add("\"patches_style\":\"" + JsonLite.Esc(e.PatchesStyle) + "\"");
                sb.Append(string.Join(",", parts.ToArray()));
                sb.Append("},\"version\":\"" + JsonLite.Esc(e.VersionMode) + "\"");
                if (e.VersionFile.Length > 0) sb.Append(",\"version_file\":\"" + JsonLite.Esc(e.VersionFile) + "\"");
                if (e.VersionRegex.Length > 0) sb.Append(",\"version_regex\":\"" + JsonLite.Esc(e.VersionRegex) + "\"");
                if (e.Note.Length > 0) sb.Append(",\"note\":\"" + JsonLite.Esc(e.Note) + "\"");
                if (e.Custom) sb.Append(",\"custom\":true");
                if (e.Asset.Length > 0) sb.Append(",\"asset\":\"" + JsonLite.Esc(e.Asset) + "\"");
                if (e.TargetPath.Length > 0) sb.Append(",\"target_path\":\"" + JsonLite.Esc(e.TargetPath) + "\"");
                if (e.CompanionOf.Length > 0) sb.Append(",\"companion_of\":\"" + JsonLite.Esc(e.CompanionOf) + "\"");
                if (e.DownloadUrl.Length > 0) sb.Append(",\"download_url\":\"" + JsonLite.Esc(e.DownloadUrl) + "\"");
                if (e.VersionUrl.Length > 0) sb.Append(",\"version_url\":\"" + JsonLite.Esc(e.VersionUrl) + "\"");
                if (e.VersionJsonKey.Length > 0) sb.Append(",\"version_json_key\":\"" + JsonLite.Esc(e.VersionJsonKey) + "\"");
                foreach (var oo in oldObjs)
                {
                    if (!string.Equals(JsonLite.Str(oo, "id"), e.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    // v1.2.3: keep every field this writer does not know about (compat, and any future keys) exactly as stored.
                    foreach (var kv in JsonLite.Members(oo))
                        if (!KnownKeys.Contains(kv.Key)) sb.Append(",\"" + kv.Key + "\":" + kv.Value);
                    break;
                }
                sb.Append(",\"enabled\":" + (e.Enabled ? "true" : "false") + "}");
                sb.Append(i < list.Count - 1 ? ",\r\n" : "\r\n");
            }
            sb.Append("  ]\r\n}\r\n");
            File.WriteAllText(Path_, sb.ToString(), new UTF8Encoding(false));
            SourceLinkSnapshotV189.Invalidate();
        }

        public static string SmashTitleId() { return SourceLinkSnapshotV189.SmashTitleId(); }   // v1.8.9: cached
        public static string SmashTitleIdUncachedV189()
        {
            try { string s = JsonLite.Str(File.ReadAllText(Path_), "smash_title_id"); if (s.Length > 0) return s.ToUpperInvariant(); } catch { }
            return "01006A800016E000";
        }
    }

    // ---------------- SD access abstraction ----------------
    public class FsEntry { public string Name; public bool IsDir; public long Size; public DateTime Modified; }   // v1.4.20: Modified (best effort; FTP LIST time) used to find the newest ARCropolis profile

    public interface ISwitchFs
    {
        string Describe();
        bool Exists(string rel);
        List<FsEntry> List(string relDir);
        byte[] ReadBytes(string rel, int maxBytes);
        byte[] ReadRange(string rel, long offset, int count);
        bool DeleteFile(string rel);   // v1.2.0: used to clear the overlay's check_request.txt flag
    }

    public class LocalSdFs : ISwitchFs
    {
        readonly string root;
        public LocalSdFs(string driveRoot) { root = driveRoot.TrimEnd('\\', '/') + "\\"; }
        public string RootPath { get { return root; } }
        public bool DeleteFile(string rel) { try { string p = P(rel); if (!File.Exists(p)) return false; File.Delete(p); return true; } catch { return false; } }
        string P(string rel) { if (EmulatorModeV200.On) { string m = EmulatorModeV200.Map(root, rel); if (m != null) return m; } return root + rel.Replace('/', '\\'); }   // v2.0.0: emulator exefs mapping
        public string Describe() { return "SD card drive " + root; }
        public bool Exists(string rel) { return File.Exists(P(rel)) || Directory.Exists(P(rel)); }
        public List<FsEntry> List(string relDir)
        {
            var res = new List<FsEntry>();
            string d = P(relDir);
            if (!Directory.Exists(d)) return res;
            foreach (var di in new DirectoryInfo(d).GetFileSystemInfos())
                res.Add(new FsEntry { Name = di.Name, IsDir = (di.Attributes & FileAttributes.Directory) != 0, Size = (di is FileInfo) ? ((FileInfo)di).Length : 0, Modified = di.LastWriteTime });
            return res;
        }
        public byte[] ReadBytes(string rel, int maxBytes)
        {
            string p = P(rel);
            if (!File.Exists(p)) return null;
            using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int n = (int)Math.Min(maxBytes, fs.Length);
                var buf = new byte[n];
                int off = 0;
                while (off < n) { int r = fs.Read(buf, off, n - off); if (r <= 0) break; off += r; }
                return buf;
            }
        }
        public byte[] ReadRange(string rel, long offset, int count)
        {
            string p = P(rel);
            if (!File.Exists(p)) return null;
            try
            {
                using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (offset > 0) fs.Seek(offset, SeekOrigin.Begin);
                    var buf = new byte[count];
                    int off = 0;
                    while (off < count) { int r = fs.Read(buf, off, count - off); if (r <= 0) break; off += r; }
                    if (off < count) Array.Resize(ref buf, off);
                    return buf;
                }
            }
            catch { return null; }
        }
        public static bool LooksLikeSwitchSd(string driveRoot)
        {
            try { return Directory.Exists(Path.Combine(driveRoot, "atmosphere")) || Directory.Exists(Path.Combine(driveRoot, "bootloader")) || File.Exists(Path.Combine(driveRoot, "payload.bin")); }
            catch { return false; }
        }
        public static List<string> FindSwitchSdDrives()
        {
            var res = new List<string>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try { if (d.IsReady && LooksLikeSwitchSd(d.RootDirectory.FullName)) res.Add(d.RootDirectory.FullName); } catch { }
            }
            return res;
        }
    }

    public class FtpFs : ISwitchFs
    {
        readonly string ip; readonly int port; readonly NetworkCredential cred;
        public FtpFs(string ip, int port, NetworkCredential cred) { this.ip = ip; this.port = port; this.cred = cred; }
        public string Ip { get { return ip; } }
        public int Port { get { return port; } }
        // v1.4.18: in-memory credential for "Open SD Card" (never logged or displayed).
        public NetworkCredential Credential { get { return cred; } }
        public string Describe() { return "Wi-Fi FTP " + ip + ":" + port; }

        FtpWebRequest Req(string rel, string method)
        {
            var req = (FtpWebRequest)WebRequest.Create("ftp://" + ip + ":" + port + "/" + rel.TrimStart('/'));
            req.Credentials = cred; req.Method = method; req.UseBinary = true; req.UsePassive = true; req.KeepAlive = false;
            req.Timeout = 10000; req.ReadWriteTimeout = 30000;
            return req;
        }

        public List<FsEntry> List(string relDir)
        {
            string ignored;
            return ListCheckedV221(relDir, out ignored);
        }

        // v2.2.1: same listing as List, but reports why it failed (timeout, login, missing folder) without any credential.
        public virtual List<FsEntry> ListCheckedV221(string relDir, out string error)
        {
            error = "";
            var res = new List<FsEntry>();
            try
            {
                var resp = Req(relDir.TrimEnd('/') + "/", WebRequestMethods.Ftp.ListDirectoryDetails);
                using (var r = resp.GetResponse())
                using (var sr = new StreamReader(r.GetResponseStream()))
                {
                    string text = sr.ReadToEnd();
                    foreach (var line in text.Split('\n'))
                    {
                        string l = line.TrimEnd('\r');
                        if (l.Trim().Length == 0) continue;
                        var m = Regex.Match(l, @"^([\-dl])\S*\s+\d+\s+\S+\s+\S+\s+(\d+)\s+\S+\s+\d+\s+[\d:]+\s+(.+)$");
                        if (m.Success) { res.Add(new FsEntry { Name = m.Groups[3].Value.Trim(), IsDir = m.Groups[1].Value == "d", Size = long.Parse(m.Groups[2].Value), Modified = ParseUnixListTimeV1420(l) }); continue; }
                        // DOS style: 12-19-26  03:00AM  <DIR>  name
                        var d = Regex.Match(l, @"^\d\d-\d\d-\d\d\s+\d\d:\d\d\w{2}\s+(<DIR>|\d+)\s+(.+)$");
                        if (d.Success) res.Add(new FsEntry { Name = d.Groups[2].Value.Trim(), IsDir = d.Groups[1].Value == "<DIR>", Size = d.Groups[1].Value == "<DIR>" ? 0 : long.Parse(d.Groups[1].Value) });
                    }
                }
            }
            catch (Exception ex) { error = RemoteModScanV221.DescribeError(ex); }
            return res;
        }

        // v1.4.20: best-effort modification time from a Unix-style FTP LIST line ("Dec 19 02:25" or "Mar 13  2026").
        static DateTime ParseUnixListTimeV1420(string line)
        {
            try
            {
                var m = Regex.Match(line ?? "", @"\s([A-Z][a-z]{2})\s+(\d{1,2})\s+(?:(\d{4})|(\d{1,2}):(\d{2}))\s+");
                if (!m.Success) return DateTime.MinValue;
                int mon = Array.IndexOf(new[] { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" }, m.Groups[1].Value) + 1;
                if (mon <= 0) return DateTime.MinValue;
                int day = int.Parse(m.Groups[2].Value);
                if (m.Groups[3].Success) return new DateTime(int.Parse(m.Groups[3].Value), mon, day);
                int year = DateTime.Now.Year;
                var dt = new DateTime(year, mon, day, int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value), 0);
                if (dt > DateTime.Now.AddDays(2)) dt = dt.AddYears(-1);
                return dt;
            }
            catch { return DateTime.MinValue; }
        }

        public bool Exists(string rel)
        {
            rel = rel.Trim('/');
            int slash = rel.LastIndexOf('/');
            string dir = slash < 0 ? "" : rel.Substring(0, slash);
            string name = slash < 0 ? rel : rel.Substring(slash + 1);
            return List(dir).Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        public virtual byte[] ReadBytes(string rel, int maxBytes)
        {
            try
            {
                var req = Req(rel, WebRequestMethods.Ftp.DownloadFile);
                using (var r = req.GetResponse())
                using (var s = r.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[65536];
                    int n;
                    while (ms.Length < maxBytes && (n = s.Read(buf, 0, (int)Math.Min(buf.Length, maxBytes - ms.Length))) > 0) ms.Write(buf, 0, n);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        // v2.2.12: read-only streaming download; keeps only one 64 KB buffer in memory.
        public virtual bool StreamReadV2212(string rel, Action<byte[], int, int> sink, System.Threading.CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var req = Req(rel, WebRequestMethods.Ftp.DownloadFile);
            try
            {
                using (ct.Register(() => { try { req.Abort(); } catch { } }))
                using (var r = req.GetResponse())
                using (var s = r.GetResponseStream())
                {
                    var buf = new byte[65536];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        sink(buf, 0, n);
                    }
                }
                ct.ThrowIfCancellationRequested();
                return true;
            }
            catch (OperationCanceledException) { try { req.Abort(); } catch { } throw; }
            catch
            {
                ct.ThrowIfCancellationRequested();
                throw;
            }
        }

        // Reads count bytes starting at offset (FTP REST). Used for NRO asset/NACP metadata without downloading whole apps.
        public virtual byte[] ReadRange(string rel, long offset, int count)
        {
            try
            {
                var req = Req(rel, WebRequestMethods.Ftp.DownloadFile);
                if (offset > 0) req.ContentOffset = offset;
                using (var r = req.GetResponse())
                using (var st = r.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[Math.Min(65536, Math.Max(1, count))];
                    int n;
                    while (ms.Length < count && (n = st.Read(buf, 0, (int)Math.Min(buf.Length, count - ms.Length))) > 0) ms.Write(buf, 0, n);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        public bool DeleteFile(string rel)
        {
            try
            {
                using (var r = Req(rel, WebRequestMethods.Ftp.DeleteFile).GetResponse()) { }
                return true;
            }
            catch { return false; }
        }
    }

    // ---------------- connection settings ----------------
    public class AppSettings
    {
        public string ConnectionMode = "auto";   // auto | ftp | sd
        public string FtpHost = "";
        public int FtpPort = 5000;
        public string FtpUser = "";
        public string FtpPass = null;            // null = not set here -> fall back to ftpsrv_config.ini
        public string SdDrive = "";
        public string ManifestUrl = "";
        public string SelfUpdateRepo = "";
        public string DismissedAppUpdateTag = "";   // v1.7.57: "Don't show for this version" on the startup update popup
        public string SwitchFwOverride = "";   // v1.2.0: manual Switch firmware (blank = auto-detect)
        public string SsbuOverride = "";       // v1.2.0: manual SSBU version (blank = auto)
        public bool BackupsEnabled = true;
        public string BackupDir = "";   // v1.7.27: blank = backups folder next to the app   // v1.7.27: automatic backups on by default
        public int MaxBackupCount = 10;        // v1.4.16: auto-backup retention cap (0 = unlimited)
        public int MaxBackupSizeMb = 2048;     // v1.4.16: auto-backup total size cap in MB (0 = unlimited)

        public static string Path_ { get { return Path.Combine(Program.BaseDir, "updater_config.json"); } }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(Path_)) { s.Save(); return s; }
                string j = File.ReadAllText(Path_);
                string v;
                v = JsonLite.Str(j, "connection_mode"); if (v.Length > 0) s.ConnectionMode = v.ToLowerInvariant();
                s.FtpHost = JsonLite.Str(j, "ftp_host");
                v = JsonLite.Str(j, "ftp_port"); int p; if (int.TryParse(v, out p) && p > 0) s.FtpPort = p;
                var mp = Regex.Match(j, "\"ftp_port\"\\s*:\\s*(\\d+)"); if (mp.Success) s.FtpPort = int.Parse(mp.Groups[1].Value);
                s.FtpUser = JsonLite.Str(j, "ftp_user");
                if (JsonLite.Has(j, "ftp_pass")) s.FtpPass = JsonLite.Str(j, "ftp_pass");
                s.SdDrive = JsonLite.Str(j, "sd_drive");
                s.BackupDir = JsonLite.Str(j, "backup_dir");
                if (Regex.IsMatch(j, "\"backups_enabled\"\\s*:\\s*false")) s.BackupsEnabled = false;
                s.ManifestUrl = JsonLite.Str(j, "manifest_url");
                s.SelfUpdateRepo = JsonLite.Str(j, "self_update_repo");
                s.DismissedAppUpdateTag = JsonLite.Str(j, "dismissed_app_update_tag");   // v1.7.57
                s.SwitchFwOverride = JsonLite.Str(j, "switch_fw_override");
                s.SsbuOverride = JsonLite.Str(j, "ssbu_override");
                var mbc = Regex.Match(j, "\"max_backup_count\"\\s*:\\s*(\\d+)"); if (mbc.Success) s.MaxBackupCount = int.Parse(mbc.Groups[1].Value);
                var mbs = Regex.Match(j, "\"max_backup_size_mb\"\\s*:\\s*(\\d+)"); if (mbs.Success) s.MaxBackupSizeMb = int.Parse(mbs.Groups[1].Value);
            }
            catch { }
            return s;
        }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.Append("{\r\n");
            sb.Append("  \"_comment\": \"Switch Mods Auto-Updater settings. connection_mode: auto | ftp | sd. ftp_host blank = auto-discover. ftp_user/ftp_pass omitted = use ftpsrv_config.ini if present. manifest_url / self_update_repo optional.\",\r\n");
            sb.Append("  \"connection_mode\": \"" + JsonLite.Esc(ConnectionMode) + "\",\r\n");
            sb.Append("  \"ftp_host\": \"" + JsonLite.Esc(FtpHost) + "\",\r\n");
            sb.Append("  \"ftp_port\": " + FtpPort + ",\r\n");
            if (FtpUser.Length > 0) sb.Append("  \"ftp_user\": \"" + JsonLite.Esc(FtpUser) + "\",\r\n");
            if (FtpPass != null) sb.Append("  \"ftp_pass\": \"" + JsonLite.Esc(FtpPass) + "\",\r\n");
            sb.Append("  \"sd_drive\": \"" + JsonLite.Esc(SdDrive) + "\",\r\n");
            sb.Append("  \"manifest_url\": \"" + JsonLite.Esc(ManifestUrl) + "\",\r\n");
            sb.Append("  \"self_update_repo\": \"" + JsonLite.Esc(SelfUpdateRepo) + "\",\r\n");
            if (DismissedAppUpdateTag.Length > 0) sb.Append("  \"dismissed_app_update_tag\": \"" + JsonLite.Esc(DismissedAppUpdateTag) + "\",\r\n");   // v1.7.57
            sb.Append("  \"switch_fw_override\": \"" + JsonLite.Esc(SwitchFwOverride) + "\",\r\n");
            sb.Append("  \"ssbu_override\": \"" + JsonLite.Esc(SsbuOverride) + "\",\r\n");
            sb.Append("  \"backup_dir\": \"" + JsonLite.Esc(BackupDir) + "\",\r\n");
            sb.Append("  \"backups_enabled\": " + (BackupsEnabled ? "true" : "false") + ",\r\n");
            sb.Append("  \"max_backup_count\": " + Math.Max(0, MaxBackupCount) + ",\r\n");
            sb.Append("  \"max_backup_size_mb\": " + Math.Max(0, MaxBackupSizeMb) + "\r\n");
            sb.Append("}\r\n");
            File.WriteAllText(Path_, sb.ToString(), new UTF8Encoding(false));
        }

        // Credentials: settings first, then ftpsrv_config.ini. Returns null if none available.
        public NetworkCredential ResolveCredential(out string source)
        {
            source = "";
            string user = FtpUser, pass = FtpPass;
            if (user.Length > 0 && pass != null) { source = "Settings"; return new NetworkCredential(user, pass); }
            string cfg = Path.Combine(Program.BaseDir, "ftpsrv_config.ini");
            if (File.Exists(cfg))
            {
                string u = null, p = null;
                foreach (string raw in File.ReadAllLines(cfg))
                {
                    var mu = Regex.Match(raw, @"^\s*user\s*=\s*(.*)$");
                    var mpp = Regex.Match(raw, @"^\s*pass\s*=\s*(.*)$");
                    if (mu.Success && u == null) u = mu.Groups[1].Value.Trim().Trim('"');
                    if (mpp.Success && p == null) p = mpp.Groups[1].Value.Trim().Trim('"');
                }
                if (user.Length == 0 && u != null) user = u;
                if (pass == null && p != null) pass = p;
                if (user.Length > 0 && pass != null) { source = "ftpsrv_config.ini"; return new NetworkCredential(user, pass); }
            }
            // ftpsrv default anonymous login
            source = "anonymous (ftpsrv default)";
            return new NetworkCredential("anonymous", "");
        }
    }

    public static class SwitchConnector
    {
        public static bool TcpOpen(string ip, int port, int timeoutMs)
        {
            try
            {
                using (var c = new TcpClient())
                {
                    var ar = c.BeginConnect(ip, port, null, null);
                    if (ar.AsyncWaitHandle.WaitOne(timeoutMs) && c.Connected) { c.EndConnect(ar); return true; }
                    return false;
                }
            }
            catch { return false; }
        }

        static bool FtpLoginOk(string ip, int port, NetworkCredential cred)
        {
            try
            {
                var fs = new FtpFs(ip, port, cred);
                return fs.List("").Count > 0 || fs.Exists("atmosphere") || fs.Exists("switch");
            }
            catch { return false; }
        }

        static List<string> LocalPrefixes()
        {
            var res = new List<string>();
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string s = ua.Address.ToString();
                        if (s.StartsWith("127.") || s.StartsWith("169.254.")) continue;
                        string pre = s.Substring(0, s.LastIndexOf('.'));
                        if (!res.Contains(pre)) res.Add(pre);
                    }
                }
            }
            catch { }
            return res;
        }

        static string CachedIp()
        {
            try
            {
                string st = Path.Combine(Program.BaseDir, "state.json");
                if (!File.Exists(st)) return null;
                var m = Regex.Match(File.ReadAllText(st), "\"switch_ip\"\\s*:\\s*\"([0-9.]+)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
            catch { return null; }
        }

        // Finds the Switch over Wi-Fi FTP. Returns null if not found.
        public static FtpFs FindFtp(AppSettings s, List<string> log)
        {
            string src;
            var cred = s.ResolveCredential(out src);
            int port = s.FtpPort;
            if (s.FtpHost.Length > 0)
            {
                if (TcpOpen(s.FtpHost, port, 1500) && FtpLoginOk(s.FtpHost, port, cred)) { log.Add("Switch found at " + s.FtpHost + ":" + port + " (IP from Settings, login via " + src + ")."); return new FtpFs(s.FtpHost, port, cred); }
                log.Add("Switch did not answer at " + s.FtpHost + ":" + port + " (IP from Settings).");
                return null;
            }
            string cached = CachedIp();
            if (cached != null && TcpOpen(cached, port, 1200) && FtpLoginOk(cached, port, cred)) { log.Add("Switch found at " + cached + ":" + port + " (last known IP, login via " + src + ")."); return new FtpFs(cached, port, cred); }
            foreach (var pre in LocalPrefixes())
            {
                var clients = new List<KeyValuePair<string, TcpClient>>();
                for (int i = 1; i <= 254; i++)
                {
                    string ip = pre + "." + i;
                    try { var c = new TcpClient(); c.BeginConnect(ip, port, null, null); clients.Add(new KeyValuePair<string, TcpClient>(ip, c)); } catch { }
                }
                System.Threading.Thread.Sleep(900);
                var open = new List<string>();
                foreach (var kv in clients) { try { if (kv.Value.Connected) open.Add(kv.Key); } catch { } try { kv.Value.Close(); } catch { } }
                foreach (var ip in open)
                    if (FtpLoginOk(ip, port, cred)) { log.Add("Switch found at " + ip + ":" + port + " (network scan of " + pre + ".0/24, login via " + src + ")."); return new FtpFs(ip, port, cred); }
            }
            log.Add("Switch not found over Wi-Fi FTP on port " + port + ".");
            return null;
        }
    }

    // v1.3.0: strict page-scoped scanning (Switch-only at startup; Smash-only on Smash Mods page).
    public enum ScanScope { All, SwitchOnly, SmashOnly }

    // ---------------- scan result ----------------
    public class DetectedComponent
    {
        public CatalogEntry Entry;      // null for untracked/custom files
        public string Name, Category, Path, Installed = "installed", Repo = "", UpdateType = "";
        public bool Custom = false;
        public bool Disabled = false;
        public bool IsDisabledPlugin = false; // v1.3.0: plugin found in skyline/plugins/temporarily disabled/
        public bool DisabledByUser = false;  // v1.4.12: disabled via the Disable toggle (cosmetic disabled_mods, overlays/disabled, switch/disabled, boot2.flag.disabled)
        public bool IsCosmeticMod = false;    // v1.3.0: folder found in /ultimate/mods/
        public string ModSubType = "";        // v1.3.0: Fighter / Stage / UI / Sound / Cosmetic Mod
        public string GameBananaId = "";      // v1.3.0: GameBanana mod ID (from info.toml, mapping, or SSBU search)
        public string GameBananaUrl = "";     // v1.3.0: GameBanana mod profile URL
        public ModInfoToml InfoToml = null;   // v1.3.0: parsed info.toml if present
        public GbModMapping GbMapping = null; // v1.3.0: saved mapping from gamebanana_mods.json
        public string ModFolder = "";         // v1.3.5: folder name in /ultimate/mods/
        public string ModAuthors = "";        // v1.3.5: info.toml authors
        public string GbIdSource = "";        // v1.3.5: info.toml | readme | mapping
        public List<DetectedComponent> Companions = new List<DetectedComponent>();   // v1.3.5: companion/data files bundled into this row
        public CatalogEntry CompanionParent = null;   // v1.3.5: set when this component is an orphan companion shown under its parent's name
        public string BundledWith = "";   // e.g. "Atmosphère" for apps shipped inside the Atmosphère release
        public string VersionNote = "";   // explanation when the installed version cannot be compared with GitHub releases
        public bool NotInstalled = false; // v1.2.3: asset component (e.g. MoonyDetect GeoIP DB) whose target_path is missing
        public long Size = -1;            // v1.2.3: file size of an asset component on the SD card
        public string Sha256 = "";        // v1.2.3: SHA-256 of an asset component on the SD card
        public List<string> ModFiles = null; // v1.4.15: shallow file listing for ARCropolis Wi-Fi safety inspection
    }

    public class ScanResult
    {
        public bool Ok = false;
        public ScanScope Scope = ScanScope.All;
        public string SourceDescription = "";
        public string ConnectionKind = "";   // ftp | sd
        public string FtpIp = "";
        public List<DetectedComponent> Components = new List<DetectedComponent>();
        public List<string> Log = new List<string>();
        public List<string> QueriedRepos = new List<string>();
        public bool ScannedSwitchPaths = false;
        public bool ScannedSmashPaths = false;
        public bool HasSysPatch = false, HasSigpatches = false;
        public string PatchStyle = "";
        public ISwitchFs Fs = null;   // v1.4.7: source filesystem, used to verify pushed-file SHA-256 records
    }

    public static class SwitchScanner
    {
        static string Text(byte[] b) { return b == null ? "" : Encoding.ASCII.GetString(b); }

        static string ToolboxName(ISwitchFs fs, string tidDir)
        {
            var b = fs.ReadBytes(tidDir + "/toolbox.json", 8192);
            return b == null ? "" : JsonLite.Str(Encoding.UTF8.GetString(b), "name");
        }
        static string ToolboxVersion(ISwitchFs fs, string tidDir)
        {
            var b = fs.ReadBytes(tidDir + "/toolbox.json", 8192);
            if (b == null) return "";
            string v = JsonLite.Str(Encoding.UTF8.GetString(b), "version");
            return v;
        }

        static bool WildcardMatch(string name, string pattern)
        {
            string rx = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return Regex.IsMatch(name, rx, RegexOptions.IgnoreCase);
        }

        static string VersionFromBinary(ISwitchFs fs, string file, string regex)
        {
            if (regex.Length == 0) return "";
            var b = fs.ReadBytes(file, 12 * 1024 * 1024);
            if (b == null) return "";
            var m = Regex.Match(Text(b), regex);
            return m.Success && m.Groups.Count > 1 ? m.Groups[1].Value : "";
        }

        static string AtmosphereVersion(ISwitchFs fs)
        {
            // PK31 stores the release version in its header: revision, micro, minor, major at 0x38.
            var header = fs.ReadRange("atmosphere/package3", 0, 0x40);
            if (header != null && header.Length >= 0x40 &&
                Encoding.ASCII.GetString(header, 0, 4) == "PK31" &&
                Encoding.ASCII.GetString(header, 0x20, 4) == "FSS0" && header[0x3B] > 0)
                return header[0x3B] + "." + header[0x3A] + "." + header[0x39];

            // Older packages embed the release version; fall back to the emummc hbl stored on SD.
            foreach (var f in new[] { "atmosphere/package3", "atmosphere/reboot_payload.bin", "atmosphere/hbl.nsp" })
            {
                var b = fs.ReadBytes(f, 16 * 1024 * 1024);
                if (b == null) continue;
                string t = Text(b);
                var m = Regex.Match(t, @"Atmosph.re v?(\d+\.\d+\.\d+)");
                if (m.Success) return m.Groups[1].Value;
            }
            return "";
        }

        public static bool IsSmashEntry(CatalogEntry e)
        {
            if (e == null) return false;
            if (e.Category == "Smash Plugin" || e.Category == "Smash Data" || e.Category == "Cosmetic Mod") return true;
            if (!string.IsNullOrEmpty(e.TargetPath) && e.TargetPath.StartsWith("ultimate/", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static ScanResult Scan(ISwitchFs fs) { return Scan(fs, ScanScope.All); }

        public static ScanResult Scan(ISwitchFs fs, ScanScope scope)
        {
            var res = new ScanResult();
            res.Scope = scope;
            res.Fs = fs;   // v1.4.7
            res.SourceDescription = fs.Describe();
            var catalog = Catalog.Load();
            if (catalog.Count == 0) res.Log.Add("sources_catalog.json is missing or empty next to the app; only raw files can be listed.");
            string smashTid = Catalog.SmashTitleId();
            string pluginDir = "atmosphere/contents/" + smashTid + "/romfs/skyline/plugins";
            string disabledPluginDir = pluginDir + "/temporarily disabled";

            bool emuV200 = EmulatorModeV200.IsEmulatorFs(fs);   // v2.0.0
            bool isSwitch = emuV200 || fs.Exists("atmosphere") || fs.Exists("bootloader") || fs.Exists("switch") || fs.Exists("ultimate");
            if (!isSwitch) { res.Log.Add("This location does not look like a Switch SD card (no atmosphere/, bootloader/ or switch/ folder)."); return res; }
            res.Ok = true;

            bool doSwitch = !emuV200 && (scope == ScanScope.All || scope == ScanScope.SwitchOnly);
            bool doSmash = emuV200 || scope == ScanScope.All || scope == ScanScope.SmashOnly;
            bool emuPageV200 = emuV200 && scope == ScanScope.SwitchOnly;

            var contents = new List<FsEntry>();
            var overlays = new List<FsEntry>();
            var plugins = new List<FsEntry>();
            var disabledPlugins = new List<FsEntry>();
            var matchedTids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var matchedOverlays = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var matchedPlugins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            matchedTids.Add(smashTid);

            if (doSwitch)
            {
                res.ScannedSwitchPaths = true;
                bool sysPatch = fs.Exists("atmosphere/contents/420000000000000B");
                bool sig = false;
                var exefsP = fs.List("atmosphere/exefs_patches");
                var kipP = fs.List("atmosphere/kip_patches");
                bool patchesIni = fs.Exists("bootloader/patches.ini");
                int sigFiles = exefsP.Count(e => !e.Name.Equals("NxThemesInstaller", StringComparison.OrdinalIgnoreCase)) + kipP.Count;
                sig = sigFiles > 0 || (patchesIni && !sysPatch && exefsP.Count + kipP.Count > 0);
                if (patchesIni && sigFiles > 0) sig = true;
                res.HasSysPatch = sysPatch; res.HasSigpatches = sig;
                res.PatchStyle = sysPatch && sig ? "sys-patch + sigpatches" : sysPatch ? "sys-patch" : sig ? "sigpatches" : "none detected";
                res.Log.Add("Patch style detected: " + res.PatchStyle + ".");

                contents = fs.List("atmosphere/contents").Where(e => e.IsDir).ToList();
                overlays = fs.List("switch/.overlays").Where(e => !e.IsDir).ToList();
            }
            else
            {
                res.PatchStyle = "Smash page";
            }

            if (doSmash)
            {
                res.ScannedSmashPaths = true;
                plugins = fs.List(pluginDir).Where(e => !e.IsDir).ToList();
                disabledPlugins = fs.List(disabledPluginDir).Where(e => !e.IsDir && e.Name.EndsWith(".nro", StringComparison.OrdinalIgnoreCase)).ToList();
            }

            foreach (var e in catalog)
            {
                if (e.Category == "Homebrew App") continue;
                bool isSmash = IsSmashEntry(e);
                if (isSmash && !doSmash) continue;
                if (emuV200 && EmulatorModeV200.HiddenInEmulator(e.Id, e.Category, e.Name)) continue;   // v2.0.0
                if (!isSmash && !doSwitch) continue;

                bool found = false;
                string where = "", installed = "";
                long assetSize = -1; string assetHash = "";

                if (e.Id == "sigpatches")
                {
                    if (!res.HasSigpatches) continue;
                    found = true;
                    where = "atmosphere/exefs_patches, atmosphere/kip_patches, bootloader/patches.ini";
                }
                if (!found && e.IsAssetComponent)
                {
                    if (fs.Exists(e.TargetPath))
                    {
                        found = true; where = e.TargetPath;
                        if (e.TitleId.Length > 0) { var tidHit = contents.FirstOrDefault(c => c.Name.ToUpperInvariant().StartsWith(e.TitleId)); if (tidHit != null) matchedTids.Add(tidHit.Name); }
                        try
                        {
                            var b = fs.ReadBytes(e.TargetPath, 24 * 1024 * 1024);
                            if (b != null) { assetSize = b.Length; assetHash = AssetStatus.Sha256Of(b); }
                        }
                        catch { }
                    }
                    else
                    {
                        if (e.Enabled)
                        {
                            string catOut = isSmash && e.TargetPath.StartsWith("ultimate/", StringComparison.OrdinalIgnoreCase) ? "Smash Data" : e.Category;
                            res.Components.Add(new DetectedComponent
                            {
                                Entry = e, Name = e.Name, Category = catOut, Path = e.TargetPath, Installed = "not installed",
                                Repo = e.Repo, UpdateType = e.UpdateType.Length > 0 ? e.UpdateType : "Wi-Fi Push",
                                NotInstalled = true, Custom = e.Custom
                            });
                        }
                        continue;
                    }
                }
                if (!found && e.TitleId.Length > 0)
                {
                    var hit = contents.FirstOrDefault(c => c.Name.ToUpperInvariant().StartsWith(e.TitleId));
                    if (hit != null) { found = true; where = "atmosphere/contents/" + hit.Name; matchedTids.Add(hit.Name); }
                }
                if (!found && e.ToolboxNames.Count > 0)
                {
                    foreach (var c in contents)
                    {
                        if (c.Name.ToUpperInvariant() == smashTid) continue;
                        string tn = ToolboxName(fs, "atmosphere/contents/" + c.Name).ToLowerInvariant();
                        if (tn.Length > 0 && e.ToolboxNames.Any(n => tn.Contains(n.ToLowerInvariant())))
                        { found = true; where = "atmosphere/contents/" + c.Name; matchedTids.Add(c.Name); break; }
                    }
                }
                if (!found && e.Paths.Count > 0)
                {
                    foreach (var p in e.Paths) if (fs.Exists(p)) { found = true; where = p; break; }
                }
                if (!found && (e.Files.Count > 0 || e.Patterns.Count > 0))
                {
                    bool isOverlay = e.Category == "Overlay";
                    var pool = isOverlay ? overlays : plugins;
                    foreach (var f in pool)
                    {
                        bool nameHit = e.Files.Any(n => string.Equals(n, f.Name, StringComparison.OrdinalIgnoreCase)) || e.Patterns.Any(p => WildcardMatch(f.Name, p));
                        if (!nameHit) continue;
                        string dir = isOverlay ? "switch/.overlays" : pluginDir;
                        if (e.ContentContains.Length > 0)
                        {
                            var b = fs.ReadBytes(dir + "/" + f.Name, 4 * 1024 * 1024);
                            if (b == null || Text(b).IndexOf(e.ContentContains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            if (e.ContentContains.Equals("Tesla", StringComparison.OrdinalIgnoreCase) &&
                                Text(b).IndexOf("Ultrahand", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        }
                        found = true; where = dir + "/" + f.Name;
                        if (isOverlay) matchedOverlays.Add(f.Name); else matchedPlugins.Add(f.Name);
                        break;
                    }
                }
                if (!found) continue;

                if (e.VersionMode == "toolbox" && e.TitleId.Length > 0) installed = ToolboxVersion(fs, "atmosphere/contents/" + e.TitleId);
                else if (e.VersionMode == "toolbox" && where.StartsWith("atmosphere/contents/")) installed = ToolboxVersion(fs, where);
                else if (e.VersionMode == "binary")
                {
                    string vf = e.VersionFile.Length > 0 ? e.VersionFile : where;
                    installed = VersionFromBinary(fs, vf, e.VersionRegex);
                }
                else if (e.VersionMode == "atmosphere") installed = AtmosphereVersion(fs);

                // Newer Hekate builds compress their strings; the IPL metadata holds one ASCII digit per version part.
                if (installed.Length == 0 && e.Id == "hekate")
                {
                    var hb = fs.ReadRange(e.VersionFile.Length > 0 ? e.VersionFile : where, 0, 4096);
                    if (hb != null)
                        for (int i = 0; i + 8 <= hb.Length; i++)
                        {
                            if (hb[i] == 'I' && hb[i + 1] == 'C' && hb[i + 2] == 'T' && hb[i + 3] == 'C' &&
                                hb[i + 4] >= '0' && hb[i + 4] <= '9' && hb[i + 5] >= '0' && hb[i + 5] <= '9' &&
                                hb[i + 6] >= '0' && hb[i + 6] <= '9')
                            {
                                installed = (char)hb[i + 4] + "." + (char)hb[i + 5] + "." + (char)hb[i + 6];
                                break;
                            }
                        }
                }
                // Overlays normally store their display version in the NACP; ignore placeholders such as "..".
                if (installed.Length == 0 && e.Category == "Overlay" && where.EndsWith(".ovl", StringComparison.OrdinalIgnoreCase))
                {
                    string ot, ov;
                    if (ReadNroNacp(fs, where, out ot, out ov) && Regex.IsMatch(ov ?? "", @"^v?\d+(\.\d+)+"))
                        installed = ov;
                }
                if (installed.Length == 0) installed = "installed";
                installed = installed.TrimEnd('+');

                string finalCat = (e.IsAssetComponent && isSmash && e.TargetPath.StartsWith("ultimate/", StringComparison.OrdinalIgnoreCase)) ? "Smash Data" : e.Category;
                res.Components.Add(new DetectedComponent
                {
                    Entry = e, Name = e.Name, Category = finalCat, Path = where, Installed = installed,
                    Repo = e.Repo, UpdateType = e.UpdateType.Length > 0 ? e.UpdateType : (isSmash ? "Wi-Fi Push" : "Hekate Reboot"),
                    Disabled = !e.Enabled, Custom = e.Custom, Size = assetSize, Sha256 = assetHash
                });
            }

            if (doSwitch)
            {
                foreach (var c in contents)
                {
                    if (matchedTids.Contains(c.Name)) continue;
                    string tid = c.Name.ToUpperInvariant();
                    string tn = ToolboxName(fs, "atmosphere/contents/" + c.Name);
                    bool systemLike = tid.StartsWith("42") || tid.StartsWith("00FF") || tid.StartsWith("43") || tid.StartsWith("69") || tn.Length > 0;
                    if (!systemLike) continue;
                    bool disabledFolder = tid.Contains("RENAME");
                    res.Components.Add(new DetectedComponent { Name = (tn.Length > 0 ? tn : c.Name) + " (Custom / Local)", Category = "Sysmodule", Path = "atmosphere/contents/" + c.Name, Installed = disabledFolder ? "disabled" : "installed", UpdateType = "Hekate Reboot", Custom = true });
                }
                foreach (var f in overlays)
                {
                    if (matchedOverlays.Contains(f.Name)) continue;
                    if (!f.Name.EndsWith(".ovl", StringComparison.OrdinalIgnoreCase)) continue;
                    res.Components.Add(new DetectedComponent { Name = f.Name + " (Custom / Local)", Category = "Overlay", Path = "switch/.overlays/" + f.Name, Installed = "installed", UpdateType = "Hekate Reboot", Custom = true });
                }
                int hbCount = ScanHomebrew(fs, catalog, res);
                ScanDisabledSwitchItems(fs, catalog, res, matchedTids, matchedOverlays);   // v1.4.12
                res.Log.Add("Homebrew apps: " + hbCount + " .nro file(s) found in /switch/, /switch/<folder>/ and /hbmenu.nro.");
            }

            if (doSmash)
            {
                foreach (var f in plugins)
                {
                    if (matchedPlugins.Contains(f.Name)) continue;
                    if (!f.Name.EndsWith(".nro", StringComparison.OrdinalIgnoreCase)) continue;
                    res.Components.Add(new DetectedComponent { Name = f.Name + " (Custom / Local)", Category = "Smash Plugin", Path = pluginDir + "/" + f.Name, Installed = "installed", UpdateType = "Wi-Fi Push", Custom = true });
                }
                foreach (var df in disabledPlugins)
                {
                    // v2.2.23: match disabled Skyline plugins to the sources catalog (including prefixed names such as WIFI-UNSAFE-...).
                    CatalogEntry hit = null;
                    foreach (var e in catalog.Where(e => e.Category == "Smash Plugin" && e.Enabled))
                    {
                        if (e.Files.Any(n => string.Equals(n, df.Name, StringComparison.OrdinalIgnoreCase) || df.Name.EndsWith(n, StringComparison.OrdinalIgnoreCase))
                            || e.Patterns.Any(pt => WildcardMatch(df.Name, pt)))
                        { hit = e; break; }
                    }
                    res.Components.Add(new DetectedComponent
                    {
                        Entry = hit,
                        Name = (hit != null ? hit.Name : df.Name) + " (Disabled)",
                        Category = "Smash Plugin",
                        Path = disabledPluginDir + "/" + df.Name,
                        Installed = "Disabled",
                        Repo = hit != null ? hit.Repo : "",
                        UpdateType = "Wi-Fi Push",
                        Custom = hit == null,
                        IsDisabledPlugin = true
                    });
                }
                if (emuPageV200)
                {
                    res.ScannedSwitchPaths = true;
                    res.PatchStyle = "Emulator";
                    res.Components.RemoveAll(x => x.NotInstalled);
                    EmulatorModeV200.AddScanRows(res);
                    res.Log.Add("Emulator scan: " + plugins.Count + " active plugin(s), " + disabledPlugins.Count + " disabled plugin(s).");
                }
                else
                {
                int modCount = ScanCosmeticMods(fs, res);
            int disabledModCount = ScanDisabledCosmeticMods(fs, res);   // v1.4.12
            if (disabledModCount > 0) res.Log.Add("Smash scan: " + disabledModCount + " disabled cosmetic mod(s) in /ultimate/disabled_mods/.");
                res.Log.Add("Smash scan: " + plugins.Count + " active plugin(s), " + disabledPlugins.Count + " disabled plugin(s), " + modCount + " cosmetic mod(s) in /ultimate/mods/.");
                }
            }

            if (emuV200 && !emuPageV200) res.Components.RemoveAll(c => c != null && EmulatorModeV200.HiddenInEmulator(c.Entry != null ? c.Entry.Id : "", c.Category, c.Name + " " + c.Path));
            CompanionBundling.Merge(res, catalog);
            res.Log.Add("Scan (" + scope + ") of " + res.SourceDescription + ": " + res.Components.Count + " component(s) detected.");
            return res;
        }

        // ---------------- v1.4.12: disabled items ----------------
        public static bool SysmoduleFlagDisabled(ISwitchFs fs, string contentsDir)
        {
            if (fs == null || string.IsNullOrEmpty(contentsDir)) return false;
            string d = contentsDir.TrimEnd('/');
            try { return fs.Exists(d + "/flags/boot2.flag.disabled") && !fs.Exists(d + "/flags/boot2.flag"); } catch { return false; }
        }

        static int ScanDisabledCosmeticMods(ISwitchFs fs, ScanResult res)
        {
            int count = 0;
            List<FsEntry> entries;
            try { entries = fs.List("ultimate/disabled_mods").Where(e => e.IsDir && e.Name != "." && e.Name != "..").OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList(); }
            catch { return 0; }
            var mappings = GameBananaClient.LoadMappings();
            foreach (var dir in entries)
            {
                string folder = dir.Name;
                string relPath = "ultimate/disabled_mods/" + folder;
                ModInfoToml toml = null;
                try
                {
                    var tb = fs.ReadBytes(relPath + "/info.toml", 65536);
                    if (tb != null && tb.Length > 0) toml = GameBananaClient.ParseInfoToml(Encoding.UTF8.GetString(tb));
                }
                catch { }
                string subType = (toml != null && !string.IsNullOrEmpty(toml.Category)) ? toml.Category : "Cosmetic Mod";
                GbModMapping mapping;
                mappings.TryGetValue(folder, out mapping);
                string gbId = (toml != null && !string.IsNullOrEmpty(toml.GameBananaId)) ? toml.GameBananaId : (mapping != null ? mapping.ModId : "");
                string displayName = (toml != null && !string.IsNullOrEmpty(toml.DisplayName)) ? toml.DisplayName : folder;
                var shallowFiles = ArcModSections.ListShallow(fs, relPath);
                res.Components.Add(new DetectedComponent
                {
                    Name = displayName, Category = ArcModSections.Classify(shallowFiles, toml, ""), Path = relPath, Installed = "Disabled", ModFiles = shallowFiles,
                    Repo = "", UpdateType = subType, Custom = true, IsCosmeticMod = true, IsDisabledPlugin = true,
                    DisabledByUser = true, ModSubType = subType, GameBananaId = gbId,
                    GameBananaUrl = !string.IsNullOrEmpty(gbId) ? ("https://gamebanana.com/mods/" + gbId) : "",
                    InfoToml = toml, GbMapping = mapping, ModFolder = folder, ModAuthors = toml != null ? (toml.Authors ?? "") : ""
                });
                count++;
            }
            return count;
        }

        static void ScanDisabledSwitchItems(ISwitchFs fs, List<CatalogEntry> catalog, ScanResult res, HashSet<string> matchedTids, HashSet<string> matchedOverlays)
        {
            // Sysmodules disabled by renaming flags/boot2.flag -> flags/boot2.flag.disabled
            foreach (var c in res.Components)
            {
                if (c == null || c.Category != "Sysmodule") continue;
                string p = (c.Path ?? "").Split(',')[0].Trim();
                if (!p.StartsWith("atmosphere/contents/", StringComparison.OrdinalIgnoreCase)) continue;
                if (SysmoduleFlagDisabled(fs, p)) { c.DisabledByUser = true; }
            }

            // Overlays moved to switch/.overlays/disabled/
            List<FsEntry> dovl = new List<FsEntry>();
            try { dovl = fs.List("switch/.overlays/disabled").Where(e => !e.IsDir && e.Name.EndsWith(".ovl", StringComparison.OrdinalIgnoreCase)).ToList(); } catch { }
            foreach (var f in dovl)
            {
                CatalogEntry hit = null;
                foreach (var e in catalog.Where(e => e.Category == "Overlay"))
                {
                    if (e.Files.Any(n => string.Equals(n, f.Name, StringComparison.OrdinalIgnoreCase)) || e.Patterns.Any(pt => WildcardMatch(f.Name, pt))) { hit = e; break; }
                }
                res.Components.Add(new DetectedComponent
                {
                    Entry = hit, Name = hit != null ? hit.Name : f.Name + " (Custom / Local)", Category = "Overlay",
                    Path = "switch/.overlays/disabled/" + f.Name, Installed = "Disabled", Repo = hit != null ? hit.Repo : "",
                    UpdateType = "Hekate Reboot", Custom = hit == null, DisabledByUser = true
                });
            }

            // Homebrew moved to switch/disabled/ (folders or loose .nro files)
            var hbCatalog = catalog.Where(e => e.Category == "Homebrew App").ToList();
            List<FsEntry> dhb = new List<FsEntry>();
            try { dhb = fs.List("switch/disabled"); } catch { }
            var files = new List<NroFile>();
            foreach (var f in dhb) if (IsNro(f)) files.Add(new NroFile { Path = "switch/disabled/" + f.Name, Name = f.Name, Size = f.Size });
            foreach (var d in dhb)
            {
                if (!d.IsDir || d.Name.StartsWith(".")) continue;
                foreach (var f in fs.List("switch/disabled/" + d.Name))
                    if (IsNro(f)) files.Add(new NroFile { Path = "switch/disabled/" + d.Name + "/" + f.Name, Name = f.Name, Size = f.Size });
            }
            var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in hbCatalog)
            {
                var hits = files.Where(f => !matched.Contains(f.Path) && HomebrewMatch(e, f)).ToList();
                if (hits.Count == 0) continue;
                foreach (var h in hits) matched.Add(h.Path);
                res.Components.Add(new DetectedComponent
                {
                    Entry = e, Name = e.Name, Category = "Homebrew App", Path = string.Join(", ", hits.Select(h => h.Path).ToArray()),
                    Installed = "Disabled", Repo = e.Repo, UpdateType = e.UpdateType.Length > 0 ? e.UpdateType : HomebrewUpdateType,
                    Custom = e.Custom, DisabledByUser = true, BundledWith = e.VersionMode == "atmosphere" ? "Atmosphère" : ""
                });
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                if (matched.Contains(f.Path)) continue;
                string title = "", ver = "";
                try { ReadNroNacp(fs, f.Path, out title, out ver); } catch { }
                string label = title.Length > 0 && !title.Equals(NormNro(f.Name), StringComparison.OrdinalIgnoreCase) ? title + " (" + f.Name + ")" : f.Name;
                if (!seen.Add(NormNro(f.Name))) continue;
                res.Components.Add(new DetectedComponent
                {
                    Name = label + " (Custom / Local)", Category = "Homebrew App", Path = f.Path, Installed = "Disabled",
                    UpdateType = HomebrewUpdateType, Custom = true, DisabledByUser = true
                });
            }
        }

        // v1.3.0: Scans /ultimate/mods/ for ARCropolis cosmetic mods (strictly on Smash Mods page).
        static int ScanCosmeticMods(ISwitchFs fs, ScanResult res)
        {
            var entries = fs.List("ultimate/mods").Where(e => e.IsDir && e.Name != "." && e.Name != "..").OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var mappings = GameBananaClient.LoadMappings();
            int count = 0;
            foreach (var dir in entries)
            {
                string folder = dir.Name;
                string relPath = "ultimate/mods/" + folder;
                bool isDisabled = folder.StartsWith(".") || folder.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);

                ModInfoToml toml = null;
                try
                {
                    var tb = fs.ReadBytes(relPath + "/info.toml", 65536);
                    if (tb != null && tb.Length > 0) toml = GameBananaClient.ParseInfoToml(Encoding.UTF8.GetString(tb));
                }
                catch { }

                string subType = (toml != null && !string.IsNullOrEmpty(toml.Category)) ? toml.Category : "";
                int childCount = 0;
                List<FsEntry> children = null;
                try
                {
                    children = fs.List(relPath);
                    childCount = children.Count;
                    if (string.IsNullOrEmpty(subType))
                    {
                        var names = new HashSet<string>(children.Where(c => c.IsDir).Select(c => c.Name.ToLowerInvariant()));
                        var tags = new List<string>();
                        if (names.Contains("fighter")) tags.Add("Fighter");
                        if (names.Contains("stage")) tags.Add("Stage");
                        if (names.Contains("ui")) tags.Add("UI");
                        if (names.Contains("sound") || names.Contains("stream;")) tags.Add("Sound");
                        if (names.Contains("effect")) tags.Add("Effect");
                        if (names.Contains("param")) tags.Add("Param");
                        subType = tags.Count == 0 ? "Cosmetic Mod" : (tags.Count == 1 ? tags[0] : string.Join(" / ", tags.Take(2).ToArray()));
                    }
                }
                catch { if (string.IsNullOrEmpty(subType)) subType = "Cosmetic Mod"; }

                GbModMapping mapping;
                mappings.TryGetValue(folder, out mapping);
                string gbId = (toml != null && !string.IsNullOrEmpty(toml.GameBananaId)) ? toml.GameBananaId : (mapping != null ? mapping.ModId : "");
                string gbSrc = (toml != null && !string.IsNullOrEmpty(toml.GameBananaId)) ? "info.toml" : (gbId.Length > 0 ? "mapping" : "");
                // v1.3.5: no GameBanana link in info.toml/mapping -> look for one in small readme/credits text files already listed in the folder.
                if (gbId.Length == 0 && children != null)
                {
                    string rid = GameBananaDiscovery.FindGameBananaIdInFolderText(fs, relPath, children);
                    if (rid.Length > 0) { gbId = rid; gbSrc = "readme"; }
                }
                string gbUrl = !string.IsNullOrEmpty(gbId) ? ("https://gamebanana.com/mods/" + gbId) : (mapping != null ? mapping.Url : "");
                string displayName = (toml != null && !string.IsNullOrEmpty(toml.DisplayName)) ? toml.DisplayName : folder;
                string installedVer = (toml != null && !string.IsNullOrEmpty(toml.Version)) ? toml.Version : (mapping != null && !string.IsNullOrEmpty(mapping.InstalledVersion) ? mapping.InstalledVersion : (isDisabled ? "Disabled" : "Installed (" + childCount + " item" + (childCount == 1 ? "" : "s") + ")"));

                var shallowFiles = children != null ? ArcModSections.ListShallow(fs, relPath) : new List<string>();
                res.Components.Add(new DetectedComponent
                {
                    Name = displayName,
                    Category = ArcModSections.Classify(shallowFiles, toml, ""),
                    ModFiles = shallowFiles,
                    Path = relPath,
                    Installed = installedVer,
                    Repo = "",
                    UpdateType = subType,
                    Custom = true,
                    IsCosmeticMod = true,
                    IsDisabledPlugin = isDisabled,
                    ModSubType = subType,
                    GameBananaId = gbId,
                    GameBananaUrl = gbUrl,
                    InfoToml = toml,
                    GbMapping = mapping,
                    ModFolder = folder,
                    ModAuthors = toml != null ? (toml.Authors ?? "") : "",
                    GbIdSource = gbSrc
                });
                count++;
            }
            return count;
        }

        // ---------------- Homebrew apps ----------------
        public const string HomebrewUpdateType = "Homebrew - Wi-Fi Push";

        class NroFile { public string Path; public string Name; public long Size; }

        // Normalizes an .nro file name for matching: lower-case, drops ".nro" and surrounding "( )" often added by app stores.
        static string NormNro(string name)
        {
            string n = (name ?? "").Trim().ToLowerInvariant();
            if (n.EndsWith(".nro")) n = n.Substring(0, n.Length - 4);
            n = n.Trim();
            while (n.StartsWith("(") && n.EndsWith(")") && n.Length > 2) n = n.Substring(1, n.Length - 2).Trim();
            return n;
        }

        static bool IsNro(FsEntry f) { return !f.IsDir && !f.Name.StartsWith(".") && f.Name.EndsWith(".nro", StringComparison.OrdinalIgnoreCase); }

        // Reads the NACP title + display version from the NRO asset header (ASET) using small range reads.
        public static bool ReadNroNacp(ISwitchFs fs, string path, out string title, out string version)
        {
            title = ""; version = "";
            try
            {
                var h = fs.ReadRange(path, 0, 0x20);
                if (h == null || h.Length < 0x20 || Encoding.ASCII.GetString(h, 0x10, 4) != "NRO0") return false;
                long size = BitConverter.ToUInt32(h, 0x18);
                var a = fs.ReadRange(path, size, 0x38);
                if (a == null || a.Length < 0x38 || Encoding.ASCII.GetString(a, 0, 4) != "ASET") return false;
                long nacpOff = (long)BitConverter.ToUInt64(a, 0x18);
                long nacpSize = (long)BitConverter.ToUInt64(a, 0x20);
                if (nacpSize < 0x3070) return false;
                var n = fs.ReadRange(path, size + nacpOff, 0x3070);
                if (n == null || n.Length < 0x3070) return false;
                for (int i = 0; i < 16; i++)
                {
                    string t = Utf8Z(n, i * 0x300, 0x200);
                    if (t.Length > 0) { title = t; break; }
                }
                version = Utf8Z(n, 0x3060, 0x10);
                return title.Length > 0 || version.Length > 0;
            }
            catch { return false; }
        }

        static string Utf8Z(byte[] b, int off, int len)
        {
            int end = off;
            while (end < off + len && end < b.Length && b[end] != 0) end++;
            return Encoding.UTF8.GetString(b, off, end - off).Trim();
        }

        static bool HomebrewMatch(CatalogEntry e, NroFile f)
        {
            string fn = NormNro(f.Name);
            foreach (var p in e.Paths)
            {
                string pp = p.Trim().TrimStart('/');
                if (string.Equals(pp, f.Path, StringComparison.OrdinalIgnoreCase)) return true;
            }
            foreach (var n in e.Files) if (NormNro(n) == fn) return true;
            foreach (var pat in e.Patterns)
                if (WildcardMatch(f.Name, pat) || WildcardMatch(fn, NormNro(pat)) || WildcardMatch("(" + fn + ").nro", pat)) return true;
            return false;
        }

        static int ScanHomebrew(ISwitchFs fs, List<CatalogEntry> catalog, ScanResult res)
        {
            var files = new List<NroFile>();
            foreach (var f in fs.List(""))
                if (!f.IsDir && f.Name.Equals("hbmenu.nro", StringComparison.OrdinalIgnoreCase)) files.Add(new NroFile { Path = f.Name, Name = f.Name, Size = f.Size });
            var top = fs.List("switch");
            foreach (var f in top) if (IsNro(f)) files.Add(new NroFile { Path = "switch/" + f.Name, Name = f.Name, Size = f.Size });
            foreach (var d in top)
            {
                if (!d.IsDir || d.Name.StartsWith(".")) continue;   // skips .overlays and hidden folders
                if (d.Name.Equals("disabled", StringComparison.OrdinalIgnoreCase)) continue;   // v1.4.12: scanned separately as Disabled
                foreach (var f in fs.List("switch/" + d.Name))
                    if (IsNro(f)) files.Add(new NroFile { Path = "switch/" + d.Name + "/" + f.Name, Name = f.Name, Size = f.Size });
            }

            var hbCatalog = catalog.Where(e => e.Category == "Homebrew App").ToList();
            var matchedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string atmoVersion = null;

            foreach (var e in hbCatalog)
            {
                var hits = files.Where(f => !matchedFiles.Contains(f.Path) && HomebrewMatch(e, f)).ToList();
                if (hits.Count == 0) continue;
                foreach (var h in hits) matchedFiles.Add(h.Path);
                // Prefer the plain file name over an app-store "(Name).nro" copy for version reading.
                var primary = hits.OrderBy(h => h.Name.StartsWith("(") ? 1 : 0).ThenBy(h => h.Path.Count(ch => ch == '/')).First();
                string title, ver;
                ReadNroNacp(fs, primary.Path, out title, out ver);
                string installed = ver;
                if (e.VersionMode == "atmosphere")
                {
                    if (atmoVersion == null)
                    {
                        atmoVersion = AtmosphereVersion(fs);
                        if (atmoVersion.Length == 0)
                        {
                            // package3 does not always carry a readable version string; reuse the Atmosphère version
                            // recorded in installed_versions.json (same fallback the Atmosphère row uses).
                            string kv;
                            if (ReleaseChecker.LoadKnownVersions().TryGetValue("atmosphere", out kv) && kv != null && Regex.IsMatch(kv, @"\d")) atmoVersion = kv.Trim();
                        }
                    }
                    installed = atmoVersion;
                }
                if (string.IsNullOrEmpty(installed) || !Regex.IsMatch(installed, @"\d")) installed = "installed";
                string where = string.Join(", ", hits.Select(h => h.Path).ToArray());
                if (hits.Count > 1) where += " (" + hits.Count + " copies)";
                string repo = e.Repo, dispName = e.Name, vnote = "";
                // EdiZon.nro may be the original EdiZon or the maintained EdiZon SE fork; tell them apart by the NACP title.
                if (e.Id == "hb-edizon" && title.IndexOf("SE", StringComparison.Ordinal) >= 0 && title.IndexOf("EdiZon", StringComparison.OrdinalIgnoreCase) >= 0)
                { repo = "tomvita/EdiZon-SE"; dispName = "EdiZon SE"; }
                // Breeze's NACP carries an internal label ("Beta 38") that does not match its release tags (betaNNN).
                if (e.Id == "hb-breeze" && Regex.IsMatch(ver, @"^Beta\s*\d+$", RegexOptions.IgnoreCase) && !Regex.IsMatch(ver, @"\d{3}"))
                { vnote = "Breeze stores an internal label (" + ver + ") instead of its release version."; installed = "installed"; }
                res.Components.Add(new DetectedComponent
                {
                    Entry = e, Name = dispName, Category = "Homebrew App", Path = where, Installed = installed.TrimEnd('+'),
                    Repo = repo, UpdateType = e.UpdateType.Length > 0 ? e.UpdateType : HomebrewUpdateType,
                    Disabled = !e.Enabled, Custom = e.Custom,
                    BundledWith = e.VersionMode == "atmosphere" ? "Atmosphère" : "", VersionNote = vnote
                });
            }

            // Unrecognized homebrew .nro files -> Custom / Local (use the NACP title when available)
            var seenCustom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                if (matchedFiles.Contains(f.Path)) continue;
                string title, ver;
                ReadNroNacp(fs, f.Path, out title, out ver);
                string label = title.Length > 0 && !title.Equals(NormNro(f.Name), StringComparison.OrdinalIgnoreCase) ? title + " (" + f.Name + ")" : f.Name;
                string key = NormNro(f.Name);
                if (!seenCustom.Add(key)) continue;
                var dupes = files.Where(x => !matchedFiles.Contains(x.Path) && NormNro(x.Name) == key).Select(x => x.Path).ToList();
                res.Components.Add(new DetectedComponent
                {
                    Name = label + " (Custom / Local)", Category = "Homebrew App", Path = string.Join(", ", dupes.ToArray()),
                    Installed = (ver.Length > 0 && Regex.IsMatch(ver, @"\d")) ? ver : "installed",
                    UpdateType = HomebrewUpdateType, Custom = true
                });
            }
            return files.Count;
        }

        // Chooses the source based on settings. mode override: null = use settings.
        // v1.7.24: the main app already connected during its scan — reuse that target in
        // dialogs (Push Updates etc.) instead of re-running discovery and making the user wait.
        static ISwitchFs cachedSource; static string cachedKind = "", cachedKey = ""; static DateTime cachedAt;
        static ISwitchFs CacheSource(ISwitchFs fs, string kind, string key)
        {
            if (fs != null) { cachedSource = fs; cachedKind = kind; cachedKey = key; cachedAt = DateTime.UtcNow; }
            return fs;
        }
        public static void ForgetCachedSource() { cachedSource = null; cachedKind = ""; cachedKey = ""; }
        // v2.2.1: the target the main scan already connected to (read-only use by Link Source scans).
        public static ISwitchFs CachedSourceV221 { get { return cachedSource; } }
        public static string CachedKindV221 { get { return cachedKind ?? ""; } }

        public static ISwitchFs OpenSource(AppSettings s, string modeOverride, List<string> log, out string kind)
        {
            var emuV200 = EmulatorModeV200.Active;   // v2.0.0: Emulator Mode always uses the emulator's virtual SD card
            if (emuV200 != null)
            {
                if (!Directory.Exists(emuV200.SdRoot)) { kind = ""; log.Add("The emulator folder " + emuV200.SdRoot + " is missing."); return null; }
                kind = "sd";
                log.Add("Using " + emuV200.Name + " emulator folder " + emuV200.SdRoot + ".");
                return new LocalSdFs(emuV200.SdRoot);
            }
            string mode = (modeOverride ?? s.ConnectionMode ?? "auto").ToLowerInvariant();
            kind = "";
            string cacheKey = mode + "|" + (s.SdDrive ?? "") + "|" + (s.FtpHost ?? "") + "|" + s.FtpPort;
            if (cachedSource != null && cachedKey == cacheKey && (DateTime.UtcNow - cachedAt).TotalMinutes < 30)
            {
                var sd = cachedSource as LocalSdFs;
                var usbCachedV210 = cachedSource as RemoteUsbFsV210;   // v2.1.0
                if (usbCachedV210 != null ? usbCachedV210.Alive() : (sd == null || LocalSdFs.LooksLikeSwitchSd(sd.RootPath)))
                {
                    kind = cachedKind;
                    log.Add("Reusing the already-connected target: " + cachedSource.Describe() + ".");
                    return cachedSource;
                }
                ForgetCachedSource();
            }
            // v1.5.1: honour (or ask for) the user's choice when several Switch sources are available at once.
            {
                string chosenKind;
                var chosen = SwitchTargetPickerV151.TryOpenChosen(s, modeOverride, log, out chosenKind);
                if (chosen != null) { kind = chosenKind; return CacheSource(chosen, kind, cacheKey); }
            }
            if (mode == "auto")
            {
                // v2.1.0: Auto priority: Direct SD Card > USB Bridge (Home Menu) > MTP (Sphaira / DBI) > Wi-Fi FTP.
                var sdAuto = new List<string>();
                if (s.SdDrive.Length > 0 && LocalSdFs.LooksLikeSwitchSd(s.SdDrive)) sdAuto.Add(s.SdDrive);
                else sdAuto.AddRange(LocalSdFs.FindSwitchSdDrives());
                if (sdAuto.Count > 0) { kind = "sd"; log.Add("Using SD card drive " + sdAuto[0] + "."); return CacheSource(new LocalSdFs(sdAuto[0]), kind, cacheKey); }
                string usbKindV210;
                var usbAutoV210 = UsbConnectionsV210.FindBest(out usbKindV210);
                if (usbAutoV210 != null) { kind = usbKindV210; log.Add("Switch found over " + usbAutoV210.Describe() + "."); return CacheSource(usbAutoV210, kind, cacheKey); }
                var ftpAuto = SwitchConnector.FindFtp(s, log);
                if (ftpAuto != null) { kind = "ftp"; return CacheSource(ftpAuto, kind, cacheKey); }
                return null;
            }
            if (mode == "sd")
            {
                var drives = new List<string>();
                if (s.SdDrive.Length > 0 && LocalSdFs.LooksLikeSwitchSd(s.SdDrive)) drives.Add(s.SdDrive);
                else drives.AddRange(LocalSdFs.FindSwitchSdDrives());
                if (drives.Count > 0)
                {
                    kind = "sd";
                    log.Add("Using SD card drive " + drives[0] + (drives.Count > 1 ? " (also found: " + string.Join(", ", drives.Skip(1).ToArray()) + ")" : "") + ".");
                    return CacheSource(new LocalSdFs(drives[0]), kind, cacheKey);
                }
                if (mode == "sd") { log.Add("No Switch SD card drive found" + (s.SdDrive.Length > 0 ? " at " + s.SdDrive : "") + "."); return null; }
            }
            if (mode == "ftp" || mode == "auto")
            {
                var ftp = SwitchConnector.FindFtp(s, log);
                if (ftp != null) { kind = "ftp"; return CacheSource(ftp, kind, cacheKey); }
            }
            return null;
        }
    }

    // v1.2.3: status of "asset" catalog components (a single release file placed at target_path, e.g. geoip.bin).
    // Freshness is judged by SHA-256: the digest GitHub shows on the public release assets page vs. the file on the SD card.
    public static class AssetStatus
    {
        public class RemoteAsset { public string Tag = "", Url = "", Sha256 = ""; public long Size = -1; }
        static readonly Dictionary<string, RemoteAsset> Cache = new Dictionary<string, RemoteAsset>(StringComparer.OrdinalIgnoreCase);

        public static RemoteAsset Latest(string repo, string asset)
        {
            string key = repo + "|" + asset;
            lock (Cache) { RemoteAsset c; if (Cache.TryGetValue(key, out c)) return c; }
            var ra = new RemoteAsset();
            ra.Tag = OfflineBundle.LatestTag(repo);
            if (ra.Tag.Length == 0) ra.Tag = ReleaseChecker.Latest(repo)[0];
            if (ra.Tag.Length > 0)
            {
                ra.Url = OfflineBundle.AssetUrls(repo, ra.Tag).FirstOrDefault(u => string.Equals(OfflineBundle.AssetName(u), asset, StringComparison.OrdinalIgnoreCase)) ?? "";
                if (ra.Url.Length > 0)
                {
                    try
                    {
                        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                        var req = (HttpWebRequest)WebRequest.Create("https://github.com/" + repo + "/releases/expanded_assets/" + Uri.EscapeDataString(ra.Tag));
                        req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion; req.Timeout = 20000;
                        string html;
                        using (var r = req.GetResponse()) using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) html = sr.ReadToEnd();
                        int i = html.IndexOf("/releases/download/" + ra.Tag + "/" + asset + "\"", StringComparison.OrdinalIgnoreCase);
                        if (i >= 0)
                        {
                            var m = Regex.Match(html.Substring(i, Math.Min(6000, html.Length - i)), "sha256:([0-9a-fA-F]{64})");
                            if (m.Success) ra.Sha256 = m.Groups[1].Value.ToLowerInvariant();
                        }
                    }
                    catch { }
                }
            }
            lock (Cache) { Cache[key] = ra; }
            return ra;
        }

        public static string Sha256Of(byte[] b)
        {
            using (var h = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
        }

        public static void Apply(ComponentRow row, DetectedComponent c, bool queryGitHub)
        {
            var e = c.Entry;
            row.UpdateType = c.UpdateType;
            row.Latest = "—";
            if (c.NotInstalled)
            {
                row.OnSwitch = "no";
                row.Installed = "Not installed";
                if (e.Repo.Length == 0) { row.Status = "Not installed"; row.StatusKind = "unknown"; row.Compat = "No public release source"; return; }
                row.Status = "Update available"; row.StatusKind = "update";
                if (queryGitHub) { var r0 = Latest(e.Repo, e.Asset); if (r0.Tag.Length > 0) row.Latest = r0.Tag; }
                row.Compat = e.Asset + " is missing at sd:/" + e.TargetPath + " — install it with Push Updates to Switch or the offline SD bundle";
                return;
            }
            row.OnSwitch = "yes";
            string sizeTxt = c.Size >= 0 ? " (" + (c.Size / 1048576.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " MiB)" : "";
            row.Installed = "Installed" + sizeTxt;
            if (!queryGitHub) { row.Status = "Detected"; row.StatusKind = "none"; row.Compat = "Run Check for Updates to compare with GitHub"; return; }
            var ra = Latest(e.Repo, e.Asset);
            if (ra.Tag.Length == 0) { row.Latest = "ERROR"; row.Status = "GitHub error"; row.StatusKind = "error"; row.Compat = "GitHub check failed — re-run Check for Updates"; return; }
            row.Latest = ra.Tag;
            if (ra.Url.Length == 0) { row.Status = "Installed"; row.StatusKind = "ok"; row.Compat = "Installed at sd:/" + e.TargetPath + "; the latest release has no " + e.Asset + " asset to compare"; return; }
            string local = ra.Sha256;
            string onSd = LocalHash(c);
            if (local.Length > 0 && onSd.Length > 0)
            {
                if (local == onSd) { row.Status = "Up to date"; row.StatusKind = "ok"; row.Compat = "sd:/" + e.TargetPath + " matches " + e.Asset + " from " + ra.Tag + " (SHA-256)"; }
                else { row.Status = "Update available"; row.StatusKind = "update"; row.Compat = "sd:/" + e.TargetPath + " differs from " + e.Asset + " in " + ra.Tag + " — update it to keep the data fresh"; }
                return;
            }
            if (onSd.Length == 0 && c.Size == 0)
            {
                row.Status = "Update available"; row.StatusKind = "update"; row.Compat = "sd:/" + e.TargetPath + " is empty"; return;
            }
            row.Status = "Installed"; row.StatusKind = "ok"; row.Compat = "Installed at sd:/" + e.TargetPath + "; could not compare with " + ra.Tag;
        }

        static string LocalHash(DetectedComponent c) { return c.Sha256 ?? ""; }
    }

    // ---------------- GitHub release check for scanned components ----------------
    public static class ReleaseChecker
    {
        static readonly Dictionary<string, string[]> Cache = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        public static string[] Latest(string repo)
        {
            lock (Cache) { string[] c; if (Cache.TryGetValue(repo, out c)) return c; }
            string[] result;
            try
            {
                {
                    string j = GitHubApiCacheV169.GetString("https://api.github.com/repos/" + repo + "/releases/latest");   // v1.6.9
                    result = new[] { JsonLite.Str(j, "tag_name"), JsonLite.Str(j, "html_url"), "" };
                }
            }
            catch (Exception ex)
            {
                // API unavailable or rate-limited (HTTP 403): fall back to the public releases/latest redirect,
                // whose Location header ends in /releases/tag/<tag>. Does not count against the API rate limit.
                result = new[] { "", "", ex.Message };
                try
                {
                    var req2 = (HttpWebRequest)WebRequest.Create("https://github.com/" + repo + "/releases/latest");
                    req2.UserAgent = "SwitchAutoUpdater"; req2.AllowAutoRedirect = false; req2.Timeout = 15000;
                    string loc = null;
                    try { using (var r2 = req2.GetResponse()) loc = r2.Headers["Location"]; }
                    catch (WebException we) { if (we.Response != null) loc = we.Response.Headers["Location"]; }
                    if (!string.IsNullOrEmpty(loc))
                    {
                        int ti = loc.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                        if (ti >= 0)
                        {
                            string tag = Uri.UnescapeDataString(loc.Substring(ti + "/releases/tag/".Length)).Trim('/');
                            if (tag.Length > 0) result = new[] { tag, loc.StartsWith("http") ? loc : "https://github.com" + loc, "" };
                        }
                    }
                }
                catch { }
            }
            if (result[0].Length == 0)
            {
                // Repos without GitHub releases (tags only, e.g. archived projects): use the newest tag from the public tags page.
                try
                {
                    var req3 = (HttpWebRequest)WebRequest.Create("https://github.com/" + repo + "/tags");
                    req3.UserAgent = "SwitchAutoUpdater"; req3.Timeout = 15000;
                    using (var r3 = req3.GetResponse())
                    using (var sr3 = new StreamReader(r3.GetResponseStream()))
                    {
                        string html = sr3.ReadToEnd();
                        var mt = Regex.Match(html, "/releases/tag/([^\"?#]+)");
                        if (!mt.Success) mt = Regex.Match(html, "/" + Regex.Escape(repo) + @"/archive/refs/tags/([^""?#]+)\.(?:zip|tar\.gz)", RegexOptions.IgnoreCase);
                        if (mt.Success)
                        {
                            string tag = Uri.UnescapeDataString(mt.Groups[1].Value);
                            result = new[] { tag, "https://github.com/" + repo + "/releases/tag/" + tag, "" };
                        }
                    }
                }
                catch { }
            }
            lock (Cache) { Cache[repo] = result; }
            return result;
        }

        static readonly Dictionary<string, string> VersionJsonCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string LatestFromVersionJson(string url, string key)
        {
            string ck = url + "|" + key;
            lock (VersionJsonCache) { string v; if (VersionJsonCache.TryGetValue(ck, out v)) return v; }
            string got = "";
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchAutoUpdater"; req.Timeout = 15000;
                using (var r = req.GetResponse())
                using (var sr = new StreamReader(r.GetResponseStream()))
                    got = JsonLite.Str(sr.ReadToEnd(), key).Trim();
            }
            catch { got = ""; }
            lock (VersionJsonCache) { VersionJsonCache[ck] = got; }
            return got;
        }

        static int[] Parts(string v)
        {
            var m = Regex.Match(v ?? "", @"(\d+(?:\.\d+)*)");
            if (!m.Success) return null;
            return m.Groups[1].Value.Split('.').Select(x => { int n; int.TryParse(x, out n); return n; }).ToArray();
        }
        // Date-style versions such as JKSV "12.02.2025" (installed NACP) vs "12/02/2025" (release tag): compare as dates.
        static DateTime? AsDate(string v)
        {
            var m = Regex.Match((v ?? "").Trim().TrimStart('v', 'V'), @"^(\d{1,2})[./-](\d{1,2})[./-](\d{4})$");
            if (!m.Success) return null;
            try { return new DateTime(int.Parse(m.Groups[3].Value), int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)); }
            catch { return null; }
        }

        public static int? Compare(string a, string b)
        {
            var da = AsDate(a); var db = AsDate(b);
            if (da != null && db != null) return DateTime.Compare(da.Value, db.Value);
            var pa = Parts(a); var pb = Parts(b);
            if (pa == null || pb == null) return null;
            // Same digits in the same order but different dot placement (NX-Shell NACP "4.0.1" vs tag "4.01") = same version.
            string rawA = Regex.Match(a ?? "", @"\d+(?:\.\d+)*").Value.Replace(".", ""), rawB = Regex.Match(b ?? "", @"\d+(?:\.\d+)*").Value.Replace(".", "");
            if (rawA.Length > 0 && rawA == rawB && (a ?? "").Contains(".") && (b ?? "").Contains(".")) return 0;
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                int x = i < pa.Length ? pa[i] : 0, y = i < pb.Length ? pb[i] : 0;
                if (x != y) return x < y ? -1 : 1;
            }
            return 0;
        }

        public static List<ComponentRow> BuildRows(ScanResult scan, Dictionary<string, string> knownVersions, bool queryGitHub, List<string> log)
        {
            var rows = new List<ComponentRow>();
            SourceLinks.ApplyOverridesToScan(scan);   // v1.4.8: custom_sources.json links override catalog repos
            foreach (var c in scan.Components)
            {
                if (c.Disabled) continue;
                var row = new ComponentRow();
                row.Component = c.Name;
                row.Category = c.Category;
                row.SwitchPath = c.Path ?? "";
                row.CatalogId = c.Entry != null ? c.Entry.Id : "";
                row.Repo = c.Repo ?? "";
                row.Asset = c.Entry != null ? c.Entry.Asset : "";
                row.TargetPath = c.Entry != null ? c.Entry.TargetPath : "";
                row.IsCosmeticMod = c.IsCosmeticMod;
                if (!c.IsCosmeticMod && c.Category == "Smash Plugin")   // v1.4.14: Smash plugin linked to GameBanana
                {
                    try
                    {
                        GbModMapping pm;
                        if (GameBananaClient.LoadMappings().TryGetValue(GbLinkHelper.FolderOf(row), out pm) && pm != null && !string.IsNullOrEmpty(pm.ModId))
                        {
                            row.GameBananaId = pm.ModId;
                            row.GameBananaUrl = !string.IsNullOrEmpty(pm.Url) ? pm.Url : "https://gamebanana.com/mods/" + pm.ModId;
                        }
                    }
                    catch { }
                }
                row.GbInfoToml = c.InfoToml;   // v1.3.10
                row.IsDisabled = c.IsDisabledPlugin || c.DisabledByUser;   // v1.4.12
                row.GameBananaId = c.GameBananaId ?? "";
                row.GameBananaUrl = c.GameBananaUrl ?? "";
                // v2.2.20: keep the GameBanana link of Smash plugins (it was overwritten by the empty component id above).
                if (!c.IsCosmeticMod && c.Category == "Smash Plugin" && row.GameBananaId.Length == 0)
                {
                    try
                    {
                        GbModMapping pm2;
                        if (GameBananaClient.LoadMappings().TryGetValue(GbLinkHelper.FolderOf(row), out pm2) && pm2 != null && !string.IsNullOrEmpty(pm2.ModId))
                        {
                            row.GameBananaId = pm2.ModId;
                            row.GameBananaUrl = !string.IsNullOrEmpty(pm2.Url) ? pm2.Url : "https://gamebanana.com/mods/" + pm2.ModId;
                        }
                    }
                    catch { }
                }
                row.ModSubType = c.ModSubType ?? "";

                if (c.IsCosmeticMod)
                {
                    row.OnSwitch = "yes";
                    row.UpdateType = "Wi-Fi Push";   // v1.4.12: consistent Update Type across all mods (mod subtype stays in Category/ModSubType)
                    if (c.IsDisabledPlugin && (!DisabledModsV2223.UpdateDisabledToo || string.IsNullOrEmpty(c.GameBananaId)))
                    {
                        row.Installed = "Disabled"; row.Latest = "—"; row.Status = "Disabled"; row.StatusKind = "none";
                        row.Compat = "Cosmetic mod in /" + row.SwitchPath;
                        rows.Add(row); continue;
                    }
                    string gbId = c.GameBananaId ?? "";
                    GbMatchResult match = null;
                    if (queryGitHub && gbId.Length == 0)
                    {
                        // v1.3.5: smarter discovery - cleaned titles, author boost, ranked candidates (cached per scan session).
                        match = GameBananaDiscovery.FindCandidates(c.ModFolder, c.Name, c.ModAuthors, true);
                        if (match.AutoLinkId.Length > 0)
                        {
                            gbId = match.AutoLinkId;
                            row.GameBananaId = gbId;
                            row.GameBananaUrl = "https://gamebanana.com/mods/" + gbId;
                            if (log != null) log.Add("GameBanana auto-linked /ultimate/mods/" + c.ModFolder + " -> #" + gbId + " (" + match.AutoLinkReason + ").");
                        }
                    }
                    if (queryGitHub && gbId.Length > 0)
                    {
                        scan.QueriedRepos.Add("gamebanana:" + gbId);
                        var prof = GameBananaClient.FetchProfile(gbId, true);
                        string instDisp, latDisp, stText, stKind;
                        GameBananaClient.EvaluateStatus(prof, c.InfoToml, c.GbMapping, out instDisp, out latDisp, out stText, out stKind);
                        row.Installed = instDisp;
                        row.Latest = latDisp;
                        row.Status = stText;
                        row.StatusKind = stKind;
                        row.GameBananaUrl = prof != null ? prof.ProfileUrl : ("https://gamebanana.com/mods/" + gbId);
                        row.Compat = prof != null ? ("GameBanana: " + prof.Name + " (#" + prof.ModId + ")") : ("GameBanana #" + gbId);
                        if (prof != null && (prof.Files.Count > 1 || (c.GbMapping != null && c.GbMapping.Upload != null)))
                        {
                            try
                            {
                                var savedMapV2218 = UploadMatchV2218.GetMapping(GbLinkHelper.FolderOf(row));
                                if (savedMapV2218 != null && savedMapV2218.ModId == gbId)
                                {
                                    UploadLinkV2218 shownV2218 = savedMapV2218.Upload;
                                    if (!Program.SelfTestRunV1422 || UploadMatchV2218.UploadsHookForTest != null)
                                    {
                                        var resolvedV2218 = UploadMatchV2218.Resolve(savedMapV2218, prof, false);
                                        if (resolvedV2218.Options.Count > 0)
                                        {
                                            shownV2218 = resolvedV2218.Link;
                                            var latestV2218 = UploadMatchV2218.GetMapping(savedMapV2218.Folder);
                                            if (latestV2218 != null && latestV2218.ModId == gbId
                                                && ((latestV2218.Upload == null && savedMapV2218.Upload == null)
                                                    || (latestV2218.Upload != null && savedMapV2218.Upload != null && latestV2218.Upload.Encode() == savedMapV2218.Upload.Encode()))
                                                && (savedMapV2218.Upload == null || savedMapV2218.Upload.Encode() != shownV2218.Encode()))
                                                UploadMatchV2218.SaveLink(savedMapV2218.Folder, gbId, shownV2218);
                                        }
                                    }
                                    if (shownV2218 != null)
                                    {
                                        row.Compat = "GameBanana: " + UploadMatchV2218.DisplayLink(prof.Name, shownV2218) + " (#" + prof.ModId + ")";
                                        if (shownV2218.LegacyUnresolvedV2225 || shownV2218.Status == "pending")
                                            UploadMatchV2218.QueueLegacyUploadCheckV2225(savedMapV2218.Folder, gbId);
                                    }
                                }
                            }
                            catch { }
                        }
                        SafetyClassifier.ApplyToRow(row, c.ModFiles, prof != null ? prof.IsWifiSafe : (bool?)null);
                        SourceMissingV2219.ApplyAfterUpdateCheck(row, gbId, prof, c.GbMapping);   // v2.2.19
                    }
                    else
                    {
                        row.Installed = c.Installed;
                        if (gbId.Length > 0)
                        {
                            row.Latest = "GB #" + gbId;
                        }
                        else
                        {
                            // v1.3.5: unlinked cosmetic mods show "Unknown" / "Unknown (N)" instead of "Local".
                            if (match == null) match = GameBananaDiscovery.FindCandidates(c.ModFolder, c.Name, c.ModAuthors, false);
                            row.LikelyCandidates = match.Candidates ?? new List<GbSearchCandidate>();
                            row.CandidateQueries = match.Queries ?? new List<string>();
                            row.ModAuthors = c.ModAuthors ?? "";
                            row.ModFolder = c.ModFolder ?? "";
                            row.Latest = row.LikelyCandidates.Count > 0 ? ("Unknown (" + row.LikelyCandidates.Count + ")") : "Unknown";
                            row.LatestTip = match.Offline && queryGitHub ? "GameBanana could not be reached. Click Update to link a GameBanana URL manually." : GameBananaDiscovery.CandidatesTooltip(row.LikelyCandidates);
                        }
                        row.Status = "Installed"; row.StatusKind = "ok";
                        row.Compat = "Cosmetic mod in /" + row.SwitchPath + " — click Update to link GameBanana or replace from PC";
                        if (gbId.Length == 0 && row.LikelyCandidates != null && row.LikelyCandidates.Count > 0)
                            row.Compat = row.LikelyCandidates.Count + " likely GameBanana match" + (row.LikelyCandidates.Count == 1 ? "" : "es") + " — click Match to review & link";
                    }
                    rows.Add(row); continue;
                }

                if (c.IsDisabledPlugin && (!DisabledModsV2223.UpdateDisabledToo || c.Custom || string.IsNullOrEmpty(c.Repo)))
                {
                    row.Installed = "Disabled"; row.Latest = "—"; row.Status = "Disabled"; row.StatusKind = "none";
                    row.UpdateType = "Wi-Fi Push"; row.OnSwitch = "yes";
                    row.Compat = "In skyline/plugins/temporarily disabled/ — click Uninstall to remove";
                    if (c.Entry != null && !string.IsNullOrEmpty(c.Repo))
                        row.Compat = "In skyline/plugins/temporarily disabled/ — source " + c.Repo + ". Disabled plugins stay disabled.";
                    rows.Add(row); continue;
                }
                string installed = c.Installed;
                if ((installed == "installed" || installed.Length == 0) && knownVersions != null)
                {
                    string kv;
                    if (knownVersions.TryGetValue(Norm(c.Name), out kv) && kv.Length > 0) installed = kv;
                }
                row.UpdateType = c.UpdateType;
                row.OnSwitch = "yes";
                row.Latest = "—";

                // Known-version hint (may carry bundled/custom wording such as "bundled (Online Deluxe v1.4.3)").
                string hint = "";
                if (knownVersions != null) { string kv; if (knownVersions.TryGetValue(Norm(c.Name), out kv)) hint = kv ?? ""; }
                if ((installed == "installed" || installed.Length == 0) && hint.Length > 0 && HasDigits(hint) && !IsUnversionedText(hint)) installed = hint;

                bool unversioned = IsUnversionedText(installed) || !HasDigits(installed);
                string label, why;
                DescribeUnversioned(c, installed, hint, out label, out why);
                if (c.BundledWith.Length > 0 && unversioned) { label = "Bundled (" + c.BundledWith + ")"; why = "Bundled with " + c.BundledWith + " — updated together with " + c.BundledWith + "."; }
                if (c.BundledWith.Length > 0 && !unversioned) { label = installed; }
                if (c.VersionNote.Length > 0) { label = "Installed (no version tag)"; why = c.VersionNote; unversioned = true; }

                if (c.Entry != null && c.Entry.IsAssetComponent)
                {
                    // v1.2.3: data file shipped as a named release asset (e.g. MoonyDetect GeoIP DB: geoip.bin -> ultimate/moonydetect/geoip.bin).
                    if (queryGitHub && !string.IsNullOrEmpty(c.Repo)) scan.QueriedRepos.Add(c.Repo);
                    AssetStatus.Apply(row, c, queryGitHub);
                    rows.Add(row); continue;
                }
                if (c.Custom)
                {
                    row.Installed = unversioned ? (c.Category == "Homebrew App" ? "Installed (no version tag)" : "Custom / Local") : installed;
                    row.Status = "Custom / Local"; row.StatusKind = "bundled";
                    row.Compat = "Not in sources_catalog.json — add it in Settings to track updates";
                    rows.Add(row); continue;
                }
                if (c.Repo.Length == 0)
                {
                    if (c.Category == "Homebrew App" && unversioned) label = "Installed (no version tag)";
                    row.Installed = unversioned ? label : installed;
                    row.Status = "Bundled / Custom"; row.StatusKind = "bundled"; row.Latest = "n/a";
                    row.Compat = why.Replace("Installed, but no version tag could be read from disk.", "No public GitHub release source — nothing to compare.");
                    if (!unversioned) row.Compat = "No public GitHub release source — nothing to compare.";
                    rows.Add(row); continue;
                }
                row.Installed = unversioned ? label : installed;
                if (!queryGitHub) { row.Status = "Detected"; row.StatusKind = "none"; row.Compat = "Run Check for Updates to compare with GitHub"; rows.Add(row); continue; }
                scan.QueriedRepos.Add(c.Repo);
                // v1.7.45: entries with version_url compare against that JSON (e.g. overlay repo
                // version.json), never the repo release tag. Fetch failure = unknown, no prompt.
                var rel = c.Entry != null && c.Entry.VersionUrl.Length > 0
                    ? new[] { LatestFromVersionJson(c.Entry.VersionUrl, c.Entry.VersionJsonKey), "https://github.com/" + c.Repo, "" }
                    : Latest(c.Repo);
                if (c.Entry != null && c.Entry.VersionUrl.Length > 0 && rel[0].Length == 0)
                { row.Latest = "—"; row.Status = "Installed"; row.StatusKind = "ok"; row.Compat = "Latest version could not be checked — no update prompt until it can."; rows.Add(row); continue; }
                if (rel[0].Length == 0) { row.Latest = "ERROR"; row.Status = "GitHub error"; row.StatusKind = "error"; row.Compat = "GitHub check failed — re-run Check for Updates"; rows.Add(row); continue; }
                row.Latest = rel[0];
                if (unversioned)
                {
                    row.Status = "Bundled / Custom"; row.StatusKind = "bundled";
                    row.Compat = why + " Latest release: " + rel[0] + " — compare manually before changing it.";
                    rows.Add(row); continue;
                }
                var cmp = Compare(installed, rel[0]);
                if (cmp == null) { row.Status = "Bundled / Custom"; row.StatusKind = "bundled"; row.Compat = "No version tag to compare — verify manually before any update"; }
                else if (cmp < 0) { row.Status = "Update available"; row.StatusKind = "update"; row.Compat = c.Category == "Homebrew App" ? "Homebrew app — check firmware / Atmosphère compatibility in the release notes before updating" : "Check firmware / Atmosphère + cross-plugin ABI compatibility before updating"; }
                else if (cmp == 0) { row.Status = "Up to date"; row.StatusKind = "ok"; row.Compat = "—"; }
                else { row.Status = "Installed newer than latest release"; row.StatusKind = "ok"; row.Compat = "—"; }
                rows.Add(row);
            }
            CompanionBundling.ApplyToRows(rows, scan, queryGitHub);
            PostPushState.Apply(rows, scan, queryGitHub);   // v1.4.7: pushed tag/SHA-256 records + pending reboot
            SourceLinks.ApplyToRows(rows, scan, queryGitHub);   // v1.4.8: linked / bundled sources + Link Source… action
            LinkedStatusRule.Apply(rows);   // v1.4.12: unlinked -> Installed, linked with no newer update -> Up to date
            if (queryGitHub) SourceMissingV2219.ApplyToPluginRowsV2220(rows);   // v2.2.20: Smash plugins linked to GameBanana
            DisableToggle.ApplyDisabledStatuses(rows, scan);   // v1.4.12: user-disabled items show Disabled
            // v1.4.15: populate Wi-Fi Safe (Smash Mods) / Online Risk (Switch Mods) on every row
            var modFilesByPath = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (scan != null && scan.Components != null)
            {
                foreach (var dc in scan.Components)
                    if (dc != null && dc.ModFiles != null && !string.IsNullOrEmpty(dc.Path))
                        modFilesByPath[dc.Path] = dc.ModFiles;
            }
            foreach (var r in rows)
            {
                if (r == null || !string.IsNullOrEmpty(r.SafetyLabel)) continue;
                List<string> mf = null;
                if (!string.IsNullOrEmpty(r.SwitchPath)) modFilesByPath.TryGetValue(r.SwitchPath, out mf);
                SafetyClassifier.ApplyToRow(r, mf, null);
            }
            if (EmulatorModeV200.On) foreach (var r in rows) EmulatorModeV200.Decorate(r);   // v2.0.0
            return rows;
        }

        static bool HasDigits(string s) { return !string.IsNullOrEmpty(s) && Regex.IsMatch(s, @"\d"); }

        static bool IsUnversionedText(string s)
        {
            if (string.IsNullOrEmpty(s)) return true;
            string t = s.Trim().ToLowerInvariant();
            return t == "installed" || t.StartsWith("unknown") || t.StartsWith("bundled") || t.StartsWith("custom") || t == "n/a";
        }

        // Human-readable label + explanation for binaries without a readable version tag.
        static void DescribeUnversioned(DetectedComponent c, string installed, string hint, out string label, out string why)
        {
            string all = ((installed ?? "") + " " + (hint ?? "") + " " + (c.Entry != null ? c.Entry.Note : "")).ToLowerInvariant();
            string id = c.Entry != null ? c.Entry.Id : "";
            if (id == "horizon-oc" || all.Contains("online deluxe"))
            {
                label = "Bundled (Online Deluxe)";
                why = "Bundled with SSBU Online Deluxe v1.4.3 — no standalone version tag on disk.";
                return;
            }
            if (id == "imgui-smash" || all.Contains("ultimate latency"))
            {
                label = "Bundled (Ultimate Latency)";
                why = "Custom build bundled with Ultimate Latency — no standalone version tag on disk.";
                return;
            }
            if (all.Contains("bundled"))
            {
                label = "Custom / Bundled";
                why = "Bundled build — no standalone version tag on disk.";
                return;
            }
            if (all.Contains("custom"))
            {
                label = "Custom / Bundled";
                why = "Custom build — no version tag on disk to compare with releases.";
                return;
            }
            label = "Installed (no version tag)";
            why = "Installed, but no version tag could be read from disk.";
        }

        public static string Norm(string n)
        {
            n = (n ?? "").Trim().ToLowerInvariant().Replace("\u00e8", "e");
            if (n == "hekate") n = "hekate / nyx";
            if (n == "ultrahand-overlay") n = "ultrahand overlay";
            return n;
        }

        // Optional local version hints (installed_versions.json), used only when the scan cannot read a version.
        public static Dictionary<string, string> LoadKnownVersions()
        {
            var d = new Dictionary<string, string>();
            try
            {
                string p = EmulatorModeV200.StatePath("installed_versions.json", Path.Combine(Program.BaseDir, "installed_versions.json"));
                if (!File.Exists(p)) return d;
                foreach (var o in JsonLite.Objects(File.ReadAllText(p), "components"))
                {
                    string n = Norm(JsonLite.Str(o, "name"));
                    string v = JsonLite.Str(o, "installed");
                    if (n.Length > 0 && !d.ContainsKey(n)) d[n] = v;
                }
            }
            catch { }
            return d;
        }
    }

    // Remote manifest -> sources_catalog.json (repo changes, new components).
    public static class CatalogSync
    {
        public static int Apply(string manifestJson, List<string> log)
        {
            var cat = Catalog.Load();
            var objs = JsonLite.Objects(manifestJson, "components");
            if (objs.Count == 0) { log.Add("Sources manifest: no components list found; catalog unchanged."); return 0; }
            int changes = 0;
            foreach (var mo in objs)
            {
                string id = JsonLite.Str(mo, "id");
                string name = JsonLite.Str(mo, "name");
                if (id.Length == 0 && name.Length == 0) continue;
                var hit = cat.FirstOrDefault(c => (id.Length > 0 && string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) ||
                                                  (name.Length > 0 && ReleaseChecker.Norm(c.Name) == ReleaseChecker.Norm(name)));
                string repo = JsonLite.Str(mo, "repo");
                var gh = Regex.Match(repo, @"github\.com/([^/]+)/([^/#?]+)", RegexOptions.IgnoreCase);
                if (gh.Success) repo = gh.Groups[1].Value + "/" + gh.Groups[2].Value.Replace(".git", "");
                if (hit != null)
                {
                    if (JsonLite.Has(mo, "repo") && !string.Equals(hit.Repo, repo, StringComparison.OrdinalIgnoreCase))
                    {
                        log.Add("Sources manifest: " + hit.Name + " repo " + (hit.Repo.Length == 0 ? "(none)" : hit.Repo) + " -> " + (repo.Length == 0 ? "(none)" : repo));
                        hit.Repo = repo; changes++;
                    }
                }
                else
                {
                    var e = new CatalogEntry();
                    e.Id = id.Length > 0 ? id : name.ToLowerInvariant().Replace(" ", "-");
                    e.Name = name.Length > 0 ? name : id;
                    e.Category = JsonLite.Str(mo, "category"); if (e.Category.Length == 0) e.Category = "Smash Plugin";
                    e.Repo = repo;
                    e.UpdateType = JsonLite.Str(mo, "update_type");
                    int di = mo.IndexOf("\"detect\"", StringComparison.Ordinal);
                    string det = di >= 0 ? mo.Substring(di) : mo;
                    e.TitleId = JsonLite.Str(det, "title_id").ToUpperInvariant();
                    e.Files = JsonLite.Arr(det, "files");
                    e.Patterns = JsonLite.Arr(det, "patterns");
                    e.Paths = JsonLite.Arr(det, "paths");
                    e.ToolboxNames = JsonLite.Arr(det, "toolbox_names");
                    e.VersionMode = "unknown";
                    e.Asset = JsonLite.Str(mo, "asset");
                    e.TargetPath = JsonLite.Str(mo, "target_path").Replace('\\', '/').TrimStart('/');
                    e.Note = "added from remote sources manifest";
                    cat.Add(e); changes++;
                    log.Add("Sources manifest: added new catalog component " + e.Name + " (" + (repo.Length == 0 ? "no repo" : repo) + ")");
                }
            }
            // v1.2.0: latest official Switch firmware / SSBU versions from the remote manifest.
            var moff = Regex.Match(manifestJson, "\"official_versions\"\\s*:\\s*\\{[^}]*\\}");
            if (moff.Success && File.Exists(Catalog.Path_))
            {
                string lj = File.ReadAllText(Catalog.Path_);
                var loff = Regex.Match(lj, "\"official_versions\"\\s*:\\s*\\{[^}]*\\}");
                string nh = JsonLite.Str(moff.Value, "hos"), ns = JsonLite.Str(moff.Value, "ssbu");
                string oh = loff.Success ? JsonLite.Str(loff.Value, "hos") : "", os_ = loff.Success ? JsonLite.Str(loff.Value, "ssbu") : "";
                if ((nh.Length > 0 && nh != oh) || (ns.Length > 0 && ns != os_))
                {
                    string block = "\"official_versions\": { \"hos\": \"" + JsonLite.Esc(nh.Length > 0 ? nh : oh) + "\", \"ssbu\": \"" + JsonLite.Esc(ns.Length > 0 ? ns : os_) + "\" }";
                    string nj = loff.Success ? lj.Replace(loff.Value, block)
                        : new Regex("(\"smash_title_id\"\\s*:\\s*\"[^\"]*\"\\s*,)").Replace(lj, m1 => m1.Groups[1].Value + "\n  " + block + ",", 1);
                    if (changes == 0) File.Copy(Catalog.Path_, Catalog.Path_ + ".bak", true);
                    File.WriteAllText(Catalog.Path_, nj, new UTF8Encoding(false));
                    SourceLinkSnapshotV189.Invalidate();
                    log.Add("Sources manifest: official versions updated — Switch firmware " + (nh.Length > 0 ? nh : oh) + ", SSBU " + (ns.Length > 0 ? ns : os_) + ".");
                }
            }
            if (changes > 0)
            {
                if (File.Exists(Catalog.Path_)) File.Copy(Catalog.Path_, Catalog.Path_ + ".bak", true);
                Catalog.Save(cat);
                log.Add("Sources manifest: " + changes + " change(s) applied to sources_catalog.json.");
            }
            return changes;
        }
    }
}
