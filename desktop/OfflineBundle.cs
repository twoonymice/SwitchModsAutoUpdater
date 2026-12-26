// v1.2.2: "Offline Push" — offline SD update bundle builder.
// Downloads the latest GitHub release files for chosen components and lays them out in ONE folder
// structured exactly like the Switch SD card root, plus HOW_TO_COPY_TO_SD.txt. Never contacts the Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class BundleItem
    {
        public string Name = "", Category = "", Repo = "", Status = "", Latest = "";
        public string Asset = "", TargetPath = "";   // v1.2.3: catalog "asset" / "target_path" (single release file placed at a fixed SD path)
        public string TagOverride = "";   // v1.7.27: pinned previous release tag (revert)
        public string DownloadUrl = "";   // v1.7.20: direct (non-GitHub) download URL template
        public string Label { get { return Name + (Latest.Length > 0 && Latest != "n/a" ? "  (latest " + Latest + ")" : ""); } }
    }

    public class BundleOutcome
    {
        public string Name, Version = "", Detail = "";
        public List<string> Files = new List<string>();
        public bool Ok;
    }

    public static class OfflineBundle
    {
        public const string PluginDir = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";
        static readonly string[] SdRoots = { "atmosphere", "bootloader", "switch", "config", "sept", "warmboot_mariko", "emuMMC" };

        public static string DefaultFolder()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return Path.Combine(desktop, "SwitchSD_UpdateBundle_" + DateTime.Now.ToString("yyyy-MM-dd"));
        }

        static HttpWebRequest Req(string url, bool redirects)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.AllowAutoRedirect = redirects;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 120000;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);   // v1.7.55: never serve stale release redirects
            req.Headers[HttpRequestHeader.CacheControl] = "no-cache";
            req.Headers[HttpRequestHeader.Pragma] = "no-cache";
            return req;
        }

        static string GetText(string url)
        {
            using (var r = Req(url, true).GetResponse())
            using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        // Latest release tag without the GitHub API (not rate-limited): releases/latest redirects to releases/tag/<tag>.
        public static string LatestTag(string repo)
        {
            try
            {
                var req = Req("https://github.com/" + repo + "/releases/latest?nocache=" + DateTime.UtcNow.Ticks, false);   // v1.7.55 cache-buster
                string loc = null;
                try { using (var r = req.GetResponse()) loc = r.Headers["Location"]; }
                catch (WebException we) { if (we.Response != null) { loc = we.Response.Headers["Location"]; we.Response.Close(); } }
                if (string.IsNullOrEmpty(loc)) return "";
                int i = loc.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                return i < 0 ? "" : Uri.UnescapeDataString(loc.Substring(i + 14)).Trim('/');
            }
            catch { return ""; }
        }

        // Release assets from the public expanded_assets page (no API rate limit).
        public static List<string> AssetUrls(string repo, string tag)
        {
            var list = new List<string>();
            try
            {
                string html = GetText("https://github.com/" + repo + "/releases/expanded_assets/" + Uri.EscapeDataString(tag));
                foreach (Match m in Regex.Matches(html, "href=\"(/" + Regex.Escape(repo) + "/releases/download/[^\"]+)\"", RegexOptions.IgnoreCase))
                {
                    string u = "https://github.com" + m.Groups[1].Value.Replace("&amp;", "&");
                    if (!list.Contains(u)) list.Add(u);
                }
            }
            catch { }
            return list;
        }

        public static string AssetName(string url)
        {
            string n = url.Substring(url.LastIndexOf('/') + 1);
            return Uri.UnescapeDataString(n);
        }

        static void Download(string url, string dest)
        {
            using (var r = Req(url, true).GetResponse())
            using (var s = r.GetResponseStream())
            using (var f = File.Create(dest))
                s.CopyTo(f);
        }

        // Personal configs / credentials are never placed in the bundle.
        public static bool IsProtected(string rel)
        {
            string p = rel.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
            string file = p.Substring(p.LastIndexOf('/') + 1);
            if (file == "config.ini" || file == "hekate_ipl.ini" || file == "override_config.ini" || file == "settings.ini" || file == "exosphere.ini") return true;
            if (file == "prod.keys" || file == "title.keys" || file.EndsWith(".keys")) return true;
            if (p.StartsWith("config/ftpsrv/") && file != "config.ini.template") return true;
            if (p.StartsWith("atmosphere/config/") && !p.StartsWith("atmosphere/config_templates/")) return true;
            if (p.StartsWith("bootloader/ini/")) return true;
            if (p.StartsWith("ultimate/mods/") || p.StartsWith("ultimate/autoupdater/")) return true;
            return false;
        }

        static bool SafeRel(string rel)
        {
            if (rel.Length == 0 || rel.Contains(":") || rel.StartsWith("/") || rel.StartsWith("\\")) return false;
            return !rel.Split('/').Any(s => s == "..");
        }

        static string PlaceFor(BundleItem it, string fileName)
        {
            string lower = fileName.ToLowerInvariant();
            if (it.Category == "Smash Plugin" || lower.StartsWith("lib")) return PluginDir + "/" + fileName;
            if (it.Category == "Overlay" || lower.EndsWith(".ovl")) return "switch/.overlays/" + fileName;
            if (lower == "hbmenu.nro") return "hbmenu.nro";
            return "switch/" + fileName;
        }

        // v1.7.19: score release archives (.zip/.7z; v1.7.21: + .rar/.tar family). Switch builds win big;
        // other-platform packages (mGBA/ScummVM/PPSSPP multi-platform releases)
        // are rejected so we never stage a Windows/3DS/Wii build.
        public static int ScoreAssetForTestV1719(BundleItem it, string name) { return ScoreAsset(it, name); }
        static int ScoreAsset(BundleItem it, string name)
        {
            string n = name.ToLowerInvariant();
            if (!(n.EndsWith(".zip") || n.EndsWith(".7z") || n.EndsWith(".rar")
                || n.EndsWith(".tar") || n.EndsWith(".tar.gz") || n.EndsWith(".tgz")
                || n.EndsWith(".tar.xz") || n.EndsWith(".tar.bz2"))) return -1;
            if (n.Contains("source") || n.Contains("joiner") || n == "lang.zip" || n.Contains("switch_application")) return -1;
            bool isSwitch = n.Contains("switch") || n.Contains("nx") || n == "sdout.zip";
            string[] other = { "3ds", "nds", "wii", "vita", "psp", "ps3", "win", "mac", "linux", "android", "ubuntu", "debian", "appimage", "dreamcast", "gamecube", "ds.zip", "dsi", "riscos", "morphos", "haiku", "opendingux", "atari", "amiga", "ios", "xbox", "playstation" };
            if (!isSwitch && other.Any(o => n.Contains(o))) return -1;
            int s = 10;
            if (isSwitch) s += 60;
            if (n == "sdout.zip") s += 50;
            if (n.Contains("sysmod")) s += 40;
            if (n.Contains("nyx")) s += 40;
            if (n == "dist.zip") s += 30;
            if (n.Contains("dist_ext")) s -= 5;
            if (it.Category == "Smash Plugin" && n.Contains("release")) s += 20;
            return s;
        }

        static string CopyInto(string src, string bundle, string rel, List<string> skipped)
        {
            rel = rel.Replace('\\', '/');
            if (!SafeRel(rel)) { skipped.Add(rel + " (unsafe path)"); return null; }
            if (IsProtected(rel)) { skipped.Add(rel + " (personal config — left out)"); return null; }
            string dest = Path.Combine(bundle, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(src, dest, true);
            return rel;
        }

        static void ExtractZip(BundleItem it, string zipPath, string bundle, BundleOutcome o, List<string> skipped, string onlyFile)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_bundle_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                using (var z = ZipFile.OpenRead(zipPath))
                {
                    var entries = z.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
                    var names = entries.Select(e => e.FullName.Replace('\\', '/')).ToList();
                    // Strip a single wrapper folder (e.g. "MyMod/atmosphere/...") if present.
                    string prefix = "";
                    var first = names.Select(n => n.Contains("/") ? n.Split('/')[0] : "").Distinct().ToList();
                    if (first.Count == 1 && first[0].Length > 0 && !SdRoots.Contains(first[0], StringComparer.OrdinalIgnoreCase)
                        && names.All(n => n.Contains("/")))
                        prefix = first[0] + "/";
                    bool sdLayout = names.Any(n => { string r = n.Substring(prefix.Length); return SdRoots.Any(s => r.StartsWith(s + "/", StringComparison.OrdinalIgnoreCase)) || r.Equals("hbmenu.nro", StringComparison.OrdinalIgnoreCase); });
                    // v1.7.19: app-folder archives (scummvm/scummvm.nro + data/) go under switch/<folder>/
                    bool appFolder = !sdLayout && prefix.Length > 0 && names.Any(n => n.Substring(prefix.Length).ToLowerInvariant().EndsWith(".nro"));
                    for (int i = 0; i < entries.Count; i++)
                    {
                        string rel = names[i];
                        if (prefix.Length > 0 && rel.StartsWith(prefix)) rel = rel.Substring(prefix.Length);
                        string file = rel.Substring(rel.LastIndexOf('/') + 1);
                        if (onlyFile != null && !file.Equals(onlyFile, StringComparison.OrdinalIgnoreCase)) continue;
                        if (appFolder)
                        {
                            rel = "switch/" + prefix + rel;
                        }
                        else if (!sdLayout)
                        {
                            // Flat archive: place only the component's own binaries.
                            string lf = file.ToLowerInvariant();
                            if (!(lf.EndsWith(".nro") || lf.EndsWith(".ovl"))) continue;
                            rel = PlaceFor(it, file);
                        }
                        else if (!rel.Contains("/") && !(rel.Equals("hbmenu.nro", StringComparison.OrdinalIgnoreCase)))
                        {
                            // Loose files at the archive root (e.g. hekate_ctcaer_x.bin payload, README) are not SD files.
                            continue;
                        }
                        string ex = Path.Combine(tmp, "f" + i);
                        entries[i].ExtractToFile(ex, true);
                        string placed = CopyInto(ex, bundle, rel, skipped);
                        if (placed != null) o.Files.Add(placed);
                    }
                    // v1.7.26 future-proofing: unknown layout placed nothing — deep-search the
                    // archive for this component's own binaries wherever they are nested.
                    if (o.Files.Count == 0)
                    {
                        var want = new List<string>();
                        try
                        {
                            var ce = Catalog.Load().FirstOrDefault(c => c.Name.Equals(it.Name ?? "", StringComparison.OrdinalIgnoreCase));
                            if (ce != null) want.AddRange(ce.Files);
                        }
                        catch { }
                        string token = Regex.Replace((it.Name ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
                        for (int i = 0; i < entries.Count; i++)
                        {
                            string rel = names[i];
                            string file = rel.Substring(rel.LastIndexOf('/') + 1);
                            string lf = file.ToLowerInvariant();
                            bool isBin = lf.EndsWith(".nro") || lf.EndsWith(".ovl");
                            bool match = want.Any(w => file.Equals(w, StringComparison.OrdinalIgnoreCase))
                                || (isBin && token.Length > 0 && Regex.Replace(Path.GetFileNameWithoutExtension(file).ToLowerInvariant(), "[^a-z0-9]", "") == token);
                            // Preserve a recognizable SD path embedded anywhere in the archive.
                            string embedded = null;
                            foreach (var r in SdRoots)
                            {
                                int idx = rel.IndexOf("/" + r + "/", StringComparison.OrdinalIgnoreCase);
                                if (idx >= 0) { embedded = rel.Substring(idx + 1); break; }
                                if (rel.StartsWith(r + "/", StringComparison.OrdinalIgnoreCase)) { embedded = rel; break; }
                            }
                            if (onlyFile != null && !file.Equals(onlyFile, StringComparison.OrdinalIgnoreCase)) continue;
                            if (!match && embedded == null) continue;
                            if (!match && embedded != null && !(lf.EndsWith(".nro") || lf.EndsWith(".ovl") || lf.EndsWith(".kip") || lf.EndsWith(".bin"))) continue;
                            string dest = embedded ?? PlaceFor(it, file);
                            string ex = Path.Combine(tmp, "d" + i);
                            entries[i].ExtractToFile(ex, true);
                            string placed = CopyInto(ex, bundle, dest, skipped);
                            if (placed != null) o.Files.Add(placed);
                        }
                    }
                }
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }


        // v1.7.19: .7z release archives (e.g. mGBA switch build) via Windows' built-in tar.exe (libarchive; v1.7.21: also .rar/.tar family).
        // v1.7.22: Windows tar.exe lacks the LZMA codec (mGBA .7z failed live), so fall back to
        // an installed 7-Zip, then to a downloaded standalone 7zr.exe (cached) for .7z.
        static string RunUnpack(string exe, string args)
        {
            var psi = new System.Diagnostics.ProcessStartInfo(exe, args)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var proc = System.Diagnostics.Process.Start(psi))
            {
                proc.OutputDataReceived += delegate { };   // drain stdout async (7z prints per file; sync read can deadlock)
                proc.BeginOutputReadLine();
                string err = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                return proc.ExitCode == 0 ? "" : (err.Trim().Length > 0 ? err.Trim() : "exit " + proc.ExitCode);
            }
        }
        static string Find7Zip()
        {
            foreach (var c in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe"),
            }) if (File.Exists(c)) return c;
            return "";
        }
        static string Ensure7zr()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater", "tools");
            string exe = Path.Combine(dir, "7zr.exe");
            if (File.Exists(exe) && new FileInfo(exe).Length > 100000) return exe;
            Directory.CreateDirectory(dir);
            Download("https://www.7-zip.org/a/7zr.exe", exe);
            return File.Exists(exe) ? exe : "";
        }
        static void Extract7z(BundleItem it, string archivePath, string bundle, BundleOutcome o, List<string> skipped, string onlyFile)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_7z_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string err = RunUnpack("tar.exe", "-xf \"" + archivePath + "\" -C \"" + tmp + "\"");
                if (err.Length > 0)
                {
                    string seven = Find7Zip();
                    if (seven.Length > 0)
                        err = RunUnpack(seven, "x -y -o\"" + tmp + "\" \"" + archivePath + "\"");
                }
                if (err.Length > 0 && archivePath.EndsWith(".7z", StringComparison.OrdinalIgnoreCase))
                {
                    string zr = "";
                    try { zr = Ensure7zr(); } catch { }
                    if (zr.Length > 0)
                        err = RunUnpack(zr, "x -y -o\"" + tmp + "\" \"" + archivePath + "\"");
                }
                if (err.Length > 0) throw new Exception("could not unpack the archive: " + err);
                // Repack OUTSIDE tmp (creating it inside would enumerate the open archive).
                string zip2 = Path.Combine(Path.GetTempPath(), "sua_7z_" + Guid.NewGuid().ToString("N") + ".zip");
                ZipFile.CreateFromDirectory(tmp, zip2, CompressionLevel.NoCompression, false);
                try { ExtractZip(it, zip2, bundle, o, skipped, onlyFile); }
                finally { try { File.Delete(zip2); } catch { } }
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        static bool CatalogHasDownloadUrl(string name)
        {
            try
            {
                var ce = Catalog.Load().FirstOrDefault(c => c.Name.Equals(name ?? "", StringComparison.OrdinalIgnoreCase));
                return ce != null && (ce.DownloadUrl ?? "").Length > 0;
            }
            catch { return false; }
        }

        public static BundleOutcome BuildOne(BundleItem it, string bundle, string work, List<string> skipped, Action<string> progress)
        {
            var o = BuildOneCore(it, bundle, work, skipped, progress);
            // v1.3.5: a parent mod also stages its bundled companion/data files (e.g. MoonyDetect -> geoip.bin at ultimate/moonydetect/).
            if (o.Ok && !(it.Asset.Length > 0 && it.TargetPath.Length > 0))
            {
                try
                {
                    var cat = Catalog.Load();
                    var parent = cat.FirstOrDefault(c => c.Name.Equals(it.Name ?? "", StringComparison.OrdinalIgnoreCase));
                    if (parent != null)
                        foreach (var ce in CompanionBundling.CompanionsOf(parent.Id, cat))
                        {
                            if (ce.Asset.Length == 0 || ce.TargetPath.Length == 0) continue;
                            var co = new BundleOutcome { Name = ce.Name };
                            co = BuildAsset(new BundleItem { Name = ce.Name, Category = ce.Category, Repo = ce.Repo.Length > 0 ? ce.Repo : it.Repo, Asset = ce.Asset, TargetPath = ce.TargetPath }, bundle, work, skipped, progress, co);
                            if (co.Ok) { o.Files.AddRange(co.Files); if (progress != null) progress("Bundled companion " + ce.Name + ": " + co.Detail); }
                            else { o.Ok = false; o.Detail = "Companion " + ce.Name + " failed: " + co.Detail; if (progress != null) progress(o.Detail); }
                        }
                }
                catch (Exception ex) { if (progress != null) progress("Companion files: " + ex.Message); }
            }
            return o;
        }

        static BundleOutcome BuildOneCore(BundleItem it, string bundle, string work, List<string> skipped, Action<string> progress)
        {
            // v1.4.8: components shipped as one member of a bundle release (e.g. Ozone exefs/subsdk9, Ultrahand-Reload.nro in sdout.zip)
            try
            {
                var ce = Catalog.Load().FirstOrDefault(c => c.Name.Equals(it.Name ?? "", StringComparison.OrdinalIgnoreCase) || c.Id.Equals(it.Name ?? "", StringComparison.OrdinalIgnoreCase));
                if (ce == null && (it.Name ?? "").StartsWith("Ozone", StringComparison.OrdinalIgnoreCase)) ce = Catalog.Load().FirstOrDefault(c => c.Id == "ozone");
                if (ce == null && (it.Name ?? "").IndexOf("Online Deluxe", StringComparison.OrdinalIgnoreCase) >= 0) ce = Catalog.Load().FirstOrDefault(c => c.Id == "online-deluxe");
                if (ce != null)
                {
                    var se = SourceLinks.Resolve(ce.Id, ce.Repo);
                    if (se.Managed && !se.Unlinked && (it.Asset ?? "").Length == 0)
                        return SourceLinks.StageMember(se, se.Member, it.Name, it.Category ?? ce.Category, "", bundle, work);
                }
            }
            catch { }
            var o = new BundleOutcome { Name = it.Name };
            // v1.7.19: SwitchUpdater overlay ships in the repo (sd_card_files), not as a release asset.
            if ((it.Name ?? "").IndexOf("SwitchUpdater Overlay", StringComparison.OrdinalIgnoreCase) >= 0 && (it.Asset ?? "").Length == 0)
            { it.Asset = "SwitchUpdater.ovl"; it.TargetPath = "switch/.overlays/SwitchUpdater.ovl"; }
            if ((it.Name ?? "").IndexOf("Auto-Updater HUD", StringComparison.OrdinalIgnoreCase) >= 0 && (it.Asset ?? "").Length == 0)
            { it.Asset = "libswitch_updater_hud.nro"; it.TargetPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libswitch_updater_hud.nro"; }
            if (it.Repo.Length == 0 && (it.DownloadUrl ?? "").Length == 0)
            {
                try
                {
                    var ce3 = Catalog.Load().FirstOrDefault(c => c.Name.Equals(it.Name ?? "", StringComparison.OrdinalIgnoreCase));
                    if (ce3 != null && (ce3.DownloadUrl ?? "").Length > 0) it.DownloadUrl = ce3.DownloadUrl;
                }
                catch { }
            }
            if (it.Repo.Length == 0 && (it.DownloadUrl ?? "").Length == 0) { o.Detail = "No public release source — copy it manually if you need it."; return o; }
            if (it.Asset.Length > 0 && it.TargetPath.Length > 0) return BuildAsset(it, bundle, work, skipped, progress, o);
            string tag = (it.TagOverride ?? "").Length > 0 ? it.TagOverride : it.Repo.Length > 0 ? LatestTag(it.Repo) : "";
            if (tag.Length == 0 && it.Repo.Length > 0)
            {
                var l = ReleaseChecker.Latest(it.Repo);
                tag = l[0];
            }
            if (tag.Length == 0) tag = (it.Latest ?? "").Trim();
            if (tag.Length == 0) { o.Detail = "Could not find the latest release of " + it.Repo + ". Download it from https://github.com/" + it.Repo + "/releases"; return o; }
            o.Version = tag;
            var assets = it.Repo.Length > 0 ? AssetUrls(it.Repo, tag) : new List<string>();
            string page = "https://github.com/" + it.Repo + "/releases/tag/" + Uri.EscapeDataString(tag);
            if (assets.Count == 0 && (it.DownloadUrl ?? "").Length == 0 && !CatalogHasDownloadUrl(it.Name)) { o.Detail = "No downloadable files on the latest release. Get it manually: " + page; return o; }

            // Components shipped inside the Atmosphère release: take just their file.
            string atmoFile = null;
            if (it.Repo.Equals("Atmosphere-NX/Atmosphere", StringComparison.OrdinalIgnoreCase) && !it.Name.StartsWith("Atmos"))
            {
                string n = it.Name.ToLowerInvariant();
                atmoFile = n.Contains("daybreak") ? "daybreak.nro" : n.Contains("haze") ? "haze.nro" : n.Contains("reboot") ? "reboot_to_payload.nro" : n.Contains("hbmenu") ? "hbmenu.nro" : null;
            }

            string chosen = null;
            if (atmoFile != null) chosen = assets.FirstOrDefault(a => AssetName(a).ToLowerInvariant().StartsWith("atmosphere-") && a.EndsWith(".zip"));
            if (chosen == null)
            {
                // A bare binary named like the component's file.
                // v1.7.23: multi-binary releases (pemu ships pnes/psnes/pfbneo/… .nro in one
                // release) must match THIS component's catalog detect file — picking the first
                // binary pushed pfbneo.nro for pNES/pSNES, so their versions never moved.
                var bins = assets.Where(a => { string n = AssetName(a).ToLowerInvariant(); return n.EndsWith(".nro") || n.EndsWith(".ovl"); }).ToList();
                if (bins.Count == 1) chosen = bins[0];
                else if (bins.Count > 1)
                {
                    var want = new List<string>();
                    try
                    {
                        var ce4 = Catalog.Load().FirstOrDefault(c => c.Name.Equals(it.Name ?? "", StringComparison.OrdinalIgnoreCase));
                        if (ce4 != null) want.AddRange(ce4.Files);
                    }
                    catch { }
                    string token = Regex.Replace((it.Name ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
                    chosen = bins.FirstOrDefault(a => want.Any(w => AssetName(a).Equals(w, StringComparison.OrdinalIgnoreCase)))
                        ?? bins.FirstOrDefault(a => AssetName(a).Equals("ovlmenu.ovl", StringComparison.OrdinalIgnoreCase))
                        ?? bins.FirstOrDefault(a => token.Length > 0 && Regex.Replace(Path.GetFileNameWithoutExtension(AssetName(a)).ToLowerInvariant(), "[^a-z0-9]", "") == token);
                    // No match: leave chosen null — scoring/manual beats pushing the wrong binary.
                }
            }
            if (chosen == null)
            {
                chosen = assets.Select(a => new { a, s = ScoreAsset(it, AssetName(a)) }).Where(x => x.s >= 0).OrderByDescending(x => x.s).Select(x => x.a).FirstOrDefault();
            }
            if (chosen == null && ((it.DownloadUrl ?? "").Length > 0 || CatalogHasDownloadUrl(it.Name))) chosen = "download.zip";
            if (chosen == null) { o.Detail = "No suitable release file found. Get it manually: " + page; return o; }

            // v1.7.20: catalog download_url (any source, not just GitHub) wins over release assets.
            string dlTemplate = it.DownloadUrl ?? "";
            if (dlTemplate.Length == 0)
            {
                try
                {
                    var ce2 = Catalog.Load().FirstOrDefault(c => c.Name.Equals(it.Name ?? "", StringComparison.OrdinalIgnoreCase));
                    if (ce2 != null) dlTemplate = ce2.DownloadUrl ?? "";
                }
                catch { }
            }
            if (dlTemplate.Length > 0 && (it.TagOverride ?? "").Length == 0)
                chosen = dlTemplate.Replace("{version}", tag.TrimStart('v', 'V')).Replace("{tag}", tag);
            // v1.7.26 future-proofing: if the best candidate stages nothing (new packaging
            // layout), try the other plausible release files before giving up as manual.
            var candidates = new List<string> { chosen };
            foreach (var a in assets.Select(x => new { x, s = ScoreAsset(it, AssetName(x)) }).Where(x => x.s >= 0).OrderByDescending(x => x.s).Take(5).Select(x => x.x))
                if (!candidates.Contains(a)) candidates.Add(a);
            string lastErr = "";
            foreach (var cand in candidates)
            {
                string an = AssetName(cand);
                progress("Downloading " + it.Name + " " + tag + ": " + an);
                string local = Path.Combine(work, Guid.NewGuid().ToString("N") + "_" + Regex.Replace(an, "[^A-Za-z0-9._-]", "_"));
                try { Download(cand, local); }
                catch (Exception ex) { lastErr = "Download failed (" + ex.Message + ")"; continue; }
                try
                {
                    string ln = an.ToLowerInvariant();
                    if (ln.EndsWith(".zip")) ExtractZip(it, local, bundle, o, skipped, atmoFile);
                    else if (ln.EndsWith(".7z") || ln.EndsWith(".rar") || ln.EndsWith(".tar")
                        || ln.EndsWith(".tar.gz") || ln.EndsWith(".tgz")
                        || ln.EndsWith(".tar.xz") || ln.EndsWith(".tar.bz2"))
                        Extract7z(it, local, bundle, o, skipped, atmoFile);
                    else if (ln.EndsWith(".nro") || ln.EndsWith(".ovl"))
                    {
                        string placed = CopyInto(local, bundle, PlaceFor(it, an), skipped);
                        if (placed != null) o.Files.Add(placed);
                    }
                    else lastErr = "Release file " + an + " needs manual steps";
                }
                catch (Exception ex) { lastErr = "Could not unpack " + an + " (" + ex.Message + ")"; }
                if (o.Files.Count > 0) break;
                if (candidates.Count > 1) progress("Nothing usable in " + an + " — trying the next release file…");
                lastErr = lastErr.Length > 0 ? lastErr : "Nothing usable in " + an;
            }
            o.Ok = o.Files.Count > 0;
            o.Detail = o.Ok ? o.Files.Count + " file(s)" : (lastErr.Length > 0 ? lastErr : "Nothing usable") + ". Get it manually: " + page;
            return o;
        }

        // v1.2.3: catalog components with "asset" + "target_path" — download exactly that release asset and place it at target_path.
        static BundleOutcome BuildAsset(BundleItem it, string bundle, string work, List<string> skipped, Action<string> progress, BundleOutcome o)
        {
            // v1.7.45: catalog download_url (overlay/HUD raw files) needs no release/tag at all.
            string directUrl = (it.DownloadUrl ?? "").Trim();
            if (directUrl.Length == 0)
            {
                try { var ce4 = Catalog.Load().FirstOrDefault(c => c.Name.Equals(it.Name ?? "", StringComparison.OrdinalIgnoreCase)); if (ce4 != null) directUrl = (ce4.DownloadUrl ?? "").Trim(); } catch { }
            }
            string tag = (it.TagOverride ?? "").Length > 0 ? it.TagOverride : LatestTag(it.Repo);
            if (tag.Length == 0 && directUrl.Length == 0) tag = ReleaseChecker.Latest(it.Repo)[0];
            if (tag.Length == 0 && directUrl.Length > 0) tag = "latest";
            string page = "https://github.com/" + it.Repo + "/releases";
            if (tag.Length == 0) { o.Detail = "Could not find the latest release of " + it.Repo + ". Download it from " + page; return o; }
            o.Version = tag;
            page = "https://github.com/" + it.Repo + "/releases/tag/" + Uri.EscapeDataString(tag);
            string url = directUrl.Length > 0 ? directUrl : AssetUrls(it.Repo, tag).FirstOrDefault(a => string.Equals(AssetName(a), it.Asset, StringComparison.OrdinalIgnoreCase));
            if (url == null && it.Asset.Equals("SwitchUpdater.ovl", StringComparison.OrdinalIgnoreCase))
                url = "https://raw.githubusercontent.com/twoonymice/SwitchUpdaterOverlay/main/switch/.overlays/SwitchUpdater.ovl";
            // v1.7.25: HUD plugin likewise ships in the repo, not as a release asset.
            if (url == null && it.Asset.Equals("libswitch_updater_hud.nro", StringComparison.OrdinalIgnoreCase))
                url = "https://raw.githubusercontent.com/twoonymice/SwitchUpdaterOverlay/main/hud/libswitch_updater_hud.nro";
            if (url == null) { o.Detail = "The latest release " + tag + " has no file named " + it.Asset + ". Get it manually: " + page; return o; }
            progress("Downloading " + it.Name + " " + tag + ": " + it.Asset);
            string local = Path.Combine(work, Guid.NewGuid().ToString("N") + "_" + Regex.Replace(it.Asset, "[^A-Za-z0-9._-]", "_"));
            try { Download(url, local); }
            catch (Exception ex) { o.Detail = "Download failed (" + ex.Message + "). Get it manually: " + page; return o; }
            string placed = CopyInto(local, bundle, it.TargetPath.Replace('\\', '/').TrimStart('/'), skipped);
            if (placed != null) o.Files.Add(placed);
            o.Ok = o.Files.Count > 0;
            o.Detail = o.Ok ? "1 file(s) -> " + placed + " (" + new FileInfo(local).Length.ToString("N0") + " bytes)" : "Could not place " + it.Asset + " at " + it.TargetPath;
            return o;
        }

        public static List<BundleOutcome> Build(List<BundleItem> items, string bundle, string modeLabel, Action<string> progress, Func<bool> cancelled)
        {
            Directory.CreateDirectory(bundle);
            string work = Path.Combine(Path.GetTempPath(), "sua_bundle_dl_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            var results = new List<BundleOutcome>();
            var skipped = new List<string>();
            try
            {
                int i = 0;
                foreach (var it in items)
                {
                    if (cancelled != null && cancelled()) break;
                    i++;
                    progress("(" + i + "/" + items.Count + ") " + it.Name);
                    BundleOutcome o;
                    try { o = BuildOne(it, bundle, work, skipped, progress); }
                    catch (Exception ex) { o = new BundleOutcome { Name = it.Name, Detail = "Failed: " + ex.Message }; }
                    results.Add(o);
                    progress((o.Ok ? "  OK   " : "  SKIP ") + it.Name + " " + o.Version + " — " + o.Detail);
                }
            }
            finally { try { Directory.Delete(work, true); } catch { } }
            WriteHowTo(bundle, modeLabel, results, skipped);
            return results;
        }

        public class SdPushOutcome
        {
            public bool Ok, Refused, Blocked;
            public string Message = "";
            public int Written, Verified;
            public List<string> ProtectedSkipped = new List<string>();
            public List<string> Log = new List<string>();
            public PreflightReport Preflight;
        }

        // v1.3.1: "Push directly via USB / SD Card Reader" — downloads the selected components into a temporary
        // SD-layout folder, then writes them straight onto the chosen SD drive (pre-flight + automatic backup + heartbeat guard).
        public static SdPushOutcome PushDirectToSd(List<BundleItem> items, string sdRoot, Action<string> progress, Func<bool> cancelled)
        {
            var res = new SdPushOutcome();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };
            if (string.IsNullOrEmpty(sdRoot) || !Directory.Exists(sdRoot)) { res.Message = "The chosen SD card drive is not available."; res.Blocked = true; return res; }
            string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\";
            if (string.Equals(Path.GetFullPath(sdRoot).TrimEnd('\\') + "\\", sys, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(sdRoot).TrimEnd('\\').Length <= 2) { res.Message = "Refusing to write to the Windows system drive " + sys + "."; res.Blocked = true; return res; }
            string stage = Path.Combine(Path.GetTempPath(), "sua_usbsd_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try
            {
                log("Downloading selected updates into a temporary folder…");
                var built = Build(items, stage, "USB / SD card", m => log("  " + m), cancelled);
                var files = Directory.GetFiles(stage, "*", SearchOption.AllDirectories)
                    .Select(f => f.Substring(stage.Length).TrimStart('\\', '/').Replace('\\', '/'))
                    .Where(f => !f.Equals("HOW_TO_COPY_TO_SD.txt", StringComparison.OrdinalIgnoreCase)).ToList();
                var target = new SdPushTarget(sdRoot);
                long est = files.Sum(f => new FileInfo(Path.Combine(stage, f.Replace('/', Path.DirectorySeparatorChar))).Length);
                res.Preflight = Preflight.Run(target, est, "", true);
                log("Pre-Flight Check:\n" + res.Preflight.Text());
                if (res.Preflight.Blocked) { res.Blocked = true; res.Refused = res.Preflight.Items.Any(i => i.Name == "Smash Heartbeat Guard" && i.Level == "bad"); res.Message = "Pre-Flight Check blocked writing to " + sdRoot + ". Nothing was written."; return res; }
                if (files.Count == 0) { res.Message = "Nothing could be downloaded."; return res; }
                var bk = BackupManager.Begin("usb_sd_bundle");
                if (bk != null) bk.Target = target.Describe();
                foreach (var rel in files)
                {
                    if (cancelled != null && cancelled()) break;
                    if (OfflineBundle.IsProtected(rel) || StarterEssentials.IsPersonalConfig(rel)) { res.ProtectedSkipped.Add(rel); continue; }
                    string local = Path.Combine(stage, rel.Replace('/', Path.DirectorySeparatorChar));
                    try
                    {
                        int slash = rel.LastIndexOf('/');
                        if (slash > 0) target.MakeDir(rel.Substring(0, slash));
                        BackupManager.BeforeChange(target, rel);
                        target.Put(rel, local);
                        res.Written++;
                        if (target.Size(rel) == new FileInfo(local).Length) res.Verified++;
                    }
                    catch (Exception ex) { log("  FAIL " + rel + ": " + ex.Message); }
                }
                string bm = BackupManager.End();
                if (bm.Length > 0) log(bm);
                res.Ok = res.Written > 0 && res.Verified == res.Written;
                int bad = built.Count(o => !o.Ok);
                res.Message = res.Verified + " of " + files.Count + " file(s) written and size-verified on " + sdRoot + (bad > 0 ? "; " + bad + " component(s) need manual steps." : ".") +
                              (res.ProtectedSkipped.Count > 0 ? " Personal configs left untouched." : "") + (bm.Length > 0 ? " " + bm : "");
                log(res.Message);
                return res;
            }
            finally { try { Directory.Delete(stage, true); } catch { } }
        }

        public static void WriteHowTo(string bundle, string modeLabel, List<BundleOutcome> results, List<string> skipped)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Switch SD Update Bundle — made by Switch Mods Auto-Updater v" + RemoteSources.AppVersion);
            sb.AppendLine("Created: " + DateTime.Now.ToString("yyyy-MM-dd hh:mm tt") + "   Selection: " + modeLabel);
            sb.AppendLine();
            sb.AppendLine("This folder is laid out exactly like the root of your Switch SD card.");
            sb.AppendLine();
            sb.AppendLine("HOW TO COPY TO YOUR SD CARD");
            sb.AppendLine("  1. Turn off the Switch and put its SD card into this PC (SD card reader).");
            sb.AppendLine("  2. Open this folder, select everything INSIDE it (Ctrl+A) and copy it (Ctrl+C).");
            sb.AppendLine("     Do not copy the folder itself — copy its contents.");
            sb.AppendLine("  3. Open the SD card drive (the root, where the atmosphere, bootloader and switch folders are) and paste (Ctrl+V).");
            sb.AppendLine("  4. When Windows asks, choose \"Replace the files in the destination\" / Merge.");
            sb.AppendLine("  5. If you updated Hekate: copy the new hekate_ctcaer_x.x.x.bin from the Hekate release to your injector,");
            sb.AppendLine("     or rename it if you boot Hekate from another device.");
            sb.AppendLine("  6. Safely eject the SD card, put it back in the Switch and power on.");
            sb.AppendLine();
            sb.AppendLine("Your personal configs are not included, so your existing settings stay as they are.");
            sb.AppendLine();
            var ok = results.Where(r => r.Ok).ToList();
            var bad = results.Where(r => !r.Ok).ToList();
            sb.AppendLine("BUNDLED (" + ok.Count + ")");
            foreach (var r in ok)
            {
                sb.AppendLine("  - " + r.Name + " " + r.Version);
                foreach (var f in r.Files.Distinct().OrderBy(f => f)) sb.AppendLine("        " + f);
            }
            sb.AppendLine();
            if (bad.Count > 0)
            {
                sb.AppendLine("NEEDS MANUAL STEPS (" + bad.Count + ")");
                foreach (var r in bad) sb.AppendLine("  - " + r.Name + ": " + r.Detail);
                sb.AppendLine();
            }
            if (skipped.Count > 0)
            {
                sb.AppendLine("LEFT OUT ON PURPOSE");
                foreach (var s in skipped.Distinct()) sb.AppendLine("  - " + s);
                sb.AppendLine();
            }
            File.WriteAllText(Path.Combine(bundle, "HOW_TO_COPY_TO_SD.txt"), sb.ToString(), new UTF8Encoding(false));
        }
    }

    public class BundleDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));

        readonly List<BundleItem> updates, selected, everything;
        RadioButton rbUpdates, rbSelected, rbAll;
        ListBox list;
        TextBox folderBox, logBox;
        TextBlock countText, summaryText;
        ProgressBar progress;
        Button buildBtn, openBtn, browseBtn, closeBtn;
        RadioButton rbFolderDest, rbSdDest;
        ComboBox sdDriveBox;
        void RefreshSdDrives()
        {
            sdDriveBox.Items.Clear();
            foreach (var d in StarterEssentials.CandidateDrives()) sdDriveBox.Items.Add(StarterEssentials.DescribeDrive(d));
            if (sdDriveBox.Items.Count > 0) sdDriveBox.SelectedIndex = 0;
        }
        volatile bool cancel;
        bool running;
        string builtFolder;

        public const string UsbToolsTip = "No SD card reader needed to push over USB: plug your Switch into this PC with a USB-C cable and open Hekate → Tools → USB Tools → SD Card. The SD card mounts as a regular Windows drive letter — pick that drive below. You can also save to a PC folder or use an SD card reader.";
        TextBlock usbTipText;
        public string UsbTipTextForTest { get { return usbTipText == null ? null : usbTipText.Text; } }

        public BundleDialog(Window owner, List<BundleItem> updates, List<BundleItem> selected, List<BundleItem> everything)
        {
            this.updates = updates; this.selected = selected; this.everything = everything;
            Owner = owner;
            Title = "Offline Push — SD Update Bundle (PC folder or USB / SD card)";
            Width = 760; Height = 720; MinWidth = 640; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            var wa = SystemParameters.WorkArea;
            if (Height > wa.Height) Height = wa.Height;

            var root = new DockPanel { Margin = new Thickness(16) };
            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = "Offline SD Update Bundle", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Fg });
            head.Children.Add(new TextBlock
            {
                Text = "If Wi-Fi FTP isn't connecting, or you'd rather update by hand with an SD card reader, Switch Mods Auto-Updater can download the latest files and organise them into one ready-to-copy folder, laid out exactly like the root of your Switch SD card (atmosphere, bootloader, switch, switch/.overlays, Smash plugins…). Your personal configs are never included. Nothing is sent to the Switch.",
                TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(0, 6, 0, 6)
            });
            // v1.3.8: Eric's Hekate USB Tools tip — no separate SD card reader needed.
            usbTipText = new TextBlock
            {
                Text = UsbToolsTip,
                TextWrapping = TextWrapping.Wrap, Foreground = Fg, Margin = new Thickness(0, 0, 0, 10)
            };
            head.Children.Add(usbTipText);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var bottom = new StackPanel();
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            buildBtn = Btn("Build Bundle", true, (s, e) => StartBuild());
            openBtn = Btn("Open Bundle Folder", false, (s, e) => { try { if (builtFolder != null) System.Diagnostics.Process.Start("explorer.exe", "\"" + builtFolder + "\""); } catch { } });
            openBtn.IsEnabled = false;
            closeBtn = Btn("Close", false, (s, e) => { if (running) cancel = true; else Close(); });
            btnRow.Children.Add(buildBtn); btnRow.Children.Add(openBtn); btnRow.Children.Add(closeBtn);
            bottom.Children.Add(btnRow);
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);

            var body = new DockPanel();
            var opts = new StackPanel();
            opts.Children.Add(new TextBlock { Text = "What to bundle", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            rbUpdates = Radio("Only updates needed (" + updates.Count + ") — every row currently marked \"Update available\"", updates.Count > 0);
            rbSelected = Radio("Checked items only (" + selected.Count + ") — rows you selected in the table (Ctrl+click to select several)", selected.Count > 0);
            rbAll = Radio("Bundle everything (even if already up to date) (" + everything.Count + ") — a complete all-in-one SD card pack of every tracked/installed item", everything.Count > 0);
            opts.Children.Add(rbUpdates);
            if (selected.Count > 0) opts.Children.Add(rbSelected);
            opts.Children.Add(rbAll);
            if (updates.Count > 0) rbUpdates.IsChecked = true;
            else if (selected.Count > 0) rbSelected.IsChecked = true;
            else rbAll.IsChecked = true;
            if (everything.Count == 0 && updates.Count == 0) { rbAll.IsEnabled = false; }

            countText = new TextBlock { Foreground = Accent, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) };
            opts.Children.Add(countText);
            DockPanel.SetDock(opts, Dock.Top); body.Children.Add(opts);

            var folderPanel = new DockPanel { Margin = new Thickness(0, 8, 0, 6) };
            var fl = new TextBlock { Text = "Save bundle to:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            DockPanel.SetDock(fl, Dock.Left); folderPanel.Children.Add(fl);
            browseBtn = Btn("Browse…", false, (s, e) => Browse());
            DockPanel.SetDock(browseBtn, Dock.Right); folderPanel.Children.Add(browseBtn);
            folderBox = new TextBox { Text = OfflineBundle.DefaultFolder(), Background = Panel2, Foreground = Fg, BorderThickness = new Thickness(0), Padding = new Thickness(6, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center };
            folderPanel.Children.Add(folderBox);
            DockPanel.SetDock(folderPanel, Dock.Top); body.Children.Add(folderPanel);

            // v1.3.1: choose between a ready-to-copy folder and writing directly to a USB-mounted / reader SD card.
            var dest = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };
            dest.Children.Add(new TextBlock { Text = "Where to put the updates", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            rbFolderDest = new RadioButton { Content = "Save to a ready-to-copy folder on this PC (folder above + HOW_TO_COPY_TO_SD.txt)", Foreground = Fg, IsChecked = true, GroupName = "bundledest", Margin = new Thickness(0, 2, 0, 2) };
            rbSdDest = new RadioButton { Content = "Push directly via USB / SD Card Reader (writes the selected updates straight onto the SD card)", Foreground = Fg, GroupName = "bundledest", Margin = new Thickness(0, 2, 0, 2) };
            var sdRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 2) };
            sdDriveBox = new ComboBox { Width = 520 };
            RefreshSdDrives();
            sdRow.Children.Add(sdDriveBox);
            sdRow.Children.Add(Btn("Refresh", false, (s2, e2) => RefreshSdDrives()));
            dest.Children.Add(rbFolderDest); dest.Children.Add(rbSdDest); dest.Children.Add(sdRow);
            dest.Children.Add(new TextBlock { Text = "To mount your Switch SD card over USB: boot Hekate → Tools → USB Tools → SD Card, then plug the Switch into this PC. Or put the card in a microSD reader. Pick the SD drive carefully — never C:.", Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 2) });
            dest.Children.Add(new TextBlock { Text = "The direct SD path runs the Pre-Flight Check and backs up existing files automatically before replacing them; personal configs are never overwritten.", Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 2) });
            DockPanel.SetDock(dest, Dock.Top); body.Children.Add(dest);
            rbSdDest.Checked += (s2, e2) => { buildBtn.Content = "Push to SD Card"; };
            rbFolderDest.Checked += (s2, e2) => { buildBtn.Content = "Build Bundle"; };

            progress = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 2, 0, 4), Foreground = Accent, Background = Panel2, BorderThickness = new Thickness(0) };
            DockPanel.SetDock(progress, Dock.Top); body.Children.Add(progress);
            summaryText = new TextBlock { Foreground = Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
            DockPanel.SetDock(summaryText, Dock.Bottom); body.Children.Add(summaryText);
            logBox = new TextBox { IsReadOnly = true, Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x14)), Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD1, 0xE0)), BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas"), FontSize = 12, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap };
            DockPanel.SetDock(logBox, Dock.Bottom);

            list = new ListBox { Background = Panel, Foreground = Fg, BorderThickness = new Thickness(0), MinHeight = 80 };
            var lists = new Grid();
            lists.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
            lists.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            Grid.SetRow(list, 0); lists.Children.Add(list);
            Grid.SetRow(logBox, 1); logBox.Margin = new Thickness(0, 6, 0, 0); lists.Children.Add(logBox);
            body.Children.Add(lists);
            root.Children.Add(body);
            Content = root;

            rbUpdates.Checked += (s, e) => RefreshList();
            rbSelected.Checked += (s, e) => RefreshList();
            rbAll.Checked += (s, e) => RefreshList();
            RefreshList();
            Closing += (s, e) => { if (running) { cancel = true; e.Cancel = true; } };
        }

        Button Btn(string text, bool primary, RoutedEventHandler h)
        {
            var b = new Button { Content = text, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 5, 14, 5), Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += h;
            return b;
        }

        RadioButton Radio(string text, bool enabled)
        {
            return new RadioButton { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = enabled ? Fg : Muted }, IsEnabled = enabled, Margin = new Thickness(0, 3, 0, 3), Foreground = Fg, GroupName = "bundle" };
        }

        List<BundleItem> Current()
        {
            if (rbSelected.IsChecked == true) return selected;
            if (rbAll.IsChecked == true) return everything;
            return updates;
        }

        string ModeLabel()
        {
            if (rbSelected.IsChecked == true) return "Checked items only";
            if (rbAll.IsChecked == true) return "Bundle everything (even if already up to date)";
            return "Only updates needed";
        }

        void RefreshList()
        {
            var items = Current();
            list.Items.Clear();
            foreach (var it in items) list.Items.Add(it.Category + "  ·  " + it.Name + (it.Status.Length > 0 ? "  — " + it.Status : "") + (it.Repo.Length == 0 ? "  (no public release source)" : ""));
            countText.Text = items.Count + " component(s) will be bundled";
            buildBtn.IsEnabled = items.Count > 0 && !running;
        }

        void Browse()
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog())
            {
                d.Description = "Choose where to create the SD update bundle folder";
                d.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    folderBox.Text = Path.Combine(d.SelectedPath, "SwitchSD_UpdateBundle_" + DateTime.Now.ToString("yyyy-MM-dd"));
            }
        }

        void Log(string s) { logBox.AppendText(s + "\r\n"); logBox.ScrollToEnd(); }

        void StartSdPush()
        {
            var items = Current().ToList();
            if (items.Count == 0) return;
            if (sdDriveBox.SelectedItem == null) { MessageBox.Show(this, "No SD card drive found. Plug in the SD card (reader or Hekate USB Tools) and click Refresh.", Title); return; }
            string drive = sdDriveBox.SelectedItem.ToString().Split(' ')[0];
            if (MessageBox.Show(this, "Write " + items.Count + " component(s) directly to SD card drive " + drive + "?\n\nMake sure this is your Switch SD card. Existing files being replaced are backed up automatically; personal configs are never overwritten.", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            running = true; cancel = false;
            buildBtn.IsEnabled = false;
            closeBtn.Content = "Cancel";
            logBox.Clear(); summaryText.Text = "";
            progress.IsIndeterminate = true;
            var thread = new Thread(() =>
            {
                OfflineBundle.SdPushOutcome res = null; string error = null;
                try { res = OfflineBundle.PushDirectToSd(items, drive, msg => Dispatcher.BeginInvoke(new Action(() => Log(msg))), () => cancel); }
                catch (Exception ex) { error = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    running = false; progress.IsIndeterminate = false; progress.Value = 100;
                    closeBtn.Content = "Close"; buildBtn.IsEnabled = true;
                    summaryText.Text = error != null ? "SD push failed: " + error : res.Message + " Safely eject the SD card before putting it back in the Switch.";
                    // v1.6.2: optional automatic RCM dongle Hekate sync after Offline Push.
                    try
                    {
                        var mw = Owner as MainWindow;
                        if (mw != null && error == null && res != null && res.Ok)
                            mw.MaybeAutoSyncDongleAfterPushV162(items.Select(i => i.Name).ToList(), note => { summaryText.Text = summaryText.Text + "\n" + note; });
                    }
                    catch { }
                }));
            });
            thread.IsBackground = true; thread.Start();
        }

        void StartBuild()
        {
            if (rbSdDest != null && rbSdDest.IsChecked == true) { StartSdPush(); return; }
            var items = Current().ToList();
            if (items.Count == 0) return;
            string folder = folderBox.Text.Trim();
            if (folder.Length == 0) return;
            try { folder = Path.GetFullPath(folder); }
            catch (Exception ex) { MessageBox.Show(this, "That folder path isn't valid: " + ex.Message, Title); return; }
            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            {
                if (MessageBox.Show(this, "The folder already exists and isn't empty:\n" + folder + "\n\nAdd/replace bundle files there?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            }
            string mode = ModeLabel();
            running = true; cancel = false;
            buildBtn.IsEnabled = false; browseBtn.IsEnabled = false; openBtn.IsEnabled = false;
            closeBtn.Content = "Cancel";
            logBox.Clear(); summaryText.Text = "";
            progress.IsIndeterminate = true;
            Log("Building bundle in " + folder);
            var thread = new Thread(() =>
            {
                List<BundleOutcome> res = null; string error = null;
                try
                {
                    res = OfflineBundle.Build(items, folder, mode,
                        msg => Dispatcher.BeginInvoke(new Action(() => Log(msg))),
                        () => cancel);
                }
                catch (Exception ex) { error = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    running = false;
                    progress.IsIndeterminate = false; progress.Value = 100;
                    closeBtn.Content = "Close"; browseBtn.IsEnabled = true;
                    buildBtn.IsEnabled = true;
                    if (error != null) { summaryText.Text = "Bundle failed: " + error; return; }
                    int ok = res.Count(r => r.Ok), bad = res.Count - ok;
                    builtFolder = folder; openBtn.IsEnabled = true;
                    summaryText.Text = (cancel ? "Cancelled. " : "Done. ") + ok + " component(s) bundled into " + folder
                        + (bad > 0 ? "; " + bad + " need manual steps (listed in HOW_TO_COPY_TO_SD.txt)." : ".")
                        + " HOW_TO_COPY_TO_SD.txt explains how to copy it to the SD card.";
                    // v1.6.2: optional automatic RCM dongle Hekate sync after Offline Push.
                    try
                    {
                        var mw = Owner as MainWindow;
                        if (mw != null && ok > 0)
                            mw.MaybeAutoSyncDongleAfterPushV162(res.Where(x => x.Ok).Select(x => x.Name).ToList(), note => { summaryText.Text = summaryText.Text + "\n" + note; });
                    }
                    catch { }
                }));
            });
            thread.IsBackground = true;
            thread.Start();
        }
    }
}
