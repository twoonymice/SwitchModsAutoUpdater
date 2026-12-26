// v1.3.0: Dedicated App Self-Updater — checks public GitHub releases (no API rate limit),
// downloads SwitchModsAutoUpdater-share.zip, extracts SwitchModsAutoUpdater.exe + sources_catalog.json
// (preserving user configs), writes a %TEMP% swap .bat that waits for PID exit, swaps the exe, and relaunches.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class AppReleaseInfo
    {
        public string Repo = "twoonymice/SwitchModsAutoUpdater";
        public string LatestTag = "";
        public string ReleaseUrl = "";
        public string ShareZipUrl = "";
        public string ExeUrl = "";          // v1.6.1: standalone SwitchModsAutoUpdater.exe asset (fallback when no share zip)
        public bool UpdateAvailable = false;

        // v1.6.1: preferred download — the share zip when present, otherwise the standalone exe.
        public string DownloadUrl { get { return !string.IsNullOrEmpty(ShareZipUrl) ? ShareZipUrl : (ExeUrl ?? ""); } }
        public bool UsesExeFallback { get { return string.IsNullOrEmpty(ShareZipUrl) && !string.IsNullOrEmpty(ExeUrl); } }
        public bool HasInstallPackage { get { return !string.IsNullOrEmpty(DownloadUrl); } }
        public string Error = "";
    }

    public static class SelfUpdater
    {
        public const string DefaultRepo = "twoonymice/SwitchModsAutoUpdater";

        public static string ResolveRepo()
        {
            try
            {
                var cfg = RemoteSources.LoadConfig();
                if (!string.IsNullOrEmpty(cfg.SelfUpdateRepo) && cfg.SelfUpdateRepo.Contains("/"))
                    return cfg.SelfUpdateRepo.Trim();
            }
            catch { }
            return DefaultRepo;
        }

        public static AppReleaseInfo CheckLatest(string repoOverride = null)
        {
            string repo = !string.IsNullOrEmpty(repoOverride) ? repoOverride : ResolveRepo();
            var info = new AppReleaseInfo { Repo = repo, ReleaseUrl = "https://github.com/" + repo + "/releases/latest" };
            try
            {
                string tag = OfflineBundle.LatestTag(repo);
                if (string.IsNullOrEmpty(tag))
                {
                    info.Error = "Could not determine latest release tag from GitHub.";
                    return info;
                }
                info.LatestTag = tag;
                info.ReleaseUrl = "https://github.com/" + repo + "/releases/tag/" + tag;
                var cmp = ReleaseChecker.Compare(tag, RemoteSources.AppVersion);
                info.UpdateAvailable = cmp != null && cmp.Value > 0;

                var assets = OfflineBundle.AssetUrls(repo, tag);
                ResolveAssets(info, assets);
            }
            catch (Exception ex)
            {
                info.Error = ex.Message;
            }
            return info;
        }

        // v1.7.91: one-restart auto-update. The startup check result can be
        // minutes old by staging time (busy wait); a release published in
        // between must win so we never install an intermediate version and
        // restart again. Pure: fresh only when valid + strictly newer.
        public static AppReleaseInfo FreshestV1791(AppReleaseInfo current, AppReleaseInfo fresh)
        {
            if (current == null) return fresh;
            if (fresh == null || !string.IsNullOrEmpty(fresh.Error) || !fresh.UpdateAvailable || !fresh.HasInstallPackage) return current;
            var cmp = ReleaseChecker.Compare(fresh.LatestTag, current.LatestTag);
            return cmp != null && cmp.Value > 0 ? fresh : current;
        }

        // v1.7.92: staged-exe verification. A swap must never install an exe
        // whose file version is not the target tag (stale/cached/wrong asset
        // would restart into the same version and auto-update forever).
        public static bool VersionMatchesTagV1792(string fileVersion, string tag)
        {
            string fv = (fileVersion ?? "").Trim().TrimStart('v', 'V');
            string tg = (tag ?? "").Trim().TrimStart('v', 'V');
            if (fv.Length == 0 || tg.Length == 0) return false;
            string[] a = fv.Split('.'), b = tg.Split('.');
            if (a.Length < 3 || b.Length < 3) return string.Equals(fv, tg, StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < 3; i++)
            {
                int x, y;
                if (!int.TryParse(a[i], out x) || !int.TryParse(b[i], out y) || x != y) return false;
            }
            return true;
        }
        public static string ExeFileVersionV1792(string path)
        {
            try { return FileVersionInfo.GetVersionInfo(path).FileVersion ?? ""; } catch { return ""; }
        }
        public static bool VerifyStagedExeV1792(string stagedExe, string tag, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(stagedExe) || !File.Exists(stagedExe) || !LooksLikeWindowsExe(stagedExe))
            { error = "Downloaded SwitchModsAutoUpdater.exe is missing or not a valid Windows program."; return false; }
            string fv = ExeFileVersionV1792(stagedExe);
            if (!VersionMatchesTagV1792(fv, tag))
            { error = "Downloaded exe version (" + (fv.Length > 0 ? fv : "unknown") + ") does not match release " + tag + "; not swapping (would restart into the wrong version)."; return false; }
            return true;
        }
        // v1.7.92: loop guard (pure). Block auto-retry of the same tag for
        // 24h after an attempted swap; a newer tag is never blocked.
        public static bool AutoUpdateLoopBlockedV1792(string attemptTag, string attemptUtcIso, string targetTag, DateTime nowUtc)
        {
            string a = (attemptTag ?? "").Trim().TrimStart('v', 'V');
            string t = (targetTag ?? "").Trim().TrimStart('v', 'V');
            if (a.Length == 0 || t.Length == 0 || !string.Equals(a, t, StringComparison.OrdinalIgnoreCase)) return false;
            DateTime when;
            if (!DateTime.TryParse(attemptUtcIso, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out when))
                return true;   // same tag, unknown time: fail safe, popup instead
            return (nowUtc - when) < TimeSpan.FromHours(24);
        }

        // v1.6.1: pick the share zip (preferred) and the standalone exe (fallback) from a release's asset URLs.
        public static void ResolveAssets(AppReleaseInfo info, IEnumerable<string> assets)
        {
            if (info == null) return;
            var list = (assets ?? new List<string>()).Where(u => !string.IsNullOrEmpty(u)).ToList();
            info.ShareZipUrl = list.FirstOrDefault(u => AssetFileName(u).Equals("SwitchModsAutoUpdater-share.zip", StringComparison.OrdinalIgnoreCase))
                ?? list.FirstOrDefault(u => AssetFileName(u).EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                ?? "";
            info.ExeUrl = list.FirstOrDefault(u => AssetFileName(u).Equals("SwitchModsAutoUpdater.exe", StringComparison.OrdinalIgnoreCase)) ?? "";
        }

        static string AssetFileName(string url)
        {
            string u = url ?? "";
            int q = u.IndexOfAny(new[] { '?', '#' });
            if (q >= 0) u = u.Substring(0, q);
            int i = u.LastIndexOf('/');
            return i >= 0 ? u.Substring(i + 1) : u;
        }

        static bool LooksLikeWindowsExe(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length < 64 * 1024) return false;
                using (var f = File.OpenRead(path)) return f.ReadByte() == 'M' && f.ReadByte() == 'Z';
            }
            catch { return false; }
        }

        // Downloads share zip to tempDir and extracts SwitchModsAutoUpdater.exe and sources_catalog.json (never touches user configs).
        // v1.6.1: if the release has no zip asset, downloads the standalone SwitchModsAutoUpdater.exe instead (catalog left unchanged).
        // v1.7.95: cache-bust an asset download URL (stale CDN/asset list
        // served the previous version's zip under the new tag).
        public static string CacheBustAssetUrlV1795(string url, long ticks)
        {
            string u = url ?? "";
            if (u.Length == 0) return u;
            return u + (u.Contains("?") ? "&" : "?") + "nocache=" + ticks;
        }
        // v1.7.95: retry once when the staged exe version mismatches the
        // release tag (stale asset list); never loop.
        public static bool ShouldRetryStagedMismatchV1795(string error, bool alreadyRetried)
        {
            return !alreadyRetried && !string.IsNullOrEmpty(error)
                && error.IndexOf("does not match release", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Downloads + verifies; on a staged-version mismatch (stale asset
        // list/CDN), re-fetches the fresh latest tag + assets no-cache and
        // retries staging ONCE with those URLs. info is updated in place to
        // the fresh release so callers log/record the tag actually staged.
        public static bool StageRelease(AppReleaseInfo info, string tempDir, out string stagedExe, out string stagedCatalog, out string error)
        {
            bool mismatch;
            if (StageReleaseOnceV1795(info, tempDir, out stagedExe, out stagedCatalog, out error, out mismatch)) return true;
            if (!mismatch || !ShouldRetryStagedMismatchV1795(error, false)) return false;
            string firstError = error;
            AppReleaseInfo fresh = null;
            try { fresh = CheckLatest(info != null ? info.Repo : null); } catch { }
            if (fresh == null || !string.IsNullOrEmpty(fresh.Error) || !fresh.HasInstallPackage)
            {
                error = firstError + " Re-fetching the latest release assets also failed"
                    + (fresh != null && !string.IsNullOrEmpty(fresh.Error) ? " (" + fresh.Error + ")" : "")
                    + "; try again in a few minutes.";
                stagedExe = ""; stagedCatalog = "";
                return false;
            }
            if (info != null)
            {
                info.Repo = fresh.Repo; info.LatestTag = fresh.LatestTag; info.ReleaseUrl = fresh.ReleaseUrl;
                info.ShareZipUrl = fresh.ShareZipUrl; info.ExeUrl = fresh.ExeUrl;
                info.UpdateAvailable = fresh.UpdateAvailable; info.Error = "";
            }
            string retryDir = Path.Combine(tempDir, "retry-v1795");
            bool mismatch2;
            if (StageReleaseOnceV1795(info, retryDir, out stagedExe, out stagedCatalog, out error, out mismatch2)) return true;
            error = "Update failed after re-fetching the latest release assets: " + error
                + " (first attempt: " + firstError + ") The release assets may still be propagating; try again in a few minutes or download manually from "
                + (info != null && !string.IsNullOrEmpty(info.ReleaseUrl) ? info.ReleaseUrl : "the GitHub releases page") + ".";
            stagedExe = ""; stagedCatalog = "";
            return false;
        }

        static bool StageReleaseOnceV1795(AppReleaseInfo info, string tempDir, out string stagedExe, out string stagedCatalog, out string error, out bool versionMismatch)
        {
            stagedExe = ""; stagedCatalog = ""; error = ""; versionMismatch = false;
            if (info != null && string.IsNullOrEmpty(info.ShareZipUrl) && !string.IsNullOrEmpty(info.ExeUrl))
                return StageStandaloneExe(info, tempDir, out stagedExe, out error, out versionMismatch);
            if (info == null || string.IsNullOrEmpty(info.ShareZipUrl))
            {
                error = "No SwitchModsAutoUpdater-share.zip or SwitchModsAutoUpdater.exe download found on release " + (info != null ? info.LatestTag : "") + ".";
                return false;
            }
            Directory.CreateDirectory(tempDir);
            string zipPath = Path.Combine(tempDir, "SwitchModsAutoUpdater-share.zip");
            string extractDir = Path.Combine(tempDir, "extracted");
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(CacheBustAssetUrlV1795(info.ShareZipUrl, DateTime.UtcNow.Ticks));
                req.Headers[HttpRequestHeader.CacheControl] = "no-cache";
                req.Headers[HttpRequestHeader.Pragma] = "no-cache";
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 180000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var f = File.Create(zipPath))
                    s.CopyTo(f);

                string extractErr;
                if (!ArchiveExtractV1761.TryExtract(zipPath, extractDir, out extractErr))
                { error = "Could not extract the downloaded release: " + extractErr; return false; }
                stagedExe = Directory.GetFiles(extractDir, "SwitchModsAutoUpdater.exe", SearchOption.AllDirectories).FirstOrDefault() ?? "";
                stagedCatalog = Directory.GetFiles(extractDir, "sources_catalog.json", SearchOption.AllDirectories).FirstOrDefault() ?? "";
                if (string.IsNullOrEmpty(stagedExe) || !File.Exists(stagedExe))
                {
                    error = "SwitchModsAutoUpdater.exe was not found inside the downloaded release zip.";
                    return false;
                }
                if (!VerifyStagedExeV1792(stagedExe, info.LatestTag, out error))
                { versionMismatch = ShouldRetryStagedMismatchV1795(error, false); return false; }   // v1.7.92/v1.7.95
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        // v1.6.1: downloads the standalone exe asset directly; stagedCatalog stays "" so the swap script leaves sources_catalog.json alone.
        static bool StageStandaloneExe(AppReleaseInfo info, string tempDir, out string stagedExe, out string error, out bool versionMismatch)
        {
            stagedExe = ""; error = ""; versionMismatch = false;
            Directory.CreateDirectory(tempDir);
            string exePath = Path.Combine(tempDir, "SwitchModsAutoUpdater.exe");
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(CacheBustAssetUrlV1795(info.ExeUrl, DateTime.UtcNow.Ticks));
                req.Headers[HttpRequestHeader.CacheControl] = "no-cache";
                req.Headers[HttpRequestHeader.Pragma] = "no-cache";
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 180000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var f = File.Create(exePath))
                    s.CopyTo(f);
                if (!VerifyStagedExeV1792(exePath, info.LatestTag, out error))
                { versionMismatch = ShouldRetryStagedMismatchV1795(error, false); return false; }   // v1.7.92/v1.7.95
                stagedExe = exePath;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        // Writes a clean %TEMP% swap .bat that waits for waitPid to exit, copies stagedExe -> targetExe (and optional catalog),
        // optionally relaunches targetExe, and cleans up tempDir + itself.
        public static string WriteSwapBatch(int waitPid, string stagedExe, string targetExe, string stagedCatalog, string targetCatalog, string tempDir, bool relaunch)
        {
            string batPath = Path.Combine(Path.GetTempPath(), "sua_selfupdate_" + Guid.NewGuid().ToString("N") + ".bat");
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("setlocal");
            // v1.7.92: exact-PID match (quoted CSV field; a bare substring
            // match could wait on an unrelated PID) and a wait cap so a
            // process that never exits cannot hang the swap forever.
            if (waitPid > 0)
            {
                sb.AppendLine("set waits=0");
                sb.AppendLine(":waitloop");
                sb.AppendLine("tasklist /FI \"PID eq " + waitPid + "\" /FO CSV /NH 2>NUL | find \"\\\"" + waitPid + "\\\"\" >NUL");
                sb.AppendLine("if errorlevel 1 goto waitdone");
                sb.AppendLine("set /a waits+=1");
                sb.AppendLine("if %waits% GEQ 45 goto waitdone");
                sb.AppendLine("ping -n 2 127.0.0.1 >NUL");
                sb.AppendLine("goto waitloop");
                sb.AppendLine(":waitdone");
            }
            // v1.7.92: longer copy retries, then the rename trick (a running
            // or locked exe can still be renamed), then restore + error log.
            // Previously copy failure was silent and the OLD exe relaunched,
            // so auto-update looped forever on the same version.
            sb.AppendLine("set retries=0");
            sb.AppendLine(":copyloop");
            sb.AppendLine("copy /Y \"" + stagedExe + "\" \"" + targetExe + "\" >NUL 2>&1");
            sb.AppendLine("if not errorlevel 1 goto copyok");
            sb.AppendLine("set /a retries+=1");
            sb.AppendLine("if %retries% LSS 60 (");
            sb.AppendLine("  ping -n 2 127.0.0.1 >NUL");
            sb.AppendLine("  goto copyloop");
            sb.AppendLine(")");
            sb.AppendLine("move /Y \"" + targetExe + "\" \"" + targetExe + ".old\" >NUL 2>&1");
            sb.AppendLine("copy /Y \"" + stagedExe + "\" \"" + targetExe + "\" >NUL 2>&1");
            sb.AppendLine("if not errorlevel 1 goto copyok");
            sb.AppendLine("move /Y \"" + targetExe + ".old\" \"" + targetExe + "\" >NUL 2>&1");
            sb.AppendLine("echo Switch Mods Auto-Updater self-update swap FAILED copying to \"" + targetExe + "\" - target may be locked or not writable. > \"%TEMP%\\sua_selfupdate_error.log\"");
            sb.AppendLine("goto relaunch");
            sb.AppendLine(":copyok");
            sb.AppendLine("del \"" + targetExe + ".old\" >NUL 2>&1");
            if (!string.IsNullOrEmpty(stagedCatalog) && !string.IsNullOrEmpty(targetCatalog))
            {
                sb.AppendLine("copy /Y \"" + stagedCatalog + "\" \"" + targetCatalog + "\" >NUL 2>&1");
            }
            sb.AppendLine(":relaunch");
            if (relaunch)
            {
                sb.AppendLine("start \"\" \"" + targetExe + "\"");
            }
            if (!string.IsNullOrEmpty(tempDir))
            {
                sb.AppendLine("rmdir /S /Q \"" + tempDir + "\" >NUL 2>&1");
            }
            sb.AppendLine("del \"%~f0\" >NUL 2>&1");
            File.WriteAllText(batPath, sb.ToString(), Encoding.ASCII);
            return batPath;
        }

        public static void LaunchSwapAndExit(string stagedExe, string stagedCatalog, string tempDir, string targetTag = null)
        {
            // v1.7.92: record the attempt BEFORE swapping so a failed swap
            // cannot auto-retry the same tag on every launch (loop guard).
            try
            {
                if (!string.IsNullOrEmpty(targetTag))
                {
                    UiPrefsV166.AutoUpdateAttemptTagV1792 = targetTag;
                    UiPrefsV166.AutoUpdateAttemptUtcV1792 = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            catch { }
            string targetExe = Assembly.GetExecutingAssembly().Location;
            string targetCatalog = Path.Combine(Program.BaseDir, "sources_catalog.json");
            int pid = Process.GetCurrentProcess().Id;
            string bat = WriteSwapBatch(pid, stagedExe, targetExe, stagedCatalog, targetCatalog, tempDir, true);
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/C \"" + bat + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);
            Application.Current.Shutdown();
        }

        // Automated self-test: stages a dummy share zip & runs the swap .bat against a dummy target exe in %TEMP%.
        public static bool StageAndSwapTest(out string detail)
        {
            string root = Path.Combine(Path.GetTempPath(), "sua_selftest_swap_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string targetExe = Path.Combine(root, "SwitchModsAutoUpdater.exe");
                string targetCat = Path.Combine(root, "sources_catalog.json");
                string userCfg = Path.Combine(root, "updater_config.json");
                File.WriteAllText(targetExe, "OLD_EXE_BINARY_V123");
                File.WriteAllText(targetCat, "{\"version\":\"old\"}");
                File.WriteAllText(userCfg, "{\"keep\":\"my_user_config\"}");

                string stageDir = Path.Combine(root, "stage");
                Directory.CreateDirectory(stageDir);
                string stagedExe = Path.Combine(stageDir, "SwitchModsAutoUpdater.exe");
                string stagedCat = Path.Combine(stageDir, "sources_catalog.json");
                File.WriteAllText(stagedExe, "NEW_EXE_BINARY_V130");
                File.WriteAllText(stagedCat, "{\"version\":\"1.3.0\"}");

                string bat = WriteSwapBatch(0, stagedExe, targetExe, stagedCat, targetCat, stageDir, false);
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/C \"" + bat + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                    p.WaitForExit(15000);

                string exeAfter = File.Exists(targetExe) ? File.ReadAllText(targetExe) : "";
                string catAfter = File.Exists(targetCat) ? File.ReadAllText(targetCat) : "";
                string cfgAfter = File.Exists(userCfg) ? File.ReadAllText(userCfg) : "";
                bool ok = exeAfter == "NEW_EXE_BINARY_V130" && catAfter == "{\"version\":\"1.3.0\"}" && cfgAfter == "{\"keep\":\"my_user_config\"}";
                detail = ok ? "Dummy exe & catalog swapped cleanly; user config preserved." : ("Unexpected state: exe=" + exeAfter + " cat=" + catAfter + " cfg=" + cfgAfter);
                return ok;
            }
            catch (Exception ex)
            {
                detail = "Exception: " + ex.Message;
                return false;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }
    }

    public class SelfUpdateDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));

        readonly Action<string> log;
        readonly Action<AppReleaseInfo> onCheckedV1781;   // v1.7.81: refresh header badge/button too
        TextBlock statusText, detailText;
        Button actionBtn, closeBtn, checkAgainBtn;   // v1.7.54
        AppReleaseInfo releaseInfo;

        public SelfUpdateDialog(Window owner, Action<string> log, Action<AppReleaseInfo> onChecked = null)
        {
            this.log = log;
            this.onCheckedV1781 = onChecked;
            Title = "Update Switch Mods Auto-Updater";
            Width = 540; SizeToContent = SizeToContent.Height;
            Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "Switch Mods Auto-Updater — App Update", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "Installed version: v" + RemoteSources.AppVersion, Foreground = Muted, Margin = new Thickness(0, 4, 0, 10) });

            var box = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 12) };
            var bsp = new StackPanel();
            statusText = new TextBlock { Text = "Checking GitHub for the latest release…", Foreground = Amber, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            detailText = new TextBlock { Text = "Preserves your updater_config.json, ftpsrv settings, and local state.", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            bsp.Children.Add(statusText);
            bsp.Children.Add(detailText);
            box.Child = bsp;
            root.Children.Add(box);

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            actionBtn = MakeBtn("Download & Install Update", true);
            actionBtn.IsEnabled = false;
            actionBtn.Click += (s, e) => DoInstall();
            checkAgainBtn = MakeBtn("Check Again", false);   // v1.7.54
            checkAgainBtn.Click += (s, e) => CheckAsync();
            closeBtn = MakeBtn("Close", false);
            closeBtn.IsCancel = true;
            closeBtn.Click += (s, e) => Close();
            row.Children.Add(checkAgainBtn);
            row.Children.Add(actionBtn);
            row.Children.Add(closeBtn);
            root.Children.Add(row);

            Content = root;
            Loaded += (s, e) => CheckAsync();
        }

        Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0),
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        void CheckAsync()
        {
            if (checkAgainBtn != null) checkAgainBtn.IsEnabled = false;   // v1.7.54
            actionBtn.IsEnabled = false;
            statusText.Text = "Checking GitHub for the latest release…";
            statusText.Foreground = Amber;
            var t = new Thread(() =>
            {
                var info = SelfUpdater.CheckLatest();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (checkAgainBtn != null) checkAgainBtn.IsEnabled = true;   // v1.7.54
                    releaseInfo = info;
                    if (onCheckedV1781 != null) { try { onCheckedV1781(info); } catch { } }   // v1.7.81: Update App / Check Again refresh header status
                    if (!string.IsNullOrEmpty(info.Error))
                    {
                        statusText.Text = "Could not check for updates: " + info.Error;
                        statusText.Foreground = Red;
                        return;
                    }
                    if (info.UpdateAvailable)
                    {
                        statusText.Text = "New version available: " + info.LatestTag + " (current: v" + RemoteSources.AppVersion + ")";
                        statusText.Foreground = Amber;
                        actionBtn.Content = "Download & Install " + info.LatestTag;
                        actionBtn.IsEnabled = info.HasInstallPackage;
                    }
                    else
                    {
                        statusText.Text = "You are up to date (latest: " + info.LatestTag + ").";
                        statusText.Foreground = Green;
                        actionBtn.Content = "Reinstall " + info.LatestTag;
                        actionBtn.IsEnabled = info.HasInstallPackage;
                    }
                    detailText.Text = !string.IsNullOrEmpty(info.ShareZipUrl)
                        ? "Release package ready from " + info.Repo + ". Clicking install will download, swap the exe, and relaunch automatically."
                        : info.UsesExeFallback
                        ? "Standalone SwitchModsAutoUpdater.exe ready from " + info.Repo + " (no share zip attached). Clicking install will download the exe, swap it, and relaunch automatically; your sources catalog stays as it is."
                        : "Release " + info.LatestTag + " found, but no share zip or standalone exe asset is attached yet.";
                }));
            });
            t.IsBackground = true; t.Start();
        }

        void DoInstall()
        {
            if (releaseInfo == null) return;
            actionBtn.IsEnabled = false;
            closeBtn.IsEnabled = false;
            statusText.Text = "Downloading " + releaseInfo.LatestTag + "…";
            statusText.Foreground = Amber;
            if (log != null) log("App self-update: downloading " + releaseInfo.DownloadUrl + (releaseInfo.UsesExeFallback ? " (standalone exe fallback)" : ""));

            var t = new Thread(() =>
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "sua_app_update_" + Guid.NewGuid().ToString("N"));
                string stagedExe, stagedCat, err;
                bool ok = SelfUpdater.StageRelease(releaseInfo, tempDir, out stagedExe, out stagedCat, out err);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!ok)
                    {
                        statusText.Text = "Update failed: " + err;
                        statusText.Foreground = Red;
                        actionBtn.IsEnabled = true;
                        closeBtn.IsEnabled = true;
                        if (log != null) log("App self-update failed: " + err);
                        return;
                    }
                    statusText.Text = "Downloaded! Swapping executable and relaunching…";
                    statusText.Foreground = Green;
                    if (log != null) log("App self-update staged; launching swap script and exiting.");
                    SelfUpdater.LaunchSwapAndExit(stagedExe, stagedCat, tempDir, releaseInfo.LatestTag);   // v1.7.92
                }));
            });
            t.IsBackground = true; t.Start();
        }
    }
}
