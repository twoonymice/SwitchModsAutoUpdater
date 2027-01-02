// v2.2.23 (Eric): read-only "Verify files" check for linked Switch components.
// Downloads the public GitHub release asset for the installed version, extracts the matching file, and compares SHA-256/CRC32.
// Never writes to the SD card, USB, FTP, or emulator storage. Skips firmware, keys, and game files.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public class VerifyFileResultV2223
    {
        public string Name = "";
        public string Path = "";
        public string Result = "";
        public string Detail = "";
    }

    public static partial class VerifyFilesV2223
    {
        public const string Verified = "Verified";
        public const string Differs = "Differs from official";
        public const string Couldnt = "Couldn't verify";
        public static Func<string, string, byte[]> DownloadHookForTest;
        public static Func<ComponentRow, byte[]> InstalledHookForTest;

        internal class RunContextV2232
        {
            public readonly CancellationTokenSource Cts = new CancellationTokenSource();
            public readonly Dictionary<string, List<string>> Assets = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, string> Latest = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<VerifyFileResultV2223> Partial = new List<VerifyFileResultV2223>();
            public bool Cancelled { get { return Cts.IsCancellationRequested; } }
        }
        [ThreadStatic] internal static RunContextV2232 ContextV2232;

        static void ThrowIfCancelledV2232()
        {
            var c = ContextV2232;
            if (c != null && c.Cancelled) throw new OperationCanceledException();
        }

        public static bool IsTarget(ComponentRow row)
        {
            if (row == null) return false;
            string cat = row.Category ?? "";
            if (cat == "Homebrew App" || cat == "Sysmodule" || cat == "Overlay" || cat == "Smash Plugin") return true;
            string p = (row.SwitchPath ?? "").Replace('\\', '/').ToLowerInvariant();
            return p.EndsWith(".nro") || p.EndsWith(".ovl") || p.Contains("/atmosphere/contents/");
        }

        static bool Forbidden(string path, string category)
        {
            string p = ((path ?? "") + " " + (category ?? "")).ToLowerInvariant();
            if (p.Contains("firmware") || p.Contains("prod.keys") || p.Contains("title.keys")) return true;
            if ((category ?? "").Equals("CFW", StringComparison.OrdinalIgnoreCase) && p.Contains("firmware")) return true;
            return false;
        }

        public static string InstalledVersion(ComponentRow row)
        {
            string s = row == null ? "" : (row.Installed ?? "");
            var m = Regex.Match(s, @"v?\d+(?:\.\d+)+", RegexOptions.IgnoreCase);
            if (m.Success) return m.Value.TrimStart('v', 'V');
            m = Regex.Match(s, @"\bv?\d+\b", RegexOptions.IgnoreCase);
            return m.Success ? m.Value.TrimStart('v', 'V') : "";
        }

        static List<string> TagCandidates(string ver)
        {
            var tags = new List<string>();
            Action<string> add = t => { if (!string.IsNullOrEmpty(t) && !tags.Contains(t)) tags.Add(t); };
            add(ver);
            add("v" + ver);
            if (ver.Contains("."))
            {
                add(ver.Replace('.', '/'));
                add(ver.Replace('.', '-'));
            }
            add("nxt-" + ver);
            if (ver.EndsWith(".0")) { string shorter = ver.Substring(0, ver.Length - 2); add(shorter); add("v" + shorter); }
            var parts = ver.Split('.');
            if (parts.Length == 3 && parts[1] == "0") add(parts[0] + "." + parts[2]);
            return tags;
        }

        static string ResolveInstalledPath(ComponentRow row, ISwitchFs fs)
        {
            string raw = row == null ? "" : (row.SwitchPath ?? "");
            var parts = new List<string>();
            foreach (var piece in raw.Split(','))
            {
                string p = piece.Trim();
                p = Regex.Replace(p, @"\s*\(\d+ copies\)\s*$", "", RegexOptions.IgnoreCase).Trim();
                if (p.Length > 0) parts.Add(p.Replace('\\', '/'));
            }
            if (parts.Count == 0 && raw.Length > 0) parts.Add(raw.Replace('\\', '/'));
            string chosen = parts.Count > 0 ? parts[0] : "";
            if (fs != null)
            {
                foreach (var p in parts)
                {
                    string file = PreferFile(fs, p);
                    if (file != null) { chosen = file; break; }
                }
            }
            else if (parts.Count > 0) chosen = parts[0];
            return chosen;
        }

        static List<string> InstalledCandidates(ComponentRow row, ISwitchFs fs)
        {
            var found = new List<string>();
            string raw = row == null ? "" : (row.SwitchPath ?? "");
            foreach (var piece in raw.Split(','))
            {
                string p = Regex.Replace(piece.Trim(), @"\s*\(\d+ copies\)\s*$", "", RegexOptions.IgnoreCase).Trim().Replace('\\', '/');
                if (p.Length == 0) continue;
                string file = fs == null ? p : PreferFile(fs, p);
                if (file != null && !found.Contains(file)) found.Add(file);
            }
            return found;
        }

        static string PreferFile(ISwitchFs fs, string path)
        {
            try
            {
                string nsp = path.TrimEnd('/') + "/exefs.nsp";
                if (fs.Exists(nsp))
                {
                    try { var b = fs.ReadBytes(nsp, 64 * 1024 * 1024); if (b != null && b.Length > 0) return nsp; } catch { }
                }
                try
                {
                    if (ContextV2232 != null)
                    {
                        if (!fs.Exists(path)) return null;
                        var head = fs.ReadRange(path, 0, 1);
                        if (head != null && head.Length > 0) return path;
                    }
                    var b = fs.ReadBytes(path, 64 * 1024 * 1024);
                    if (b != null && b.Length > 0) return path;
                }
                catch { }
            }
            catch { }
            return null;
        }

        static string CacheDir()
        {
            string d = Path.Combine(Program.BaseDir ?? ".", "verify_cache_v2223");
            Directory.CreateDirectory(d);
            return d;
        }

        static byte[] Download(string url)
        {
            if (DownloadHookForTest != null) return DownloadHookForTest(url, "");
            string name = Regex.Replace(url, @"[^A-Za-z0-9._-]+", "_");
            if (name.Length > 120) name = name.Substring(name.Length - 120);
            string cached = Path.Combine(CacheDir(), name);
            if (File.Exists(cached) && new FileInfo(cached).Length > 0) return File.ReadAllBytes(cached);
            long cap = 80L * 1024 * 1024;
            try { cap = Math.Max(cap, AutoLimitsV2218.DownloadCapBytes()); } catch { }
            for (int attempt = 0; attempt < 3; attempt++)
            {
                ThrowIfCancelledV2232();
                CancellationTokenRegistration cancelReg = default(CancellationTokenRegistration);
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    if (ContextV2232 != null)
                        cancelReg = ContextV2232.Cts.Token.Register(() => { try { req.Abort(); } catch { } });
                    req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                    req.AllowAutoRedirect = true;
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 30000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var s = resp.GetResponseStream())
                    using (var ms = new MemoryStream())
                    {
                        var buf = new byte[81920];
                        int n;
                        long got = 0;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            ThrowIfCancelledV2232();
                            got += n;
                            if (got > cap) return null;
                            ms.Write(buf, 0, n);
                        }
                        byte[] data = ms.ToArray();
                        try
                        {
                            string part = cached + "." + Guid.NewGuid().ToString("N") + ".part";
                            try
                            {
                                File.WriteAllBytes(part, data);
                                if (!File.Exists(cached)) File.Move(part, cached);
                            }
                            finally { try { if (File.Exists(part)) File.Delete(part); } catch { } }
                        }
                        catch { }
                        return data;
                    }
                }
                catch (WebException we)
                {
                    ThrowIfCancelledV2232();
                    var hr = we.Response as HttpWebResponse;
                    int code = hr != null ? (int)hr.StatusCode : 0;
                    if (code == 404) return null;
                    if (code == 429 || code == 403)
                    {
                        int wait = 5 * (attempt + 1);
                        string ra = hr != null ? hr.Headers["Retry-After"] : null;
                        int parsed;
                        if (!string.IsNullOrEmpty(ra) && int.TryParse(ra, out parsed) && parsed > 0) wait = Math.Min(parsed, 30);
                        if (ContextV2232 != null)
                        {
                            if (ContextV2232.Cts.Token.WaitHandle.WaitOne(wait * 1000)) throw new OperationCanceledException();
                        }
                        else Thread.Sleep(wait * 1000);
                        continue;
                    }
                    return null;
                }
                catch { ThrowIfCancelledV2232(); return null; }
                finally { cancelReg.Dispose(); }
            }
            return null;
        }

        public static Func<string, string, List<string>> AssetUrlsHookForTest;
        public static Func<string, string> LatestTagHookForTest;

        static List<string> AssetUrls(string repo, string tag)
        {
            if (AssetUrlsHookForTest != null) return AssetUrlsHookForTest(repo, tag) ?? new List<string>();
            ThrowIfCancelledV2232();
            var c = ContextV2232;
            string key = repo + "|" + tag;
            if (c != null)
                lock (c.Assets) { List<string> hit; if (c.Assets.TryGetValue(key, out hit)) return hit; }
            try
            {
                var found = OfflineBundle.AssetUrls(repo, tag) ?? new List<string>();
                if (c != null) lock (c.Assets) c.Assets[key] = found;
                return found;
            }
            catch { return new List<string>(); }
        }

        static string LatestV2232(string repo)
        {
            ThrowIfCancelledV2232();
            var c = ContextV2232;
            if (c != null)
                lock (c.Latest) { string hit; if (c.Latest.TryGetValue(repo, out hit)) return hit; }
            string latest = (LatestTagHookForTest != null ? LatestTagHookForTest(repo) : OfflineBundle.LatestTag(repo)) ?? "";
            if (c != null) lock (c.Latest) c.Latest[repo] = latest;
            return latest;
        }

        internal static string AssetFileNameV2232(string url)
        {
            string u = url ?? "";
            int cut = u.IndexOfAny(new char[] { '?', '#' });
            if (cut >= 0) u = u.Substring(0, cut);
            return OfflineBundle.AssetName(u);
        }

        static string PickAsset(List<string> urls, string fileName, string category)
        {
            string picked = PickAssetCoreV2232(urls, fileName, category);
            if (picked.Length > 0 || urls == null || urls.Count == 0) return picked;
            string leaf = fileName ?? "";
            // Files renamed on the SD card, such as (JKSV).nro or WIFI-UNSAFE-lib....nro
            string bare = leaf;
            if (bare.StartsWith("WIFI-UNSAFE-", StringComparison.OrdinalIgnoreCase)) bare = bare.Substring("WIFI-UNSAFE-".Length);
            if (bare.StartsWith("(") && bare.Contains(")")) bare = bare.Replace("(", "").Replace(")", "");
            if (!string.Equals(bare, leaf, StringComparison.Ordinal))
            {
                picked = PickAssetCoreV2232(urls, bare, category);
                if (picked.Length > 0) return picked;
            }
            // GitHub releases may ship .7z or .rar instead of .zip.
            var archives = urls.Where(u =>
            {
                string n = AssetFileNameV2232(u).ToLowerInvariant();
                return (n.EndsWith(".7z") || n.EndsWith(".rar")) && !n.Contains("linux") && !n.Contains("windows") && !n.Contains("mac");
            }).ToList();
            string stem = Path.GetFileNameWithoutExtension(bare).ToLowerInvariant();
            foreach (var u in archives)
                if (stem.Length > 0 && AssetFileNameV2232(u).ToLowerInvariant().Contains(stem)) return u;
            var sw = archives.Where(u => AssetFileNameV2232(u).ToLowerInvariant().Contains("switch")).ToList();
            if (sw.Count == 1) return sw[0];
            if (archives.Count == 1) return archives[0];
            return "";
        }

        static string PickAssetCoreV2232(List<string> urls, string fileName, string category)
        {
            if (urls == null || urls.Count == 0) return "";
            string want = (fileName ?? "").ToLowerInvariant();
            string stem = Path.GetFileNameWithoutExtension(want);
            foreach (var u in urls)
            {
                string n = OfflineBundle.AssetName(u);
                if (string.Equals(n, fileName, StringComparison.OrdinalIgnoreCase)) return u;
            }
            foreach (var u in urls)
            {
                string n = OfflineBundle.AssetName(u).ToLowerInvariant();
                if (n == want + ".zip" || n == stem + ".nro.zip" || n == stem + ".ovl.zip") return u;
            }
            bool sys = string.Equals(category, "Sysmodule", StringComparison.OrdinalIgnoreCase) || want == "exefs.nsp";
            if (sys)
            {
                foreach (var u in urls)
                {
                    string n = OfflineBundle.AssetName(u).ToLowerInvariant();
                    if (n.Contains("switch_sysmod") || n.Contains("sysmod")) return u;
                }
                var nsps = urls.Where(u => OfflineBundle.AssetName(u).EndsWith(".nsp", StringComparison.OrdinalIgnoreCase)).ToList();
                if (nsps.Count == 1) return nsps[0];
            }
            foreach (var u in urls)
            {
                string n = OfflineBundle.AssetName(u).ToLowerInvariant();
                if (!n.EndsWith(".zip")) continue;
                if (n.Contains("linux") || n.Contains("windows") || n.Contains("ps5") || n.Contains("3ds") || n.Contains("vita") || n == "nds.zip" || n.Contains("wii")) continue;
                if (stem.Length > 0 && n.Contains(stem)) return u;
            }
            var zips = urls.Where(u => {
                string n = OfflineBundle.AssetName(u).ToLowerInvariant();
                return n.EndsWith(".zip") && !n.Contains("linux") && !n.Contains("windows") && !n.Contains("lang");
            }).ToList();
            if (zips.Count == 1) return zips[0];
            if (urls.Count == 1)
            {
                string n = OfflineBundle.AssetName(urls[0]).ToLowerInvariant();
                string ext = Path.GetExtension(want);
                string aext = Path.GetExtension(n);
                if (n.EndsWith(".zip") || aext == ext || want.Length == 0) return urls[0];
                return "";
            }
            return "";
        }

        static byte[] ExtractMatch(byte[] asset, string assetName, string installedPath)
        {
            if (asset == null || asset.Length == 0) return null;
            string leaf = Path.GetFileName((installedPath ?? "").Replace('/', Path.DirectorySeparatorChar));
            string lowerAsset = (assetName ?? "").ToLowerInvariant();
            if (lowerAsset.EndsWith(".7z") || lowerAsset.EndsWith(".rar"))
                return ExtractOtherArchiveV2232(asset, lowerAsset.EndsWith(".7z") ? ".7z" : ".rar", installedPath);
            if (!assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string aext = Path.GetExtension(assetName).ToLowerInvariant();
                string lext = Path.GetExtension(leaf).ToLowerInvariant();
                if (aext.Length > 0 && lext.Length > 0 && aext != lext && aext != ".zip") return null;
                return asset;
            }
            try
            {
                using (var ms = new MemoryStream(asset))
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry best = null;
                    string wantPath = (installedPath ?? "").Replace('\\', '/').TrimStart('/');
                    foreach (var e in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;
                        string full = e.FullName.Replace('\\', '/');
                        if (wantPath.Length > 0 && full.EndsWith(wantPath, StringComparison.OrdinalIgnoreCase)) { best = e; break; }
                        if (leaf.Length > 0 && string.Equals(e.Name, leaf, StringComparison.OrdinalIgnoreCase) && best == null) best = e;
                        if (best == null && leaf.Length > 2 && leaf.StartsWith("(") && leaf.Contains(")"))
                        {
                            string bare = leaf.Replace("(", "").Replace(")", "");
                            if (string.Equals(e.Name, bare, StringComparison.OrdinalIgnoreCase)) best = e;
                        }
                    }
                    if (best == null && leaf.StartsWith("WIFI-UNSAFE-", StringComparison.OrdinalIgnoreCase))
                    {
                        string bare = leaf.Substring("WIFI-UNSAFE-".Length);
                        foreach (var e in zip.Entries)
                            if (string.Equals(e.Name, bare, StringComparison.OrdinalIgnoreCase)) { best = e; break; }
                    }
                    if (best == null) return null;
                    using (var s = best.Open())
                    using (var outMs = new MemoryStream())
                    {
                        s.CopyTo(outMs);
                        return outMs.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        static readonly uint[] CrcTableV2232 = MakeCrcTableV2232();
        static uint[] MakeCrcTableV2232()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xedb88320u : c >> 1;
                t[i] = c;
            }
            return t;
        }
        static uint Crc32(byte[] data)
        {
            uint crc = 0xffffffff;
            for (int i = 0; i < data.Length; i++)
                crc = CrcTableV2232[(crc ^ data[i]) & 0xff] ^ (crc >> 8);
            return ~crc;
        }

        public static VerifyFileResultV2223 VerifyRow(ComponentRow row, ISwitchFs fs)
        {
            var res = new VerifyFileResultV2223 { Name = row != null ? (row.Component ?? "") : "", Path = row != null ? (row.SwitchPath ?? "") : "" };
            if (row == null || !IsTarget(row)) { res.Result = Couldnt; res.Detail = "Not a Switch component this check covers."; return res; }
            if (Forbidden(row.SwitchPath, row.Category)) { res.Result = Couldnt; res.Detail = "Firmware, keys, and game files are not verified."; return res; }
            ThrowIfCancelledV2232();
            string repo = (row.Repo ?? "").Trim();
            if (repo.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) repo = repo.Substring("https://github.com/".Length).Trim('/');
            // v2.2.32: compare files linked directly to an official download, and rows whose link is stored only in custom sources.
            if (ContextV2232 != null || repo.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || repo == "direct")
            {
                string direct = repo.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? repo : "";
                string directMember = "";
                if (direct.Length == 0 && (repo.Length == 0 || repo == "direct"))
                {
                    try
                    {
                        var e = SourceLinks.ResolveRow(row);
                        if (e != null && e.FromCustom && !e.Unlinked)
                        {
                            if (e.IsDirect) { direct = e.DirectUrl; directMember = e.Member ?? ""; }
                            else repo = e.Repo ?? "";
                        }
                    }
                    catch { }
                }
                if (direct.Length > 0) return VerifyDirectV2232(row, fs, res, direct, directMember);
            }
            if (repo.Length == 0 || repo.IndexOf('/') < 0) { res.Result = Couldnt; res.Detail = "No linked GitHub source."; return res; }
            string ver = InstalledVersion(row);
            bool usedLatest = false;
            if (ver.Length == 0)
            {
                if (DownloadHookForTest != null || AssetUrlsHookForTest != null) { res.Result = Couldnt; res.Detail = "Installed version is unknown, so the matching release cannot be chosen."; return res; }
                try { ver = LatestV2232(repo); } catch (OperationCanceledException) { throw; } catch { ver = ""; }
                ver = ver.TrimStart('v', 'V');
                usedLatest = ver.Length > 0;
                if (ver.Length == 0) { res.Result = Couldnt; res.Detail = "Installed version is unknown, so the matching release cannot be chosen."; return res; }
            }
            string tag = "";
            List<string> urls = new List<string>();
            foreach (var candidate in TagCandidates(ver))
            {
                urls = AssetUrls(repo, candidate);
                if (urls.Count > 0) { tag = candidate; break; }
            }
            bool indepVer = false;
            if (tag.Length == 0 && !usedLatest)
            {
                try
                {
                    var ce = Catalog.Load().FirstOrDefault(c => (!string.IsNullOrEmpty(row.CatalogId) && string.Equals(c.Id, row.CatalogId, StringComparison.OrdinalIgnoreCase)) || string.Equals(c.Name, row.Component ?? "", StringComparison.OrdinalIgnoreCase));
                    indepVer = (ce != null && (ce.VersionUrl ?? "").Length > 0) || string.Equals(row.CatalogId ?? "", "switchupdater-usb", StringComparison.OrdinalIgnoreCase) || string.Equals(row.CatalogId ?? "", "switchupdater-hud", StringComparison.OrdinalIgnoreCase);
                }
                catch { }
            }
            if ((usedLatest || indepVer) && tag.Length == 0)
            {
                try { string latest = LatestV2232(repo); if (latest.Length > 0) { urls = AssetUrls(repo, latest); if (urls.Count > 0) tag = latest; } } catch { }
            }
            if (urls.Count == 0) { res.Result = Couldnt; res.Detail = "Version " + ver + " is not a published release with assets."; return res; }
            string installedPath = ResolveInstalledPath(row, fs);
            string leaf = Path.GetFileName((installedPath ?? "").Replace('/', Path.DirectorySeparatorChar));
            string assetUrl = PickAsset(urls, leaf, row.Category);
            if (assetUrl.Length == 0) { res.Result = Couldnt; res.Detail = "No official asset matched this file."; return res; }
            byte[] asset = Download(assetUrl);
            if (asset == null || asset.Length == 0) { res.Result = Couldnt; res.Detail = "Could not download the official asset."; return res; }
            byte[] official = ExtractMatch(asset, OfflineBundle.AssetName(assetUrl), installedPath ?? "");
            if (official == null) { res.Result = Couldnt; res.Detail = "The official archive does not contain the installed file."; return res; }
            byte[] installed = null;
            if (InstalledHookForTest != null) installed = InstalledHookForTest(row);
            else if (fs != null && !string.IsNullOrEmpty(installedPath))
            {
                try { installed = fs.ReadBytes(installedPath.Replace('\\', '/'), 64 * 1024 * 1024); } catch { installed = null; }
            }
            if (installed == null || installed.Length == 0) { res.Result = Couldnt; res.Detail = "Could not read the installed file."; return res; }
            string b = AssetStatus.Sha256Of(official);
            uint officialCrc = Crc32(official);
            bool same = AssetStatus.Sha256Of(installed) == b && Crc32(installed) == officialCrc;
            if (!same && InstalledHookForTest == null && fs != null)
            {
                foreach (var alt in InstalledCandidates(row, fs))
                {
                    if (string.Equals(alt, installedPath, StringComparison.OrdinalIgnoreCase)) continue;
                    byte[] other = null;
                    try { other = fs.ReadBytes(alt, 64 * 1024 * 1024); } catch { other = null; }
                    if (other == null || other.Length == 0) continue;
                    if (AssetStatus.Sha256Of(other) == b && Crc32(other) == officialCrc) { same = true; installedPath = alt; break; }
                }
            }
            res.Result = same ? Verified : Differs;
            string basis = usedLatest ? "latest release " : "";
            res.Detail = (same ? "Matches " : "Does not match ") + repo + " " + basis + tag + " (" + OfflineBundle.AssetName(assetUrl) + "), SHA-256 " + (same ? "and CRC32 " : "") + (same ? "match." : "differs.") + (usedLatest ? " Installed version was unknown, so this compares the latest official release." : "");
            if (same) res.Path = installedPath;
            return res;
        }

        public static List<VerifyFileResultV2223> VerifyRows(IEnumerable<ComponentRow> rows, ISwitchFs fs)
        {
            var list = new List<VerifyFileResultV2223>();
            foreach (var row in rows ?? new ComponentRow[0])
            {
                if (!IsTarget(row)) continue;
                var r = VerifyRow(row, fs);
                list.Add(r);
                if (row != null)
                {
                    string note = r.Result + (r.Detail.Length > 0 ? " — " + r.Detail : "");
                    if ((row.Compat ?? "").IndexOf("Verified", StringComparison.Ordinal) < 0 && (row.Compat ?? "").IndexOf("Differs from official", StringComparison.Ordinal) < 0 && (row.Compat ?? "").IndexOf("Couldn't verify", StringComparison.Ordinal) < 0)
                        row.Compat = ((row.Compat ?? "").Length > 0 ? row.Compat + " · " : "") + note;
                }
            }
            return list;
        }
    }

    public partial class MainWindow
    {
        Button verifyFilesBtnV2223;

        internal void AddVerifyFilesButtonV2223(Panel bar)
        {
            if (bar == null || verifyFilesBtnV2223 != null) return;
            verifyFilesBtnV2223 = MakeButton("Verify files", false, (s, e) => StartVerifyFilesV2223(false));
            verifyFilesBtnV2223.ToolTip = "Read-only: compare linked homebrew, sysmodules, overlays and Skyline plugins with the official GitHub release for the installed version. Nothing is changed or pushed.";
            verifyFilesBtnV2223.Tag = "VerifyFilesBtnV2223";
            bar.Children.Add(verifyFilesBtnV2223);
            AttachVerifyFilesOrderV2232(bar);   // v2.2.32: always the last Utilities option
        }

        internal void MaybeVerifyAfterCheckV2223(bool switchPage)
        {
            if (!switchPage) return;
            if (!UiPrefsV166.ReadBoolPublicV2223("verify_files_after_check", false)) return;
            StartVerifyFilesV2223(true);
        }

    }

}
